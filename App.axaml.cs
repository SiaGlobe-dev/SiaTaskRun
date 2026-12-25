/* MIT License · Copyright (c) 2026 Elena Me, SiaGlobe, SiaPLC. Source: http://siaplc.ru · Part of SIA GLOBE Ecosystem. · MANIFEST-CODE-MIT */
using System;
using System.ComponentModel;
using System.IO;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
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
            try { Log?.Invoke("Голос: движок перезапускался — фоновая ошибка чтения, на дела это не влияет"); } catch { }
            return;
        }
        try { Log?.Invoke($"ОШИБКА ({where}): {e?.GetType().Name}: {e?.Message}"); } catch { }
    }

    private TrayIcon? _tray;
    private MainWindow? _window;
    private MainViewModel? _vm;
    private NativeMenuItem? _trayOpen;
    private NativeMenuItem? _trayExit;
    /// Какая тема сейчас нарисована в иконке трея/окна (для диагностики IPC).
    public static string TrayIconTheme { get; private set; } = "";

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

            RuntimeSettings.Load();
            Localizer.Instance.Initialize(Path.Combine(AppContext.BaseDirectory, "lang"));
            Localizer.Instance.SetLanguage(RuntimeSettings.Current.Language, persist: false);
            ThemeManager.Initialize(Path.Combine(AppContext.BaseDirectory, "themes"));
            ThemeManager.Apply(RuntimeSettings.Current.Theme, persist: false);

            var icon = TrayIconFactory.Create(ThemeManager.Current) ?? LoadAppIcon();
            TrayIconTheme = ThemeManager.Current.Id;
            var vm = new MainViewModel();
            _vm = vm;
            Log = vm.Append;

            AppDomain.CurrentDomain.UnhandledException += (_, e) => LogError("AppDomain", e.ExceptionObject as Exception);
            System.Threading.Tasks.TaskScheduler.UnobservedTaskException += (_, e) => { LogError("Task", e.Exception); e.SetObserved(); };
            Dispatcher.UIThread.UnhandledException += (_, e) => { LogError("UI", e.Exception); e.Handled = true; };

            _window = new MainWindow { DataContext = vm };
            vm.ShowWindowRequested = ShowMainWindow;
            if (icon is not null) _window.Icon = icon;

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

            Localizer.Instance.PropertyChanged += OnLocalizerChanged;
            ThemeManager.Changed += OnThemeChanged;
            desktop.Exit += (_, _) =>
            {
                vm.SaveTasks();
                Localizer.Instance.PropertyChanged -= OnLocalizerChanged;
                ThemeManager.Changed -= OnThemeChanged;
                try { _tray?.Dispose(); } catch { }
                _tray = null;
            };

            if (RuntimeSettings.Current.StartInTray)
            {
                _window.ShowInTaskbar = false;
            }
            else
            {
                desktop.MainWindow = _window;
                _window.Show();
                if (RuntimeSettings.Current.OpenMaximized) _window.WindowState = WindowState.Maximized;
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

    private void OnThemeChanged() => Dispatcher.UIThread.Post(() =>
    {
        var icon = TrayIconFactory.Create(ThemeManager.Current);
        if (icon is null) return;
        TrayIconTheme = ThemeManager.Current.Id;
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
        _window.WindowState = RuntimeSettings.Current.OpenMaximized ? WindowState.Maximized : WindowState.Normal;
        _window.Activate();
        _window.Focus();
    }
}
