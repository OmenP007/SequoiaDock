using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace SequoiaDock
{
    public class DiscoveredAppGroup
    {
        public string ExecutableKey { get; set; }
        public string ExecutablePath { get; set; }
        public string DisplayName { get; set; }
        public IntPtr RepresentativeHwnd { get; set; }
        public bool HasForegroundWindow { get; set; }
        public List<RunningWindowInfo> Windows { get; set; }

        public DiscoveredAppGroup()
        {
            Windows = new List<RunningWindowInfo>();
        }
    }

    public class WindowScanSnapshot
    {
        public Dictionary<string, DiscoveredAppGroup> GroupsByKey { get; set; }
        public List<DiscoveredAppGroup> OrderedGroups { get; set; }
        public bool IsForegroundFullscreen { get; set; }
        public bool IsForegroundMaximized { get; set; }
        public bool RecycleBinHasItems { get; set; }
        public long RecycleBinItemCount { get; set; }

        public WindowScanSnapshot()
        {
            GroupsByKey = new Dictionary<string, DiscoveredAppGroup>(StringComparer.OrdinalIgnoreCase);
            OrderedGroups = new List<DiscoveredAppGroup>();
        }
    }

    internal static class WindowTracker
    {
        private static readonly uint _selfPid = (uint)Process.GetCurrentProcess().Id;
        private static readonly Dictionary<uint, string> _pidPathCache = new Dictionary<uint, string>();
        private static readonly Dictionary<string, string> _friendlyNameCache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private static int _scanCounter = 0;

        public static WindowScanSnapshot ScanSystemState()
        {
            return ScanSystemState(true);
        }

        public static WindowScanSnapshot ScanSystemState(bool includeRecycleBin)
        {
            _scanCounter++;
            if (_scanCounter % 60 == 0)
            {
                // Periodically prune dead PIDs so memory stays tiny
                _pidPathCache.Clear();
            }

            WindowScanSnapshot snapshot = new WindowScanSnapshot();
            IntPtr fgHwnd = NativeMethods.GetForegroundWindow();

            // Check foreground fullscreen / maximized state
            if (includeRecycleBin)
                EvaluateForegroundState(fgHwnd, snapshot);

            // Enumerate top-level user windows
            NativeMethods.EnumWindows((hWnd, lParam) =>
            {
                if (!NativeMethods.IsWindowVisible(hWnd))
                    return true;

                // Skip cloaked UWP / background shell windows
                int cloaked;
                if (NativeMethods.DwmGetWindowAttribute(hWnd, NativeMethods.DWMWA_CLOAKED, out cloaked, sizeof(int)) == 0 && cloaked != 0)
                    return true;

                long exStyle = NativeMethods.GetWindowLongPtr(hWnd, NativeMethods.GWL_EXSTYLE);
                bool isAppWindow = (exStyle & NativeMethods.WS_EX_APPWINDOW) != 0;
                bool isToolWindow = (exStyle & NativeMethods.WS_EX_TOOLWINDOW) != 0;
                IntPtr owner = NativeMethods.GetWindow(hWnd, NativeMethods.GW_OWNER);

                if (!isAppWindow && (isToolWindow || owner != IntPtr.Zero))
                    return true;

                int titleLen = NativeMethods.GetWindowTextLength(hWnd);
                if (titleLen <= 0)
                    return true;

                string className = ReadClassName(hWnd);
                if (IsExcludedShellClass(className))
                    return true;

                uint pid;
                NativeMethods.GetWindowThreadProcessId(hWnd, out pid);
                if (pid == 0 || pid == _selfPid)
                    return true;

                string title = ReadWindowTitle(hWnd, titleLen);
                if (string.IsNullOrWhiteSpace(title) || title == "Program Manager" || title == "Windows Input Experience")
                    return true;

                string exePath = ResolveProcessImagePath(pid);

                // Resolve UWP apps hosted inside ApplicationFrameHost.exe
                if (!string.IsNullOrEmpty(exePath) &&
                    exePath.EndsWith("ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase))
                {
                    uint childPid = FindUwpChildProcessId(hWnd, pid);
                    if (childPid != 0 && childPid != pid)
                    {
                        string childExe = ResolveProcessImagePath(childPid);
                        if (!string.IsNullOrEmpty(childExe))
                            exePath = childExe;
                    }
                    else
                    {
                        // Phantom empty ApplicationFrameHost frame without active CoreWindow
                        return true;
                    }
                }

                string exeKey;
                if (!string.IsNullOrEmpty(exePath))
                    exeKey = Path.GetFileNameWithoutExtension(exePath);
                else
                    exeKey = "pid_" + pid;

                // Filter background system hosts that have no user taskbar presence
                if (string.Equals(exeKey, "TextInputHost", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(exeKey, "SearchHost", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(exeKey, "StartMenuExperienceHost", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(exeKey, "ShellExperienceHost", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(exeKey, "LockApp", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }

                // Special handling for File Explorer windows (distinguish folder windows from desktop shell)
                if (string.Equals(exeKey, "explorer", StringComparison.OrdinalIgnoreCase))
                {
                    if (!string.Equals(className, "CabinetWClass", StringComparison.OrdinalIgnoreCase) &&
                        !string.Equals(className, "ExploreWClass", StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }

                DiscoveredAppGroup grp;
                if (!snapshot.GroupsByKey.TryGetValue(exeKey, out grp))
                {
                    grp = new DiscoveredAppGroup
                    {
                        ExecutableKey = exeKey,
                        ExecutablePath = exePath,
                        DisplayName = GetFriendlyApplicationName(exePath, exeKey, title),
                        RepresentativeHwnd = hWnd
                    };
                    snapshot.GroupsByKey[exeKey] = grp;
                    snapshot.OrderedGroups.Add(grp);
                }

                bool isFg = (hWnd == fgHwnd);
                if (isFg) grp.HasForegroundWindow = true;

                grp.Windows.Add(new RunningWindowInfo
                {
                    Handle = hWnd,
                    Title = title,
                    IsMinimized = NativeMethods.IsIconic(hWnd),
                    IsForeground = isFg
                });

                return true;
            }, IntPtr.Zero);

            // Check Recycle Bin state cheaply (only on full Dock poll, skip for lightweight media queries)
            if (includeRecycleBin)
            {
                try
                {
                    NativeMethods.SHQUERYRBINFO rb = new NativeMethods.SHQUERYRBINFO();
                    rb.cbSize = Marshal.SizeOf(typeof(NativeMethods.SHQUERYRBINFO));
                    if (NativeMethods.SHQueryRecycleBin(null, ref rb) == 0)
                    {
                        snapshot.RecycleBinItemCount = rb.i64NumItems;
                        snapshot.RecycleBinHasItems = rb.i64NumItems > 0;
                    }
                }
                catch { }
            }

            return snapshot;
        }

        private static void EvaluateForegroundState(IntPtr fgHwnd, WindowScanSnapshot snapshot)
        {
            if (fgHwnd == IntPtr.Zero || !NativeMethods.IsWindowVisible(fgHwnd))
                return;

            uint fgPid;
            NativeMethods.GetWindowThreadProcessId(fgHwnd, out fgPid);
            if (fgPid == _selfPid)
                return;

            string cls = ReadClassName(fgHwnd);
            if (IsExcludedShellClass(cls) || cls == "Progman" || cls == "WorkerW")
                return;

            if (NativeMethods.IsZoomed(fgHwnd))
                snapshot.IsForegroundMaximized = true;

            NativeMethods.RECT winRect;
            if (!NativeMethods.GetWindowRect(fgHwnd, out winRect))
                return;

            IntPtr hMon = NativeMethods.MonitorFromWindow(fgHwnd, 2 /* MONITOR_DEFAULTTONEAREST */);
            if (hMon == IntPtr.Zero) return;

            NativeMethods.MONITORINFO mi = new NativeMethods.MONITORINFO();
            mi.cbSize = Marshal.SizeOf(typeof(NativeMethods.MONITORINFO));
            if (NativeMethods.GetMonitorInfo(hMon, ref mi))
            {
                // Only hide the primary-monitor Dock when the fullscreen/maximized window is on the primary monitor!
                bool isPrimaryMonitor = (mi.dwFlags & 1) != 0;
                if (!isPrimaryMonitor)
                {
                    snapshot.IsForegroundMaximized = false;
                    return;
                }

                if (winRect.Left <= mi.rcMonitor.Left &&
                    winRect.Top <= mi.rcMonitor.Top &&
                    winRect.Right >= mi.rcMonitor.Right &&
                    winRect.Bottom >= mi.rcMonitor.Bottom)
                {
                    snapshot.IsForegroundFullscreen = true;
                }
            }
        }

        private static uint FindUwpChildProcessId(IntPtr frameHwnd, uint hostPid)
        {
            uint foundPid = 0;
            NativeMethods.EnumChildWindows(frameHwnd, (child, lParam) =>
            {
                uint cPid;
                NativeMethods.GetWindowThreadProcessId(child, out cPid);
                if (cPid != 0 && cPid != hostPid)
                {
                    foundPid = cPid;
                    return false;
                }
                return true;
            }, IntPtr.Zero);
            return foundPid;
        }

        private static string ResolveProcessImagePath(uint pid)
        {
            string cached;
            if (_pidPathCache.TryGetValue(pid, out cached))
                return cached;

            string result = null;
            const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
            IntPtr hProc = NativeMethods.OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
            if (hProc != IntPtr.Zero)
            {
                try
                {
                    StringBuilder sb = new StringBuilder(1024);
                    int size = sb.Capacity;
                    if (NativeMethods.QueryFullProcessImageName(hProc, 0, sb, ref size))
                        result = sb.ToString();
                }
                finally
                {
                    NativeMethods.CloseHandle(hProc);
                }
            }

            _pidPathCache[pid] = result;
            return result;
        }

        private static string GetFriendlyApplicationName(string exePath, string exeKey, string windowTitle)
        {
            if (!string.IsNullOrEmpty(exePath))
            {
                string cached;
                if (_friendlyNameCache.TryGetValue(exePath, out cached))
                    return cached;

                try
                {
                    if (File.Exists(exePath))
                    {
                        FileVersionInfo fvi = FileVersionInfo.GetVersionInfo(exePath);
                        string desc = fvi.FileDescription;
                        if (!string.IsNullOrWhiteSpace(desc) &&
                            desc.IndexOf(".exe", StringComparison.OrdinalIgnoreCase) < 0 &&
                            desc.Length <= 38)
                        {
                            _friendlyNameCache[exePath] = desc.Trim();
                            return _friendlyNameCache[exePath];
                        }
                        if (!string.IsNullOrWhiteSpace(fvi.ProductName) && fvi.ProductName.Length <= 38)
                        {
                            _friendlyNameCache[exePath] = fvi.ProductName.Trim();
                            return _friendlyNameCache[exePath];
                        }
                    }
                }
                catch { }
            }

            if (!string.IsNullOrWhiteSpace(windowTitle))
            {
                int dash = windowTitle.LastIndexOf(" - ", StringComparison.Ordinal);
                if (dash > 0 && dash + 3 < windowTitle.Length)
                    return windowTitle.Substring(dash + 3).Trim();
                if (windowTitle.Length <= 32)
                    return windowTitle;
            }

            return exeKey;
        }

        private static string ReadWindowTitle(IntPtr hWnd, int len)
        {
            StringBuilder sb = new StringBuilder(len + 2);
            NativeMethods.GetWindowText(hWnd, sb, sb.Capacity);
            return sb.ToString();
        }

        private static string ReadClassName(IntPtr hWnd)
        {
            StringBuilder sb = new StringBuilder(128);
            NativeMethods.GetClassName(hWnd, sb, sb.Capacity);
            return sb.ToString();
        }

        private static bool IsExcludedShellClass(string cls)
        {
            if (string.IsNullOrEmpty(cls)) return true;
            return cls == "Progman" ||
                   cls == "WorkerW" ||
                   cls == "Shell_TrayWnd" ||
                   cls == "Shell_SecondaryTrayWnd" ||
                   cls == "Windows.UI.Core.CoreWindow" ||
                   cls == "XamlExplorerHostIslandWindow" ||
                   cls == "TopLevelWindowForOverflowXamlIsland";
        }

        public static void ActivateOrRestoreWindow(IntPtr hwnd)
        {
            try
            {
                if (!NativeMethods.IsWindow(hwnd)) return;

                if (NativeMethods.IsIconic(hwnd))
                    NativeMethods.ShowWindow(hwnd, NativeMethods.SW_RESTORE);

                IntPtr fg = NativeMethods.GetForegroundWindow();
                uint fgPid;
                uint fgThread = NativeMethods.GetWindowThreadProcessId(fg, out fgPid);
                uint curThread = NativeMethods.GetCurrentThreadId();

                if (fgThread != curThread && fgThread != 0)
                {
                    NativeMethods.AttachThreadInput(curThread, fgThread, true);
                    NativeMethods.BringWindowToTop(hwnd);
                    NativeMethods.SetForegroundWindow(hwnd);
                    NativeMethods.AttachThreadInput(curThread, fgThread, false);
                }
                else
                {
                    NativeMethods.SetForegroundWindow(hwnd);
                }

                NativeMethods.SwitchToThisWindow(hwnd, true);
            }
            catch { }
        }
    }
}
