/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using SiaGlobe.UI.Kit.Settings;

namespace SiaTaskRun.Services;

/// <summary>
/// Переносит живые настройки прежней оболочки (shell.json) в канонический ui.json SiaGlobe.UI.Kit.
/// Вызывается ДО SiaUiBootstrap.Use. Старый ui.json (schema=1, палитра прежней оболочки) мёртв:
/// он не является источником ни для одной настройки. Приватность сохраняется как опция манифеста.
/// </summary>
public static class UiStateMigration
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public static bool EnsureMigrated(string baseDir)
    {
        string uiPath = Path.Combine(baseDir, "ui.json");
        string shellPath = Path.Combine(baseDir, "shell.json");

        JsonObject shell = ReadObject(shellPath) ?? new JsonObject();
        JsonObject existing = ReadObject(uiPath) ?? new JsonObject();
        bool canonicalExists = existing["schema"] is JsonValue schemaValue
                               && schemaValue.TryGetValue<string>(out string? schema)
                               && schema == SiaUiState.CurrentSchema;

        SiaUiState state;
        if (canonicalExists)
        {
            try { state = JsonSerializer.Deserialize<SiaUiState>(existing.ToJsonString(), JsonOptions) ?? new SiaUiState(); }
            catch { state = new SiaUiState(); canonicalExists = false; }
        }
        else
        {
            // Прежний ui.json — мёртвый файл старой оболочки: значения берём из shell.json.
            // Дефолты совпадают с прежним RuntimeState: старт в трей, окно развёрнуто.
            state = new SiaUiState
            {
                ThemeId = "luma-1",
                Language = "ru",
                FontSize = 20,
                Zoom = 1.0,
                StartInTray = true,
                OpenMaximized = true,
            };
            if (shell["theme"] is JsonValue tv && tv.TryGetValue<string>(out string? theme) && !string.IsNullOrWhiteSpace(theme))
                state.ThemeId = theme.Trim();
            if (shell["language"] is JsonValue lv && lv.TryGetValue<string>(out string? language) && !string.IsNullOrWhiteSpace(language))
                state.Language = language.Trim().ToLowerInvariant();
            if (shell["font_size"] is JsonValue fv && fv.TryGetValue<double>(out double fontSize))
                state.FontSize = Math.Clamp(fontSize, SiaUiStateStore.MinFont, SiaUiStateStore.MaxFont);
            if (shell["zoom"] is JsonValue zv && zv.TryGetValue<double>(out double zoom))
                state.Zoom = Math.Clamp(zoom, SiaUiStateStore.MinZoom, SiaUiStateStore.MaxZoom);
            if (shell["start_in_tray"] is JsonValue stv && stv.TryGetValue<bool>(out bool startInTray))
                state.StartInTray = startInTray;
            if (shell["open_maximized"] is JsonValue omv && omv.TryGetValue<bool>(out bool openMaximized))
                state.OpenMaximized = openMaximized;
        }

        if (state.Options is null) state.Options = new JsonObject();
        // Старая неоднозначная опция privacy означала «скрыто» при true и имела default true.
        // Новый положительный контракт: showSensitive=false по умолчанию — скрыто; пользователь
        // включает true, только когда сам разрешает показ. Старое значение не переносим:
        // после обновления безопасное состояние по умолчанию — глаз перечёркнут.
        state.Options.Remove("privacy");
        if (!state.Options.ContainsKey(TaskRunUi.ShowSensitiveOptionId))
            state.Options[TaskRunUi.ShowSensitiveOptionId] = false;

        state.Schema = SiaUiState.CurrentSchema;
        string serialized = JsonSerializer.Serialize(state, JsonOptions);
        bool changed = !canonicalExists || !JsonNode.DeepEquals(existing, JsonNode.Parse(serialized));
        if (!changed) return false;

        try
        {
            string tmp = uiPath + ".migrate.tmp";
            File.WriteAllText(tmp, serialized, new UTF8Encoding(false));
            File.Move(tmp, uiPath, true);
            return true;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine("SiaTaskRun: ui.json не сохранён при миграции: " + error.Message);
            return false;
        }
    }

    private static JsonObject? ReadObject(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            return JsonNode.Parse(File.ReadAllText(path, Encoding.UTF8)) as JsonObject;
        }
        catch { return null; }
    }
}
