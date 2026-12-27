/* MIT License · Copyright (c) 2026 Elena Me, SiaGlobe, SiaPLC. Source: http://siaplc.ru · Part of SIA GLOBE Ecosystem. · MANIFEST-CODE-MIT */
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Input;
using Avalonia.Media;
using Avalonia.Threading;
using SiaTaskRun.Models;
using SiaTaskRun.Services;

namespace SiaTaskRun.ViewModels;

/// Строка списка «Мой день»: дело + его состояние в этом запуске.
public sealed class TaskRow : INotifyPropertyChanged
{
    public TaskItem Task { get; }
    public TaskRuntime Rt { get; } = new();

    public TaskRow(TaskItem task) => Task = task;

    public string Id => Task.TaskId;
    public string Title => string.IsNullOrWhiteSpace(Task.Visuals.Title) ? Task.TaskId : Task.Visuals.Title;
    public string Icon => StandardIcons.Normalize(Task.Visuals.Icon);
    public Localizer Loc => Localizer.Instance;
    public Color Accent => Color.TryParse(Task.Visuals.ThemeColor, out var c) ? c : Color.Parse("#7C3AED");

    /// Тот же цвет, но кистью: биндинг не тянет Color в IBrush, поэтому отдаём готовую кисть.
    /// Она красит и время, и векторный значок дела.
    public IBrush AccentBrush => new SolidColorBrush(Accent);

    public string TimeLabel => Task.Trigger.Type switch
    {
        "boot" => Loc["time.boot"],
        "manual" => Loc["time.manual"],
        "complex_schedule" => (Task.Trigger.Hours.FirstOrDefault() ?? "12:00"),
        _ => Task.Trigger.Time ?? "--:--"
    };

    public string WhenLabel
    {
        get
        {
            var t = Task.Trigger;
            return t.Type switch
            {
                "boot" => Loc["when.boot"],
                "manual" => Loc["when.manual"],
                "daily" => Loc.Format("when.daily_fmt", t.Time),
                "weekly" => Loc.Format("when.weekly_fmt", LocalizedDays(t.Days), t.Time),
                "complex_schedule" =>
                    Loc.Format("when.period_fmt", t.DateRange.StartDay, t.DateRange.EndDay, string.Join(", ", t.Hours)),
                _ => t.Type
            };
        }
    }

    private static string LocalizedDays(IEnumerable<string> codes)
    {
        var list = new List<string>();
        foreach (var code in codes)
        {
            string key = "day." + code.ToLowerInvariant();
            list.Add(Localizer.Instance[key]);
        }
        return string.Join(", ", list);
    }

    private string _countdown = "";
    public string Countdown
    {
        get => _countdown;
        set { _countdown = value; Notify(); }
    }

    private string _status = "По плану";
    public string Status
    {
        get => _status;
        set { _status = value; Notify(); Notify(nameof(StatusColor)); Notify(nameof(StatusText)); }
    }

    public string StatusText => Status switch
    {
        "На паузе" => Loc["status.paused"],
        "Напоминание" => Loc["status.reminder"],
        "Отложено" => Loc["status.snoozed"],
        "Ошибка" => Loc["status.error"],
        _ => Loc["status.plan"]
    };

    public IBrush StatusColor => Status switch
    {
        "На паузе" => Brushes.Gray,
        "Напоминание" => Brushes.Orange,
        "Отложено" => Brushes.SteelBlue,
        "Ошибка" => Brushes.Firebrick,
        _ => Brushes.SeaGreen
    };


    /// Кнопка «↩ По плану» нужна всегда, когда дело «не по плану»: идёт цикл повторов,
    /// висит тишина «хватит на час» или отложен разовый запуск. Одно нажатие возвращает всё.
    public bool ShowPlanReset
    {
        get
        {
            if (Rt.ReminderActive) return true;
            var now = DateTime.Now;
            if (Rt.MutedUntil is { } mute && mute > now) return true;
            if (Rt.SnoozeUntil is { } snooze && snooze > now) return true;
            return false;
        }
    }

    private bool _planResetShown;
    public void SyncPlanReset()
    {
        var now = ShowPlanReset;
        if (now == _planResetShown) return;
        _planResetShown = now;
        Notify(nameof(ShowPlanReset));
    }

    public string LastMessage
    {
        get => Rt.LastMessage;
        set { Rt.LastMessage = value; Notify(); }
    }

    /// Файлы, которые запускает дело — только ИМЕНА, без папок.
    /// Так в списке сразу видно: «SiaTaskClock.exe, SiaNumLockOn.exe».
    public string FilesLine => string.Join(", ", Task.Actions
        .Where(a => !string.IsNullOrWhiteSpace(a.ScriptPath))
        .Select(a => System.IO.Path.GetFileName(a.ScriptPath!))
        .Where(n => !string.IsNullOrWhiteSpace(n))
        .Distinct());

    public bool HasFiles => FilesLine.Length > 0;

    public string ReminderLine => Task.Reminder.Enabled
        ? Loc.Format("reminder.line_fmt", Task.Reminder.IntervalValue, UnitWord(), Rt.RemindDone)
        : "";

    private string UnitWord() => Task.Reminder.IntervalType switch
    {
        "seconds" => Loc["unit.sec"],
        "hours" => Loc["unit.hour"],
        _ => Loc["unit.min"]
    };

    public bool Enabled
    {
        get => Task.Enabled;
        set
        {
            if (Task.Enabled == value) return;
            Task.Enabled = value;
            Notify();
            Notify(nameof(IsSelected));
            Notify(nameof(Status));
        }
    }

    /// <summary>Активное дело выделяется штатной рамкой SiaThemeCard.IsSelected / .selected; пауза — нет.</summary>
    public bool IsSelected => Enabled;

    public void RefreshAll()
    {
        Notify(nameof(TimeLabel));
        Notify(nameof(WhenLabel));
        Notify(nameof(Title));
        Notify(nameof(Icon));
        Notify(nameof(Accent));
        Notify(nameof(AccentBrush));
        Notify(nameof(StatusText));
        Notify(nameof(ReminderLine));
        Notify(nameof(FilesLine));
        Notify(nameof(HasFiles));
        Notify(nameof(Enabled));
        Notify(nameof(IsSelected));
        Notify(nameof(StatusColor));
        SyncPlanReset();
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void Notify([CallerMemberName] string? p = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(p));
}

public sealed partial class MainViewModel : INotifyPropertyChanged
{
    private readonly string _dir;
    private readonly string _configPath;
    private JsonObject _config = new();

    // Озвучка живёт в ките SiaSileroKit: движок, кэш, установка пакета и окно «Голос».
    private readonly SiaSileroKit.SileroKit _voice;
    private readonly ApiServer _api;
    /// Когда каждое дело объявляли в последний раз: защита от двойного голоса.
    private readonly Dictionary<string, DateTime> _lastRunAt = new();

    private readonly DispatcherTimer _timer;
    private string _journalPath = "";
    private int _backgroundStarted;

    public ObservableCollection<TaskRow> Rows { get; } = new();
    /// Полный журнал без фильтра (для API и файла).

    public MainViewModel()
    {
        _dir = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar);
        _configPath = Path.Combine(_dir, "config.json");
        // Журнал — один файл SiaTaskRun.log рядом с exe (старый вложенный переносится Program).
        _journalPath = Path.Combine(_dir, "SiaTaskRun.log");
        // Старые установки держали Python/модели рядом с EXE. Перенос — тяжёлая
        // файловая операция, особенно между разными томами. В конструкторе UI-потока
        // её больше нет: EnsureAsync выполнит миграцию в фоне после появления окна/трея.
        Program.WriteLog("ДАННЫЕ 1/7: legacy runtime отложен в фоновую проверку Python (UI не ждёт перенос) — OK");

        Program.WriteLog("ДАННЫЕ 2/7: чтение config.json — начало");
        try { LoadConfig(); }
        catch (Exception error) { Program.WriteLog("ОШИБКА [ДАННЫЕ 2/7 config.json]: " + error); throw; }
        Program.WriteLog("ДАННЫЕ 2/7: config.json — OK");

        Program.WriteLog("ДАННЫЕ 3/7: чтение tasks.json — начало");
        try { LoadTasks(); }
        catch (Exception error) { Program.WriteLog("ОШИБКА [ДАННЫЕ 3/7 tasks.json]: " + error); throw; }
        Program.WriteLog($"ДАННЫЕ 3/7: tasks.json — OK, дел {Rows.Count}");

        // Кит читает свой блок "voice" из config.json сам и пишет туда же выбор голоса.
        Program.WriteLog("ДАННЫЕ 4/7: создание SileroKit (только объект, движок ещё не запускается)");
        try { _voice = new SiaSileroKit.SileroKit(ProgramName) { Log = Append }; }
        catch (Exception error) { Program.WriteLog("ОШИБКА [ДАННЫЕ 4/7 SileroKit]: " + error); throw; }
        Program.WriteLog("ДАННЫЕ 4/7: SileroKit создан — OK");

        Program.WriteLog("ДАННЫЕ 5/7: таймер расписания 1 с");
        try
        {
            _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _timer.Tick += (_, _) => Tick();
            _timer.Start();
        }
        catch (Exception error) { Program.WriteLog("ОШИБКА [ДАННЫЕ 5/7 таймер]: " + error); throw; }
        Program.WriteLog("ДАННЫЕ 5/7: таймер — OK");

        Program.WriteLog("ДАННЫЕ 6/7: локальный API");
        try
        {
            _api = new ApiServer(this, Num(_config["port"], 48899));
            _api.Start();
        }
        catch (Exception error) { Program.WriteLog("ОШИБКА [ДАННЫЕ 6/7 API]: " + error); throw; }
        Program.WriteLog("ДАННЫЕ 6/7: локальный API — OK");

        // Голос, Python, torch и модели запускаются только после появления окна/трея:
        // App вызывает StartBackgroundStartup() из DispatcherPriority.ApplicationIdle.

        // Движок сказал, что в Python нет silero-tts — человеку это видно в окне «Голос» (иконка 🎤).
        Program.WriteLog("ДАННЫЕ 7/7: подписки и таймер задач при включении ПК");
        try
        {
            _voice.PackageMissingDetected += () => Dispatcher.UIThread.Post(() =>
                Append("Голос: в Python нет пакета silero-tts. Откройте окно «Голос» (кнопка справа от шестерёнки) и нажмите «Установить голос»."));

            // Задачи «при включении ПК» срабатывают один раз, когда программа поднялась.
            var boot = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
            boot.Tick += (_, _) =>
            {
                boot.Stop();
                foreach (var row in Rows.Where(r => r.Task.Trigger.Type == "boot" && r.Task.Enabled).ToList())
                {
                    _ = RunActionsAsync(row, row.Title, "при включении ПК");
                    row.Rt.LastFired = DateTime.Now;
                }
            };
            boot.Start();
        }
        catch (Exception error) { Program.WriteLog("ОШИБКА [ДАННЫЕ 7/7 подписки]: " + error); throw; }
        Program.WriteLog("ДАННЫЕ 7/7: подписки и таймер задач — OK; голос отложен до окна/трея");
    }

    /// Окно уже готово: только теперь в фоне проверяем курс, Python/модели и запускаем движок.
    /// Тяжёлые синхронные участки уходят в Task.Run, чтобы UI не замирал ни на одном старте.
    public void StartBackgroundStartup()
    {
        if (System.Threading.Interlocked.Exchange(ref _backgroundStarted, 1) != 0) return;
        Program.WriteLog($"ФОН: старт инициализации голоса и курса валют (UI уже готов, {Program.StartupMilliseconds} мс)");
        try { _ = StartVoiceAsync(); }
        catch (Exception error)
        {
            Program.WriteLog("ОШИБКА [ФОН: постановка голосовой задачи]: " + error);
        }
        _ = Task.Run(async () =>
        {
            Program.WriteLog("ФОН [курс валют]: проверка — начало");
            try
            {
                await ExchangeRate.EnsureFreshAsync(Append).ConfigureAwait(false);
                Program.WriteLog("ФОН [курс валют]: проверка — OK");
            }
            catch (Exception error) { Program.WriteLog("ОШИБКА [ФОН [курс валют]]: " + error); }
        });
    }

    /// Сначала модели из Sia Store (или проверка уже скачанных), затем движок Silero.
    /// Запускается только из StartBackgroundStartup; ни один этап не выполняется в UI-потоке.
    private async Task StartVoiceAsync()
    {
        var sw = Stopwatch.StartNew();
        Program.WriteLog("ФОН 1/4 [Python runtime]: проверка/установка — начало");
        VoiceRuntimeStore.Result runtime;
        try
        {
            // Python с Torch и silero-tts — отдельный комплект Sia Store, не часть ZIP.
            // Первый запуск скачивает его с докачкой и проверкой SHA-256.
            runtime = await Task.Run(() => VoiceRuntimeStore.EnsureAsync(_dir, Append)).ConfigureAwait(true);
            Program.WriteLog($"ФОН 1/4 [Python runtime]: OK — {runtime.Message}");
        }
        catch (Exception error)
        {
            Append("Голос: не удалось проверить Python — " + error.Message);
            Program.WriteLog("ОШИБКА [ФОН 1/4 Python runtime]: " + error);
            Program.WriteLog($"ИТОГ ФОНА: остановлен на Python runtime через {sw.Elapsed.TotalSeconds:F1} с; движок не запускался");
            return;
        }
        Program.WriteLog("ФОН 2/4 [применение путей Python и config]: начало");
        if (runtime.Ok)
        {
            try
            {
                UseInstalledVoiceRuntime(runtime);
                Program.WriteLog("ФОН 2/4 [пути Python/config]: OK");
            }
            catch (Exception error)
            {
                Append("Голос: пути Python не применились — " + error.Message);
                Program.WriteLog("ОШИБКА [ФОН 2/4 пути Python/config]: " + error);
            }
        }
        else
        {
            Append("Голос: Python для голоса пока не установлен — " + runtime.Message);
            Program.WriteLog("ФОН 2/4 [пути Python/config]: пропущено — Python не установлен");
        }

        Program.WriteLog("ФОН 3/4 [модели Silero]: проверка/загрузка — начало");
        try
        {
            await Task.Run(() => SileroModelStore.EnsureAsync(_voice.Options.ModelsDirFull, _voice.Options.Model, Append)).ConfigureAwait(true);
            Program.WriteLog("ФОН 3/4 [модели Silero]: OK");
        }
        catch (Exception error)
        {
            Append("Модели голоса: не удалось скачать из Sia Store — " + error.Message);
            Program.WriteLog("ОШИБКА [ФОН 3/4 модели Silero]: " + error);
        }
        Program.WriteLog("ФОН 4/4 [движок Silero]: запуск — начало");
        bool voiceOk = false;
        try
        {
            voiceOk = await Task.Run(() => _voice.StartAsync()).ConfigureAwait(true);
            Program.WriteLog($"ФОН 4/4 [движок Silero]: {(voiceOk ? "OK — готов" : "ОШИБКА — не готов")}");
        }
        catch (Exception error)
        {
            Append("Голос: движок не запустился — " + error.Message);
            Program.WriteLog("ОШИБКА [ФОН 4/4 движок Silero]: " + error);
        }
        Program.WriteLog($"ИТОГ ФОНА: завершено за {sw.Elapsed.TotalSeconds:F1} с; движок {(voiceOk ? "готов" : "не готов")}");
    }

    /// <summary>Прописать скачанный runtime и для голоса, и для Python-скриптов заданий.</summary>
    private void UseInstalledVoiceRuntime(VoiceRuntimeStore.Result runtime)
    {
        string py = runtime.PythonExe;
        string pyw = runtime.PythonWindowExe;
        bool changed = !string.Equals(Str(_config["python"]), py, StringComparison.OrdinalIgnoreCase);
        _config["python"] = py;
        if (_config["voice"] is JsonObject voice)
        {
            changed |= !string.Equals(Str(voice["python"]), pyw, StringComparison.OrdinalIgnoreCase);
            voice["python"] = pyw;
        }

        if (changed) SaveConfig();
        if (!string.Equals(_voice.Options.Python, pyw, StringComparison.OrdinalIgnoreCase))
        {
            _voice.SetPythonPath(pyw);
        }
    }

    // ------------------------------ паспорт ------------------------------

    public string Version =>
        typeof(MainViewModel).Assembly
            .GetCustomAttribute<System.Reflection.AssemblyInformationalVersionAttribute>()?.InformationalVersion?
            .Split('+')[0] ?? "0.0.1";

    public string ProgramName => "SiaTaskRun";

    private void LoadConfig()
    {
        try
        {
            if (File.Exists(_configPath))
            {
                if (JsonNode.Parse(File.ReadAllText(_configPath, Encoding.UTF8)) is JsonObject o)
                {
                    foreach (var kv in o) _config[kv.Key] = kv.Value?.DeepClone();
                }
            }
        }
        catch { }
        _config["port"] ??= 48899;
        _config["volume"] ??= 100;
        _config["toast_width"] ??= 840;
        _config["toast_scale"] ??= 1.0;
        _config["toast_seconds"] ??= 5;

        var voice = _config["voice"] as JsonObject;
        if (voice is null)
        {
            voice = new JsonObject();
            _config["voice"] = voice;
        }
        voice["engine_port"] ??= 8111;
        voice["engine_dir"] ??= "voice\\Engine";
        voice["python"] ??= "";
        voice["speaker"] ??= "baya";
        voice["model"] ??= "v5_6_ru";
        voice["rate"] ??= 48000;

        // Скачанные runtime, голосовые модели и кэш голоса живут в общем каталоге данных,
        // а не рядом с программой. Путь моделей и кэша всегда ведёт в этот каталог.
        bool layoutChanged = false;
        var modelsDir = VoiceRuntimeStore.ModelsDir();
        var voiceCache = VoiceRuntimeStore.CacheDir();
        if (!string.Equals(Str(voice["models_dir"]), modelsDir, StringComparison.OrdinalIgnoreCase))
        {
            voice["models_dir"] = modelsDir;
            layoutChanged = true;
        }
        if (!string.Equals(Str(voice["cache_dir"]), voiceCache, StringComparison.OrdinalIgnoreCase))
        {
            voice["cache_dir"] = voiceCache;
            layoutChanged = true;
        }

        var runtimePython = VoiceRuntimeStore.PythonExe();
        var runtimeWindow = VoiceRuntimeStore.PythonWindowExe();
        if (File.Exists(runtimePython))
        {
            var currentPython = Str(_config["python"]);
            if (currentPython.Length == 0 || !File.Exists(currentPython) || IsProgramPath(currentPython))
            {
                _config["python"] = runtimePython;
                layoutChanged = true;
            }
            var currentVoicePython = Str(voice["python"]);
            if (currentVoicePython.Length == 0 || !File.Exists(currentVoicePython) || IsProgramPath(currentVoicePython))
            {
                voice["python"] = File.Exists(runtimeWindow) ? runtimeWindow : runtimePython;
                layoutChanged = true;
            }
        }

        // Старые config.json (в том числе на других ПК) хранят v4_ru — поднимаем до v5_6_ru.
        if (string.Equals(Str(voice["model"]), "v4_ru", StringComparison.OrdinalIgnoreCase))
        {
            voice["model"] = "v5_6_ru";
            Append("Голос: модель обновлена с v4_ru на v5_6_ru (как принято в экосистеме).");
            SaveConfig();
        }

        // Первый запуск на новом компьютере: паспорт программы должен появиться на месте (директива 30).
        if (!File.Exists(_configPath) || layoutChanged) SaveConfig();
    }

    public void SaveConfig()
    {
        try
        {
            File.WriteAllText(_configPath, _config.ToJsonString(new JsonSerializerOptions { WriteIndented = true }),
                new UTF8Encoding(false));
        }
        catch { }
    }

    private static string Str(JsonNode? n) => n?.GetValue<string>() ?? "";

    private bool IsProgramPath(string path)
    {
        try
        {
            string full = Path.GetFullPath(path);
            string dir = Path.GetFullPath(_dir).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            return full.StartsWith(dir, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }
    private static int Num(JsonNode? n, int fallback)
    {
        try { return n?.GetValue<int>() ?? fallback; } catch { return fallback; }
    }

    /// Порт API — из данных (config.json), а не строкой в коде.
    public int Port => Num(_config["port"], 48899);

    public int Volume    {
        get => Num(_config["volume"], 100);
        set
        {
            _config["volume"] = value;
            OnPropertyChanged();
            SaveConfig();
        }
    }

    /// Ширина окна уведомления (плашки). Подстраивает человек в редакторе дела.
    public int ToastWidth
    {
        get => Num(_config["toast_width"], 840);
        set
        {
            var v = Math.Clamp(value, 400, 1800);
            if (v == ToastWidth) return;
            _config["toast_width"] = v;
            OnPropertyChanged();
            SaveConfig();
        }
    }

    /// Сколько секунд плашка висит на экране. Человек ставит сам в редакторе дела:
    /// по умолчанию 5 секунд — успеть прочитать, но не мешать работе.
    public int ToastSeconds
    {
        get => Num(_config["toast_seconds"], 5);
        set
        {
            var v = Math.Clamp(value, 1, 300);
            if (v == ToastSeconds) return;
            _config["toast_seconds"] = v;
            OnPropertyChanged();
            SaveConfig();
        }
    }

    public void AdjustToastSeconds(int delta) => ToastSeconds += delta;

    /// Масштаб содержимого плашки: человек сам решает, насколько крупным будет окно уведомления.
    /// 1.0 — как задумано по размеру шрифта; 0.5 — вдвое мельче; до 2.0 — вдвое крупнее.
    public double ToastScaleUser
    {
        get
        {
            try { return Math.Clamp(_config["toast_scale"]?.GetValue<double>() ?? 1.0, 0.4, 2.0); }
            catch { return 1.0; }
        }
        set
        {
            var v = Math.Round(Math.Clamp(value, 0.4, 2.0), 2);
            if (Math.Abs(v - ToastScaleUser) < 0.001) return;
            _config["toast_scale"] = v;
            OnPropertyChanged();
            OnPropertyChanged(nameof(ToastScaleText));
            SaveConfig();
        }
    }

    // Между «−» и «+» — только число и процент, как у кнопок шрифта и масштаба в шапке.
    public string ToastScaleText => $"{ToastScaleUser * 100:0}%";

    public void AdjustToastScale(double delta) => ToastScaleUser += delta;

    public void AdjustToastWidth(int delta) => ToastWidth += delta;

    public void ResetToastSize()
    {
        _config["toast_width"] = 840;
        _config["toast_scale"] = 1.0;
        _config["toast_seconds"] = 5;
        OnPropertyChanged(nameof(ToastWidth));
        OnPropertyChanged(nameof(ToastScaleUser));
        OnPropertyChanged(nameof(ToastScaleText));
        OnPropertyChanged(nameof(ToastSeconds));
        SaveConfig();
    }

    // ------------------------------ задачи ------------------------------

    public int TotalCount => Rows.Count;
    public int ActiveCount => Rows.Count(r => r.Task.Enabled);
    public string CounterText => Localizer.Instance.Format("main.counter_fmt", TotalCount, ActiveCount);

    private void LoadTasks()
    {
        var tasks = TaskStore.Load(_dir);

        // Первый запуск: забираем дела из SiaTaskRun, если она есть рядом.
        if (tasks.Count == 0)
        {
            var import = Str(_config["import_from"]);
            if (import.Length > 0)
            {
                var added = TaskStore.ImportFrom(import, _dir, tasks);
                if (added > 0) Append($"Перенесено дел из SiaTaskRun: {added}");
            }
        }

        foreach (var t in tasks) Rows.Add(new TaskRow(t));
        foreach (var r in Rows) r.Status = r.Task.Enabled ? "По плану" : "На паузе";
        OnPropertyChanged(nameof(CounterText));
        OnPropertyChanged(nameof(TotalCount));
        OnPropertyChanged(nameof(ActiveCount));
    }

    public void SaveTasks()
    {
        TaskStore.Save(_dir, Rows.Select(r => r.Task));
    }

    // ------------------------------ планировщик ------------------------------

    private void Tick()
    {
        var now = DateTime.Now;
        foreach (var row in Rows.ToList())
        {
            if (row.Task.Enabled)
            {
                var muted = row.Rt.MutedUntil is { } until && now < until;

                if (!muted)
                {
                    // «Хватит на час» у разового дела: тишина кончилась — возвращаем в работу.
                    if (row.Rt.SnoozeUntil is { } snooze)
                    {
                        if (now >= snooze)
                        {
                            row.Rt.SnoozeUntil = null;
                            Append($"«{row.Title}»: тишина закончилась — снова в работе");
                            Fire(row, now);
                        }
                    }

                    // Напоминания
                    if (row.Rt.NextReminder is { } nextRem && now >= nextRem)
                    {
                        var max = row.Task.Reminder.MaxCount;
                        if (max > 0 && row.Rt.RemindDone >= max)
                        {
                            // Повторы кончились — режим напоминания выключается сам.
                            row.Rt.NextReminder = null;
                            row.Rt.ReminderActive = false;
                            row.SyncPlanReset();
                            Append($"«{row.Title}»: повторы закончились ({row.Rt.RemindDone} из {max})");
                        }
                        else
                        {
                            row.Rt.RemindDone++;
                            var voiceAction = row.Task.Actions.FirstOrDefault(a => a.Type == "tts" && !string.IsNullOrWhiteSpace(a.Text));
                            var text = string.IsNullOrWhiteSpace(row.Task.Reminder.Message)
                                ? (string.IsNullOrWhiteSpace(voiceAction?.Text) ? row.Title : voiceAction!.Text!)
                                : row.Task.Reminder.Message;
                            Append($"«{row.Title}»: напоминание {row.Rt.RemindDone} — {text}");
                            _ = RunActionsAsync(row, text, "напоминание");
                            // Есть ли ещё повторы: 0 — без ограничения, иначе считаем сделанные.
                            var more = max == 0 || row.Rt.RemindDone < max;
                            row.Rt.ReminderActive = more;
                            row.Rt.NextReminder = more ? now.Add(Interval(row.Task.Reminder)) : null;
                            row.LastMessage = $"Напоминание {row.Rt.RemindDone}: {text}";
                            row.RefreshAll();
                        }
                    }

                    // Плановый запуск: сюда попадаем только когда время действительно пришло.
                    if (row.Rt.NextRun is null)
                    {
                        row.Rt.NextRun = ComputeNext(row.Task, now, row.Rt.LastFired);
                        if (row.Rt.NextRun is { } planned)
                            Append($"«{row.Title}»: следующий запуск {planned:dd.MM.yyyy HH:mm:ss}");
                    }
                    else if (now >= row.Rt.NextRun)
                    {
                        Fire(row, now);
                    }
                }
            }

            UpdateCountdown(row, now);
        }
    }

    private static TimeSpan Interval(TaskReminder r) => r.IntervalType switch
    {
        "seconds" => TimeSpan.FromSeconds(Math.Max(1, r.IntervalValue)),
        "hours" => TimeSpan.FromHours(Math.Max(1, r.IntervalValue)),
        _ => TimeSpan.FromMinutes(Math.Max(1, r.IntervalValue))
    };

    private void UpdateCountdown(TaskRow row, DateTime now)
    {
        // Только показываем, когда сработает. Само время хранит row.Rt.NextRun —
        // пересчитывать его здесь нельзя, иначе можно проскочить момент запуска.
        var next = row.Rt.NextRun;

        if (!row.Task.Enabled)
        {
            // Пауза снимает и цикл напоминаний: иначе после включения он выстрелил бы сразу.
            row.Rt.NextReminder = null;
            row.Rt.ReminderActive = false;
            row.Rt.RemindDone = 0;
            // Пауза снимает и «тишину»: иначе после включения дело молчало бы ещё час.
            row.Rt.MutedUntil = null;
            row.Rt.SnoozeUntil = null;
            row.Countdown = "";
            row.Status = "На паузе";
            row.SyncPlanReset();
            return;
        }

        // «Хватит на час»: пока тишина — честно показываем, сколько ещё молчать.
        if (row.Rt.MutedUntil is { } mute && now < mute)
        {
            row.Status = "Отложено";
            row.Countdown = Localizer.Instance.Format("countdown.snoozed_fmt", Humanize(mute - now));
            row.SyncPlanReset();
            return;
        }

        // Режим напоминания — это ФЛАГ, а не «следующий повтор ещё в будущем».
        // Иначе между повторами статус на секунду падал в «По плану» и мигал.
        if (row.Rt.ReminderActive)
        {
            row.Status = "Напоминание";
            row.Countdown = row.Rt.NextReminder is { } rem
                ? Localizer.Instance.Format("countdown.reminder_fmt", Humanize(rem - now))
                : Localizer.Instance["countdown.reminder"];
            row.SyncPlanReset();
            return;
        }

        row.Status = "По плану";
        row.Countdown = next is { } n ? Localizer.Instance.Format("countdown.in_fmt", Humanize(n - now)) : "";
        row.SyncPlanReset();
    }

    private static string Humanize(TimeSpan t)
    {
        if (t < TimeSpan.Zero) t = TimeSpan.Zero;
        var loc = Localizer.Instance;
        if (t.TotalDays >= 1) return loc.Format("duration.days_fmt", (int)t.TotalDays, t.Hours);
        if (t.TotalHours >= 1) return loc.Format("duration.hours_fmt", (int)t.TotalHours, t.Minutes);
        if (t.TotalMinutes >= 1) return loc.Format("duration.minutes_fmt", (int)t.TotalMinutes, t.Seconds);
        return loc.Format("duration.seconds_fmt", Math.Max(0, t.Seconds));
    }

    /// Когда задача сработает в следующий раз.
    private static DateTime? ComputeNext(TaskItem task, DateTime now, DateTime? lastFired)
    {
        var t = task.Trigger;
        switch (t.Type)
        {
            case "boot":
                return null;                       // сработала при старте
            case "manual":
                return null;
            case "daily":
            {
                if (!TimeSpan.TryParse(t.Time ?? "09:00", out var at)) return null;
                var today = now.Date + at;
                if (today >= now) return today;

                // Только что прошедшее время (до 2 минут) и ещё не срабатывали сегодня:
                // человек поставил 10:22, а часы уже 10:22:10 — запускаем сразу, а не завтра.
                if (now - today <= TimeSpan.FromMinutes(2) && LastWasBefore(lastFired, today)) return today;

                return today.AddDays(1);
            }
            case "weekly":
            {
                if (!TimeSpan.TryParse(t.Time ?? "09:00", out var at)) return null;
                for (var i = 0; i < 8; i++)
                {
                    var day = now.Date.AddDays(i);
                    if (!DayMatches(day, t.Days)) continue;
                    var when = day + at;
                    if (when >= now) return when;
                }
                return null;
            }
            case "complex_schedule":
            {
                var from = t.DateRange.StartDay;
                var to = t.DateRange.EndDay;
                var hours = t.Hours.Count > 0 ? t.Hours : new List<string> { t.Time ?? "12:00" };
                for (var i = 0; i < 40; i++)
                {
                    var day = now.Date.AddDays(i);
                    if (day.Day < from || day.Day > to) continue;
                    foreach (var h in hours)
                    {
                        if (!TimeSpan.TryParse(h, out var at)) continue;
                        var when = day + at;
                        if (when >= now) return when;
                    }
                }
                return null;
            }
        }
        return null;
    }

    private static bool LastWasBefore(DateTime? last, DateTime day) => last is null || last.Value < day;

    private static bool DayMatches(DateTime day, List<string> days)
    {
        if (days.Count == 0) return true;
        var code = day.DayOfWeek switch
        {
            DayOfWeek.Monday => "Mon",
            DayOfWeek.Tuesday => "Tue",
            DayOfWeek.Wednesday => "Wed",
            DayOfWeek.Thursday => "Thu",
            DayOfWeek.Friday => "Fri",
            DayOfWeek.Saturday => "Sat",
            _ => "Sun"
        };
        return days.Contains(code);
    }

    /// «Пуск» и плановое срабатывание — это УЖЕ первое напоминание: счётчик сразу 1,
    /// а следующий повтор ставим, только если по настройке их ещё осталось.
    /// Так «повтор 1 раз» означает ровно одно объявление, а не «одно + ещё одно».
    private void StartCycle(TaskRow row, DateTime now)
    {
        var r = row.Task.Reminder;
        row.Rt.RemindDone = r.Enabled ? 1 : 0;
        var more = r.Enabled && (r.MaxCount == 0 || row.Rt.RemindDone < r.MaxCount);
        row.Rt.ReminderActive = more;
        row.Rt.NextReminder = more ? now.Add(Interval(r)) : null;
    }

    private void Fire(TaskRow row, DateTime now)
    {
        row.Rt.LastFired = now;
        StartCycle(row, now);
        Append($"«{row.Title}»: сработало по расписанию в {now:HH:mm:ss} ({PlanLabel(row.Task)})");
        _ = RunActionsAsync(row, row.Title, "запуск");
        row.Rt.NextRun = ComputeNext(row.Task, now.AddSeconds(1), now);
        if (row.Rt.NextRun is { } again)
            Append($"«{row.Title}»: следующий запуск {again:dd.MM.yyyy HH:mm:ss}");
        row.RefreshAll();
    }

    /// Как словами описать расписание — для журнала.
    private static string PlanLabel(TaskItem task)
    {
        var t = task.Trigger;
        return t.Type switch
        {
            "boot" => "при включении ПК",
            "manual" => "вручную",
            "daily" => $"каждый день в {t.Time}",
            "weekly" => $"{Models.WeekDays.Label(t.Days)} в {t.Time}",
            "complex_schedule" => $"по дням {t.DateRange.StartDay}–{t.DateRange.EndDay}, часы: {string.Join(", ", t.Hours)}",
            _ => t.Type
        };
    }

    /// Все действия задачи выполняются по порядку, но объявление — ОДНО на всё дело:
    /// один голос и одна плашка. Иначе у «Баланса» звучало три раза («Баланс DeepSeek»,
    /// «Баланс DeepSeek», сумма) и висело три окна подряд.
    private async Task RunActionsAsync(TaskRow row, string fallbackText, string source)
    {
        TaskStore.NormalizeVolume(row.Task);

        // Одно объявление на дело: если то же дело уже запустили только что
        // (напоминание совпало с расписанием, двойной щелчок, повторный вызов),
        // второй прогон пропускаем — иначе голос говорит одно и то же дважды.
        var key = string.IsNullOrWhiteSpace(row.Id) ? row.Title : row.Id;
        var startedAt = DateTime.Now;
        if (_lastRunAt.TryGetValue(key, out var previous) && (startedAt - previous).TotalSeconds < 3)
        {
            Append($"«{row.Title}»: повторный запуск пропущен ({source})");
            return;
        }
        _lastRunAt[key] = startedAt;

        // Громкость дела — его собственные проценты. 0% означает «без озвучки», а не общий голос программы.
        var vol = Math.Clamp(row.Task.SoundVolume, 0, 100);
        var said = "";
        var logged = "";   // что уже написали в журнал — чтобы не повторять ту же фразу

        void Say(string? text)
        {
            var clean = (text ?? "").Trim();
            if (clean.Length > 0) said = clean;      // последнее осмысленное и станет объявлением
        }

        foreach (var a in row.Task.Actions)
        {
            try
            {
                switch ((a.Type ?? "").ToLowerInvariant())
                {
                    case "tts":
                        Say(string.IsNullOrWhiteSpace(a.Text) ? fallbackText : a.Text!);
                        break;

                    case "notify":
                        Say(a.Message ?? a.Text ?? fallbackText);
                        break;

                    case "url":
                    {
                        if (!string.IsNullOrWhiteSpace(a.Url))
                        {
                            Process.Start(new ProcessStartInfo(a.Url!) { UseShellExecute = true });
                            Append($"Открыта ссылка: {a.Url}");
                            Say(fallbackText);
                        }
                        break;
                    }

                    case "python":
                    case "script":
                    {
                        // Путь к скрипту может быть относительным — например «scripts\balance.py».
                        // Тогда ищем его рядом с программой, а не в текущей папке запуска.
                        var path = a.ScriptPath;
                        if (!string.IsNullOrWhiteSpace(path) && !Path.IsPathRooted(path))
                        {
                            path = Path.Combine(AppContext.BaseDirectory, path);
                        }
                        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) break;
                        if (string.Equals(Path.GetFileName(path), "balance.py", StringComparison.OrdinalIgnoreCase))
                        {
                            // Перед расчётом баланса обновляем курс силами самой программы.
                            await ExchangeRate.EnsureFreshAsync(Append).ConfigureAwait(true);
                        }
                        var output = await Task.Run(() => RunScript(path, row.Task.TimeoutSeconds, a.Arguments)).ConfigureAwait(true);
                        if (!string.IsNullOrWhiteSpace(output))
                        {
                            Append($"«{row.Title}»: {output}");
                            logged = output.Trim();
                            Say(output);
                        }
                        else
                        {
                            Say(fallbackText);
                        }
                        break;
                    }

                    case "command":
                    {
                        if (!string.IsNullOrWhiteSpace(a.Command))
                        {
                            var output = await Task.Run(() => RunCommand(a.Command!, row.Task.TimeoutSeconds)).ConfigureAwait(true);
                            if (!string.IsNullOrWhiteSpace(output))
                            {
                                Append($"«{row.Title}»: {output}");
                                logged = output.Trim();
                                Say(output);
                            }
                            else
                            {
                                Say(fallbackText);
                            }
                        }
                        break;
                    }

                    case "program":
                    case "launch":
                    {
                        // Ярлыки и программы из старой SiaTaskRun (.lnk, .exe, папки).
                        // Молча: такие дела запускаются при включении ПК и говорят только
                        // своим названием, если в деле есть отдельное действие «озвучить».
                        var path = string.IsNullOrWhiteSpace(a.ScriptPath) ? a.Command : a.ScriptPath;
                        if (string.IsNullOrWhiteSpace(path))
                        {
                            Append($"«{row.Title}»: не указано, что запускать.");
                            break;
                        }

                        var psi = new ProcessStartInfo(path)
                        {
                            UseShellExecute = true,
                            WorkingDirectory = File.Exists(path)
                                ? Path.GetDirectoryName(path) ?? _dir
                                : _dir
                        };
                        Process.Start(psi);
                        Append($"Запущено: {path}");
                        break;
                    }

                    // Остальные типы (незнакомые) не трогаем: задача всё равно будет озвучена ниже.
                }
            }
            catch (Exception e)
            {
                row.LastMessage = "Ошибка: " + e.Message;
                Append($"Ошибка задачи «{row.Title}»: {e.Message}");
            }
        }

        // Одно объявление на прогон: сначала все действия (скрипт, ссылка, запуск программ),
        // потом — один голос и одна плашка с самым осмысленным текстом.
        if (said.Length == 0)
        {
            Append($"Задача «{row.Title}»: {source} — сказать нечего.");
            return;
        }

        if (!string.Equals(said, logged, StringComparison.Ordinal))
            Append($"«{row.Title}»: текст — {said}");

        // На плашке сумма стоит цифрами в скобках: «(2.37 $) Баланс DeepSeek: …».
        // Голос скобки не читает — дальше та же сумма идёт словами, и дважды
        // «два доллара тридцать семь центов» человек не слышит.
        var spoken = VoiceText(said);
        if (!string.Equals(spoken, said, StringComparison.Ordinal))
            Append($"«{row.Title}»: текст для голоса — {spoken}");

        // Плашку показываем СРАЗУ, до озвучки: человек должен увидеть текст, даже если
        // голос не сработал (нет пакета silero-tts, занят движок и т.п.).
        // «Масштаб плашки» умножает и содержимое, и базовую ширину 840 DIP — иначе
        // при малом масштабе остаётся пустая рамка, а при крупном текст переносится
        // слишком рано. Высоту окно всегда берёт по содержимому (SizeToContent).
        // Сколько секунд висит плашка — ДАННЫЕ: поле "toast_seconds" в config.json (по умолчанию 5).
        // Кнопки на плашке: «↩ По плану» и «Хватит на час» — живут, пока плашка на экране.
        // Время плашки — у каждого дела своё: 0 — не показывать вовсе,
        // N — показывать N секунд, пусто — как в настройках программы.
        var toastSeconds = row.Task.ToastSeconds ?? ToastSeconds;
        // Плашку определяет время показа: новые дела пишут 0 при снятом флажке,
        // старые дела с toast_seconds=5 показывают её как раньше.
        if (toastSeconds > 0)
        {
            var toastFactor = row.Task.ToastScale ?? ToastScaleUser;
            Views.ToastWindow.Show(row.Title, said, Math.Clamp(toastSeconds, 1, 120),
                ToastScale * toastFactor,
                ToastWidth * toastFactor,
                tag: row.Id,
                onPlan: () => ResetToPlan(row),
                onSnooze: () => Snooze(row, 60));
            Append($"«{row.Title}»: плашка на экране");
        }
        else
        {
            Append($"«{row.Title}»: плашку не показываю (в деле стоит 0 секунд)");
        }

        if (vol == 0)
        {
            Append($"«{row.Title}»: громкость 0% — без озвучки");
            row.LastMessage = $"Показано: {said} (без озвучки)";
        }
        else
        {
            var speech = await _voice.SayAsync(spoken, vol).ConfigureAwait(true);
            Append($"«{row.Title}»: голос — {speech.Result}" +
                   (speech.Wav.Length > 0 ? $", файл {Path.GetFileName(speech.Wav)}" : ""));
            row.LastMessage = speech.Wav.Length > 0
                ? $"Озвучено: {said}"
                : $"Показано: {said} (голос не сработал)";
        }
        Append($"Задача «{row.Title}»: {source}");
    }

    /// Текст для голоса: без ведущей суммы в скобках.
    /// «(2.37 $) Баланс DeepSeek: два доллара тридцать семь центов» -> «Баланс DeepSeek: …»,
    /// иначе Silero читает ещё и цифры — и сумма звучит дважды.
    private static readonly Regex LeadingAmount = new(@"^\s*\([^)]*\)\s*", RegexOptions.Compiled);

    private static string VoiceText(string text)
    {
        var stripped = LeadingAmount.Replace(text ?? "", "");
        return string.IsNullOrWhiteSpace(stripped) ? (text ?? "") : stripped;
    }

    /// Какой питон запускать. Путь — ДАННЫЕ: поле "python" в config.json, иначе берём
    /// из настроек голоса (pythonw -> python). Поиск по PATH — последний вариант:
    /// программа, запущенная службой, наследует чужой PATH, и «python» не находится.
    private string PythonExe()
    {
        var configured = Str(_config["python"]);
        if (configured.Length > 0 && File.Exists(configured)) return configured;

        if (_config["voice"] is JsonObject voice)
        {
            var forVoice = Str(voice["python"]);
            if (forVoice.Length > 0)
            {
                var plain = forVoice.Replace("pythonw.exe", "python.exe", StringComparison.OrdinalIgnoreCase);
                if (File.Exists(plain)) return plain;
                if (File.Exists(forVoice)) return forVoice;
            }
        }

        // Python, установленный самой программой в общий каталог данных.
        var managed = VoiceRuntimeStore.PythonExe();
        if (File.Exists(managed)) return managed;
        var managedWindow = VoiceRuntimeStore.PythonWindowExe();
        if (File.Exists(managedWindow)) return managedWindow;

        // Последняя надежда — Python из PATH; если его нет, включится голос Windows.
        return "python";
    }

    /// Запустить файл и забрать его вывод — чтобы модель проговорила результат.
    private string RunScript(string path, int timeoutSeconds, List<string>? arguments)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        var psi = ext switch
        {
            ".py" => new ProcessStartInfo(PythonExe()) { ArgumentList = { path } },
            ".ps1" => new ProcessStartInfo("powershell")
            {
                ArgumentList = { "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", path }
            },
            _ => new ProcessStartInfo(path)
        };

        if (arguments is not null)
        {
            foreach (var arg in ResolveArguments(arguments)) psi.ArgumentList.Add(arg);
        }

        psi.WorkingDirectory = Path.GetDirectoryName(path) ?? _dir;
        psi.UseShellExecute = false;
        psi.CreateNoWindow = true;
        psi.RedirectStandardOutput = true;
        psi.RedirectStandardError = true;
        psi.StandardOutputEncoding = Encoding.UTF8;
        psi.StandardErrorEncoding = Encoding.UTF8;
        // Всё в UTF-8: иначе русский текст из скрипта приходит «кракозябрами».
        psi.Environment["PYTHONIOENCODING"] = "utf-8";
        psi.Environment["PYTHONUTF8"] = "1";
        // Не мусорить папкой __pycache__ рядом со скриптами: она попадала в релизный архив.
        psi.Environment["PYTHONDONTWRITEBYTECODE"] = "1";
        return RunAndRead(psi, timeoutSeconds, Path.GetFileName(path));
    }

    /// Имена файлов в аргументах скрипта — из папки ПРОГРАММЫ, а не из папки скрипта.
    /// Так в деле можно писать просто «--key deepseek.key», и ключ возьмётся рядом с EXE.
    private IEnumerable<string> ResolveArguments(List<string> arguments)
    {
        foreach (var raw in arguments)
        {
            var arg = raw ?? "";
            if (arg.Length == 0)
            {
                yield return arg;
                continue;
            }

            // Форма «--key=deepseek.key»: разбираем правую часть, опцию оставляем как есть.
            var eq = arg.IndexOf('=');
            if (arg[0] == '-' && eq > 0)
            {
                var head = arg.Substring(0, eq + 1);
                yield return head + ResolveFileArgument(arg.Substring(eq + 1));
                continue;
            }

            yield return arg[0] == '-' ? arg : ResolveFileArgument(arg);
        }
    }

    /// Голое имя файла («deepseek.key») превращаем в полный путь рядом с программой.
    private string ResolveFileArgument(string value)
    {
        if (value.Length == 0) return value;
        if (Path.IsPathRooted(value) || value.Contains('\\') || value.Contains('/')) return value;

        var inProgram = Path.Combine(_dir, value);
        return File.Exists(inProgram) ? inProgram : value;
    }

    private string RunCommand(string command, int timeoutSeconds)
    {
        var psi = new ProcessStartInfo("cmd")
        {
            ArgumentList = { "/c", command },
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        return RunAndRead(psi, timeoutSeconds, "команда");
    }

    private string RunAndRead(ProcessStartInfo psi, int timeoutSeconds, string what)
    {
        using var p = Process.Start(psi);
        if (p is null) return "";
        var timeout = TimeSpan.FromSeconds(Math.Clamp(timeoutSeconds, 5, 600));
        var stdout = p.StandardOutput.ReadToEndAsync();
        _ = p.StandardError.ReadToEndAsync();
        if (!p.WaitForExit((int)timeout.TotalMilliseconds))
        {
            try { p.Kill(true); } catch { }
            Append($"{what}: не уложился в {timeoutSeconds} с, остановлен.");
            return "";
        }
        var text = stdout.GetAwaiter().GetResult();
        var lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(l => l.Trim())
            .Where(l => l.Length > 0)
            .ToList();
        if (lines.Count == 0) return "";
        var last = lines[^1];
        if (last.Length > 300) last = last[..300];
        return last;
    }

    // ------------------------------ действия по кнопкам ------------------------------

    public void Toggle(TaskRow row)
    {
        row.Enabled = !row.Enabled;
        if (!row.Enabled)
        {
            // Пауза выключает и режим напоминания — сразу, не дожидаясь тика.
            row.Rt.ReminderActive = false;
            row.Rt.NextReminder = null;
            row.Rt.RemindDone = 0;
            row.Rt.NextRun = null;
        }
        else
        {
            // Включили — план считаем заново от текущего времени.
            row.Rt.NextRun = ComputeNext(row.Task, DateTime.Now, null);
        }
        row.Status = row.Enabled ? "По плану" : "На паузе";
        row.Countdown = row.Enabled ? row.Countdown : "";
        row.SyncPlanReset();
        SaveTasks();
        Append($"«{row.Title}»: {(row.Enabled ? "включено" : "пауза")}");
        OnPropertyChanged(nameof(CounterText));
        OnPropertyChanged(nameof(ActiveCount));
    }

    /// «Пуск»: выполнить дело сейчас и сразу войти в режим напоминания.
    /// Прогон по кнопке засчитывается как первое напоминание.
    public void RunNow(TaskRow row)
    {
        var now = DateTime.Now;
        row.Rt.LastFired = now;
        StartCycle(row, now);
        row.Status = row.Rt.ReminderActive ? "Напоминание" : "По плану";
        row.SyncPlanReset();
        Append($"«{row.Title}»: запуск по кнопке в {now:HH:mm:ss}");
        _ = RunActionsAsync(row, row.Title, "по кнопке");
        row.RefreshAll();
    }

    /// «↩ По плану»: ПОЛНЫЙ возврат — снимает цикл напоминаний, тишину «хватит на час»
    /// и отложенный запуск разового дела; расписание дальше считается как обычно.
    /// Одно нажатие — и дело снова живёт по плану. Плашки этого дела больше не нужны.
    public void ResetToPlan(TaskRow row)
    {
        row.Rt.NextReminder = null;
        row.Rt.ReminderActive = false;
        row.Rt.RemindDone = 0;
        row.Rt.MutedUntil = null;
        row.Rt.SnoozeUntil = null;
        row.Rt.NextRun = ComputeNext(row.Task, DateTime.Now, null);
        row.Status = row.Enabled ? "По плану" : "На паузе";
        row.LastMessage = "";
        row.SyncPlanReset();
        row.RefreshAll();
        Views.ToastWindow.CloseFor(row.Id);
        Append($"«{row.Title}»: снова по плану — повторы и тишина сняты.");
    }

    /// «⏰ Хватит на час»: тишина ровно на час. Дело с повторами после этого начинает
    /// цикл заново (свежий отсчёт), разовое — просто вернётся через час.
    public void Snooze(TaskRow row, int minutes)
    {
        var now = DateTime.Now;
        var until = now.AddMinutes(minutes);
        row.Rt.MutedUntil = until;
        row.Status = "Отложено";
        row.Countdown = Localizer.Instance.Format("countdown.snoozed_fmt", Humanize(until - now));

        var reminder = row.Task.Reminder;
        if (reminder.Enabled || row.Rt.ReminderActive)
        {
            // Свежий цикл: первый повтор — не раньше, чем кончится тишина.
            row.Rt.RemindDone = 0;
            row.Rt.ReminderActive = true;
            row.Rt.NextReminder = until;
            row.Rt.SnoozeUntil = null;
            row.SyncPlanReset();
        }
        else
        {
            // Разовое дело: по расписанию оно больше не придёт — вернём его само через час.
            row.Rt.SnoozeUntil = until;
        }

        row.LastMessage = $"Тишина до {until:HH:mm}";
        Append($"«{row.Title}»: тишина до {until:HH:mm}.");
    }

    public void Delete(TaskRow row)
    {
        Rows.Remove(row);
        SaveTasks();
        Append($"Удалено дело «{row.Title}»");
        OnPropertyChanged(nameof(CounterText));
        OnPropertyChanged(nameof(ActiveCount));
    }

    // ------------------------------ журнал ------------------------------

    private readonly List<(DateTime Ts, string Cat, string Text)> _entries = new();

    private string _journalFilter = "all";

    /// Что показывать в журнале: all · tasks · voice · errors.
    public string JournalFilter
    {
        get => _journalFilter;
        set
        {
            if (_journalFilter == value) return;
            _journalFilter = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(FilteredJournal));
        }
    }

    /// Для API: тот же журнал с учётом фильтра.
    public string JournalText => FilteredJournal;

    /// Полные пути, которые знает голосовой кит: их нужно заменять целиком до общего regex,
    /// иначе после замены каталога программы может остаться относительный хвост пути.
    private string[] PrivacyKnownPaths()
    {
        // Append вызывается уже во время MigrateLegacy в конструкторе — _voice тогда ещё null.
        // Поэтому пути голосового кита необязательны, базовые пути журнала есть всегда.
        SiaSileroKit.SileroOptions? voice = null;
        try { if (_voice is not null) voice = _voice.Options; }
        catch (Exception error) { Program.WriteLog("ОШИБКА [журнал: чтение путей голоса]: " + error); }
        return new[]
        {
            _dir, _journalPath, _configPath, AppContext.BaseDirectory,
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            voice?.ProgramDir, voice?.ConfigPath, voice?.Python,
            voice?.EngineDirFull, voice?.ServePy, voice?.ModelsDirFull, voice?.CacheDirFull
        }.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p!).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    /// Текст журнала с учётом фильтра — его и показывает окно.
    public string FilteredJournal
    {
        get
        {
            IEnumerable<(DateTime Ts, string Cat, string Text)> src = _entries;
            if (_journalFilter != "all")
            {
                src = src.Where(e => e.Cat == _journalFilter);
            }
            // Общий режим приватности действует на все поверхности журнала:
            // основное окно «Журнал», JournalText и локальный API /api/log.
            bool hidden = TaskRunUi.Privacy;
            string[] known = PrivacyKnownPaths();
            return string.Join("\n", src.Select(e =>
                $"[{e.Ts:HH:mm:ss}] {(hidden ? PrivacyMask.Text(e.Text, true, known) : e.Text)}"));
        }
    }

    /// <summary>Переключён общий глазок приватности: заново отрисовать журнал и его API-представление.</summary>
    public void RefreshPrivacyDisplay()
    {
        OnPropertyChanged(nameof(FilteredJournal));
        OnPropertyChanged(nameof(JournalText));
    }

    /// Категория строки — по её смыслу, чтобы фильтры работали без ручной разметки.
    private static string Classify(string text)
    {
        var t = text.TrimStart();
        if (t.StartsWith("ОШИБКА", StringComparison.OrdinalIgnoreCase) ||
            t.Contains("Ошибка", StringComparison.OrdinalIgnoreCase) ||
            t.Contains("не удалась", StringComparison.OrdinalIgnoreCase))
        {
            return "errors";
        }
        if (t.StartsWith("голос:", StringComparison.OrdinalIgnoreCase)) return "voice";
        if (t.StartsWith("Задача", StringComparison.OrdinalIgnoreCase) ||
            t.StartsWith("«", StringComparison.Ordinal)) return "tasks";
        return "info";
    }

    public void Append(string text)
    {
        // Запись в журнал приходит и из фоновых потоков — всегда переводим в поток окна.
        if (!Dispatcher.UIThread.CheckAccess())
        {
            Dispatcher.UIThread.Post(() => Append(text));
            return;
        }

        var clean = text.TrimEnd();
        try
        {
            _entries.Add((DateTime.Now, Classify(clean), clean));
            if (_entries.Count > 2000) _entries.RemoveRange(0, 500);
            OnPropertyChanged(nameof(FilteredJournal));
        }
        catch (Exception error)
        {
            // Ошибка журнала не должна валить старт или фоновую задачу.
            Program.WriteLog("ОШИБКА [журнал: запись в памяти]: " + error);
        }
        // На диске при активной маскировке тоже не оставляем новых сырых путей.
        // Внутренний буфер _entries остаётся сырым и раскрывается только явным показом данных.
        string stored = clean;
        if (TaskRunUi.Privacy)
        {
            try { stored = PrivacyMask.Text(clean, true, PrivacyKnownPaths()); }
            catch (Exception error)
            {
                stored = "[запись журнала скрыта: ошибка маскировки]";
                Program.WriteLog("ОШИБКА [журнал: маскировка]: " + error);
            }
        }
        Program.WriteLog(stored);
    }

    /// Очистить журнал: и то, что на экране, и файл на диске.
    public void ClearJournal()
    {
        if (!Dispatcher.UIThread.CheckAccess())
        {
            Dispatcher.UIThread.Post(ClearJournal);
            return;
        }

        _entries.Clear();
        Program.ClearLog();

        Append("Журнал очищен");
    }

    // ------------------------------ заглушка для редактора ------------------------------

    public sealed class FileItem
    {
        public string Path { get; set; } = "";
        public override string ToString() => Path;
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? p = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(p));
}
