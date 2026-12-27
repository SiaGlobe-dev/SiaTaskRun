/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System;
using System.Text.Json.Nodes;
using SiaGlobe.UI.Kit;
using SiaGlobe.UI.Kit.Settings;

namespace SiaTaskRun.Services;

/// <summary>
/// Тонкий прикладной адаптер к состоянию SiaGlobe.UI.Kit. Приватность — штатная опция манифеста
/// (settings.general.items, id "privacy"); остальные настройки живут в SiaUiState ядра.
/// </summary>
public static class TaskRunUi
{
    public const string PrivacyOptionId = "privacy";

    public static SiaUiRuntime Runtime => SiaUiBootstrap.Current
        ?? throw new InvalidOperationException("SiaGlobe.UI.Kit ещё не инициализирован: SiaUiBootstrap.Use не вызван.");

    public static SiaUiState State => Runtime.State;

    public static bool Privacy
    {
        get
        {
            JsonNode? node = Runtime.GetOptionValue(PrivacyOptionId);
            return node is JsonValue value && value.TryGetValue<bool>(out bool hidden) ? hidden : true;
        }
    }

    public static void SetPrivacy(bool hidden)
    {
        if (Privacy == hidden) return;
        Runtime.SetOptionValue(PrivacyOptionId, JsonValue.Create(hidden));
    }

    public static void Update(Action<SiaUiState> mutate) => Runtime.Store.Update(mutate);

    public static event Action? Changed
    {
        add => Runtime.Changed += value;
        remove => Runtime.Changed -= value;
    }
}
