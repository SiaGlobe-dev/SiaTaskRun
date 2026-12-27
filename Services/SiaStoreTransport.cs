/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Security;
using System.Security.Cryptography.X509Certificates;
using System.Threading;
using System.Threading.Tasks;

namespace SiaTaskRun.Services;

/// <summary>Один проверенный маршрут Sia Store: HTTPS или резервный HTTP по имени/IP.</summary>
internal sealed record StoreRoute(Uri Url, string Label)
{
    public bool IsHttps => Url.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// Сетевой слой Sia Store по образцу SiaUpdater: обычная проверка Windows, затем встроенные
/// доверенные корни; для нашего сайта — HTTP-резерв только с эталонным SHA-256.
/// Подключение ограничено 4 секундами, чтобы мёртвый адрес не задерживал фоновую проверку.
/// </summary>
internal static class SiaStoreTransport
{
    private const string StoreHost = "siaplc.ru";
    private const int ConnectMs = 4000;

    private static readonly Lazy<X509Certificate2> RootCert = new(() => LoadCertificate("root_ca.pem"));
    private static readonly Lazy<X509Certificate2> SubCert = new(() => LoadCertificate("sub_ca.pem"));
    private static readonly Lazy<X509Certificate2> IsrgRootX1 = new(() => LoadCertificate("isrg_root_x1.pem"));
    private static readonly Lazy<X509Certificate2> IsrgRootX2 = new(() => LoadCertificate("isrg_root_x2.pem"));

    internal static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var handler = new SocketsHttpHandler
        {
            ConnectTimeout = TimeSpan.FromMilliseconds(ConnectMs),
            // Для Range и SHA-256 нужны ровно те байты, что лежат на сервере.
            AutomaticDecompression = DecompressionMethods.None,
            UseProxy = false,
            SslOptions = new SslClientAuthenticationOptions
            {
                RemoteCertificateValidationCallback = (_, cert, chain, errors) => Accept(cert, errors, chain),
            },
        };
        var client = new HttpClient(handler) { Timeout = TimeSpan.FromMinutes(30) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("SiaTaskRun Sia Store client");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/json,application/octet-stream,*/*");
        client.DefaultRequestHeaders.AcceptLanguage.ParseAdd("ru-RU,ru;q=0.9,en;q=0.8");
        return client;
    }

    private static X509Certificate2 LoadCertificate(string token)
    {
        var assembly = typeof(SiaStoreTransport).Assembly;
        var name = assembly.GetManifestResourceNames()
            .FirstOrDefault(x => x.EndsWith(token, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException("нет встроенного сертификата " + token);
        using var stream = assembly.GetManifestResourceStream(name)!;
        using var reader = new StreamReader(stream);
        string pem = reader.ReadToEnd();
        try
        {
            return X509Certificate2.CreateFromPem(pem);
        }
        catch
        {
            // Часть сертификатов русского УЦ не разбирается строгим PEM-парсером .NET.
            string base64 = string.Concat(pem
                .Split('\n')
                .Select(line => line.Trim())
                .Where(line => !line.StartsWith("-----", StringComparison.Ordinal)));
            return X509CertificateLoader.LoadCertificate(Convert.FromBase64String(base64));
        }
    }

    /// <summary>Системное доверие Windows; только при его отказе — собранная цепочка до встроенных корней.</summary>
    private static bool Accept(X509Certificate? cert, SslPolicyErrors errors, X509Chain? presented)
    {
        if (errors == SslPolicyErrors.None) return true;
        if (cert is null) return false;
        try
        {
            var leaf = cert as X509Certificate2 ?? new X509Certificate2(cert);
            using var chain = new X509Chain();
            chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
            chain.ChainPolicy.CustomTrustStore.Add(RootCert.Value);
            chain.ChainPolicy.CustomTrustStore.Add(SubCert.Value);
            chain.ChainPolicy.CustomTrustStore.Add(IsrgRootX1.Value);
            chain.ChainPolicy.CustomTrustStore.Add(IsrgRootX2.Value);
            chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
            if (presented is not null)
            {
                foreach (var element in presented.ChainElements)
                {
                    var candidate = element.Certificate;
                    if (candidate is not null && !candidate.RawData.AsSpan().SequenceEqual(leaf.RawData))
                        chain.ChainPolicy.ExtraStore.Add(candidate);
                }
            }
            return chain.Build(leaf);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// HTTPS — основной путь. Для https://siaplc.ru/... затем пробуем HTTP по имени и по IPv4.
    /// Произвольные адреса не становятся резервными: список строит этот метод.
    /// </summary>
    internal static async Task<List<StoreRoute>> RoutesAsync(Uri primary, CancellationToken ct)
    {
        var routes = new List<StoreRoute> { new(primary, "Sia Store — основной HTTPS") };
        if (!primary.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)
            || !primary.Host.Equals(StoreHost, StringComparison.OrdinalIgnoreCase)
            || !string.IsNullOrEmpty(primary.UserInfo)
            || !primary.IsDefaultPort && primary.Port != 80)
            return routes;

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { primary.AbsoluteUri };
        void Add(Uri uri, string label)
        {
            if (seen.Add(uri.AbsoluteUri)) routes.Add(new StoreRoute(uri, label));
        }

        // Как в SiaUpdater: сначала тот же адрес по имени, затем по IPv4.
        Uri byName;
        try { byName = new UriBuilder(primary) { Scheme = Uri.UriSchemeHttp, Port = 80 }.Uri; }
        catch { return routes; }
        Add(byName, "Sia Store — резерв HTTP по имени");
        try
        {
            foreach (var address in await Dns.GetHostAddressesAsync(StoreHost, ct).ConfigureAwait(false))
            {
                if (address.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork) continue;
                var byIp = new UriBuilder(primary) { Scheme = Uri.UriSchemeHttp, Port = 80, Host = address.ToString() }.Uri;
                Add(byIp, $"Sia Store — резерв HTTP по IP {address}");
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch
        {
            // DNS для HTTP по имени уже дал маршрут; отсутствие IPv4-списка не отменяет резерв.
        }
        return routes;
    }

    internal static string Describe(Exception error)
    {
        var parts = new List<string>();
        for (Exception? current = error; current is not null; current = current.InnerException)
        {
            string text = string.IsNullOrWhiteSpace(current.Message) ? "" : ": " + current.Message.Trim();
            if (parts.Count == 0 || !parts[^1].Contains(text, StringComparison.Ordinal))
                parts.Add(current.GetType().Name + text);
        }
        return string.Join(" → ", parts);
    }
}
