/* MIT License · Copyright (c) 2026 Elena Me, SiaGlobe, SiaPLC. Source: http://siaplc.ru · Part of SIA GLOBE Ecosystem. · MANIFEST-CODE-MIT */
using System;
using System.Diagnostics;
using System.IO;

namespace SiaSettingsKit;

/// Паспорт программы берётся из её собственного exe, а не из config.json.
/// Имя — ProductName, версия — ProductVersion, описание — FileDescription.
public static class AppInfo
{
    private static FileVersionInfo? _info;

    public static string ExePath =>
        Environment.ProcessPath
        ?? Path.Combine(AppContext.BaseDirectory, AppDomain.CurrentDomain.FriendlyName + ".exe");

    private static FileVersionInfo Info
    {
        get
        {
            if (_info is not null) return _info;
            try { _info = FileVersionInfo.GetVersionInfo(ExePath); }
            catch { _info = null!; }
            return _info!;
        }
    }

    /// Имя программы из exe (ProductName), иначе имя файла без расширения.
    public static string Name
    {
        get
        {
            var name = Info?.ProductName;
            if (!string.IsNullOrWhiteSpace(name)) return name!;
            return Path.GetFileNameWithoutExtension(ExePath);
        }
    }

    /// Версия из exe (ProductVersion), иначе FileVersion, иначе 0.0.0.
    /// Хвост после «+» отбрасываем: сборка помечает там режим («0.1.89+debug»),
    /// человеку в заголовке окна нужен чистый номер.
    public static string Version
    {
        get
        {
            var version = Info?.ProductVersion;
            if (string.IsNullOrWhiteSpace(version)) version = Info?.FileVersion;
            if (string.IsNullOrWhiteSpace(version)) return "0.0.0";

            var plus = version!.IndexOf('+');
            return plus > 0 ? version.Substring(0, plus) : version;
        }
    }

    /// Режим сборки, записанный в версии exe: «0.1.89+debug» → «debug».
    /// Нужен там, где программу смотрят снаружи (обновление, список программ).
    public static string BuildMode
    {
        get
        {
            var version = Info?.ProductVersion ?? "";
            var plus = version.IndexOf('+');
            if (plus < 0 || plus + 1 >= version.Length) return Mode;

            var tail = version.Substring(plus + 1).Trim().ToLowerInvariant();
            return tail.Contains("debug") ? "debug" : tail.Contains("release") ? "release" : Mode;
        }
    }

    /// Описание программы из exe.
    public static string Description => Info?.FileDescription ?? "";

    /// Режим сборки — из кода, а не из конфига.
    public static string Mode
    {
        get
        {
#if DEBUG
            return "debug";
#else
            return "release";
#endif
        }
    }

    public static bool IsDebug => Mode == "debug";
}
