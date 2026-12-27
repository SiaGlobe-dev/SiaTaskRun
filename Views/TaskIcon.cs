/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using Avalonia;
using Avalonia.Controls;
using SiaGlobe.UI.Kit.Icons;
using SiaTaskRun.Services;

namespace SiaTaskRun.Views;

/// <summary>
/// Прикладной адаптер значка дела: семантический ключ (в т.ч. старый эмодзи из tasks.json)
/// переводится в канонический ICON-код и рисуется штатным SiaIcon ядра. Локальных SVG-путей нет.
/// </summary>
public sealed class TaskIcon : ContentControl
{
    public static readonly StyledProperty<string?> IconKeyProperty =
        AvaloniaProperty.Register<TaskIcon, string?>(nameof(IconKey));

    public static readonly StyledProperty<double> IconSizeProperty =
        AvaloniaProperty.Register<TaskIcon, double>(nameof(IconSize), 24d);

    public static readonly StyledProperty<string> ColorKeyProperty =
        AvaloniaProperty.Register<TaskIcon, string>(nameof(ColorKey), "FlLogoFgBrush");

    public string? IconKey { get => GetValue(IconKeyProperty); set => SetValue(IconKeyProperty, value); }
    public double IconSize { get => GetValue(IconSizeProperty); set => SetValue(IconSizeProperty, value); }
    public string ColorKey { get => GetValue(ColorKeyProperty); set => SetValue(ColorKeyProperty, value); }

    public TaskIcon()
    {
        HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Center;
        VerticalContentAlignment = Avalonia.Layout.VerticalAlignment.Center;
        Rebuild();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IconKeyProperty || change.Property == IconSizeProperty || change.Property == ColorKeyProperty)
            Rebuild();
    }

    private void Rebuild()
    {
        Content = new SiaIcon(StandardIcons.IconId(IconKey), IconSize, ColorKey);
    }
}
