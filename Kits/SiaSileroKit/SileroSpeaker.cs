/* MIT License · Copyright (c) 2026 Elena Me, SiaGlobe, SiaPLC. Source: http://siaplc.ru · Part of SIA GLOBE Ecosystem. · MANIFEST-CODE-MIT */
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NAudio.Wave;

namespace SiaSileroKit;

/// Синтез и проигрывание: кэш WAV, запрос к движку, вывод в колонки.
internal sealed class SileroSpeaker
{
    private readonly SileroOptions _o;
    private readonly SileroEngine _engine;
    private readonly Action<string> _log;
    private readonly SemaphoreSlim _synth = new(1, 1);
    private readonly System.Net.Http.HttpClient _http = new() { Timeout = TimeSpan.FromMinutes(5) };

    public SileroSpeaker(SileroOptions options, SileroEngine engine, Action<string> log)
    {
        _o = options;
        _engine = engine;
        _log = log;
    }

    private string BaseUrl => $"http://127.0.0.1:{_o.EnginePort}";

    /// Сказать текст: из кэша или синтезом, затем проиграть.
    public async Task<(string Result, string Wav)> SpeakAsync(string text, int volume, Action<string>? onFileReady)
    {
        var clean = (text ?? "").Trim();
        _log($"голос: запрос озвучки, {clean.Length} символов, громкость {volume}");
        if (clean.Length == 0) return ("нечего говорить", "");
        if (volume <= 0) return ("громкость 0", "");

        if (!_engine.Ready && !await _engine.EnsureAsync().ConfigureAwait(false))
        {
            return ("голос не готов: движок Silero не запустился", "");
        }

        var wav = await WavForAsync(clean).ConfigureAwait(false);
        if (wav is null) return ("синтез не удался", "");

        try
        {
            onFileReady?.Invoke(wav);
            _log($"голос: проигрываю «{Path.GetFileName(wav)}»");
            await PlayAsync(wav, volume).ConfigureAwait(false);
            _log($"голос: проиграно «{Path.GetFileName(wav)}»");
            return ("сказано", wav);
        }
        catch (Exception e)
        {
            _log("голос: не удалось проиграть — " + e.Message);
            return ("не удалось проиграть: " + e.Message, "");
        }
    }

    /// Готовый WAV по тексту: кэш по хэшу, иначе синтез через движок.
    public async Task<string?> WavForAsync(string text)
    {
        if (_engine.PackageMissing) return null;   // уже знаем: в Python нет silero-tts

        var dir = _o.CacheDirFull;
        try { Directory.CreateDirectory(dir); } catch { }

        var path = Path.Combine(dir, HashKey(text) + ".wav");
        if (File.Exists(path))
        {
            _log($"голос: беру из кэша «{Path.GetFileName(path)}»");
            return path;
        }

        // Движок синтезирует по одному запросу: параллельные обращения его подвешивают.
        await _synth.WaitAsync().ConfigureAwait(false);
        try
        {
            var body = System.Text.Json.JsonSerializer.Serialize(new
            {
                text,
                speaker = _o.Speaker,
                rate = _o.Rate,
                model = _o.Model
            });
            _log($"голос: синтез через движок на порту {_o.EnginePort}, голос {_o.Speaker}");

            for (var attempt = 1; attempt <= 3; attempt++)
            {
                try
                {
                    using var content = new StringContent(body, Encoding.UTF8, "application/json");
                    using var resp = await _http.PostAsync(BaseUrl + "/api/tts", content).ConfigureAwait(false);
                    if (!resp.IsSuccessStatusCode)
                    {
                        // Причина важнее кода: движок присылает {"error": "..."} — пишем её в журнал.
                        var why = "";
                        try { why = (await resp.Content.ReadAsStringAsync().ConfigureAwait(false)).Trim(); } catch { }
                        if (why.Length > 400) why = why[..400];
                        _log($"голос: движок ответил {(int)resp.StatusCode} (попытка {attempt})" + (why.Length > 0 ? $" — {why}" : ""));

                        if (why.Contains("silero_tts", StringComparison.OrdinalIgnoreCase) ||
                            why.Contains("No module named", StringComparison.OrdinalIgnoreCase))
                        {
                            // Пакета нет — дальше стучаться нет смысла, человеку нужна команда установки.
                            _engine.MarkPackageMissing();
                            var python = string.IsNullOrWhiteSpace(_engine.PythonUsed) ? "python" : _engine.PythonUsed;
                            _log($"голос: в этом Python нет пакета silero-tts. Установите один раз: {python} -m pip install silero-tts");
                            return null;
                        }

                        await Task.Delay(1500 * attempt).ConfigureAwait(false);
                        continue;
                    }

                    var bytes = await resp.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                    if (bytes.Length < 100)
                    {
                        _log($"голос: движок вернул пустой ответ ({bytes.Length} байт)");
                        return null;
                    }
                    await File.WriteAllBytesAsync(path, bytes).ConfigureAwait(false);
                    _log($"голос: файл создан «{Path.GetFileName(path)}», {bytes.Length} байт");
                    return path;
                }
                catch (Exception e)
                {
                    _log($"голос: попытка {attempt} не удалась — {e.Message}");
                    if (attempt < 3) await Task.Delay(1500 * attempt).ConfigureAwait(false);
                }
            }
            return null;
        }
        finally
        {
            _synth.Release();
        }
    }

    /// Проиграть WAV в колонки. Громкость 0…100 — как в микшере для одной программы.
    private static async Task PlayAsync(string wavPath, int volume)
    {
        var tcs = new TaskCompletionSource();
        await using var fs = File.OpenRead(wavPath);
        using var reader = new WaveFileReader(fs);
        using var output = new WaveOutEvent { Volume = Math.Clamp(volume / 100f, 0f, 1f) };
        output.Init(reader);
        output.PlaybackStopped += (_, _) => tcs.TrySetResult();
        output.Play();
        await tcs.Task.ConfigureAwait(false);
    }

    /// Ключ кэша: один и тот же текст с тем же голосом второй раз не синтезируется.
    private string HashKey(string text)
    {
        var raw = $"{text}|{_o.Speaker}|{_o.Rate}|{_o.Model}";
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(raw));
        return Convert.ToHexString(hash)[..16].ToLowerInvariant();
    }

    /// Список голосов из движка (или стандартный набор, если движок ещё не поднят).
    public IReadOnlyList<string> Speakers(Action<string>? log = null)
    {
        var known = new List<string> { "aidar", "baya", "kseniya", "xenia", "eugene" };
        try
        {
            using var http = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(3) };
            var json = http.GetStringAsync(BaseUrl + "/api/info").GetAwaiter().GetResult();
            using var doc = System.Text.Json.JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("speakers", out var sp) && sp.ValueKind == System.Text.Json.JsonValueKind.Array)
            {
                var list = new List<string>();
                foreach (var item in sp.EnumerateArray())
                {
                    var name = item.GetString();
                    if (!string.IsNullOrWhiteSpace(name)) list.Add(name!);
                }
                if (list.Count > 0) return list.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList();
            }
        }
        catch (Exception e)
        {
            log?.Invoke("голос: список голосов не получен — " + e.Message);
        }
        return known;
    }

    /// Удалить старые WAV из кэша. Возвращает, сколько файлов удалено.
    public int ClearCache(int keepDays)
    {
        var deleted = 0;
        try
        {
            var dir = _o.CacheDirFull;
            if (!Directory.Exists(dir)) return 0;
            var older = DateTime.UtcNow.AddDays(-Math.Max(0, keepDays));
            foreach (var f in Directory.GetFiles(dir, "*.wav"))
            {
                try
                {
                    if (keepDays > 0 && File.GetLastWriteTimeUtc(f) >= older) continue;
                    File.Delete(f);
                    deleted++;
                }
                catch { }
            }
        }
        catch { }
        return deleted;
    }

    /// Сколько сейчас занимает кэш (МБ) — показываем в окне.
    public double CacheSizeMb()
    {
        try
        {
            var dir = _o.CacheDirFull;
            if (!Directory.Exists(dir)) return 0;
            var bytes = Directory.GetFiles(dir, "*.wav").Sum(f => new FileInfo(f).Length);
            return Math.Round(bytes / 1024d / 1024d, 1);
        }
        catch { return 0; }
    }

    public void Dispose() => _http.Dispose();
}
