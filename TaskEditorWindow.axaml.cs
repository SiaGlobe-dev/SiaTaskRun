/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System;
using System.ComponentModel;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using SiaTaskRun.Controls;
using SiaTaskRun.Services;
using SiaTaskRun.ViewModels;
using SiaTaskRun.Views;

namespace SiaTaskRun;

/// <summary>Компактный стандартный редактор дела: одна плоскость, Slider.aged и канонические CheckBox.</summary>
public partial class TaskEditorWindow : Window
{
    private readonly MainWindow _owner;
    private readonly MainViewModel _vm;
    private bool _closed;
    public Localizer Loc => Localizer.Instance;

    public TaskEditorWindow(MainWindow owner, MainViewModel vm)
    {
        InitializeComponent();
        _owner = owner;
        _vm = vm;
        DataContext = vm;
        WindowChrome.ApplyWorkAreaFit(this, 1120, 900, 900, 640);
        WindowChrome.AttachDrag(this, TitleBar);

        Localizer.Instance.PropertyChanged += OnLanguageChanged;
        ThemeManager.Changed += OnThemeChanged;
        vm.PropertyChanged += OnVmChanged;
        Closed += (_, _) =>
        {
            _closed = true;
            Localizer.Instance.PropertyChanged -= OnLanguageChanged;
            ThemeManager.Changed -= OnThemeChanged;
            vm.PropertyChanged -= OnVmChanged;
            if (vm.IsEditorOpen) vm.CancelDraft();
        };
        RefreshVisuals();
    }

    private void OnLanguageChanged(object? sender, PropertyChangedEventArgs e) => Dispatcher.UIThread.Post(RefreshVisuals);
    private void OnThemeChanged() => Dispatcher.UIThread.Post(RefreshVisuals);

    private void OnVmChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MainViewModel.EditIcon) or nameof(MainViewModel.IsDaily) or nameof(MainViewModel.IsWeekly)
            or nameof(MainViewModel.IsPeriod) or nameof(MainViewModel.IsBoot) or nameof(MainViewModel.IsManual)
            or nameof(MainViewModel.EditWhen) or nameof(MainViewModel.EditIntervalType))
        {
            Dispatcher.UIThread.Post(RefreshVisuals);
        }
    }

    private static IBrush Brush(string key)
    {
        try { return Application.Current?.Resources[key] as IBrush ?? Brushes.Transparent; }
        catch { return Brushes.Transparent; }
    }

    private void RefreshVisuals()
    {
        if (_closed) return;
        BuildIconButtons();
        BuildDayButtons();
        UpdateActive();
    }

    private void UpdateActive()
    {
        ModeDailyButton.Classes.Set("primary", _vm.IsDaily);
        ModeWeeklyButton.Classes.Set("primary", _vm.IsWeekly);
        ModePeriodButton.Classes.Set("primary", _vm.IsPeriod);
        ModeBootButton.Classes.Set("primary", _vm.IsBoot);
        ModeManualButton.Classes.Set("primary", _vm.IsManual);
        UnitSecondsButton.Classes.Set("primary", _vm.IsIntervalSeconds);
        UnitMinutesButton.Classes.Set("primary", _vm.IsIntervalMinutes);
        UnitHoursButton.Classes.Set("primary", _vm.IsIntervalHours);
    }

    private void BuildIconButtons()
    {
        var panel = IconPanel;
        panel.Children.Clear();
        foreach (var option in _vm.Icons)
        {
            bool selected = string.Equals(option.Glyph, _vm.EditIcon?.Glyph, StringComparison.OrdinalIgnoreCase);
            var content = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 6 };
            content.Children.Add(new StandardGlyph
            {
                Key = option.Glyph, Width = 22, Height = 22,
                Stroke = selected ? Brush("FlLogoFgBrush") : Brush("FlTextBrush")
            });
            content.Children.Add(new TextBlock
            {
                Text = option.DisplayName, FontSize = 14, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
                Foreground = selected ? Brush("FlLogoFgBrush") : Brush("FlTextBrush")
            });
            var button = new Button
            {
                Content = content, Tag = option, Margin = new Thickness(0, 0, 6, 6),
                Padding = new Thickness(10, 6), MinHeight = 34, FontSize = 14,
                Background = selected ? Brush("FlAccentBrush") : Brush("FlPanelAltBrush"),
                BorderBrush = selected ? Brush("FlAccentBrush") : Brush("FlLineBrush"),
                BorderThickness = new Thickness(1.5),
            };
            button.Classes.Add("ghost");
            var chosen = option;
            button.Click += (_, _) => { _vm.EditIcon = chosen; BuildIconButtons(); };
            panel.Children.Add(button);
        }
    }

    private void BuildDayButtons()
    {
        var panel = DayPanel;
        panel.Children.Clear();
        foreach (var toggle in _vm.WeekDayToggles)
        {
            var button = new Button
            {
                Content = toggle.ShortLabel, Tag = toggle, FontSize = 14, Padding = new Thickness(11, 6),
                MinHeight = 34, MinWidth = 46, HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Center
            };
            button.Classes.Add(toggle.IsOn ? "primary" : "ghost");
            button.Classes.Set("active", false);
            string code = toggle.Code;
            button.Click += (_, _) => { _vm.ToggleWeekDay(code); BuildDayButtons(); };
            panel.Children.Add(button);
        }
    }

    private void OnModeClick(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.Tag is not string mode) return;
        _vm.EditWhen = mode;
        UpdateActive();
    }

    private void OnUnitClick(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.Tag is not string unit) return;
        _vm.SetIntervalType(unit);
        UpdateActive();
    }

    private async void OnPickFile(object? sender, RoutedEventArgs e)
    {
        try
        {
            var top = TopLevel.GetTopLevel(this);
            if (top?.StorageProvider is null) return;
            var start = await top.StorageProvider.TryGetFolderFromPathAsync(AppContext.BaseDirectory);
            var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = Loc["editor.pick_files"],
                AllowMultiple = true,
                SuggestedStartLocation = start
            });
            foreach (var f in files)
            {
                var path = f.TryGetLocalPath();
                if (string.IsNullOrWhiteSpace(path)) continue;
                if (_vm.EditFiles.Any(x => string.Equals(x.Path, path, StringComparison.OrdinalIgnoreCase))) continue;
                _vm.EditFiles.Add(new EditFile { Path = path! });
            }
        }
        catch (Exception error) { _vm.Append("Выбор файла: " + error.Message); }
    }

    private void OnRemoveFile(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is EditFile file) _vm.EditFiles.Remove(file);
        else if ((sender as Control)?.Tag is EditFile tagged) _vm.EditFiles.Remove(tagged);
    }

    private void OnTestFiles(object? sender, RoutedEventArgs e) => _vm.TestFiles();

    private void OnSave(object? sender, RoutedEventArgs e)
    {
        _vm.SaveDraft();
        if (!_vm.IsEditorOpen) Close();
    }

    private void OnCancel(object? sender, RoutedEventArgs e)
    {
        if (_vm.IsEditorOpen) _vm.CancelDraft();
        Close();
    }

    private void OnMinimizeClick(object? sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void OnMaximizeClick(object? sender, RoutedEventArgs e) => WindowChrome.ToggleMaximize(this);
    private void OnCloseClick(object? sender, RoutedEventArgs e) => Close();

    public void ScrollEditor(double y)
    {
        EditorScroll.Offset = new Vector(0, Math.Clamp(y, 0, Math.Max(0, EditorScroll.Extent.Height - EditorScroll.Viewport.Height)));
        EditorScroll.UpdateLayout();
    }
    public void ScrollEditorToBottom()
    {
        EditorScroll.ScrollToEnd();
    }
    public double ScrollY => EditorScroll.Offset.Y;
    public double ScrollExtent => EditorScroll.Extent.Height;
    public double ScrollViewport => EditorScroll.Viewport.Height;
}
