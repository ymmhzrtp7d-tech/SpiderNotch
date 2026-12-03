# Installing and troubleshooting SpiderNotch

## Installing

1. Download [SpiderNotch.dmg](https://github.com/ymmhzrtp7d-tech/SpiderNotch/releases/latest/download/SpiderNotch.dmg)
   (always the newest version).
2. Open it and drag **SpiderNotch** onto **Applications**.
3. Open **Applications** and double-click **SpiderNotch**.
4. Look for the little spider in the menu bar, then move the mouse to the notch.

## "SpiderNotch could not be verified" / "Apple could not verify…"

SpiderNotch doesn't come from the App Store, so macOS asks you to allow it once:

1. Click **Done** (not *Move to Trash*).
2. Open  **→ System Settings → Privacy & Security**.
3. Scroll down to **Security**. Next to the message about SpiderNotch, click
   **Open Anyway**, then confirm with your password or Touch ID.
4. Click **Open Anyway** once more.

You only do this once. Updates installed by SpiderNotch itself don't ask again.

## I don't see the spider in the menu bar

- If your menu bar is full, macOS hides icons behind the notch. Quit an app
  with a menu bar icon, or hold ⌘ and drag icons to rearrange them.
- On macOS 26 and newer: System Settings → Menu Bar → make sure SpiderNotch is
  allowed to show.
- Check SpiderNotch is running: open Activity Monitor and search "SpiderNotch".

## Nothing happens when I hover the notch

- Spider menu → make sure **Enabled** is ticked.
- Using an external display or the lid is closed? Settings → General → turn on
  **Show on screens without a notch**.
- Try spider menu → **Say Hi Now**.

## Now Playing doesn't show my music or video

- Settings → Now Playing shows what SpiderNotch can see and what's missing.
- When macOS asks *"SpiderNotch wants to control Music/Spotify/Safari…"*, click
  **Allow**. Said no by mistake? System Settings → Privacy & Security →
  **Automation** → SpiderNotch → turn the app on.
- For browser videos in tabs Control Center doesn't show, the browser needs
  *View → Developer → Allow JavaScript from Apple Events* (Safari: Settings →
  Advanced → Show features for web developers, then Develop menu).
- After an update of an app that isn't signed with a Developer ID, macOS may ask
  for the Automation permissions again. Click Allow once more.

## Updates

- Spider menu → **Check for Updates…**, or Settings → Updates.
- "You're up to date" but GitHub shows a newer version? Pre-releases (versions
  like `1.4.0-beta.1`) aren't offered automatically; download them by hand.
- An update failed? Download the newest `.dmg` from
  [Releases](https://github.com/ymmhzrtp7d-tech/SpiderNotch/releases/latest) and
  drag it into Applications, choosing **Replace**. Settings and stickers are kept.

## Launch at login doesn't stick

Settings → General → turn on **Launch at login**. If macOS asks, allow
SpiderNotch in System Settings → General → **Login Items & Extensions**.

## The island looks too light, too dark, or too big

Settings → **Island & Glass** shows a live preview. "Reset Island to Defaults"
on that page puts the glass and size back. Very light or clear glass keeps a
soft dark shade behind the content on purpose, so white text stays readable.
If **Reduce Transparency** is on (System Settings → Accessibility → Display),
macOS turns blur off and the glass is drawn solid.

## Performance Center: missing temperatures, fans show "Off", or no Cooling

- Values your Mac doesn't report are shown as unavailable, never guessed.
- Many MacBook Pro fans stop completely when the Mac is cool: that's "Off".
- Fans are automatic unless you choose **Manual** (Settings → Performance →
  Fans), which needs the fan helper (installed once with your password).
- Manual fans went back to automatic by themselves? That's the safety
  watchdog: the CPU reached 95 °C, macOS reported the Mac was hot, or
  SpiderNotch quit or stopped responding. After a heat stop, manual control
  waits 2 minutes.
- "This Mac didn't accept manual fan control": some Macs refuse it; the fans
  stay automatic.
- To remove the fan helper: Settings → Performance → **Remove Fan Helper…**
  (or delete `/Library/LaunchDaemons/com.huang.SpiderNotch.FanHelper.plist`
  and `/Library/PrivilegedHelperTools/com.huang.SpiderNotch.FanHelper`).
- **Cooling** needs High Power Mode, which only some MacBook Pro models have.
- Changing the profile asks for your administrator password. If you cancel,
  nothing changes. **Restore Automatic** puts the Energy Mode back to
  Automatic everywhere.

## Reset everything

To reset only the look (character style, glass, size and Performance Center
options) and keep your characters, stickers and Cocoon files: Settings →
General → **Reset to Defaults…**.

To reset everything instead:

Quit SpiderNotch, then in Terminal:

```bash
defaults delete com.huang.SpiderNotch
```

To also delete your stickers: remove `~/Library/Application Support/SpiderNotch`.

## Windows

### "Windows protected your PC"

SmartScreen shows this for new downloads that aren't signed with a paid code
signing certificate. Click **More info**, then **Run anyway**. It's only needed
once; updates install without asking.

### I don't see SpiderNotch

- It lives in the **system tray**: click **^** next to the clock. To keep it
  visible, drag the icon onto the taskbar (or Settings → Personalization →
  Taskbar → Other system tray icons → SpiderNotch → On).
- Push the pointer against the **very top edge** of the screen, near the middle
  (a slim marker shows the spot). Settings → General → *Where it appears* picks
  the display and moves it left or right.
- It stays out of the way of full-screen apps, games and videos.
- Starting SpiderNotch again (Start menu) opens its Settings.

### Now Playing doesn't show my music or video

SpiderNotch shows what Windows' own media controls show (the box that appears
when you press a volume key). Spotify, Media Player, VLC, and YouTube or other
sites in Edge, Chrome, Firefox, Brave and Opera all report there. If an app
isn't in that box, SpiderNotch can't see it either. Check Settings → Now
Playing → *What SpiderNotch can see* while it plays.

### Where are my settings and stickers?

- Settings, stickers, character packs and the Cocoon: `%AppData%\SpiderNotch`
  (type it in File Explorer's address bar). Stickers use the same format as the
  Mac: copy a sticker folder between the two and it just works.
- The log (attach it to a bug report): `%LocalAppData%\SpiderNotch\SpiderNotch.log`.
- Settings → General → *Your files* opens both folders.

To reset only the look: Settings → General → **Reset to Defaults…**. To reset
everything, quit SpiderNotch (tray menu → Quit) and delete
`%AppData%\SpiderNotch\settings.json`.

### Updates

Copies installed with **SpiderNotch-win-Setup.exe** update themselves (tray
menu → *Check for Updates…*). The portable zip can't: download the newest one
from the [Releases page](https://github.com/ymmhzrtp7d-tech/SpiderNotch/releases).

## Still stuck?

[Report a bug](https://github.com/ymmhzrtp7d-tech/SpiderNotch/issues/new?template=bug_report.yml)
with your SpiderNotch version, macOS or Windows version and what you tried.
