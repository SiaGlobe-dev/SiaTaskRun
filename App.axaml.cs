/* MIT License · Copyright (c) 2026 Elena Me, SiaGlobe, SiaPLC. Source: http://siaplc.ru · Part of SIA GLOBE Ecosystem. · MANIFEST-CODE-MIT */
using System;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using SiaGlobe.UI.Kit;
using SiaGlobe.UI.Kit.Composition;
using SiaGlobe.UI.Kit.Contracts;
using SiaGlobe.UI.Kit.Theming;
using SiaTaskRun.Services;
using SiaTaskRun.ViewModels;

namespace SiaTaskRun;

public partial class App : Application
{
    public static Action<string>? Log;

    public static void LogError(string where, Exception? e)
    {
        var message = e?.Message ?? "";
        if (message.Contains("Операция ввода/вывода была прервана", StringComparison.Ordinal) ||
            message.Contains("I/O operation has been aborted", StringComparison.OrdinalIgnoreCase) ||
            message.Contains("has been aborted", StringComparison.OrdinalIgnoreCase))
        {
            Program.WriteLog($"{where}: движок перезапускался — фоновая ошибка чтения, на дела это не влияет");
            try { Log?.Invoke("Голос: движок перезапускался — фоновая ошибка чтения, на дела это не влияет"); } catch { }
            return;
        }
        // Стек ошибки — всегда в корневой журнал, даже если UI-журнал ещё не подключён.
        Program.WriteLog($"ОШИБКА ({where}): {e}");
        try { Log?.Invoke($"ОШИБКА ({where}): {e?.GetType().Name}: {e?.Message}"); } catch { }
    }

    private TrayIcon? _tray;
    private MainWindow? _window;
    private MainViewModel? _vm;
    private NativeMenuItem? _trayOpen;
    private NativeMenuItem? _trayExit;
    /// <summary>Какая тема сейчас нарисована в иконке трея/окна (для диагностики IPC).</summary>
    public static string TrayIconTheme { get; private set; } = "";
    private string _iconTheme = "";

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    private static WindowIcon? LoadAppIcon()
    {
        try
        {
            using var raw = typeof(App).Assembly.GetManifestResourceStream("SiaTaskRun.Assets.icon.ico");
            if (raw is null) return null;
            var ms = new MemoryStream();
            raw.CopyTo(ms);
            ms.Position = 0;
            return new WindowIcon(ms);
        }
        catch { return null; }
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            // Перехват ставим ДО любых этапов старта: и UI-исключение, и фоновая задача
            // должны попасть в SiaTaskRun.log со стеком, а не disappear.
            AppDomain.CurrentDomain.UnhandledException += (_, e) => LogError("AppDomain", e.ExceptionObject as Exception);
            System.Threading.Tasks.TaskScheduler.UnobservedTaskException += (_, e) => { LogError("Task", e.Exception); e.SetObserved(); };
            Dispatcher.UIThread.UnhandledException += (_, e) => { LogError("UI", e.Exception); e.Handled = true; };
            string stage = "1/10 локализация и миграция ui.json";
            try
            {
            Program.WriteLog($"ЭТАП {stage}: начало");

            string baseDir = AppContext.BaseDirectory;
            Localizer.Instance.Initialize(Path.Combine(baseDir, "lang"));

            // ДО SiaUiBootstrap.Use: переносим живые значения shell.json (включая privacy)
            // в канонический ui.json. Мёртвый старый ui.json источником настроек не является.
            UiStateMigration.EnsureMigrated(baseDir);
            Program.WriteLog($"ЭТАП {stage}: OK к {Program.StartupMilliseconds} мс");

            stage = "2/10 чтение и проверка ui.manifest.json";
            Program.WriteLog($"ЭТАП {stage}: начало");
            Assembly assembly = Assembly.GetExecutingAssembly();
            string manifestResource = assembly.GetManifestResourceNames()
                .Single(n => n.EndsWith("ui.manifest.json", StringComparison.Ordinal));
            string manifestJson;
            using (Stream manifest = assembly.GetManifestResourceStream(manifestResource)
                                      ?? throw new InvalidOperationException("ui.manifest.json не встроен в SiaTaskRun"))
            using (var reader = new StreamReader(manifest, Encoding.UTF8))
                manifestJson = reader.ReadToEnd();
            SiaAppDescriptor descriptor = SiaManifestLoader.Load(manifestJson);
            Program.WriteLog($"ЭТАП {stage}: OK к {Program.StartupMilliseconds} мс — {descriptor.App.Id}");

            stage = "3/10 SiaGlobe.UI.Kit runtime";
            Program.WriteLog($"ЭТАП {stage}: начало");
            var host = new TaskRunProgramHost();
            SiaUiRuntime runtime = SiaUiBootstrap.Use(descriptor, host,
                Path.Combine(baseDir, "ui.json"), Path.Combine(baseDir, "shell.json"));
            runtime.ApplyToApplication();
            Program.WriteLog($"ЭТАП {stage}: OK к {Program.StartupMilliseconds} мс — тема {runtime.State.ThemeId}, язык {runtime.State.Language}");

            stage = "4/10 значок приложения";
            Program.WriteLog($"ЭТАП {stage}: начало");
            var icon = TrayIconFactory.Create(SiaThemeRuntime.Current) ?? LoadAppIcon();
            TrayIconTheme = SiaThemeRuntime.Current.Id;
            _iconTheme = SiaThemeRuntime.Current.Id;
            Program.WriteLog($"ЭТАП {stage}: OK к {Program.StartupMilliseconds} мс — {(icon is null ? "запасной значок не найден" : "значок получен")}");

            stage = "5/10 профиль, tasks.json и локальный API";
            Program.WriteLog($"ЭТАП {stage}: начало (подэтапы ДАННЫЕ 1/7…7/7 ниже)");
            var vm = new MainViewModel();
            _vm = vm;
            Log = vm.Append;
            Program.WriteLog($"ЭТАП {stage}: OK к {Program.StartupMilliseconds} мс — дел {vm.Rows.Count}; голос отложен");

            stage = "6/10 главное окно";
            Program.WriteLog($"ЭТАП {stage}: начало");
            _window = new MainWindow(runtime, vm);
            host.UpdateCheckHandler = _window.CheckUpdatesFromHeader;
            host.CommandCountProvider = () => _window.CommandCount;
            vm.ShowWindowRequested = ShowMainWindow;
            if (icon is not null) _window.Icon = icon;
            Program.WriteLog($"ЭТАП {stage}: OK к {Program.StartupMilliseconds} мс");

            stage = "7/10 трей и меню";
            Program.WriteLog($"ЭТАП {stage}: начало");
            var menu = new NativeMenu();
            _trayOpen = new NativeMenuItem { Header = Localizer.Instance["tray.open"] };
            _trayOpen.Click += (_, _) => ShowMainWindow();
            _trayExit = new NativeMenuItem { Header = Localizer.Instance["tray.exit"] };
            _trayExit.Click += (_, _) =>
            {
                vm.SaveTasks();
                _window?.AllowClose();
                desktop.Shutdown();
            };
            menu.Add(_trayOpen);
            menu.Add(new NativeMenuItemSeparator());
            menu.Add(_trayExit);

            _tray = new TrayIcon
            {
                Icon = icon,
                ToolTipText = "SiaTaskRun",
                IsVisible = true,
                Menu = menu
            };
            _tray.Clicked += (_, _) => ShowMainWindow();
            var icons = new TrayIcons();
            TrayIcon.SetIcons(this, icons);
            icons.Add(_tray);
            Program.WriteLog($"ЭТАП {stage}: OK к {Program.StartupMilliseconds} мс");

            stage = "8/10 подписки и штатный выход";
            Program.WriteLog($"ЭТАП {stage}: начало");
            Localizer.Instance.PropertyChanged += OnLocalizerChanged;
            runtime.Changed += OnRuntimeChanged;
            desktop.Exit += (_, _) =>
            {
                Program.WriteLog("ВЫХОД: штатное завершение SiaTaskRun");
                vm.SaveTasks();
                Localizer.Instance.PropertyChanged -= OnLocalizerChanged;
                runtime.Changed -= OnRuntimeChanged;
                try { _tray?.Dispose(); } catch { }
                _tray = null;
            };
            Program.WriteLog($"ЭТАП {stage}: OK к {Program.StartupMilliseconds} мс");

            stage = "9/10 первичный показ окна или трея";
            Program.WriteLog($"ЭТАП {stage}: начало");
            if (runtime.State.StartInTray)
            {
                _window.ShowInTaskbar = false;
            }
            else
            {
                desktop.MainWindow = _window;
                _window.Show();
                if (runtime.State.OpenMaximized) _window.WindowState = WindowState.Maximized;
            }
            Program.WriteLog($"ЭТАП {stage}: OK к {Program.StartupMilliseconds} мс — {(runtime.State.StartInTray ? "старт в трее (start_in_tray=true)" : "главное окно показано")}");

            stage = "10/10 постановка фоновой загрузки";
            // Только после того, как окно/трей уже готовы и интерфейс обработал первичную
            // отрисовку, уходим в фон: Python, torch, проверка моделей и запуск движка
            // больше не задерживают появление программы.
            Dispatcher.UIThread.Post(() =>
            {
                Program.WriteLog($"ЭТАП 10/10: UI готов к работе за {Program.StartupMilliseconds} мс; запускаю фон");
                try { vm.StartBackgroundStartup(); }
                catch (Exception error) { Program.WriteLog("ОШИБКА [старт фоновой загрузки]: " + error); }
            }, DispatcherPriority.ApplicationIdle);
            Program.WriteLog($"ЭТАП {stage}: OK к {Program.StartupMilliseconds} мс — фон поставлен в очередь ApplicationIdle");
            }
            catch (Exception error)
            {
                Program.WriteLog($"СБОЙ НА ЭТАПЕ [{stage}]: {error}");
                throw;
            }
        }
        base.OnFrameworkInitializationCompleted();
    }

    private void OnLocalizerChanged(object? sender, PropertyChangedEventArgs e)
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (_trayOpen is not null) _trayOpen.Header = Localizer.Instance["tray.open"];
            if (_trayExit is not null) _trayExit.Header = Localizer.Instance["tray.exit"];
        });
    }

    /// <summary>Живая смена темы/шрифта/языка в ядре: перерисовать значок трея и окна.</summary>
    private void OnRuntimeChanged() => Dispatcher.UIThread.Post(() =>
    {
        string id = SiaThemeRuntime.Current.Id;
        if (string.Equals(id, _iconTheme, StringComparison.OrdinalIgnoreCase)) return;
        var icon = TrayIconFactory.Create(SiaThemeRuntime.Current);
        if (icon is null) return;
        _iconTheme = id;
        TrayIconTheme = id;
        if (_window is not null) _window.Icon = icon;
        if (_tray is not null) _tray.Icon = icon;
    });

    private void ShowMainWindow()
    {
        if (_window is null) return;
        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.MainWindow = _window;
        _window.ShowInTaskbar = true;
        if (!_window.IsVisible) _window.Show();
        _window.WindowState = TaskRunUi.Runtime.State.OpenMaximized ? WindowState.Maximized : WindowState.Normal;
        _window.Activate();
        _window.Focus();
    }
}
