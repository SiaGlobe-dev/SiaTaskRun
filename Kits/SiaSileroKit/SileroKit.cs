/* MIT License · Copyright (c) 2026 Elena Me, SiaGlobe, SiaPLC. Source: http://siaplc.ru · Part of SIA GLOBE Ecosystem. · MANIFEST-CODE-MIT */
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using SiaSileroKit.Ui;

namespace SiaSileroKit;

/// Единственная точка входа для программ: сказать вслух, проверить установку, показать окно «Голос».
public sealed class SileroKit : IDisposable
{
    private readonly SileroOptions _options;
    private readonly SileroEngine _engine;
    private readonly SileroSpeaker _speaker;
    private readonly Action<string> _logSink;
    private IReadOnlyList<string> _speakers = Array.Empty<string>();
    private VoiceWindow? _window;

    public SileroKit(string programId, string? configPath = null)
    {
        _options = SileroOptions.Load(programId, AppContext.BaseDirectory, configPath);
        _logSink = message => Log?.Invoke(message);

        _engine = new SileroEngine(_options, message => _logSink(message));
        _speaker = new SileroSpeaker(_options, _engine, message => _logSink(message));

        _engine.PackageMissingDetected += () => PackageMissingDetected?.Invoke();

        if (_options.ModelUpgraded)
        {
            _logSink("Голос: модель обновлена с v4 на v5_6_ru (так движок по умолчанию).");
        }
    }

    /// Данные кита: всё, что прочитано из config.json программы.
    public SileroOptions Options => _options;

    /// Движок поднят и отвечает.
    public bool Ready => _engine.Ready;

    /// В выбранном Python нет пакета silero-tts — человеку нужна кнопка «Установить голос».
    public bool PackageMissing => _engine.PackageMissing;

    /// Каким Python поднимали движок (для понятных сообщений).
    public string PythonUsed => _engine.PythonUsed;

    /// Голоса, которые предлагает движок (до старта — стандартный набор).
    public IReadOnlyList<string> Speakers => _speakers.Count > 0 ? _speakers : DefaultSpeakers();

    private static IReadOnlyList<string> DefaultSpeakers() =>
        new[] { "aidar", "baya", "eugene", "kseniya", "xenia" };

    /// Журнал программы: одна строка = одно событие.
    public Action<string>? Log { get; set; }

    public event Action<bool>? ReadyChanged;
    public event Action? PackageMissingDetected;

    /// Голос по умолчанию. Меняется из окна и сразу пишется в config.json программы.
    public string Speaker
    {
        get => _options.Speaker;
        set
        {
            if (string.IsNullOrWhiteSpace(value) || value == _options.Speaker) return;
            _options.Speaker = value;
            _options.Save();
            Log?.Invoke($"Голос: выбран «{value}»");
        }
    }

    /// Громкость проигрывания 0…100.
    public int Volume
    {
        get => _options.Volume;
        set
        {
            var v = Math.Clamp(value, 0, 100);
            if (v == _options.Volume) return;
            _options.Volume = v;
            _options.Save();
        }
    }

    /// Поднять движок в фоне (программа зовёт при старте, окно не ждёт).
    public async Task<bool> StartAsync()
    {
        var ok = await _engine.EnsureAsync().ConfigureAwait(false);
        _speakers = _speaker.Speakers(m => _logSink(m));
        ReadyChanged?.Invoke(ok);
        return ok;
    }

    public async Task<bool> RestartAsync()
    {
        var ok = await _engine.RestartAsync().ConfigureAwait(false);
        _speakers = _speaker.Speakers(m => _logSink(m));
        ReadyChanged?.Invoke(ok);
        return ok;
    }

    /// Сказать текст. Никогда не бросает: сбой возвращает причину строкой и пишет её в журнал.
    /// volume — разовая громкость (например, у дела своя); пусто — общая громкость из настроек.
    public async Task<(string Result, string Wav)> SayAsync(string text, int? volume = null, Action<string>? onFileReady = null)
    {
        try
        {
            return await _speaker.SpeakAsync(text, Math.Clamp(volume ?? _options.Volume, 0, 100), onFileReady)
                .ConfigureAwait(false);
        }
        catch (Exception e)
        {
            Log?.Invoke("голос: сбой озвучки — " + e.Message);
            return ("сбой озвучки: " + e.Message, "");
        }
    }

    /// «Выстрелил и забыл»: результат уходит в журнал, вызывающий не ждёт.
    public void Say(string text)
    {
        _ = Task.Run(async () =>
        {
            var (result, _) = await SayAsync(text).ConfigureAwait(false);
            if (result != "сказано") Log?.Invoke("голос: " + result);
        });
    }

    /// Проверка голоса: проговаривает текущее время — так слышно, что голос создан и говорит то, что надо.
    public async Task<string> TestAsync()
    {
        var now = DateTime.Now;
        var phrase = $"Проверка голоса. Сейчас {now:HH} часов {now:mm} минут.";
        Log?.Invoke("Проверка голоса: " + phrase);
        var (result, wav) = await SayAsync(phrase).ConfigureAwait(false);
        var line = $"Проверка голоса: {result}" + (wav.Length > 0 ? $", файл {Path.GetFileName(wav)}" : "");
        Log?.Invoke(line);
        return line;
    }

    /// Поставить пакет silero-tts в тот Python, которым пользуется программа.
    public Task<bool> InstallPackageAsync()
    {
        return SileroInstaller.InstallPackageAsync(_engine, _options, message => _logSink(message));
    }

    /// Указать Python вручную: папка (C:\python314) или сам python.exe.
    /// Сохраняем в config.json программы и гасим движок — он поднимется заново
    /// уже на этом Python. Возвращает путь или null, если там нет python.exe.
    public string? SetPythonPath(string path)
    {
        var normalized = PythonLocator.Normalize(path);
        if (normalized is null)
        {
            Log?.Invoke($"Голос: по пути «{(path ?? "").Trim()}» нет python.exe");
            return null;
        }

        _options.Python = normalized;
        _options.Save();
        Log?.Invoke($"Голос: выбран Python — {normalized}");

        // Движок работал на старом Python — перезапустится на новом при следующей озвучке.
        try { _engine.Stop(); } catch { }

        return normalized;
    }

    /// Открыть официальную страницу загрузки Python с подсказкой про PATH и pip.
    public void OpenPythonDownload()
    {
        SileroInstaller.OpenDownloadPage(_options.PythonUrl, message => _logSink(message));
    }

    /// Последний снимок проверок (может быть пустым, если ещё не проверяли).
    public SileroDiagnostics Diagnostics { get; private set; } = new();

    /// Четыре проверки: Python, пакет голоса, движок, модель на диске.
    public async Task<SileroDiagnostics> CheckAsync()
    {
        var o = _options;
        var enginePort = o.EnginePort;

        var diag = await Task.Run(() =>
        {
            var python = PythonLocator.Resolve(o.Python);
            var version = python is null ? "" : PythonLocator.Version(python);
            var runs = python is not null && version.Length > 0;
            var package = runs && PythonLocator.PackagePresent(python!);

            var inPath = PythonLocator.PythonInPath();
            var two = runs && inPath.Length > 0 && !string.Equals(
                Path.GetFullPath(python!), Path.GetFullPath(inPath), StringComparison.OrdinalIgnoreCase);

            var (files, sizeMb) = PythonLocator.ModelsOnDisk(o.ModelsDirFull);
            var modelOnDisk = PythonLocator.ModelMatches(files, o.Model) || files.Count > 0;

            return new SileroDiagnostics
            {
                PythonPath = python ?? "",
                PythonVersion = version,
                PythonRuns = runs,
                PackagePresent = package,
                EngineAlive = SileroEngine.PortOpen(enginePort),
                EngineModel = _engine.Model,
                ModelOnDisk = modelOnDisk,
                ModelSizeMb = sizeMb,
                PythonInPath = inPath,
                TwoPythons = two,
                ModelsDir = o.ModelsDirFull,
                EngineDir = o.EngineDirFull,
                CacheDir = o.CacheDirFull
            };
        }).ConfigureAwait(false);

        Diagnostics = diag;
        if (diag.TwoPythons)
        {
            Log?.Invoke($"Голос: на ПК два Python — выбранный «{diag.PythonPath}», в PATH «{diag.PythonInPath}».");
        }
        return diag;
    }

    /// Сколько занимает кэш озвучек, МБ.
    public double CacheSizeMb() => _speaker.CacheSizeMb();

    /// Удалить старые озвучки из кэша. keepDays = 0 — удалить всё.
    public int ClearCache(int keepDays)
    {
        var deleted = _speaker.ClearCache(keepDays);
        Log?.Invoke($"Голос: чистка кэша — удалено файлов: {deleted}");
        return deleted;
    }

    /// Погасить движок (программа зовёт при выходе).
    public void Stop() => _engine.Stop();

    /// Показать окно «Голос»: единственный экран кита, открывается иконкой 🎤 в шапке программы.
    public void ShowVoiceWindow(Window owner)
    {
        try
        {
            if (_window is { IsVisible: true })
            {
                _window.Activate();
                return;
            }

            Log?.Invoke("окно «Голос»: создаю…");
            var window = new VoiceWindow(this);
            _window = window;
            window.Closed += (_, _) => _window = null;

            // Владелец нужен, чтобы окно не ушло под программу. Если главное окно спрятано
            // в трей — показываем окно самостоятельно, иначе оно молча не появится.
            if (owner is { IsVisible: true })
            {
                Log?.Invoke("окно «Голос»: показываю поверх окна программы");
                window.Show(owner);
            }
            else
            {
                Log?.Invoke("окно «Голос»: показываю отдельным окном (главное окно спрятано)");
                window.Show();
            }
            window.WindowState = WindowState.Maximized;
            window.Activate();
            Log?.Invoke($"окно «Голос»: видно={window.IsVisible}, состояние={window.WindowState}, размер={window.Bounds.Width:0}×{window.Bounds.Height:0}");
        }
        catch (Exception e)
        {
            Log?.Invoke("окно «Голос»: не открылось — " + e);
        }
    }

    public void Dispose()
    {
        try { _window?.Close(); } catch { }
        _speaker.Dispose();
        _engine.Dispose();
    }
}
