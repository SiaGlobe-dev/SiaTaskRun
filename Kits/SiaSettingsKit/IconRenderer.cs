/* MIT License · Copyright (c) 2026 Elena Me, SiaGlobe, SiaPLC. Source: http://siaplc.ru · Part of SIA GLOBE Ecosystem. · MANIFEST-CODE-MIT */
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace SiaSettingsKit;

/// Рисует значок из описания (IconSpec) и собирает из него .ico для ярлыка и трея.
/// Поле рисования — 64×64, как в эталоне web-кита.
public static class IconRenderer
{
    public const double Field = 64.0;

    /// Размеры внутри .ico: мелкие — для трея и Проводника, 256 — основной.
    public static readonly int[] Sizes = { 16, 24, 32, 48, 64, 256 };

    private static Color ParseColor(string value, string fallback) =>
        Color.TryParse(value ?? "", out var c) ? c : Color.Parse(fallback);

    /// Нарисовать значок в переданный контекст (используется и превью, и .ico — один код).
    public static void Draw(DrawingContext ctx, IconSpec spec, double size)
    {
        var k = size / Field;
        var bg = new SolidColorBrush(ParseColor(spec.Bg, "#17A38F"));

        var radius = Math.Clamp(spec.Radius, 0, 32) * k;
        ctx.DrawRectangle(bg, null, new RoundedRect(new Rect(0, 0, size, size), radius, radius));

        foreach (var circle in spec.Circles)
        {
            var w = Math.Max(0, circle.W) * k;
            // Рамка рисуется внутрь: внешний радиус остаётся прежним.
            var r = Math.Max(0, circle.R - Math.Max(0, circle.W) / 2.0) * k;
            var fill = new SolidColorBrush(ParseColor(circle.Bg, "#FFFFFF"));
            var pen = w > 0 ? new Pen(new SolidColorBrush(ParseColor(circle.Frame, "#003BB8")), w) : null;
            ctx.DrawEllipse(fill, pen, new Point(size / 2, size / 2), r, r);
        }

        var text = (spec.Letter.Text ?? "").Trim();
        if (spec.Letter.IsSvg)
        {
            var glyph = SvgGlyph.Get(spec.Letter.Svg);
            if (glyph is not null)
            {
                // Размер в SVG-режиме — проценты от значка (20–90), дефолт 60.
                var pct = Math.Clamp(spec.Letter.Size, 20, 90) / 100.0;
                var box = size * pct;
                var left = (size - box) / 2;
                var top = (size - box) / 2 + spec.Letter.Dy * k;
                ctx.DrawImage(glyph, new Rect(left, top, box, box));
            }
        }
        else if (text.Length > 0)
        {
            var ft = new FormattedText(
                text,
                CultureInfo.CurrentCulture,
                FlowDirection.LeftToRight,
                new Typeface("Segoe UI", FontStyle.Normal, FontWeight.Bold),
                Math.Max(4, spec.Letter.Size) * k,
                new SolidColorBrush(ParseColor(spec.Letter.Color, "#FFFFFF")));

            var x = (size - ft.Width) / 2;
            var y = (size - ft.Height) / 2 + spec.Letter.Dy * k;
            ctx.DrawText(ft, new Point(x, y));
        }
    }

    /// Кадр значка в PNG-потоке заданного размера.
    public static byte[] RenderPng(IconSpec spec, int size)
    {
        var rtb = new RenderTargetBitmap(new PixelSize(size, size), new Vector(96, 96));
        using (var ctx = rtb.CreateDrawingContext())
        {
            Draw(ctx, spec, size);
        }

        using var ms = new MemoryStream();
#pragma warning disable CS0618 // перегрузка без BitmapEncoderOptions ещё работает и нужна для PNG
        rtb.Save(ms);
#pragma warning restore CS0618
        return ms.ToArray();
    }

    /// Пиксели кадра BGRA сверху вниз — из них собирается BMP-кадр для .ico.
    public static byte[] RenderPixels(IconSpec spec, int size)
    {
        var rtb = new RenderTargetBitmap(new PixelSize(size, size), new Vector(96, 96));
        using (var ctx = rtb.CreateDrawingContext())
        {
            Draw(ctx, spec, size);
        }

        var stride = size * 4;
        var buffer = System.Runtime.InteropServices.Marshal.AllocHGlobal(stride * size);
        try
        {
            rtb.CopyPixels(new PixelRect(0, 0, size, size), buffer, stride * size, stride);
            var bytes = new byte[stride * size];
            System.Runtime.InteropServices.Marshal.Copy(buffer, bytes, 0, bytes.Length);
            return bytes;
        }
        finally
        {
            System.Runtime.InteropServices.Marshal.FreeHGlobal(buffer);
        }
    }

    /// BMP-кадр внутри ICO: заголовок + пиксели снизу вверх + маска прозрачности.
    private static byte[] BuildDib(byte[] bgra, int size)
    {
        var maskStride = ((size + 31) / 32) * 4;
        var maskSize = maskStride * size;
        var pixelSize = size * 4 * size;

        using var ms = new MemoryStream(40 + pixelSize + maskSize);
        using var w = new BinaryWriter(ms);

        w.Write(40);                 // biSize
        w.Write(size);               // biWidth
        w.Write(size * 2);           // biHeight: пиксели + маска
        w.Write((ushort)1);          // biPlanes
        w.Write((ushort)32);         // biBitCount
        w.Write(0);                  // biCompression = BI_RGB
        w.Write(pixelSize);
        w.Write(0);
        w.Write(0);
        w.Write(0);
        w.Write(0);

        // строки снизу вверх
        for (var y = size - 1; y >= 0; y--)
        {
            w.Write(bgra, y * size * 4, size * 4);
        }

        // маска: 0 = непрозрачно, 1 = прозрачно; всё прозрачное помечаем по альфе
        var mask = new byte[maskSize];
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                if (bgra[(y * size + x) * 4 + 3] == 0)
                {
                    mask[y * maskStride + x / 8] |= (byte)(0x80 >> (x % 8));
                }
            }
        }
        w.Write(mask);
        w.Flush();
        return ms.ToArray();
    }

    /// Собрать .ico: мелкие кадры — BMP (их понимают все версии Windows),
    /// 256 — PNG (иначе файл раздувается в разы).
    public static byte[] BuildIco(IconSpec spec)
    {
        var frames = new List<(int Size, byte[] Data)>();
        foreach (var size in Sizes)
        {
            if (size >= 256) frames.Add((size, RenderPng(spec, size)));
            else frames.Add((size, BuildDib(RenderPixels(spec, size), size)));
        }

        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);

        // ICONDIR
        w.Write((ushort)0);              // reserved
        w.Write((ushort)1);              // type: 1 = icon
        w.Write((ushort)frames.Count);

        var offset = 6 + 16 * frames.Count;
        foreach (var (size, data) in frames)
        {
            w.Write((byte)(size >= 256 ? 0 : size));   // width (0 = 256)
            w.Write((byte)(size >= 256 ? 0 : size));   // height
            w.Write((byte)0);                          // palette
            w.Write((byte)0);                          // reserved
            w.Write((ushort)1);                        // planes
            w.Write((ushort)32);                       // bit count
            w.Write(data.Length);
            w.Write(offset);
            offset += data.Length;
        }

        foreach (var (_, data) in frames) w.Write(data);
        w.Flush();
        return ms.ToArray();
    }

    /// Записать значок в файл программы и вернуть путь.
    public static string WriteIco(IconSpec spec, string path)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
        File.WriteAllBytes(path, BuildIco(spec));
        return path;
    }

    /// Готовый значок из набора SiaIcons (файл .ico рядом с .png в папке набора).
    public static string CopyIcoFile(string sourceIco, string targetPath)
    {
        var dir = Path.GetDirectoryName(targetPath);
        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
        File.Copy(sourceIco, targetPath, true);
        return targetPath;
    }
}

/// Превью значка прямо в окне настроек: рисуется тем же кодом, что и сам .ico.
public sealed class IconPreview : Control
{
    public static readonly StyledProperty<IconSpec?> SpecProperty =
        AvaloniaProperty.Register<IconPreview, IconSpec?>(nameof(Spec));

    public IconSpec? Spec
    {
        get => GetValue(SpecProperty);
        set => SetValue(SpecProperty, value);
    }

    static IconPreview()
    {
        AffectsRender<IconPreview>(SpecProperty);
    }

    public override void Render(DrawingContext context)
    {
        var spec = Spec ?? IconSpec.Defaults();
        var size = Math.Min(Bounds.Width, Bounds.Height);
        if (size <= 0) return;
        var dx = (Bounds.Width - size) / 2;
        var dy = (Bounds.Height - size) / 2;

        using (context.PushTransform(Matrix.CreateTranslation(dx, dy)))
        {
            IconRenderer.Draw(context, spec, size);
        }
    }
}
