# Privacy

Winnow has no account, no ads and no tracking. Its maker gets nothing about you or your PC, and there's no Winnow server.

## What stays on your PC

Everything Winnow keeps is in `%APPDATA%\Winnow`: your settings, commands, snippets and notes, what you pick most, and a log of errors. What you copied is only in memory, unless you choose to keep it longer or pin it. Then it's encrypted for your Windows account.

Once you've opened the Screenshots page, Winnow reads the words in your screenshots on your PC, so you can find them. Those are encrypted for your Windows account too. Turn off **Find screenshots by their words** in Settings to stop that and delete them.

Winnow reads your bookmarks, the open tabs in Zen and Firefox, and, if you turn that on, tabs in other browsers and your notifications. It uses them to show them to you, and never sends them anywhere.

It listens to the keyboard to notice the Windows key and your own shortcuts. If you make snippets, it also keeps the last few letters you typed in memory, to spot them.

## When it goes online

| When | Where | What it sends |
|---|---|---|
| Every four hours, to look for a new version | GitHub | Nothing about you. Turn it off in Settings, **More**, **Updates** |
| You download a language | GitHub or Mozilla | Which language |
| You type a currency | Frankfurter | Nothing about the amount: it gets the whole list of rates, at most once a day |
| You ask about the weather, or look up a city | Open-Meteo | The place you typed, or your city, rounded to about a kilometer |
| You turned on **Use my location**, and ask about the weather | Windows' location service, then Open-Meteo | Windows finds your location its own way. Open-Meteo gets it rounded to about a kilometer |
| You open the news | The sites you chose | Nothing about you: only that their headlines were asked for, and once their icon |
| You choose **Read it from the website** for a page your browser didn't show | That website | The same as when you open the page, without your sign-in |
| You download an AI model | Hugging Face, and GitHub for the program that runs it | Which model |
| You add a task to Todoist | Todoist | The task, with the key you gave |
| You search the web, or ask Claude, ChatGPT or another service | Your browser or that app | What you typed |

Like any website, these see your internet address. They have their own privacy policies: [GitHub](https://docs.github.com/en/site-policy/privacy-policies/github-general-privacy-statement), [Mozilla](https://www.mozilla.org/privacy/), [Frankfurter](https://frankfurter.dev), [Open-Meteo](https://open-meteo.com/en/terms), [Todoist](https://doist.com/privacy), [Hugging Face](https://huggingface.co/privacy).

Winnow talks to OBS on your own PC only, with the password OBS keeps there. The game overlay reads what RivaTuner and MSI Afterburner measure, and keeps none of it.

The AI on this PC never goes online, and a model in Ollama is only used when it runs on this PC. What you ask it, and its answers, are only in memory until Winnow quits. If you turn on **Keep chats**, they're in a file on this PC, encrypted for your Windows account, until you delete them. It reads a window, a page in your browser or a file only when you ask for that, and doesn't keep what it read unless you keep the chat. What you write about yourself for it, and the instructions you change, are in Winnow's settings on this PC.

Nothing you type is sent anywhere to understand it. Winnow does that with fixed rules on your PC.

## Reports

**Report a problem** opens a form on GitHub in your browser. Nothing is sent until you send it there, and anyone can read it.

## Removing it

Uninstall Winnow in Windows Settings. Your settings stay in `%APPDATA%\Winnow`, in case you come back. Delete that folder to remove them too.
