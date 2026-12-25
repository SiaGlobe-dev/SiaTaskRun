/* MIT License · Copyright (c) 2026 Elena Me, SiaGlobe, SiaPLC. Source: http://siaplc.ru · Part of SIA GLOBE Ecosystem. · MANIFEST-CODE-MIT */
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace SiaTaskRun.Models;

/// Дело: то же, что в SiaTaskRun, чтобы файл задач можно было перенести как есть.
public sealed class TaskItem
{
    public string TaskId { get; set; } = "";
    public bool Enabled { get; set; } = true;
    public int SoundVolume { get; set; } = 100;
    public bool StdNotify { get; set; } = true;
    public TaskVisuals Visuals { get; set; } = new();
    public TaskTrigger Trigger { get; set; } = new();
    public TaskReminder Reminder { get; set; } = new();
    public int TimeoutSeconds { get; set; } = 60;

    /// Сколько секунд висит плашка у ЭТОГО дела: 0 — не показывать, N — показывать N секунд,
    /// null (в старых файлах поля нет) — как в настройках программы.
    public int? ToastSeconds { get; set; }
    /// Масштаб плашки у этого дела: 0.6–2.5 с шагом 0.1; null — общий масштаб оболочки.
    public double? ToastScale { get; set; }
    public List<TaskAction> Actions { get; set; } = new();
}

public sealed class TaskVisuals
{
    public string Title { get; set; } = "";
    public string Icon { get; set; } = "📌";
    public string ThemeColor { get; set; } = "#7c3aed";
}

public sealed class TaskTrigger
{
    public string Type { get; set; } = "daily";          // daily | weekly | complex_schedule | boot | manual
    public string? Time { get; set; } = "09:00";
    public List<string> Days { get; set; } = new();      // Mon..Sun
    public string? Expression { get; set; }
    public TaskDateRange DateRange { get; set; } = new(); // период: числа месяца
    public List<string> DaysOfWeek { get; set; } = new();
    public List<string> Hours { get; set; } = new();      // часы запуска в периоде
}

public sealed class TaskDateRange
{
    public int StartDay { get; set; } = 1;
    public int EndDay { get; set; } = 30;
}

public sealed class TaskReminder
{
    public bool Enabled { get; set; }
    public string IntervalType { get; set; } = "minutes"; // seconds | minutes | hours
    public int IntervalValue { get; set; } = 5;
    public int MaxCount { get; set; } = 5;                // 0 — без ограничения
    public string Message { get; set; } = "";
}

public sealed class TaskAction
{
    public string Type { get; set; } = "tts";             // tts | notify | url | python | script | command
    public string? Text { get; set; }
    public string? ScriptPath { get; set; }
    public List<string> Arguments { get; set; } = new();
    public string? Command { get; set; }
    public string? Url { get; set; }
    public string? Message { get; set; }
}

/// Файл задач целиком: tasks.json рядом с программой.
public sealed class TaskFile
{
    public List<TaskItem> Tasks { get; set; } = new();
}

/// Состояние задачи на этот запуск программы (в файл не пишется).
public sealed class TaskRuntime
{
    public string Status { get; set; } = "plan";           // plan | paused | error
    public string LastMessage { get; set; } = "";
    /// Режим напоминания включён: дело само не выключится, пока не кончатся повторы
    /// или человек не нажмёт «↩ По плану» / паузу.
    public bool ReminderActive { get; set; }
    public System.DateTime? NextRun { get; set; }
    public System.DateTime? NextReminder { get; set; }
    public System.DateTime? MutedUntil { get; set; }
    public int RemindDone { get; set; }
    public System.DateTime? LastFired { get; set; }
    /// «Хватит на час» для дела без повторов: разово вернуться в это время.
    public System.DateTime? SnoozeUntil { get; set; }
}
