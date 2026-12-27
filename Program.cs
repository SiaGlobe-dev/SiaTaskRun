/* MIT License · Copyright (c) 2026 Elena Me, SiaGlobe, SiaPLC. Source: http://siaplc.ru · Part of SIA GLOBE Ecosystem. · MANIFEST-CODE-MIT */
using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using Avalonia;
using Avalonia.Media;
using Avalonia.Platform;

namespace SiaTaskRun;

internal static class Program
{
    private static readonly object LogGate = new();
    private static readonly Stopwatch StartupWatch = Stopwatch.StartNew();
    private static readonly string RootLog = Path.Combine(AppContext.BaseDirectory, "SiaTaskRun.log");
    private static readonly string FallbackLog = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "SiaGlobe", "SiaTaskRun", "SiaTaskRun.log");

    static Program()
    {
        // Закон одного журнала: основной файл лежит рядом с exe. Старый вложенный
        // log\SiaTaskRun.log один раз переносим целиком, чтобы история не пропала.
        try
        {
            string legacy = Path.Combine(AppContext.BaseDirectory, "log", "SiaTaskRun.log");
            if (!File.Exists(RootLog) && File.Exists(legacy)) File.Move(legacy, RootLog);
        }
        catch { }
    }

    /// <summary>Миллисекунды от входа в Main до этапов старта — для журнала и приёмки.</summary>
    internal static long StartupMilliseconds => StartupWatch.ElapsedMilliseconds;

    /// <summary>
    /// Единая потокобезопасная запись в SiaTaskRun.log рядом с exe. Если папка программы
    /// недоступна, журнал уходит в %LOCALAPPDATA%\SiaGlobe\SiaTaskRun\SiaTaskRun.log.
    /// </summary>
    internal static void WriteLog(string message)
    {
        string line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {message.TrimEnd()}{Environment.NewLine}";
        lock (LogGate)
        {
            try { File.AppendAllText(RootLog, line, new UTF8Encoding(false)); return; }
            catch { }
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FallbackLog)!);
                File.AppendAllText(FallbackLog, line, new UTF8Encoding(false));
            }
            catch { }
        }
    }

    /// <summary>Очистка пользовательского журнала из окна (единый файл SiaTaskRun.log).</summary>
    internal static void ClearLog()
    {
        lock (LogGate)
        {
            try
            {
                if (File.Exists(RootLog)) File.WriteAllText(RootLog, "", new UTF8Encoding(false));
            }
            catch { }
        }
    }

    private static void LogCrash(string where, Exception? ex)
    {
        WriteLog($"ОШИБКА ({where}): {ex}");
    }

    [STAThread]
    public static void Main(string[] args)
    {
        string mode =
#if DEBUG
            "debug";
#else
            "release";
#endif
        WriteLog($"СТАРТ SiaTaskRun {typeof(Program).Assembly.GetName().Version?.ToString(3) ?? "?"} ({mode}), PID {Environment.ProcessId}");
        // Один экземпляр: вторая копия просит первую показать окно и уходит
        // (стандарт экосистемы: мьютекс + POST /api/window, директива 6).
        using var single = new Mutex(true, @"Local\SiaTaskRun_SingleInstance", out var createdNew);
        if (!createdNew)
        {
            WriteLog("Повторный запуск: прошу работающую копию показать окно");
            AskFirstInstanceToShowWindow();
            WriteLog("Повторный запуск: запрос отправлен, эта копия завершается");
            return;
        }
        WriteLog("Один экземпляр: мьютекс получен");

        AppDomain.CurrentDomain.UnhandledException += (_, e) => LogCrash("AppDomain", e.ExceptionObject as Exception);
        System.Threading.Tasks.TaskScheduler.UnobservedTaskException += (_, e) => LogCrash("Task", e.Exception);

        try
        {
            WriteLog("Avalonia: старт цикла приложения");
            BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
            WriteLog("Avalonia: цикл приложения завершён штатно");
        }
        catch (Exception e)
        {
            LogCrash("Main", e);
            throw;
        }
    }

    /// Вторая копия: попросить первую показать окно. Порт — из config.json рядом с программой.
    private static void AskFirstInstanceToShowWindow()
    {
        try
        {
            var cfg = Path.Combine(AppContext.BaseDirectory, "config.json");
            if (!File.Exists(cfg)) return;

            using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(cfg, System.Text.Encoding.UTF8));
            if (!doc.RootElement.TryGetProperty("port", out var portNode) || !portNode.TryGetInt32(out var port)) return;
            if (port <= 0) return;

            using var http = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(5) };
            http.PostAsync($"http://127.0.0.1:{port}/api/window",
                new System.Net.Http.StringContent("{}", System.Text.Encoding.UTF8, "application/json"))
                .Wait(TimeSpan.FromSeconds(5));
        }
        catch { }
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            // Цветные эмодзи: Windows рисует их шрифтом Segoe UI Emoji, а он должен
            // подхватываться как запасной для основного шрифта.
            .With(new FontManagerOptions
            {
                DefaultFamilyName = "Segoe UI",
                FontFallbacks = new[]
                {
                    new FontFallback { FontFamily = new FontFamily("Segoe UI Emoji") }
                }
            })
            .LogToTrace();
}
