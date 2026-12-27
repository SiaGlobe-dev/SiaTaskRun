/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System;
using System.Collections.Generic;

namespace SiaTaskRun.Services;

/// <summary>
/// Семантические ключи значков дела (совместимость со старыми tasks.json, где лежат эмодзи)
/// и их перевод в канонические ICON-коды SiaGlobe.UI.Kit. Рисунок — только SiaIcon ядра,
/// локальных SVG-путей здесь больше нет.
/// </summary>
public static class StandardIcons
{
    private static readonly HashSet<string> Known = new(StringComparer.OrdinalIgnoreCase)
    {
        "update", "settings", "backup", "privacy", "eye", "minimize", "maximize", "restore", "close",
        "download", "external", "check", "warning", "search", "folder", "file", "help", "copy", "info"
    };

    /// <summary>Монохромные контурные значки, доступные делу.</summary>
    public static readonly IReadOnlyList<string> TaskKeys = new[]
    {
        "check", "file", "folder", "search", "help", "info", "backup", "download", "external", "update", "settings", "privacy", "warning", "copy"
    };

    public static bool Has(string? key) => !string.IsNullOrWhiteSpace(key) && Known.Contains(key.Trim());

    public static string Normalize(string? key)
    {
        var k = (key ?? "").Trim();
        if (Known.Contains(k)) return k.ToLowerInvariant();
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

    /// <summary>Семантический ключ дела → канонический ICON-код SiaGlobe.UI.Kit (для SiaIcon).</summary>
    public static string IconId(string? key) => Normalize(key) switch
    {
        "update" => "ICON-001",
        "settings" => "ICON-002",
        "backup" => "ICON-003",
        "privacy" => "ICON-004-1",
        "eye" => "ICON-004-2",
        "minimize" => "ICON-005",
        "maximize" => "ICON-006",
        "restore" => "ICON-007",
        "close" => "ICON-008",
        "download" => "ICON-009",
        "external" => "ICON-010",
        "check" => "ICON-011",
        "warning" => "ICON-012",
        "search" => "ICON-013",
        "folder" => "ICON-014",
        "file" => "ICON-015",
        "help" => "ICON-016",
        "copy" => "ICON-017",
        _ => "ICON-018",
    };
}
