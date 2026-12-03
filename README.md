<p align="center">
  <img src="docs/images/icon.png" width="128" height="128" alt="SpiderNotch icon">
</p>

<h1 align="center">SpiderNotch</h1>

<p align="center">
  A cute character lives in your Mac's notch.<br>
  Hover and it drops down on its thread. Click it for an app switcher. Play music and it shows what's playing.<br>
  Now on Windows too, hanging from a pretend notch at the top of your screen.
</p>

<p align="center">
  <a href="https://github.com/ymmhzrtp7d-tech/SpiderNotch/releases/latest"><img alt="Download" src="https://img.shields.io/github/v/release/ymmhzrtp7d-tech/SpiderNotch?label=download&color=8a4fff"></a>
  <a href="https://github.com/ymmhzrtp7d-tech/SpiderNotch/actions/workflows/ci.yml"><img alt="CI" src="https://github.com/ymmhzrtp7d-tech/SpiderNotch/actions/workflows/ci.yml/badge.svg"></a>
  <img alt="macOS 14+" src="https://img.shields.io/badge/macOS-14%2B-blue">
  <img alt="Apple silicon and Intel" src="https://img.shields.io/badge/Apple%20silicon%20%2B%20Intel-universal-lightgrey">
  <img alt="Windows 10/11 x64" src="https://img.shields.io/badge/Windows-10%2F11%20x64-blue">
  <a href="LICENSE"><img alt="MIT licence" src="https://img.shields.io/badge/licence-MIT-green"></a>
</p>

<p align="center">
  <a href="https://github.com/ymmhzrtp7d-tech/SpiderNotch/releases/latest/download/SpiderNotch.dmg"><b>⬇︎ Download SpiderNotch for Mac (.dmg)</b></a><br>
  <sub>macOS 14 or newer · Apple silicon and Intel · free and open source</sub><br>
  <a href="https://github.com/ymmhzrtp7d-tech/SpiderNotch/releases/latest/download/SpiderNotch-win-Setup.exe"><b>⬇︎ Download SpiderNotch for Windows (Setup.exe)</b></a><br>
  <sub>Windows 10 (1809) or 11 · 64-bit (x64) · no admin rights needed</sub>
</p>

<p align="center">
  <img src="docs/images/characters.png" alt="The 46 built-in characters" width="760">
</p>

## Features

- **46 characters** in 8 categories (pets, farm, forest, jungle, water, night, dinos, and the classic spider), each with blinking and smiling faces. Or make a **sticker from your own photo**: crop, zoom, remove the background, add a ring.
- **Hover the notch** and your character drops down on a thread, peeks out, or pops out and floats. Bump it with the cursor and it swings.
- **Cocoon file hub**: hovering always opens the island, even when nothing is playing. Drag files onto the notch to keep, pin or AirDrop them; open, preview, reveal or copy them from the island.
- **Click it** and an island springs out of the notch with all your open apps. Click one to switch (or use ← → and Return).
- **Now Playing**: while music or a video plays (Music, Spotify, Safari, Chrome, YouTube, and any app that reports to macOS), hovering shows the artwork, title, a seek bar, play/pause, next/previous and volume. Click the title to jump to the exact tab or track.
- **Liquid Glass island**: a glass surface with macOS's live blur, reflection and rim light. Choose transparency, glass colour, intensity and more, with a live preview. Resize it with presets (Minimal to Extra Large) or your own scale, width and height.
- **Sticker controls**: show or hide the character (the island keeps working), turn its animation off, fine-tune its position.
- **Mac Performance Center**: live CPU and memory use, CPU and GPU temperatures, fan speeds and the thermal state, with charts. Performance profiles (Quiet, Balanced, Cooling, Custom) use Apple's own Energy Modes. Optional **manual fan speed** (min to max) with a safety watchdog that hands the fans back to macOS when it gets hot or if SpiderNotch stops.
- **Quick Settings** right in the island: character on/off, glass, size, performance and the app switcher.
- **Works without a notch** too: external displays get a small pretend notch.
- **Updates itself**: checks GitHub once a day, shows what's new, installs with one click. Your settings and stickers are kept.
- **Private**: no account, no ads, no analytics. Photos never leave your Mac. See [PRIVACY.md](PRIVACY.md).

## Install

1. **[Download SpiderNotch.dmg](https://github.com/ymmhzrtp7d-tech/SpiderNotch/releases/latest/download/SpiderNotch.dmg)** (always the newest version; older versions are on the [Releases page](https://github.com/ymmhzrtp7d-tech/SpiderNotch/releases)).
2. Open it and drag **SpiderNotch** onto **Applications**.
3. Open SpiderNotch from your Applications folder. A little spider appears in the menu bar. Move your mouse to the notch and say hi.

**The first time only:** if macOS says it *"could not verify SpiderNotch"*, click **Done**, then open **System Settings → Privacy & Security**, scroll down and click **Open Anyway** next to SpiderNotch. This is because SpiderNotch isn't from the App Store (it can't be: Now Playing uses a system feature the App Store doesn't allow). More help: [Troubleshooting](docs/TROUBLESHOOTING.md).

### System requirements

| | |
|---|---|
| macOS | 14 Sonoma or newer (tested up to macOS 27) |
| Mac | Apple silicon (M1, M2, M3, M4, M5…) or Intel: one universal app |
| Screen | Best on MacBooks with a notch; works on any screen |
| Disk | About 15 MB |

### On Windows

1. **[Download SpiderNotch-win-Setup.exe](https://github.com/ymmhzrtp7d-tech/SpiderNotch/releases/latest/download/SpiderNotch-win-Setup.exe)** and open it. It installs for you only (no admin password) and starts SpiderNotch. Prefer not to install? Use **SpiderNotch-win-Portable.zip** from the [Releases page](https://github.com/ymmhzrtp7d-tech/SpiderNotch/releases) instead.
2. SpiderNotch lives in the **system tray** (click **^** next to the clock if you don't see it). Push your mouse against the **top edge of the screen**, in the middle, and say hi. Settings → General lets you pick the display and move it left or right.

**The first time only:** if Windows says *"Windows protected your PC"*, click **More info**, then **Run anyway**. This is SmartScreen being careful with a new download; see [Troubleshooting](docs/TROUBLESHOOTING.md#windows).

| Windows | |
|---|---|
| Version | Windows 10 version 1809 or newer, or Windows 11 |
| PC | 64-bit Intel or AMD (x64). Windows 11 on Arm runs it through its x64 emulation |
| Disk | About 190 MB (the app carries its own copy of .NET, so nothing else to install) |

Everything works the same, with Windows' own tools: Now Playing reads Windows' media controls (Spotify, Media Player, YouTube in Edge, Chrome or Firefox…), the app switcher lists your open windows, and the Cocoon shares files with Windows' Share sheet. Your stickers are kept in `%AppData%\SpiderNotch`, in the same format as on the Mac.

### Updating

SpiderNotch checks for updates by itself once a day. You can also choose **Check for Updates…** from the spider menu, or open **Settings → Updates**. Updates install in place: no reinstalling, and your settings, characters and stickers are kept.

On Windows it checks every few hours and tells you with a small notification; choose **Update Available…** (or **Check for Updates…**) from the tray icon's menu. It downloads only what changed and restarts.

### Uninstall

Choose **Quit SpiderNotch** from the spider menu and drag SpiderNotch from Applications to the Trash. To also remove your stickers, delete `~/Library/Application Support/SpiderNotch`.

On Windows: **Settings → Apps → Installed apps → SpiderNotch → Uninstall**. To also remove your stickers, delete `%AppData%\SpiderNotch`.

## Using it

| Do this | What happens |
|---|---|
| Hover the notch | Your character comes out (it blinks and smiles now and then) |
| Click the character | It hops, and the app switcher opens. Esc, a click outside, or moving away closes it |
| Play music or a video, then hover | The Now Playing island. Several things playing? Click the small app icons |
| Spider menu → **Characters…** | Pick an animal (double-click, or *Use This Character*) |
| Spider menu → **My Stickers…** | Make a sticker from a photo (Photos, Desktop, Downloads, or drop one in) |
| **Settings → Character Style** | Show/hide the character, animation on/off, size, speed, entrance (thread, peek, pop), floating, swing, border, position |
| **Settings → Island & Glass** | Liquid Glass look (transparency, colour, intensity, blur, opacity, tint, border, reflection, shadow, corners) and island size, with a live preview |
| **Settings → Performance** | Temperatures, fans, CPU, memory, thermal state; performance profiles and Restore Automatic |
| Slider tab beside the notch, or spider menu → **Quick Settings** | The most-used settings, in the island |
| **Settings → Now Playing** | Turn it on/off, see what it can see, allow Music, Spotify and browsers |
| **Settings → General** | Enable, launch at login, show on screens without a notch, Reset to Defaults |
| **Settings → Updates / About** | Check for updates, version, links, bug reports |

The first time you control Music or Spotify, or jump to a browser tab, macOS asks *"SpiderNotch wants to control …"*: click **Allow**.

## Feedback

- **Found a bug?** [Report it](https://github.com/ymmhzrtp7d-tech/SpiderNotch/issues/new?template=bug_report.yml) (or *Settings → About → Report a bug*, which fills in your version).
- **Have an idea?** [Request a feature](https://github.com/ymmhzrtp7d-tech/SpiderNotch/issues/new?template=feature_request.yml).
- **Security problem?** Please report it privately: see [SECURITY.md](SECURITY.md).

## Build it yourself

You need macOS 14+ and Apple's free Command Line Tools (Xcode is optional).

```bash
git clone https://github.com/ymmhzrtp7d-tech/SpiderNotch.git
cd SpiderNotch
bash "Install SpiderNotch.command"   # builds, installs into /Applications, opens it
bash scripts/test.sh                 # runs all the checks
```

The Windows app builds on your Mac too, with the free [.NET 10 SDK](https://dot.net): `bash scripts/build-windows.sh` makes `dist/windows/SpiderNotch-win-Setup.exe` to try on a PC.

- [CONTRIBUTING.md](CONTRIBUTING.md): how to contribute
- [DEVELOPING.md](DEVELOPING.md): building, adding characters, how Now Playing works
- [docs/RELEASING.md](docs/RELEASING.md): publishing a new version (automatic updates)
- [windows/README.md](windows/README.md): the Windows app (C#, .NET 10, WPF): building, testing, how it maps to the Mac code
- [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md): how the app is put together on Mac and Windows
- [CLAUDE.md](CLAUDE.md): the guide for AI assistants working on this code
- [CHANGELOG.md](CHANGELOG.md): what changed in each version

## Licence

SpiderNotch is free and open source under the [MIT licence](LICENSE). Automatic updates use [Sparkle](https://sparkle-project.org) (MIT) on the Mac and [Velopack](https://velopack.io) (MIT) on Windows.

SpiderNotch is an independent project, not affiliated with Apple or Microsoft.
