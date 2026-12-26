/* MIT License · Copyright (c) 2026 Elena Me, SiaGlobe, SiaPLC. Source: http://siaplc.ru · Part of SIA GLOBE Ecosystem. · MANIFEST-CODE-MIT */
using System;
using System.Threading.Tasks;
using Avalonia.Media;
using SiaTaskRun.Services;

namespace SiaTaskRun.ViewModels;

/// <summary>Стандартная оболочка SiaTaskRun: размеры, масштаб, версия и мостик к голосовому движку.</summary>
public sealed partial class MainViewModel
{
    private static RuntimeState Ui => RuntimeSettings.Current;

    public double FontSize => Ui.FontSize;
    public double TitleFontSize => Ui.FontSize + 2;
    public double BigFontSize => Math.Min(Ui.FontSize + 6, 34);
    public double FontScale => Math.Max(0.8, Ui.FontSize / 20.0);
    public ScaleTransform FontScaleTransform => new(FontScale, FontScale);
    public double IconSize => Math.Min(Ui.FontSize + 14, 52);
    public double IconBox => Math.Min((Ui.FontSize + 14) * 1.35, 70);
    public double SwitchScale => Math.Clamp(Ui.FontSize / 12.0, 1.6, 2.4);
    public ScaleTransform SwitchScaleTransform => new(SwitchScale, SwitchScale);
    public double ToastScale => Math.Clamp(Ui.FontSize / 10.0, 2.0, 2.6);

    public double Zoom => Ui.Zoom;
    public string ZoomText => Loc.Format("settings.percent_fmt", (int)Math.Round(Ui.Zoom * 100));
    public ScaleTransform ZoomTransform => new(Ui.Zoom, Ui.Zoom);

    public Localizer Loc => Localizer.Instance;

#if DEBUG
    public string Mode => "debug";
#else
    public string Mode => "release";
#endif

    public string VersionModeText => Loc.Format("settings.version_fmt", Version, Mode);
    public string FooterVersionText => $"v{Version} · {Mode}";
    public string WindowTitle => $"{ProgramName} · {Version} · {Mode}";
    public string SiteUrl => "https://siaplc.ru";

    /// <summary>Окно настройки голоса принадлежит стандартной оболочке SiaTaskRun; кит даёт только движок.</summary>
    internal SiaSileroKit.SileroKit VoiceKit => _voice;
    public Action? ShowVoiceWindowRequested { get; set; }
    public void ShowVoiceWindow(Avalonia.Controls.Window owner) => ShowVoiceWindowRequested?.Invoke();

    public Action? ShowWindowRequested { get; set; }
    public void RequestShowWindow() => ShowWindowRequested?.Invoke();

    public void OpenVoiceWindowForTest()
    {
        ShowVoiceWindowRequested?.Invoke();
    }

    public object WindowListForTest()
    {
        return Avalonia.Threading.Dispatcher.UIThread.Invoke(() =>
        {
            var list = new System.Collections.Generic.List<object>();
            if (Avalonia.Application.Current?.ApplicationLifetime is
                Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime desktop)
            {
                foreach (var w in desktop.Windows)
                {
                    list.Add(new
                    {
                        title = w.Title,
                        visible = w.IsVisible,
                        state = w.WindowState.ToString(),
                        x = w.Position.X,
                        y = w.Position.Y,
                        width = w.Bounds.Width,
                        height = w.Bounds.Height
                    });
                }
            }
            return (object)list;
        });
    }

    public string VoiceName => _voice.Speaker;
    public string VoiceModelName => _voice.Options.Model;
    public string VoicePortText => _voice.Options.EnginePort.ToString();

    public async Task<object> VoiceStateAsync()
    {
        var d = await _voice.CheckAsync();
        // Локальный API тоже подчиняется общему режиму приватности: пути не утекают в снимки состояния.
        bool hidden = RuntimeSettings.Current.Privacy;
        string Path(string? value) => PrivacyMask.Path(value, hidden, "•••");
        return new
        {
            privacy = hidden,
            ready = _voice.Ready,
            package_missing = _voice.PackageMissing,
            speaker = _voice.Speaker,
            model = _voice.Options.Model,
            volume = _voice.Volume,
            engine_port = _voice.Options.EnginePort,
            python = Path(d.PythonPath),
            python_version = d.PythonVersion,
            python_runs = d.PythonRuns,
            package = d.PackagePresent,
            engine_alive = d.EngineAlive,
            model_on_disk = d.ModelOnDisk,
            model_mb = d.ModelSizeMb,
            two_pythons = d.TwoPythons,
            python_in_path = Path(d.PythonInPath),
            all_ready = d.AllReady,
            verdict = d.Verdict,
            models_dir = Path(d.ModelsDir),
            runtime_installed = VoiceRuntimeStore.IsInstalled(_dir),
            runtime_dir = Path(VoiceRuntimeStore.PythonDir(_dir)),
            cache_dir = Path(d.CacheDir),
            cache_mb = _voice.CacheSizeMb()
        };
    }

    public void FontDelta(double delta)
    {
        RuntimeSettings.Update(state => state.FontSize = (int)Math.Clamp(state.FontSize + delta, 14, 32));
        RaiseUi();
    }

    public void ZoomDelta(double delta)
    {
        RuntimeSettings.Update(state => state.Zoom = Math.Round(Math.Clamp(state.Zoom + delta, 0.8, 1.4), 2));
        RaiseUi();
    }

    public void RaiseUi()
    {
        foreach (var name in new[]
                 {
                     nameof(FontSize), nameof(TitleFontSize), nameof(BigFontSize), nameof(IconSize), nameof(IconBox),
                     nameof(FontScaleTransform), nameof(SwitchScale), nameof(SwitchScaleTransform), nameof(FontScale),
                     nameof(Zoom), nameof(ZoomText), nameof(ZoomTransform), nameof(VersionModeText), nameof(FooterVersionText), nameof(WindowTitle)
                 })
            OnPropertyChanged(name);
    }

    /// <summary>Язык переключён: обновить вычисляемые подписи строк и редактора без перезапуска.</summary>
    public void RefreshLocalization()
    {
        foreach (var row in Rows) row.RefreshAll();
        OnPropertyChanged(nameof(CounterText));
        OnPropertyChanged(nameof(VersionModeText));
        OnPropertyChanged(nameof(EditorTitle));
        foreach (var name in new[]
                 {
                     nameof(EditTimeoutText), nameof(EditToastSecondsText), nameof(EditToastScaleText),
                     nameof(EditStartDayText), nameof(EditEndDayText), nameof(EditIntervalText), nameof(EditCountText),
                     nameof(EditVolumeText), nameof(IntervalUnit), nameof(IntervalCountText)
                 })
            OnPropertyChanged(name);
        RaiseUi();
    }

    public async void InstallVoicePackage()
    {
        var runtime = await VoiceRuntimeStore.EnsureAsync(_dir, Append).ConfigureAwait(true);
        if (!runtime.Ok)
        {
            Append("Установка голоса: Python для голоса не установлен — " + runtime.Message);
            return;
        }
        UseInstalledVoiceRuntime(runtime);
        var ok = await _voice.InstallPackageAsync();
        Append(ok ? "Установка голоса: готово, голос работает." : "Установка голоса: не завершилась.");
    }

    public void OpenSite()
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo { FileName = SiteUrl, UseShellExecute = true });
        }
        catch { }
    }

    public void Help()
    {
        Append("SiaTaskRun: список дел, расписания, повторы, озвучка и уведомления.");
    }
}
