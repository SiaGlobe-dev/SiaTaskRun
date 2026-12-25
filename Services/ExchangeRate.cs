/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;

namespace SiaTaskRun.Services;

public sealed class ExchangeRateSnapshot
{
    public double Rate { get; init; }
    public string Source { get; init; } = "";
    public bool FromCache { get; init; }
    public DateTimeOffset FetchedAt { get; init; }
    public string Note { get; init; } = "";
}

/// <summary>
/// Курс CNY→USD для SiaTaskRun. Программа сама читает/обновляет общий кэш cache\cny_usd_rate.json
/// и умеет получить курс с ЦБ РФ, даже если Python-скрипт ещё не запускался.
/// </summary>
public static class ExchangeRate
{
    public const string RateUrl = "https://www.cbr.ru/scripts/XML_daily.asp";
    public const double FallbackCnyUsd = 0.149;
    private const double CacheTtlSeconds = 6 * 60 * 60;
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static readonly HttpClient Http = CreateClient();

    static ExchangeRate()
    {
        // XML ЦБ РФ приходит в windows-1251; в .NET эта кодовая страница доступна через провайдер.
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    }

    private static HttpClient CreateClient()
    {
        var handler = new HttpClientHandler
        {
            UseProxy = false,
            AutomaticDecompression = DecompressionMethods.All,
            // Публичный XML ЦБ: на этой машине цепочка сертификатов может быть неполной.
            ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator,
        };
        return new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(15) };
    }

    public static string CachePath => Path.Combine(AppContext.BaseDirectory, "cache", "cny_usd_rate.json");

    public static async Task<ExchangeRateSnapshot> EnsureFreshAsync(Action<string>? log = null, bool force = false)
    {
        await Gate.WaitAsync().ConfigureAwait(false);
        try
        {
            var cached = ReadCache();
            double now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            if (!force && cached.Rate > 0 && now - cached.FetchedAt.ToUnixTimeSeconds() >= 0 && now - cached.FetchedAt.ToUnixTimeSeconds() < CacheTtlSeconds)
            {
                return new ExchangeRateSnapshot { Rate = cached.Rate, Source = cached.Source, FromCache = true, FetchedAt = cached.FetchedAt, Note = "свежий кэш" };
            }

            try
            {
                var fetched = await FetchCbrAsync().ConfigureAwait(false);
                WriteCache(fetched);
                log?.Invoke(string.Format(CultureInfo.InvariantCulture, "Курс ЦБ: 1 CNY = {0:F5} USD", fetched.Rate));
                return fetched;
            }
            catch (Exception error)
            {
                log?.Invoke("Курс: ЦБ недоступен — " + error.GetType().Name + ": " + error.Message);
                if (cached.Rate > 0)
                {
                    log?.Invoke("Курс: ЦБ недоступен, использую сохранённый кэш");
                    return new ExchangeRateSnapshot { Rate = cached.Rate, Source = cached.Source, FromCache = true, FetchedAt = cached.FetchedAt, Note = "ЦБ недоступен: " + error.Message };
                }
                log?.Invoke("Курс: ЦБ и кэш недоступны, использую резервный коэффициент");
                return new ExchangeRateSnapshot { Rate = FallbackCnyUsd, Source = "резервный коэффициент", FromCache = false, FetchedAt = DateTimeOffset.UtcNow, Note = error.Message };
            }
        }
        finally
        {
            Gate.Release();
        }
    }

    public static ExchangeRateSnapshot PeekCache()
    {
        var cached = ReadCache();
        return new ExchangeRateSnapshot { Rate = cached.Rate, Source = cached.Source, FromCache = true, FetchedAt = cached.FetchedAt, Note = cached.Rate > 0 ? "кэш" : "кэша нет" };
    }

    private static ExchangeRateSnapshot ReadCache()
    {
        try
        {
            if (!File.Exists(CachePath)) return new ExchangeRateSnapshot();
            if (JsonNode.Parse(File.ReadAllText(CachePath, Encoding.UTF8)) is not JsonObject root) return new ExchangeRateSnapshot();
            double rate = root["rate"]?.GetValue<double>() ?? 0;
            double stamp = root["fetched_at"]?.GetValue<double>() ?? 0;
            if (rate <= 0.01 || rate >= 1 || stamp <= 0) return new ExchangeRateSnapshot();
            return new ExchangeRateSnapshot
            {
                Rate = rate,
                Source = root["source"]?.GetValue<string>() ?? RateUrl,
                FetchedAt = DateTimeOffset.FromUnixTimeSeconds((long)stamp),
            };
        }
        catch
        {
            return new ExchangeRateSnapshot();
        }
    }

    private static void WriteCache(ExchangeRateSnapshot snapshot)
    {
        try
        {
            string dir = Path.GetDirectoryName(CachePath)!;
            Directory.CreateDirectory(dir);
            var data = new JsonObject
            {
                ["pair"] = "CNY/USD",
                ["rate"] = snapshot.Rate,
                ["source"] = RateUrl,
                ["fetched_at"] = snapshot.FetchedAt.ToUnixTimeSeconds(),
            };
            string tmp = CachePath + ".tmp";
            File.WriteAllText(tmp, data.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
            File.Move(tmp, CachePath, true);
        }
        catch { }
    }

    private static async Task<ExchangeRateSnapshot> FetchCbrAsync()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, RateUrl);
        request.Headers.UserAgent.ParseAdd("SiaTaskRun/1.0");
        using var response = await Http.SendAsync(request).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        byte[] bytes = await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
        using var stream = new MemoryStream(bytes);
        var doc = XDocument.Load(stream);
        double usdRub = 0, cnyRub = 0;
        foreach (var valute in doc.Descendants("Valute"))
        {
            string code = (valute.Element("CharCode")?.Value ?? "").Trim().ToUpperInvariant();
            if (code != "USD" && code != "CNY") continue;
            string nominalText = (valute.Element("Nominal")?.Value ?? "1").Replace(",", ".").Trim();
            string valueText = (valute.Element("Value")?.Value ?? "").Replace("\u00a0", "").Replace(" ", "").Replace(",", ".").Trim();
            if (!double.TryParse(nominalText, NumberStyles.Float, CultureInfo.InvariantCulture, out double nominal) || nominal <= 0) continue;
            if (!double.TryParse(valueText, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) || value <= 0) continue;
            double unit = value / nominal;
            if (code == "USD") usdRub = unit; else cnyRub = unit;
        }
        if (usdRub <= 0 || cnyRub <= 0) throw new InvalidOperationException("в ответе ЦБ нет USD или CNY");
        double rate = cnyRub / usdRub;
        if (rate <= 0.01 || rate >= 1) throw new InvalidOperationException("неправдоподобный курс CNY/USD");
        return new ExchangeRateSnapshot
        {
            Rate = rate,
            Source = RateUrl,
            FromCache = false,
            FetchedAt = DateTimeOffset.UtcNow,
            Note = "ЦБ РФ",
        };
    }
}
