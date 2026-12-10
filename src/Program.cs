using System;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using Microsoft.Win32;

[assembly: AssemblyTitle("SequoiaDock")]
[assembly: AssemblyDescription("macOS Sequoia & Sonoma Premium Glassmorphism Dock for Windows 11")]
[assembly: AssemblyCompany("SequoiaDock Native")]
[assembly: AssemblyProduct("SequoiaDock")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

namespace SequoiaDock
{
    internal static class Program
    {
        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [DllImport("shcore.dll")]
        private static extern int SetProcessDpiAwareness(int awareness);

        private static Mutex _singleInstanceMutex;

        [STAThread]
        public static int Main(string[] args)
        {
            // Support --restore CLI flag to unconditionally restore the native Windows taskbar
            if (args != null)
            {
                foreach (string a in args)
                {
                    if (string.Equals(a, "--restore", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(a, "/restore", StringComparison.OrdinalIgnoreCase))
                    {
                        TaskbarController.RestoreWindowsTaskbar();
                        return 0;
                    }
                }
            }

            // Enable Per-Monitor High-DPI crisp rendering before WPF initializes
            try { SetProcessDpiAwareness(2 /* PROCESS_PER_MONITOR_DPI_AWARE */); }
            catch { try { SetProcessDPIAware(); } catch { } }

            // Cleanly terminate any previous instance so relaunching always refreshes smoothly
            try
            {
                int myPid = Process.GetCurrentProcess().Id;
                foreach (Process existing in Process.GetProcessesByName("SequoiaDock"))
                {
                    if (existing.Id != myPid)
                    {
                        try
                        {
                            existing.Kill();
                            existing.WaitForExit(1500);
                        }
                        catch { }
                    }
                }
            }
            catch { }

            bool createdNew;
            _singleInstanceMutex = new Mutex(true, "Local\\SequoiaDock_Win11_Mutex_v1", out createdNew);
            if (!createdNew)
            {
                // Already running
                return 0;
            }

            // Safety nets: always restore Windows 11 native taskbar on crash, logoff, or exit
            AppDomain.CurrentDomain.UnhandledException += (s, e) =>
            {
                TaskbarController.RestoreWindowsTaskbar();
            };

            SystemEvents.SessionEnding += (s, e) =>
            {
                TaskbarController.RestoreWindowsTaskbar();
            };

            try
            {
                DockConfig config = DockConfig.Load();
                Application app = new Application
                {
                    ShutdownMode = ShutdownMode.OnMainWindowClose
                };

                app.Exit += (s, e) =>
                {
                    TaskbarController.RestoreWindowsTaskbar();
                };

                DockWindow dock = new DockWindow(config);
                app.Run(dock);
            }
            finally
            {
                TaskbarController.RestoreWindowsTaskbar();
                if (_singleInstanceMutex != null)
                {
                    try { _singleInstanceMutex.ReleaseMutex(); } catch { }
                    _singleInstanceMutex.Dispose();
                }
            }

            return 0;
        }
    }
}
