/* MIT License · Copyright (c) 2026 Elena Me, SiaGlobe, SiaPLC. Source: http://siaplc.ru · Part of SIA GLOBE Ecosystem. · MANIFEST-CODE-MIT */
using System;
using System.Runtime.InteropServices;

namespace SiaSettingsKit;

/// Обновление кэша значков Проводника: без этого новый .ico виден только после ручной смены значка.
public static class ShellRefresh
{
    private const uint SHCNE_ASSOCCHANGED = 0x08000000;
    private const uint SHCNF_IDLIST = 0x0000;

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern void SHChangeNotify(uint wEventId, uint uFlags, IntPtr dwItem1, IntPtr dwItem2);

    /// Вызывать один раз и в самом конце: когда .ico уже записан, а .lnk уже создан и ссылается на него.
    public static void Icons()
    {
        try
        {
            SHChangeNotify(SHCNE_ASSOCCHANGED, SHCNF_IDLIST, IntPtr.Zero, IntPtr.Zero);
        }
        catch
        {
            // Проводник не обновился — не повод валить программу.
        }
    }
}
