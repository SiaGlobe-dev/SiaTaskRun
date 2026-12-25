/* MIT License · Copyright (c) 2026 Elena Me, SiaGlobe, SiaPLC. Source: http://siaplc.ru · Part of SIA GLOBE Ecosystem. · MANIFEST-CODE-MIT */
using System;
using System.Collections.Generic;
using System.Text.Json;

namespace SiaSettingsKit;

/// Круг внутри значка: заливка, рамка (внутрь), толщина рамки и радиус.
public sealed class IconCircle
{
    public string Bg { get; set; } = "#FFFFFF";
    public string Frame { get; set; } = "#003BB8";
    public double W { get; set; } = 3;
    public double R { get; set; } = 20;

    public IconCircle Clone() => (IconCircle)MemberwiseClone();

    public Dictionary<string, object?> ToJson() => new()
    {
        ["bg"] = Bg,
        ["frame"] = Frame,
        ["w"] = W,
        ["r"] = R
    };

    public static IconCircle FromJson(JsonElement e)
    {
        var c = new IconCircle();
        if (e.ValueKind != JsonValueKind.Object) return c;
        if (e.TryGetProperty("bg", out var a) && a.GetString() is { Length: > 0 } bg) c.Bg = bg;
        if (e.TryGetProperty("frame", out var b) && b.GetString() is { Length: > 0 } fr) c.Frame = fr;
        if (e.TryGetProperty("w", out var w) && w.ValueKind == JsonValueKind.Number) c.W = w.GetDouble();
        if (e.TryGetProperty("r", out var r) && r.ValueKind == JsonValueKind.Number) c.R = r.GetDouble();
        return c;
    }
}

/// Буква (или две-три) внутри значка, либо SVG-глиф вместо неё.
public sealed class IconLetter
{
    public string Mode { get; set; } = "text";      // "text" | "svg"
    public string Text { get; set; } = "V";
    public double Size { get; set; } = 34;
    public double Dy { get; set; } = 0;
    public string Color { get; set; } = "#FFFFFF";

    /// Сюда кладут <svg>…</svg> или голую Path Data. Цвета — родные, из файла.
    public string Svg { get; set; } = "";

    public bool IsSvg => string.Equals(Mode, "svg", StringComparison.OrdinalIgnoreCase);

    public IconLetter Clone() => (IconLetter)MemberwiseClone();

    public Dictionary<string, object?> ToJson() => new()
    {
        ["mode"] = Mode,
        ["text"] = Text,
        ["size"] = Size,
        ["dy"] = Dy,
        ["color"] = Color,
        ["svg"] = Svg
    };

    public static IconLetter FromJson(JsonElement e)
    {
        var l = new IconLetter();
        if (e.ValueKind != JsonValueKind.Object) return l;
        if (e.TryGetProperty("mode", out var m) && m.GetString() is { Length: > 0 } mode) l.Mode = mode;
        if (e.TryGetProperty("text", out var t)) l.Text = t.GetString() ?? "";
        if (e.TryGetProperty("size", out var s) && s.ValueKind == JsonValueKind.Number) l.Size = s.GetDouble();
        if (e.TryGetProperty("dy", out var d) && d.ValueKind == JsonValueKind.Number) l.Dy = d.GetDouble();
        if (e.TryGetProperty("color", out var c) && c.GetString() is { Length: > 0 } col) l.Color = col;
        if (e.TryGetProperty("svg", out var g)) l.Svg = g.GetString() ?? "";
        return l;
    }
}

/// Значок целиком: квадрат-подложка + 1–3 круга + буква. Поле рисования — 64×64.
public sealed class IconSpec
{
    public string Bg { get; set; } = "#17A38F";

    /// Скругление квадрата: 0 — квадрат, 32 — круг.
    public double Radius { get; set; } = 32;

    public List<IconCircle> Circles { get; set; } = new();

    public IconLetter Letter { get; set; } = new();

    /// Стандарт программы: бирюзовый круг и белая буква (так значок вшит в exe).
    public static IconSpec Defaults() => new()
    {
        Bg = "#17A38F",
        Radius = 32,
        Circles = new List<IconCircle>(),
        Letter = new IconLetter { Text = "V", Size = 34, Dy = 0, Color = "#FFFFFF" }
    };

    public IconSpec Clone() => new()
    {
        Bg = Bg,
        Radius = Radius,
        Circles = Circles.ConvertAll(c => c.Clone()),
        Letter = Letter.Clone()
    };

    public void CopyFrom(IconSpec other)
    {
        Bg = other.Bg;
        Radius = other.Radius;
        Circles = other.Circles.ConvertAll(c => c.Clone());
        Letter = other.Letter.Clone();
    }

    public Dictionary<string, object?> ToJson(string variant)
    {
        var circles = new List<object?>();
        foreach (var c in Circles) circles.Add(c.ToJson());

        return new Dictionary<string, object?>
        {
            ["choice"] = new Dictionary<string, object?>
            {
                ["shortcut"] = variant,
                ["tray"] = variant
            },
            ["def"] = new Dictionary<string, object?>
            {
                ["bg"] = Bg,
                ["r"] = Radius,
                ["circles"] = circles,
                ["letter"] = Letter.ToJson()
            }
        };
    }

    public static IconSpec FromJson(JsonElement e)
    {
        var s = Defaults();
        if (e.ValueKind != JsonValueKind.Object) return s;

        if (!e.TryGetProperty("def", out var def) || def.ValueKind != JsonValueKind.Object) return s;

        if (def.TryGetProperty("bg", out var bg) && bg.GetString() is { Length: > 0 } bgv) s.Bg = bgv;
        if (def.TryGetProperty("r", out var r) && r.ValueKind == JsonValueKind.Number) s.Radius = r.GetDouble();

        if (def.TryGetProperty("circles", out var cs) && cs.ValueKind == JsonValueKind.Array)
        {
            var list = new List<IconCircle>();
            foreach (var item in cs.EnumerateArray())
            {
                if (list.Count >= 3) break;
                list.Add(IconCircle.FromJson(item));
            }
            s.Circles = list;
        }

        if (def.TryGetProperty("letter", out var lt) && lt.ValueKind == JsonValueKind.Object)
        {
            s.Letter = IconLetter.FromJson(lt);
        }

        return s;
    }
}
