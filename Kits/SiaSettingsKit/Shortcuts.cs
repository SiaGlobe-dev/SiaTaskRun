/* MIT License · Copyright (c) 2026 Elena Me, SiaGlobe, SiaPLC. Source: http://siaplc.ru · Part of SIA GLOBE Ecosystem. · MANIFEST-CODE-MIT */
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;

namespace SiaSettingsKit;

/// Ярлыки: рабочий стол и автозапуск через папку «Автозагрузка» (как у человека в проводнике),
/// а не через ветку реестра Run — так понятнее и видно глазами.
public static class Shortcuts
{
    /// Создать ярлык на рабочем столе. Возвращает готовую фразу для человека.
    public static string CreateDesktopShortcut(string programName, string iconPath = "")
    {
        var desktop = FindDesktop();
        if (string.IsNullOrWhiteSpace(desktop)) return "Не удалось найти рабочий стол.";
        return CreateIn(desktop, programName, iconPath);
    }

    /// Путь к папке «Автозагрузка» пользователя (пусто, если не нашлась).
    public static string StartupFolder => FindStartup();

    /// Положить ярлык программы в папку «Автозагрузка» пользователя.
    public static string CreateStartupShortcut(string programName, string iconPath = "", string arguments = "")
    {
        var startup = FindStartup();
        if (string.IsNullOrWhiteSpace(startup)) return "Не удалось найти папку «Автозагрузка».";
        return CreateIn(startup, programName, iconPath, arguments);
    }

    /// Убрать ярлык из «Автозагрузки». true — если файла больше нет.
    public static bool RemoveStartupShortcut(string programName)
    {
        try
        {
            var startup = FindStartup();
            if (string.IsNullOrWhiteSpace(startup)) return false;
            var link = Path.Combine(startup, SafeName(programName) + ".lnk");
            if (File.Exists(link)) File.Delete(link);
            return !File.Exists(link);
        }
        catch (Exception e)
        {
            Log("не удалось убрать ярлык автозапуска: " + e);
            return false;
        }
    }

    /// Есть ли уже ярлык в «Автозагрузке».
    public static bool StartupShortcutExists(string programName)
    {
        try
        {
            var startup = FindStartup();
            return !string.IsNullOrWhiteSpace(startup) &&
                   File.Exists(Path.Combine(startup, SafeName(programName) + ".lnk"));
        }
        catch { return false; }
    }

    // ------------------------------------------------------------------ внутри

    private static string SafeName(string programName) =>
        string.IsNullOrWhiteSpace(programName) ? "SiaGlobe программа" : programName;

    /// Один и тот же способ: ярлык через оболочку Windows, с проверкой, что файл появился.
    private static string CreateIn(string folder, string programName, string iconPath, string arguments = "")
    {
        try
        {
            var exe = Environment.ProcessPath ?? "";
            if (exe.Length == 0) return "Не удалось определить файл программы.";

            var name = SafeName(programName);
            var linkPath = Path.Combine(folder, name + ".lnk");

            var shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType is null) return "Создание ярлыка недоступно на этой системе.";

            var shell = Activator.CreateInstance(shellType)
                        ?? throw new InvalidOperationException("не удалось открыть оболочку Windows");

            var link = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell,
                new object[] { linkPath }) ?? throw new InvalidOperationException("не удалось создать ярлык");

            var linkType = link.GetType();
            linkType.InvokeMember("TargetPath", BindingFlags.SetProperty, null, link, new object[] { exe });
            linkType.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, link,
                new object[] { Path.GetDirectoryName(exe) ?? "" });
            linkType.InvokeMember("IconLocation", BindingFlags.SetProperty, null, link,
                new object[] { !string.IsNullOrWhiteSpace(iconPath) && File.Exists(iconPath) ? iconPath : exe });
            if (!string.IsNullOrWhiteSpace(arguments))
                linkType.InvokeMember("Arguments", BindingFlags.SetProperty, null, link, new object[] { arguments });
            linkType.InvokeMember("Description", BindingFlags.SetProperty, null, link, new object[] { name });
            linkType.InvokeMember("Save", BindingFlags.InvokeMethod, null, link, null);

            if (!File.Exists(linkPath))
            {
                Log("ярлык не появился: " + linkPath);
                return "Ярлык не появился: " + linkPath;
            }

            return $"Ярлык создан: {linkPath}";
        }
        catch (Exception e)
        {
            Log("ошибка ярлыка: " + e);
            return "Не удалось создать ярлык: " + e.Message;
        }
    }

    /// Рабочий стол пользователя. Правду знает только оболочка Windows: рабочий стол
    /// могли перенести на другой диск или в OneDrive — тогда %USERPROFILE%\Desktop
    /// остаётся пустым огрызком, и ярлык «создан», но его никто не видит.
    /// Порядок: известная папка оболочки → реестр → профиль → общий рабочий стол.
    private static string FindDesktop()
    {
        // 1) FOLDERID_Desktop: тот же путь, что открывает Проводник, с переносом и OneDrive.
        try
        {
            var known = KnownFolder(DesktopId);
            if (Directory.Exists(known)) return Chosen(known);
        }
        catch { }

        // 2) Реестр оболочки: User Shell Folders (с переменными) и Shell Folders (раскрытый).
        foreach (var sub in new[]
                 {
                     @"Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders",
                     @"Software\Microsoft\Windows\CurrentVersion\Explorer\Shell Folders"
                 })
        {
            try
            {
                using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(sub);
                if (key?.GetValue("Desktop") is string reg && reg.Length > 0)
                {
                    var expanded = Environment.ExpandEnvironmentVariables(reg);
                    if (Directory.Exists(expanded)) return Chosen(expanded);
                }
            }
            catch { }
        }

        // 3) Профиль пользователя — только если оболочка ничего не сказала.
        var profile = Environment.GetEnvironmentVariable("USERPROFILE");
        if (!string.IsNullOrWhiteSpace(profile))
        {
            var user = Path.Combine(profile, "Desktop");
            if (Directory.Exists(user)) return Chosen(user);
        }

        try
        {
            var fromShell = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            if (!string.IsNullOrWhiteSpace(fromShell) && Directory.Exists(fromShell)) return Chosen(fromShell);
        }
        catch { }

        // 4) Общий рабочий стол — крайний случай: обычному пользователю туда писать нельзя.
        var fallback = Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory);
        if (!string.IsNullOrWhiteSpace(fallback) && Directory.Exists(fallback))
        {
            Log("рабочий стол не найден, беру общий: " + fallback);
            return fallback;
        }

        Log("рабочий стол не найден");
        return "";
    }

    /// Выбранный рабочий стол пишем в журнал: по нему сразу видно, куда лёг ярлык.
    private static string Chosen(string path)
    {
        Log("рабочий стол: " + path);
        return path;
    }

    private static readonly Guid DesktopId = new("B4BFCC3A-DB2C-424C-B029-7FE99A87C641");

    /// Папка «Автозагрузка» пользователя: та же, что открывается в проводнике.
    private static string FindStartup() =>
        FindFolder(Environment.SpecialFolder.Startup,
            new Guid("B97D20BB-F46A-4C97-BA10-5E3608430854"), // FOLDERID_Startup
            @"Microsoft\Windows\Start Menu\Programs\Startup",
            "");

    private static string FindFolder(Environment.SpecialFolder special, Guid knownFolderId,
                                     string tailFromProfile, string fallback)
    {
        var candidates = new List<string>();

        try { candidates.Add(Environment.GetFolderPath(special)); } catch { }
        try { candidates.Add(KnownFolder(knownFolderId)); } catch { }

        var profile = Environment.GetEnvironmentVariable("USERPROFILE");
        if (!string.IsNullOrWhiteSpace(profile) && !string.IsNullOrWhiteSpace(tailFromProfile))
            candidates.Add(Path.Combine(profile, tailFromProfile));

        var appData = Environment.GetEnvironmentVariable("APPDATA");
        if (!string.IsNullOrWhiteSpace(appData) && tailFromProfile.Length > 0)
            candidates.Add(Path.Combine(appData, tailFromProfile));

        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders");
            var valueName = special == Environment.SpecialFolder.Startup ? "Startup" : "Desktop";
            if (key?.GetValue(valueName) is string reg)
                candidates.Add(Environment.ExpandEnvironmentVariables(reg));
        }
        catch { }

        if (!string.IsNullOrWhiteSpace(fallback)) candidates.Add(fallback);

        foreach (var c in candidates)
        {
            if (string.IsNullOrWhiteSpace(c)) continue;
            if (Directory.Exists(c)) return c;
        }

        Log("папка не найдена (" + special + "), проверены: " + string.Join(" | ", candidates));
        return "";
    }

    private static string KnownFolder(Guid id)
    {
        var hr = SHGetKnownFolderPath(ref id, 0, IntPtr.Zero, out var ptr);
        if (hr != 0 || ptr == IntPtr.Zero) return "";
        try { return Marshal.PtrToStringUni(ptr) ?? ""; }
        finally { Marshal.FreeCoTaskMem(ptr); }
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHGetKnownFolderPath(ref Guid rfid, uint flags, IntPtr token, out IntPtr path);

    private static void Log(string text)
    {
        try
        {
            File.AppendAllText(Path.Combine(AppContext.BaseDirectory, "shortcut.log"),
                $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {text}{Environment.NewLine}");
        }
        catch { }
    }
}
