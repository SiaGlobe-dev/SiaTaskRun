/* MIT License · Copyright (c) 2026 Elena Me, SiaGlobe, SiaPLC. Source: http://siaplc.ru · Part of SIA GLOBE Ecosystem. · MANIFEST-CODE-MIT */
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using SiaTaskRun.Models;

namespace SiaTaskRun.Services;

/// Файл задач рядом с программой + перенос дел из старой SiaTaskRun.
public static class TaskStore
{
    public static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static string PathFor(string dir) => System.IO.Path.Combine(dir, "tasks.json");

    public static List<TaskItem> Load(string dir)
    {
        var path = PathFor(dir);
        if (!File.Exists(path)) return new List<TaskItem>();
        try
        {
            var file = JsonSerializer.Deserialize<TaskFile>(File.ReadAllText(path, Encoding.UTF8), Json);
            var list = file?.Tasks ?? new List<TaskItem>();
            foreach (var t in list) Normalize(t);
            if (RepairScriptPaths(list, dir)) Save(dir, list);
            return list;
        }
        catch
        {
            return new List<TaskItem>();
        }
    }

    /// Скрипты переезжают вместе с программой: если в деле записан полный путь
    /// с чужого компьютера, а рядом с программой есть файл с тем же именем —
    /// меняем путь на относительный («scripts\balance.py»). Так дело работает
    /// после обновления, даже если tasks.json пришёл со старым путём.
    public static bool RepairScriptPaths(List<TaskItem> tasks, string dir)
    {
        var changed = false;
        foreach (var t in tasks)
        {
            foreach (var a in t.Actions)
            {
                var p = a?.ScriptPath;
                if (string.IsNullOrWhiteSpace(p) || File.Exists(p) || Path.IsPathRooted(p) is false) continue;

                var name = Path.GetFileName(p);
                if (name.Length == 0) continue;

                foreach (var sub in new[] { "scripts", "voice\\Engine", "" })
                {
                    var candidate = Path.Combine(dir, sub, name);
                    if (!File.Exists(candidate)) continue;
                    a!.ScriptPath = sub.Length == 0 ? name : Path.Combine(sub, name);
                    changed = true;
                    break;
                }
            }
        }
        return changed;
    }

    /// Привести дело к рабочему виду.
    /// Старая SiaTaskRun пишет в файл «пустые» поля буквально: "date_range": null,
    /// "reminder": null. System.Text.Json при явном null перезаписывает значение
    /// по умолчанию (= new()) на null — и первое же обращение к вложенному полю
    /// падает NullReferenceException (не открывалась форма «Изменить», падал «Пуск»).
    /// Чиним один раз здесь, чтобы остальной код не проверял null на каждом шагу.
    public static void Normalize(TaskItem t)
    {
        if (t is null) return;

        t.Visuals = t.Visuals ?? new TaskVisuals();
        t.Trigger = t.Trigger ?? new TaskTrigger();
        t.Trigger.DateRange = t.Trigger.DateRange ?? new TaskDateRange();
        t.Trigger.Days = t.Trigger.Days ?? new List<string>();
        t.Trigger.Hours = t.Trigger.Hours ?? new List<string>();
        t.Trigger.DaysOfWeek = t.Trigger.DaysOfWeek ?? new List<string>();
        t.Reminder = t.Reminder ?? new TaskReminder();
        t.Actions = t.Actions ?? new List<TaskAction>();

        foreach (var a in t.Actions)
        {
            if (a is null) continue;
            a.Arguments = a.Arguments ?? new List<string>();
            if (string.IsNullOrWhiteSpace(a.Type)) a.Type = "tts";
        }

        if (string.IsNullOrWhiteSpace(t.Trigger.Type)) t.Trigger.Type = "daily";
        t.Visuals.Icon = StandardIcons.Normalize(t.Visuals.Icon);
        // Цвет значка больше не выбирается: значки монохромные по Стандарту №1.
        t.Visuals.ThemeColor = "";
        if (t.ToastScale.HasValue)
            t.ToastScale = Math.Round(Math.Clamp(t.ToastScale.Value, 0.6, 2.5) * 10.0) / 10.0;
        if (t.TimeoutSeconds <= 0) t.TimeoutSeconds = 60;
        if (t.ToastSeconds is < 0) t.ToastSeconds = 0;
        if (t.ToastSeconds is > 120) t.ToastSeconds = 120;
        NormalizeVolume(t);
    }

    /// Старые задачи хранили «уровень» 0–3, а не проценты. Иначе баланс играл на громкости 1%.
    public static void NormalizeVolume(TaskItem t)
    {
        if (t.SoundVolume < 0) t.SoundVolume = 0;
        if (t.SoundVolume <= 3)
        {
            t.SoundVolume = t.SoundVolume switch
            {
                0 => 0,
                1 => 40,
                2 => 70,
                _ => 100
            };
        }
        if (t.SoundVolume > 100) t.SoundVolume = 100;
    }

    public static void Save(string dir, IEnumerable<TaskItem> tasks)
    {
        var list = new List<TaskItem>(tasks);
        // В файл пишем только целые дела: ни одного null в полях, которые код читает напрямую.
        foreach (var t in list) Normalize(t);
        var file = new TaskFile { Tasks = list };
        var tmp = PathFor(dir) + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(file, Json), new UTF8Encoding(false));
        File.Move(tmp, PathFor(dir), true);
    }

    /// Забрать дела из папки SiaTaskRun (если там есть tasks.json).
    public static int ImportFrom(string sourceFile, string dir, List<TaskItem> into)
    {
        try
        {
            if (!File.Exists(sourceFile)) return 0;
            var file = JsonSerializer.Deserialize<TaskFile>(File.ReadAllText(sourceFile, Encoding.UTF8), Json);
            if (file?.Tasks is null) return 0;

            var known = new HashSet<string>();
            foreach (var t in into) known.Add(t.TaskId);

            var added = 0;
            foreach (var t in file.Tasks)
            {
                if (t is null) continue;
                if (string.IsNullOrWhiteSpace(t.TaskId)) t.TaskId = "task_import_" + (into.Count + added + 1);
                if (known.Contains(t.TaskId)) continue;
                Normalize(t);
                into.Add(t);
                known.Add(t.TaskId);
                added++;
            }
            if (added > 0) Save(dir, into);
            return added;
        }
        catch
        {
            return 0;
        }
    }
}
