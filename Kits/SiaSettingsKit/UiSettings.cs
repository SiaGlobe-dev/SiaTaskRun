/* MIT License · Copyright (c) 2026 Elena Me, SiaGlobe, SiaPLC. Source: http://siaplc.ru · Part of SIA GLOBE Ecosystem. · MANIFEST-CODE-MIT */
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;

namespace SiaSettingsKit;

/// Настройки интерфейса программы. Живут в ui.json рядом с exe; пишет их только SiaSettingsKit.
public sealed class UiSettings
{
    public const int CurrentSchema = 1;

    public int Schema { get; set; } = CurrentSchema;

    // Оформление
    public double FontSize { get; set; } = 20;
    public double Zoom { get; set; } = 1.0;
    public string TextColor { get; set; } = "#0F2340";
    public string HeadingColor { get; set; } = "#1A56DB";
    public string BackgroundColor { get; set; } = "#F2F5FA";

    /// Фон кастомной панели окна (шапки программы).
    public string PanelBackgroundColor { get; set; } = "#3568B0";
    public string ButtonColor { get; set; } = "#1A56DB";

    /// <summary>Фон карточек и полей ввода.</summary>
    public string CardBackgroundColor { get; set; } = "#FFFFFF";

    /// <summary>Второстепенный текст: подписи, подсказки, служебные строки.</summary>
    public string MutedTextColor { get; set; } = "#64748B";

    /// <summary>Акцент: активные вкладки, ссылки, выделенные значения.</summary>
    public string AccentColor { get; set; } = "#1A56DB";

    /// <summary>Цвет надписи на основной кнопке.</summary>
    public string ButtonTextColor { get; set; } = "#FFFFFF";

    /// <summary>Пресет оформления: light | dark | blue | custom.</summary>
    public string ThemeName { get; set; } = UiThemes.Blue;

    // Вид блоков программы (карточки)
    public bool SolidBackground { get; set; } = false;
    public double CardBorderThickness { get; set; } = 2;
    public double CardRadius { get; set; } = 16;
    public string CardBorderColor { get; set; } = "#D7E2F2";

    // Значок ярлыка и трея
    public IconSpec Icon { get; set; } = IconSpec.Defaults();
    public string IconVariant { get; set; } = "default";

    // Ползунки (для дедушки: толще шкала, крупнее бегунок)
    public double SliderTrackThickness { get; set; } = 16;
    public double SliderThumbWidth { get; set; } = 26;
    public double SliderThumbHeight { get; set; } = 26;
    public string SliderTrackColor { get; set; } = "#DCE7FA";
    public string SliderThumbColor { get; set; } = "#12284A";

    // Поведение окна
    public bool StartInTray { get; set; } = true;
    public bool OpenMaximized { get; set; } = true;
    public bool ShowTrayTooltip { get; set; } = true;

    // Обновление
    public bool AutoUpdate { get; set; } = true;

    /// Снимок для «Отменить»: значения на момент открытия окна настроек.
    /// Важно: значок копируем вглубь — иначе правки в его полях меняют и снимок.
    public UiSettings Clone()
    {
        var copy = (UiSettings)MemberwiseClone();
        copy.Icon = Icon.Clone();
        return copy;
    }

    public void CopyFrom(UiSettings other)
    {
        Schema = other.Schema;
        FontSize = other.FontSize;
        Zoom = other.Zoom;
        TextColor = other.TextColor;
        HeadingColor = other.HeadingColor;
        BackgroundColor = other.BackgroundColor;
        PanelBackgroundColor = other.PanelBackgroundColor;
        ButtonColor = other.ButtonColor;
        CardBackgroundColor = other.CardBackgroundColor;
        MutedTextColor = other.MutedTextColor;
        AccentColor = other.AccentColor;
        ButtonTextColor = other.ButtonTextColor;
        ThemeName = other.ThemeName;
        SolidBackground = other.SolidBackground;
        CardBorderThickness = other.CardBorderThickness;
        CardRadius = other.CardRadius;
        CardBorderColor = other.CardBorderColor;
        Icon = other.Icon.Clone();
        IconVariant = other.IconVariant;
        SliderTrackThickness = other.SliderTrackThickness;
        SliderThumbWidth = other.SliderThumbWidth;
        SliderThumbHeight = other.SliderThumbHeight;
        SliderTrackColor = other.SliderTrackColor;
        SliderThumbColor = other.SliderThumbColor;
        StartInTray = other.StartInTray;
        OpenMaximized = other.OpenMaximized;
        ShowTrayTooltip = other.ShowTrayTooltip;
        AutoUpdate = other.AutoUpdate;
    }

    public static UiSettings Defaults() => new();

    // ------------------------------ JSON ------------------------------

    public string ToJson()
    {
        var obj = new Dictionary<string, object?>
        {
            ["schema"] = Schema,
            ["font_size"] = FontSize,
            ["zoom"] = Zoom,
            ["colors"] = new Dictionary<string, object?>
            {
                ["text"] = TextColor,
                ["heading"] = HeadingColor,
                ["bg"] = BackgroundColor,
                ["panel"] = PanelBackgroundColor,
                ["button"] = ButtonColor,
                ["card"] = CardBackgroundColor,
                ["muted"] = MutedTextColor,
                ["accent"] = AccentColor,
                ["button_text"] = ButtonTextColor
            },
            ["theme"] = ThemeName,
            ["sliders"] = new Dictionary<string, object?>
            {
                ["track_thickness"] = SliderTrackThickness,
                ["thumb_width"] = SliderThumbWidth,
                ["thumb_height"] = SliderThumbHeight,
                ["track_color"] = SliderTrackColor,
                ["thumb_color"] = SliderThumbColor
            },
            ["window"] = new Dictionary<string, object?>
            {
                ["start_in_tray"] = StartInTray,
                ["open_maximized"] = OpenMaximized
            },
            ["tray"] = new Dictionary<string, object?>
            {
                ["show_tooltip"] = ShowTrayTooltip
            },
            ["update"] = new Dictionary<string, object?>
            {
                // Только «проверять при запуске»: канал (debug/release) решает SiaPublish,
                // а что можно предлагать — SiaUpdater. Галочек «бета» и «релизы» больше нет.
                ["auto"] = AutoUpdate
            },
            ["blocks"] = new Dictionary<string, object?>
            {
                ["solid"] = SolidBackground,
                ["border"] = CardBorderThickness,
                ["radius"] = CardRadius,
                ["color"] = CardBorderColor
            },
            ["icon"] = Icon.ToJson(IconVariant)
        };
        return JsonSerializer.Serialize(obj, new JsonSerializerOptions { WriteIndented = true });
    }

    /// Читает настройки из JSON. Неизвестные/битые поля заменяются значениями по умолчанию.
    public static UiSettings FromJson(string json)
    {
        var s = Defaults();
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            if (root.TryGetProperty("theme", out var theme) && theme.ValueKind == System.Text.Json.JsonValueKind.String)
            {
                s.ThemeName = theme.GetString() ?? s.ThemeName;
            }

            if (root.TryGetProperty("schema", out var schema)) s.Schema = schema.GetInt32();
            if (root.TryGetProperty("font_size", out var fs)) s.FontSize = fs.GetDouble();
            if (root.TryGetProperty("zoom", out var z)) s.Zoom = z.GetDouble();

            if (root.TryGetProperty("colors", out var c) && c.ValueKind == JsonValueKind.Object)
            {
                if (c.TryGetProperty("text", out var v1)) s.TextColor = v1.GetString() ?? s.TextColor;
                if (c.TryGetProperty("heading", out var v2)) s.HeadingColor = v2.GetString() ?? s.HeadingColor;
                if (c.TryGetProperty("bg", out var v3)) s.BackgroundColor = v3.GetString() ?? s.BackgroundColor;
                if (c.TryGetProperty("panel", out var vp)) s.PanelBackgroundColor = vp.GetString() ?? s.PanelBackgroundColor;
                if (c.TryGetProperty("button", out var v4)) s.ButtonColor = v4.GetString() ?? s.ButtonColor;
                if (c.TryGetProperty("card", out var v5)) s.CardBackgroundColor = v5.GetString() ?? s.CardBackgroundColor;
                if (c.TryGetProperty("muted", out var v6)) s.MutedTextColor = v6.GetString() ?? s.MutedTextColor;
                if (c.TryGetProperty("accent", out var v7)) s.AccentColor = v7.GetString() ?? s.AccentColor;
                if (c.TryGetProperty("button_text", out var v8)) s.ButtonTextColor = v8.GetString() ?? s.ButtonTextColor;
            }

            if (root.TryGetProperty("sliders", out var sl) && sl.ValueKind == JsonValueKind.Object)
            {
                if (sl.TryGetProperty("track_thickness", out var t1)) s.SliderTrackThickness = t1.GetDouble();
                if (sl.TryGetProperty("thumb_width", out var t2)) s.SliderThumbWidth = t2.GetDouble();
                if (sl.TryGetProperty("thumb_height", out var t3)) s.SliderThumbHeight = t3.GetDouble();
                if (sl.TryGetProperty("track_color", out var t4)) s.SliderTrackColor = t4.GetString() ?? s.SliderTrackColor;
                if (sl.TryGetProperty("thumb_color", out var t5)) s.SliderThumbColor = t5.GetString() ?? s.SliderThumbColor;
            }

            if (root.TryGetProperty("window", out var w) && w.ValueKind == JsonValueKind.Object)
            {
                if (w.TryGetProperty("start_in_tray", out var w1)) s.StartInTray = w1.GetBoolean();
                if (w.TryGetProperty("open_maximized", out var w2)) s.OpenMaximized = w2.GetBoolean();
            }

            if (root.TryGetProperty("update", out var up) && up.ValueKind == JsonValueKind.Object)
            {
                if (up.TryGetProperty("auto", out var u1)) s.AutoUpdate = u1.GetBoolean();
                // Старые ключи "release"/"beta" просто игнорируем: их больше нет.
            }

            if (root.TryGetProperty("tray", out var tr) && tr.ValueKind == JsonValueKind.Object)
            {
                if (tr.TryGetProperty("show_tooltip", out var tr1)) s.ShowTrayTooltip = tr1.GetBoolean();
            }

            if (root.TryGetProperty("blocks", out var bl) && bl.ValueKind == JsonValueKind.Object)
            {
                if (bl.TryGetProperty("solid", out var b1)) s.SolidBackground = b1.GetBoolean();
                if (bl.TryGetProperty("border", out var b2)) s.CardBorderThickness = b2.GetDouble();
                if (bl.TryGetProperty("radius", out var b3)) s.CardRadius = b3.GetDouble();
                if (bl.TryGetProperty("color", out var b4) && b4.GetString() is { Length: > 0 } bcv) s.CardBorderColor = bcv;
            }

            if (root.TryGetProperty("icon", out var ic) && ic.ValueKind == JsonValueKind.Object)
            {
                s.Icon = IconSpec.FromJson(ic);
                if (ic.TryGetProperty("choice", out var ch) && ch.ValueKind == JsonValueKind.Object &&
                    ch.TryGetProperty("shortcut", out var cs) && cs.GetString() is { Length: > 0 } variant)
                {
                    s.IconVariant = variant;
                }
            }
        }
        catch
        {
            return Defaults();
        }

        s.Schema = CurrentSchema;
        return s;
    }
}

/// Чтение и запись ui.json. Запись атомарная, старый файл остаётся как ui.json.bak.
public static class UiSettingsStore
{
    public const string FileName = "ui.json";

    public static string PathFor(string? programDir = null) =>
        System.IO.Path.Combine(
            string.IsNullOrWhiteSpace(programDir) ? AppContext.BaseDirectory : programDir,
            FileName);

    public static UiSettings Load(string? programDir = null)
    {
        var path = PathFor(programDir);
        try
        {
            if (File.Exists(path)) return UiSettings.FromJson(File.ReadAllText(path, Encoding.UTF8));
            if (File.Exists(path + ".bak")) return UiSettings.FromJson(File.ReadAllText(path + ".bak", Encoding.UTF8));
        }
        catch { }

        var defaults = UiSettings.Defaults();
        try { Save(defaults, programDir); } catch { }
        return defaults;
    }

    public static void Save(UiSettings settings, string? programDir = null)
    {
        var path = PathFor(programDir);
        var temp = path + ".tmp";
        File.WriteAllText(temp, settings.ToJson(), new UTF8Encoding(false));
        if (File.Exists(path))
        {
            try
            {
                File.Replace(temp, path, path + ".bak", true);
                return;
            }
            catch { }
        }
        File.Copy(temp, path, true);
        try { File.Delete(temp); } catch { }
    }
}
