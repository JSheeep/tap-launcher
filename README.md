<img src="assets/hero.png" alt="Lines from the whole screen meeting in Winnow's search box, where “plan my week” is about to be sent to Claude">

# <img src="assets/winnow.svg" width="36" height="36" align="top" alt=""> Winnow

**Press Win. Find it now.**

A minimal launcher that replaces the Windows 11 Start menu. One box for your apps, games, files, open windows and settings. Or say what you want done, and it does it.

**[Download for Windows 11](../../releases/latest/download/WinnowSetup.exe)** · free, open source, no account

[Commands](docs/commands.md) · [Guide](docs/guide.md) · [What's new](CHANGELOG.md) · [Privacy](PRIVACY.md)

## Find anything, or just ask

<p><img width="49%" src="assets/search.png" alt="“note” typed: Notes, an open Notepad window, other apps and a file called winnow notes.txt">
<img width="49%" src="assets/weather.png" alt="“weather” typed: 39° and cloudy in New York, and the days after it"></p>

Apps, Steam games, files, open windows, browser tabs, bookmarks and settings. Weather, math, conversions, dates and time zones too, right as you type.

## Say what you want done

<p><img width="49%" src="assets/sentence.png" alt="“shut down in 90 min” typed: Shut down, in 1 hour 30 minutes">
<img width="49%" src="assets/loan.png" alt="“mortgage 400k with 20% down at 6.5% for 30 years” typed: $2,022.62 a month"></p>

In plain words, now, later or when something happens. Winnow shows exactly what it understood, and nothing happens until you press Enter.

- `dark mode and volume 20`
- `mute until 5pm`
- `put chrome in the top right`
- `volume 20 while steam is open`
- `remind me every weekday at 9 to stretch`

It works with fixed rules on your PC, not with AI, so it's instant and nothing you say leaves your PC to be understood.

## Every command in one list

<p><img width="49%" src="assets/commands.png" alt="The list of all commands, grouped by topic, each with an example">
<img width="49%" src="assets/details.png" alt="The details of the weather command: what it does, five ways to ask it, and what to know"></p>

Type `?` to see everything Winnow can do. Press Ctrl+K on a command, then About this command, for other ways to say it. [The same list is here](docs/commands.md).

**Make your own, too.** Give a link, a file, a script or a sentence a name, then type that name to run it.

## Take the taskbar's place, if you like

<img src="assets/bar.png" alt="Winnow's bar with pinned and open apps, and the date and time">

Pinned and open apps, tray icons, music controls and the time, in a bar that's only there when you press Win. Turn on **Replace the taskbar** in Settings. Turn it off, and everything is back as it was.

## And the small things

- **Scenes:** one word sets HDR, refresh rate, sound, volume and the apps you need, and puts it all back after
- **Window layouts:** save where your windows are, and bring them all back
- **Clipboard history, notes and snippets**
- **Screenshots,** found by the words in them, screen recordings, text from any picture, and a color picker
- **Emoji and symbols,** pasted where you were typing
- **Translation** in 12 languages, on your PC
- **Commands for your apps:** search Spotify, ask Claude or add a Todoist task from right below the app

## Install

Download **[WinnowSetup.exe](../../releases/latest/download/WinnowSetup.exe)** and run it. It installs just for you, without administrator rights. It needs Windows 11.

Windows may warn that it doesn't recognize the app, because the installer isn't signed yet. If you trust it, choose **More info**, then **Run anyway**.

## First keys

| Press | What happens |
|---|---|
| Win | Opens Winnow. Press it again to close |
| Down | Everything open and pinned |
| Tab | Goes to a command, to type what it asks for |
| Ctrl+K | More for the selected row |
| Alt+Shift+1 | Screenshot, text from the screen, or a recording |
| Alt+Shift+4 | Does something with the text you've selected |
| Ctrl+Esc | The regular Start menu, always |

## What it does on your PC

- **No account, no tracking.** Settings, and what it learns from your picks, stay on your PC.
- **It goes online for five things:** to look for updates on GitHub, to download languages from GitHub and Mozilla if you want it to translate on your PC, to get exchange rates once you type a currency, to get the forecast when you ask about the weather, and to add a task to Todoist if you connected that. The forecast comes from [Open-Meteo](https://open-meteo.com), which gets the place, rounded to about a kilometer, and no account. Winnow only asks Windows for your location if you turn that on. Rates come as a whole list, at most once a day, so the amount you typed is never sent. Searching the web or asking Claude opens your browser or the app, with what you typed.
- **Updates download by themselves,** except on a connection you pay for by the amount, or when you set **Updates** to **Only when I check**. Nothing is installed until you press the button. Each download is checked against what GitHub says it should be.
- **It listens to the keyboard** to notice the Windows key, which Windows offers no other way for. If you make snippets, it also remembers the last few letters you typed, to spot them. They're never written down or sent, and without snippets it doesn't look at them at all.
- **It reads other apps' notifications only if you turn that on**, keeps them in memory, and never sends them anywhere.
- **It remembers what you copied** until you quit, in memory only. If you choose to keep it longer, or pin something, that's saved on your PC, encrypted for your Windows account. It leaves out password managers and any app you choose. Set **Keep what you copy** to **Off** in Settings to stop it.
- **It reads your browsers' bookmarks,** so you can search them. They stay on your PC. Turn off **Find bookmarks** in Settings to stop that.
- **It finds your open tabs in Zen and Firefox,** from a list those keep on your PC. Nothing is sent anywhere. Turn off **Find tabs in Zen and Firefox** to stop that. For Chrome and Edge it's off until you turn it on.
- **Screenshots and recordings** are only made when you ask for one, and stay on your PC.
- **Everything it keeps and sends** is in the [privacy policy](PRIVACY.md).
- **It never needs administrator rights.** Uninstall it like any other app. Your settings stay in `%APPDATA%\Winnow`, in case you come back.

## Something wrong?

Type `report a problem` in Winnow, or [open the form here](../../issues/new/choose). [What's new](CHANGELOG.md) lists every version.

## Code signing policy

Releases aren't signed yet. [How that will work](docs/code-signing.md), and who is responsible for it.

## Credits

The names of towns come from [GeoNames](https://www.geonames.org) ([CC BY 4.0](https://creativecommons.org/licenses/by/4.0/)), shortened to the ones with 5,000 people or more.

Weather forecasts come from [Open-Meteo](https://open-meteo.com) ([CC BY 4.0](https://creativecommons.org/licenses/by/4.0/)), and exchange rates from [Frankfurter](https://frankfurter.dev).

How each receiver reports its battery was worked out by [Battery Hub](https://github.com/DORON177/Battery-Hub) (MIT License, Battery Hub contributors) and the projects it credits.

The names and search words of the emoji come from [Emojibase](https://github.com/milesj/emojibase) (MIT License, Miles Johnson).

Languages are translated with [Mozilla's models for Firefox](https://github.com/mozilla/translations) (Mozilla Public License 2.0). They're separate downloads, unchanged.

The [Geist](https://vercel.com/font) font is included under the SIL Open Font License. Winnow is under the [MIT License](LICENSE).
