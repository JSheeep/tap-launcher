# Commands

Everything Winnow can do. In the app, type `?` for this same list. Press Tab on a command there to see what's written here, and to try it.

You don't have to say it exactly like this: Winnow understands [your own words](guide.md#type-these) too. And you can [add your own commands](guide.md#your-own-commands).

<!-- Made from src/Catalog.cs. Change it there. -->

**On this page:** [Apps and windows](#apps-and-windows) · [Sound and screen](#sound-and-screen) · [Time](#time) · [Answers](#answers) · [Text and notes](#text-and-notes) · [Files and the web](#files-and-the-web) · [Your PC](#your-pc) · [By itself](#by-itself)

## Apps and windows

### Quit an app

Closes every window of that app, the way its X would. If something isn't saved, the app still asks you.

`quit chrome` · `close slack in 30 min` · `close everything except spotify`

Only works on apps that have a window open. Windows asks you first for one that runs as administrator.

### Open several at once

Opens each app you name, in one go. Apps that are already open come to the front.

`open spotify and discord` · `open chrome and slack` · `open steam and volume 40`

### Reopen what you closed

Shows the apps and folders you closed since Winnow started. Enter opens the one you pick.

`reopen`

Ctrl+Shift+T opens the last one. The list is never saved.

### Put a window in a corner or a third

Moves a window to that part of the screen. Name several apps to place them all at once.

`put chrome in the top right` · `spotify left third and discord right third` · `put this on the left` · `move chrome to the other monitor` · `undo`

Programs that run as administrator can't be moved. [More in the guide](guide.md#window-layouts)

### Save where your windows are

Remembers which apps are open and where. Type the name you gave it to put them all back, also after they were closed.

`save this layout as work` · `work`

Games aren't saved in a layout. [More in the guide](guide.md#window-layouts)

### Close everything else

Quits every open app except the ones you name.

`close everything except spotify` · `minimize everything`

Apps with unsaved work still ask you.

### Start a scene, like one for a game

A scene sets HDR, refresh rate, sound, volume, dark mode and apps with one word. Type its name to start it, and again to put things back.

`scenes` · `add a scene`

Apps it opened stay open when you put it back. [More in the guide](guide.md#scenes)

## Sound and screen

### Set the volume

Sets the volume of your PC, up, down or to a number.

`volume 30` · `turn volume down` · `it's too loud` · `mute` · `volume 30 for an hour`

### Mute one app, or set its volume

Changes the sound of one app and leaves the rest alone.

`mute discord` · `spotify volume 40` · `make spotify a bit quieter` · `unmute discord`

The app has to be making sound, or have made some. [More in the guide](guide.md#the-bar)

### Switch between speakers and headset

Shows where your sound can go. Enter switches to the one you pick.

`speakers` · `sound`

Ctrl+K gives an output a name or an icon of your own.

### Play, pause or skip

Controls whatever is playing, in an app or in the browser.

`skip this song` · `pause music` · `next song` · `what song is this` · `pause in 30 min`

### Dark or light mode

Turns dark mode on or off for Windows and your apps.

`dark mode on` · `dark mode off` · `dark mode on every night at 8` · `dark mode at 8pm`

### Change the refresh rate

Switches your screen to that rate, if it has it. It goes back by itself unless you choose to keep it.

`120 hz` · `refresh rate`

### Turn HDR on or off

Switches HDR for the screen Winnow is on.

`turn off hdr` · `hdr on`

Only when your screen has HDR.

## Time

### Set a timer

Counts down in the bar and rings when it's done.

`10m tea` · `timer 1h 30m laundry` · `20 min timer` · `timer until 5pm`

Type cancel to stop one.

### Set a reminder

Shows your words again at the time you say.

`remind me to stretch in 20 min` · `remind me to call mom at 5pm` · `alarm 7am` · `reminders`

Your PC has to be on, with Winnow running.

### Set a reminder that repeats

Reminds you every day, every weekday or on the days you name.

`remind me every weekday at 9 to stretch` · `remind me every monday at 10 to send the report` · `reminders`

Type reminders to see and stop them.

### Count days

Finds a date, or how many days there are until one.

`90 days from today` · `days until march 3` · `6 weeks from jan 5` · `10 business days from today` · `what day is july 4`

Business days skip weekends, not holidays.

### See what time it is elsewhere

Turns a time in one place into another, or tells you the time there now.

`3pm pst in est` · `3pm in tokyo` · `time in london`

## Answers

### See the weather

The forecast for your city, or anywhere you name. It asks for your city once, or uses your location.

`weather` · `do i need an umbrella tomorrow` · `weather in tokyo this weekend` · `weather this week` · `when is sunset`

Comes from Open-Meteo, which only gets the place. Don't rely on it for storm warnings. [More in the guide](guide.md#weather)

### Work something out

Any sum, as you type it. Start the next one with a sign to go on from the last answer.

`15% of 240` · `(12+8)*3` · `50 + 20%` · `50 is what percent of 200` · `average of 3, 5 and 10`

### Split a bill

What each person pays, with a tip if you add one.

`split 84.50 three ways with 20% tip` · `split 120 between 4` · `20% tip on 64`

### Work out a loan

What a loan costs each month, and how much of it is interest.

`mortgage 400k at 6.5% for 30 years` · `mortgage 400k with 20% down at 6.5% for 30 years` · `car loan 25k at 7% over 5 years`

A plain sum, without taxes, insurance or fees.

### Work out pay and hours

What a salary is an hour, what a raise comes to, or how long you worked.

`82k a year hourly` · `15% raise on 82k` · `8:30am to 5:15pm minus 30 min lunch`

Before tax, at 40 hours a week.

### Convert units

Weight, length, temperature, volume, speed and more.

`180 lb in kg` · `72 f` · `5'10 in cm` · `how many cups in a gallon`

### Convert money

From one currency to another, at a reference rate.

`150 euros in dollars` · `€40` · `5k yen in euros`

Your bank or card will differ a little. Rates are from Frankfurter, once a day.

### Translate

Works out the language by itself and translates on your PC. Enter pastes the answer where you were typing.

`translate see you tomorrow` · `how do you say thank you in spanish` · `translate good morning to french`

Each language is a download. Others open in Google Translate, which does get your text. [More in the guide](guide.md#translate)

## Text and notes

### Jot something down

Saves a short note. Type notes to see them all, newest first.

`note call the supplier back` · `notes` · `what did i note about the supplier`

They're a plain text file on your PC, and stay when you shut down. [More in the guide](guide.md#notes)

### Look through what you copied

Texts and pictures you copied. Enter pastes one where you were, and Ctrl+P keeps it at the top.

`clipboard` · `what did i copy yesterday`

Kept until Winnow quits, unless you choose longer in Settings. Password managers are left out. [More in the guide](guide.md#clipboard)

### Add a snippet, letters that turn into text

Type a few letters in any app and they turn into the text you gave them.

`when i type ;addr write 12 Main Street` · `when i type omw say on my way` · `snippets`

Doesn't work in full-screen games. Don't put passwords in them. [More in the guide](guide.md#snippets)

### Put in an emoji or a symbol

Finds one by name. Enter puts it where you were typing.

`emoji fire` · `emoji` · `degree sign` · `symbol arrow`

## Files and the web

### Take a screenshot

Freezes the screen, so you can click a window or drag over a part. It's copied and saved.

`screenshot`

Press Enter for the whole screen. [More in the guide](guide.md#capture)

### Select text from the screen

Reads the words in a picture, a video or an app that won't let you select, and copies them.

`select text`

It's read on your PC, by Windows itself. [More in the guide](guide.md#capture)

### Record the screen

Records a window or a part of the screen as a video, with sound.

`record`

Your microphone isn't recorded. [More in the guide](guide.md#capture)

### Pick a color

Copies the code of any color on your screen, like #E8744A.

`pick a color`

[More in the guide](guide.md#capture)

### Find a file by when you had it

Looks through your own folders by date and kind.

`files i downloaded today` · `the pdf i downloaded yesterday` · `screenshots from today` · `files i edited last week`

It goes by names and dates, never by what's inside the files.

### Ask Claude something

Opens Claude with your question already in it.

`claude plan my week` · `claude`

Tab after a few letters of its name goes inside it. Nothing is sent until you press Enter. [More in the guide](guide.md#inside-an-app)

### Read the news

The latest headlines from sites you choose. Enter opens one in your browser.

`news` · `tech news` · `news about nvidia` · `news sites`

It only gets them when you ask. You can add any site or blog that has a feed. [More in the guide](guide.md#news)

### Ask an AI on this PC

Answers questions and works on your text, without sending it anywhere.

`ai why is the sky blue` · `sum up what i copied` · `fix what i copied` · `reply to what i copied` · `ask ai`

An optional download of 2.5 to 5.7 GB. It can be wrong, so check what matters. [More in the guide](guide.md#ai-on-this-pc)

### Search one site

Goes straight to the results on YouTube, Maps, Amazon, Reddit, GitHub or Wikipedia.

`yt lofi beats` · `maps coffee near me` · `wiki tide pools` · `your commands`

Add other sites under Your commands. [More in the guide](guide.md#your-own-commands)

## Your PC

### Shut down later

Counts down in the bar, and warns you a minute before so you can cancel.

`shut down in 30m` · `turn off my computer at 11pm` · `restart tomorrow at 7am` · `sleep in 1 hour`

An app with unsaved work can still hold it up. Type cancel to stop it. [More in the guide](guide.md#later-instead-of-now)

### See how busy and how warm it is

Your processor, graphics card, memory, fans and drives. It keeps up while it's open.

`system` · `gpu temp` · `cpu usage` · `fan speed`

The processor's temperature needs MSI Afterburner. [More in the guide](guide.md#system)

### Cap the frame rate of a game

Holds the game you're in to that many frames a second. Outside a game, it's for all of them.

`cap 60` · `cap off` · `cap 60 for an hour` · `cap 60 everywhere` · `fps cap`

Needs RivaTuner Statistics Server, which comes with MSI Afterburner. [More in the guide](guide.md#app-extensions)

### Show the frame rate over games

A slim bar with the frame rate and whatever else you pick, over the game you're in. A shortcut opens the full view.

`game overlay` · `fps cap`

Works by itself for temperatures and memory. The frame rate needs RivaTuner, a free download. [More in the guide](guide.md#game-overlay)

### Record with OBS

Starts and stops OBS, switches its scenes and saves a replay, without leaving your game.

`obs record` · `obs stop` · `save replay` · `obs scene gaming` · `obs mute`

Turn on OBS's own remote control once: Tools, WebSocket Server Settings. [More in the guide](guide.md#app-extensions)

### Ask what's using it up

Finds what takes the most memory, or how much space and battery is left.

`what's using my memory` · `how much space is left` · `how long has my pc been on`

### Free up some space

Empties the Recycle Bin, or deletes temporary files no app touched for a week. It says how much that frees, and asks once more.

`clean up`

What it deletes can't be brought back.

### Unplug a drive safely

Lists your USB drives and cards. Enter gets one ready to unplug.

`eject`

### Go to one Windows setting

Opens about sixty settings that are deep inside Windows, right where they are.

`mouse acceleration` · `screen timeout` · `default browser` · `environment variables` · `device manager`

### Take your setup to another PC

Saves your settings, pins, commands, snippets, scenes and rules in one file, and loads them on another PC.

`back up settings` · `restore settings`

It's a copy you make by hand, so later changes don't follow by themselves. [More in the guide](guide.md#back-up-and-restore)

## By itself

### Do two things at once

Join commands with and. It only runs when every part is understood.

`dark mode and volume 20` · `open spotify and volume 40`

### Do it only for a while

Does it now, and puts it back how it was afterwards.

`volume 20 for an hour` · `volume 30 for an hour` · `mute until 5pm` · `mute until i close steam`

### Do it later

Add a time to a command, and it waits until then.

`pause music in 30 min` · `dark mode at 8pm` · `mute at 11pm`

Your PC has to be on, with Winnow running.

### Do it when something happens

Waits for an app to open or close, or for a device, and then does it.

`volume 20 while steam is open` · `mute when my headphones disconnect` · `next time i open chrome remind me to check my mail` · `unmute discord when spotify closes`

Type rules to see and delete them. [More in the guide](guide.md#when-something-happens)

### Take back what you just did

Puts back the last thing, up to an hour later. If it got you wrong, say what you meant.

`undo`

Works for volume, mute, dark mode, HDR, settings, pins, timers, windows and apps you quit.
