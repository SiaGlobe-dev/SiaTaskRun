/* MIT License · Copyright (c) 2026 Elena Me, SiaGlobe, SiaPLC. Source: http://siaplc.ru · Part of SIA GLOBE Ecosystem. · MANIFEST-CODE-MIT */
using System;
using System.Collections.Generic;
using Avalonia.Controls;

namespace SiaSettingsKit;

/// Данные программы, которые нужны окну настроек.
public sealed class SettingsContext
{
    public string ProgramId { get; init; } = "";
    public string ProgramName { get; init; } = "";
    public string Version { get; init; } = "";

    /// Режим сборки: debug или release. Передаётся в SiaUpdater.
    public string Mode { get; init; } = "release";

    /// Строки вкладки «Общее»: что показать про программу.
    public List<(string Label, string Value)> GeneralRows { get; init; } = new();

    /// Свои вкладки программы (например, «Звук» у SiaVolumeControlAvl).
    public List<ISettingsTab> Tabs { get; init; } = new();

    /// Куда писать ui.json. Пусто — рядом с exe программы.
    public string ProgramDir { get; init; } = "";

    /// Проверка обновления: если задано — кнопка «Проверить обновление» вызывает это действие.
    public Action? CheckUpdates { get; init; }
}

/// Вкладка, которую программа добавляет в общее окно настроек.
public interface ISettingsTab
{
    string Title { get; }

    /// Создать содержимое вкладки (обычно UserControl). Вызывается один раз при открытии окна.
    Control CreateContent();
}
