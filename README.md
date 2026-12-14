# TilesSkirmish

A medieval battle royale played on a grid, for two to eight players over the network (balance tuned
around four).

### ▶ [Play it in your browser on Unity Play](https://play.unity.com/en/games/f9266c93-c829-419b-b5c9-d2837f2068b1/tilesskirmish)

That is where the latest build lives. Nothing to install — open it, pick a class, and call the
muster once someone else is in the hall with you.

![One turn playing out: a Rogue vanishing into Shadowstep, the Knight's cleave landing, a fireball crossing the board, and the battle log filling in with what everyone did at once](Docs/turn.gif)

Everyone meets in one hall, picks a class, and any player can call the muster once two are present.
The match then runs on a **five-second turn**: you choose one order, the clock runs out, and
everyone's order resolves *at the same time*. You are never reacting to what someone just did — you
are guessing what they are about to do, and finding out together.

## Status, art and AI

**This is a learning project.** It is built to be finished rather than to be shipped, and it is
played by a handful of friends. There is no release plan, no store page and no support.

**Every art and audio asset is placeholder**, including the parts that look deliberate. The sprites
in `Assets/Art` and all fifteen sound effects are generated procedurally by a seeded editor script —
original to this project, but not what a finished game would use. The skill illustrations in
`Assets/Art/Skills` are **external, mostly AI-generated, and some taken from online sources**; their
provenance is only partly confirmed, and anything still unconfirmed has to be replaced rather than
credited before any real publication. [CREDITS.md](CREDITS.md) tracks this file by file.

**Development is AI-assisted**, and that is half the point: the code is written and maintained with the help of
Claude Code, and the project exists both to build something fun and to find out first-hand what
these tools are and are not good for. The other half is learning Unity — the engine, the networking
and the design decisions are things I am here to understand, not to route around. I am not arguing
that AI should take over game development or replace developers, and I am not handing a
programmer's responsibility to it, my own included. Every rule in this game is one I decided on and
can explain.

**And the part I actually care about:** making games should start from creative ideation and the
drive to build the thing, not from a job offer. You do not need permission from a triple-A studio
to begin. The tools that put an engine, a renderer and a network layer within reach of one person
in a bedroom are worth something precisely because of that, not because they write code for you,
but because they lower the wall between having an idea and having it running. If this repository is
useful to anyone, I hope it is as evidence that you can just start.

## What is in it

![Aiming an attack: the reachable tiles outlined in red, the Sword Cleave passive lighting the three tiles the blow will carry into, and the inspector reading out the Archer standing on the aimed tile](Docs/screenshot-battle.png)

*Aiming, with Sword Cleave showing the three tiles the blow carries into and the inspector reading
out what is standing on the aimed tile.*

**Simultaneous turns, resolved in a fixed order.** Guards, then movement, then attacks and blasts,
then shoves, burning ground, the zone, deaths, scouts, and the relic. Damage is pooled and applied
at the end, so a fighter who dies this turn still lands the blow they threw.

**Five classes**, four on the roster and one kept back as a secret. Everybody steps one tile a
turn; reach, speed and surprise are things a class buys with an ability rather than things it
starts with. Stats live in `Assets/Resources/Classes/Class_*.asset` and are tuned in the Inspector,
not in C#.

**Fog of war, and a board that keeps its secrets.** Sight is octile and traced with Bresenham, so
woods and crags hide what is behind them. A vanished Rogue is drawn exactly as an empty tile is,
the battle log names a thrower only to readers who can see them, and even a figure *derived* from
unexplored ground — the cover an aimed shot would meet — is withheld or shown as a floor rather
than leaking the terrain it was summed from.

**Terrain that matters in two different ways.** Cover reduces damage; line of sight decides what
you know. They are separate questions, and a tile can answer them differently.

**A shrinking mist**, relics that rise on an announced tile and turn, ground that burns for two
turns after a fireball, and a Knight who turns the next blow back on whoever threw it.

**Bots** that perceive through their own fog and estimate damage through the resolver's own
functions, so they cannot want a shot the turn would refuse. They fill empty seats in the hall, and
`Play Offline Against Bots` starts a match with no connection at all.

**A phone layout.** The scenes are the landscape arrangement; portrait is recorded data applied on
top, and `Build Android APK` produces a sideloadable APK.

**A headless balance harness.** `MatchSim` plays a thousand bot matches through the same
`RunTurn` a live match resolves through, in about ten seconds, and prints class shares, match
length, the duel matrix and what the map recipes actually grow.

## Stack

| | |
| --- | --- |
| Engine | Unity **6000.5.10f1** |
| Rendering | URP 17.5, 2D Renderer |
| Networking | Photon PUN **2.55** — Photon Cloud as a pure relay |
| UI | uGUI + TextMeshPro |
| Targets | Desktop, WebGL, Android (IL2CPP, ARM64, portrait) |
| Language | C#, ~21 runtime scripts and ~10 editor scripts |

**There is no server.** Photon Cloud runs no game code. The *master client* — an elected player, not
a machine of ours — resolves every turn and broadcasts the result. All networking goes through
`PhotonNetwork.RaiseEvent` rather than RPCs, which is what allows parts of the scenes to be rebuilt
from script. Both clocks derive from one absolute deadline on `PhotonNetwork.ServerTimestamp`, so
every client counts down to the same instant and a backgrounded tab snaps back into step.

Terrain is not transmitted. The master broadcasts a seed and every client rebuilds the map locally
through an xorshift32 PRNG, byte for byte.

### Layout of the repo

```
Assets/Scripts/    runtime — map, match, fog, view, HUD, lobby, bots
Assets/Editor/     generators and tools — art, audio, UI layout, the balance harness
Assets/Resources/  class definitions, one asset per class
Assets/Art/        sprites, nearly all painted by the editor generator
Assets/Scenes/     Lobby.unity and Game.unity, committed as source
```

- **[SETUP.md](SETUP.md)** is the design document — every rule, why it is that rule, and what was
  tried and taken out. It is kept current.
- **[CLAUDE.md](CLAUDE.md)** is how to drive the project: the editor menu items, and the invariants
  that are easy to break.
- **[CREDITS.md](CREDITS.md)** records where every asset came from.

## Running it

1. Open the project in Unity **6000.5.10f1**. PUN 2.55 and URP 17.5 are already imported.
2. Put **your own PUN App Id** in `Window > Photon Unity Networking > Highlight Server Settings`.
3. Open `Assets/Scenes/Lobby.unity` and press Play. For a second player, `File > Build and Run`
   alongside the editor — or press `Play Offline Against Bots` and skip the network entirely.

Nothing needs generating before a first run. See [SETUP.md](SETUP.md#running-it) for Android builds
and for regenerating the art.

## Known limits

These are properties of the build as it stands, not bugs to report.

**Fog of war is presentation-side.** The master broadcasts full match state and each client declines
to draw what it should not see, so a modified client could see through the fog. That is fine among
friends and unfit for ranked or competitive play. Server-filtered per-player state is the fix, and
it has not been built.

**Two clients only agree if they are the same build.** Class stats are read from each build's own
copy of `Class_*.asset`, and terrain is rebuilt locally from a broadcast seed rather than
transmitted — so a balance change or a map-recipe change makes two builds disagree about the rules
*and* about the ground underfoot. Both are version bumps, and the mismatch is silent.

**If the host stops getting frames, the turn stops.** The master client is an elected player, not a
server. The room now takes the job off a host that has gone quiet rather than waiting forever, but
a headless referee is the only real fix and there is not one.

**Late joiners spectate** until the next match rather than dropping in.

## Licensing

**Third-party assets ship under their own licences.** Cinzel and Alegreya are under the SIL Open
Font License 1.1, with the licence text beside each font. The menu backdrop is CC0 from OpenGameArt
(Vinrax). Photon PUN 2 is under the Photon SDK licence, and TextMeshPro's essential resources are
under the Unity Companion License. None of these are mine to relicense.

**There is no licence file in this repository**, so no rights are granted to anyone by default.
That is a decision I have not made yet rather than a position.
