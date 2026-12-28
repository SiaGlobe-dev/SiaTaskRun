/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System;
using System.Text.Json.Nodes;
using SiaGlobe.UI.Kit;
using SiaGlobe.UI.Kit.Settings;

namespace SiaTaskRun.Services;

/// <summary>
/// Тонкий прикладной адаптер к состоянию SiaGlobe.UI.Kit. Приватность — штатная положительная
/// опция showSensitive: false (по умолчанию) = скрыто, true = пользователь разрешил показ.
/// </summary>
public static class TaskRunUi
{
    public const string ShowSensitiveOptionId = "showSensitive";

    public static SiaUiRuntime Runtime => SiaUiBootstrap.Current
        ?? throw new InvalidOperationException("SiaGlobe.UI.Kit ещё не инициализирован: SiaUiBootstrap.Use не вызван.");

    public static SiaUiState State => Runtime.State;

    public static bool ShowSensitive
    {
        get
        {
            JsonNode? node = Runtime.GetOptionValue(ShowSensitiveOptionId);
            return node is JsonValue value && value.TryGetValue<bool>(out bool shown) && shown;
        }
    }

    public static bool Hidden => !ShowSensitive;
    /// <summary>Совместимое имя для маскирования: true — данные скрыты (инверсия showSensitive).</summary>
    public static bool Privacy => Hidden;

    public static void SetShowSensitive(bool shown)
    {
        if (ShowSensitive == shown) return;
        Runtime.SetOptionValue(ShowSensitiveOptionId, JsonValue.Create(shown));
    }

    public static void SetPrivacy(bool hidden) => SetShowSensitive(!hidden);

    public static void Update(Action<SiaUiState> mutate) => Runtime.Store.Update(mutate);

    public static event Action? Changed
    {
        add => Runtime.Changed += value;
        remove => Runtime.Changed -= value;
    }
}
