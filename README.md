# Tap Launcher

A minimal launcher for Windows 11 that opens when you tap the Windows key. One search box, one list: your apps, what's playing, and the sound, display and Bluetooth settings you actually change.

## Install

Download **TapLauncherSetup.exe** from the [latest release](https://github.com/JSheeep/tap-launcher/releases/latest) and run it. It installs just for you, without administrator rights.

Windows may warn that it doesn't recognize the app, because the installer isn't signed. If you trust it, choose **More info**, then **Run anyway**.

Updates are in the app: open settings with the sliders icon at the bottom left, then **Check for updates**.

## Keys

| Key | What it does |
|---|---|
| Win | Open and close |
| Type | Search apps, files, settings and commands, or do math |
| Enter | Open, or play and pause on the music row |
| Left / Right | Skip tracks on the music row, or move a slider |
| Esc | Clear, go back, then close |
| Ctrl+1 to 8 | Open a pinned app |
| Ctrl+K | Pin, unpin, reorder, run as administrator |
| Ctrl+Esc | The regular Start menu, always |

If Tap Launcher isn't running, the Windows key opens the Start menu as usual.

## Good to know

- In full-screen games, and while a window running as administrator is in front, the Windows key is left to Windows.
- Brightness and HDR appear only when the monitor supports them. Battery levels appear only for devices that report them.
- It goes online for two things: checking this page for a new version once a day, and web searches you choose, which open in your browser.
- Settings and a log are in `%APPDATA%\Tap`.

## Build

With the .NET 10 SDK: `dotnet build src`. To release, set the version in `src/TapLauncher.csproj`, then publish a release on GitHub with a new tag such as `v0.3.1`. GitHub builds the installer and adds it to the release a few minutes later, and the app finds it from there.

The [Geist](https://vercel.com/font) font is included under the SIL Open Font License.
