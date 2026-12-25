/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System;
using System.Collections.Generic;
using System.Linq;

namespace SiaTaskRun.Models;

/// Дни недели — один список на всю программу: кнопки в форме дела и подпись в списке
/// берут подписи отсюда, чтобы «Mon» не показывалось человеку.
/// Код остаётся латинским: так дни лежат в tasks.json и так их понимает расписание.
public static class WeekDays
{
    public sealed record Day(string Code, string Short, string Full);

    public static readonly IReadOnlyList<Day> All = new[]
    {
        new Day("Mon", "Пн", "Понедельник"),
        new Day("Tue", "Вт", "Вторник"),
        new Day("Wed", "Ср", "Среда"),
        new Day("Thu", "Чт", "Четверг"),
        new Day("Fri", "Пт", "Пятница"),
        new Day("Sat", "Сб", "Суббота"),
        new Day("Sun", "Вс", "Воскресенье")
    };

    /// «Mon» → «Пн». Незнакомый код возвращаем как есть: чужие данные не прячем.
    public static string Short(string code)
    {
        foreach (var d in All)
        {
            if (string.Equals(d.Code, code, StringComparison.OrdinalIgnoreCase)) return d.Short;
        }
        return code;
    }

    /// Список кодов → «Пн, Ср, Пт».
    public static string Label(IEnumerable<string> codes) => string.Join(", ", codes.Select(Short));
}
