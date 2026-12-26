/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SiaTaskRun.Services;

/// <summary>Настройки стандартной оболочки SiaTaskRun. Хранятся отдельно от рабочего config.json планировщика.</summary>
public sealed class RuntimeState
{
    [JsonPropertyName("theme")] public string Theme { get; set; } = "luma-1";
    [JsonPropertyName("language")] public string Language { get; set; } = "ru";
    [JsonPropertyName("font_size")] public int FontSize { get; set; } = 20;
    [JsonPropertyName("zoom")] public double Zoom { get; set; } = 1.0;
    [JsonPropertyName("start_in_tray")] public bool StartInTray { get; set; } = true;
    [JsonPropertyName("open_maximized")] public bool OpenMaximized { get; set; } = true;
    /// <summary>Общий режим приватности: по умолчанию скрывает локальные пути и имя профиля.</summary>
    [JsonPropertyName("privacy")] public bool Privacy { get; set; } = true;

    [JsonIgnore]
    public double UiScale => Math.Clamp(Zoom, 0.8, 1.4) * (Math.Clamp(FontSize, 14, 32) / 20.0);
}

public static class RuntimeSettings
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
    };

    public static RuntimeState Current { get; private set; } = new();
    public static string ConfigPath => Path.Combine(AppContext.BaseDirectory, "shell.json");
    public static event Action? Changed;

    public static void Load()
    {
        var state = new RuntimeState();
        try
        {
            if (File.Exists(ConfigPath))
                state = JsonSerializer.Deserialize<RuntimeState>(File.ReadAllText(ConfigPath), JsonOptions) ?? new RuntimeState();
        }
        catch (Exception error)
        {
            Console.Error.WriteLine($"shell.json не прочитан: {error.Message}");
        }
        state.Theme = string.IsNullOrWhiteSpace(state.Theme) ? "luma-1" : state.Theme.Trim();
        state.Language = string.IsNullOrWhiteSpace(state.Language) ? "ru" : state.Language.Trim().ToLowerInvariant();
        state.FontSize = Math.Clamp(state.FontSize, 14, 32);
        state.Zoom = Math.Clamp(state.Zoom, 0.8, 1.4);
        Current = state;
    }

    public static void Update(Action<RuntimeState> mutate)
    {
        mutate(Current);
        Save();
        Changed?.Invoke();
    }

    public static void Save()
    {
        try
        {
            File.WriteAllText(ConfigPath, JsonSerializer.Serialize(Current, JsonOptions), new UTF8Encoding(false));
        }
        catch (Exception error)
        {
            Console.Error.WriteLine($"shell.json не сохранён: {error.Message}");
        }
    }
}
