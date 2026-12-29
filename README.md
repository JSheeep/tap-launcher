<img src="assets/hero.png" alt="Lines from the whole screen meeting in Winnow's search box, where “plan my week” is about to be sent to Claude">

# <img src="assets/winnow.svg" width="36" height="36" align="top" alt=""> Winnow

**Press Win. Find it now.**

A minimal launcher that replaces the Windows 11 Start menu. One box for your apps, games, files, open windows and the settings you actually change.

**[Download for Windows 11](../../releases/latest/download/WinnowSetup.exe)** · free, [MIT License](LICENSE)

| One box for everything | Go inside an app | Scenes |
|---|---|---|
| Apps, Steam games, files, open windows, settings, math, conversions and timers. | Press Tab on Claude, Spotify or Todoist and keep typing. | Type `game` to set HDR, refresh rate, sound and apps at once. |

## Install

Download **WinnowSetup.exe** from the [latest release](../../releases/latest) and run it. It installs just for you, without administrator rights.

Windows may warn that it doesn't recognize the app, because the installer isn't signed. If you trust it, choose **More info**, then **Run anyway**.

Updates arrive by themselves, and nothing is installed until you say so. When one is ready, press the download icon in the bar, or **Update to** in Settings, and Winnow restarts with it. You can also **Check for updates** there yourself.

Winnow used to be called Tap Launcher. Updating from it keeps your settings, pins, scenes and shortcuts.

## Keys

| Key | What it does |
|---|---|
| Win | Open and close |
| Type | Search apps, Steam games, open windows, files, settings and commands |
| Tab | Go inside the selected app, when the footer offers it |
| Enter | Open. On the music row, bring up the app that's playing |
| Space | Play or pause, on the music row |
| Left / Right | Skip tracks on the music row, move a slider, change a setting, or move along the icons at the bottom |
| Esc | Clear, go back, then close |
| Ctrl+1 to 8 | Open one of your first eight pinned apps, or switch to it if it's open |
| Ctrl+Up / Down | Move a pinned app. You can also drag pins, in the list or the bar |
| Ctrl+K, or right-click | More for the selected row: quit an open app, pin, reorder, run as administrator, rename a sound output or change its icon, hide an app from the volume list, open an app's folder, uninstall it |
| Ctrl+Esc | The regular Start menu, always |

If Winnow isn't running, the Windows key opens the Start menu as usual.

## Type these

- **Timers:** `timer 10m` or just `10m tea`, `timer 1h 30m laundry`, `20 min timer`
- **Conversions:** `180 lb in kg`, `72 f`, `5'10 in cm`
- **Math:** `64 * 18%`, `(12+8)*3`
- **Actions:** `volume 30`, `mute`, `hdr on`, `120 hz`, `dark mode off`
- **Winnow's own pages:** `windows` for open windows, `clipboard` for what you copied, `scenes`, `shortcuts`, `sound`, `display`, `devices`
- **Any setting:** `bar layout`, `theme` or `start button`, then change it right there

## Inside an app

Type a few letters of an app and press Tab, or press Right on a pinned app in the list. Its name moves into the search box, and what you type next is for that app. Backspace takes you out again.

| App | What you can do |
|---|---|
| Claude | Start a chat or a Code session with what you typed |
| Spotify | Search it, or play, pause and skip |
| Todoist | Add a task. Dates, `#projects` and `p1` work. It asks for your API key once |
| Fantastical | Add an event in plain words. Winnow opens Fantastical and types it for you to check |
| Steam | Start a game, search the store, open your library or downloads |
| File Explorer | Go to a folder or search files |
| Browsers | Search, go to an address, or do either in a private window |

It also works without Tab: `claude plan my week`, `spotify tinashe`, `todo call the dentist tomorrow`, `event lunch Friday 1pm`.

**Shortcuts** do the same for websites: `yt`, `maps`, `amz`, `reddit`, `gh` and `wiki`, as in `yt lofi beats`. Add your own under **Shortcuts** (type `shortcuts`), with `%s` in the link where your words go.

## Scenes

A scene sets up everything for something with one word: HDR, refresh rate, sound output, volume, dark mode and the apps to open.

1. Set things the way you like them, type `scene` and choose **Save how things are now**.
2. Name it, and untick what it should leave alone.
3. From then on, type its name and press Enter. Type it again to put things back the way they were. Apps it opened stay open.

Ctrl+K on a scene edits, updates or deletes it. While editing, click a value, or press Left or Right, to change it.

## The Start button

In Settings, **Start button** can open Winnow instead of Start. Choose **Opens Winnow, with its icon** to also put Winnow's icon over the Windows logo. It comes in light and dark, to match your taskbar. Nothing in Windows is changed: the icon sits on top, and it's gone when Winnow is. Right-click still opens the Windows menu.

## The bar

Winnow opens as a small bar in the middle of the screen. Start typing for results, or press Down for everything: your pinned apps, and icons at the bottom for settings, power, all apps, sound, display and devices. Point at one and its name shows on the right. The arrow keys reach them too, past the last row. Point at the bar for a settings button.

**Bar layout**, in Settings, has two choices:

- **Two rows:** search, then your pinned apps (a dot means it's open) and what's playing. Pin as many as you like: from nine on, the last place is a folder with the rest. Click it and they slide into the row, and scroll if there are more. Drag apps onto the folder, or anywhere along the row while it's open.
- **One line:** only search, and whatever matters right now: what's playing, a running timer, a low battery, or else the time.

The bar opens out from the middle. If you'd rather have the search box stay where it is, set **Bar opens** to **Below the search box**.

Point at the music for shuffle, back, play, next and repeat, as far as the player allows them, or click the cover to go to the app. Point at the line along the bottom to see the time, and click or drag it to jump. A small battery icon means something is running low: point at it to see what.

While something plays, the cover's colors wash down from the top. Turn that off with **Cover colors**.

**App icons** can match the cover's color (gray while nothing plays), be light or dark, or stay normal.

## Without a taskbar

Turn on **Replace the taskbar** in Settings, and Windows' own taskbar goes away completely.

- Open apps sit beside your pins, after a thin line. What's open always shows: when it gets full, pins that aren't open go into the folder first.
- The app you were just in is highlighted. Two dots mean it has several windows. Point at it to pick one, or to close one.
- Press Down for every open window. The one you used before this one is first, so Win, Down, Enter goes back and forth.
- The date and time are at the top right.
- The arrow beside them shows the tray's icons. Click and right-click them like you're used to. Drag the ones you always want to see to the right of the arrow, and drag them there to sort them. Drag one back over the arrow to unpin it.
- When there are many behind the arrow, **+12** or so at the end lists all of them by name. Typing `tray` does that too, and there you can pin with Ctrl+P and sort by dragging or with Ctrl+Up and Ctrl+Down.
- Sound, network and battery belong to the taskbar itself, so they aren't there. If you need it for a moment, type `taskbar` and choose **Show the taskbar**. It stays until the next time you open Winnow.

- Right-click an app in the bar to pin, move or quit it. Search for the app to do more, like uninstall it. To quit one that runs as administrator, Windows asks you first.

Turning it off brings the taskbar back. So does quitting Winnow, though it's then tucked away until you push the mouse against the edge of the screen. To undo that too, turn this setting off before you uninstall Winnow, or turn off **Automatically hide the taskbar** in Windows' settings afterwards. If Winnow is ever ended from Task Manager, start it again to get the taskbar back.

## Good to know

- In full-screen games the Windows key is left to Windows, unless you change that in Settings.
- Winnow's animations follow Windows' own **Animation effects** switch.
- Windows also keeps the key to itself while a window running as administrator is in front, so Start opens there. Set **Start button** to **Opens Winnow** in Settings, and Winnow takes over whenever Start opens, from its taskbar button too. Start may show for a moment first. Winnow never needs administrator rights for this, and Ctrl+Esc still opens Start.
- Brightness and HDR appear only when the monitor supports them. Battery levels appear only for devices that report them.
- File results come from Windows' own search index. Files inside folders that developer tools fill, like `node_modules` and `.git`, are left out.
- **All apps** lists everything from A to Z. Type to narrow it down, or click a letter at the side to jump.
- **Devices** connects and disconnects Bluetooth headphones and speakers. Controllers, mice and keyboards connect by themselves when you turn them on, so Windows offers no button for them. Winnow tells you when something is at 15% or less.
- **Devices** also shows wireless gear that uses its own USB receiver or base: Astro A50, GameSir Cyclone 2 and G7 Pro, many MCHOSE, Logitech and Razer mice, and wireless keyboards from Logitech and Razer. If [Battery Hub](https://github.com/DORON177/Battery-Hub) is running, Winnow shows what it reads instead, which covers many more, and leaves the alerts to it.
- **Quit** closes an app's windows the normal way, so it can still ask about unsaved work. Apps that only hide in the tray when you do that, like Discord, are ended a few seconds later.
- Uninstalling runs the app's own uninstaller, after a second press.
- It learns. Pick the same thing twice for the same letters and it goes first from then on. That stays on your PC, and you can clear it in Settings, under **More**.
- A new refresh rate asks to be kept, and goes back by itself after 15 seconds if you don't answer.
- Clipboard history holds the last 60 pieces of text you copied. It stays in memory, is never saved to disk, clears when the app quits, and skips what password managers mark as private. You can turn it off in Settings.
- It goes online for two things: looking for a new version here every four hours and downloading it (not during full-screen games, or on connections Windows marks as metered), and adding a task to Todoist when you ask it to. Everything else opens in your browser or the app itself. Your Todoist key is kept encrypted for your Windows account.
- Settings and a log are in `%APPDATA%\Winnow`.

## Build

With the .NET 10 SDK: `dotnet build src`. To release, raise the version in `src/Winnow.csproj` and push to `main`. GitHub builds the installer and publishes the release, and the app finds it from there.

How each receiver reports its battery was worked out by [Battery Hub](https://github.com/DORON177/Battery-Hub) (MIT License, Battery Hub contributors) and the projects it credits.

The icon and pictures come from `python assets/draw.py`.

The [Geist](https://vercel.com/font) font is included under the SIL Open Font License.

Winnow is under the [MIT License](LICENSE).
