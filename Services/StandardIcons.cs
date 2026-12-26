/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System;
using System.Collections.Generic;
using Avalonia.Media;

namespace SiaTaskRun.Services;

/// <summary>Официальный набор Стандарта №1: viewBox 24×24, контур 1.75, только штрих currentColor.</summary>
public static class StandardIcons
{
    private static readonly Dictionary<string, string> Paths = new(StringComparer.OrdinalIgnoreCase)
    {
        ["update"] = "M21 12a9 9 0 1 1-2.64-6.36L21 8 M21 3v5h-5",
        ["settings"] = "M12.22 2h-.44a2 2 0 0 0-2 2v.18a2 2 0 0 1-1 1.73l-.43.25a2 2 0 0 1-2 0l-.15-.08a2 2 0 0 0-2.73.73l-.22.38a2 2 0 0 0 .73 2.73l.15.1a2 2 0 0 1 1 1.72v.51a2 2 0 0 1-1 1.74l-.15.09a2 2 0 0 0-.73 2.73l.22.38a2 2 0 0 0 2.73.73l.15-.08a2 2 0 0 1 2 0l.43.25a2 2 0 0 1 1 1.73V20a2 2 0 0 0 2 2h.44a2 2 0 0 0 2-2v-.18a2 2 0 0 1 1-1.73l.43-.25a2 2 0 0 1 2 0l.15.08a2 2 0 0 0 2.73-.73l.22-.39a2 2 0 0 0-.73-2.73l-.15-.08a2 2 0 0 1-1-1.74v-.5a2 2 0 0 1 1-1.74l.15-.09a2 2 0 0 0 .73-2.73l-.22-.38a2 2 0 0 0-2.73-.73l-.15.08a2 2 0 0 1-2 0l-.43-.25a2 2 0 0 1-1-1.73V4a2 2 0 0 0-2-2z M12 9a3 3 0 1 0 0 6 3 3 0 0 0 0-6z",
        ["backup"] = "M4 7h16v13H4z M8 7V4h8v3 M9 13h6 M12 10v6",
        ["privacy"] = "M3 3l18 18 M10.6 5.2A10.8 10.8 0 0 1 12 5c4.4 0 8 3.3 10 7-0.9 1.6-2.2 3.2-3.8 4.4 M6.3 6.3C4.2 7.8 2.8 10 2 12c2 3.7 5.6 7 10 7 1.5 0 3-.4 4.3-1 M9.9 9.9a3 3 0 0 0 4.2 4.2",
        ["eye"] = "M 2.88,12 C 5.16,7.44 8.35,5.61 12,5.61 C 15.65,5.61 18.84,7.44 21.12,12 C 18.84,16.56 15.65,18.39 12,18.39 C 8.35,18.39 5.16,16.56 2.88,12 M 14.74,12 A 2.74,2.74 0 1,1 9.26,12 A 2.74,2.74 0 0,1 14.74,12",
        ["minimize"] = "M5 18h14",
        ["maximize"] = "M5 5h14v14H5z",
        ["restore"] = "M9 9h10v10H9z M5 15V5h10",
        ["close"] = "M6 6l12 12 M18 6L6 18",
        ["download"] = "M12 3v12 M7 10l5 5 5-5 M4 20h16",
        ["external"] = "M14 4h6v6 M20 4l-9 9 M12 5H5v14h14v-7",
        ["check"] = "M5 12l4.5 4.5L19 7",
        ["warning"] = "M12 3l10 17H2z M12 9v5 M12 17h.01",
        ["search"] = "M11 5a6 6 0 1 0 0 12 6 6 0 0 0 0-12z M16 16l4 4",
        ["folder"] = "M3 6h7l2 2h9v11H3z",
        ["file"] = "M6 3h8l4 4v14H6z M14 3v4h4",
        ["help"] = "M12 3a9 9 0 1 0 0 18 9 9 0 0 0 0-18z M9.5 9a2.5 2.5 0 1 1 4.2 1.8c-.9.7-1.7 1.1-1.7 2.7 M12 17h.01",
        ["copy"] = "M9 9h11v11H9z M5 15V4h11",
        ["info"] = "M12 3a9 9 0 1 0 0 18 9 9 0 0 0 0-18z M12 11v6 M12 7h.01",
    };

    /// <summary>Монохромные контурные значки, доступные делу. Только официальные id Стандарта №1.</summary>
    public static readonly IReadOnlyList<string> TaskKeys = new[]
    {
        "check", "file", "folder", "search", "help", "info", "backup", "download", "external", "update", "settings", "privacy", "warning", "copy"
    };

    public static bool Has(string? key) => !string.IsNullOrWhiteSpace(key) && Paths.ContainsKey(key);

    public static string Normalize(string? key)
    {
        var k = (key ?? "").Trim();
        if (Paths.ContainsKey(k)) return k.ToLowerInvariant();
        return k switch
        {
            "📌" => "info",
            "⏰" or "🕐" or "🕒" or "⏱" or "clock" or "timer" => "update",
            "💳" or "payment" => "file",
            "💊" or "pill" => "check",
            "🛒" or "cart" => "download",
            "📞" or "call" => "external",
            "📅" or "🗓" or "📆" or "calendar" => "update",
            "🔔" or "alert" => "warning",
            "🏠" or "home" => "folder",
            "🚶" or "person" => "external",
            "💻" or "laptop" => "settings",
            "🎤" or "mic" => "copy",
            "⏳" or "hourglass" => "search",
            "✅" or "checkmark" => "check",
            "✕" or "dismiss" => "close",
            _ => "info",
        };
    }

    public static Geometry Geometry(string? key)
    {
        string name = Normalize(key);
        return StreamGeometry.Parse(Paths[name]);
    }
}
