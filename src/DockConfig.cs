using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Xml.Serialization;

namespace SequoiaDock
{
    public enum DockThemeMode
    {
        SequoiaDark = 0,
        SonomaLight = 1,
        CrystalFrost = 2,
        AppleLiquidGlass = 3
    }

    public enum TaskbarIntegrationMode
    {
        ReplaceWindowsTaskbar = 0,
        AutoHideWindowsTaskbar = 1,
        KeepWindowsTaskbar = 2
    }

    public enum DockVisibilityMode
    {
        AlwaysVisibleExceptFullscreen = 0,
        DodgeMaximizedWindows = 1,
        AlwaysAutoHide = 2
    }

    [Serializable]
    public class PinnedEntry
    {
        public string Name { get; set; }
        public string LaunchPath { get; set; }
        public string Arguments { get; set; }
        public string ExecutableMatch { get; set; }
    }

    [Serializable]
    public class DockConfig
    {
        public int SchemaVersion { get; set; }
        public int IconSize { get; set; }
        public double MagnificationPeak { get; set; }
        public bool EnableMagnification { get; set; }
        public bool EnableLaunchBounce { get; set; }
        public bool EnableWindowPreviews { get; set; }
        public bool UseNativeDwmAcrylic { get; set; }
        public bool HarmonizeIconsInSquircle { get; set; }
        public bool ShowDownloadsFolder { get; set; }
        public bool ShowControlCenterIcon { get; set; }
        public bool ShowRecycleBin { get; set; }
        public DockThemeMode Theme { get; set; }
        public TaskbarIntegrationMode TaskbarMode { get; set; }
        public DockVisibilityMode VisibilityMode { get; set; }
        public int BottomFloatingMargin { get; set; }
        public int AutoHideRevealDelayMs { get; set; }
        public bool FolderStackListView { get; set; }
        public List<PinnedEntry> PinnedApps { get; set; }

        // Customizable Liquid Glass Control Center Preferences
        public int CcAccentIndex { get; set; }
        public int CcGlassDensity { get; set; } // 0 = Liquid Crystal, 1 = Deep Smoke, 2 = Frosted Light
        public bool CcShowConnectivity { get; set; }
        public bool CcShowMedia { get; set; }
        public bool CcShowSliders { get; set; }
        public bool CcShowSystemMonitor { get; set; }
        public bool CcShowQuickActions { get; set; }
        public List<string> CcQuickActionIds { get; set; }

        public DockConfig()
        {
            SchemaVersion = 4;
            IconSize = 44;
            MagnificationPeak = 1.56;
            EnableMagnification = true;
            EnableLaunchBounce = true;
            EnableWindowPreviews = true;
            UseNativeDwmAcrylic = false;
            HarmonizeIconsInSquircle = false;
            ShowDownloadsFolder = true;
            ShowControlCenterIcon = true;
            ShowRecycleBin = true;
            Theme = DockThemeMode.AppleLiquidGlass;
            TaskbarMode = TaskbarIntegrationMode.ReplaceWindowsTaskbar;
            VisibilityMode = DockVisibilityMode.AlwaysVisibleExceptFullscreen;
            BottomFloatingMargin = 10;
            AutoHideRevealDelayMs = 120;
            FolderStackListView = false;
            PinnedApps = new List<PinnedEntry>();

            CcAccentIndex = 0; // Cupertino Azure / Cyan
            CcGlassDensity = 0;
            CcShowConnectivity = true;
            CcShowMedia = true;
            CcShowSliders = true;
            CcShowSystemMonitor = true;
            CcShowQuickActions = true;
            // IMPORTANT: Keep empty in parameterless constructor so XmlSerializer never appends onto default items!
            CcQuickActionIds = new List<string>();
        }

        public static List<string> GetDefaultCcQuickActions()
        {
            // Curated, zero-redundancy 4x2 grid (Row 1: Affichage & Ambiance, Row 2: Productivité & Session)
            return new List<string>
            {
                "win_theme",
                "nightlight",
                "focus",
                "cast",
                "snip",
                "desktops",
                "taskmgr",
                "lock"
            };
        }

        public static string GetConfigPath()
        {
            string baseDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "SequoiaDock");
            try
            {
                if (!Directory.Exists(baseDir))
                    Directory.CreateDirectory(baseDir);
                return Path.Combine(baseDir, "config.xml");
            }
            catch
            {
                string fallback = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config.xml");
                return fallback;
            }
        }

        public static DockConfig Load()
        {
            string path = GetConfigPath();
            if (File.Exists(path))
            {
                DockConfig loaded = null;
                try
                {
                    XmlSerializer xs = new XmlSerializer(typeof(DockConfig));
                    using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                    {
                        loaded = (DockConfig)xs.Deserialize(fs);
                    }
                }
                catch
                {
                    loaded = null;
                }

                // Perform migrations & save AFTER the read FileStream is completely closed!
                if (loaded != null)
                {
                    bool needsSave = false;
                    if (loaded.SchemaVersion < 2)
                    {
                        loaded.Theme = DockThemeMode.AppleLiquidGlass;
                        loaded.HarmonizeIconsInSquircle = false;
                        loaded.EnableWindowPreviews = true;
                        needsSave = true;
                    }
                    if (loaded.SchemaVersion < 3)
                    {
                        loaded.CcShowConnectivity = true;
                        loaded.CcShowMedia = true;
                        loaded.CcShowSliders = true;
                        loaded.CcShowSystemMonitor = true;
                        loaded.CcShowQuickActions = true;
                        needsSave = true;
                    }
                    if (loaded.SchemaVersion < 4)
                    {
                        loaded.SchemaVersion = 4;
                        loaded.AutoHideRevealDelayMs = 120;
                        // Reset cleanly to the curated, zero-redundancy 8-tile Control Center grid
                        loaded.CcQuickActionIds = GetDefaultCcQuickActions();
                        needsSave = true;
                    }

                    int beforeCount = loaded.CcQuickActionIds != null ? loaded.CcQuickActionIds.Count : 0;
                    loaded.ClampValues();
                    if (loaded.CcQuickActionIds.Count != beforeCount)
                        needsSave = true;

                    if (needsSave)
                        loaded.Save();

                    return loaded;
                }
            }

            DockConfig fresh = new DockConfig();
            fresh.CcQuickActionIds = GetDefaultCcQuickActions();
            fresh.SeedDefaultPinnedApps();
            fresh.Save();
            return fresh;
        }

        public void ClampValues()
        {
            if (IconSize < 22) IconSize = 22;
            if (IconSize > 68) IconSize = 68;
            if (MagnificationPeak < 1.0) MagnificationPeak = 1.0;
            if (MagnificationPeak > 2.1) MagnificationPeak = 2.1;
            if (BottomFloatingMargin < 4) BottomFloatingMargin = 4;
            if (BottomFloatingMargin > 32) BottomFloatingMargin = 32;
            if (AutoHideRevealDelayMs < 0) AutoHideRevealDelayMs = 0;
            if (AutoHideRevealDelayMs > 500) AutoHideRevealDelayMs = 500;
            if (CcAccentIndex < 0 || CcAccentIndex > 5) CcAccentIndex = 0;
            if (CcGlassDensity < 0 || CcGlassDensity > 2) CcGlassDensity = 0;
            if (PinnedApps == null) PinnedApps = new List<PinnedEntry>();

            // Deduplicate Quick Action tile IDs cleanly so duplicates can NEVER reappear
            if (CcQuickActionIds == null)
            {
                CcQuickActionIds = new List<string>();
            }
            else
            {
                List<string> dedup = new List<string>();
                HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (string id in CcQuickActionIds)
                {
                    if (!string.IsNullOrWhiteSpace(id) && seen.Add(id))
                        dedup.Add(id);
                }
                CcQuickActionIds = dedup;
            }
        }

        public void Save()
        {
            try
            {
                ClampValues();
                string path = GetConfigPath();
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    Directory.CreateDirectory(dir);

                XmlSerializer xs = new XmlSerializer(typeof(DockConfig));
                using (FileStream fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    xs.Serialize(fs, this);
                }
            }
            catch
            {
                // Ignore save errors if read-only environment
            }
        }

        public void SeedDefaultPinnedApps()
        {
            PinnedApps.Clear();
            HashSet<string> addedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            // 1. Import actual user pinned Windows Taskbar shortcuts
            try
            {
                string pinnedFolder = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    @"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar");

                if (Directory.Exists(pinnedFolder))
                {
                    string[] lnks = Directory.GetFiles(pinnedFolder, "*.lnk");
                    foreach (string lnk in lnks)
                    {
                        string title = Path.GetFileNameWithoutExtension(lnk);
                        if (string.IsNullOrWhiteSpace(title)) continue;

                        // Skip File Explorer shortcut since Finder/Explorer has a dedicated first-class Dock icon
                        if (title.IndexOf("Explorer", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            title.IndexOf("Explorateur", StringComparison.OrdinalIgnoreCase) >= 0)
                            continue;

                        string targetExe = ShortcutResolver.ResolveTargetExecutable(lnk);
                        string matchKey = !string.IsNullOrEmpty(targetExe)
                            ? Path.GetFileNameWithoutExtension(targetExe)
                            : title;

                        if (addedKeys.Add(matchKey))
                        {
                            PinnedApps.Add(new PinnedEntry
                            {
                                Name = title,
                                LaunchPath = lnk,
                                Arguments = "",
                                ExecutableMatch = matchKey
                            });
                        }
                    }
                }
            }
            catch { }

            // 2. Supplement with popular installed applications if few pinned shortcuts were found
            if (PinnedApps.Count < 4)
            {
                TryAddCandidateApp(addedKeys, "Microsoft Edge", @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe", "msedge");
                TryAddCandidateApp(addedKeys, "Google Chrome", @"C:\Program Files\Google\Chrome\Application\chrome.exe", "chrome");
                TryAddCandidateApp(addedKeys, "Brave", @"C:\Program Files\BraveSoftware\Brave-Browser\Application\brave.exe", "brave");
                TryAddCandidateApp(addedKeys, "Firefox", @"C:\Program Files\Mozilla Firefox\firefox.exe", "firefox");

                string localPrograms = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "Programs");

                TryAddCandidateApp(addedKeys, "Antigravity", Path.Combine(localPrograms, @"Antigravity\Antigravity.exe"), "Antigravity");
                TryAddCandidateApp(addedKeys, "Visual Studio Code", Path.Combine(localPrograms, @"Microsoft VS Code\Code.exe"), "Code");
                TryAddCandidateApp(addedKeys, "Cursor", Path.Combine(localPrograms, @"cursor\Cursor.exe"), "Cursor");

                string winAppsWt = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    @"Microsoft\WindowsApps\wt.exe");
                if (File.Exists(winAppsWt))
                {
                    TryAddCandidateApp(addedKeys, "Terminal", winAppsWt, "WindowsTerminal");
                }
                else
                {
                    TryAddCandidateApp(addedKeys, "PowerShell", @"C:\Windows\System32\WindowsPowerShell\v1.0\powershell.exe", "powershell");
                }

                string spotifyExe = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    @"Spotify\Spotify.exe");
                TryAddCandidateApp(addedKeys, "Spotify", spotifyExe, "Spotify");

                TryAddCandidateApp(addedKeys, "Bloc-notes", @"C:\Windows\notepad.exe", "notepad");
                TryAddCandidateApp(addedKeys, "Calculatrice", @"C:\Windows\System32\calc.exe", "CalculatorApp");
            }
        }

        private void TryAddCandidateApp(HashSet<string> addedKeys, string displayName, string fullPath, string exeMatch)
        {
            if (PinnedApps.Count >= 9) return;
            try
            {
                if (File.Exists(fullPath) && addedKeys.Add(exeMatch))
                {
                    PinnedApps.Add(new PinnedEntry
                    {
                        Name = displayName,
                        LaunchPath = fullPath,
                        Arguments = "",
                        ExecutableMatch = exeMatch
                    });
                }
            }
            catch { }
        }
    }

    internal static class ShortcutResolver
    {
        public static string ResolveTargetExecutable(string lnkPath)
        {
            try
            {
                if (string.IsNullOrEmpty(lnkPath) || !File.Exists(lnkPath))
                    return null;

                if (!lnkPath.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
                    return lnkPath;

                NativeMethods.ShellLinkCoClass linkObj = new NativeMethods.ShellLinkCoClass();
                NativeMethods.IShellLinkW shellLink = (NativeMethods.IShellLinkW)linkObj;
                NativeMethods.IPersistFile persistFile = (NativeMethods.IPersistFile)linkObj;
                persistFile.Load(lnkPath, 0);

                StringBuilder sb = new StringBuilder(520);
                shellLink.GetPath(sb, sb.Capacity, IntPtr.Zero, 0);
                string resolved = sb.ToString();
                if (!string.IsNullOrWhiteSpace(resolved) && File.Exists(resolved))
                    return resolved;
            }
            catch { }
            return null;
        }
    }
}
