/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System;
using System.IO;
using System.Reflection;
using System.Text.Json;
using SiaGlobe.UI.Kit.Contracts;
using SiaTaskRun.Services;

namespace SiaTaskRun;

/// <summary>
/// Прикладная часть SiaTaskRun для SiaGlobe.UI.Kit: метаданные сборки, локализация,
/// счётчик команд канала и штатная команда проверки обновлений из шапки.
/// </summary>
public sealed class TaskRunProgramHost : ISiaProgramHost
{
    public static string VersionText =>
        typeof(TaskRunProgramHost).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";

    public string ApplicationId => "SiaTaskRun";
    public string Version => VersionText;

#if DEBUG
    public string BuildMode => "debug";
#else
    public string BuildMode => "release";
#endif

    public string BuildTime
    {
        get
        {
            try
            {
                string path = Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "SiaTaskRun.exe");
                return File.GetLastWriteTime(path).ToString("dd.MM.yyyy HH:mm");
            }
            catch { return "—"; }
        }
    }

    public string BookNumber => ReadConfigString("book_number") is { Length: > 0 } value ? value : "—";
    public string GetText(string key) => Localizer.Instance[key];
    public string FormatText(string key, params object[] args) => Localizer.Instance.Format(key, args);
    public void SetLanguage(string language) => Localizer.Instance.SetLanguage(language, persist: false);
    public string PipeName => "sia.taskrun";

    /// <summary>Живой счётчик команд канала для карточки «О программе».</summary>
    public Func<int>? CommandCountProvider { get; set; }
    public int CommandCount => CommandCountProvider?.Invoke() ?? 0;
    public event Action<int>? CommandCountChanged { add { } remove { } }

    /// <summary>Штатный вход обновления — иконка ICON-001 в шапке SiaShellWindow (команда updates.check).</summary>
    public Func<string?>? UpdateCheckHandler { get; set; }

    public string? ExecuteCommand(string command)
        => command == SiaBuiltInCommands.UpdatesCheck ? UpdateCheckHandler?.Invoke() : null;

    /// <summary>Журнал восстановления SiaUpdater из ядра идёт в общий SiaTaskRun.log.</summary>
    public void WriteLog(string message) => Program.WriteLog(message);

    private static string? ReadConfigString(string name)
    {
        try
        {
            string path = Path.Combine(AppContext.BaseDirectory, "config.json");
            if (!File.Exists(path)) return null;
            using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(path));
            return doc.RootElement.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString()?.Trim() : null;
        }
        catch { return null; }
    }
}
