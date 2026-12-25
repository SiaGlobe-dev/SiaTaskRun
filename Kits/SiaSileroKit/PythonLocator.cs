/* MIT License · Copyright (c) 2026 Elena Me, SiaGlobe, SiaPLC. Source: http://siaplc.ru · Part of SIA GLOBE Ecosystem. · MANIFEST-CODE-MIT */
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;

namespace SiaSileroKit;

/// Поиск Python и проверки, которые можно сделать без запуска движка.
/// Главная беда дома одна: на ПК два Python, пакет стоит в одном, движок берёт другой (0.1.65).
internal static class PythonLocator
{
    private static readonly string[] Candidates = { "python", "python3", "py" };

    /// Путь, указанный человеком (или из config.json). Можно указать папку —
    /// вернём python.exe внутри. null — там ничего нет.
    public static string? Normalize(string configured)
    {
        var v = (configured ?? "").Trim().Trim('"');
        if (v.Length == 0) return null;

        try
        {
            if (Directory.Exists(v)) v = Path.Combine(v, "python.exe");
            if (File.Exists(v)) return v;
        }
        catch { }

        return null;
    }

    /// Какой Python запускать.
    /// 1) что указали руками; 2) PATH; 3) `py -0p`; 4) обычные папки установки.
    /// Последние два нужны, когда Python поставили ПОСЛЕ запуска программы —
    /// её PATH уже не обновится, и «python» в нём не появится.
    public static string? Resolve(string configured)
    {
        var manual = Normalize(configured);
        if (manual is not null) return manual;

        foreach (var name in Candidates)
        {
            var full = FullPathOf(name);
            if (full is not null && CanRun(full)) return full;
        }

        foreach (var full in FromPyLauncher())
        {
            if (CanRun(full)) return full;
        }

        foreach (var full in FromCommonDirs())
        {
            if (CanRun(full)) return full;
        }

        return null;
    }

    /// Установленные Python из списка `py -0p` (лаунчер знает их даже без PATH).
    private static IEnumerable<string> FromPyLauncher()
    {
        var list = new List<string>();

        try
        {
            var (code, output) = Run("py", new[] { "-0p" }, 5000);
            if (code != 0 || output.Length == 0) return list;

            foreach (var raw in output.Split('\n'))
            {
                var line = raw.Trim();
                if (line.Length == 0) continue;

                var token = line
                    .Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries)
                    .LastOrDefault(x => x.EndsWith("python.exe", StringComparison.OrdinalIgnoreCase));

                if (token is null) continue;

                var path = token.Trim('*', '"', '\'');
                if (File.Exists(path)) list.Add(path);
            }
        }
        catch { }

        return list;
    }

    /// Обычные места установки: C:\python314, Program Files\Python*, LOCALAPPDATA\Programs\Python\*.
    private static IEnumerable<string> FromCommonDirs()
    {
        var roots = new List<string>();

        void AddRoot(string? dir)
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(dir) && Directory.Exists(dir)) roots.Add(dir!);
            }
            catch { }
        }

        AddRoot(@"C:\");
        AddRoot(Environment.GetEnvironmentVariable("ProgramFiles"));
        AddRoot(Environment.GetEnvironmentVariable("ProgramFiles(x86)"));
        AddRoot(Environment.GetEnvironmentVariable("ProgramData"));

        var local = Environment.GetEnvironmentVariable("LOCALAPPDATA");
        if (!string.IsNullOrWhiteSpace(local)) AddRoot(Path.Combine(local!, "Programs", "Python"));

        try
        {
            AddRoot(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                "AppData", "Local", "Programs", "Python"));
        }
        catch { }

        var found = new List<string>();

        foreach (var root in roots)
        {
            // Папка вида python314 / Python314 прямо в корне.
            foreach (var pattern in new[] { "python*", "Python*" })
            {
                try
                {
                    foreach (var dir in Directory.EnumerateDirectories(root, pattern, SearchOption.TopDirectoryOnly))
                    {
                        var exe = Path.Combine(dir, "python.exe");
                        if (File.Exists(exe)) found.Add(exe);

                        // Вложенный вариант: ...\Python\Python314\python.exe
                        try
                        {
                            foreach (var sub in Directory.EnumerateDirectories(dir, pattern, SearchOption.TopDirectoryOnly))
                            {
                                var subExe = Path.Combine(sub, "python.exe");
                                if (File.Exists(subExe)) found.Add(subExe);
                            }
                        }
                        catch { }
                    }
                }
                catch { }
            }
        }

        return found.Distinct(StringComparer.OrdinalIgnoreCase);
    }

    /// Полный путь к python.exe по имени, через переменную PATH (без запуска процесса).
    public static string? FullPathOf(string exe)
    {
        try
        {
            if (Path.IsPathRooted(exe) && File.Exists(exe)) return exe;

            var path = Environment.GetEnvironmentVariable("PATH") ?? "";
            foreach (var dir in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            {
                try
                {
                    foreach (var name in new[] { exe, exe + ".exe" })
                    {
                        var candidate = Path.Combine(dir.Trim(), name);
                        if (File.Exists(candidate)) return candidate;
                    }
                }
                catch { }
            }
        }
        catch { }
        return null;
    }

    /// Python в PATH (для предупреждения «два Python на ПК»).
    public static string PythonInPath() => FullPathOf("python") ?? "";

    /// Проверка «этот python вообще запускается» — без неё на чужом ПК получаем молчание.
    public static bool CanRun(string exe)
    {
        var (code, _) = Run(exe, new[] { "-c", "import sys; print(sys.version.split()[0])" }, 6000);
        return code == 0;
    }

    /// Версия Python строкой («3.14.0») или пусто, если не отвечает.
    public static string Version(string exe)
    {
        var (code, output) = Run(exe, new[] { "-c", "import sys; print(sys.version.split()[0])" }, 6000);
        return code == 0 ? output.Trim() : "";
    }

    /// Есть ли в этом Python пакет silero-tts.
    /// Проверяем через find_spec (без импорта torch): это доли секунды вместо десятков.
    public static bool PackagePresent(string exe)
    {
        const string script = "import importlib.util as u, sys; sys.exit(0 if u.find_spec('silero_tts') else 3)";
        var (code, _) = Run(exe, new[] { "-c", script }, 20000);
        return code == 0;
    }

    /// Запуск python с аргументами и чтением вывода в UTF-8 (иначе кириллица станет «?????»).
    public static (int Code, string Output) Run(string exe, string[] args, int timeoutMs)
    {
        try
        {
            var psi = new ProcessStartInfo(exe)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            foreach (var a in args) psi.ArgumentList.Add(a);
            psi.Environment["PYTHONIOENCODING"] = "utf-8";
            psi.Environment["PYTHONUTF8"] = "1";

            using var p = Process.Start(psi);
            if (p is null) return (-1, "");

            var output = p.StandardOutput.ReadToEndAsync();
            p.StandardError.ReadToEnd();
            if (!p.WaitForExit(Math.Max(1000, timeoutMs)))
            {
                try { p.Kill(true); } catch { }
                return (-2, "");
            }
            return (p.ExitCode, output.GetAwaiter().GetResult());
        }
        catch
        {
            return (-1, "");
        }
    }

    /// Модели на диске: какие файлы *.pt есть и сколько они весят.
    public static (List<string> Files, double SizeMb) ModelsOnDisk(string modelsDir)
    {
        var files = new List<string>();
        double bytes = 0;
        try
        {
            var store = Path.Combine(modelsDir, "silero_models");
            var dir = Directory.Exists(store) ? store : modelsDir;
            if (!Directory.Exists(dir)) return (files, 0);
            foreach (var f in Directory.GetFiles(dir, "*.pt"))
            {
                files.Add(Path.GetFileName(f));
                try { bytes += new FileInfo(f).Length; } catch { }
            }
        }
        catch { }
        return (files, Math.Round(bytes / 1024d / 1024d, 1));
    }

    /// Модель `model` (например v5_6_ru) есть среди файлов вида v5_6_ru_ru.pt.
    public static bool ModelMatches(IEnumerable<string> files, string model)
    {
        if (string.IsNullOrWhiteSpace(model)) return false;
        foreach (var f in files)
        {
            if (f.StartsWith(model, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }
}
