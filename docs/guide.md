# Winnow guide

Everything Winnow does, in detail. New here? Start with the [README](../README.md). Looking for one thing? See [every command](commands.md).

**On this page:** [Keys](#keys) · [All commands](#all-commands) · [Your own commands](#your-own-commands) · [Type these](#type-these) · [Commands for your apps](#commands-for-your-apps) · [Capture](#capture) · [Translate](#translate) · [When something happens](#when-something-happens) · [System](#system) · [Notes](#notes) · [Weather](#weather) · [Clipboard](#clipboard) · [Snippets](#snippets) · [Window layouts](#window-layouts) · [Scenes](#scenes) · [The bar](#the-bar) · [Without a taskbar](#without-a-taskbar) · [The Start button](#the-start-button) · [Back up and restore](#back-up-and-restore) · [Updates](#updates) · [Good to know](#good-to-know) · [Build](#build)

## Keys

| Key | What it does |
|---|---|
| Win | Open and close |
| Type | Search apps, Steam games, open windows, files, settings and commands |
| Tab | Look inside the selected folder, and Shift+Tab goes out again. Go to the selected command and type what it asks for, when the footer offers it. Swap the two sides of a conversion. In Settings, go to the next group |
| Enter | Open. On the music row, bring up the app that's playing |
| Space | Play or pause, on the music row. After moving to a file with the arrow keys, show a large preview of it |
| Ctrl+P | Pin the selected row, or unpin it: an app, a command, a file, a folder, a scene or a link |
| Left / Right | Skip tracks on the music row, move a slider, change a setting, or move along the icons at the bottom of the main list |
| Ctrl+Enter | The second thing the selected row can do: paste an answer, copy an emoji, show a file in its folder, open a new window. The footer says which |
| Alt+Up / Down | Bring back what you typed before, up to 20 times. That list is gone once Winnow quits |
| Esc | One step back: it clears what you typed, then leaves the page, then closes the list. Once only the bar is left, it closes Winnow |
| Backspace | In an empty box, go back a page |
| Ctrl+1 to 9 | Open one of the first nine apps in the bar, or switch to it if it's open. Hold Ctrl to see the numbers |
| Alt+Shift+1, 2, 3 | From anywhere: take a screenshot, select text from the screen, or record it |
| Alt+Shift+4 | From anywhere: bring the text you've selected into Winnow |
| Ctrl+Shift+T | Bring back what you closed last |
| Ctrl+click | Two open apps in the bar, to put them side by side |
| Ctrl+Up / Down | Move a pinned app. Where pins are a row of icons, it's Ctrl+Left / Right. You can also drag them, in the list or the bar |
| Ctrl+K, or right-click | More for the selected row. Type to find something in it: quit, restart, force quit or minimize an open app, pin it, give it a shortcut or a short name, run it as administrator, open a file with another app, copy or delete it, rename a sound output or change its icon, hide an app from the volume list, open an app's folder, uninstall it |
| Ctrl+Esc | The regular Start menu, always |

If Winnow isn't running, the Windows key opens the Start menu as usual.

## All commands

Type `?`, or press the light bulb at the bottom, for everything Winnow can do. [The same list is here](commands.md).

A command opens in one of three ways:

- **Right away:** Screenshot, Record screen, Select text, Pick color, Dark mode and Undo.
- **On its own page:** Notes, Clipboard history, Emoji, Sound, Display, System and others.
- **With an empty box for your words:** Translate, Calculate, Convert, Timer, Weather, Move window and others. The answer is there while you type. Backspace in an empty box goes back.

Tab does the same as Enter for the last two. You can also say it in one go, like `translate good morning`.

Press Ctrl+K on a command, an app, a file or a scene to give it a **shortcut** that works anywhere, or a **short name**: with `tr` for Translate, `tr good morning` translates right away. **Hide from search** takes one out of the results. It stays in the list, so you can bring it back.

All of them are in one table in Settings, under **Commands**, with their short names, shortcuts and a switch for the results. Click one to change it. A shortcut that's used twice, or that another app already has, is orange.

Every heading there opens and closes, and each of your apps has one. **Pin** in that same menu puts a command next to your pinned apps.

## Settings

Type `settings`. The groups are on the left, and Tab goes to the next one. Type to search all of them at once. Every setting also turns up by itself in the normal search.

## Your own commands

Give something a name, then type that name to do it. Type `add command`, say what it should do, and what to call it. It can be:

- **A link:** `meet.google.com/abc-defg-hij`
- **A file, folder, program or script:** choose it, or paste where it is. Options work too: `ipconfig /flushdns`
- **Anything Winnow does:** `volume 20 and open spotify`
- **Anything it can find:** an app, a Windows setting, a scene or one of its pages
- **A job for the AI:** `turn {selection} into three short points`, with [an AI on this PC](#ai-on-this-pc)

Put `%s` where you want to add words of your own. With `github.com/search?q=%s` named `code`, you'd type `code winnow`. It works for scripts and sentences as well.

When Winnow finds nothing for what you typed, choose **Make it a command** at the bottom, and say what it should do. From then on, your words do that.

Type `your commands` to see them all, with the way to your snippets, scenes and rules. Ctrl+K renames, edits or deletes one. A script can also run without a window there. Winnow then tells you when it ends with an error, or when it's done after more than a few seconds.

PowerShell scripts you downloaded only run if you've unblocked them, or if they're signed. A name of your own goes before anything else Winnow knows by that name.

## Type these

- **Timers:** `timer 10m` or just `10m tea`, `timer 1h 30m laundry`, `20 min timer`, `timer until 5pm`. When one is done it rings, and slides up at the bottom of the screen until you press **Done** or **Snooze**. **Snooze for** in Settings says how long that is
- **Reminders** are timers with a time: `5pm call mom` after choosing **Timer**, or `remind me to stretch in 20 min`, `remind me to call mom at 5pm`, `alarm 7am`
- **Conversions:** `180 lb in kg`, `72 f`, `5'10 in cm`
- **Money:** `150 yuan to usd`, `€40`, `5k yen in euros`. These are reference rates from [Frankfurter](https://frankfurter.dev), so your bank or card will differ a little
- **Dates:** `90 days from today`, `6 weeks from jan 5`, `10 business days from today`, `days until march 3`, `what day is july 4`. Business days skip weekends, not holidays
- **Time elsewhere:** `3pm pst in est`, `3pm in tokyo`, `time in london`
- **Weather:** `weather`, `do i need an umbrella tomorrow`, `weather in tokyo this weekend`. [More about that](#weather)
- **Math:** `64 * 18%`, `(12+8)*3`. Start with a sign to go on from the last answer, like `* 2`, or say `half of that`
- **Emoji and symbols:** `emoji fire`, `degree sign`, `symbol arrow`, or `emoji` to look through all of them with the arrow keys. The name of the one you're on is at the bottom. Enter puts it where you were typing, and the ones you use most come first
- **Translate:** `translate see you tomorrow`, `how do you say thank you in spanish`. [More about translating](#translate)
- **Notes:** `note call the supplier back` saves it, `notes` shows them. [More about notes](#notes)
- **One Windows setting:** `mouse acceleration`, `screen timeout`, `default browser`, `environment variables`, `device manager`. About sixty that are deep inside Windows open right where they are
- **Clean up:** `clean up` empties the Recycle Bin, or deletes temporary files no app has touched for a week. It says how much that frees, and asks once more
- **Actions:** `volume 30`, `turn volume down`, `mute`, `turn off hdr`, `120 hz`, `dark mode off`, `pause music`
- **With an app:** `quit chrome`, `mute discord`, `spotify volume 40`, `pin figma`, `open steam`
- **In your own words:** `make spotify a bit quieter`, `it's too loud`, `skip this song`, `stop showing recent files`, `bigger text`, `don't let me forget to call mom at 5`
- **Two or more things:** `dark mode and volume 20`, `open spotify and discord`
- **For a while:** `volume 30 for an hour`, `turn off notifications until 5pm`, `mute until i close steam`. It goes back by itself
- **Taking it back:** `undo`, or `no, i meant discord`. Works for volume, mute, dark mode, HDR, settings, pins, timers and what you quit. `undo` reaches back an hour, a correction ten minutes
- **Again and again:** `remind me every weekday at 9 to stretch`, `dark mode on every night at 8`. `reminders` shows them all
- **When something happens:** `volume 20 while steam is open`. [More about that](#when-something-happens)
- **Windows:** `put chrome in the top right`, `spotify top right`, `spotify left third and discord right third`, `move chrome to the other monitor`. Or choose **Move window**, then the window and a spot. [Layouts can be saved too](#window-layouts). Also `minimize everything`, `close everything except spotify`
- **Addresses:** `github.com` or `192.168.1.20:8096` goes there, or to its tab when it's open in Zen or Firefox
- **Going through folders:** press Tab on a folder to look inside, and Shift+Tab to go out. Type there to find something, or `newest` or `largest` to sort it. **Show hidden files** is in Settings, under **Search**. A folder on another computer, like `\\nas\media`, is found by its name once you've been in it
- **Apps that aren't in the Start menu:** `look for apps in D:\Tools`
- **Files by date:** `the pdf i downloaded yesterday`, `screenshots from today`, `files i edited last week`. It looks at names and dates in your own folders, never inside the files
- **Bills and percentages:** `split 84.50 three ways with 20% tip`, `50 is what percent of 200`, `average of 3, 5 and 10`
- **Loans, pay and savings:** `mortgage 400k with 20% down at 6.5% for 30 years`, `car loan 25k at 7% over 5 years`, `15% raise on 82k`, `82k a year hourly`, `save 200 a month at 5% for 10 years`. These are plain sums, without taxes, insurance or fees
- **Hours worked:** `8:30am to 5:15pm minus 30 min lunch`
- **About your PC:** `how much space is left`, `what's using my memory`, `how much battery does my mouse have`, `how long has my pc been on`, `what song is this`, `windows version`
- **How your PC is doing:** `system`, `cpu temp`, `gpu usage`, `fan speed`. [More about that](#system)
- **Finding a setting:** `how do i change my wallpaper`, `where are my bluetooth settings`
- **Winnow's own pages:** `windows` for open windows, `clipboard` for what you copied, `scenes`, `your commands`, `snippets`, `sound`, `display`, `devices`
- **All commands:** `?` for everything Winnow can do, with an example of each. [More about that](#all-commands). `tour` shows the welcome again
- **What's new:** `what's new` for what changed in every version, also in Settings
- **Capture:** `screenshot`, `select text`, `record`, `pick color`
- **Bring back or unplug:** `reopen` for what you closed, `eject` for a USB drive or a card
- **Settings:** `settings`. In the results, settings come after what Winnow can do: its own first, then Windows'
- **Any setting:** `theme`, `size` or `start button`, then change it right there. Or say it: `theme light`, `turn off show music`

### Later, instead of now

Add a time to shut down, restart, sleep, sign out or lock: `shut down in 90 min`, `turn off my computer at 11pm`, `restart tomorrow at 7am`. Actions take one too: `pause in 30 min`, `dark mode at 8pm`.

- `dark mode at sunset` turns on a setting: dark when the sun is down in your weather city, and light again at sunrise. Winnow works that out on your PC. If you switch by hand, it waits until the next day. During a full-screen game it waits until you're done.
- `shut down when steam is done` waits for Steam's downloads. Other downloads aren't followed.
- The countdown is in the bar. To stop it, type `cancel` or `shut down`, and pick it.
- A minute before the PC shuts down, restarts, sleeps or signs out, a notice lets you cancel.
- Without a time, like `shut down in`, nothing happens: it asks for one.
- An app with unsaved work can still hold up a shutdown, like it always can in Windows. Nothing is forced closed.
- `11` without am or pm is whichever comes first. The row always says the time it understood.

### How results are grouped

- **Results:** apps, answers, commands and settings. An app that's open has a mark under its icon, and Enter switches to it. With more than one window open, each of them is right below.
- **Files** from your PC, each with its folder after the name.
- **Use “…” with:** search the web for it, or ask somewhere else. The button beside it chooses what's there.

What a result is stands at the right, and where it belongs right after its name:

| At the right | What it is |
| --- | --- |
| **Application**, **Game** | Something installed. Games are the ones from Steam, Epic, Xbox, GOG and others, and what Windows' Game Bar knows as a game |
| **Window**, **Tab** | Something open already |
| **Command** | Something Winnow does, with its group or app after the name |
| **Windows settings**, **Control Panel**, **Windows tool** | A part of Windows, with its section after the name |
| **Your command**, **Link**, **Site search**, **Snippet**, **Scene** | What you added yourself |
| **Bookmark**, **Note**, **Copied**, **Folder** | Things you kept |

Winnow's own settings say **Winnow settings** after the name, so their switch stays at the right.

### Search elsewhere

Type a question, or anything Winnow can't find, and it offers to search the web, ask Claude or ask ChatGPT. Enter takes the first one. When something is found, only the first of them stays, at the end of the list.

You choose which ones, and their order: type `search elsewhere`, or in Settings go to **Search**, then **Search elsewhere**. That's also where you choose between Google, DuckDuckGo and others. Turn on what you want and drag it into place, or use Ctrl+Up and Ctrl+Down. There's also Perplexity, Grok, Google AI Mode, Gemini, Copilot, Todoist if you've connected it, and all of your **Site searches**, so any site with a search works. Gemini and Copilot don't take a question from a link: Winnow copies it and opens them, and you paste it.

## Commands for your apps

Type an app's name and Enter opens it. What Winnow can do with it is right below: `spotify` gives you Spotify, and under it **Search Spotify**.

| App | Command | What it does |
|---|---|---|
| Claude | Ask Claude | Starts a chat or a Code session with what you typed |
| Spotify | Search Spotify | Searches it, or plays, pauses and skips |
| Steam | Search Steam | Starts a game, searches the store, opens your library or downloads |
| RivaTuner | Frame cap | Holds your game to a frame rate |
| OBS | Control OBS | Records, switches scenes, saves a replay |
| Todoist | Add task | Dates, `#projects` and `p1` work. It asks for your API key once |
| Fantastical | Add event | Winnow opens Fantastical and types it for you to check |
| File Explorer | Go to folder | Goes to a folder or searches files |
| Browsers | Search in your browser | Searches, goes to an address, or does either in a private window |

You can say it in one go too: `claude plan my week`, `spotify tinashe`, `todo call the dentist tomorrow`, `event lunch Friday 1pm`.

They're in Settings under **Commands**, each app under its own heading. Open a heading with Enter or Right. There you give a command a shortcut or a short name, or turn off the whole app. **RivaTuner** and **OBS** are off until you turn them on, also when you have them. Type something for one, like `cap 60`, and Winnow offers to.

**Site searches** do the same for websites: `yt`, `maps`, `amz`, `reddit`, `gh` and `wiki`, as in `yt lofi beats`. You can add [your own](#your-own-commands).

### RivaTuner and OBS

**RivaTuner Statistics Server** holds games to a frame rate. It comes with MSI Afterburner.

| Type | What it does |
|---|---|
| `cap 60` | Caps the game you're in. Outside a game, it caps all of them |
| `cap 60 everywhere` | Every game, also from inside one |
| `cap off` | Takes the cap off again |
| `cap 60 for an hour` | And then back to how it was |
| `cap 60 while elden ring is open` | A rule: back again when you close it |
| `fps cap` | The cap you have now, and a few to pick from |

A scene can set a cap too. To change it without opening Winnow, [make a command](#your-own-commands) of `cap 60`, press Ctrl+K on it and choose **Set a shortcut**.

Winnow only changes RivaTuner's own settings, and never touches the game. RivaTuner does, and a few anti-cheats object to that.

RivaTuner keeps its settings where only administrators can write. So the first time, for all games and then once for each game you cap by itself, Windows asks whether that's OK. From then on you can change that one file without being asked, and nothing else in RivaTuner's folder.

**OBS Studio** can be controlled without leaving your game.

| Type | What it does |
|---|---|
| `obs record`, `obs stop` | Starts and stops recording |
| `save replay` | Saves the last moments, with OBS's replay buffer |
| `obs scene gaming` | Switches to that scene |
| `obs mute` | Mutes your microphone in OBS |
| `go live`, `end the stream` | Going live asks once more |

Turn on OBS's own remote control once: in OBS, **Tools**, **WebSocket Server Settings**, **Enable WebSocket server**. Winnow reads its password from OBS's settings on this PC, so there's nothing to copy. Make a command of any of these and give it a shortcut, and it works during a game.

### Extras

Winnow starts with the basics. What's more than that is on one page: type `extras`, or go to **Extras** in Settings. **News**, **AI on this PC** and **Game overlay** stay off until you choose sites, download a model or switch them on. What you make yourself, like commands, snippets, scenes and rules, is under **Yours**.

### Game overlay

The frame rate over the game you're in. Type `game overlay` to turn it on.

- **Slim** is a small bar with the frame rate. Add what else you want to see all the time: the slowest frames, frame times, temperatures, use, memory, video memory or the fan.
- **Expanded** has all of it. `Alt+Shift+5` switches between the two, and you can change those keys.
- **Messages** show when the graphics card stays at 90° or the processor at 95° for ten seconds, or when video memory is almost full while the game has run badly for about twenty seconds. Never for stutter by itself, never in a game's first minute, and each at most once every ten minutes. You can turn them off.

You don't need anything else for the basics. Two free programs add the rest:

| Shows | Needs |
|---|---|
| Graphics card temperature, use, video memory and fan; processor use; memory | Nothing |
| Frame rate, slowest frames, frame times and your cap | [RivaTuner Statistics Server](https://www.guru3d.com/download/rtss-rivatuner-statistics-server-download) |
| Processor temperature and power | [MSI Afterburner](https://www.msi.com/Landing/afterburner), which comes with RivaTuner |

Get them only from those two sites, since there are fake ones around.

Clicks go through it to the game.

It works in borderless and windowed games. A game in exclusive full screen covers it: use borderless there. On some PCs, anything drawn over a game can add a little delay or stop FreeSync or G-Sync. If a game feels different with it on, turn it off.

### When it doesn't understand

Then it shows the closest thing it can do, with an example you can change. Press Ctrl+K on it, then **About this command**, for other ways to say it. When it's clearly about that, it comes before searching the web, and otherwise after.

Winnow reads sentences with fixed rules, not with AI, so it's quick, and nothing you type leaves your PC for it. That also means some wording won't work.

To help with that, turn on **Keep a list of what isn't understood** in Settings, under **Winnow**. For one thing only, press Ctrl+K on it and choose **Stop putting this first**. It's off unless you turn it on. Then type `not understood` to see the list, try something again, or copy it to share. The list is a plain text file on your PC, `%APPDATA%\Winnow\missed.txt`. Single words, anything over 80 characters, and what looks like an email address, a link, a long number or a code are left out. Names aren't, so look through it before you share it.

## Capture

Press Alt+Shift+1 for a screenshot, Alt+Shift+2 to select text or Alt+Shift+3 to record. Or type `screenshot`, `select text`, `record` or `pick color`. The screen freezes: click a window, or drag over any part. Press Enter for the whole screen, and Esc or right-click to leave. Press 1 to 4, or Tab, to switch between them.

- **Screenshot:** copied, and saved in **Pictures\Screenshots**, or the folder you choose.
- **Select text:** read off the screen and copied, then put in the search box, where you can save it as a note, translate it or ask about it. It's read on your PC, by Windows itself.
- **Record:** saved in **Videos\Screen Recordings**, or the folder you choose, as an MP4, with whatever the PC is playing unless you turn off **Record sound**. Your microphone isn't recorded. Press **Stop**, or the same shortcut again. The red line and the button aren't in the video. It records that part of the screen, so it doesn't follow a window you move.
- **Pick color:** the pixels around the mouse are shown larger, with the color's code, like `#E8744A`. Click to copy the code.

Type `screenshots` for all of them side by side, or `recordings` for your videos. Tab goes from one page to the other. Type part of what was on the screen, like `invoice`, to find the picture it was in. Enter copies it, Ctrl+Enter copies the words in it, and you can drag one into an app. Ctrl+K opens it, shows its folder or moves it to the Recycle Bin.

**Several at once:** point at one and click its circle, or Ctrl+click it. After the first, a plain click adds the next, and Shift+click takes everything in between. With the keys, Ctrl+Space selects one, and Shift with the arrows goes on from there. They stay selected while you search and when you go to the other page, so pictures and recordings can go together. Enter copies them all, to paste in a folder, a message or an email. You can drag them out together too, and Ctrl+K deletes them. Esc clears the selection.

Winnow reads the words on your PC, with Windows' own reader. It starts once you've opened that page, goes on when the PC isn't busy, and never during a game. What it read is kept encrypted for your Windows account. **Find screenshots by their words** in Settings, under **Capture**, turns it off and deletes what was read. Recordings are found by their name only.

To have them go somewhere else, choose **Save screenshots in** or **Save recordings in** in Settings, under **Capture**. The ones you already have stay where they are. If that folder can't be reached, like on a drive that isn't plugged in, they go to the usual place and Winnow says so.

To change a shortcut, choose it in Settings under **Capture** or **Commands** and press the keys you want, or Backspace for none. If another app already has one, it says so there.

## Translate

Type `translate` and what to say, `how do you say good night in spanish`, or just `good night in spanish`. Winnow works out by itself which language something is in. Enter pastes the answer where you were typing. Ctrl+K copies it, or compares it with Google.

It works on text from anywhere too: select it and press Alt+Shift+4. Another language is translated to English right away. For English, choose **Translate to Spanish**, or whichever language you've set. Enter then puts the translation in place of what you selected.

- **These are translated on your PC,** and nothing you translate is sent anywhere: Spanish, French, German, Italian, Portuguese, Dutch, Polish, Russian, Ukrainian, Turkish, Swedish and Greek. Each is a download of 36 to 65 MB, for both ways.
- **Type `translation`,** or go to **Extras** in Settings, to download and remove them. **Get the basic pack** gets the first five at once. With more than one, **Translate English to** sets where English goes when you don't say.
- Between two other languages it goes by way of English, which is a little less exact.
- The languages come straight from Mozilla, which makes them for Firefox. Spanish comes with Winnow's releases on GitHub.
- **30 more, like Japanese, Chinese, Arabic and Thai,** go through [the AI on this PC](#ai-on-this-pc), if you have one. How good that is depends on the language and the model, so Winnow marks it as less certain.
- **Any language** can also open in Google Translate, in your browser, once you press Enter. That does send Google your text.
- It's the same kind of translation Firefox does: good for understanding something and for everyday messages. It makes mistakes, so have someone check anything medical, legal or otherwise important.

## When something happens

Say what should happen and when, in one sentence:

- `volume 20 while steam is open` goes back when Steam closes
- `unmute discord when spotify closes` happens every time
- `next time i open chrome remind me to check my mail` happens once
- `mute when my headphones disconnect` is about a sound output

Type `rules` to see and delete them. An app counts as open while it has a window. `a game` stands for any game from Steam. Without rules, Winnow doesn't watch for any of this.

## System

Type `system` for how busy your processor, graphics card and memory are, how warm they are, how fast the fans turn and how full your drives are. It keeps up while it's open. `gpu temp` or `cpu usage` answers just that. Enter copies the number.

Windows doesn't know every number. The graphics card's temperature and fan come from its driver. For the processor's temperature, have MSI Afterburner running with that turned on under its monitoring: Winnow reads what it shares. Case fans aren't shown.

## Notes

For the small things you'd otherwise put on a scrap of paper. Type `note` and what to remember, and press Enter. `notes` shows them all, newest first. Type there to search them, or to add another. Shift+Enter starts a new line. The first line is the title.

Enter copies one, and Ctrl+P keeps it on top. Ctrl+K checks it off, edits it or deletes it. A deleted one waits in **Deleted notes**, at the end of the list, and can be put back for 30 days.

They're in a plain text file, `%APPDATA%\Winnow\notes.txt`, that you can open and change yourself. Each note starts on a line of its own, and more lines of the same note start with four spaces. They stay when you shut down.

Ask about them with `what did i note about the supplier`. That finds the notes by itself. With [an AI on this PC](#ai-on-this-pc), it can also answer from them, and shows which notes it used.

## News

Type `news` for the latest headlines. The first time, choose your sites: there are about twenty to pick from, and you can add any other site or blog that has a feed. Enter opens a headline in your browser.

Type a word to search the headlines, or ask for `tech news` or `news about nvidia` right away. Winnow gets them when you ask, and keeps them for ten minutes.

## AI on this PC

An optional download. Type `ai on this pc` to see which models your PC can run, and how well.

| Model | Download | Good for | Made by |
|---|---|---|---|
| [Qwen3.5 9B](https://huggingface.co/unsloth/Qwen3.5-9B-GGUF) | 5.7 GB | The best answers. Wants a graphics card with 8 GB | Alibaba, Apache 2.0 |
| [Qwen3.5 4B](https://huggingface.co/unsloth/Qwen3.5-4B-GGUF) | 2.7 GB | Half the size, and faster | Alibaba, Apache 2.0 |
| [Phi-4 mini](https://huggingface.co/unsloth/Phi-4-mini-instruct-GGUF) | 2.5 GB | Older PCs | Microsoft, MIT |

| Type | What it does |
|---|---|
| `ai why is the sky blue` | Asks it something |
| `ask ai` | Opens the chat, where it remembers what came before |
| `ai commands` | Everything it does with text you selected or copied |
| `sum up what i copied` | Also `fix this`, `make this friendlier`, `to-dos in this`, `what are they asking for?` |
| `what does this error mean` | Reads the window behind Winnow. Also `what's on my screen` and `ask about my screen …` |
| `sum up this page` | Reads the page in your browser. Also `ask about this page …` |
| `sum up report.pdf` | Reads a file. Ctrl+K on any file has **Sum it up** and **Ask about it** |
| `powershell to list big files` | Writes a command. `excel formula for …` writes a formula. Nothing is run |
| `reply to what i copied` | Asks what the reply should say, then drafts it. Enter pastes it, and nothing is sent by itself |
| `ask my notes when the rent is due` | Answers from your notes, and shows which ones |

When you use [text you've selected](#with-text-youve-selected), the same ones are in the list. The news page can sum up the headlines.

**With one press.** Give a command like **Fix the writing** a shortcut: type its name, press Ctrl+K, then **Set a shortcut**. Select text in any app and press it, and the fixed text takes its place. Ctrl+Z puts yours back.

**What it can read.** Only what you point it at, and only when you ask.

- **The window behind Winnow,** the way you see it. Small or fancy letters can come out wrong.
- **The page in your browser,** from the browser itself. That works for pages you're signed in to, and the website doesn't notice. If the browser doesn't show it, you can have Winnow read it from the website instead, which goes online.
- **Files:** text, Word, PowerPoint, OpenDocument, RTF, web pages and PDF. For a scanned PDF it reads the first 60 pages as pictures, which takes a while.

A long text is read in parts, and then put together. That takes longer, and details can get lost, so ask about the one thing you need.

**Other models.** At the bottom of `ai on this pc` you can add a `.gguf` file of your own. Models you have in [Ollama](https://ollama.com) show up there by themselves, except the ones that run in its cloud. With two or more, **For work on text** lets a small one do the quick things while the best one answers questions.

**Chats** are gone when Winnow quits. `how ai answers` has **Keep chats**, which keeps them until you delete them, encrypted for your Windows account. `your chats` finds them again.

**What it's told.** Press Ctrl+K on any answer, then **See what it was told**. That's everything it got, word for word. To change it:

- `how ai answers` sets the length, the format, and up to 500 letters about you and how you want your answers. That goes for questions. Commands on your text leave it out.
- Ctrl+K on an AI command, then **Change what it's told**. **Back to the original** is in the same menu.
- `add command` makes your own, like `turn {selection} into three short points`. `{clipboard}` and `{date}` work too, and `%s` is what you type after its name.

It only writes text: it can't run commands, open things or go online, and nothing you ask leaves your PC. It can also be wrong, so check what matters.

It loads when you ask something and gives its memory back five minutes later. When a game starts, that's right away. If you ask during a game, it works on the processor instead, slower, and leaves the graphics card alone.

The models run in [llama.cpp](https://github.com/ggml-org/llama.cpp) (MIT), a separate program that is only there while it's needed. Both are in `%LOCALAPPDATA%\Winnow\ai`, and removing the last model there removes everything.

## Weather

Type `weather`. The first time, choose your city by name or ZIP code, or turn on **Use my location**. After that you can ask things like `weather friday`, `weather at 5pm`, `will it rain tomorrow`, `do i need a jacket`, `when is sunset` or `weather this week`, and add any other place: `temperature in miami`.

**Use my location** asks Windows where your PC is when you ask about the weather, at most every half hour. It's off until you turn it on, and location has to be on in Windows too. On Wi-Fi it's usually right. A PC with a cable can be off by a town or more, so the place it found is always beside the forecast. The town's name comes from a list inside Winnow, so nobody is asked what's near you.

Forecasts come from [Open-Meteo.com](https://open-meteo.com) ([CC BY 4.0](https://creativecommons.org/licenses/by/4.0/)), only when you ask, and last twenty minutes. It gets the place, rounded to about a kilometer, and like any site it sees your internet address. Change the city or switch to Celsius under **Weather city** and **Weather units** in Settings. Don't rely on it for storm warnings.

## Clipboard

Type `clipboard` for the texts, pictures and files you copied. Enter pastes one where you were, and Ctrl+P pins it to the top. The whole of it is beside the list, with where it came from. Press Right to hide that, or to bring it back. Notes and Find files have the same. You can give it a shortcut in Settings, under **Commands**.

- **Only one kind:** type `links`, `emails`, `colors`, `files` or `pictures`, and more words to narrow it down
- **More with Ctrl+K:** open a link, give something a name to find it by, edit it before pasting, or copy the text in a picture. Text is always pasted without its formatting
- **Paste in order:** copy a name, an address and a phone number, then press one shortcut three times to paste each in turn. Type `paste in order` and press Enter to set the shortcut. Things you copied within a minute of each other belong together. It starts over after a minute, or when you copy something new
- **Forgetting:** type `forget` there for the last 15 minutes, hour or day. What you pinned stays
- **How long it stays:** until Winnow quits, unless you choose a day, a week or a month under **Keep what you copy**. What you pin always stays, except when that's set to **Off**.
- **By when and where:** `what did i copy yesterday`, `what did i copy from chrome`
- **What's left out:** password managers, and any app you turn on under **Apps to leave out**. Or press Ctrl+K on something you copied and choose **Never keep from** that app.
- **Where it is:** in `%APPDATA%\Winnow`, encrypted for your Windows account, and only if you keep it longer or pin something. Other people who use this PC can't read it, but programs that run as you could.

If you copy private things at work, like records of clients or patients, leave out the app they're in, or turn it off there.

## Snippets

Say it: `when i type ;addr write 214 Harbor Street`. From then on, `;addr` turns into that in any app.

- **More than one line:** copy the text, type `snippets`, choose **Add snippet** and then **Use what you copied**.
- **With a sign in front,** like `;addr`, it turns right away. Plain letters, like `omw`, wait for the space after them, so they don't go off inside other words.
- **Filled in for you:** `{date}`, `{time}`, `{clipboard}`, and `{cursor}` for where to go on typing.
- **To edit or delete one:** type `snippets`. Typing its letters in Winnow finds it too.
- **It doesn't work** in full-screen games, and in programs that run as administrator.
- They're saved as plain text with Winnow's settings, so don't put passwords in them.

## Window layouts

Part of **Scenes**, which is off until you open it under **Yours** in Settings.

Say where windows should go: `put chrome in the top right`, or several at once, like `chrome left two thirds, slack right third`.

- **Places:** left, right, `top half`, `bottom half`, the four corners, `left third`, `middle third`, `right third`, `left two thirds`, `right two thirds` and `middle`. Leave out the app and say `this` for the window you're in.
- **Save one:** arrange your windows and type `save this layout as work`. From then on, `work` opens those apps and puts each one back, on the monitor it was on.
- **It's a scene,** so the same word can change your sound, volume and dark mode too. Saving a layout under the name of a scene you have adds it to that one.
- `undo` puts the windows back where they were.

Games aren't saved in a layout, and Windows doesn't let Winnow move programs that run as administrator.

## Scenes

An extra: type `extras` and turn on **Scenes** first. If you made one before, it's on already.

A scene sets up everything for something with one word: HDR, refresh rate, sound output, volume, dark mode, the apps to open and [where their windows go](#window-layouts).

1. Set things the way you like them, type `scene` and choose **Add scene**.
2. Name it, and untick what it should leave alone.
3. From then on, type its name and press Enter. Type it again to put things back the way they were. Apps it opened stay open.

Ctrl+K on a scene edits, updates or deletes it. While editing, click a value, or press Left or Right, to change it.

## The bar

Winnow opens as a small bar in the middle of the screen. Start typing for results, or press Down, or scroll down over the bar, for everything: your pinned apps, and icons at the bottom for settings, power, all apps, sound, display and devices. Point at one and its name shows on the right. The arrow keys reach them too, past the last row.

The first row is search. The second has your pinned apps (a dot means it's open) and what's playing. Pins keep the order you give them, open or not. Drag one to move it.

Beside the clock, only the most important thing shows: a timer, messages you missed, a low battery, a new file or an update. A number says there's more. Click it for the list.

With **Replace the taskbar** on, open apps you haven't pinned follow in the same row. Drag one in among your pins to pin it there, or right-click it and choose **Pin**, which puts it after your other pins. In the full list, pins that aren't open are a row of icons above what's open.

When the row gets full, the song title makes way first and only the cover stays. Point at it for the title and the buttons. With even more apps, pins that aren't open wait behind a number like **+4**, which opens the full list.

**Come back to where you were:** close Winnow with Win, or click away, and it opens the way you left it for 90 seconds: the same page, text and row. Typing something new replaces the text. Once you've opened an app, pasted something or run a command, it starts clean. After a file, a news story, a bookmark or a screenshot, the list is still there, in case you need the next one. In Settings you can make that 20 seconds or 5 minutes, or turn it off. **Open on** there is for which screen Winnow opens on.

The bar opens out from the middle. If you'd rather have the search box stay where it is, set **When the list opens** to **Grow downward**.

Point at the music for shuffle, back, play, next and repeat, as far as the player allows them, or click the cover to go to the app. If that's a browser and it's playing in another tab, Winnow goes to that tab: in Zen and Firefox by itself, and in Chrome and Edge with **Find tabs in Chrome and Edge** on. Point at the line along the bottom to see the time, and click or drag it to jump. A small battery icon means something is running low: point at it to see what.

While something plays, the cover's colors wash down from the top. Turn that off with **Cover colors**.

**App icons** has two choices. **Match the cover** redraws them in the cover's color, or light or dark like your theme while nothing plays. With **Cover colors** off it's called **Match the theme**, and they're always light or dark. An icon with a loose white part gets a tile behind it, so you can see all of it and it matches the rest. **Original** leaves them as they are.

### With your open apps

- **An app needs you:** the dot under its icon turns orange and pulses, for the same reasons its taskbar button would flash. It goes away once you've looked. A card at the bottom of the screen also says which app it is, and which window, for six seconds. Click **Go there**, or right-click it to put it away. **Alerts stay for** makes that 3, 10 or 20 seconds, or **Until I look**, for this and for notifications. It waits until you leave a full-screen game or video, and stays away during Do not disturb. To never see it, turn off **Alert when an app needs you** in Settings.
- **Notifications:** off until you want them. Type `show notifications` and choose **On**, or **On, without the text** to only see which app it was. Each one comes up in the card at the bottom of the screen, for as long as **Alerts stay for** says, or while you point at it. Several from one app share a line, with a number. Point at it for the others, and to open or dismiss it. Right-click it for **Quiet for an hour**. Click it to go to the app. Winnow can't press the notification itself, so it opens the app rather than the exact message, and you answer there. During a full-screen game or video they wait until you're out of it, and during Do not disturb they don't come up at all.
  - **The ones you missed** are at the top of the full list, three at most, until you've opened the app. Right-click one to dismiss it, or all of them.
  - **Seeing everything twice?** Turn on **Hide Windows' own popups**. It unticks Windows' "Show notification banners" box for apps that send any, and ticks it again when you turn this off, quit Winnow or uninstall it. Alarms and Phone Link keep Windows' popups, for their buttons.
  - Winnow keeps notifications in memory only, and never sends them anywhere. If Windows doesn't let apps read them, Winnow says so and takes you to the right setting.
- **Recent files:** right-click an app in the bar for up to three things you last had open in it. Not every app keeps such a list.
- **Dropping something in an app:** start dragging it, press Win while you hold on to it, and rest it on the app's icon for a moment. Winnow makes way, the app comes to the front, and you drop it there. Let go too soon and nothing happens to it.
- **Side by side:** Ctrl+click two open apps, the left one first, then choose half and half, or which one is wider. Ctrl+click the first one again to change your mind.

- **Who's making noise:** right-click an app in the bar while it's playing something, and choose **Mute** for only that app. A muted app has a small speaker on its icon, so you know why it's quiet. Click that to hear it again.
- **How loud each app is:** right-click the song's cover. The top slider is your PC's main volume, and below it is one for each app that's making sound, like music under a game. Right-clicking an app that's playing has the same under **Volume**. Drag a slider, or scroll over it. A muted app can be heard again as soon as you move its slider.
- **New downloads:** with **Show new downloads** on, the newest file in Downloads, or your latest screenshot or recording, is in the bar the next time you open Winnow, if that's within a minute. After that it's gone from there, and the file itself stays where it is. Point at it for its name. Click it to open it, or drag it out. Drag it over an app's icon to bring that app forward first.
- **Keep on top:** right-click an app in the bar. Its window then stays above the others until you do it again, with a thin orange edge on Windows 11.
- **Reopen:** type `reopen` for the apps and folders you closed since Winnow started, or press Ctrl+Shift+T for the last one. That list is never saved.

### With text you've selected

Select something anywhere and press Alt+Shift+4. It lands in the search box, ready to ask Claude about, have Claude tidy up, calculate, convert, search the web with, or add to Todoist if you've connected that. Winnow copies it for a moment to get it, then puts back the text you had copied before. An image you had copied can't be put back.

Text you paste into Winnow gets the same choices. Nothing goes to Claude or Google until you choose it.

### Browser tabs

From three letters on, the tabs you have open in Zen, Firefox, LibreWolf, Waterfox and Floorp are in the results too: pinned ones, Essentials, ones that aren't loaded, and ones in folders and in other Zen spaces. Search by title, by a name you gave the tab, by site or by folder. Enter goes there. For that, Winnow types the tab's address in the browser's address bar for a moment, so don't type during that second or two.

Winnow gets them from the list of open tabs those browsers keep on your PC, so the browser itself doesn't notice. A new tab can take up to 15 seconds to get in that list, and tabs in private windows aren't in it. **Find tabs in Zen and Firefox** in Settings turns this off.

A bookmark, or a link you added yourself, goes to its tab when that page is open already, and opens it otherwise. Ctrl+K on a bookmark has **Open in a new tab**. This works in Zen, Firefox, LibreWolf, Waterfox and Floorp.

For Chrome, Edge, Brave, Vivaldi, Opera and Arc, turn on **Find tabs in Chrome and Edge**. That's off by default, because they do some extra work once another app reads their windows.

### Bookmarks

From three letters on, your bookmarks are in the results too, from Chrome, Edge, Brave, Vivaldi, Opera, Firefox, Zen, LibreWolf and Waterfox. Winnow only reads them, and they never leave your PC. Type a folder's name for the bookmarks right inside it. In Firefox and its relatives, Winnow reads a copy that it makes for a moment and deletes right after. **Find bookmarks** in Settings turns this off.

## Without a taskbar

Turn on **Replace the taskbar** in Settings, and Windows' own taskbar goes away completely.

- Open apps sit in the same row as your pins, with a dot under them.
- Point at an app that has several windows to pick one, or to close one.
- Press Down for every open window. The one you used before this one is first, so Win, Down, Enter goes back and forth.
- The date and time are at the top right.
- Point at the bar, and the arrow beside them shows the tray's icons. Click and right-click them like you're used to. Drag the ones you always want to see to the right of the arrow, and drag them there to sort them. Drag one back over the arrow to unpin it. Or search for the app: its tray icon is in the results too, and Ctrl+P or a right-click hides it from the clock or keeps it there. That's apart from pinning the app.
- When there are many behind the arrow, **+12** or so at the end lists all of them by name. Typing `tray` does that too, and there you can pin with Ctrl+P and sort by dragging or with Ctrl+Up and Ctrl+Down. You can also drag the ones behind the arrow into another order.
- Sound, network and battery belong to the taskbar itself, so they aren't there. If you need it for a moment, type `taskbar` and choose **Show the taskbar**. It stays until the next time you open Winnow.
- Right-click an app in the bar to pin, move or quit it. **More** has the rest, like uninstalling it. To quit one that runs as administrator, Windows asks you first.

Turning it off brings the taskbar back. So does quitting Winnow, though it's then tucked away until you push the mouse against the edge of the screen. Uninstalling Winnow undoes that too.

If Winnow is ever ended from Task Manager or by a crash, the taskbar and Winnow both come back by themselves. A second small Winnow in Task Manager takes care of that, and it's only there while this setting is on. To close Winnow for good, choose **Quit Winnow** in Settings, under **Winnow**. Ending it twice within a minute works too, and then only the taskbar comes back.

## The Start button

In Settings, **Start button** can open Winnow instead of Start. Choose **Opens Winnow, with its icon** to also put Winnow's icon over the Windows logo. It comes in light and dark, to match your taskbar. Nothing in Windows is changed: the icon sits on top, and it's gone when Winnow is. Right-click still opens the Windows menu.

## Back up and restore

Type `back up settings` to save your setup in one file: settings, pins, commands, snippets, scenes, rules and reminders that repeat. Turn on **Include my notes** to add those. What you copied and your Todoist key are never in it.

On the other PC, type `restore settings` and choose the file. Winnow shows what's in it first, and what isn't on that PC, like an app you pinned. Then it starts again with that setup. Your notes there stay, and new ones are added.

**Go back to the setup before that**, on the same page, undoes it. Sound outputs and refresh rates in a scene are skipped where they don't exist.

It's a copy, so later changes don't follow by themselves. Anyone who opens the file can read what's in it, and commands in it can start programs, so only use a file you made yourself.

## Updates

They arrive by themselves, and nothing is installed until you say so. When one is ready, press the download icon in the bar, or **Update to** in Settings, and Winnow restarts with it. To look for one yourself, type `updates` and choose **Check for updates**. You can close Winnow while it updates: the bar shows how far it is, and Winnow opens again when it's done.

Each new version is a test version first, and comes to everyone once it has proven itself. To be among the first, turn on **Get test versions** in Settings, under **Winnow**. If one misbehaves, type `report a problem`.

Winnow used to be called Tap Launcher. Updating from it keeps your settings, pins, scenes and shortcuts.

## Good to know

- In full-screen games the Windows key is left to Windows, unless you change that in Settings.
- Winnow's animations follow Windows' own **Animation effects** switch.
- The Windows key opens Winnow over programs that run as administrator too, without Winnow needing those rights. If one of those fills the whole screen, like some games, the key is left to Windows. To have the Start button on the taskbar open Winnow as well, set **Start button** to **Opens Winnow** in Settings. Ctrl+Esc still opens Start.
- Brightness and HDR appear only when the monitor supports them. Battery levels appear only for devices that report them.
- Too many files in the results, or too few? Type `files in results`. **Only close matches** shows files whose name starts with what you typed or has it as a whole word, and that aren't far down in your own folders. **Show more** also looks in the middle of names and in the folders apps keep for themselves, and takes a bit longer. **Off** leaves files to the **Find files** command
- File results come from Windows' own search index. Files inside folders that developer tools fill, like `node_modules` and `.git`, are left out. Files with names only a program would give, and what's inside coding and game projects, need more of their name typed. Your own folders come first.
- **All apps** lists everything from A to Z. Type to narrow it down, or click a letter at the side to jump.
- **Speakers and headsets** come up by name when you search: type `speakers`, `headset` or `a50` and press Enter to send the sound there. A name you gave them under **Sound** works too.
- **Devices** connects and disconnects Bluetooth headphones and speakers. Controllers, mice and keyboards connect by themselves when you turn them on, so Windows offers no button for them. Winnow tells you when something is at 15% or less.
- **Devices** also shows wireless gear that uses its own USB receiver or base: Astro A50, GameSir Cyclone 2 and G7 Pro, many MCHOSE, Logitech and Razer mice, and wireless keyboards from Logitech and Razer. If [Battery Hub](https://github.com/DORON177/Battery-Hub) is running, Winnow shows what it reads instead, which covers many more, and leaves the alerts to it.
- **Quit** closes an app's windows the normal way, so it can still ask about unsaved work. Apps that only hide in the tray when you do that, like Discord, are ended a few seconds later.
- Uninstalling runs the app's own uninstaller, after a second press.
- It learns. Pick the same thing twice for the same letters and it goes first from then on. That stays on your PC, and you can have it forgotten in Settings, under **Winnow**.
- A new refresh rate asks to be kept, and goes back by itself after 15 seconds if you don't answer.
- **Clipboard history** is explained [above](#clipboard).
- It goes online for four things: looking for a new version here every four hours and downloading it (not during full-screen games, or on connections Windows marks as metered), getting exchange rates once you type a currency, downloading what it needs to translate if you ask for that, and adding a task to Todoist when you ask it to. Everything else opens in your browser or the app itself. Your Todoist key is kept encrypted for your Windows account.
- Settings and a log are in `%APPDATA%\Winnow`.

## Build

With the .NET 10 SDK: `dotnet build src`. To release, raise the version in `src/Winnow.csproj` and push to `main`. GitHub builds the installer and publishes the release, and the app finds it from there.

The icon and pictures come from `python assets/draw.py`.
