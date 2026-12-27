/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using SiaGlobe.UI.Kit;
using SiaGlobe.UI.Kit.Icons;
using SiaSileroKit;
using SiaTaskRun.Services;
using SiaTaskRun.ViewModels;

namespace SiaTaskRun.Views;

/// <summary>
/// Прикладное тело окна настройки голоса SiaTaskRun: широкие SiaThemeCard ядра, Slider.aged,
/// SiaIcon, словари RU/EN/ZH и общий режим приватности путей (опция privacy манифеста).
/// </summary>
public partial class VoiceSettingsView : UserControl
{
    private readonly SiaUiRuntime _runtime;
    private readonly MainViewModel _vm;
    private readonly SileroKit _kit;
    private readonly Action<string>? _previousLog;
    private readonly StringBuilder _journalRaw = new();
    private SileroDiagnostics? _diag;
    private bool _busy;
    private bool _closed;
    private bool _syncing;
    private bool _volumeReady;
    private string _pythonText = "";
    private string? _operationKey;
    private object[] _operationArgs = Array.Empty<object>();
    private string? _testResultKey;
    private object[] _testResultArgs = Array.Empty<object>();
    private int? _cacheClearedCount;

    public Localizer Loc => Localizer.Instance;
    private bool IsHidden => TaskRunUi.Privacy;

    public VoiceSettingsView(SiaUiRuntime runtime, MainViewModel vm)
    {
        InitializeComponent();
        _runtime = runtime;
        _vm = vm;
        _kit = vm.VoiceKit;
        DataContext = this;

        _syncing = true;
        VolumeSlider.Value = _kit.Volume;
        _syncing = false;
        _volumeReady = true;
        VolumeValueText.Text = Loc.Format("settings.percent_fmt", _kit.Volume);

        RefreshCache();
        _diag = null;
        RefreshDisplayedState();

        _previousLog = _kit.Log;
        _kit.Log = message =>
        {
            _previousLog?.Invoke(message);
            AddLine(message);
        };

        PythonBox.TextChanged += OnPythonTextChanged;
        VolumeSlider.PropertyChanged += OnVolumePropertyChanged;
        SpeakerCombo.SelectionChanged += OnSpeakerSelectionChanged;
        Localizer.Instance.PropertyChanged += OnLocalizerChanged;
        _runtime.Changed += OnRuntimeChanged;
    }

    public void Detach()
    {
        if (_closed) return;
        _closed = true;
        Localizer.Instance.PropertyChanged -= OnLocalizerChanged;
        _runtime.Changed -= OnRuntimeChanged;
        _kit.Log = _previousLog;
    }

    public void OnOpened()
    {
        PopulateSpeakers();
        _ = RunChecksAndScrollAsync();
    }

    private async Task RunChecksAndScrollAsync()
    {
        await RunChecksAsync();
        if (_closed) return;
        ScrollToTop();
        Dispatcher.UIThread.Post(ScrollToTop);
    }

    private void OnLocalizerChanged(object? sender, PropertyChangedEventArgs e) => OnUi(RefreshLocalized);
    private void OnRuntimeChanged() => OnUi(RefreshLocalized);

    private void OnUi(Action action)
    {
        if (_closed) return;
        if (Dispatcher.UIThread.CheckAccess()) action();
        else Dispatcher.UIThread.Post(() => { if (!_closed) action(); });
    }

    private void RefreshLocalized()
    {
        VolumeValueText.Text = Loc.Format("settings.percent_fmt", (int)Math.Round(VolumeSlider.Value));
        RefreshDisplayedState();
        RefreshCache();
    }

    // ---------------------------------------------------------------- приватность

    private string[] KnownPaths()
    {
        var paths = new List<string>
        {
            _kit.Options.ProgramDir,
            _kit.Options.ConfigPath,
            _kit.Options.Python,
            _kit.Options.EngineDirFull,
            _kit.Options.ServePy,
            _kit.Options.ModelsDirFull,
            _kit.Options.CacheDirFull,
            AppContext.BaseDirectory,
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        };
        if (_diag is not null)
        {
            paths.AddRange(new[]
            {
                _diag.PythonPath, _diag.PythonInPath, _diag.ModelsDir, _diag.EngineDir, _diag.CacheDir
            });
        }
        return paths.Where(p => !string.IsNullOrWhiteSpace(p)).ToArray();
    }

    private string MaskedPath(string? value) =>
        PrivacyMask.Path(value, IsHidden, Loc["voice.path.hidden"]);

    private string MaskedText(string? text) =>
        PrivacyMask.Text(text, IsHidden, KnownPaths(), Loc["voice.path.hidden"]);

    private void UpdatePythonDisplay()
    {
        bool hidden = IsHidden;
        _syncing = true;
        try
        {
            PythonBox.Text = string.IsNullOrWhiteSpace(_pythonText) ? "" : hidden ? MaskedPath(_pythonText) : _pythonText;
            PythonBox.IsReadOnly = hidden;
            BrowsePythonButton.IsEnabled = !hidden;
            ApplyPythonButton.IsEnabled = !hidden;
            PythonPrivacyHint.IsVisible = hidden;
            PathsPrivacyNote.IsVisible = hidden;
        }
        finally { _syncing = false; }
    }

    // ---------------------------------------------------------------- статус и проверки

    private string FormatLocalized(string key, params object[] args)
    {
        if (args.Length == 0) return Loc[key];
        object[] mapped = args.Select(a => a is string s ? MaskedText(s) : a).ToArray();
        return Loc.Format(key, mapped);
    }

    private void SetOperation(string? key, params object[] args)
    {
        _operationKey = key;
        _operationArgs = args;
        RefreshOperationStatus();
    }

    private void RefreshOperationStatus()
    {
        if (_operationKey is not null)
        {
            OperationStatusText.Text = FormatLocalized(_operationKey, _operationArgs);
            return;
        }
        if (_diag is null)
        {
            OperationStatusText.Text = "";
            return;
        }
        OperationStatusText.Text = _diag.PackagePresent
            ? Loc["voice.package.present"]
            : _diag.PythonRuns
                ? Loc["voice.package.missing_can_install"]
                : Loc["voice.package.need_python"];
    }

    private void SetTestResult(string? key, params object[] args)
    {
        _testResultKey = key;
        _testResultArgs = args;
        RefreshTestResult();
    }

    private void RefreshTestResult()
    {
        TestResultText.Text = _testResultKey is null ? "" : FormatLocalized(_testResultKey, _testResultArgs);
    }

    private void RefreshCache()
    {
        if (_closed) return;
        double size;
        try { size = _kit.CacheSizeMb(); }
        catch { return; }
        string sizeText = Loc.Language.Equals("ru", StringComparison.OrdinalIgnoreCase)
            ? size.ToString("0.0", CultureInfo.CurrentCulture)
            : size.ToString("0.0", CultureInfo.InvariantCulture);
        string text = Loc.Format("voice.cache.size_fmt", sizeText);
        if (_cacheClearedCount is int deleted)
            text += " · " + Loc.Format("voice.cache.cleared_fmt", deleted);
        CacheText.Text = text;
    }

    private void RefreshDisplayedState()
    {
        if (_closed) return;
        SileroDiagnostics? d = _diag;
        if (d is null)
        {
            VerdictIcon.IconId = "ICON-012";
            VerdictText.Classes.Set("warn", true);
            VerdictText.Text = Loc["voice.status.checking"];
            PythonDetail.Text = PackageDetail.Text = EngineDetail.Text = ModelDetail.Text = Loc["voice.status.checking"];
            PythonStatusIcon.IconId = PackageStatusIcon.IconId = EngineStatusIcon.IconId = ModelStatusIcon.IconId = "ICON-012";
            TwoPythonWarningPanel.IsVisible = false;
            PathPythonText.Text = PathEngineText.Text = PathModelsText.Text = PathCacheText.Text = Loc["voice.status.checking"];
        }
        else
        {
            bool ready = d.AllReady;
            VerdictIcon.IconId = ready ? "ICON-011" : "ICON-012";
            VerdictText.Classes.Set("warn", !ready);
            VerdictText.Text = ready ? Loc["voice.status.ready"]
                : !d.PythonRuns ? Loc["voice.status.missing_python"]
                : !d.PackagePresent ? Loc["voice.status.missing_package"]
                : Loc["voice.status.missing_model"];

            PythonStatusIcon.IconId = d.PythonRuns ? "ICON-011" : "ICON-012";
            PythonDetail.Text = d.PythonRuns
                ? Loc.Format("voice.check.python_ok_fmt", d.PythonVersion, MaskedPath(d.PythonPath))
                : string.IsNullOrWhiteSpace(d.PythonPath)
                    ? Loc["voice.check.python_missing"]
                    : Loc.Format("voice.check.python_not_running_fmt", MaskedPath(d.PythonPath));

            PackageStatusIcon.IconId = d.PackagePresent ? "ICON-011" : "ICON-012";
            PackageDetail.Text = d.PackagePresent
                ? Loc["voice.check.package_ok"]
                : d.PythonRuns ? Loc["voice.check.package_missing"] : Loc["voice.check.package_need_python"];

            EngineStatusIcon.IconId = d.EngineAlive ? "ICON-011" : "ICON-012";
            string model = string.IsNullOrWhiteSpace(d.EngineModel) ? _kit.Options.Model : d.EngineModel;
            EngineDetail.Text = d.EngineAlive
                ? Loc.Format("voice.check.engine_ok_fmt", model)
                : Loc["voice.check.engine_stopped"];

            ModelStatusIcon.IconId = d.ModelOnDisk ? "ICON-011" : "ICON-012";
            ModelDetail.Text = d.ModelOnDisk
                ? Loc.Format("voice.check.model_ok_fmt", d.ModelSizeMb)
                : Loc["voice.check.model_missing"];

            DownloadPythonButton.IsVisible = !d.PythonRuns;
            InstallVoiceButton.IsVisible = !d.PackagePresent && d.PythonRuns;
            StartEngineButton.IsVisible = !d.EngineAlive;
            DownloadModelButton.IsVisible = !d.ModelOnDisk;

            TwoPythonWarningPanel.IsVisible = d.TwoPythonsWarning;
            TwoPythonWarningText.Text = d.TwoPythonsWarning
                ? Loc.Format("voice.two_pythons_fmt", MaskedPath(d.PythonPath), MaskedPath(d.PythonInPath))
                : "";
            PathPythonText.Text = string.IsNullOrWhiteSpace(d.PythonPath)
                ? Loc["voice.paths.not_found"] : MaskedPath(d.PythonPath);
            PathEngineText.Text = MaskedPath(d.EngineDir);
            PathModelsText.Text = MaskedPath(d.ModelsDir);
            PathCacheText.Text = MaskedPath(d.CacheDir);
        }

        UpdatePythonDisplay();
        RefreshOperationStatus();
        RefreshTestResult();
        RenderJournal();
    }

    private async Task RunChecksAsync()
    {
        if (_busy || _closed) return;
        _busy = true;
        try
        {
            var d = await _kit.CheckAsync();
            if (_closed) return;
            _diag = d;
            if (string.IsNullOrWhiteSpace(_pythonText) && !string.IsNullOrWhiteSpace(d.PythonPath))
                _pythonText = d.PythonPath;
            RefreshDisplayedState();
        }
        catch (Exception e)
        {
            if (_closed) return;
            AddLine(e.Message);
            VerdictIcon.IconId = "ICON-012";
            VerdictText.Classes.Set("warn", true);
            VerdictText.Text = Loc.Format("voice.status.failed_fmt", MaskedText(e.Message));
        }
        finally
        {
            _busy = false;
            if (!_closed) RefreshCache();
        }
    }

    private async void OnCheckAgainClick(object? sender, RoutedEventArgs e)
    {
        if (_busy) return;
        _operationKey = null;
        await RunChecksAsync();
    }

    private void OnDownloadPythonClick(object? sender, RoutedEventArgs e) => _kit.OpenPythonDownload();

    private async void OnInstallVoiceClick(object? sender, RoutedEventArgs e)
    {
        if (_busy) return;
        _busy = true;
        SetOperation("voice.install.started");
        bool ok = false;
        try { ok = await _kit.InstallPackageAsync(); }
        catch (Exception ex) { AddLine(ex.Message); }
        finally { _busy = false; }
        if (_closed) return;
        SetOperation(ok ? "voice.install.ok" : "voice.install.failed");
        await RunChecksAsync();
    }

    private async void OnStartEngineClick(object? sender, RoutedEventArgs e)
    {
        if (_busy) return;
        _busy = true;
        SetOperation("voice.engine.starting");
        bool ok = false;
        try { ok = await _kit.StartAsync(); }
        catch (Exception ex) { AddLine(ex.Message); }
        finally { _busy = false; }
        if (_closed) return;
        SetOperation(ok ? "voice.engine.started" : "voice.engine.failed");
        PopulateSpeakers();
        await RunChecksAsync();
    }

    private async void OnTestVoiceClick(object? sender, RoutedEventArgs e) => await RunVoiceTestAsync(false);
    private async void OnDownloadModelClick(object? sender, RoutedEventArgs e) => await RunVoiceTestAsync(true);

    private async Task RunVoiceTestAsync(bool forModel)
    {
        if (_busy || _closed) return;
        _busy = true;
        SetTestResult(forModel ? "voice.test.downloading" : "voice.test.speaking");
        bool ok = false;
        try
        {
            string result = await _kit.TestAsync();
            ok = result.Contains("сказано", StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception e) { AddLine(e.Message); }
        finally { _busy = false; }
        if (_closed) return;
        SetTestResult(ok ? "voice.test.ok" : "voice.test.failed");
        await RunChecksAsync();
    }

    // ---------------------------------------------------------------- Python, голос, громкость, журнал

    private void OnPythonTextChanged(object? sender, TextChangedEventArgs e)
    {
        if (_closed || _syncing || IsHidden) return;
        _pythonText = PythonBox.Text ?? "";
    }

    private async void OnBrowsePythonClick(object? sender, RoutedEventArgs e)
    {
        if (_busy || IsHidden) return;
        try
        {
            var storage = TopLevel.GetTopLevel(this)?.StorageProvider;
            if (storage is null) return;
            var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = Loc["voice.python.picker_title"],
                AllowMultiple = false,
                FileTypeFilter = new[]
                {
                    new FilePickerFileType("Python") { Patterns = new[] { "python.exe", "pythonw.exe" } }
                }
            });
            string? path = files.FirstOrDefault()?.TryGetLocalPath();
            if (string.IsNullOrWhiteSpace(path)) return;
            _pythonText = path;
            UpdatePythonDisplay();
            await ApplyPythonAsync();
        }
        catch (Exception ex) { SetOperation("voice.python.picker_failed_fmt", ex.Message); }
    }

    private async void OnApplyPythonClick(object? sender, RoutedEventArgs e) => await ApplyPythonAsync();

    private async Task ApplyPythonAsync()
    {
        if (_busy || IsHidden) return;
        string? path = _kit.SetPythonPath(_pythonText.Trim());
        if (path is null)
        {
            SetOperation("voice.python.invalid");
            return;
        }
        _pythonText = path;
        _operationKey = null;
        UpdatePythonDisplay();
        await RunChecksAsync();
    }

    private void PopulateSpeakers()
    {
        if (_closed) return;
        bool old = _syncing;
        _syncing = true;
        try
        {
            var list = _kit.Speakers;
            SpeakerCombo.ItemsSource = list;
            string selected = _kit.Speaker;
            SpeakerCombo.SelectedItem = null;
            foreach (var item in list)
            {
                if (!string.Equals(item, selected, StringComparison.OrdinalIgnoreCase)) continue;
                SpeakerCombo.SelectedItem = item;
                break;
            }
        }
        catch { }
        finally { _syncing = old; }
    }

    private void OnSpeakerSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_closed || _syncing || SpeakerCombo.SelectedItem is not string voice) return;
        try { _kit.Speaker = voice; }
        catch (Exception error) { AddLine(error.Message); }
    }

    private void OnVolumePropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (_closed || e.Property != RangeBase.ValueProperty) return;
        int volume = Math.Clamp((int)Math.Round(VolumeSlider.Value), 0, 100);
        if (Math.Abs(VolumeSlider.Value - volume) > 0.0001)
        {
            _syncing = true;
            try { VolumeSlider.Value = volume; }
            finally { _syncing = false; }
        }
        VolumeValueText.Text = Loc.Format("settings.percent_fmt", volume);
        if (!_volumeReady || _syncing) return;
        try { _kit.Volume = volume; }
        catch (Exception error) { AddLine(error.Message); }
    }

    private void OnClearCacheClick(object? sender, RoutedEventArgs e)
    {
        if (_busy) return;
        try
        {
            _cacheClearedCount = _kit.ClearCache(0);
            RefreshCache();
        }
        catch (Exception error) { AddLine(error.Message); }
    }

    private void AddLine(string? message)
    {
        if (string.IsNullOrWhiteSpace(message)) return;
        Dispatcher.UIThread.Post(() =>
        {
            if (_closed) return;
            _journalRaw.Append(DateTime.Now.ToString("HH:mm:ss")).Append(" · ").Append(message.TrimEnd()).Append('\n');
            if (_journalRaw.Length > 40000) _journalRaw.Remove(0, _journalRaw.Length - 30000);
            RenderJournal();
        });
    }

    private void RenderJournal()
    {
        if (_closed) return;
        JournalBox.Text = MaskedText(_journalRaw.ToString());
    }

    // ---------------------------------------------------------------- прокрутка

    private void ScrollToTop()
    {
        if (_closed) return;
        VoiceScroll.Offset = new Vector(0, 0);
    }

    public void ScrollVoice(double y)
    {
        VoiceScroll.Offset = new Vector(0, Math.Clamp(y, 0, Math.Max(0, VoiceScroll.Extent.Height - VoiceScroll.Viewport.Height)));
        VoiceScroll.UpdateLayout();
    }

    public void ScrollVoiceToBottom() => VoiceScroll.ScrollToEnd();
    public double VoiceScrollY => VoiceScroll.Offset.Y;
    public double VoiceScrollExtent => VoiceScroll.Extent.Height;
    public double VoiceScrollViewport => VoiceScroll.Viewport.Height;

    // ---------------------------------------------------------------- диагностика для живой приёмки

    private static JsonObject CheckState(string nameKey, string name, SiaIcon icon, TextBlock detail, Button button) => new()
    {
        ["name_key"] = nameKey, ["name"] = name, ["icon_key"] = icon.IconId ?? "",
        ["detail"] = detail.Text ?? "", ["action_visible"] = button.IsVisible, ["action_enabled"] = button.IsEnabled
    };

    private static JsonArray StringArray(IEnumerable<string> values)
    {
        var array = new JsonArray();
        foreach (string value in values) array.Add(value);
        return array;
    }

    public JsonObject InspectState()
    {
        var window = TopLevel.GetTopLevel(this) as Window;
        var checks = new JsonArray
        {
            CheckState("voice.check.python", Loc["voice.check.python"], PythonStatusIcon, PythonDetail, DownloadPythonButton),
            CheckState("voice.check.package", Loc["voice.check.package"], PackageStatusIcon, PackageDetail, InstallVoiceButton),
            CheckState("voice.check.engine", Loc["voice.check.engine"], EngineStatusIcon, EngineDetail, StartEngineButton),
            CheckState("voice.check.model", Loc["voice.check.model"], ModelStatusIcon, ModelDetail, DownloadModelButton)
        };
        return new JsonObject
        {
            ["ok"] = true, ["version"] = _vm.Version, ["title"] = window?.Title ?? "",
            ["theme"] = _runtime.State.ThemeId, ["language"] = Loc.Language,
            ["privacy"] = TaskRunUi.Privacy,
            ["window"] = new JsonObject
            {
                ["visible"] = window?.IsVisible ?? false, ["state"] = window?.WindowState.ToString() ?? "",
                ["width"] = window?.Bounds.Width ?? 0, ["height"] = window?.Bounds.Height ?? 0,
                ["min_width"] = window?.MinWidth ?? 0, ["min_height"] = window?.MinHeight ?? 0
            },
            ["verdict_icon_key"] = VerdictIcon.IconId ?? "", ["verdict_text"] = VerdictText.Text ?? "",
            ["verdict_warn_class"] = VerdictText.Classes.Contains("warn"),
            ["checks"] = checks,
            ["two_python_warning_visible"] = TwoPythonWarningPanel.IsVisible,
            ["two_python_warning_text"] = TwoPythonWarningText.Text ?? "",
            ["operation_status"] = OperationStatusText.Text ?? "",
            ["python_box_text"] = PythonBox.Text ?? "", ["python_box_readonly"] = PythonBox.IsReadOnly,
            ["browse_enabled"] = BrowsePythonButton.IsEnabled, ["apply_enabled"] = ApplyPythonButton.IsEnabled,
            ["python_privacy_hint_visible"] = PythonPrivacyHint.IsVisible,
            ["paths_privacy_note_visible"] = PathsPrivacyNote.IsVisible,
            ["speaker_items"] = StringArray((SpeakerCombo.ItemsSource as IEnumerable<string>) ?? Array.Empty<string>()),
            ["speaker_selected"] = SpeakerCombo.SelectedItem as string ?? "",
            ["volume"] = VolumeSlider.Value, ["volume_text"] = VolumeValueText.Text ?? "",
            ["test_result"] = TestResultText.Text ?? "", ["cache_text"] = CacheText.Text ?? "",
            ["journal_text"] = JournalBox.Text ?? "",
            ["paths"] = new JsonObject
            {
                ["python"] = PathPythonText.Text ?? "", ["engine"] = PathEngineText.Text ?? "",
                ["models"] = PathModelsText.Text ?? "", ["cache"] = PathCacheText.Text ?? ""
            },
            ["privacy_button_icon_key"] = "",
            ["privacy_button_tooltip"] = "",
            ["max_icon_key"] = "",
            ["max_button_tooltip"] = "",
            ["footer_version"] = $"v{_vm.Version} · {_vm.Mode}",
            ["scroll_y"] = VoiceScrollY, ["scroll_extent"] = VoiceScrollExtent, ["scroll_viewport"] = VoiceScrollViewport
        };
    }
}
