/* MIT License · Copyright (c) 2026 Elena Me · SiaPLC-AiStudio (SiaGlobe, SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace SiaTaskRun.Services;

/// <summary>
/// Маскирование локальных путей и имени профиля для режима приватности SiaTaskRun.
/// Маска применяется только к отображению: файлы, config.json и движок остаются нетронутыми.
/// </summary>
public static class PrivacyMask
{
    private static readonly Regex ProfilePath = new(
        @"(?i)(?<![A-Za-z0-9])[A-Za-z]:\\Users\\[^\r\n""'<>|]+", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex DrivePath = new(
        @"(?i)(?<![A-Za-z0-9])[A-Za-z]:\\[^\r\n""'<>|]+", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex UncPath = new(
        @"(?i)(?<![\\A-Za-z0-9])\\\\[^\r\n""'<>|]+", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>Полный путь в поле ввода, предупреждении или списке путей.</summary>
    public static string Path(string? value, bool hidden, string placeholder = "•••")
    {
        if (!hidden) return value ?? "";
        return string.IsNullOrWhiteSpace(value) ? "" : placeholder;
    }

    /// <summary>
    /// Текст журнала/сообщения: сначала убираем известные полные пути (они могут содержать пробелы),
    /// затем профиль пользователя, имя учётной записи и прочие абсолютные пути Windows.
    /// </summary>
    public static string Text(string? text, bool hidden, IEnumerable<string>? knownPaths = null, string placeholder = "•••")
    {
        if (!hidden || string.IsNullOrEmpty(text)) return text ?? "";
        string masked = text;

        if (knownPaths is not null)
        {
            foreach (string path in knownPaths
                         .Where(p => !string.IsNullOrWhiteSpace(p) && p.Trim().Length > 2)
                         .Select(p => p.Trim())
                         .Distinct(StringComparer.OrdinalIgnoreCase)
                         .OrderByDescending(p => p.Length))
            {
                // Только целый известный путь: каталог не должен заменяться как префикс
                // более длинного пути, иначе останется относительный хвост без буквы диска.
                string pattern = Regex.Escape(path) + @"(?![\\\w.-])";
                masked = Regex.Replace(masked, pattern, _ => placeholder,
                    RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(300));
            }
        }

        string user = Environment.UserName;
        if (!string.IsNullOrWhiteSpace(user) && user.Length >= 2)
        {
            masked = Regex.Replace(masked, $@"(?<![A-Za-z0-9]){Regex.Escape(user)}(?![A-Za-z0-9])",
                placeholder, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(300));
        }

        masked = ProfilePath.Replace(masked, placeholder);
        masked = DrivePath.Replace(masked, placeholder);
        masked = UncPath.Replace(masked, placeholder);
        return masked;
    }
}
