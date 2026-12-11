<div align="center">

![SequoiaDock — Native Liquid Glass Dock for Windows 11](assets/social-preview.jpg)

# SequoiaDock

**A native, ultra-lightweight macOS Liquid Glass Dock & Control Center for Windows 11 — ~215 KB, zero external dependencies.**

[![Release](https://img.shields.io/github/v/release/OmenP007/SequoiaDock?style=flat-square&color=0A84FF)](https://github.com/OmenP007/SequoiaDock/releases/latest)
[![Binary Size](https://img.shields.io/badge/binary-~215_KB-34D399?style=flat-square)](https://github.com/OmenP007/SequoiaDock/releases/latest)
[![Platform](https://img.shields.io/badge/Windows_11-x64-0078D4?style=flat-square&logo=windows11&logoColor=white)](https://github.com/OmenP007/SequoiaDock)
[![Dependencies](https://img.shields.io/badge/dependencies-0-A855F7?style=flat-square)](build.ps1)
[![License](https://img.shields.io/github/license/OmenP007/SequoiaDock?style=flat-square&color=64748B)](LICENSE)

**English** · [**Français**](README.fr.md) · [**Download v1.0.0**](https://github.com/OmenP007/SequoiaDock/releases/latest)

</div>

---

SequoiaDock replaces the traditional Windows 11 taskbar with a floating **Apple Liquid Glass / macOS Sequoia Dock** while keeping your **native Windows 11 app icons**, full Win32/DWM window integration, and a dynamic **macOS metallic mesh Trash** icon.

<div align="center">

### Live Preview

![SequoiaDock Live Demo — Liquid Glass Magnification, DWM 60fps Previews & Control Center](assets/demo.gif)

</div>

Built purely with **C#, WPF, Win32, DWM, and CoreAudio COM** — it compiles in ~1 second using Windows 11's stock `.NET Framework 4.8` compiler (`csc.exe`) with **zero NuGet packages and zero SDK downloads**.

## Why SequoiaDock?

| Feature | **SequoiaDock** | Typical Third-Party Docks |
| :--- | :---: | :---: |
| **Free & Open-Source (MIT)** | ✅ | ❌ / Freemium |
| **Executable Size** | **~215 KB** | 40–180 MB |
| **External Dependencies / Installer** | **0 (single portable `.exe`)** | Heavy installer / background services |
| **Apple Liquid Glass (refraction + cursor caustic)** | ✅ | ❌ |
| **Live 60fps Hardware Window Previews (DWM)** | ✅ | Limited / static snapshots |
| **Built-in Control Center (Audio, Brightness, CPU/RAM)** | ✅ | ❌ |
| **Guaranteed Taskbar Restore (`--restore`, crash/logoff hooks)** | ✅ | Inconsistent |

---

## Highlights

### Liquid Glass Optics & 60–144 Hz Physics
- **4 Optical Materials**: *Apple Liquid Glass* (convex desktop wallpaper refraction + dynamic cursor specular highlight), *Sequoia Dark*, *Sonoma Light*, and *Crystal Frost*, plus optional native **Windows 11 DWM Acrylic**.
- **Ultra-Compact to Spacious Sizing**: Scale the Dock smoothly from **`22 px`** up to **`68 px`** — padding, icon spacing, dividers, hitboxes, and activity dots rescale proportionally.
- **Zero-Jitter macOS Physics**: Cosine magnification wave on hover, damped parabolic launch bounce, and 100% click-through empty space around the pill.
- **Smart Activity Indicators**: Bright pill under the foreground app, crisp dot under open apps, and a subtle amber dot when all windows of an app are minimized.

### Real Windows 11 Window Management
- **Live 60fps DWM Window Previews**: Hardware-composited thumbnails (`DwmRegisterThumbnail`) on hover — click to restore/focus, middle-click or `✕` to close.
- **Smart Drag & Drop**:
  - **Drop files onto an app icon** to open them directly with that app.
  - **Drop files onto the macOS Trash** to safely move them to the Windows Recycle Bin (undoable).
  - **Drop `.exe`, `.lnk`, or folders** onto the Dock to pin them; drag pinned icons horizontally to reorder or upward to unpin.
- **Folder Stacks (Grid & List Views)**: Open *Downloads* and pinned folders in a Liquid Glass overlay with an instant **Grid / List** toggle, HD shell thumbnails, file size, and modified date.
- **Full Context Menus**: Switch individual open windows, open new windows, *Show All Windows*, *Minimize All*, *Keep/Remove from Dock*, *Launch at Windows Startup*, and *Quit*.

### Structured Liquid Glass Control Center
- **Header**: Live clock, date, graphical battery gauge, and an in-place **Edit** customization studio (6 Liquid Glass accent palettes, 3 glass densities, module toggles, and custom tile ordering).
- **Network & Media**: Wi-Fi, Bluetooth, Airplane Mode, Mobile Hotspot + live media transport (`⏮` `⏯` `⏭`).
- **Display & Audio**: Full-bleed Apple capsule sliders for **Screen Brightness** (async coalesced WMI) and **Master Volume** (native CoreAudio COM + click speaker to mute, or scroll wheel directly over the Dock).
- **Quick System Actions (4×2 Grid)**: 1-click Windows 11 Dark/Light Theme toggle, Night Light, Focus Assist, Wireless Cast (`Win+K`), Screen Snip (`Win+Shift+S`), Virtual Desktops (`Win+Tab`), Task Manager, Lock PC, and more.
- **Live System Telemetry**: Compact real-time CPU % and RAM usage bars.

---

## Keyboard & Mouse Shortcuts

| Action | Shortcut |
| :--- | :--- |
| Toggle Dock Auto-Hide (macOS `Cmd+Opt+D` style) | `Win + Alt + D` |
| Instantly show / hide the native Windows 11 taskbar | `Win + Alt + T` |
| Launch a new window / instance of any app | `Middle-click` on app icon |
| Adjust Windows Master Volume (+ Liquid Glass OSD) | `Mouse Wheel` on Control Center / utility side |
| Toggle Master Mute | `Middle-click` on Control Center icon |

---

## Quick Start (Windows 11 x64)

### Option 1 — Portable Download (Recommended)
1. Download **`SequoiaDock.exe`** from [**GitHub Releases**](https://github.com/OmenP007/SequoiaDock/releases/latest).
2. Double-click `SequoiaDock.exe`.

### Option 2 — Build from Source (Zero SDK Needed — or Standard `.csproj`)
Compiles directly with Windows 11's built-in `.NET Framework 4.8` C# compiler (`csc.exe`) with zero SDKs installed:

```powershell
git clone https://github.com/OmenP007/SequoiaDock.git
cd SequoiaDock
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

Prefer Visual Studio, Rider, or `dotnet build`? Open **`SequoiaDock.csproj`** (`net48`) directly for full IDE IntelliSense and debugging support.

### Restoring the Native Windows 11 Taskbar
SequoiaDock automatically restores your Windows 11 taskbar on exit, logoff, or crash. You can also restore it anytime via:
- Right-click Dock → **Quit SequoiaDock (Restore Windows)**, or
- Double-click `Quitter et Restaurer Barre Windows.cmd`, or
- CLI flag:
  ```powershell
  .\SequoiaDock.exe --restore
  ```

---

## Project Structure

```text
SequoiaDock/
├── build.ps1                                 # HD .ico generator + zero-SDK x64 .NET 4.8 build
├── Lancer SequoiaDock.cmd                    # Quick launcher
├── Quitter et Restaurer Barre Windows.cmd    # Clean stop + taskbar restore
├── Activer ou Desactiver Demarrage Auto.ps1  # HKCU\...\Run startup toggle
├── assets/
│   ├── SequoiaDock.ico                       # 256×256 PNG-backed app icon
│   └── social-preview.png                    # 1280×640 GitHub Social Preview banner
└── src/
    ├── Program.cs                            # Entry point, single-instance mutex, Per-Monitor DPI & safety nets
    ├── DockWindow.cs                         # 60–144Hz magnification physics, Liquid Glass layers & drag-drop
    ├── ControlCenterWindow.cs                # Structured 4-tier Liquid Glass Control Center & Edit studio
    ├── WindowPreviewPopup.cs                 # Non-layered DWM Acrylic 60fps live window preview strip
    ├── LiquidOverlays.cs                     # Folder Stacks (Grid/List) & floating Volume OSD pill
    ├── FrostedPanels.cs                      # Liquid Glass context menus & live Dock Settings panel
    ├── IconExtractor.cs                      # 256×256 Win32/MSIX icon extraction & procedural macOS Trash
    ├── WindowTracker.cs                      # Top-level/UWP window tracking, fullscreen detection & Recycle Bin
    ├── TaskbarController.cs                  # Shell_TrayWnd management & blurred wallpaper refraction engine
    ├── SystemHardwareController.cs           # CoreAudio COM, async WMI brightness, CPU/RAM & Win11 Dark/Light
    ├── VectorGlyphs.cs                       # Crisp SF-style WPF vector icon library
    ├── DockConfig.cs                         # Persistent XML config (%LocalAppData%\SequoiaDock\config.xml)
    ├── DockModels.cs                         # Dock item & animation state models
    └── NativeMethods.cs                      # Win32, DWM & Shell COM P/Invoke declarations
```

## License

Licensed under the [MIT License](LICENSE).
