/* MIT License · Copyright (c) 2026 Elena Me, SiaGlobe, SiaPLC. Source: http://siaplc.ru · Part of SIA GLOBE Ecosystem. · MANIFEST-CODE-MIT */
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text.Json;

namespace SiaSettingsKit;

/// Готовая иконка из набора SiaIcons: плитка в галерее (png) и годный значок (ico).
public sealed class IconVariant
{
    public string Id { get; init; } = "";
    public string Label { get; init; } = "";
    public string PngPath { get; init; } = "";
    public string IcoPath { get; init; } = "";

    public bool IsDefault => Id == "default";
}

/// Наборы значков в папке программы: загрузка ZIP от SiaIcons и чтение того, что уже лежит.
public static class IconSet
{
    public const string FolderName = "icons";

    public static string DirFor(string programDir) =>
        Path.Combine(string.IsNullOrWhiteSpace(programDir) ? AppContext.BaseDirectory : programDir, FolderName);

    /// Развернуть ZIP-набор в папку icons подпапкой по имени файла. Возвращает путь подпапки.
    public static string ImportZip(string zipPath, string programDir)
    {
        var root = DirFor(programDir);
        Directory.CreateDirectory(root);

        var name = Path.GetFileNameWithoutExtension(zipPath);
        foreach (var bad in Path.GetInvalidFileNameChars()) name = name.Replace(bad, '_');
        var target = Path.Combine(root, name);
        if (Directory.Exists(target)) Directory.Delete(target, true);
        Directory.CreateDirectory(target);

        ZipFile.ExtractToDirectory(zipPath, target, overwriteFiles: true);

        // Внутри ZIP набор может лежать на уровень глубже — поднимаем, если так.
        var nested = Directory.GetDirectories(target);
        if (nested.Length == 1 && Directory.GetFiles(target).Length == 0)
        {
            foreach (var file in Directory.GetFiles(nested[0])) File.Move(file, Path.Combine(target, Path.GetFileName(file)), true);
            foreach (var dir in Directory.GetDirectories(nested[0])) Directory.Move(dir, Path.Combine(target, Path.GetFileName(dir)));
            Directory.Delete(nested[0], true);
        }

        return target;
    }

    /// Все значки наборов: ищем .ico, рядом с которым есть .png для плитки.
    public static List<IconVariant> Load(string programDir)
    {
        var list = new List<IconVariant>();
        var root = DirFor(programDir);
        if (!Directory.Exists(root)) return list;

        var labels = ReadLabels(root);

        foreach (var ico in Directory.GetFiles(root, "*.ico", SearchOption.AllDirectories))
        {
            var png = Path.ChangeExtension(ico, ".png");
            if (!File.Exists(png)) png = "";
            var id = Path.Combine(Path.GetFileName(Path.GetDirectoryName(ico)) ?? "", Path.GetFileNameWithoutExtension(ico));
            list.Add(new IconVariant
            {
                Id = id,
                Label = labels.TryGetValue(id, out var label) && label.Length > 0
                    ? label
                    : Path.GetFileNameWithoutExtension(ico),
                PngPath = png,
                IcoPath = ico
            });
        }

        foreach (var png in Directory.GetFiles(root, "*.png", SearchOption.AllDirectories))
        {
            if (File.Exists(Path.ChangeExtension(png, ".ico"))) continue;
            var id = Path.Combine(Path.GetFileName(Path.GetDirectoryName(png)) ?? "", Path.GetFileNameWithoutExtension(png));
            list.Add(new IconVariant
            {
                Id = id,
                Label = labels.TryGetValue(id, out var label) && label.Length > 0
                    ? label
                    : Path.GetFileNameWithoutExtension(png),
                PngPath = png,
                IcoPath = ""
            });
        }

        list.Sort((a, b) => string.Compare(a.Id, b.Id, StringComparison.OrdinalIgnoreCase));
        return list;
    }

    /// Подписи из icons.json / meta.json, если набор их принёс.
    private static Dictionary<string, string> ReadLabels(string root)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        void TryJson(string path)
        {
            try
            {
                if (!File.Exists(path)) return;
                using var doc = JsonDocument.Parse(File.ReadAllText(path));
                if (!doc.RootElement.TryGetProperty("icons", out var arr) || arr.ValueKind != JsonValueKind.Array) return;
                foreach (var item in arr.EnumerateArray())
                {
                    if (!item.TryGetProperty("id", out var id) || id.GetString() is not { Length: > 0 } key) continue;
                    var title = item.TryGetProperty("title", out var t) ? t.GetString() : null;
                    if (!string.IsNullOrWhiteSpace(title)) result[key] = title!;
                }
            }
            catch { }
        }

        TryJson(Path.Combine(root, "icons.json"));
        return result;
    }
}
