/* MIT License · Copyright (c) 2026 Elena Me, SiaGlobe, SiaPLC. Source: http://siaplc.ru · Part of SIA GLOBE Ecosystem. · MANIFEST-CODE-MIT */
using System;

namespace SiaSettingsKit;

/// <summary>
/// Готовые темы оформления. Пресет задаёт ВСЮ палитру пар «фон + текст»,
/// поэтому нечитаемых сочетаний не бывает; ручная правка любого цвета
/// переводит тему в состояние «Своя».
/// </summary>
public static class UiThemes
{
    public const string Light = "light";
    public const string Dark = "dark";
    public const string Blue = "blue";
    public const string Custom = "custom";

    /// <summary>Пресет «Светлая»: нейтральная светлая тема.</summary>
    public static readonly Palette LightPalette = new(
        Name: Light,
        Title: "Светлая",
        WindowBackground: "#F1F5F9",
        PanelBackground: "#FFFFFF",
        CardBackground: "#F8FAFC",
        CardBorder: "#E2E8F0",
        Text: "#0F172A",
        Heading: "#1A56DB",
        Muted: "#64748B",
        Accent: "#2563EB",
        Button: "#2563EB",
        ButtonText: "#FFFFFF");

    /// <summary>Пресет «Тёмная»: мягкая тёмная тема, текст не режет глаза.</summary>
    public static readonly Palette DarkPalette = new(
        Name: Dark,
        Title: "Тёмная",
        WindowBackground: "#090C12",
        PanelBackground: "#141822",
        CardBackground: "#1B202E",
        CardBorder: "#272F42",
        Text: "#E6EAF2",
        Heading: "#FFFFFF",
        Muted: "#8490A8",
        Accent: "#3B82F6",
        Button: "#3B82F6",
        ButtonText: "#FFFFFF");

    /// <summary>Пресет «Синяя»: текущий вид экосистемы (синяя панель шапки).</summary>
    public static readonly Palette BluePalette = new(
        Name: Blue,
        Title: "Синяя",
        WindowBackground: "#F2F5FA",
        PanelBackground: "#3568B0",
        CardBackground: "#FFFFFF",
        CardBorder: "#D7E2F2",
        Text: "#0F2340",
        Heading: "#1A56DB",
        Muted: "#64748B",
        Accent: "#1A56DB",
        Button: "#1A56DB",
        ButtonText: "#FFFFFF");

    public static Palette? Find(string? name) => (name ?? "").ToLowerInvariant() switch
    {
        Light => LightPalette,
        Dark => DarkPalette,
        Blue => BluePalette,
        _ => null
    };

    /// <summary>Применить палитру к настройкам. Возвращает false, если имя неизвестно.</summary>
    public static bool Apply(UiSettings ui, string? name)
    {
        var palette = Find(name);
        if (palette is null)
        {
            return false;
        }

        ui.BackgroundColor = palette.WindowBackground;
        ui.PanelBackgroundColor = palette.PanelBackground;
        ui.CardBackgroundColor = palette.CardBackground;
        ui.CardBorderColor = palette.CardBorder;
        ui.TextColor = palette.Text;
        ui.HeadingColor = palette.Heading;
        ui.MutedTextColor = palette.Muted;
        ui.AccentColor = palette.Accent;
        ui.ButtonColor = palette.Button;
        ui.ButtonTextColor = palette.ButtonText;
        ui.ThemeName = palette.Name;
        return true;
    }
}

/// <summary>Набор ролей одной темы.</summary>
public sealed record Palette(
    string Name,
    string Title,
    string WindowBackground,
    string PanelBackground,
    string CardBackground,
    string CardBorder,
    string Text,
    string Heading,
    string Muted,
    string Accent,
    string Button,
    string ButtonText);
