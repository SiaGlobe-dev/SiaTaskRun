/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Avalonia.Controls;
using SiaGlobe.UI.Kit.Theming;
using SkiaSharp;

namespace SiaTaskRun.Services;

/// <summary>
/// Иконка трея и окна в стиле логотипа в шапке: акцентная подложка темы,
/// скругление ButtonRadius темы и официальная галочка цветом LogoFg.
/// Перерисовывается для каждой темы, поэтому цвет в трее следует за темой.
/// </summary>
public static class TrayIconFactory
{
    private const string CheckPath = "M5 12l4.5 4.5L19 7";
    private static readonly int[] Sizes = { 16, 20, 24, 32, 40, 48, 64 };

    public static WindowIcon? Create(SiaThemeSpec theme)
    {
        try
        {
            var frames = new List<(int Size, byte[] Png)>();
            foreach (int size in Sizes)
            {
                byte[]? png = CreatePng(theme, size);
                if (png is not null) frames.Add((size, png));
            }
            if (frames.Count == 0) return null;

            using var ico = new MemoryStream();
            using (var writer = new BinaryWriter(ico, Encoding.UTF8, leaveOpen: true))
            {
                writer.Write((ushort)0);               // reserved
                writer.Write((ushort)1);               // type: icon
                writer.Write((ushort)frames.Count);
                uint offset = (uint)(6 + 16 * frames.Count);
                foreach (var frame in frames)
                {
                    writer.Write((byte)(frame.Size >= 256 ? 0 : frame.Size));
                    writer.Write((byte)(frame.Size >= 256 ? 0 : frame.Size));
                    writer.Write((byte)0);             // palette count
                    writer.Write((byte)0);             // reserved
                    writer.Write((ushort)1);           // planes
                    writer.Write((ushort)32);          // bits per pixel
                    writer.Write((uint)frame.Png.Length);
                    writer.Write(offset);
                    offset += (uint)frame.Png.Length;
                }
                foreach (var frame in frames) writer.Write(frame.Png);
            }
            return new WindowIcon(new MemoryStream(ico.ToArray(), writable: false));
        }
        catch
        {
            return null;
        }
    }

    public static byte[]? CreatePng(SiaThemeSpec theme, int size)
    {
        if (size <= 0) return null;
        try
        {
            var info = new SKImageInfo(size, size, SKColorType.Rgba8888, SKAlphaType.Premul);
            using var surface = SKSurface.Create(info);
            if (surface is null) return null;
            var canvas = surface.Canvas;
            canvas.Clear(SKColors.Transparent);

            float scale = size / 32f;
            float radius = (float)theme.ButtonRadius * scale;
            using (var background = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill, Color = Parse(theme.Accent) })
            {
                canvas.DrawRoundRect(new SKRect(0, 0, size, size), radius, radius, background);
            }

            canvas.Save();
            float glyphScale = size / 24f;
            canvas.Scale(glyphScale);
            using (var stroke = new SKPaint
                   {
                       IsAntialias = true,
                       Style = SKPaintStyle.Stroke,
                       Color = Parse(theme.LogoFg),
                       StrokeWidth = 1.75f,
                       StrokeCap = SKStrokeCap.Round,
                       StrokeJoin = SKStrokeJoin.Round,
                   })
            using (var path = SKPath.ParseSvgPathData(CheckPath))
            {
                if (path is not null) canvas.DrawPath(path, stroke);
            }
            canvas.Restore();

            using var image = surface.Snapshot();
            using var data = image.Encode(SKEncodedImageFormat.Png, 100);
            return data?.ToArray();
        }
        catch
        {
            return null;
        }
    }

    private static SKColor Parse(string hex)
    {
        if (string.IsNullOrWhiteSpace(hex)) return SKColors.White;
        try { return SKColor.Parse(hex); }
        catch { return SKColors.White; }
    }
}
