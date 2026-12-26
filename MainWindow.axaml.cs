/* MIT License · Copyright (c) 2026 Elena Me, SiaGlobe, SiaPLC. Source: http://siaplc.ru · Part of SIA GLOBE Ecosystem. · MANIFEST-CODE-MIT */
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SiaTaskRun.Controls;
using SiaTaskRun.Services;
using SiaTaskRun.ViewModels;
using SiaTaskRun.Views;
using IOPath = System.IO.Path;

namespace SiaTaskRun;

public partial class MainWindow : Window
{
    private static readonly (string Button, string Id)[] ThemeButtons =
    {
        ("ThemeLumaButton", "luma-1"),
        ("ThemeVectraButton", "vectra-9"),
        ("ThemeKiberButton", "kiber-7"),
    };

    private readonly PipeServer _pipe = new("sia.taskrun");
    private readonly DispatcherTimer _pipePulseTimer;
    private bool _allowClose;
    private bool _pipeActive;
    private int _pipeCount;
    private string _pipeLast = "";
    private SettingsWindow? _settingsWindow;
    private TaskEditorWindow? _editorWindow;
    private VoiceSettingsWindow? _voiceWindow;
    private MainViewModel? _hookedVm;

    public MainWindow()
    {
        InitializeComponent();
        WindowChrome.AttachDrag(this, HeaderBar);
        _pipePulseTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(900) };
        _pipePulseTimer.Tick += (_, _) => { _pipePulseTimer.Stop(); _pipeActive = false; UpdatePipeStatus(); };
        _pipe.Activity += OnPipeActivity;
        _pipe.Start(HandlePipeAsync);
        UpdatePipeStatus();

        DataContextChanged += (_, _) => HookViewModel();
        Localizer.Instance.PropertyChanged += OnLocalizerChanged;
        RuntimeSettings.Changed += OnRuntimeSettingsChanged;
        Closing += (_, e) =>
        {
            if (_allowClose) return;
            e.Cancel = true;
            Hide();
            ShowInTaskbar = false;
        };
        Closed += (_, _) =>
        {
            Localizer.Instance.PropertyChanged -= OnLocalizerChanged;
            RuntimeSettings.Changed -= OnRuntimeSettingsChanged;
            _pipePulseTimer.Stop();
            _pipe.Activity -= OnPipeActivity;
            _pipe.Dispose();
            try { _settingsWindow?.Close(); } catch { }
            try { _editorWindow?.Close(); } catch { }
            try { _voiceWindow?.Close(); } catch { }
            if (_hookedVm is not null) _hookedVm.ShowVoiceWindowRequested -= ShowVoiceSettings;
        };
        UpdateActive();
        UpdatePrivacyVisual();
        ApplyAppearance();
    }

    public void AllowClose() => _allowClose = true;
    private MainViewModel? Vm => DataContext as MainViewModel;

    private void HookViewModel()
    {
        if (_hookedVm is not null)
        {
            _hookedVm.PropertyChanged -= OnVmPropertyChanged;
            _hookedVm.ShowVoiceWindowRequested -= ShowVoiceSettings;
        }
        _hookedVm = Vm;
        if (_hookedVm is not null)
        {
            _hookedVm.PropertyChanged += OnVmPropertyChanged;
            _hookedVm.ShowVoiceWindowRequested = ShowVoiceSettings;
        }
        UpdateActive();
        UpdatePrivacyVisual();
        UpdatePipeStatus();
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.IsEditorOpen))
        {
            if (Vm?.IsEditorOpen == true) ShowEditor();
            else _editorWindow?.Close();
        }
    }

    private void OnLocalizerChanged(object? sender, PropertyChangedEventArgs e) => Dispatcher.UIThread.Post(() =>
    {
        UpdateActive();
        Vm?.RefreshLocalization();
        UpdatePipeStatus();
        UpdatePrivacyVisual();
        UpdateMaxIcon();
    });

    private void OnRuntimeSettingsChanged() => Dispatcher.UIThread.Post(() =>
    {
        ApplyAppearance();
        UpdateActive();
        UpdatePrivacyVisual();
        Vm?.RaiseUi();
        UpdateMaxIcon();
    });

    public void ApplyAppearance()
    {
        var host = UiScaleHost;
        double scale = RuntimeSettings.Current.UiScale;
        host.LayoutTransform = Math.Abs(scale - 1.0) < 0.001 ? null : new ScaleTransform(scale, scale);
    }

    private static IBrush ThemeBrush(string key)
    {
        try { return Application.Current?.Resources[key] as IBrush ?? Brushes.Transparent; }
        catch { return Brushes.Transparent; }
    }

    private void OnPrivacyClick(object? sender, RoutedEventArgs e) => SetPrivacy(!RuntimeSettings.Current.Privacy);

    /// <summary>Общий режим приватности: ICON-004-1 скрыто (по умолчанию) ↔ ICON-004-2 показано.</summary>
    public void SetPrivacy(bool hidden)
    {
        if (RuntimeSettings.Current.Privacy != hidden)
            RuntimeSettings.Update(state => state.Privacy = hidden);
        UpdatePrivacyVisual();
    }

    public void UpdatePrivacyVisual()
    {
        bool hidden = RuntimeSettings.Current.Privacy;
        PrivacyIcon.Key = hidden ? "privacy" : "eye";
        PrivacyIcon.Stroke = ThemeBrush(hidden ? "FlAccentBrush" : "FlHeaderTextBrush");
        PrivacyButton.Background = hidden ? ThemeBrush("FlAccentSoftBrush") : Brushes.Transparent;
        PrivacyButton.BorderBrush = hidden ? ThemeBrush("FlAccentBrush") : Brushes.Transparent;
        PrivacyButton.BorderThickness = hidden ? new Thickness(1.5) : new Thickness(0);
        ToolTip.SetTip(PrivacyButton, Localizer.Instance[hidden ? "header.privacy_show_tip" : "header.privacy_hide_tip"]);
        _hookedVm?.RefreshPrivacyDisplay();
    }

    private void UpdateActive()
    {
        string language = Localizer.Instance.Language;
        foreach (var (name, code) in new[] { ("LangRuButton", "ru"), ("LangEnButton", "en"), ("LangZhButton", "zh") })
            NamedButton(name)?.Classes.Set("active", language == code);
        string theme = ThemeManager.Current.Id;
        foreach (var (name, id) in ThemeButtons)
        {
            if (NamedButton(name) is not { } button) continue;
            var spec = ThemeManager.Find(id);
            button.Content = spec?.DisplayName ?? id;
            button.IsVisible = spec is not null;
            button.Classes.Set("active", theme.Equals(id, StringComparison.OrdinalIgnoreCase));
        }
    }

    private Button? NamedButton(string name) => name switch
    {
        "LangRuButton" => LangRuButton,
        "LangEnButton" => LangEnButton,
        "LangZhButton" => LangZhButton,
        "ThemeLumaButton" => ThemeLumaButton,
        "ThemeVectraButton" => ThemeVectraButton,
        "ThemeKiberButton" => ThemeKiberButton,
        _ => null,
    };

    private void OnLangClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string code }) SelectLanguage(code);
    }

    public void SelectLanguage(string code)
    {
        if (!Localizer.Instance.HasLanguage(code)) return;
        Localizer.Instance.SetLanguage(code);
        UpdateActive();
        Vm?.RefreshLocalization();
        UpdatePipeStatus();
    }

    private void OnThemeClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string id }) SelectTheme(id);
    }

    public void SelectTheme(string id)
    {
        var spec = ThemeManager.Find(id);
        if (spec is null) return;
        ThemeManager.Apply(spec.Id);
        UpdateActive();
    }

    private void OnSettingsClick(object? sender, RoutedEventArgs e) => ShowSettings();
    private void OnVoiceClick(object? sender, RoutedEventArgs e) => ShowVoiceSettings();

    public void ShowSettings()
    {
        if (_settingsWindow is { IsVisible: true })
        {
            _settingsWindow.Activate();
            return;
        }
        var window = new SettingsWindow(this);
        _settingsWindow = window;
        window.Closed += (_, _) => { if (ReferenceEquals(_settingsWindow, window)) _settingsWindow = null; };
        window.Show();
        window.Activate();
    }

    /// <summary>Единственное стандартное окно голоса. Немодально, без Owner/Topmost и без второй копии.</summary>
    public void ShowVoiceSettings()
    {
        if (_voiceWindow is { IsVisible: true })
        {
            if (_voiceWindow.WindowState == WindowState.Minimized) _voiceWindow.WindowState = WindowState.Normal;
            _voiceWindow.Activate();
            return;
        }
        if (Vm is null) return;
        var window = new VoiceSettingsWindow(this, Vm);
        _voiceWindow = window;
        window.Closed += (_, _) => { if (ReferenceEquals(_voiceWindow, window)) _voiceWindow = null; };
        window.Show();
        window.Activate();
    }

    private void ShowEditor()
    {
        if (_editorWindow is { IsVisible: true })
        {
            _editorWindow.Activate();
            return;
        }
        if (Vm is null) return;
        var window = new TaskEditorWindow(this, Vm);
        _editorWindow = window;
        window.Closed += (_, _) => { if (ReferenceEquals(_editorWindow, window)) _editorWindow = null; };
        window.Show();
        window.Activate();
    }

    private void OnAddTask(object? sender, RoutedEventArgs e)
    {
        if (Vm is null) return;
        Vm.BeginAdd();
        if (_editorWindow is { IsVisible: true }) _editorWindow.Activate();
    }

    private void OnJournalClick(object? sender, RoutedEventArgs e)
    {
        if (Vm is not null) JournalWindow.ShowFor(this, Vm);
    }

    private void OnRunRow(object? sender, RoutedEventArgs e)
    {
        if (Vm is not null && RowOf(sender) is { } row) Vm.RunNow(row);
    }

    private void OnEditRow(object? sender, RoutedEventArgs e)
    {
        // Подсказка «Изменить дело» остаётся поверх нового окна и обрезается
        // его шапкой. Гасим её до открытия редактора, чтобы не было артефакта.
        if (sender is Control source) ToolTip.SetIsOpen(source, false);
        if (Vm is not null && RowOf(sender) is { } row) Vm.BeginEdit(row);
    }

    /// <summary>Двойной клик по телу карточки открывает то же окно, что и кнопка «Изменить».</summary>
    private void OnTaskCardDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (e.Handled || sender is not Control card || Vm is null || RowOf(card) is not { } row) return;

        // Кнопки и чекбокс внутри карточки сами обрабатывают нажатие: их двойной клик
        // не должен открывать редактор. Идём по визуальным родителям от источника события.
        for (Visual? current = e.Source as Visual; current is not null && !ReferenceEquals(current, card); current = current.GetVisualParent())
        {
            if (current is Button or CheckBox or ToggleButton or RadioButton) return;
        }

        ToolTip.SetIsOpen(card, false);
        Vm.BeginEdit(row);
        e.Handled = true;
    }

    private void OnDeleteRow(object? sender, RoutedEventArgs e)
    {
        if (Vm is not null && RowOf(sender) is { } row) Vm.Delete(row);
    }

    private void OnResetPlan(object? sender, RoutedEventArgs e)
    {
        if (Vm is not null && RowOf(sender) is { } row) Vm.ResetToPlan(row);
    }

    private static TaskRow? RowOf(object? sender) => (sender as Control)?.DataContext as TaskRow;

    private void OnUpdateClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            string updater = IOPath.Combine(AppContext.BaseDirectory, "SiaUpdater.exe");
            if (File.Exists(updater))
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = updater,
                    Arguments = $"--dir \"{AppContext.BaseDirectory.TrimEnd('\\')}\" --show",
                    UseShellExecute = true,
                });
            }
        }
        catch { }
    }

    private void OnOpenSiteClick(object? sender, RoutedEventArgs e) => OpenUrl("https://siaplc.ru");
    private void OnOpenAuthorClick(object? sender, RoutedEventArgs e) => OpenUrl("https://vk.ru/siaplc");

    private static void OpenUrl(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
    }

    private void OnMinimizeClick(object? sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void OnMaximizeClick(object? sender, RoutedEventArgs e) => WindowChrome.ToggleMaximize(this);
    private void OnCloseClick(object? sender, RoutedEventArgs e) => Close();

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == WindowStateProperty) UpdateMaxIcon();
    }

    private void UpdateMaxIcon()
    {
        bool maximized = WindowState == WindowState.Maximized;
        MaxIcon.Key = maximized ? "restore" : "maximize";
        ToolTip.SetTip(MaxButton, Localizer.Instance[maximized ? "window.restore" : "window.maximize"]);
    }

    // ------------------------------------------------------------------ IPC \\.\pipe\sia.taskrun

    private void OnPipeActivity(string command)
    {
        if (!Dispatcher.UIThread.CheckAccess()) { Dispatcher.UIThread.Post(() => OnPipeActivity(command)); return; }
        _pipeCount++;
        _pipeLast = command;
        _pipeActive = true;
        _pipePulseTimer.Stop();
        _pipePulseTimer.Start();
        UpdatePipeStatus();
    }

    private void UpdatePipeStatus()
    {
        PipeStatusText.Text = _pipeActive && _pipeLast.Length > 0
            ? Localizer.Instance.Format("pipe.status_active_fmt", _pipe.PipeName)
            : Localizer.Instance.Format("pipe.status_listening_fmt", _pipe.PipeName);
        PipeDot.Classes.Set("active", _pipeActive);
    }

    private Task<JsonObject> HandlePipeAsync(JsonObject request, CancellationToken cancellationToken)
        => OnUiAsync(() => Task.FromResult(ExecutePipeCommand(request)));

    private static Task<T> OnUiAsync<T>(Func<Task<T>> action)
    {
        if (Dispatcher.UIThread.CheckAccess()) return action();
        var tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        Dispatcher.UIThread.Post(async () =>
        {
            try { tcs.TrySetResult(await action()); }
            catch (Exception error) { tcs.TrySetException(error); }
        });
        return tcs.Task;
    }

    private static string TryString(JsonObject request, string key)
        => request[key] is JsonValue value && value.TryGetValue<string>(out string? text) ? text : "";

    private static string Arg(JsonObject request, params string[] keys)
    {
        foreach (string key in keys)
        {
            string value = TryString(request, key);
            if (!string.IsNullOrWhiteSpace(value)) return value.Trim();
        }
        return "";
    }

    private JsonObject ExecutePipeCommand(JsonObject request)
    {
        string cmd = TryString(request, "cmd").Trim().ToLowerInvariant();
        var vm = Vm;
        switch (cmd)
        {
            case "ping":
            case "version":
                return new JsonObject
                {
                    ["ok"] = true, ["pong"] = cmd == "ping", ["program"] = "SiaTaskRun",
                    ["version"] = vm?.Version ?? "", ["mode"] = vm?.Mode ?? "", ["pid"] = Environment.ProcessId,
                    ["pipe"] = _pipe.FullName,
                };
            case "state":
            case "info":
                return BuildPipeState();
            case "show":
            case "window":
                ShowFromTray();
                var shown = BuildPipeState();
                shown["shown"] = true;
                return shown;
            case "theme":
            case "set_theme":
            {
                string id = Arg(request, "theme", "id", "value");
                if (!ThemeManager.Has(id)) return ErrorState(Localizer.Instance.Format("msg.unknown_theme_fmt", id));
                SelectTheme(id);
                return BuildPipeState();
            }
            case "language":
            case "lang":
            case "set_language":
            case "set_lang":
            {
                string code = Arg(request, "language", "lang", "code", "value").ToLowerInvariant();
                if (!Localizer.Instance.HasLanguage(code)) return ErrorState(Localizer.Instance.Format("msg.unknown_language_fmt", code));
                SelectLanguage(code);
                return BuildPipeState();
            }
            case "settings":
            case "open_settings":
            {
                ShowSettings();
                var state = BuildPipeState();
                state["settings_open"] = _settingsWindow is { IsVisible: true };
                return state;
            }
            case "close_settings":
                _settingsWindow?.Close();
                return BuildPipeState();
            case "voice_window":
            case "open_voice":
            case "voice":
            {
                ShowVoiceSettings();
                var voiceShown = BuildPipeState();
                voiceShown["voice_open"] = _voiceWindow is { IsVisible: true };
                return voiceShown;
            }
            case "close_voice":
                _voiceWindow?.Close();
                return BuildPipeState();
            case "voice_state":
            {
                if (_voiceWindow is not { IsVisible: true }) return ErrorState("voice window is not open");
                var voiceState = BuildPipeState();
                voiceState["voice"] = _voiceWindow.InspectState();
                voiceState["voice_scroll_y"] = _voiceWindow.VoiceScrollY;
                return voiceState;
            }
            case "voice_scroll":
            {
                if (_voiceWindow is not { IsVisible: true }) return ErrorState("voice window is not open");
                if (double.TryParse(Arg(request, "y", "offset", "value"), NumberStyles.Float, CultureInfo.InvariantCulture, out double voiceY))
                    _voiceWindow.ScrollVoice(voiceY);
                var voiceScroll = BuildPipeState();
                voiceScroll["voice_scroll_y"] = _voiceWindow.VoiceScrollY;
                return voiceScroll;
            }
            case "voice_scroll_end":
            {
                if (_voiceWindow is not { IsVisible: true }) return ErrorState("voice window is not open");
                _voiceWindow.ScrollVoiceToBottom();
                var voiceEnd = BuildPipeState();
                voiceEnd["voice_scroll_y"] = _voiceWindow.VoiceScrollY;
                return voiceEnd;
            }
            case "privacy":
            case "set_privacy":
            {
                string rawPrivacy = Arg(request, "value", "privacy", "enabled").Trim().ToLowerInvariant();
                bool hidden;
                if (rawPrivacy.Length == 0) hidden = !RuntimeSettings.Current.Privacy;
                else if (rawPrivacy is "1" or "true" or "on" or "yes" or "hidden" or "hide" or "mask") hidden = true;
                else if (rawPrivacy is "0" or "false" or "off" or "no" or "shown" or "show") hidden = false;
                else return ErrorState("privacy: expected true/false");
                SetPrivacy(hidden);
                return BuildPipeState();
            }
            case "privacy_probe":
            {
                string sample = Arg(request, "text", "value");
                return new JsonObject
                {
                    ["ok"] = true, ["privacy"] = RuntimeSettings.Current.Privacy, ["input"] = sample,
                    ["masked"] = PrivacyMask.Text(sample, RuntimeSettings.Current.Privacy, null, Localizer.Instance["voice.path.hidden"])
                };
            }
            case "editor":
            case "open_editor":
            {
                string id = Arg(request, "id", "task", "task_id");
                var row = vm?.Rows.FirstOrDefault(r => string.Equals(r.Id, id, StringComparison.OrdinalIgnoreCase));
                if (row is null) return ErrorState(Localizer.Instance.Format("msg.task_not_found_fmt", id));
                vm!.BeginEdit(row);
                return BuildPipeState();
            }
            case "close_editor":
                vm?.CancelDraft();
                return BuildPipeState();
            case "editor_scroll":
                if (_editorWindow is not { IsVisible: true }) return ErrorState("editor is not open");
                if (double.TryParse(Arg(request, "y", "offset", "value"), NumberStyles.Float, CultureInfo.InvariantCulture, out double scrollY))
                    _editorWindow.ScrollEditor(scrollY);
                return BuildPipeState();
            case "editor_scroll_end":
                if (_editorWindow is not { IsVisible: true }) return ErrorState("editor is not open");
                _editorWindow.ScrollEditorToBottom();
                return BuildPipeState();
            case "run":
            case "run_task":
            case "start":
            case "start_task":
            case "task_start":
            {
                string id = Arg(request, "id", "task", "task_id");
                var row = vm?.Rows.FirstOrDefault(r => string.Equals(r.Id, id, StringComparison.OrdinalIgnoreCase));
                if (row is null) return ErrorState(Localizer.Instance.Format("msg.task_not_found_fmt", id));
                row.Enabled = true;
                vm!.SaveTasks();
                vm!.RunNow(row);
                var state = BuildPipeState();
                state["started"] = row.Id;
                return state;
            }
            case "stop":
            case "pause":
            case "stop_task":
            case "pause_task":
            case "task_stop":
            {
                string id = Arg(request, "id", "task", "task_id");
                var row = vm?.Rows.FirstOrDefault(r => string.Equals(r.Id, id, StringComparison.OrdinalIgnoreCase));
                if (row is null) return ErrorState(Localizer.Instance.Format("msg.task_not_found_fmt", id));
                row.Enabled = false;
                vm!.SaveTasks();
                var state = BuildPipeState();
                state["stopped"] = row.Id;
                return state;
            }
            case "start_all":
                if (vm is not null) { foreach (var row in vm.Rows) row.Enabled = true; vm.SaveTasks(); foreach (var row in vm.Rows) vm.RunNow(row); }
                return BuildPipeState();
            case "stop_all":
                if (vm is not null) { foreach (var row in vm.Rows) row.Enabled = false; vm.SaveTasks(); }
                return BuildPipeState();
            case "screenshot":
                return CaptureScreenshot(request);
            case "tray_icon_png":
            {
                try
                {
                    int iconSize = int.TryParse(Arg(request, "size"), out int parsedSize) ? Math.Clamp(parsedSize, 16, 64) : 32;
                    byte[]? png = TrayIconFactory.CreatePng(ThemeManager.Current, iconSize);
                    if (png is null) return ErrorState("tray icon was not rendered");
                    string outPath = Arg(request, "path", "out", "file");
                    if (string.IsNullOrWhiteSpace(outPath))
                        outPath = IOPath.Combine(IOPath.GetTempPath(), "SiaTaskRun", $"tray-{ThemeManager.Current.Id}-{iconSize}.png");
                    outPath = IOPath.GetFullPath(outPath);
                    string? folder = IOPath.GetDirectoryName(outPath);
                    if (!string.IsNullOrEmpty(folder)) Directory.CreateDirectory(folder);
                    File.WriteAllBytes(outPath, png);
                    return new JsonObject { ["ok"] = true, ["path"] = outPath, ["theme"] = ThemeManager.Current.Id, ["size"] = iconSize, ["accent"] = ThemeManager.Current.Accent, ["logo_fg"] = ThemeManager.Current.LogoFg };
                }
                catch (Exception error) { return ErrorState("tray icon: " + error.Message); }
            }
            default:
                return new JsonObject
                {
                    ["ok"] = false,
                    ["error"] = Localizer.Instance.Format("msg.unknown_command_fmt", cmd),
                    ["known"] = new JsonArray("ping", "version", "state", "show", "theme", "language", "settings", "close_settings", "screenshot", "run_task", "stop_task", "start_all", "stop_all"),
                };
        }
    }

    private JsonObject ErrorState(string error)
    {
        var state = BuildPipeState();
        state["ok"] = false;
        state["error"] = error;
        return state;
    }

    private JsonObject BuildPipeState()
    {
        var vm = Vm;
        var rate = ExchangeRate.PeekCache();
        var rows = new JsonArray();
        if (vm is not null)
        {
            foreach (var row in vm.Rows)
            {
                rows.Add(new JsonObject
                {
                    ["id"] = row.Id, ["title"] = row.Title, ["enabled"] = row.Task.Enabled,
                    ["status"] = row.StatusText, ["when"] = row.WhenLabel,
                    ["next_run"] = row.Rt.NextRun?.ToString("yyyy-MM-dd HH:mm:ss"),
                    ["reminder_active"] = row.Rt.ReminderActive,
                });
            }
        }
        return new JsonObject
        {
            ["ok"] = true, ["program"] = "SiaTaskRun", ["version"] = vm?.Version ?? "", ["mode"] = vm?.Mode ?? "",
            ["pid"] = Environment.ProcessId, ["pipe"] = _pipe.FullName,
            ["theme"] = ThemeManager.Current.Id, ["theme_name"] = ThemeManager.Current.DisplayName,
            ["language"] = Localizer.Instance.Language,
            ["tray_icon_theme"] = App.TrayIconTheme,
            ["cny_usd_rate"] = rate.Rate,
            ["cny_usd_source"] = rate.Source,
            ["cny_usd_fetched_at"] = rate.FetchedAt.ToUnixTimeSeconds(),
            ["settings_open"] = _settingsWindow is { IsVisible: true },
            ["editor_open"] = _editorWindow is { IsVisible: true },
            ["voice_open"] = _voiceWindow is { IsVisible: true },
            ["voice_scroll_y"] = _voiceWindow?.VoiceScrollY ?? 0,
            ["privacy"] = RuntimeSettings.Current.Privacy,
            ["privacy_icon"] = PrivacyIcon.Key ?? "",
            ["privacy_tooltip"] = Localizer.Instance[RuntimeSettings.Current.Privacy ? "header.privacy_show_tip" : "header.privacy_hide_tip"],
            ["editor_scroll_y"] = _editorWindow?.ScrollY ?? 0,
            ["editor_scroll_extent"] = _editorWindow?.ScrollExtent ?? 0,
            ["editor_scroll_viewport"] = _editorWindow?.ScrollViewport ?? 0,
            ["tasks"] = rows,
        };
    }

    private JsonObject CaptureScreenshot(JsonObject request)
    {
        try
        {
            string target = Arg(request, "window", "target").ToLowerInvariant();
            Window window = this;
            if (target is "settings" or "settings_window" && _settingsWindow is not null) window = _settingsWindow;
            else if (target is "editor" or "editor_window" && _editorWindow is not null) window = _editorWindow;
            else if (target is "voice" or "voice_window" or "voice_settings" && _voiceWindow is not null) window = _voiceWindow;
            if (!window.IsVisible) return ErrorState("window is not visible");
            string path = Arg(request, "path", "out", "file");
            if (string.IsNullOrWhiteSpace(path))
            {
                path = IOPath.Combine(IOPath.GetTempPath(), "SiaTaskRun", $"screenshot_{DateTime.Now:yyyyMMdd_HHmmss_fff}.png");
            }
            path = IOPath.GetFullPath(path);
            string? dir = IOPath.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            if (!path.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) path += ".png";
            int width = Math.Max(1, (int)Math.Ceiling(window.Bounds.Width));
            int height = Math.Max(1, (int)Math.Ceiling(window.Bounds.Height));
            using var bitmap = new RenderTargetBitmap(new PixelSize(width, height), new Vector(96, 96));
            bitmap.Render(window);
            bitmap.Save(path);
            return new JsonObject { ["ok"] = true, ["path"] = path, ["width"] = width, ["height"] = height, ["window"] = window == _settingsWindow ? "settings" : window == _editorWindow ? "editor" : window == _voiceWindow ? "voice" : "main", ["version"] = Vm?.Version ?? "", ["theme"] = ThemeManager.Current.Id, ["language"] = Localizer.Instance.Language };
        }
        catch (Exception error)
        {
            return ErrorState("screenshot: " + error.Message);
        }
    }

    private void ShowFromTray()
    {
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        if (!IsVisible) Show();
        ShowInTaskbar = true;
        Topmost = true;
        Topmost = false;
        Activate();
        Focus();
    }
}
