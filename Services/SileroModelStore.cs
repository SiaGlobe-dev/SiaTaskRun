/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace SiaTaskRun.Services;

/// <summary>
/// Модели Silero — данные, а не часть EXE. Основной путь — HTTPS Sia Store с доверием
/// Windows/встроенным корням (как в SiaUpdater). Если HTTPS не установился, пробуем HTTP
/// по имени и по IPv4: manifest принимается только при совпадении SHA-256 с закреплённым,
/// а каждый файл — только при совпадении размера и SHA-256 из доверенного manifest.
/// Недокачанный .part продолжается по HTTP Range; готовая модель работает без сети.
/// </summary>
public static class SileroModelStore
{
    private const string StoreRoot = "https://siaplc.ru/kits/silero/";
    private const int ManifestLimitBytes = 256 * 1024;
    private static readonly TimeSpan ManifestAttemptTimeout = TimeSpan.FromSeconds(12);

    private sealed class ModelFile
    {
        public string Path { get; init; } = "";
        public long Size { get; init; }
        public string Sha256 { get; init; } = "";
    }

    private sealed record ManifestSnapshot(List<ModelFile> Files, string Sha256, string Source);

    private sealed record PinnedManifest(List<ModelFile> Files, string Sha256);

    public static async Task<long> EnsureAsync(string modelsDir, string model, Action<string>? log = null, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(modelsDir)) throw new InvalidOperationException("не задана папка моделей голоса");
        if (string.IsNullOrWhiteSpace(model) || model.Length > 48 || !IsSafeSegment(model))
            throw new InvalidOperationException("недопустимое имя модели голоса");

        string encodedModel = Uri.EscapeDataString(model);
        var baseUri = new Uri(StoreRoot + encodedModel + "/");
        Uri manifestUri = new(baseUri, "manifest.json");
        log?.Invoke($"Модели голоса: проверяю manifest — {manifestUri}");

        ManifestSnapshot manifest = await GetManifestAsync(manifestUri, model, log, ct).ConfigureAwait(false);
        List<ModelFile> files = manifest.Files;
        Directory.CreateDirectory(modelsDir);
        long total = 0;
        bool downloadedAny = false;
        foreach (var file in files)
        {
            string target = Path.GetFullPath(Path.Combine(modelsDir, file.Path.Replace('/', Path.DirectorySeparatorChar)));
            string root = Path.GetFullPath(modelsDir).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("недопустимый путь файла в manifest.json");

            if (await IsValidAsync(target, file, ct).ConfigureAwait(false))
            {
                total += file.Size;
                continue;
            }

            downloadedAny = true;
            Uri fileUri = new(baseUri, string.Join("/", EncodeSegments(file.Path)));
            await DownloadFileWithFallbackAsync(fileUri, target, file, log, ct).ConfigureAwait(false);
            total += file.Size;
        }

        log?.Invoke(downloadedAny
            ? $"Модели голоса: {model} скачана и проверена ({total / 1048576.0:F1} МБ); manifest — {manifest.Source}"
            : $"Модели голоса: {model} на месте ({total / 1048576.0:F1} МБ); manifest — {manifest.Source}");
        return total;
    }

    /// <summary>
    /// Порядок как у SiaUpdater: HTTPS → HTTP по имени → HTTP по IPv4. Без закреплённого
    /// SHA-256 HTTP-ответ не принимается. Если сеть не дала доверенный manifest, работаем
    /// по встроенному закреплённому снимку: его SHA-256 всё равно проверяет каждый файл.
    /// </summary>
    private static async Task<ManifestSnapshot> GetManifestAsync(Uri manifestUri, string model, Action<string>? log, CancellationToken ct)
    {
        PinnedManifest pinned = LoadPinnedManifest(model);
        List<StoreRoute> routes = await SiaStoreTransport.RoutesAsync(manifestUri, ct).ConfigureAwait(false);
        Exception? last = null;

        for (int i = 0; i < routes.Count; i++)
        {
            StoreRoute route = routes[i];
            using var attempt = CancellationTokenSource.CreateLinkedTokenSource(ct);
            attempt.CancelAfter(ManifestAttemptTimeout);
            try
            {
                if (i > 0)
                    log?.Invoke($"Модели голоса: основной HTTPS не сработал — пробую резерв: {route.Label}");
                using var request = new HttpRequestMessage(HttpMethod.Get, route.Url);
                using HttpResponseMessage response = await SiaStoreTransport.Http
                    .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, attempt.Token).ConfigureAwait(false);
                response.EnsureSuccessStatusCode();
                byte[] bytes = await ReadLimitedAsync(response.Content, ManifestLimitBytes, attempt.Token).ConfigureAwait(false);
                string sha = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

                if (!route.IsHttps && !string.Equals(sha, pinned.Sha256, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidDataException(
                        $"SHA-256 manifest не совпал с закреплённым эталоном ({pinned.Sha256}); ответ HTTP отклонён");
                }

                string json = Encoding.UTF8.GetString(bytes);
                List<ModelFile> files = ParseManifest(json);
                if (files.Count == 0) throw new InvalidDataException("в manifest.json нет файлов модели");

                if (i > 0)
                {
                    log?.Invoke($"Модели голоса: ПЕРЕКЛЮЧИЛСЯ НА РЕЗЕРВ — {route.Label}; manifest SHA-256 {sha} совпал с закреплённым");
                }
                else
                {
                    log?.Invoke($"Модели голоса: manifest получен по основному HTTPS ({files.Count} файлов, SHA-256 {sha[..12]}…)");
                }
                return new ManifestSnapshot(files, sha, route.Label);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception error)
            {
                last = error;
                log?.Invoke($"Модели голоса: {route.Label} — ошибка: {SiaStoreTransport.Describe(error)}");
            }
        }

        log?.Invoke($"Модели голоса: доверенный manifest по сети не получен{(last is null ? "" : " — " + SiaStoreTransport.Describe(last))}; использую встроенный закреплённый manifest {model} (SHA-256 {pinned.Sha256[..12]}…)");
        return new ManifestSnapshot(pinned.Files, pinned.Sha256, "встроенный закреплённый manifest");
    }

    private static PinnedManifest LoadPinnedManifest(string model)
    {
        var assembly = typeof(SileroModelStore).Assembly;
        string? resource = assembly.GetManifestResourceNames()
            .FirstOrDefault(x => x.EndsWith("silero-models.lock.json", StringComparison.OrdinalIgnoreCase));
        if (resource is null) throw new InvalidOperationException("нет встроенного silero-models.lock.json");
        using Stream stream = assembly.GetManifestResourceStream(resource)
            ?? throw new InvalidOperationException("не удалось открыть встроенный silero-models.lock.json");
        using JsonDocument doc = JsonDocument.Parse(stream);
        if (!doc.RootElement.TryGetProperty("models", out JsonElement models)
            || !models.TryGetProperty(model, out JsonElement entry))
            throw new InvalidOperationException("для модели " + model + " нет встроенного закреплённого manifest");
        string sha = entry.TryGetProperty("manifest_sha256", out JsonElement hash) ? hash.GetString() ?? "" : "";
        if (!IsSha256Hex(sha) || !entry.TryGetProperty("manifest", out JsonElement manifest)
            || !manifest.TryGetProperty("model", out JsonElement pinnedModel)
            || !string.Equals(pinnedModel.GetString(), model, StringComparison.Ordinal))
            throw new InvalidDataException("некорректный встроенный silero-models.lock.json");
        List<ModelFile> files = ParseManifest(manifest.GetRawText());
        if (files.Count == 0) throw new InvalidDataException("во встроенном manifest нет файлов модели");
        return new PinnedManifest(files, sha.ToLowerInvariant());
    }

    private static List<ModelFile> ParseManifest(string json)
    {
        var list = new List<ModelFile>();
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("files", out var files) || files.ValueKind != JsonValueKind.Array) return list;
        foreach (var item in files.EnumerateArray())
        {
            string path = item.TryGetProperty("path", out var p) ? p.GetString() ?? "" : "";
            string sha = item.TryGetProperty("sha256", out var s) ? s.GetString() ?? "" : "";
            long size = item.TryGetProperty("size", out var z) ? z.GetInt64() : 0;
            bool safe = path.Length > 0 && path.Length < 200 && !path.StartsWith("/") && !path.Contains('\\')
                        && !path.Contains("..") && !path.Contains(':') && IsSha256Hex(sha);
            if (safe && size > 0) list.Add(new ModelFile { Path = path, Size = size, Sha256 = sha.ToLowerInvariant() });
        }
        return list;
    }

    private static bool IsSha256Hex(string? value) =>
        value is { Length: 64 } && value.All(Uri.IsHexDigit);

    private static bool IsSafeSegment(string value)
    {
        foreach (char c in value)
            if (!(char.IsAsciiLetterOrDigit(c) || c == '_' || c == '-' || c == '.')) return false;
        return value != "." && value != "..";
    }

    private static string EncodeSegments(string path)
    {
        var parts = path.Split('/');
        for (int i = 0; i < parts.Length; i++) parts[i] = Uri.EscapeDataString(parts[i]);
        return string.Join("/", parts);
    }

    private static async Task<byte[]> ReadLimitedAsync(HttpContent content, int limit, CancellationToken ct)
    {
        if (content.Headers.ContentLength is long length && length > limit)
            throw new InvalidDataException($"manifest слишком большой: {length} байт");
        await using var input = await content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        using var output = new MemoryStream();
        byte[] buffer = new byte[8192];
        while (true)
        {
            int n = await input.ReadAsync(buffer, ct).ConfigureAwait(false);
            if (n <= 0) break;
            if (output.Length + n > limit) throw new InvalidDataException($"manifest больше {limit} байт");
            output.Write(buffer, 0, n);
        }
        return output.ToArray();
    }

    private static async Task<bool> IsValidAsync(string path, ModelFile file, CancellationToken ct)
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists || info.Length != file.Size) return false;
            return string.Equals(await Sha256Async(path, ct).ConfigureAwait(false), file.Sha256, StringComparison.OrdinalIgnoreCase);
        }
        catch { return false; }
    }

    private static async Task<string> Sha256Async(string path, CancellationToken ct)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1024 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
        byte[] hash = await SHA256.HashDataAsync(stream, ct).ConfigureAwait(false);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private static async Task DownloadFileWithFallbackAsync(Uri primaryUri, string target, ModelFile file, Action<string>? log, CancellationToken ct)
    {
        List<StoreRoute> routes = await SiaStoreTransport.RoutesAsync(primaryUri, ct).ConfigureAwait(false);
        Exception? last = null;
        for (int i = 0; i < routes.Count; i++)
        {
            StoreRoute route = routes[i];
            try
            {
                if (i > 0) log?.Invoke($"Модели голоса: пробую резерв для {file.Path}: {route.Label}");
                await DownloadFromRouteAsync(route, target, file, log, ct).ConfigureAwait(false);
                if (i > 0)
                    log?.Invoke($"Модели голоса: ПЕРЕКЛЮЧИЛСЯ НА РЕЗЕРВ — {route.Label}; {file.Path} проверен по размеру и SHA-256");
                return;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception error)
            {
                last = error;
                log?.Invoke($"Модели голоса: {route.Label} — {file.Path} не получен: {SiaStoreTransport.Describe(error)}");
            }
        }
        throw last ?? new IOException("нет источников для загрузки " + file.Path);
    }

    private static async Task DownloadFromRouteAsync(StoreRoute route, string target, ModelFile file, Action<string>? log, CancellationToken ct)
    {
        string? dir = Path.GetDirectoryName(target);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        string part = target + ".part";
        long have = File.Exists(part) ? new FileInfo(part).Length : 0;
        if (have > file.Size)
        {
            TryDelete(part);
            have = 0;
        }

        if (have == file.Size)
        {
            if (string.Equals(await Sha256Async(part, ct).ConfigureAwait(false), file.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                File.Move(part, target, true);
                return;
            }
            // Полный, но чужой .part не должен блокировать Range запросом с offset==size.
            TryDelete(part);
            have = 0;
        }

        log?.Invoke($"Модели голоса: скачиваю {file.Path} — {route.Label} ({file.Size / 1048576.0:F1} МБ{(have > 0 ? $", продолжаю с {have / 1048576.0:F1} МБ" : "")})");
        using var request = new HttpRequestMessage(HttpMethod.Get, route.Url);
        if (have > 0) request.Headers.Range = new RangeHeaderValue(have, null);
        using HttpResponseMessage response = await SiaStoreTransport.Http
            .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        bool resume = have > 0 && response.StatusCode == HttpStatusCode.PartialContent;
        if (resume)
        {
            long? from = response.Content.Headers.ContentRange?.From;
            if (from is null || from.Value != have)
            {
                TryDelete(part);
                throw new IOException($"сервер вернул Range с {from?.ToString() ?? "неизвестного байта"}, ожидалось с {have}: частичный файл удалён");
            }
        }
        long written = resume ? have : 0;

        try
        {
            await using (var fs = new FileStream(part, resume ? FileMode.Open : FileMode.Create, FileAccess.Write, FileShare.None, 1024 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan))
            {
                if (resume) fs.Seek(have, SeekOrigin.Begin);
                await using var input = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
                byte[] buffer = new byte[128 * 1024];
                int lastReport = -1;
                while (true)
                {
                    int n = await input.ReadAsync(buffer, ct).ConfigureAwait(false);
                    if (n <= 0) break;
                    if (written + n > file.Size)
                        throw new InvalidDataException($"сервер отдал больше {file.Size} байт для {file.Path}: загрузка остановлена");
                    await fs.WriteAsync(buffer.AsMemory(0, n), ct).ConfigureAwait(false);
                    written += n;
                    int pct = (int)Math.Min(100, written * 100 / file.Size);
                    int step = pct / 10;
                    if (pct >= 0 && step > lastReport && (pct < 100 || lastReport < 10))
                    {
                        lastReport = step;
                        log?.Invoke($"Модели голоса: {file.Path} — {Math.Min(100, pct)}% ({written / 1048576.0:F1} / {file.Size / 1048576.0:F1} МБ)");
                    }
                }
                await fs.FlushAsync(ct).ConfigureAwait(false);
            }
        }
        catch (InvalidDataException)
        {
            TryDelete(part);
            throw;
        }

        if (written != file.Size) throw new IOException($"неполная загрузка {file.Path}: {written} из {file.Size} байт");
        string actual = await Sha256Async(part, ct).ConfigureAwait(false);
        if (!string.Equals(actual, file.Sha256, StringComparison.OrdinalIgnoreCase))
        {
            TryDelete(part);
            throw new InvalidDataException($"SHA-256 не совпал для {file.Path}: файл удалён");
        }
        File.Move(part, target, true);
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { }
    }
}
