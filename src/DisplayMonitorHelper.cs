using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

public class DisplayMonitorInfo
{
    public int Index { get; set; }
    public string DeviceName { get; set; } = "";
    public string FriendlyLabel { get; set; } = "";
    public bool IsPrimary { get; set; }
    public int Left { get; set; }
    public int Top { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    public int RefreshHz { get; set; } = 60;
    public int Right => Left + Width;
    public int Bottom => Top + Height;
}

/// <summary>
/// Native Win32 multi-monitor inspector (EnumDisplayDevices + EnumDisplaySettings + MonitorFromWindow).
/// Accurately reads each monitor's real refresh rate (e.g., 144 Hz primary, 180 Hz secondary)
/// and physical screen coordinates (rcMonitor) without DWM cross-monitor confusion or hardcoded 60 Hz.
/// </summary>
public static class DisplayMonitorHelper
{
    private const int DISPLAY_DEVICE_ATTACHED_TO_DESKTOP = 0x00000001;
    private const int DISPLAY_DEVICE_PRIMARY_DEVICE = 0x00000004;
    private const int ENUM_CURRENT_SETTINGS = -1;
    private const uint MONITOR_DEFAULTTONEAREST = 0x00000002;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct DISPLAY_DEVICE
    {
        public int cb;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString;
        public int StateFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceID;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct DEVMODE
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
        public short dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
        public int dmFields;
        public int dmPositionX, dmPositionY, dmDisplayOrientation, dmDisplayFixedOutput;
        public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
        public short dmLogPixels;
        public int dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT
    {
        public int Left, Top, Right, Bottom;
        public int Width => Right - Left;
        public int Height => Bottom - Top;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct MONITORINFOEX
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string szDevice;
    }

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern bool EnumDisplayDevices(string lpDevice, uint iDevNum, ref DISPLAY_DEVICE lpDisplayDevice, uint dwFlags);

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern bool EnumDisplaySettings(string lpszDeviceName, int iModeNum, ref DEVMODE lpDevMode);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFOEX lpmi);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    private static readonly object _monLock = new object();
    private static List<DisplayMonitorInfo> _cachedMonitors;
    private static DateTime _cachedMonitorsUtc = DateTime.MinValue;
    private static bool _displayEventHooked;

    public static void InvalidateCache()
    {
        lock (_monLock) { _cachedMonitorsUtc = DateTime.MinValue; }
    }

    public static List<DisplayMonitorInfo> GetAllMonitors(bool forceRefresh = false)
    {
        if (!_displayEventHooked)
        {
            _displayEventHooked = true;
#if NETFRAMEWORK
            try { Microsoft.Win32.SystemEvents.DisplaySettingsChanged += (s, e) => InvalidateCache(); } catch { }
#endif
        }
        lock (_monLock)
        {
            if (!forceRefresh && _cachedMonitors != null && (DateTime.UtcNow - _cachedMonitorsUtc).TotalSeconds < 60)
                return _cachedMonitors;
        }
        var list = new List<DisplayMonitorInfo>();
        try
        {
            for (uint i = 0; i < 16; i++)
            {
                var dd = new DISPLAY_DEVICE { cb = Marshal.SizeOf(typeof(DISPLAY_DEVICE)) };
                if (!EnumDisplayDevices(null, i, ref dd, 0)) break;
                if ((dd.StateFlags & DISPLAY_DEVICE_ATTACHED_TO_DESKTOP) == 0) continue;

                var dm = new DEVMODE { dmSize = (short)Marshal.SizeOf(typeof(DEVMODE)) };
                if (!EnumDisplaySettings(dd.DeviceName, ENUM_CURRENT_SETTINGS, ref dm)) continue;

                bool primary = (dd.StateFlags & DISPLAY_DEVICE_PRIMARY_DEVICE) != 0;
                int hz = dm.dmDisplayFrequency > 1 ? dm.dmDisplayFrequency : 60;
                list.Add(new DisplayMonitorInfo
                {
                    DeviceName = dd.DeviceName,
                    IsPrimary = primary,
                    Left = dm.dmPositionX,
                    Top = dm.dmPositionY,
                    Width = dm.dmPelsWidth,
                    Height = dm.dmPelsHeight,
                    RefreshHz = hz
                });
            }

            // Sort Primary first so "Monitor 1 (Principal)" is always index 1
            list.Sort((a, b) =>
            {
                if (a.IsPrimary != b.IsPrimary) return a.IsPrimary ? -1 : 1;
                return a.Left.CompareTo(b.Left);
            });

            for (int i = 0; i < list.Count; i++)
            {
                list[i].Index = i + 1;
                string tag = list[i].IsPrimary ? "Principal" : $"Secundário {i + 1}";
                list[i].FriendlyLabel = $"Monitor {i + 1} ({tag}) — {list[i].Width}×{list[i].Height} @ {list[i].RefreshHz} Hz";
            }
        }
        catch { }

        if (list.Count == 0)
        {
            list.Add(new DisplayMonitorInfo
            {
                Index = 1,
                DeviceName = @"\\.\DISPLAY1",
                FriendlyLabel = "Monitor Principal — 1920×1080 @ 60 Hz",
                IsPrimary = true,
                Left = 0,
                Top = 0,
                Width = 1920,
                Height = 1080,
                RefreshHz = 60
            });
        }
        lock (_monLock)
        {
            _cachedMonitors = list;
            _cachedMonitorsUtc = DateTime.UtcNow;
        }
        return list;
    }

    public static DisplayMonitorInfo GetPrimaryMonitor()
    {
        var all = GetAllMonitors();
        foreach (var m in all) if (m.IsPrimary) return m;
        return all[0];
    }

    public static DisplayMonitorInfo GetMonitorForWindow(IntPtr hwnd)
    {
        try
        {
            if (hwnd == IntPtr.Zero) hwnd = GetForegroundWindow();
            if (hwnd != IntPtr.Zero)
            {
                IntPtr hMon = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
                if (hMon != IntPtr.Zero)
                {
                    var mi = new MONITORINFOEX { cbSize = Marshal.SizeOf(typeof(MONITORINFOEX)) };
                    if (GetMonitorInfo(hMon, ref mi) && !string.IsNullOrEmpty(mi.szDevice))
                    {
                        var all = GetAllMonitors();
                        foreach (var m in all)
                        {
                            if (string.Equals(m.DeviceName, mi.szDevice, StringComparison.OrdinalIgnoreCase))
                                return m;
                        }
                        var dm = new DEVMODE { dmSize = (short)Marshal.SizeOf(typeof(DEVMODE)) };
                        int hz = 60;
                        if (EnumDisplaySettings(mi.szDevice, ENUM_CURRENT_SETTINGS, ref dm) && dm.dmDisplayFrequency > 1)
                            hz = dm.dmDisplayFrequency;

                        bool primary = (mi.dwFlags & 1) != 0;
                        return new DisplayMonitorInfo
                        {
                            DeviceName = mi.szDevice,
                            IsPrimary = primary,
                            Left = mi.rcMonitor.Left,
                            Top = mi.rcMonitor.Top,
                            Width = mi.rcMonitor.Width,
                            Height = mi.rcMonitor.Height,
                            RefreshHz = hz,
                            FriendlyLabel = $"{(primary ? "Monitor Principal" : mi.szDevice)} — {mi.rcMonitor.Width}×{mi.rcMonitor.Height} @ {hz} Hz"
                        };
                    }
                }
            }
        }
        catch { }
        return GetPrimaryMonitor();
    }

    public static DisplayMonitorInfo ResolveTargetMonitor(string targetSetting, IntPtr foregroundHwnd)
    {
        if (string.IsNullOrWhiteSpace(targetSetting) || string.Equals(targetSetting, "Auto", StringComparison.OrdinalIgnoreCase))
            return GetMonitorForWindow(foregroundHwnd);

        var all = GetAllMonitors();
        foreach (var m in all)
        {
            if (string.Equals(m.DeviceName, targetSetting, StringComparison.OrdinalIgnoreCase))
                return m;
        }
        return GetPrimaryMonitor();
    }
}
