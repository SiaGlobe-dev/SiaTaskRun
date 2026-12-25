/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace SiaTaskRun.Services;

/// <summary>
/// Модели Silero — данные, а не часть EXE. SiaTaskRun скачивает их из Sia Store
/// (https://siaplc.ru/kits/silero/&lt;model&gt;/) в voice\Models, проверяет размер и SHA-256.
/// Недокачанный .part продолжается по HTTP Range; готовая модель работает без сети.
/// </summary>
public static class SileroModelStore
{
    private const string StoreRoot = "https://siaplc.ru/kits/silero/";
    private static readonly HttpClient Http = CreateClient();

    private sealed class ModelFile
    {
        public string Path { get; init; } = "";
        public long Size { get; init; }
        public string Sha256 { get; init; } = "";
    }

    private static HttpClient CreateClient()
    {
        var handler = new HttpClientHandler
        {
            AutomaticDecompression = DecompressionMethods.All,
            UseProxy = false,
        };
        return new HttpClient(handler) { Timeout = TimeSpan.FromMinutes(30) };
    }

    public static async Task<long> EnsureAsync(string modelsDir, string model, Action<string>? log = null, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(modelsDir)) throw new InvalidOperationException("не задана папка моделей голоса");
        if (string.IsNullOrWhiteSpace(model) || model.Length > 48 || !IsSafeSegment(model))
            throw new InvalidOperationException("недопустимое имя модели голоса");

        string baseUrl = StoreRoot + Uri.EscapeDataString(model) + "/";
        log?.Invoke($"Модели голоса: проверяю Sia Store — {baseUrl}manifest.json");
        string manifestJson = await Http.GetStringAsync(baseUrl + "manifest.json", ct).ConfigureAwait(false);
        var files = ParseManifest(manifestJson);
        if (files.Count == 0) throw new InvalidDataException("в manifest.json Store нет файлов модели");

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
            await DownloadFileAsync(baseUrl + string.Join("/", EncodeSegments(file.Path)), target, file, log, ct).ConfigureAwait(false);
            total += file.Size;
        }

        log?.Invoke(downloadedAny
            ? $"Модели голоса: {model} скачана из Sia Store и проверена ({total / 1048576.0:F1} МБ)"
            : $"Модели голоса: {model} на месте ({total / 1048576.0:F1} МБ)");
        return total;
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
                        && !path.Contains("..") && !path.Contains(':') && sha.Length == 64;
            if (safe && size > 0) list.Add(new ModelFile { Path = path, Size = size, Sha256 = sha.ToLowerInvariant() });
        }
        return list;
    }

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

    private static async Task DownloadFileAsync(string url, string target, ModelFile file, Action<string>? log, CancellationToken ct)
    {
        string? dir = Path.GetDirectoryName(target);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        string part = target + ".part";
        long have = File.Exists(part) ? new FileInfo(part).Length : 0;
        if (have > file.Size) { File.Delete(part); have = 0; }

        if (have == file.Size && string.Equals(await Sha256Async(part, ct).ConfigureAwait(false), file.Sha256, StringComparison.OrdinalIgnoreCase))
        {
            File.Move(part, target, true);
            return;
        }

        log?.Invoke($"Модели голоса: скачиваю {file.Path} из Sia Store ({file.Size / 1048576.0:F1} МБ)");
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        if (have > 0) request.Headers.Range = new RangeHeaderValue(have, null);
        using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        bool resume = have > 0 && response.StatusCode == HttpStatusCode.PartialContent;
        long written = resume ? have : 0;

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

        if (written != file.Size) throw new IOException($"неполная загрузка {file.Path}: {written} из {file.Size} байт");
        string actual = await Sha256Async(part, ct).ConfigureAwait(false);
        if (!string.Equals(actual, file.Sha256, StringComparison.OrdinalIgnoreCase))
        {
            File.Delete(part);
            throw new InvalidDataException($"SHA-256 не совпал для {file.Path}: файл удалён");
        }
        File.Move(part, target, true);
    }
}
