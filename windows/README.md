# SpiderNotch for Windows

The Windows x64 version of SpiderNotch: C#, .NET 10 and WPF, written in code
(no XAML), like the Mac app is written in Swift without storyboards. It does
everything the Mac app does except the Mac Performance Center: a character
hangs from a pretend notch at the top of the screen; pointing there opens the
island with Now Playing, the Cocoon and Quick Settings; clicking the character
opens the app switcher. It runs on Windows 10 (1809) and 11, x64.

## Folders

| Folder | What's in it |
|---|---|
| `src/SpiderNotch.Core/` | Everything that doesn't need a screen: settings, the animation math (springs, `StageAnimator`), layouts, island sizes, Liquid Glass rules, the character library, sticker and Cocoon formats, release notes. Plain .NET, so it builds and is tested on any computer. |
| `src/SpiderNotch.Windows/` | The app: windows, drawing, mouse, tray icon, Now Playing, updates. |
| `tests/SpiderNotch.Core.Tests/` | The tests for Core (a small console program, like the Mac's `Tests/SpiderNotchTests.swift`: no test framework needed). |
| `Directory.Build.props` | Shared settings. The version comes from the top-level `VERSION` file, so the Mac and Windows apps always have the same number. |

The characters are not copied: the app build includes
`SpiderNotch/Resources/Characters` (the Mac app's library) directly, so both
apps always ship the same characters.

## Build and test

You need the [.NET 10 SDK](https://dot.net). It works on a Mac too (it
compiles the Windows app; it can't run it).

```bash
dotnet run --project windows/tests/SpiderNotch.Core.Tests -c Release    # the tests
dotnet build windows/src/SpiderNotch.Windows -c Release                  # compile
bash scripts/build-windows.sh                                            # installer + portable zip in dist/windows/
```

`bash scripts/test.sh` runs the Windows tests and the compile check too, when
the .NET 10 SDK is installed.

On a Windows PC, open `windows/SpiderNotch.sln` in Visual Studio 2022 or
Rider, or run `dotnet run --project windows/src/SpiderNotch.Windows`.

### The self-test

`SpiderNotch.exe --self-test` opens every Settings page, drops the character,
opens the island in each mode, makes a photo sticker and a picture sticker and
deletes them again, then quits. Exit code 0 means nothing went wrong; the
details are in the log. CI runs it on every push on a real Windows machine.
Point `SPIDERNOTCH_SUPPORT_FOLDER` at an empty folder first so your own
settings and stickers aren't touched:

```powershell
$env:SPIDERNOTCH_SUPPORT_FOLDER = "$env:TEMP\SpiderNotchTest"
.\SpiderNotch.exe --self-test; echo $LASTEXITCODE
```

## Where things are kept

| What | Where |
|---|---|
| Settings | `%AppData%\SpiderNotch\settings.json` (the Mac's setting names, plus a few `windows…` ones) |
| Your stickers | `%AppData%\SpiderNotch\Stickers\<id>\` (the Mac's format: `info.json` + PNGs; copy between Mac and PC freely) |
| Character packs | `%AppData%\SpiderNotch\Character Packs\` |
| The Cocoon | `%AppData%\SpiderNotch\Cocoon.json` |
| Log | `%LocalAppData%\SpiderNotch\SpiderNotch.log` |
| The installed app | `%LocalAppData%\SpiderNotch\` (Velopack; no admin rights) |
| Launch at login | `HKCU\Software\Microsoft\Windows\CurrentVersion\Run\SpiderNotch` |

## How it maps to the Mac code

| Mac | Windows |
|---|---|
| `NotchController.swift` | `NotchController.cs` (same hover/click rules; `HoverIslandRules` in Core) |
| `StageLayout.swift`, `SpiderStageView.swift` | `Core/Layout.cs`, `Core/StageAnimator.cs`, `Stage/StageView.cs` |
| `NotchGeometry.swift` | `Core/Layout.cs` (`NotchGeometry.ForScreen`: a pretend notch, placed by Settings → General) |
| `MouseWatcher.swift` | `MouseWatcher.cs` (polls the pointer; nothing to allow) |
| `IslandController.swift`, `IslandView.swift` | `Island/IslandController.cs`, `Island/IslandWindow.cs` |
| `IslandGlass.swift` | `Island/IslandBackdrop.cs` (no live blur on Windows: tinted glass with the same contrast floor) |
| `AppSwitcherView.swift`, `RunningApps.swift` | `Island/AppSwitcherView.cs`, `Island/RunningApps.cs` (the Alt+Tab window list) |
| `MediaCenter.swift` + MediaRemote helper | `Media/MediaCenter.cs` (Windows media controls, GSMTC) |
| `SystemVolume.swift` | `Media/SystemVolume.cs` (Core Audio) |
| `CocoonStore.swift`, `CocoonView.swift`, `CocoonActions.swift` | `Core/Cocoon.cs`, `Island/CocoonModel.cs`, `Island/CocoonView.cs`, `Island/CocoonActions.cs` (Share sheet instead of AirDrop) |
| `QuickSettingsView.swift` | `Island/QuickSettingsView.cs` (no Performance part) |
| `StickerStore.swift`, `PhotoSticker.swift`, `PhotoEditor.swift` | `Core/Stickers.cs`, `Settings/StickerTools.cs`, `Settings/PhotoStickerEditor.cs` |
| `SettingsWindow.swift` and its sections | `Settings/*.cs` |
| `Preferences.swift` | `Core/Preferences.cs`, `Core/SettingsStore.cs` (same keys) |
| `Updater.swift` (Sparkle), `UpdateCenter.swift` | `Updates/UpdateService.cs` (Velopack + GitHub Releases) |
| Menu bar icon | `TrayIcon.cs` |

## Not on Windows (yet)

- **Performance Center** (temperatures, fans, Energy Modes): Mac only.
- **Photo background removal and face centring**: these use Apple's Vision on
  the Mac. On Windows you move and zoom the photo yourself; stickers made on a
  Mac with the background removed still show as made.
- **Opening the exact browser tab** from Now Playing: Windows brings the
  browser forward instead.
- **Live blur behind the island**: Windows can't blur what's behind a window
  like macOS does, so the glass is tinted instead (text stays readable).

## Rules (as for the Mac app, see CLAUDE.md)

- Keep the setting names (`Preferences.Key`) and the folder layout: installed
  copies depend on them.
- Photos are never stretched: only moved, rotated and scaled evenly.
- Hiding the sticker never hides the island.
- White text on the island stays readable at every glass setting
  (`GlassSettings.Resolved` and its tests).
- New logic that doesn't need a screen goes in Core, with a test.
