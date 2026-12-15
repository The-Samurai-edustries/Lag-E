# Lag-E

**What's using my internet, and why did it just get slow?** Lag-E sits open while you play or work, watches your
connection every second, and tells you in plain words what happened: a program hogging the line, your PC flat out,
your router or Wi-Fi, your internet company, or something farther out.

![Lag-E's Now tab: verdict on top, speed and ping graph, who's using the net, and what happened](docs/now.png)

*(All screenshots use made-up data.)*

## Download
Grab **`Lag-E-x.y.z.zip`** from the [latest release](../../releases/latest) (not "Source code"), unzip it anywhere and
open `Lag-E.exe`. Nothing to install.

- Windows 10 or 11, 64-bit. Uses .NET Framework 4.8, which Windows already has.
- Windows asks for admin when it starts: press **Yes**. That's how it sees which program uses the net.
- It isn't code-signed (that costs money), so Windows may say it doesn't know the program: **More info**, then **Run anyway**.

## How to use it
1. Open it and press Yes. Leave it open. Minimizing is fine; closing it stops it.
2. Top line = what's going on. Bottom left = who's using the net. Bottom right = what happened and why.
3. Felt lag? Press **Ctrl+Alt+L** (or the orange button) and Lag-E writes down what it saw right then.
4. Click the graph to see who was using the net at that moment. Zoom from 5 minutes to 7 days.
5. **Report** makes text you can read, copy or save. Nothing is sent anywhere by itself.

### Week tab
Slow moments for each night (a "night" runs 6 AM to 6 AM), coloured by cause, plus a grid of which hours were bad.
**Copy for an internet company complaint** gives you plain text (dates, times, ping, seconds lost, "router was fine")
with private details already taken out.

![Week tab: slow moments per night by cause and a grid of bad hours](docs/week.png)

### Gamer tab
One small ping a second to Fortnite's NA-East, NA-Central and NA-West ping servers while Lag-E is open. Heads up: those
are Epic's ping servers, not your match server, so a good number there doesn't promise a good match. Want other games?
Add lines to `Games.List` in `src/Games.cs`.

![Gamer tab: live pings to three regions](docs/gamer.png)

## How it decides
- Uses the better ping of two public servers (1.1.1.1 and 8.8.8.8), so one slow server isn't an alarm.
- **Slow** = 2.5 times your usual ping and at least 40 ms more, or packets lost. It needs a few bad seconds in a row,
  6 in a minute, or steady loss before it says anything.
- It blames a program only if that program's traffic is heavy and either jumped when the trouble started or fills
  80% of the fastest speed it has seen on your line.
- Two failed or slow (over 1.5 s) name lookups in a row while pings are fine = DNS trouble.
- Otherwise: PC flat out, router or Wi-Fi, internet company (or another device at home), or farther out.

## What it can't see
- Other devices at home (phones, TVs, consoles). When that's the likely answer it says "probably".
- A game's real match server, or which site a browser tab is talking to.
- With a VPN on, traffic can count twice.
- Shared Windows services show up as one name, like "Windows: ... and 2 more".

## Privacy
No uploads, no telemetry, no accounts. It reads **amounts** of traffic and program names, never what's inside.
It sends one tiny ping a second to your router, your internet company's first stop, 1.1.1.1 and 8.8.8.8, and every
15 seconds looks up example.com, .org or .net. The Gamer tab adds one ping a second per region.
History (7 days) lives in `%LOCALAPPDATA%\E-Dustries Lag-E`. Reports hide IP and MAC addresses, e-mails, user, PC and
domain names, and you see them before anything is copied. They do list program names.

To remove it: delete the folder you unzipped and `%LOCALAPPDATA%\E-Dustries Lag-E`.

## How it works (for the curious)
- The window runs as a normal program. A second copy of the exe runs as admin and only counts bytes
  (`src/Helper.cs`), so controller-to-mouse tools and remote-play tools can still click the window.
- `src/Etw.cs` is a small per-process byte counter using Windows' own event tracing, no outside libraries.
- `src/Detector.cs` decides the cause and can be tested without Windows.
- The real internet adapter is found with `GetBestInterface`, not by sorting routes (VPN and VM adapters win that).

## Build it yourself
Needs the C# compiler from Visual Studio 2022 (Build Tools is enough). `build.bat` expects it at the default
Build Tools path; change `CSC` at the top if yours lives elsewhere. Then run `build.bat`: you get `app/Lag-E.exe`
and `tests/lagtest.exe`. `tests\lagtest.exe logic` runs 44 checks on made-up networks (no admin needed).

## Made by E-Dustries
A one-person studio that fixes old games, mods games and builds little tools like this one. Lag-E was made because a
couple of friends' internet kept acting up and nothing out there joined "who's using the net" with "why is my ping bad".

Found a bug or want something? [Open an issue](../../issues). Fixed it yourself? Awesome, fix it your way: pull requests
welcome, forks too.

The code is MIT licensed (see `LICENSE`). The Mochi pictures in `assets/` are E-Dustries' own character art: fine
inside Lag-E and forks of it, but please don't reuse them elsewhere.
