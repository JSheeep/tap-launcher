<img src="assets/hero.png" alt="Lines from the whole screen meeting in Winnow's search box, where “plan my week” is about to be sent to Claude">

# <img src="assets/winnow.svg" width="36" height="36" align="top" alt=""> Winnow

**Press Win. Find it now.**

A minimal launcher that replaces the Windows 11 Start menu. One box for your apps, games, files, open windows and the settings you actually change.

**[Download for Windows 11](../../releases/latest/download/WinnowSetup.exe)** · free, [MIT License](LICENSE)

| One box for everything | Go inside an app | Scenes |
|---|---|---|
| Apps, Steam games, files, open windows, settings, math, conversions and timers. | Press Tab on Claude, Spotify or Todoist and keep typing. | Type `game` to set HDR, refresh rate, sound and apps at once. |

| Find anything | Or just say it |
|---|---|
| <img src="assets/search.png" alt="Winnow with “not” typed: an open Notepad window, then other apps, the tray and a web search"> | <img src="assets/sentence.png" alt="Winnow with “shut down in 90 min” typed: Shut down at 9:37 PM, in 1 hour 30 minutes"> |

## Install

Download **WinnowSetup.exe** and run it. It installs just for you, without administrator rights. It needs Windows 11.

Windows may warn that it doesn't recognize the app, because the installer isn't signed. If you trust it, choose **More info**, then **Run anyway**.

## Start here

| Press or type | What happens |
|---|---|
| Win | Winnow opens. Press it again to close |
| Any name | Finds apps, games, files, open windows and settings |
| Down | Your pinned and open apps, with sound, display and devices at the bottom |
| `claude` then Tab | Whatever you type next goes to Claude |
| `15% of 240`, `180 lb in kg`, `10m tea` | Math, conversions and timers |
| `emoji fire`, `note call the supplier` | Pastes an emoji where you were typing, or saves a note |
| `translate see you tomorrow` | 12 languages, translated on your PC |
| `shut down in 90 min`, `mute discord` | Plain sentences, now or later. The row says exactly what will happen |
| Alt+Shift+1 | Screenshot a window or an area, copy its text, or record it |
| Alt+Shift+4 | Use the text you've selected, anywhere |
| `?` | Everything it can do, in one list, and your own commands |
| Ctrl+Esc | The regular Start menu, always |

It can also take the taskbar's place, tray icons included: turn on **Replace the taskbar** in Settings.

**[The full guide](docs/guide.md)** has every key, app and setting.

## What it does on your PC

- **No account, no tracking.** Settings, and what it learns from your picks, stay on your PC.
- **It goes online for five things:** to look for updates on GitHub, to download languages from GitHub and Mozilla if you want it to translate on your PC, to get exchange rates once you type a currency, to get the forecast when you ask about the weather, and to add a task to Todoist if you connected that. The forecast comes from [Open-Meteo](https://open-meteo.com), which gets the place, rounded to about a kilometer, and no account. Rates come as a whole list, at most once a day, so the amount you typed is never sent. Searching the web or asking Claude opens your browser or the app, with what you typed.
- **Updates download by themselves,** except on a connection you pay for by the amount. Nothing is installed until you press the button. Each download is checked against what GitHub says it should be.
- **It listens to the keyboard** to notice the Windows key, which Windows offers no other way for. If you make text shortcuts, it also remembers the last few letters you typed, to spot them. They're never written down or sent, and without text shortcuts it doesn't look at them at all.
- **It reads other apps' notifications only if you turn that on**, keeps them in memory, and never sends them anywhere.
- **It remembers what you copied** until you quit, in memory only. If you choose to keep it longer, or pin something, that's saved on your PC, encrypted for your Windows account. It leaves out password managers and any app you choose. Set **Keep what you copy** to **Off** in Settings to stop it.
- **It reads your browsers' bookmarks,** so you can search them. They stay on your PC. Turn off **Find bookmarks** in Settings to stop that.
- **It finds your open tabs in Zen and Firefox,** from a list those keep on your PC. Nothing is sent anywhere. Turn off **Find tabs in Zen and Firefox** to stop that. For Chrome and Edge it's off until you turn it on.
- **Screenshots and recordings** are only made when you ask for one, and stay on your PC.
- **It never needs administrator rights.** Uninstall it like any other app. Your settings stay in `%APPDATA%\Winnow`, in case you come back.

## Something wrong?

Type `report a problem` in Winnow, or [open the form here](../../issues/new/choose). [What's new](CHANGELOG.md) lists every version.

## Credits

How each receiver reports its battery was worked out by [Battery Hub](https://github.com/DORON177/Battery-Hub) (MIT License, Battery Hub contributors) and the projects it credits.

The names and search words of the emoji come from [Emojibase](https://github.com/milesj/emojibase) (MIT License, Miles Johnson).

Languages are translated with [Mozilla's models for Firefox](https://github.com/mozilla/translations) (Mozilla Public License 2.0). They're separate downloads, unchanged.

The [Geist](https://vercel.com/font) font is included under the SIL Open Font License. Winnow is under the [MIT License](LICENSE).
