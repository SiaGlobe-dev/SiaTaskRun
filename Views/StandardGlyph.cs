/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using Avalonia;
using Avalonia.Controls.Shapes;
using Avalonia.Media;
using SiaTaskRun.Services;

namespace SiaTaskRun.Views;

/// <summary>Векторная контурная иконка Стандарта №1. Цвет задаётся Stroke снаружи (currentColor).</summary>
public sealed class StandardGlyph : Path
{
    public static readonly StyledProperty<string?> KeyProperty =
        AvaloniaProperty.Register<StandardGlyph, string?>(nameof(Key));

    public string? Key
    {
        get => GetValue(KeyProperty);
        set => SetValue(KeyProperty, value);
    }

    static StandardGlyph()
    {
        AffectsRender<StandardGlyph>(KeyProperty);
        KeyProperty.Changed.AddClassHandler<StandardGlyph>((control, _) => control.Apply());
    }

    public StandardGlyph()
    {
        Stretch = Stretch.Uniform;
        StrokeThickness = 1.75;
        StrokeLineCap = PenLineCap.Round;
        StrokeJoin = PenLineJoin.Round;
        Fill = Brushes.Transparent;
        Apply();
    }

    private void Apply()
    {
        Data = StandardIcons.Geometry(Key);
    }
}
