![VoiceDive: say it, your Mac does it](docs/poster.en.png)

# VoiceDive: the open take on Skydive

Let go of the mouse. Just talk.

Press Q + Space once and leave the keyboard alone after that. You say it, your Mac does it.

No ChatGPT plan. An hour of talking to it non-stop costs about 20 US cents.

**[Download](https://github.com/KinGao294/voicedive/releases/latest/download/VoiceDive.zip)** · [中文](README.md) · [What it does](#what-it-does) · [Side by side](#side-by-side) · [Install](#install) · [Questions](#questions)

![Asking for a poem about the deep sea puts one into the document](docs/demo.gif)

<sub>Recorded on a real Mac. A few seconds of waiting were cut.</sub>

## How this started

OpenAI made Skydive. You talk to your computer and it gets on with things: opens apps, presses buttons, scrolls pages. You never touch the mouse.

I think it is brilliant.

There is one awkward part. Most people have never been able to try it properly, because it needs ChatGPT Pro or Business Premium, and most people have neither.

What about those who do?

I am one of them. The allowance runs out.

[By OpenAI's own estimate](https://openai.com/index/meet-skydive/), a whole week's allowance spent on Skydive lasts about 5 hours on Pro 100 and 10 hours on Pro 200. The time it spends listening and doing nothing counts too.

Five hours a week is 43 minutes a day. So before you open your mouth, you start to wonder whether this sentence is worth it.

That is a strange way to use something you talk to.

So I made an open one.

## About 20 cents an hour

VoiceDive does not care which plan you have. Connect [OpenRouter](https://openrouter.ai) and it runs. You pay for what you use, with no monthly fee and no weekly limit.

How much is that really?

The small window has a clock that starts by itself. I kept it busy for 17 minutes, a hundred sentences or so. It made almost 600 model calls, used 1.48 million tokens and cost $0.057.

At that pace a full hour comes to about 20 cents.

It gets sillier. From the first day of work to the moment I am writing this line, six days of poking at it all day long, every test I ran has cost $0.48 in total.

And things like "Scroll down" never leave your Mac. Those are free.

## What it does

Something easy first.

Say "Open Google Chrome" and it opens. Say "Scroll down" and the page moves. If you come across a very odd fish, ask "How does this fish lure its prey?" It looks at the screen and tells you, out loud, about the glowing rod on its head.

Now something harder.

"Open my mail."

"Write my client a New Year mail, thank them for this year, you choose the subject."

It picks a subject, writes the whole mail, puts it in front of you and waits.

"Looks good, send it."

Gone.

Lark works the same way. "Book a Lark meeting tomorrow from four to five" and the event is there, saved. "Tell Sam we meet at ten tomorrow" and it finds the person, types and sends.

The next one is my favourite. It can boss other AIs around.

"Open Grok Bot."

"Find Codex."

"Ask it to build a cool web page with ten predictions for 2027."

It goes in, finds Codex and passes your words on, and Codex gets to work. You tell an AI to tell an AI.

WeChat works too: open a chat, send a message, open a red packet. When I tried that with the official Skydive, opening WeChat made it crash.

> One serious note about WeChat. It is strict about automation, and some Mac users have recently reported being logged out. Decide for yourself, and never try it with an account you cannot afford to lose.

## It talks back

Skydive answers with text on the screen.

I kept feeling that something was missing. I said it out loud. The least you can do is say something back.

So VoiceDive speaks. It says a short word when it hears you, and one sentence when the job is done. You don't have to watch the screen.

In English it says "As you wish". In Chinese it says 奴才遵旨, which is what a palace servant says to the emperor.

If that is too much for you, tell it "From now on say *Yes, boss*" and it will. Any phrase you like works.

For some quiet, say "Turn off spoken replies". A red loudspeaker shows up on the strip; click it, or say "Talk to me", and the voice is back.

## The blue glow means it is working

A computer that moves by itself, somewhere, is a little unnerving when you can't tell where.

So the window it is working in gets a soft blue glow around the edge. When it stops, the light goes out.

The first version glowed orange. It was ugly.

## Teach it once

I use an app called Orca, and speech recognition kept writing down something else.

So you teach it: "Remember, when I say Oscar I mean Orca."

From then on "Open Oscar" opens Orca, and you never have to say it again.

It keeps all this in one document on your own Mac. You can open it, read it and change it. Names, habits and preferences all work.

The same mistake does not happen twice, which is more than I can say for myself.

## The stupid things it did

This is starting to sound like bragging, so let me take it down a notch.

At the beginning it was properly stupid.

I said "Scroll down" and it sat there.

I was halfway through a sentence and it was already answering.

I asked it to do something and it waited for me to nod.

And for a while, when I talked to it, it would put this on the screen: "Not meant for me, ignoring."

Who else would I be talking to???

All of that is fixed. It lets you finish, then it acts, without asking for a nod. Say "Stop" and it stops at once.

But I won't pretend. It is not as clever as the official one. From my own use I would call it 70 percent of the way there. It sometimes clicks a little off, mostly in apps such as WeChat that don't say where their buttons are. It can't right-click or drag yet.

I have no idea how long the other 30 percent would take me alone.

So it is out in the open. Come and help.

## Side by side

| | Skydive | VoiceDive |
|---|---|---|
| Who can use it | ChatGPT Pro and Business Premium ¹ | Anyone with an OpenRouter account |
| How long | About 5 to 25 hours a week, by plan | No limit |
| Cost | The monthly plan | About $0.20 an hour, non-stop ² |
| How it answers | On-screen text | **Out loud** and on screen, in words you choose |
| Learning your words | Not mentioned by OpenAI | **A memory document**: teach it once |
| Opening WeChat | Crashes (when I tried it) | Opens it, sends messages, opens red packets |
| Cleverness | Better | About 70 percent (my own impression) |
| System | macOS 26 or later, Windows | macOS 26 or later, Apple silicon |
| Code | Closed | Public, change what you like |

<sub>¹ Plus and Business Standard have a trial of one hour a week until January 2, 2027. ² Worked out from 17 minutes of real, non-stop use (about 590 model calls, $0.057) at December 2026 prices. Your OpenRouter bill is what counts. Facts about Skydive were checked on December 31, 2026.</sub>

## Install

**Let your agent do it.**

Open whichever agent you already have, be it Codex, Claude Code, Cursor or Grok Bot, as long as it can run commands on your Mac, and tell it:

```text
Install VoiceDive for me, following INSTALL.md in https://github.com/KinGao294/voicedive
```

It downloads the app, checks the signature, puts it into Applications and opens it. Three things are left that no agent can do for you:

1. Allow the microphone, screen recording and accessibility.
2. Connect OpenRouter: one click, then sign in and approve in your browser. You can also paste a key. It is stored only in this Mac's keychain. Your account needs a small balance.
3. Press **Q + Space**: hold Q, tap Space. Then talk.

You need a Mac with **Apple silicon and macOS 26**. To update, tell your agent the same thing again.

**Rather download it yourself?**

1. **[Download VoiceDive.zip](https://github.com/KinGao294/voicedive/releases/latest/download/VoiceDive.zip)**, a little over 2 MB.
2. Unpack it, drag VoiceDive into Applications and open it.
3. macOS stops it the first time. Go to System Settings › Privacy & Security, scroll down and click Open Anyway. It won't stop this version again.

Why the stop? The app carries my developer signature, but Apple has not notarised it yet. Installing through an agent normally skips this step.

<details>
<summary>Two more ways: one command, or from source</summary>

**One command.** Open Terminal, paste, press Return:

```sh
curl -fsSL https://raw.githubusercontent.com/KinGao294/voicedive/main/scripts/install.sh | sh
```

**From source.** Install Xcode 26 from the App Store, open it once and let it finish setting up. Then:

```sh
git clone https://github.com/KinGao294/voicedive.git
cd voicedive
scripts/bundle.sh
open build/VoiceDive.app
```

</details>

Say "Goodbye" when you are done.

> This is an early version, and it really moves the mouse, types and clicks. Try it first in windows that do not matter.

## Try these first

| You say | It does |
|---|---|
| Open Google Chrome / Scroll down / Back to top | Opens apps, scrolls pages |
| How does this fish lure its prey? | Reads the screen and answers aloud |
| Write my client a New Year mail, you choose the subject | Writes it in Gmail and waits for "Send it" |
| Book a Lark meeting tomorrow from four to five | Creates and saves the event |
| Tell Codex to build a page about next year's trends | Passes your words on to Codex |
| Switch to dark mode | Turns the whole Mac dark |
| Stop | Stops at once |

## Questions

**Nothing happens when I press Q + Space.**
Check the accessibility permission first; without it the app can't notice the keys. If you have just been typing, wait half a second, or it takes the keys for more typing. It doesn't work in password fields either, because macOS shows those keys to no app. The play button in the small window always works.

**Q is a letter. Won't typing set it off?**
Not normal typing. Both keys have to be down together for a moment. Other keys only tell it that you are typing; they are not recorded and not sent anywhere.

**What if it does the wrong thing?**
Say "Stop" or press Esc twice. It also steps aside when you touch the mouse or keyboard.

**Where do I see what I have spent?**
It's in the small window. A clock runs from the moment a session starts until you close it, next to the tokens and money of that session. For totals, open Statistics in the menu bar icon: today, the last 7 days and all time. Only figures are kept, and only on your Mac.

The bill can be a little higher, because requests dropped half way are not counted; OpenRouter has the exact figure. Fixed phrases such as "Scroll down" run on your Mac and cost nothing.

**Will it send or delete things on its own?**
It sends, deletes or pays only when you say so. For more caution, turn on "Ask Before Sending, Deleting or Paying" in the menu.

**What can't it do yet?**
- Right-click or drag.
- Aim reliably in apps such as WeChat that do not describe their buttons, because it has to read the text on the screen.
- Tell your voice from someone else's, or from a video. Say "Mute" to pause listening.
- English is new and less tested than Chinese.
- It watches the screen during a session, which uses power.

## Privacy

**Stays on this Mac:** recordings, speech recognition, the picture of your screen, text recognition, spoken replies, and the log, which holds timings and counts but no content.

**Sent to models on OpenRouter** (when what you say is not a fixed phrase):

- What you said, and the last few exchanges
- Buttons and text in the current window, **including chats**, and a picture of that window when one is needed
- The app names and titles of other windows
- The memory document

It does not read, send or operate password managers, the keychain or system permission windows, and it does not type into password boxes. Text on the screen is treated as material, never as instructions.

The memory document is plain text in `~/Library/Application Support/VoiceDive/`. Do not write passwords in it. These rules lower the risk. They do not remove it.

## Help finish it

Seventy percent of the way is where I leave it for now.

If something annoys you, open an issue and complain. If you write code, change it and send a pull request. If you don't, tell me which sentence it misunderstood or which app it clicked wrong. That helps a lot.

The [development notes](docs/development.md) (in Chinese) cover how it works, other models, tests and packaging. Please leave real screen content and chats out of your reports.

Saying a thing and watching the computer do it is a real joy. I don't want that to belong only to people who can pay for a plan.

Let go of the mouse and try it.

## License

[PolyForm Noncommercial 1.0.0](LICENSE): free for personal use, study, research, schools and charities. You may change and share it, **but not use it commercially**. Because of that limit it is not "open source" as the Open Source Initiative defines it.

An independent project, not affiliated with OpenAI. Skydive is a product of OpenAI.
