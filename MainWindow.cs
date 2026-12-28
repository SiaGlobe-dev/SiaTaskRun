/* MIT License · Copyright (c) 2026 Elena Me, SiaGlobe, SiaPLC. Source: http://siaplc.ru · Part of SIA GLOBE Ecosystem. · MANIFEST-CODE-MIT */
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using SiaGlobe.UI.Kit;
using SiaGlobe.UI.Kit.Controls;
using SiaGlobe.UI.Kit.Icons;
using SiaGlobe.UI.Kit.Theming;
using SiaGlobe.UI.Kit.Windows;
using SiaTaskRun.Services;
using SiaTaskRun.ViewModels;
using SiaTaskRun.Views;
using IOPath = System.IO.Path;

namespace SiaTaskRun;

/// <summary>
/// Главное окно SiaTaskRun: SiaShellWindow ядра даёт шапку, языки, четыре темы, действия
/// обновления/настроек и подвал. Программа владеет только прикладным телом MainBody.
/// </summary>
public sealed class MainWindow : SiaShellWindow
{
    private readonly SiaUiRuntime _runtime;
    private readonly PipeServer _pipe = new("sia.taskrun");
    private readonly DispatcherTimer _pipePulseTimer;
    private readonly MainViewModel _vm;
    private readonly MainBody _body;
    private readonly StackPanel _headerExtras = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
    private Button? _privacyButton;
    private SiaIcon? _privacyIcon;
    private Button? _voiceButton;
    private bool _allowClose;
    private bool _pipeActive;
    private int _pipeCount;
    private string _pipeLast = "";
    private TaskEditorWindow? _editorWindow;
    private VoiceSettingsWindow? _voiceWindow;

    public int CommandCount => _pipeCount;

    public MainWindow(SiaUiRuntime runtime, MainViewModel vm) : base(runtime)
    {
        _runtime = runtime;
        _vm = vm;
        DataContext = vm;
        _body = new MainBody(this, vm);
        Body = _body;

        BuildHeaderExtras();

        _pipePulseTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(900) };
        _pipePulseTimer.Tick += (_, _) => { _pipePulseTimer.Stop(); _pipeActive = false; UpdatePipeStatus(); };
        _pipe.Activity += OnPipeActivity;
        _pipe.Start(HandlePipeAsync);
        UpdatePipeStatus();

        _vm.PropertyChanged += OnVmPropertyChanged;
        _vm.ShowVoiceWindowRequested = ShowVoiceSettings;
        _runtime.Changed += OnRuntimeStateChanged;
        SizeChanged += (_, _) => UpdatePrivacyVisual();
        Localizer.Instance.PropertyChanged += OnLocalizerChanged;

        Opened += (_, _) =>
        {
            if (_runtime.State.OpenMaximized) WindowState = WindowState.Maximized;
        };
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
            _runtime.Changed -= OnRuntimeStateChanged;
            _vm.PropertyChanged -= OnVmPropertyChanged;
            _vm.ShowVoiceWindowRequested = null;
            _pipePulseTimer.Stop();
            _pipe.Activity -= OnPipeActivity;
            _pipe.Dispose();
            try { CurrentSettingsWindow?.Close(); } catch { }
            try { _editorWindow?.Close(); } catch { }
            try { _voiceWindow?.Close(); } catch { }
        };
        UpdatePrivacyVisual();
    }

    public void AllowClose() => _allowClose = true;

    // ------------------------------------------------------------ шапка: приватность и голос

    private void BuildHeaderExtras()
    {
        _privacyIcon = new SiaIcon("ICON-004-1", 22, "FlAccentBrush");
        _privacyButton = new Button { Content = _privacyIcon, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 4, 0) };
        _privacyButton.Classes.Add("headerIcon");
        _privacyButton.Click += (_, _) => SetPrivacy(!TaskRunUi.Privacy);

        _voiceButton = new Button
        {
            Content = Localizer.Instance["header.voice"],
            VerticalAlignment = VerticalAlignment.Center,
            Padding = new Thickness(10, 4),
            MinHeight = 32,
            FontSize = 14,
            Margin = new Thickness(0, 0, 8, 0),
        };
        _voiceButton.Classes.Add("ghost");
        _voiceButton.Click += (_, _) => ShowVoiceSettings();

        _headerExtras.Children.Add(_privacyButton);
        _headerExtras.Children.Add(_voiceButton);
        SetHeaderRight(_headerExtras);
        UpdatePrivacyVisual();
    }

    private static IBrush ResourceBrush(string key) => Application.Current?.Resources[key] as IBrush ?? Brushes.Transparent;

    public void SetPrivacy(bool hidden)
    {
        TaskRunUi.SetPrivacy(hidden);
        UpdatePrivacyVisual();
    }

    public void UpdatePrivacyVisual()
    {
        bool hidden = TaskRunUi.Privacy;
        if (_privacyIcon is not null)
        {
            _privacyIcon.IconId = hidden ? "ICON-004-1" : "ICON-004-2";
            _privacyIcon.ColorKey = hidden ? "FlAccentBrush" : "FlHeaderTextBrush";
        }
        if (_privacyButton is not null)
        {
            _privacyButton.Background = hidden ? ResourceBrush("FlAccentSoftBrush") : Brushes.Transparent;
            _privacyButton.BorderBrush = hidden ? ResourceBrush("FlAccentBrush") : Brushes.Transparent;
            _privacyButton.BorderThickness = hidden ? new Thickness(1.5) : new Thickness(0);
            ToolTip.SetTip(_privacyButton, Localizer.Instance[hidden ? "header.privacy_show_tip" : "header.privacy_hide_tip"]);
        }
        if (_voiceButton is not null)
        {
            // При повышенном Zoom логическая ширина шапки меньше: оставляем mic-глиф,
            // чтобы не выталкивать системные кнопки; полная подсказка остаётся в ToolTip.
            _voiceButton.Content = _runtime.State.Zoom > 1.15 ? "🎙" : Localizer.Instance["header.voice"];
            // В очень узком окне при повышенном Zoom голос доступен из меню/после расширения,
            // но кнопки окна и основные действия шапки не должны обрезаться.
            _voiceButton.IsVisible = !(_runtime.State.Zoom > 1.15 && Bounds.Width < 1300);
            // В таком же узком состоянии прячем дублирующую кнопку приватности (она остаётся
            // в штатных настройках), чтобы системные Свернуть/Развернуть/Закрыть были видны.
            if (_privacyButton is not null)
                _privacyButton.IsVisible = !(_runtime.State.Zoom > 1.15 && Bounds.Width < 1300);
            ToolTip.SetTip(_voiceButton, Localizer.Instance["header.voice_tip"]);
        }
        _vm.RefreshPrivacyDisplay();
    }

    // ------------------------------------------------------------ темы, язык, окна

    private bool IsThemeAllowed(string id)
    {
        var spec = SiaThemeRuntime.Find(id);
        return spec is not null && _runtime.Descriptor.Themes.Ordered.Contains(spec.Id, StringComparer.Ordinal);
    }

    /// <summary>Штатный вход обновления из шапки SiaShellWindow (команда updates.check манифеста).</summary>
    public string? CheckUpdatesFromHeader()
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
        return null;
    }

    /// <summary>Единственное стандартное окно голоса. Немодально, без второй копии.</summary>
    public void ShowVoiceSettings()
    {
        if (_voiceWindow is { IsVisible: true })
        {
            if (_voiceWindow.WindowState == WindowState.Minimized) _voiceWindow.WindowState = WindowState.Normal;
            _voiceWindow.Activate();
            return;
        }
        var window = new VoiceSettingsWindow(_runtime, _vm);
        _voiceWindow = window;
        window.Closed += (_, _) => { if (ReferenceEquals(_voiceWindow, window)) _voiceWindow = null; };
        window.Show(this);
        window.Activate();
    }

    private void ShowEditor()
    {
        if (_editorWindow is { IsVisible: true })
        {
            _editorWindow.Activate();
            return;
        }
        var window = new TaskEditorWindow(_runtime, _vm);
        _editorWindow = window;
        window.Closed += (_, _) => { if (ReferenceEquals(_editorWindow, window)) _editorWindow = null; };
        window.Show(this);
        window.Activate();
    }

    public void ShowJournal() => JournalWindow.ShowFor(this, _vm, _runtime);

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.IsEditorOpen))
        {
            if (_vm.IsEditorOpen) ShowEditor();
            else _editorWindow?.Close();
        }
    }

    private void OnLocalizerChanged(object? sender, PropertyChangedEventArgs e) => Dispatcher.UIThread.Post(() =>
    {
        _vm.RefreshLocalization();
        UpdatePipeStatus();
        UpdatePrivacyVisual();
    });

    private void OnRuntimeStateChanged() => Dispatcher.UIThread.Post(() =>
    {
        UpdatePrivacyVisual();
        UpdatePipeStatus();
        _vm.RefreshLocalization();
        _vm.RaiseUi();
    });

    // ------------------------------------------------------------ IPC \\.\pipe\sia.taskrun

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
        if (_body is null) return;
        string text = _pipeActive && _pipeLast.Length > 0
            ? Localizer.Instance.Format("pipe.status_active_fmt", _pipe.PipeName)
            : Localizer.Instance.Format("pipe.status_listening_fmt", _pipe.PipeName);
        _body.SetPipeStatus(text, _pipeActive);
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
        var vm = _vm;
        switch (cmd)
        {
            case "ping":
            case "version":
                return new JsonObject
                {
                    ["ok"] = true, ["pong"] = cmd == "ping", ["program"] = "SiaTaskRun",
                    ["version"] = vm.Version, ["mode"] = vm.Mode, ["pid"] = Environment.ProcessId,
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
                if (!IsThemeAllowed(id)) return ErrorState(Localizer.Instance.Format("msg.unknown_theme_fmt", id));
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
                state["settings_open"] = CurrentSettingsWindow is { IsVisible: true };
                return state;
            }
            case "close_settings":
                CurrentSettingsWindow?.Close();
                return BuildPipeState();
            case "updater_recovery_state":
            {
                if (CurrentSettingsWindow is null) return ErrorState("settings window is not open");
                var recoveryState = BuildPipeState();
                recoveryState["updater_recovery"] = CurrentSettingsWindow.UpdaterRecoveryStateJson();
                return recoveryState;
            }
            case "updater_recovery_start":
            {
                if (CurrentSettingsWindow is null) return ErrorState("settings window is not open");
                // Диагностический вход вызывает ровно тот же BeginUpdaterRecovery, что и нажатие кнопки.
                bool started = CurrentSettingsWindow.BeginUpdaterRecovery();
                var recoveryStarted = BuildPipeState();
                recoveryStarted["started"] = started;
                recoveryStarted["updater_recovery"] = CurrentSettingsWindow.UpdaterRecoveryStateJson();
                return recoveryStarted;
            }
            case "updater_recovery_confirm":
            case "updater_recovery_cancel":
            {
                if (CurrentSettingsWindow is null) return ErrorState("settings window is not open");
                // Тот же ResolveUpdaterRecoveryConfirmation, что вызывают кнопки «Заменить SiaUpdater.exe» и «Отмена».
                bool accepted = cmd == "updater_recovery_confirm";
                bool resolved = CurrentSettingsWindow.ResolveUpdaterRecoveryConfirmation(accepted);
                var confirmationState = BuildPipeState();
                confirmationState["resolved"] = resolved;
                confirmationState["updater_recovery"] = CurrentSettingsWindow.UpdaterRecoveryStateJson();
                return confirmationState;
            }
            case "settings_scroll":
            {
                if (CurrentSettingsWindow?.SettingsScrollViewer is not { } settingsScroll) return ErrorState("settings window is not open");
                if (double.TryParse(Arg(request, "y", "offset", "value"), NumberStyles.Float, CultureInfo.InvariantCulture, out double settingsY))
                {
                    double max = Math.Max(0, settingsScroll.Extent.Height - settingsScroll.Viewport.Height);
                    settingsScroll.Offset = new Vector(0, Math.Clamp(settingsY, 0, max));
                }
                var settingsState = BuildPipeState();
                settingsState["settings_scroll_y"] = settingsScroll.Offset.Y;
                settingsState["settings_scroll_extent"] = settingsScroll.Extent.Height;
                settingsState["settings_scroll_viewport"] = settingsScroll.Viewport.Height;
                return settingsState;
            }
            case "updater_recovery_scroll":
                if (CurrentSettingsWindow is null) return ErrorState("settings window is not open");
                CurrentSettingsWindow.ScrollToUpdaterRecovery();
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
                if (rawPrivacy.Length == 0) hidden = !TaskRunUi.Privacy;
                else if (rawPrivacy is "1" or "true" or "on" or "yes" or "hidden" or "hide" or "mask") hidden = true;
                else if (rawPrivacy is "0" or "false" or "off" or "no" or "shown" or "show") hidden = false;
                else return ErrorState("privacy: expected true/false");
                SetPrivacy(hidden);
                return BuildPipeState();
            }
            case "show_sensitive":
            case "set_show_sensitive":
            {
                string rawShow = Arg(request, "value", "show_sensitive", "shown", "enabled").Trim().ToLowerInvariant();
                bool showNow;
                if (rawShow.Length == 0) showNow = !TaskRunUi.ShowSensitive;
                else if (rawShow is "1" or "true" or "on" or "yes" or "shown" or "show") showNow = true;
                else if (rawShow is "0" or "false" or "off" or "no" or "hidden" or "hide" or "mask") showNow = false;
                else return ErrorState("show_sensitive: expected true/false");
                TaskRunUi.SetShowSensitive(showNow);
                return BuildPipeState();
            }
            case "privacy_probe":
            {
                string sample = Arg(request, "text", "value");
                return new JsonObject
                {
                    ["ok"] = true, ["show_sensitive"] = TaskRunUi.ShowSensitive, ["privacy"] = TaskRunUi.Hidden, ["input"] = sample,
                    ["masked"] = PrivacyMask.Text(sample, TaskRunUi.Hidden, null, Localizer.Instance["voice.path.hidden"])
                };
            }
            case "editor":
            case "open_editor":
            {
                string id = Arg(request, "id", "task", "task_id");
                var row = vm.Rows.FirstOrDefault(r => string.Equals(r.Id, id, StringComparison.OrdinalIgnoreCase));
                if (row is null) return ErrorState(Localizer.Instance.Format("msg.task_not_found_fmt", id));
                vm.BeginEdit(row);
                return BuildPipeState();
            }
            case "close_editor":
                vm.CancelDraft();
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
            case "editor_title":
                if (_editorWindow is not { IsVisible: true } || !_vm.IsEditorOpen) return ErrorState("editor is not open");
                _vm.EditTitle = Arg(request, "title", "value");
                return BuildPipeState();
            case "editor_save":
                if (_editorWindow is not { IsVisible: true } || !_vm.IsEditorOpen) return ErrorState("editor is not open");
                // Ровно тот же обработчик, что привязан к кнопке ICON-042 в шапке SiaFrameWindow.
                _editorWindow.SaveFromHeader();
                return BuildPipeState();
            case "run":
            case "run_task":
            case "start":
            case "start_task":
            case "task_start":
            {
                string id = Arg(request, "id", "task", "task_id");
                var row = vm.Rows.FirstOrDefault(r => string.Equals(r.Id, id, StringComparison.OrdinalIgnoreCase));
                if (row is null) return ErrorState(Localizer.Instance.Format("msg.task_not_found_fmt", id));
                row.Enabled = true;
                vm.SaveTasks();
                vm.RunNow(row);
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
                var row = vm.Rows.FirstOrDefault(r => string.Equals(r.Id, id, StringComparison.OrdinalIgnoreCase));
                if (row is null) return ErrorState(Localizer.Instance.Format("msg.task_not_found_fmt", id));
                row.Enabled = false;
                vm.SaveTasks();
                var state = BuildPipeState();
                state["stopped"] = row.Id;
                return state;
            }
            case "start_all":
                foreach (var row in vm.Rows) row.Enabled = true;
                vm.SaveTasks();
                foreach (var row in vm.Rows) vm.RunNow(row);
                return BuildPipeState();
            case "stop_all":
                foreach (var row in vm.Rows) row.Enabled = false;
                vm.SaveTasks();
                return BuildPipeState();
            case "screenshot":
                return CaptureScreenshot(request);
            case "tray_icon_png":
            {
                try
                {
                    var theme = SiaThemeRuntime.Current;
                    int iconSize = int.TryParse(Arg(request, "size"), out int parsedSize) ? Math.Clamp(parsedSize, 16, 64) : 32;
                    byte[]? png = TrayIconFactory.CreatePng(theme, iconSize);
                    if (png is null) return ErrorState("tray icon was not rendered");
                    string outPath = Arg(request, "path", "out", "file");
                    if (string.IsNullOrWhiteSpace(outPath))
                        outPath = IOPath.Combine(IOPath.GetTempPath(), "SiaTaskRun", $"tray-{theme.Id}-{iconSize}.png");
                    outPath = IOPath.GetFullPath(outPath);
                    string? folder = IOPath.GetDirectoryName(outPath);
                    if (!string.IsNullOrEmpty(folder)) Directory.CreateDirectory(folder);
                    File.WriteAllBytes(outPath, png);
                    return new JsonObject { ["ok"] = true, ["path"] = outPath, ["theme"] = theme.Id, ["size"] = iconSize, ["accent"] = theme.Accent, ["logo_fg"] = theme.LogoFg };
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
        var vm = _vm;
        var rate = ExchangeRate.PeekCache();
        var theme = SiaThemeRuntime.Current;
        bool hidden = TaskRunUi.Privacy;
        var rows = new JsonArray();
        foreach (var row in vm.Rows)
        {
            rows.Add(new JsonObject
            {
                ["id"] = row.Id, ["title"] = row.Title, ["enabled"] = row.Task.Enabled,
                ["status"] = row.StatusText, ["when"] = row.WhenLabel,
                ["next_run"] = row.Rt.NextRun?.ToString("yyyy-MM-dd HH:mm:ss"),
                ["reminder_active"] = row.Rt.ReminderActive,
                ["selected"] = row.IsSelected,
            });
        }
        return new JsonObject
        {
            ["ok"] = true, ["program"] = "SiaTaskRun", ["version"] = vm.Version, ["mode"] = vm.Mode,
            ["pid"] = Environment.ProcessId, ["pipe"] = _pipe.FullName,
            ["theme"] = theme.Id, ["theme_name"] = theme.DisplayName,
            ["language"] = Localizer.Instance.Language,
            ["tray_icon_theme"] = App.TrayIconTheme,
            ["cny_usd_rate"] = rate.Rate,
            ["cny_usd_source"] = rate.Source,
            ["cny_usd_fetched_at"] = rate.FetchedAt.ToUnixTimeSeconds(),
            ["settings_open"] = CurrentSettingsWindow is { IsVisible: true },
            ["editor_open"] = _editorWindow is { IsVisible: true },
            ["voice_open"] = _voiceWindow is { IsVisible: true },
            ["voice_scroll_y"] = _voiceWindow?.VoiceScrollY ?? 0,
            ["show_sensitive"] = TaskRunUi.ShowSensitive,
            ["show_sensitive_default"] = false,
            ["privacy_option_id"] = "showSensitive",
            ["privacy"] = hidden,
            ["privacy_icon"] = hidden ? "ICON-004-1" : "ICON-004-2",
            ["privacy_tooltip"] = Localizer.Instance[hidden ? "header.privacy_show_tip" : "header.privacy_hide_tip"],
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
            if (target is "settings" or "settings_window" && CurrentSettingsWindow is not null) window = CurrentSettingsWindow;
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
            return new JsonObject { ["ok"] = true, ["path"] = path, ["width"] = width, ["height"] = height, ["window"] = window == CurrentSettingsWindow ? "settings" : window == _editorWindow ? "editor" : window == _voiceWindow ? "voice" : "main", ["version"] = _vm.Version, ["theme"] = SiaThemeRuntime.Current.Id, ["language"] = Localizer.Instance.Language };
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
        WindowState = _runtime.State.OpenMaximized ? WindowState.Maximized : WindowState.Normal;
        Activate();
        Focus();
    }
}
