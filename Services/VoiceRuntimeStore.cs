/* MIT License · Copyright (c) 2026 Elena Me, SiaGlobe, SiaPLC. Source: http://siaplc.ru · Part of SIA GLOBE Ecosystem. · MANIFEST-CODE-MIT */
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace SiaTaskRun.Services;

/// <summary>
/// Python 3.14 + Torch + silero-tts для голоса — отдельный комплект GitHub Release
/// (запасной склад — Sia Store), а не часть ZIP программы. Скачивает части из
/// runtime-python.lock.json с докачкой по Range, сверяет размер и SHA-256,
/// склеивает, безопасно распаковывает и только потом атомарно ставит папку python
/// в общий каталог данных SiaTaskRun (ProgramData), вне папки программы.
/// Если GitHub не отдал часть, пробует закреплённый fallback_url.
/// Сами голосовые модели сюда не входят: их отдельно загружает SileroModelStore.
/// </summary>
public static class VoiceRuntimeStore
{
    private const int BufferSize = 128 * 1024;
    private static readonly HttpClient Http = CreateClient();
    private static readonly SemaphoreSlim Gate = new(1, 1);

    public sealed record Part(string Name, long Size, string Sha256, string Url, string? FallbackUrl = null);
    public sealed record Result(bool Ok, bool Downloaded, string Message, string PythonExe, string PythonWindowExe);

    /// <summary>Корень устанавливаемых данных голоса — вне папки программы.</summary>
    public static string DataRoot()
    {
        // SiaPublish запускает программу с окружением службы, поэтому LOCALAPPDATA
        // может указывать в недоступный профиль SYSTEM. ProgramData одинаков для
        // любого запуска и не зависит от папки программы.
        string common = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        if (string.IsNullOrWhiteSpace(common))
            common = Path.Combine(Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\", "ProgramData");
        return Path.Combine(common, "SiaGlobe", "SiaTaskRun", "Voice");
    }

    public static string LockPath(string appDir) => Path.Combine(appDir, "runtime-python.lock.json");
    public static string PythonDir() => Path.Combine(DataRoot(), "python");
    public static string PythonExe() => Path.Combine(PythonDir(), "python.exe");
    public static string PythonWindowExe() => Path.Combine(PythonDir(), "pythonw.exe");
    public static string ModelsDir() => Path.Combine(DataRoot(), "Models");
    public static string CacheDir() => Path.Combine(DataRoot(), "cache");
    public static string StagingDir() => Path.Combine(DataRoot(), ".voice-runtime.partial");

    /// <summary>Перенести старую установку из папки программы в общий каталог данных.</summary>
    public static void MigrateLegacy(string appDir, Action<string>? log = null)
    {
        appDir = Path.GetFullPath(appDir).TrimEnd(Path.DirectorySeparatorChar);
        try
        {
            Directory.CreateDirectory(DataRoot());
        }
        catch (Exception ex)
        {
            log?.Invoke("Голос: не удалось создать каталог данных " + DataRoot() + " — " + ex.Message);
            return;
        }
        // Каждый каталог переносится независимо: сбой одного не должен мешать остальным.
        MoveLegacySafe(Path.Combine(appDir, "python"), PythonDir(), "Python runtime", log);
        MoveLegacySafe(Path.Combine(appDir, "voice", "Models"), ModelsDir(), "Голосовые модели", log);
        MoveLegacySafe(Path.Combine(appDir, "cache", "voice"), CacheDir(), "Кэш голоса", log);
        MoveLegacySafe(Path.Combine(appDir, ".voice-runtime.partial"), StagingDir(), "Недокачанный runtime", log);
    }

    private static void MoveLegacySafe(string legacy, string target, string title, Action<string>? log)
    {
        try
        {
            MoveLegacyDirectory(legacy, target, title, log);
        }
        catch (Exception ex)
        {
            log?.Invoke($"{title}: не удалось перенести из папки программы в {target} — {ex.Message}");
        }
    }

    private static void MoveLegacyDirectory(string legacy, string target, string title, Action<string>? log)
    {
        if (!Directory.Exists(legacy)) return;
        // Directory.Move не умеет между томами (C: → D:) и раньше делал 5 попыток
        // по 1.5 с на каждый каталог — 18 секунд до появления окна/трея. Старую
        // копию на другом томе не трогаем и не тормозим старт: актуальная установка
        // живёт в ProgramData; если её нет — обычный EnsureAsync поставит runtime заново.
        string? legacyRoot = Path.GetPathRoot(Path.GetFullPath(legacy));
        string? targetRoot = Path.GetPathRoot(Path.GetFullPath(target));
        if (!string.Equals(legacyRoot, targetRoot, StringComparison.OrdinalIgnoreCase))
        {
            bool hasCurrent = Directory.Exists(target);
            log?.Invoke($"{title}: {legacy} на другом томе, чем {target} — перенос пропущен; {(hasCurrent ? "используется актуальная копия в ProgramData" : "старая копия не используется, runtime будет установлен в ProgramData")}.");
            return;
        }
        if (Directory.Exists(target))
        {
            // Не затираем актуальную установку: старую копию
            // уводим в отдельную папку данных, чтобы в папке программы её не было.
            target = Path.Combine(DataRoot(), "legacy", Path.GetFileName(legacy) + "-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"));
        }
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        MoveWithRetry(legacy, target);
        log?.Invoke($"{title}: перенесено из папки программы в {target}");
    }

    private static HttpClient CreateClient()
    {
        var handler = new HttpClientHandler
        {
            AutomaticDecompression = DecompressionMethods.None,
            UseProxy = false
        };
        var client = new HttpClient(handler) { Timeout = TimeSpan.FromHours(2) };
        client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "SiaTaskRun voice-runtime/1");
        return client;
    }

    /// <summary>Комплект уже разложен: интерпретатор и ключевые пакеты на месте.</summary>
    public static bool IsInstalled()
    {
        if (!File.Exists(PythonExe()) || !File.Exists(PythonWindowExe())) return false;
        string site = Path.Combine(PythonDir(), "Lib", "site-packages");
        return File.Exists(Path.Combine(site, "silero_tts", "silero_tts.py")) &&
               File.Exists(Path.Combine(site, "torch", "__init__.py")) &&
               File.Exists(Path.Combine(site, "numpy", "__init__.py"));
    }

    /// <summary>Гарантировать локальный Python для голоса; при отсутствии скачать комплект.</summary>
    public static async Task<Result> EnsureAsync(string appDir, Action<string>? log = null, CancellationToken ct = default)
    {
        await Gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            return await EnsureCoreAsync(appDir, log, ct).ConfigureAwait(false);
        }
        finally
        {
            Gate.Release();
        }
    }

    private static async Task<Result> EnsureCoreAsync(string appDir, Action<string>? log, CancellationToken ct)
    {
        appDir = Path.GetFullPath(appDir).TrimEnd(Path.DirectorySeparatorChar);
        MigrateLegacy(appDir, log);
        string exe = PythonExe();
        string window = PythonWindowExe();

        if (IsInstalled())
        {
            log?.Invoke("Голосовой runtime: Python уже на месте — " + exe);
            return new Result(true, false, "Python уже установлен", exe, window);
        }

        try
        {
            var (spec, parts, expected, error) = ReadLock(LockPath(appDir));
            if (error is not null) return new Result(false, false, error, "", "");

            string staging = StagingDir();
            Directory.CreateDirectory(staging);
            long total = parts.Sum(p => p.Size);
            long doneBase = 0;
            log?.Invoke($"Голосовой runtime {spec}: начинаю загрузку — {parts.Count} частей, {total / 1048576.0:F1} МБ.");

            for (int i = 0; i < parts.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                Part part = parts[i];
                string path = Path.Combine(staging, part.Name);
                long existing = File.Exists(path) ? new FileInfo(path).Length : 0;
                if (existing > part.Size)
                {
                    TryDelete(path);
                    existing = 0;
                }

                if (existing > 0 && existing < part.Size)
                {
                    log?.Invoke($"Голосовой runtime: часть {i + 1}/{parts.Count} — продолжаю с {existing / 1048576.0:F1} МБ.");
                }
                else if (existing == 0)
                {
                    log?.Invoke($"Голосовой runtime: часть {i + 1}/{parts.Count} — скачиваю…");
                }

                if (existing != part.Size)
                {
                    long partBase = doneBase;
                    int nextPercent = existing > 0 ? (int)Math.Min(99, existing * 100 / part.Size / 10 * 10 + 10) : 10;
                    await DownloadPartAsync(part, path, received =>
                    {
                        int percent = (int)(received * 100 / part.Size);
                        if (percent < nextPercent) return;
                        while (nextPercent <= percent && nextPercent < 100)
                        {
                            log?.Invoke($"Голосовой runtime: {part.Name} — {nextPercent}% ({(partBase + received) / 1048576.0:F1} / {total / 1048576.0:F1} МБ).");
                            nextPercent += 10;
                        }
                    }, log, ct).ConfigureAwait(false);
                }

                long length = new FileInfo(path).Length;
                if (length != part.Size)
                    throw new InvalidDataException($"{part.Name}: размер {length}, ожидался {part.Size}");

                string actual = await Sha256Async(path, ct).ConfigureAwait(false);
                if (!string.Equals(actual, part.Sha256, StringComparison.OrdinalIgnoreCase))
                {
                    TryDelete(path);
                    throw new InvalidDataException($"{part.Name}: SHA-256 не совпал — повреждённая часть удалена.");
                }

                log?.Invoke($"Голосовой runtime: {part.Name} — размер и SHA-256 совпали.");
                doneBase += part.Size;
            }

            string archive = Path.Combine(staging, "voice-runtime.zip");
            TryDelete(archive);
            await AssembleAsync(parts, staging, archive, ct).ConfigureAwait(false);
            log?.Invoke("Голосовой runtime: части склеены, распаковываю…");

            string payload = Path.Combine(staging, "payload");
            TryDeleteDirectory(payload);
            ExtractZipSafely(archive, payload);
            foreach (string relative in expected)
            {
                if (!File.Exists(PayloadPath(payload, relative)))
                    throw new InvalidDataException("в комплекте Python нет обязательного файла: " + relative);
            }

            string fresh = Path.Combine(payload, "python");
            if (!File.Exists(Path.Combine(fresh, "python.exe")) || !File.Exists(Path.Combine(fresh, "pythonw.exe")))
                throw new InvalidDataException("в комплекте Python нет python.exe/pythonw.exe");

            string target = PythonDir();
            string? old = null;
            if (Directory.Exists(target))
            {
                old = target + ".old-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
                MoveWithRetry(target, old);
            }

            try
            {
                MoveWithRetry(fresh, target);
            }
            catch
            {
                if (old is not null && !Directory.Exists(target)) MoveWithRetry(old, target);
                throw;
            }

            if (old is not null) TryDeleteDirectory(old);
            TryDeleteDirectory(staging);
            log?.Invoke($"Голосовой runtime установлен: {target}");
            return new Result(true, true, "Python для голоса установлен", exe, window);
        }
        catch (OperationCanceledException)
        {
            log?.Invoke("Голосовой runtime: загрузка приостановлена — недокачанные части сохранены.");
            return new Result(false, false, "Загрузка приостановлена", "", "");
        }
        catch (Exception ex)
        {
            log?.Invoke("Голосовой runtime: ошибка — " + ex.Message);
            return new Result(false, false, ex.Message, "", "");
        }
    }

    private static string PayloadPath(string payload, string relative) =>
        Path.Combine(payload, relative.Replace('/', Path.DirectorySeparatorChar));

    private static (string? KitVersion, List<Part> Parts, List<string> Expected, string? Error) ReadLock(string lockPath)
    {
        try
        {
            if (!File.Exists(lockPath)) return (null, new(), new(), "нет runtime-python.lock.json");
            using var doc = JsonDocument.Parse(File.ReadAllText(lockPath, System.Text.Encoding.UTF8));
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return (null, new(), new(), "runtime-python.lock.json не разобран");
            if (!string.Equals(root.TryGetProperty("format", out var f) ? f.GetString() : "", "sia.taskrun.runtime/1", StringComparison.Ordinal))
                return (null, new(), new(), "неизвестный формат runtime-python.lock.json");
            string version = root.TryGetProperty("kit_version", out var v) ? v.GetString() ?? "" : "";
            var parts = new List<Part>();
            if (root.TryGetProperty("parts", out var arr) && arr.ValueKind == JsonValueKind.Array)
            {
                foreach (var p in arr.EnumerateArray())
                {
                    string name = p.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
                    long size = p.TryGetProperty("size", out var sz) && sz.TryGetInt64(out long sv) ? sv : 0;
                    string sha = p.TryGetProperty("sha256", out var h) ? h.GetString() ?? "" : "";
                    string url = p.TryGetProperty("url", out var u) ? u.GetString() ?? "" : "";
                    string fallback = p.TryGetProperty("fallback_url", out var fb) ? fb.GetString() ?? "" : "";
                    if (name.Length == 0 || name.IndexOfAny(new[] { '/', '\\', ':' }) >= 0 || size <= 0 || sha.Length != 64 ||
                        !Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
                        return (null, new(), new(), "в runtime-python.lock.json не закреплена часть комплекта");
                    if (fallback.Length > 0 &&
                        (!Uri.TryCreate(fallback, UriKind.Absolute, out var fallbackUri) || fallbackUri.Scheme != Uri.UriSchemeHttps))
                        return (null, new(), new(), "в runtime-python.lock.json неверный запасной адрес части");
                    parts.Add(new Part(name, size, sha.ToLowerInvariant(), url, fallback.Length > 0 ? fallback : null));
                }
            }
            if (parts.Count == 0) return (null, new(), new(), "в runtime-python.lock.json нет частей комплекта");
            var expected = new List<string>();
            if (root.TryGetProperty("expected", out var exp) && exp.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in exp.EnumerateArray())
                {
                    string value = item.GetString() ?? "";
                    if (value.Length > 0) expected.Add(value);
                }
            }
            if (expected.Count == 0) return (null, new(), new(), "в runtime-python.lock.json не указаны обязательные файлы комплекта");
            return (version.Length > 0 ? version : "python", parts, expected, null);
        }
        catch (Exception ex)
        {
            return (null, new(), new(), "runtime-python.lock.json не прочитан: " + ex.Message);
        }
    }

    private static async Task DownloadPartAsync(
        Part part,
        string path,
        Action<long> onBytes,
        Action<string>? log,
        CancellationToken ct)
    {
        try
        {
            await DownloadPartFromUrlAsync(part, part.Url, path, onBytes, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception primaryError)
        {
            if (string.IsNullOrWhiteSpace(part.FallbackUrl) ||
                string.Equals(part.FallbackUrl, part.Url, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(part.Name + ": основной источник не отдал часть — " + primaryError.Message, primaryError);
            }

            log?.Invoke($"Голосовой runtime: {part.Name} — основной источник не ответил ({primaryError.Message}), пробую запасной склад.");
            try
            {
                await DownloadPartFromUrlAsync(part, part.FallbackUrl, path, onBytes, ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception fallbackError)
            {
                throw new InvalidOperationException(
                    part.Name + ": основной источник — " + primaryError.Message +
                    "; запасной склад — " + fallbackError.Message,
                    fallbackError);
            }
        }
    }

    private static async Task DownloadPartFromUrlAsync(Part part, string url, string path, Action<long> onBytes, CancellationToken ct)
    {
        long existing = File.Exists(path) ? new FileInfo(path).Length : 0;
        if (existing == part.Size) return;
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        if (existing > 0) request.Headers.Range = new RangeHeaderValue(existing, null);
        using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        if (response.StatusCode != HttpStatusCode.OK && response.StatusCode != HttpStatusCode.PartialContent)
            throw new InvalidOperationException($"HTTP {(int)response.StatusCode} для {part.Name}");
        if (existing > 0 && response.StatusCode == HttpStatusCode.OK) existing = 0;

        await using var stream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        await using var file = new FileStream(path, existing > 0 ? FileMode.Append : FileMode.Create,
            FileAccess.Write, FileShare.None, BufferSize, useAsync: true);
        var buffer = new byte[BufferSize];
        long received = existing;
        while (true)
        {
            int read = await stream.ReadAsync(buffer, ct).ConfigureAwait(false);
            if (read <= 0) break;
            await file.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
            received += read;
            onBytes(received);
        }
        await file.FlushAsync(ct).ConfigureAwait(false);
    }

    private static async Task AssembleAsync(IReadOnlyList<Part> parts, string staging, string archive, CancellationToken ct)
    {
        await using var output = File.Create(archive);
        foreach (var part in parts)
        {
            ct.ThrowIfCancellationRequested();
            await using var input = File.OpenRead(Path.Combine(staging, part.Name));
            await input.CopyToAsync(output, BufferSize, ct).ConfigureAwait(false);
        }
    }

    private static void ExtractZipSafely(string archive, string destination)
    {
        Directory.CreateDirectory(destination);
        string prefix = Path.GetFullPath(destination).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        using var zip = ZipFile.OpenRead(archive);
        foreach (var entry in zip.Entries)
        {
            bool dir = entry.FullName.EndsWith('/') || entry.FullName.EndsWith('\\');
            string relative = entry.FullName.Replace('/', Path.DirectorySeparatorChar).TrimEnd(Path.DirectorySeparatorChar);
            string path = Path.GetFullPath(Path.Combine(destination, relative));
            if (!path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("в архиве путь вне папки: " + entry.FullName);
            if (dir)
            {
                Directory.CreateDirectory(path);
                continue;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            entry.ExtractToFile(path, true);
        }
    }

    private static void MoveWithRetry(string source, string destination)
    {
        for (int attempt = 1; ; attempt++)
        {
            try { Directory.Move(source, destination); return; }
            catch (Exception ex) when (attempt < 5 && ex is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(1500);
            }
        }
    }

    private static async Task<string> Sha256Async(string path, CancellationToken ct)
    {
        await using var stream = File.OpenRead(path);
        var hash = await SHA256.HashDataAsync(stream, ct).ConfigureAwait(false);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { }
    }

    private static void TryDeleteDirectory(string path)
    {
        try { if (Directory.Exists(path)) Directory.Delete(path, true); } catch { }
    }
}
