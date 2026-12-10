using System;
using System.Diagnostics;
using System.Linq;
using System.Management;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32;

namespace SequoiaDock
{
    // =========================================================================
    // Native Windows CoreAudio COM Interop (Zero external dependencies)
    // =========================================================================
    [ComImport]
    [Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    internal class MMDeviceEnumeratorComObject { }

    [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IMMDeviceEnumerator
    {
        int EnumAudioEndpoints(int dataFlow, int dwStateMask, out IntPtr ppDevices);
        [PreserveSig]
        int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice ppEndpoint);
    }

    [Guid("D666063F-1587-4E43-81F1-B948E807363F")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IMMDevice
    {
        [PreserveSig]
        int Activate(ref Guid iid, int dwClsCtx, IntPtr pActivationParams, [MarshalAs(UnmanagedType.IUnknown)] out object ppInterface);
    }

    [Guid("5CDF2C82-841E-4546-9722-0CF74078229A")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioEndpointVolume
    {
        int RegisterControlChangeNotify(IntPtr pNotify);
        int UnregisterControlChangeNotify(IntPtr pNotify);
        int GetChannelCount(out int pnChannelCount);
        int SetMasterVolumeLevel(float fLevelDB, ref Guid pguidEventContext);
        int SetMasterVolumeLevelScalar(float fLevel, ref Guid pguidEventContext);
        int GetMasterVolumeLevel(out float pfLevelDB);
        [PreserveSig]
        int GetMasterVolumeLevelScalar(out float pfLevel);
        int SetChannelVolumeLevel(uint nChannel, float fLevelDB, ref Guid pguidEventContext);
        int SetChannelVolumeLevelScalar(uint nChannel, float fLevel, ref Guid pguidEventContext);
        int GetChannelVolumeLevel(uint nChannel, out float pfLevelDB);
        int GetChannelVolumeLevelScalar(uint nChannel, out float pfLevel);
        [PreserveSig]
        int SetMute([MarshalAs(UnmanagedType.Bool)] bool bMute, ref Guid pguidEventContext);
        [PreserveSig]
        int GetMute([MarshalAs(UnmanagedType.Bool)] out bool pbMute);
    }

    internal static class SystemHardwareController
    {
        private static int _cachedBrightness = 75;
        private static bool _brightnessSupported = true;
        private static readonly object _brightnessSync = new object();
        private static int _pendingBrightness = -1;
        private static bool _brightnessWorkerRunning = false;

        private static IAudioEndpointVolume TryGetAudioEndpoint()
        {
            try
            {
                IMMDeviceEnumerator enumerator = (IMMDeviceEnumerator)(new MMDeviceEnumeratorComObject());
                IMMDevice device;
                // eRender = 0, eMultimedia = 1
                if (enumerator.GetDefaultAudioEndpoint(0, 1, out device) == 0 && device != null)
                {
                    Guid iid = typeof(IAudioEndpointVolume).GUID;
                    object obj;
                    if (device.Activate(ref iid, 23 /* CLSCTX_ALL */, IntPtr.Zero, out obj) == 0 && obj != null)
                    {
                        return obj as IAudioEndpointVolume;
                    }
                }
            }
            catch { }
            return null;
        }

        public static int GetMasterVolumePercent(out bool isMuted)
        {
            isMuted = false;
            try
            {
                IAudioEndpointVolume ep = TryGetAudioEndpoint();
                if (ep != null)
                {
                    float level;
                    if (ep.GetMasterVolumeLevelScalar(out level) == 0)
                    {
                        ep.GetMute(out isMuted);
                        return (int)Math.Round(Math.Max(0f, Math.Min(1f, level)) * 100f);
                    }
                }
            }
            catch { }
            return 50;
        }

        public static void SetMasterVolumePercent(int percent)
        {
            float scalar = Math.Max(0f, Math.Min(100f, percent)) / 100f;
            try
            {
                IAudioEndpointVolume ep = TryGetAudioEndpoint();
                if (ep != null)
                {
                    Guid ctx = Guid.Empty;
                    ep.SetMasterVolumeLevelScalar(scalar, ref ctx);
                    if (percent > 0)
                    {
                        ep.SetMute(false, ref ctx);
                    }
                }
            }
            catch { }
        }

        public static bool ToggleMasterMute()
        {
            try
            {
                IAudioEndpointVolume ep = TryGetAudioEndpoint();
                if (ep != null)
                {
                    bool muted;
                    ep.GetMute(out muted);
                    Guid ctx = Guid.Empty;
                    ep.SetMute(!muted, ref ctx);
                    return !muted;
                }
            }
            catch { }
            return false;
        }

        public static int GetScreenBrightnessPercent(out bool supported)
        {
            if (!_brightnessSupported)
            {
                supported = false;
                return _cachedBrightness;
            }

            try
            {
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(@"root\WMI", "SELECT CurrentBrightness FROM WmiMonitorBrightness"))
                using (ManagementObjectCollection results = searcher.Get())
                {
                    foreach (ManagementObject mo in results)
                    {
                        object val = mo["CurrentBrightness"];
                        if (val != null)
                        {
                            _cachedBrightness = Convert.ToInt32(val);
                            supported = true;
                            return _cachedBrightness;
                        }
                    }
                }
            }
            catch
            {
                _brightnessSupported = false;
            }

            supported = false;
            return _cachedBrightness;
        }

        public static void SetScreenBrightnessPercent(int percent)
        {
            int clamped = Math.Max(5, Math.Min(100, percent));
            _cachedBrightness = clamped;
            if (!_brightnessSupported) return;

            // Coalesce rapid slider drags onto a single background worker so UI stays 144Hz smooth!
            lock (_brightnessSync)
            {
                _pendingBrightness = clamped;
                if (_brightnessWorkerRunning)
                    return;
                _brightnessWorkerRunning = true;
            }

            ThreadPool.QueueUserWorkItem(state =>
            {
                while (true)
                {
                    int target;
                    lock (_brightnessSync)
                    {
                        if (_pendingBrightness < 0)
                        {
                            _brightnessWorkerRunning = false;
                            return;
                        }
                        target = _pendingBrightness;
                        _pendingBrightness = -1;
                    }

                    try
                    {
                        using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(@"root\WMI", "SELECT * FROM WmiMonitorBrightnessMethods"))
                        using (ManagementObjectCollection results = searcher.Get())
                        {
                            foreach (ManagementObject mo in results)
                            {
                                mo.InvokeMethod("WmiSetBrightness", new object[] { (uint)1, (byte)target });
                                break;
                            }
                        }
                    }
                    catch
                    {
                        _brightnessSupported = false;
                        lock (_brightnessSync)
                        {
                            _pendingBrightness = -1;
                            _brightnessWorkerRunning = false;
                        }
                        return;
                    }
                }
            });
        }

        public static string GetActiveNetworkSummary(out bool connected)
        {
            connected = false;
            try
            {
                if (!NetworkInterface.GetIsNetworkAvailable())
                    return "Hors ligne";

                NetworkInterface active = NetworkInterface.GetAllNetworkInterfaces()
                    .Where(n => n.OperationalStatus == OperationalStatus.Up &&
                                n.NetworkInterfaceType != NetworkInterfaceType.Loopback &&
                                n.NetworkInterfaceType != NetworkInterfaceType.Tunnel)
                    .OrderByDescending(n => n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 ? 2 : 1)
                    .FirstOrDefault();

                if (active != null)
                {
                    connected = true;
                    if (active.NetworkInterfaceType == NetworkInterfaceType.Wireless80211)
                        return string.IsNullOrWhiteSpace(active.Name) ? "Wi-Fi actif" : active.Name;
                    return "Ethernet connecté";
                }
            }
            catch { }
            return "Connecté";
        }

        public static void SendMediaKey(ushort vkMedia)
        {
            try
            {
                NativeMethods.INPUT[] inputs = new NativeMethods.INPUT[2];
                inputs[0].type = NativeMethods.INPUT_KEYBOARD;
                inputs[0].U.ki.wVk = vkMedia;

                inputs[1].type = NativeMethods.INPUT_KEYBOARD;
                inputs[1].U.ki.wVk = vkMedia;
                inputs[1].U.ki.dwFlags = NativeMethods.KEYEVENTF_KEYUP;

                NativeMethods.SendInput(2, inputs, Marshal.SizeOf(typeof(NativeMethods.INPUT)));
            }
            catch { }
        }

        public static void TriggerScreenSnip()
        {
            try
            {
                NativeMethods.INPUT[] inputs = new NativeMethods.INPUT[6];
                inputs[0].type = NativeMethods.INPUT_KEYBOARD; inputs[0].U.ki.wVk = NativeMethods.VK_LWIN;
                inputs[1].type = NativeMethods.INPUT_KEYBOARD; inputs[1].U.ki.wVk = NativeMethods.VK_LSHIFT;
                inputs[2].type = NativeMethods.INPUT_KEYBOARD; inputs[2].U.ki.wVk = NativeMethods.VK_S;
                inputs[3].type = NativeMethods.INPUT_KEYBOARD; inputs[3].U.ki.wVk = NativeMethods.VK_S; inputs[3].U.ki.dwFlags = NativeMethods.KEYEVENTF_KEYUP;
                inputs[4].type = NativeMethods.INPUT_KEYBOARD; inputs[4].U.ki.wVk = NativeMethods.VK_LSHIFT; inputs[4].U.ki.dwFlags = NativeMethods.KEYEVENTF_KEYUP;
                inputs[5].type = NativeMethods.INPUT_KEYBOARD; inputs[5].U.ki.wVk = NativeMethods.VK_LWIN; inputs[5].U.ki.dwFlags = NativeMethods.KEYEVENTF_KEYUP;
                NativeMethods.SendInput(6, inputs, Marshal.SizeOf(typeof(NativeMethods.INPUT)));
            }
            catch { }
        }

        public static string DetectNowPlayingTitle()
        {
            try
            {
                WindowScanSnapshot snap = WindowTracker.ScanSystemState(false);
                string[] mediaApps = new[] { "Spotify", "Music.UI", "AppleMusic", "vlc", "wmplayer", "msedge", "chrome", "brave", "firefox" };
                foreach (string key in mediaApps)
                {
                    DiscoveredAppGroup grp;
                    if (snap.GroupsByKey.TryGetValue(key, out grp) && grp.Windows.Count > 0)
                    {
                        foreach (var w in grp.Windows)
                        {
                            if (string.IsNullOrWhiteSpace(w.Title)) continue;
                            // For browsers, check if playing YouTube / Spotify / Music / Deezer / SoundCloud / Twitch
                            if (key == "msedge" || key == "chrome" || key == "brave" || key == "firefox")
                            {
                                if (w.Title.IndexOf("YouTube", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                    w.Title.IndexOf("Spotify", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                    w.Title.IndexOf("Deezer", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                    w.Title.IndexOf("SoundCloud", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                    w.Title.IndexOf("Music", StringComparison.OrdinalIgnoreCase) >= 0)
                                {
                                    return CleanWindowMediaTitle(w.Title);
                                }
                            }
                            else
                            {
                                return CleanWindowMediaTitle(w.Title);
                            }
                        }
                    }
                }
            }
            catch { }
            return "Contrôle multimédia Windows";
        }

        private static string CleanWindowMediaTitle(string raw)
        {
            string s = raw;
            string[] suffixes = new[] { " - Google Chrome", " - Microsoft​ Edge", " - Microsoft Edge", " - Brave", " — Mozilla Firefox", " - YouTube" };
            foreach (string suf in suffixes)
            {
                int idx = s.IndexOf(suf, StringComparison.OrdinalIgnoreCase);
                if (idx > 0) s = s.Substring(0, idx);
            }
            return s.Trim();
        }

        // =====================================================================
        // Live Zero-Overhead CPU, RAM, Airplane & Windows 11 Theme Controls
        // =====================================================================
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private struct MEMORYSTATUSEX
        {
            public uint dwLength;
            public uint dwMemoryLoad;
            public ulong ullTotalPhys;
            public ulong ullAvailPhys;
            public ulong ullTotalPageFile;
            public ulong ullAvailPageFile;
            public ulong ullTotalVirtual;
            public ulong ullAvailVirtual;
            public ulong ullAvailExtendedVirtual;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct FILETIME
        {
            public uint dwLowDateTime;
            public uint dwHighDateTime;
            public ulong ToUInt64()
            {
                return ((ulong)dwHighDateTime << 32) | dwLowDateTime;
            }
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetSystemTimes(out FILETIME lpIdleTime, out FILETIME lpKernelTime, out FILETIME lpUserTime);

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr SendMessageTimeout(
            IntPtr hWnd,
            uint Msg,
            IntPtr wParam,
            string lParam,
            uint fuFlags,
            uint uTimeout,
            out IntPtr lpdwResult);

        private static ulong _prevIdle = 0;
        private static ulong _prevTotal = 0;
        private static int _lastCpuPct = 8;

        public static void GetCpuAndRamMetrics(out int cpuPercent, out int ramPercent, out double usedGb, out double totalGb)
        {
            cpuPercent = _lastCpuPct;
            ramPercent = 45;
            usedGb = 0.0;
            totalGb = 0.0;

            try
            {
                FILETIME idleFt, kernelFt, userFt;
                if (GetSystemTimes(out idleFt, out kernelFt, out userFt))
                {
                    ulong idle = idleFt.ToUInt64();
                    ulong total = kernelFt.ToUInt64() + userFt.ToUInt64();

                    if (_prevTotal != 0 && total > _prevTotal)
                    {
                        ulong totalDiff = total - _prevTotal;
                        ulong idleDiff = idle - _prevIdle;
                        double busy = 1.0 - ((double)idleDiff / totalDiff);
                        _lastCpuPct = Math.Max(1, Math.Min(100, (int)Math.Round(busy * 100.0)));
                    }

                    _prevIdle = idle;
                    _prevTotal = total;
                    cpuPercent = _lastCpuPct;
                }
            }
            catch { }

            try
            {
                MEMORYSTATUSEX mem = new MEMORYSTATUSEX();
                mem.dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));
                if (GlobalMemoryStatusEx(ref mem) && mem.ullTotalPhys > 0)
                {
                    ramPercent = (int)mem.dwMemoryLoad;
                    totalGb = mem.ullTotalPhys / (1024.0 * 1024.0 * 1024.0);
                    usedGb = (mem.ullTotalPhys - mem.ullAvailPhys) / (1024.0 * 1024.0 * 1024.0);
                }
            }
            catch { }
        }

        public static bool IsWindowsLightMode()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    if (key != null)
                    {
                        object val = key.GetValue("AppsUseLightTheme");
                        if (val != null)
                            return Convert.ToInt32(val) != 0;
                    }
                }
            }
            catch { }
            return false;
        }

        public static bool ToggleWindowsDarkLightTheme()
        {
            bool targetLight = !IsWindowsLightMode();
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", true))
                {
                    if (key != null)
                    {
                        int v = targetLight ? 1 : 0;
                        key.SetValue("AppsUseLightTheme", v, RegistryValueKind.DWord);
                        key.SetValue("SystemUsesLightTheme", v, RegistryValueKind.DWord);
                    }
                }

                // Broadcast theme change asynchronously so Control Center UI never stalls
                ThreadPool.QueueUserWorkItem(state =>
                {
                    try
                    {
                        IntPtr res;
                        SendMessageTimeout(new IntPtr(0xFFFF), 0x001A /* WM_SETTINGCHANGE */, IntPtr.Zero, "ImmersiveColorSet", 0x0002 /* SMTO_ABORTIFHUNG */, 450, out res);
                    }
                    catch { }
                });
            }
            catch { }
            return targetLight;
        }

        public static bool IsSequoiaStartupEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", false))
                {
                    if (key != null)
                    {
                        object val = key.GetValue("SequoiaDock");
                        return val != null && !string.IsNullOrWhiteSpace(val.ToString());
                    }
                }
            }
            catch { }
            return false;
        }

        public static void SetSequoiaStartupEnabled(bool enabled)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true))
                {
                    if (key == null) return;
                    if (enabled)
                    {
                        string exePath = Process.GetCurrentProcess().MainModule.FileName;
                        if (!string.IsNullOrEmpty(exePath))
                            key.SetValue("SequoiaDock", "\"" + exePath + "\"", RegistryValueKind.String);
                    }
                    else
                    {
                        key.DeleteValue("SequoiaDock", false);
                    }
                }
            }
            catch { }
        }

        public static bool IsAirplaneModeEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\RadioManagement\SystemRadioState"))
                {
                    if (key != null)
                    {
                        object def = key.GetValue("");
                        if (def != null)
                            return Convert.ToInt32(def) != 0;
                    }
                }
            }
            catch { }
            return false;
        }
    }
}
