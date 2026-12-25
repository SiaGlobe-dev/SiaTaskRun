/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using SiaTaskRun.Controls;
using SiaTaskRun.Services;
using SiaTaskRun.ViewModels;
using SiaTaskRun.Views;

namespace SiaTaskRun;

/// <summary>Немодальные стандартные настройки 940×712: четыре широкие карточки без вкладок.</summary>
public partial class SettingsWindow : Window
{
    private readonly MainWindow _owner;
    private bool _loading = true;
    public Localizer Loc => Localizer.Instance;
    private MainViewModel? Vm => _owner.DataContext as MainViewModel;

    public SettingsWindow(MainWindow owner)
    {
        InitializeComponent();
        DataContext = this;
        _owner = owner;
        WindowChrome.ApplyWorkAreaFit(this, 940, 712, 760, 600);
        WindowChrome.AttachDrag(this, TitleBar);

        FontSliderControl.Value = RuntimeSettings.Current.FontSize;
        ZoomSliderControl.Value = RuntimeSettings.Current.Zoom;
        StartInTrayCheckControl.IsChecked = RuntimeSettings.Current.StartInTray;
        OpenMaximizedCheckControl.IsChecked = RuntimeSettings.Current.OpenMaximized;
        UpdateActive();
        UpdateLabels();
        UpdateMaxIcon();

        FontSliderControl.ValueChanged += (_, _) => OnScaleChanged();
        ZoomSliderControl.ValueChanged += (_, _) => OnScaleChanged();
        StartInTrayCheckControl.PropertyChanged += (_, e) =>
        {
            if (e.Property != ToggleButton.IsCheckedProperty || _loading) return;
            bool value = StartInTrayCheckControl.IsChecked == true;
            RuntimeSettings.Update(state => state.StartInTray = value);
        };
        OpenMaximizedCheckControl.PropertyChanged += (_, e) =>
        {
            if (e.Property != ToggleButton.IsCheckedProperty || _loading) return;
            bool value = OpenMaximizedCheckControl.IsChecked == true;
            RuntimeSettings.Update(state => state.OpenMaximized = value);
        };

        RuntimeSettings.Changed += OnRuntimeChanged;
        Localizer.Instance.PropertyChanged += OnLocalizerChanged;
        Closed += (_, _) =>
        {
            RuntimeSettings.Changed -= OnRuntimeChanged;
            Localizer.Instance.PropertyChanged -= OnLocalizerChanged;
        };
        _loading = false;
    }

    private Slider FontSliderControl => FontSlider;
    private Slider ZoomSliderControl => ZoomSlider;
    private CheckBox StartInTrayCheckControl => StartInTrayCheck;
    private CheckBox OpenMaximizedCheckControl => OpenMaximizedCheck;

    private Button? NamedButton(string name) => name switch
    {
        "SettingsLangRuButton" => SettingsLangRuButton,
        "SettingsLangEnButton" => SettingsLangEnButton,
        "SettingsLangZhButton" => SettingsLangZhButton,
        "SettingsThemeLumaButton" => SettingsThemeLumaButton,
        "SettingsThemeVectraButton" => SettingsThemeVectraButton,
        "SettingsThemeKiberButton" => SettingsThemeKiberButton,
        _ => null,
    };

    private void OnRuntimeChanged() => Dispatcher.UIThread.Post(() =>
    {
        SyncControls();
        UpdateActive();
        UpdateLabels();
        _owner.ApplyAppearance();
    });

    private void OnLocalizerChanged(object? sender, PropertyChangedEventArgs e) => Dispatcher.UIThread.Post(() =>
    {
        UpdateActive();
        UpdateLabels();
        UpdateMaxIcon();
    });

    private void SyncControls()
    {
        bool previous = _loading;
        _loading = true;
        try
        {
            var cfg = RuntimeSettings.Current;
            if (Math.Abs(FontSliderControl.Value - cfg.FontSize) > 0.01) FontSliderControl.Value = cfg.FontSize;
            if (Math.Abs(ZoomSliderControl.Value - cfg.Zoom) > 0.001) ZoomSliderControl.Value = cfg.Zoom;
            if (StartInTrayCheckControl.IsChecked != cfg.StartInTray) StartInTrayCheckControl.IsChecked = cfg.StartInTray;
            if (OpenMaximizedCheckControl.IsChecked != cfg.OpenMaximized) OpenMaximizedCheckControl.IsChecked = cfg.OpenMaximized;
        }
        finally { _loading = previous; }
    }

    private void UpdateActive()
    {
        string language = Localizer.Instance.Language;
        foreach (var (name, code) in new[] { ("SettingsLangRuButton", "ru"), ("SettingsLangEnButton", "en"), ("SettingsLangZhButton", "zh") })
            NamedButton(name)?.Classes.Set("active", language == code);
        string theme = ThemeManager.Current.Id;
        foreach (var (name, id) in new[] { ("SettingsThemeLumaButton", "luma-1"), ("SettingsThemeVectraButton", "vectra-9"), ("SettingsThemeKiberButton", "kiber-7") })
        {
            if (NamedButton(name) is not { } button) continue;
            var spec = ThemeManager.Find(id);
            button.Content = spec?.DisplayName ?? id;
            button.IsVisible = spec is not null;
            button.Classes.Set("active", theme.Equals(id, StringComparison.OrdinalIgnoreCase));
        }
    }

    private void UpdateLabels()
    {
        var cfg = RuntimeSettings.Current;
        FontValueText.Text = Loc.Format("settings.px_fmt", cfg.FontSize);
        ZoomValueText.Text = Loc.Format("settings.percent_fmt", Math.Round(cfg.Zoom * 100));
        var vm = Vm;
        string version = vm?.Version ?? Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "1.4.0";
        string mode = vm?.Mode ?? "release";
        AboutVersionText.Text = Loc.Format("settings.version_fmt", version, mode);
    }

    private void OnScaleChanged()
    {
        if (_loading) return;
        int font = Math.Clamp((int)Math.Round(FontSliderControl.Value), 14, 32);
        double zoom = Math.Clamp(Math.Round(ZoomSliderControl.Value / 0.05) * 0.05, 0.8, 1.4);
        RuntimeSettings.Update(state => { state.FontSize = font; state.Zoom = zoom; });
        UpdateLabels();
        _owner.ApplyAppearance();
    }

    private void OnLanguageClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string code }) _owner.SelectLanguage(code);
    }

    private void OnThemeClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string id }) _owner.SelectTheme(id);
    }

    private void OnMinimizeClick(object? sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void OnMaximizeClick(object? sender, RoutedEventArgs e) => WindowChrome.ToggleMaximize(this);
    private void OnCloseClick(object? sender, RoutedEventArgs e) => Close();
    private void OnOpenSiteClick(object? sender, RoutedEventArgs e) => OpenUrl("https://siaplc.ru");
    private void OnOpenAuthorClick(object? sender, RoutedEventArgs e) => OpenUrl("https://vk.ru/siaplc");

    private static void OpenUrl(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == WindowStateProperty) UpdateMaxIcon();
    }

    private void UpdateMaxIcon()
    {
        bool maximized = WindowState == WindowState.Maximized;
        SettingsMaxIcon.Key = maximized ? "restore" : "maximize";
        ToolTip.SetTip(SettingsMaxButton, Loc[maximized ? "window.restore" : "window.maximize"]);
    }
}
