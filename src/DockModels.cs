using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace SequoiaDock
{
    public enum DockItemKind
    {
        LaunchpadStart,
        FinderExplorer,
        AppItem,
        Separator,
        ControlCenter,
        DownloadsFolder,
        TrashBin
    }

    public class RunningWindowInfo
    {
        public IntPtr Handle { get; set; }
        public string Title { get; set; }
        public bool IsMinimized { get; set; }
        public bool IsForeground { get; set; }
    }

    public class DockItem
    {
        public string Id { get; set; }
        public DockItemKind Kind { get; set; }
        public string DisplayName { get; set; }
        public string LaunchPath { get; set; }
        public string Arguments { get; set; }
        public string ExecutableKey { get; set; }

        public bool IsPinned { get; set; }
        public bool IsRunning { get; set; }
        public bool IsForegroundApp { get; set; }
        public bool IsClosing { get; set; }

        public ImageSource IconSource { get; set; }
        public List<RunningWindowInfo> Windows { get; set; }
        public int LastCycledWindowIndex { get; set; }

        // Physics & layout state (60-144Hz smooth interpolation)
        public double RestOffsetFromCenter { get; set; }
        public double CurrentScale { get; set; }
        public double TargetScale { get; set; }
        public double OpenProgress { get; set; }
        public double DotProgress { get; set; }
        public double ActiveGlowProgress { get; set; }

        // Parabolic macOS launch bounce state
        public bool IsBouncing { get; set; }
        public double BounceTime { get; set; }
        public double CurrentBounceOffsetY { get; set; }

        // Computed frame coordinates inside Dock canvas
        public double FrameCenterX { get; set; }
        public double FrameIconTopY { get; set; }
        public double FrameIconSize { get; set; }

        // Bound visual elements for zero-allocation per-frame updates
        public Canvas SlotVisual { get; set; }
        public Image IconImage { get; set; }
        public Border SeparatorLine { get; set; }
        public Border RunningDot { get; set; }

        public DockItem()
        {
            Windows = new List<RunningWindowInfo>();
            CurrentScale = 1.0;
            TargetScale = 1.0;
            OpenProgress = 1.0;
            DotProgress = 0.0;
            ActiveGlowProgress = 0.0;
        }

        public void TriggerLaunchBounce()
        {
            IsBouncing = true;
            BounceTime = 0.0;
        }
    }
}
