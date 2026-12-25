/* MIT License · Copyright (c) 2026 Elena Me, SiaGlobe, SiaPLC. Source: http://siaplc.ru · Part of SIA GLOBE Ecosystem. · MANIFEST-CODE-MIT */
using System;
using System.Collections.Generic;
using System.IO;
using Avalonia.Media.Imaging;
using SkiaSharp;
using Svg.Skia;

namespace SiaSettingsKit;

/// SVG-глиф для значка: любой SVG (rect, circle, path, градиенты) рисуется как есть, родными цветами.
/// Разбор XML не пишем — этим занимается Svg.Skia.
public static class SvgGlyph
{
    private const int RenderSize = 256;

    private static readonly Dictionary<string, Bitmap?> Cache = new();
    private static readonly object Gate = new();

    /// Глиф для показа в значке. null — строка пустая или SVG не разобрался.
    public static Bitmap? Get(string? svg)
    {
        var text = Normalize(svg);
        if (text.Length == 0) return null;

        lock (Gate)
        {
            if (Cache.TryGetValue(text, out var cached)) return cached;
            var bitmap = Render(text);
            // Кэш маленький: значок один, а строки меняются только при правке.
            if (Cache.Count > 24) Cache.Clear();
            Cache[text] = bitmap;
            return bitmap;
        }
    }

    /// Годится ли строка как SVG (для подсказки в настройках).
    public static bool IsValid(string? svg) => Get(svg) is not null;

    /// Голую Path Data заворачиваем в <svg>, полный документ берём как есть.
    /// Сетка Стандарта №1 фиксированная: viewBox всегда 0 0 24 24, не по bounds фигур.
    private static string Normalize(string? svg)
    {
        var text = (svg ?? "").Trim();
        if (text.Length == 0) return "";
        if (text.Contains("<svg", StringComparison.OrdinalIgnoreCase)) return text;

        var looksLikePath = text.StartsWith("M", StringComparison.OrdinalIgnoreCase)
                            || text.StartsWith("m", StringComparison.Ordinal);
        if (!looksLikePath) return "";

        return "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 24 24\"><path d=\"" +
               text.Replace("\"", "'") + "\"/></svg>";
    }

    private static Bitmap? Render(string svgText)
    {
        try
        {
            using var svg = new SKSvg();
            var picture = svg.FromSvg(svgText);
            if (picture is null) return null;

            var bounds = picture.CullRect;
            if (bounds.Width <= 0 || bounds.Height <= 0) return null;

            var info = new SKImageInfo(RenderSize, RenderSize, SKColorType.Rgba8888, SKAlphaType.Premul);
            using var surface = SKSurface.Create(info);
            var canvas = surface.Canvas;
            canvas.Clear(SKColors.Transparent);

            // Вписываем картинку целиком, сохраняя пропорции, с небольшим полем.
            var k = Math.Min(RenderSize / bounds.Width, RenderSize / bounds.Height) * 0.92f;
            canvas.Translate((RenderSize - bounds.Width * k) / 2f, (RenderSize - bounds.Height * k) / 2f);
            canvas.Scale(k);
            canvas.Translate(-bounds.Left, -bounds.Top);
            canvas.DrawPicture(picture);
            canvas.Flush();

            using var image = surface.Snapshot();
            using var data = image.Encode(SKEncodedImageFormat.Png, 100);
            if (data is null) return null;
            using var ms = new MemoryStream(data.ToArray());
            return new Bitmap(ms);
        }
        catch
        {
            return null;
        }
    }
}
