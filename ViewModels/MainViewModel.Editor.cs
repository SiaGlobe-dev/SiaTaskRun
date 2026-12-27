/* MIT License · Copyright (c) 2026 Elena Me, SiaGlobe, SiaPLC. Source: http://siaplc.ru · Part of SIA GLOBE Ecosystem. · MANIFEST-CODE-MIT */
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Input;
using SiaTaskRun.Models;
using SiaTaskRun.Services;

namespace SiaTaskRun.ViewModels;

/// Часть модели, которая обслуживает форму «Добавить / Изменить».
public sealed partial class MainViewModel
{
    private string? _editingId;

    public ICommand BeginAddCommand => new RelayCommand(() => BeginAdd());
    public ICommand SaveDraftCommand => new RelayCommand(() => SaveDraft());
    public ICommand CancelDraftCommand => new RelayCommand(() => CancelDraft());

    public bool IsEditorOpen
    {
        get => _editorOpen;
        private set { _editorOpen = value; OnPropertyChanged(); OnPropertyChanged(nameof(IsDayVisible)); }
    }
    private bool _editorOpen;

    private bool _journalOpen;
    public bool IsDayVisible => !_editorOpen && !_journalOpen;

    public bool IsJournalVisible
    {
        get => _journalOpen;
        private set
        {
            _journalOpen = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsDayVisible));
        }
    }

    /// Проверить запуск выбранных файлов, не сохраняя дело (как в оригинале).
    public void TestFiles()
    {
        if (EditFiles.Count == 0)
        {
            Append("Проверка запуска: файлов нет.");
            return;
        }
        foreach (var item in EditFiles)
        {
            var file = item.Path;
            Append($"Проверка запуска: {file} {item.Args}".TrimEnd());
            try
            {
                var ext = System.IO.Path.GetExtension(file).ToLowerInvariant();
                var psi = ext switch
                {
                    ".py" => new System.Diagnostics.ProcessStartInfo(PythonExe()) { ArgumentList = { file } },
                    ".ps1" => new System.Diagnostics.ProcessStartInfo("powershell")
                    {
                        ArgumentList = { "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", file }
                    },
                    _ => new System.Diagnostics.ProcessStartInfo(file) { UseShellExecute = true }
                };
                foreach (var arg in SplitArgs(item.Args)) psi.ArgumentList.Add(arg);
                psi.WorkingDirectory = System.IO.Path.GetDirectoryName(file) ?? AppContext.BaseDirectory;
                psi.CreateNoWindow = true;
                System.Diagnostics.Process.Start(psi);
            }
            catch (Exception e)
            {
                Append("Проверка запуска не удалась: " + e.Message);
            }
        }
    }

    public void ShowJournal()    {
        _editorOpen = false;
        OnPropertyChanged(nameof(IsEditorOpen));
        IsJournalVisible = true;
    }
    public string EditorTitle => Loc[_editingId is null ? "editor.add_title" : "editor.edit_title"];

    private string _editTitle = "";
    public string EditTitle { get => _editTitle; set { _editTitle = value; OnPropertyChanged(); } }

    private string _editVoice = "";
    public string EditVoice { get => _editVoice; set { _editVoice = value; OnPropertyChanged(); } }

    private string _editUrl = "";
    public string EditUrl { get => _editUrl; set { _editUrl = value; OnPropertyChanged(); } }

    /// Команда Windows (cmd) — если дело должно что-то сделать, а не только сказать.
    private string _editCommand = "";
    public string EditCommand { get => _editCommand; set { _editCommand = value; OnPropertyChanged(); } }

    /// Файлы для запуска — их может быть несколько, как в оригинальной SiaTaskRun.
    /// У каждого файла свои аргументы (у озвучки баланса это «--key <путь>»).
    public System.Collections.ObjectModel.ObservableCollection<EditFile> EditFiles { get; } = new();

    /// Значки, из которых человек выбирает вид дела. Список — данные, а не код.
    public System.Collections.Generic.IReadOnlyList<IconOption> Icons { get; } = new List<IconOption>
    {
        new() { Glyph = "check", NameKey = "editor.icon.check" },
        new() { Glyph = "file", NameKey = "editor.icon.file" },
        new() { Glyph = "folder", NameKey = "editor.icon.folder" },
        new() { Glyph = "search", NameKey = "editor.icon.search" },
        new() { Glyph = "help", NameKey = "editor.icon.help" },
        new() { Glyph = "info", NameKey = "editor.icon.info" },
        new() { Glyph = "backup", NameKey = "editor.icon.backup" },
        new() { Glyph = "download", NameKey = "editor.icon.download" },
        new() { Glyph = "external", NameKey = "editor.icon.external" },
        new() { Glyph = "update", NameKey = "editor.icon.update" },
        new() { Glyph = "settings", NameKey = "editor.icon.settings" },
        new() { Glyph = "privacy", NameKey = "editor.icon.privacy" },
        new() { Glyph = "warning", NameKey = "editor.icon.warning" },
        new() { Glyph = "copy", NameKey = "editor.icon.copy" }
    };

    private IconOption _editIcon = null!;
    public IconOption EditIcon
    {
        get => _editIcon ??= Icons[0];
        set { _editIcon = value; OnPropertyChanged(); }
    }

    private int _editTimeout = 60;
    public int EditTimeout
    {
        get => _editTimeout;
        set { _editTimeout = Math.Clamp(value, 5, 120); OnPropertyChanged(); OnPropertyChanged(nameof(EditTimeoutText)); }
    }
    public string EditTimeoutText => Loc.Format("editor.value_seconds_fmt", EditTimeout);

    /// Сколько секунд висит плашка у этого дела: 0 — не показывать, N — показывать N секунд.
    private int _editToastSeconds;
    public int EditToastSeconds
    {
        get => _editToastSeconds;
        set
        {
            _editToastSeconds = Math.Clamp(value, 1, 60);
            OnPropertyChanged();
            OnPropertyChanged(nameof(EditToastSecondsText));
        }
    }

    public string EditToastSecondsText => Loc.Format("editor.value_seconds_fmt", EditToastSeconds);

    private double _editToastScale = 1.0;
    public double EditToastScale
    {
        get => _editToastScale;
        set
        {
            _editToastScale = Math.Round(Math.Clamp(value, 0.6, 2.5) * 10.0) / 10.0;
            OnPropertyChanged();
            OnPropertyChanged(nameof(EditToastScaleText));
        }
    }
    public string EditToastScaleText => Loc.Format("editor.value_percent_fmt", (int)Math.Round(EditToastScale * 100));

    public void AdjustEditToastSeconds(int delta) => EditToastSeconds += delta;

    private string _editWhen = "daily";
    public string EditWhen
    {
        get => _editWhen;
        set
        {
            _editWhen = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsDaily)); OnPropertyChanged(nameof(IsWeekly));
            OnPropertyChanged(nameof(IsPeriod)); OnPropertyChanged(nameof(IsBoot));
            OnPropertyChanged(nameof(IsManual));
        }
    }
    public bool IsDaily => EditWhen == "daily";
    public bool IsWeekly => EditWhen == "weekly";
    public bool IsPeriod => EditWhen == "complex_schedule";
    public bool IsBoot => EditWhen == "boot";
    public bool IsManual => EditWhen == "manual";

    private string _editTime = "09:00";
    public string EditTime { get => _editTime; set { _editTime = value; OnPropertyChanged(); } }

    /// Сдвиг времени для совместимости API; в новом редакторе время вводится полем.
    public void AdjustTime(int minutes)
    {
        if (!TimeSpan.TryParse(EditTime, out var at)) at = TimeSpan.FromHours(9);
        var total = (int)at.TotalMinutes + minutes;
        total = ((total % 1440) + 1440) % 1440;
        EditTime = $"{total / 60:00}:{total % 60:00}";
    }

    private string _editDays = "";
    public string EditDays
    {
        get => _editDays;
        set
        {
            _editDays = value ?? "";
            OnPropertyChanged();
            OnPropertyChanged(nameof(DaysSummary));
            SyncDays();
        }
    }

    /// Семь кнопок дней недели вместо строки «Mon,Tue,Wed». Собираем один раз:
    /// кнопки не пересоздаются, а только меняют вид — так Selected не мигает.
    public List<DayToggle> WeekDayToggles { get; } = WeekDays.All
        .Select(d => new DayToggle(d.Code, d.Short, d.Full))
        .ToList();

    /// «Выбрано: Пн, Ср, Пт» — чтобы человек видел итог, не разглядывая кнопки.
    public string DaysSummary
    {
        get
        {
            var codes = SplitDays();
            return codes.Count == 0 ? "Ни одного дня — дело не запустится" : "Выбрано: " + WeekDays.Label(codes);
        }
    }

    private List<string> SplitDays() => _editDays
        .Split(',', StringSplitOptions.RemoveEmptyEntries)
        .Select(s => s.Trim())
        .Where(s => s.Length > 0)
        .ToList();

    /// Нажать день: включить/выключить и переписать EditDays. Сторож _daysSyncing
    /// не даёт зацикливаться «кнопка → строка → кнопка».
    private bool _daysSyncing;

    public void ToggleWeekDay(string code)
    {
        if (string.IsNullOrEmpty(code)) return;
        var codes = SplitDays();
        var index = codes.FindIndex(c => string.Equals(c, code, StringComparison.OrdinalIgnoreCase));
        if (index >= 0) codes.RemoveAt(index); else codes.Add(code);
        // Порядок дней — всегда календарный, как бы человек ни нажимал.
        codes = WeekDays.All.Select(d => d.Code)
            .Where(c => codes.Any(x => string.Equals(x, c, StringComparison.OrdinalIgnoreCase)))
            .ToList();
        _editDays = string.Join(",", codes);
        OnPropertyChanged(nameof(EditDays));
        OnPropertyChanged(nameof(DaysSummary));
        SyncDays();
    }

    /// Разложить текущую строку дней по кнопкам.
    private void SyncDays()
    {
        if (_daysSyncing) return;
        _daysSyncing = true;
        try
        {
            var codes = SplitDays();
            foreach (var toggle in WeekDayToggles)
                toggle.IsOn = codes.Any(c => string.Equals(c, toggle.Code, StringComparison.OrdinalIgnoreCase));
        }
        finally { _daysSyncing = false; }
    }

    private int _editStartDay = 1;
    public int EditStartDay { get => _editStartDay; set { _editStartDay = Math.Clamp(value, 1, 31); OnPropertyChanged(); OnPropertyChanged(nameof(EditStartDayText)); } }
    public string EditStartDayText => Loc.Format("editor.value_number_fmt", EditStartDay);

    private int _editEndDay = 30;
    public int EditEndDay { get => _editEndDay; set { _editEndDay = Math.Clamp(value, 1, 31); OnPropertyChanged(); OnPropertyChanged(nameof(EditEndDayText)); } }
    public string EditEndDayText => Loc.Format("editor.value_number_fmt", EditEndDay);

    private string _editHours = "12:00";
    public string EditHours { get => _editHours; set { _editHours = value; OnPropertyChanged(); } }

    /// Границы и шаг интервала следуют выбранным единицам. Значение всегда остаётся
    /// целым на сетке шага и зажимается в допустимый диапазон новой единицы.
    public int EditIntervalMinimum => 1;
    public int EditIntervalTickFrequency => 1;
    public int EditIntervalMaximum => _editIntervalType == "hours" ? 23 : 59;
    public int EditIntervalCountMaximum => 60;

    private string _editIntervalType = "minutes";
    public string EditIntervalType
    {
        get => _editIntervalType;
        set
        {
            _editIntervalType = value is "seconds" or "minutes" or "hours" ? value : "minutes";
            // При переходе, например, «45 минут → Часы» значение становится 23.
            _editIntervalValue = Math.Clamp(_editIntervalValue, EditIntervalMinimum, EditIntervalMaximum);
            OnPropertyChanged();
            OnPropertyChanged(nameof(EditIntervalMinimum));
            OnPropertyChanged(nameof(EditIntervalMaximum));
            OnPropertyChanged(nameof(EditIntervalTickFrequency));
            OnPropertyChanged(nameof(EditIntervalValue));
            OnPropertyChanged(nameof(EditIntervalText));
            OnPropertyChanged(nameof(IntervalUnit));
            OnPropertyChanged(nameof(IsIntervalSeconds));
            OnPropertyChanged(nameof(IsIntervalMinutes));
            OnPropertyChanged(nameof(IsIntervalHours));
        }
    }

    private int _editIntervalValue = 5;
    public int EditIntervalValue
    {
        get => _editIntervalValue;
        set
        {
            _editIntervalValue = Math.Clamp(value, EditIntervalMinimum, EditIntervalMaximum);
            OnPropertyChanged();
            OnPropertyChanged(nameof(IntervalUnit));
            OnPropertyChanged(nameof(EditIntervalText));
        }
    }
    public string EditIntervalText => Loc.Format("editor.value_number_fmt", EditIntervalValue);

    private int _editIntervalCount = 5;
    public int EditIntervalCount
    {
        get => _editIntervalCount;
        set
        {
            _editIntervalCount = Math.Clamp(value, 0, EditIntervalCountMaximum);
            OnPropertyChanged();
            OnPropertyChanged(nameof(IntervalCountText));
            OnPropertyChanged(nameof(EditCountText));
        }
    }
    public string EditCountText => EditIntervalCount <= 0 ? Loc.Format("editor.count_none", 0) : Loc.Format("editor.value_number_fmt", EditIntervalCount);

    /// <summary>Повторять напоминание после срабатывания. При включённом повторе MaxCount=0 — без ограничения.</summary>
    private bool _editRepeatEnabled = true;
    public bool EditRepeatEnabled
    {
        get => _editRepeatEnabled;
        set { _editRepeatEnabled = value; OnPropertyChanged(); }
    }

    /// Слово после числа: «каждые 5 минут», «каждые 1 час» — по-русски, без «минута(ы)».
    public string IntervalUnit => EditIntervalType switch
    {
        "seconds" => Plural(EditIntervalValue, "секунду", "секунды", "секунд"),
        "hours" => Plural(EditIntervalValue, "час", "часа", "часов"),
        _ => Plural(EditIntervalValue, "минуту", "минуты", "минут")
    };

    /// «Всего раз»: 0 — без ограничения, дальше с правильным словом.
    public string IntervalCountText => EditIntervalCount <= 0
        ? "без ограничения"
        : Plural(EditIntervalCount, "раз", "раза", "раз");

    public bool IsIntervalSeconds => EditIntervalType == "seconds";
    public bool IsIntervalMinutes => EditIntervalType == "minutes";
    public bool IsIntervalHours => EditIntervalType == "hours";

    /// Кнопки вместо ввода цифр: дедушке проще нажимать, чем попадать в поле.
    public void SetIntervalType(string type)
    {
        if (string.IsNullOrWhiteSpace(type)) return;
        EditIntervalType = type;
    }

    public void AdjustInterval(int delta) =>
        EditIntervalValue = Math.Clamp(EditIntervalValue + delta, EditIntervalMinimum, EditIntervalMaximum);

    public void AdjustIntervalCount(int delta) =>
        EditIntervalCount = Math.Clamp(EditIntervalCount + delta, 0, EditIntervalCountMaximum);

    /// Русское склонение: (один, два, много).
    private static string Plural(int n, string one, string few, string many)
    {
        var abs = Math.Abs(n) % 100;
        if (abs is >= 11 and <= 19) return many;
        return (abs % 10) switch
        {
            1 => one,
            2 or 3 or 4 => few,
            _ => many
        };
    }

    private int _editVolume = 100;
    public int EditVolume { get => _editVolume; set { _editVolume = Math.Clamp(value, 0, 100); OnPropertyChanged(); OnPropertyChanged(nameof(EditVolumeText)); } }
    public string EditVolumeText => Loc.Format("editor.value_percent_fmt", EditVolume);

    /// Включено ли дело (тумблер в форме) и показывать ли плашку.
    private bool _editEnabled = true;
    public bool EditEnabled { get => _editEnabled; set { _editEnabled = value; OnPropertyChanged(); } }

    private bool _editStdNotify = true;
    public bool EditStdNotify { get => _editStdNotify; set { _editStdNotify = value; OnPropertyChanged(); } }

    public void BeginAdd()
    {
        _journalOpen = false;
        _editingId = null;
        EditTitle = ""; EditVoice = ""; EditUrl = ""; EditCommand = ""; EditFiles.Clear();
        EditWhen = "daily"; EditTime = "09:00"; EditDays = "Mon,Tue,Wed,Thu,Fri";
        EditStartDay = 1; EditEndDay = 30; EditHours = "12:00";
        EditIntervalType = "minutes"; EditIntervalValue = 5;
        EditRepeatEnabled = true;
        EditIntervalCount = 1;
        EditVolume = 100;
        EditEnabled = true;
        EditStdNotify = true;
        EditIcon = Icons[0];
        EditTimeout = 60;
        EditToastSeconds = Math.Clamp(ToastSeconds, 1, 60);
        EditToastScale = 1.0;
        OnPropertyChanged(nameof(EditorTitle));
        IsEditorOpen = true;
    }

    public void BeginEdit(TaskRow row)
    {
        var t = row.Task;
        _editingId = t.TaskId;
        EditTitle = t.Visuals.Title;
        EditVoice = t.Actions.FirstOrDefault(a => a.Type == "tts")?.Text ?? "";
        EditUrl = t.Actions.FirstOrDefault(a => a.Type == "url")?.Url ?? "";
        EditCommand = t.Actions.FirstOrDefault(a => a.Type == "command")?.Command ?? "";
        EditFiles.Clear();
        foreach (var a in t.Actions.Where(a => a.Type is "python" or "script" or "program" && !string.IsNullOrWhiteSpace(a.ScriptPath)))
        {
            EditFiles.Add(new EditFile { Path = a.ScriptPath!, Args = JoinArgs(a.Arguments) });
        }
        EditIcon = Icons.FirstOrDefault(i => i.Glyph == t.Visuals.Icon) ?? Icons[0];
        EditTimeout = t.TimeoutSeconds;
        EditToastSeconds = Math.Clamp(t.ToastSeconds is > 0 ? t.ToastSeconds.Value : ToastSeconds, 1, 60);
        EditToastScale = t.ToastScale ?? 1.0;
        EditWhen = t.Trigger.Type;
        EditTime = t.Trigger.Time ?? "09:00";
        EditDays = string.Join(",", t.Trigger.Days);
        EditStartDay = t.Trigger.DateRange.StartDay;
        EditEndDay = t.Trigger.DateRange.EndDay;
        EditHours = string.Join(",", t.Trigger.Hours.Count > 0 ? t.Trigger.Hours : new List<string> { "12:00" });
        EditIntervalType = t.Reminder.IntervalType;
        EditIntervalValue = t.Reminder.IntervalValue;
        EditRepeatEnabled = t.Reminder.Enabled;
        EditIntervalCount = t.Reminder.MaxCount;
        EditVolume = t.SoundVolume;
        EditEnabled = t.Enabled;
        EditStdNotify = t.StdNotify;
        OnPropertyChanged(nameof(EditorTitle));
        IsEditorOpen = true;
    }

    public void CancelDraft() => IsEditorOpen = false;

    public void SaveDraft()
    {
        var title = EditTitle.Trim();
        if (title.Length == 0)
        {
            Append("Не сохранено: у дела нет названия.");
            return;
        }
        var voice = EditVoice.Trim();

        var existing = _editingId is null ? null : Rows.FirstOrDefault(r => r.Id == _editingId);
        var task = existing?.Task ?? new TaskItem { TaskId = NewId() };
        var before = existing is null ? null : Snapshot(existing.Task);

        task.Visuals.Title = title;
        task.Visuals.Icon = StandardIcons.Normalize(EditIcon?.Glyph);
        task.Visuals.ThemeColor = "";
        task.TimeoutSeconds = Math.Clamp(EditTimeout, 5, 120);
        task.ToastSeconds = EditStdNotify ? Math.Clamp(EditToastSeconds, 1, 60) : 0;
        task.ToastScale = Math.Round(Math.Clamp(EditToastScale, 0.6, 2.5), 1);
        task.Enabled = EditEnabled;
        task.StdNotify = EditStdNotify;
        task.SoundVolume = EditVolume;
        task.Trigger.Type = EditWhen;
        task.Trigger.Time = EditTime;
        task.Trigger.Days = EditDays.Length == 0
            ? new List<string>()
            : EditDays.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(s => s.Trim()).ToList();
        task.Trigger.DateRange.StartDay = Math.Clamp(EditStartDay, 1, 31);
        task.Trigger.DateRange.EndDay = Math.Clamp(EditEndDay, 1, 31);
        task.Trigger.Hours = EditWhen == "complex_schedule"
            ? EditHours.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(s => s.Trim()).ToList()
            : new List<string>();

        // Количество повторов 0 — БЕЗ ОГРАНИЧЕНИЯ: цикл идёт, пока дело не поставят на паузу.
        // Отдельный тумблер «Повторять напоминание» сохраняет старые задачи с Enabled=false.
        task.Reminder.Enabled = EditRepeatEnabled;
        task.Reminder.IntervalType = EditIntervalType;
        task.Reminder.IntervalValue = Math.Clamp(EditIntervalValue, EditIntervalMinimum, EditIntervalMaximum);
        task.Reminder.MaxCount = Math.Clamp(EditIntervalCount, 0, EditIntervalCountMaximum);
        task.Reminder.Message = voice;

        var after = Snapshot(task);

        // Что форма НЕ показывает — сохраняем как было: свои команды и незнакомые типы.
        var previous = task.Actions.ToList();
        var untouched = previous
            .Where(a => a.Type is not ("tts" or "notify" or "url" or "command" or "python" or "script" or "program"))
            .ToList();

        // Действия по файлам узнаём по пути: аргументы (например, --key у баланса)
        // принадлежат файлу, а не форме, и должны пережить правку.
        var byPath = new Dictionary<string, TaskAction>(StringComparer.OrdinalIgnoreCase);
        foreach (var a in previous)
        {
            if (string.IsNullOrWhiteSpace(a.ScriptPath)) continue;
            if (!byPath.ContainsKey(a.ScriptPath!)) byPath[a.ScriptPath!] = a;
        }

        task.Actions.Clear();
        // Ничего не подставляем: что человек написал, то и скажем. Пусто — молчим.
        if (voice.Length > 0)
        {
            task.Actions.Add(new TaskAction { Type = "tts", Text = voice });
            task.Actions.Add(new TaskAction { Type = "notify", Message = voice, Text = voice });
        }
        if (!string.IsNullOrWhiteSpace(EditUrl))
        {
            task.Actions.Add(new TaskAction { Type = "url", Url = EditUrl.Trim() });
        }
        if (!string.IsNullOrWhiteSpace(EditCommand))
        {
            // Команда Windows: её вывод тоже уходит в голос (см. RunActionsAsync).
            task.Actions.Add(new TaskAction { Type = "command", Command = EditCommand.Trim() });
        }
        foreach (var item in EditFiles.Where(f => f is not null && !string.IsNullOrWhiteSpace(f.Path)))
        {
            var path = item.Path.Trim();
            var args = SplitArgs(item.Args);
            if (byPath.TryGetValue(path, out var same))
            {
                // Тот же файл — берём прежнее действие (тип, команду) и заменяем аргументы.
                same.Arguments = args;
                task.Actions.Add(same);
                continue;
            }
            task.Actions.Add(new TaskAction { Type = ActionTypeForFile(path), ScriptPath = path, Arguments = args });
        }
        task.Actions.AddRange(untouched);

        if (existing is null)
        {
            var added = new TaskRow(task);
            added.Rt.NextRun = ComputeNext(task, DateTime.Now, null);
            Rows.Add(added);
            Append($"Добавлено дело «{title}»: {Describe(task)}");
            if (added.Rt.NextRun is { } firstPlan)
                Append($"«{title}»: следующий запуск {firstPlan:dd.MM.yyyy HH:mm:ss}");
        }
        else
        {
            existing.RefreshAll();
            var changes = before is null ? new List<string>() : Diff(before, after);
            if (changes.Count == 0)
            {
                Append($"Дело «{title}»: сохранено без изменений");
            }
            else
            {
                Append($"Изменено дело «{title}» — {changes.Count} изм.:");
                foreach (var line in changes) Append($"   «{title}»: {line}");
            }

            // План пересчитываем сразу: иначе в списке остаётся старое время,
            // и новое «10:22» показывалось бы как «через 23 часа».
            existing.Rt.NextRun = ComputeNext(existing.Task, DateTime.Now, null);
            Append(existing.Rt.NextRun is { } replanned
                ? $"«{title}»: план пересчитан — следующий запуск {replanned:dd.MM.yyyy HH:mm:ss}"
                : $"«{title}»: план пересчитан — запусков по времени нет");
        }

        SaveTasks();
        OnPropertyChanged(nameof(CounterText));
        OnPropertyChanged(nameof(TotalCount));
        OnPropertyChanged(nameof(ActiveCount));
        IsEditorOpen = false;
    }

    /// Проверка формы без мышки (её зовёт /api/selftest/edit): открыть дело
    /// в редакторе и тут же сохранить без изменений. Так видно, что «Изменить»
    /// не падает и что действия с файлами (аргументы скрипта) пережили сохранение.
    public object SelfTestEdit(TaskRow row, string? newTime = null)
    {
        var before = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var a in row.Task.Actions)
        {
            if (string.IsNullOrWhiteSpace(a.ScriptPath)) continue;
            before.TryAdd(a.ScriptPath!, a.Arguments.Count);
        }

        bool opened;
        try
        {
            BeginEdit(row);
            if (!string.IsNullOrWhiteSpace(newTime)) EditTime = newTime;
            opened = IsEditorOpen;
        }
        catch (Exception e)
        {
            return new { ok = false, step = "begin_edit", error = e.GetType().Name + ": " + e.Message };
        }

        try
        {
            SaveDraft();
        }
        catch (Exception e)
        {
            return new { ok = false, step = "save", error = e.GetType().Name + ": " + e.Message, editor_opened = opened };
        }

        var kept = true;
        var details = new List<string>();
        foreach (var pair in before)
        {
            var now = row.Task.Actions.FirstOrDefault(a => string.Equals(a.ScriptPath, pair.Key, StringComparison.OrdinalIgnoreCase));
            if (now is null)
            {
                kept = false;
                details.Add("потерян файл: " + pair.Key);
                continue;
            }
            if (now.Arguments.Count != pair.Value)
            {
                kept = false;
                details.Add($"аргументы {pair.Key}: было {pair.Value}, стало {now.Arguments.Count}");
            }
        }

        return new
        {
            ok = opened && kept,
            editor_opened = opened,
            args_kept = kept,
            actions = row.Task.Actions.Count,
            problems = details
        };
    }

    /// Чем запускать файл: .py — питоном, .lnk/.exe/.bat/.cmd — как программу,
    /// остальное (в том числе .ps1) — скриптом.
    private static string ActionTypeForFile(string path) =>
        System.IO.Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".py" => "python",
            ".lnk" or ".exe" or ".bat" or ".cmd" => "program",
            _ => "script"
        };

    /// «--key "C:\моя папка\key" -x» → список аргументов. Кавычки — чтобы путь с пробелом
    /// остался одним аргументом.
    public static List<string> SplitArgs(string? text)
    {
        var result = new List<string>();
        if (string.IsNullOrWhiteSpace(text)) return result;

        var sb = new System.Text.StringBuilder();
        var quote = '\0';
        foreach (var ch in text)
        {
            if (quote != '\0')
            {
                if (ch == quote) quote = '\0'; else sb.Append(ch);
                continue;
            }
            if (ch is '"' or '\'')
            {
                quote = ch;
                continue;
            }
            if (char.IsWhiteSpace(ch))
            {
                if (sb.Length > 0) { result.Add(sb.ToString()); sb.Clear(); }
                continue;
            }
            sb.Append(ch);
        }
        if (sb.Length > 0) result.Add(sb.ToString());
        return result;
    }

    /// Обратно в строку для формы: аргумент с пробелом берём в кавычки.
    public static string JoinArgs(IEnumerable<string>? args)
    {
        if (args is null) return "";
        return string.Join(" ", args.Select(a => a.Contains(' ') ? $"\"{a}\"" : a));
    }

    private string NewId()
    {
        var n = 1;
        while (Rows.Any(r => r.Id == "task_" + n)) n++;
        return "task_" + n;
    }

    // ------------------------------ журнал изменений дела ------------------------------

    private static TaskSnapshot Snapshot(TaskItem t) => new(
        t.Visuals.Title,
        t.Enabled,
        t.Trigger.Type,
        t.Trigger.Time ?? "",
        string.Join(",", t.Trigger.Days),
        string.Join(",", t.Trigger.Hours),
        $"{t.Trigger.DateRange.StartDay}-{t.Trigger.DateRange.EndDay}",
        t.SoundVolume,
        t.TimeoutSeconds,
        t.ToastSeconds ?? -1,
        t.Reminder.Enabled,
        t.Reminder.IntervalType,
        t.Reminder.IntervalValue,
        t.Reminder.MaxCount,
        string.Join("; ", t.Actions.Select(a =>
            $"{a.Type}|{a.ScriptPath}|{string.Join(" ", a.Arguments)}|{a.Command}|{a.Url}|{a.Text}|{a.Message}")));

    /// Человеческое описание нового дела — одной строкой.
    private static string Describe(TaskItem t)
    {
        var plan = t.Trigger.Type switch
        {
            "daily" => $"каждый день в {t.Trigger.Time}",
            "weekly" => $"{Models.WeekDays.Label(t.Trigger.Days)} в {t.Trigger.Time}",
            "complex_schedule" => $"дни {t.Trigger.DateRange.StartDay}–{t.Trigger.DateRange.EndDay}, часы {string.Join(", ", t.Trigger.Hours)}",
            "boot" => "при включении ПК",
            _ => "вручную"
        };
        var files = t.Actions
            .Where(a => !string.IsNullOrWhiteSpace(a.ScriptPath))
            .Select(a => System.IO.Path.GetFileName(a.ScriptPath!))
            .ToList();
        var extra = files.Count > 0 ? $", файлы: {string.Join(", ", files)}" : "";
        var toast = t.ToastSeconds > 0 ? $", плашка {t.ToastSeconds} с" : "";
        return $"{plan}, громкость {t.SoundVolume}, тайм-аут {t.TimeoutSeconds} с{toast}{extra}";
    }

    /// Что изменилось между двумя снимками — построчно, по-человечески.
    private static List<string> Diff(TaskSnapshot b, TaskSnapshot a)
    {
        var lines = new List<string>();
        if (b.Time != a.Time) lines.Add($"время {Show(b.Time)} → {Show(a.Time)}");
        if (b.Type != a.Type) lines.Add($"запуск {Plan(b.Type)} → {Plan(a.Type)}");
        if (b.Days != a.Days) lines.Add($"дни {Show(b.Days)} → {Show(a.Days)}");
        if (b.Hours != a.Hours) lines.Add($"часы {Show(b.Hours)} → {Show(a.Hours)}");
        if (b.Range != a.Range) lines.Add($"дни месяца {b.Range} → {a.Range}");
        if (b.Enabled != a.Enabled) lines.Add($"включено {On(b.Enabled)} → {On(a.Enabled)}");
        if (b.Volume != a.Volume) lines.Add($"громкость {b.Volume} → {a.Volume}");
        if (b.Timeout != a.Timeout) lines.Add($"тайм-аут {b.Timeout} с → {a.Timeout} с");
        if (b.Toast != a.Toast) lines.Add($"плашка {b.Toast} с → {a.Toast} с");
        if (b.Reminder != a.Reminder) lines.Add($"повторы {On(b.Reminder)} → {On(a.Reminder)}");
        if (b.ReminderType != a.ReminderType || b.ReminderValue != a.ReminderValue)
            lines.Add($"интервал повторов {Show(b.ReminderType)} {b.ReminderValue} → {Show(a.ReminderType)} {a.ReminderValue}");
        if (b.ReminderMax != a.ReminderMax) lines.Add($"число повторов {b.ReminderMax} → {a.ReminderMax}");
        if (b.Actions != a.Actions) lines.Add("действия изменены (голос, файлы, команда или ссылка)");
        return lines;
    }

    private static string Show(string s) => string.IsNullOrWhiteSpace(s) ? "—" : s;
    private static string On(bool v) => v ? "вкл" : "выкл";

    private static string Plan(string type) => type switch
    {
        "daily" => "каждый день",
        "weekly" => "по дням недели",
        "complex_schedule" => "по датам и часам",
        "boot" => "при включении ПК",
        "manual" => "вручную",
        _ => type
    };
}

/// Строка формы «файл для запуска»: путь и его аргументы.
public sealed class EditFile : System.ComponentModel.INotifyPropertyChanged
{
    public Localizer Loc => Localizer.Instance;
    private string _path = "";
    private string _args = "";

    public string Path
    {
        get => _path;
        set { _path = value; Notify(); }
    }

    /// Аргументы одной строкой (у озвучки баланса — «--key <файл ключа>»).
    public string Args
    {
        get => _args;
        set { _args = value; Notify(); }
    }

    public override string ToString() => Path;

    public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
    private void Notify([System.Runtime.CompilerServices.CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(name));
}

/// Кнопка одного дня недели в редакторе: нажал — день включился или выключился.
public sealed class DayToggle : System.ComponentModel.INotifyPropertyChanged
{
    public DayToggle(string code, string label, string full)
    {
        Code = code;
        Label = label;
        Full = full;
    }

    /// Код дня как он лежит в задачах: Mon..Sun.
    public string Code { get; }
    /// Надпись на кнопке: Пн..Вс.
    public string Label { get; }
    /// Полное имя для подсказки: Понедельник.
    public string Full { get; }
    public string ShortLabel => Localizer.Instance["day." + Code.ToLowerInvariant()];

    private bool _isOn;
    public bool IsOn
    {
        get => _isOn;
        set
        {
            if (_isOn == value) return;
            _isOn = value;
            PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(IsOn)));
        }
    }

    public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
}

/// Снимок настроек дела — чтобы в журнале было видно, что именно изменилось.
internal sealed record TaskSnapshot(
    string Title,
    bool Enabled,
    string Type,
    string Time,
    string Days,
    string Hours,
    string Range,
    int Volume,
    int Timeout,
    int Toast,
    bool Reminder,
    string ReminderType,
    int ReminderValue,
    int ReminderMax,
    string Actions);

/// Пункт выбора значка дела.
public sealed class IconOption
{
    public string Glyph { get; init; } = "info";
    public string NameKey { get; init; } = "editor.icon.info";
    public string Name { get; init; } = "";
    public string DisplayName => Localizer.Instance[NameKey];
    public override string ToString() => $"{Glyph} {Name}";
}

/// Простая команда без параметра.
public sealed class RelayCommand : ICommand
{
    private readonly Action _action;
    public RelayCommand(Action action) => _action = action;
    public event EventHandler? CanExecuteChanged { add { } remove { } }
    public bool CanExecute(object? parameter) => true;
    public void Execute(object? parameter) => _action();
}
