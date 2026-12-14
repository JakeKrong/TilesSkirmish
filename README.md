# TilesSkirmish

![The battle screen mid-turn: a Knight aiming an attack, the Sword Cleave passive lighting the three tiles the blow will carry into, the tile inspector reading out the Archer standing on the aimed tile, and four seconds left on the turn clock](Docs/screenshot-battle.png)

A medieval battle royale played on a grid, for two to eight players over the network — tuned
around four.

Everyone meets in one hall, picks a class, and any player can call the muster once two are present.
The match then runs on a **five-second turn**: you choose one order, the clock runs out, and
everyone's order resolves *at the same time*. You are never reacting to what someone just did — you
are guessing what they are about to do, and finding out together.

## What is in it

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

## Disclosures

**This is a learning project.** It is built to be finished rather than to be shipped, and it is
played by a handful of invited friends. There is no release, no store page and no support.

**Every art and audio asset is placeholder**, and that includes the parts that look deliberate. The
sprites in `Assets/Art` and all fifteen sound effects are generated procedurally by a seeded editor
script — original to this project, but not what a finished game would use. The skill illustrations
in `Assets/Art/Skills` are **external, mostly AI-generated, and some taken from online sources**;
their provenance is only partly confirmed, and anything still unconfirmed has to be replaced rather
than credited before any publication. [CREDITS.md](CREDITS.md) tracks this file by file.

**Third-party assets ship under their own licences.** Cinzel and Alegreya are under the SIL Open
Font License 1.1, with the licence text beside each font. The menu backdrop is CC0 from OpenGameArt
(Vinrax). Photon PUN 2 is under the Photon SDK licence, and TextMeshPro's essential resources are
under the Unity Companion License. None of these are ours to relicense.

**Development is AI-assisted, and that is half the point.** The codebase is written and maintained
with Claude Code; `CLAUDE.md` is the guidance file those sessions work from, and commits are
co-authored accordingly. The project exists to do two things at once — build something fun, and
find out first-hand what these tools are and are not good for. Learning Unity is the other half:
the engine, the networking and the design decisions are things I am here to understand, not to
route around.

So, to be unambiguous about what this is not: **I am not arguing that AI should take over game
development, or replace developers.** I am not outsourcing a programmer's responsibility to it —
including my own. Every rule in this game is one I decided on and can explain, and every design
document here exists because I wanted to be able to answer *why* rather than *what the tool
produced*. This is one person learning an engine and experimenting with a new way of working, and
nothing in it should be read as a claim about how games ought to be built.

**Fog of war is presentation-side.** The master broadcasts full match state and each client declines
to draw what it should not see, so a modified client could see through the fog. That is fine among
friends and unfit for ranked or competitive play. Server-filtered per-player state is the fix, and
it has not been built.

**Class numbers are not versioned across clients.** Each build reads its own copy of the class
assets and its own map recipes, so two players only agree on the rules — and on the terrain they are
standing on — if they are running the same build. Treat any balance or map change as a version bump.

**There is no licence file in this repository**, so no rights are granted to anyone by default.
That is a decision that has not been made rather than a position.
