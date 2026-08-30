# TilesSkirmish — a medieval battle royale on a grid

Grid-based multiplayer battle royale. Everyone meets in one hall, picks a class, and any player
can call the muster once two are present. The match then runs on a **5-second tick**: you plan one
action, the clock runs out, and every player's action resolves *simultaneously*.

## Running it

1. Open the project in Unity **6000.5.10f1** (PUN 2.55 and URP 17.5 are already imported).
2. Put a working **PUN** App Id in `Window > Photon Unity Networking > Highlight Server Settings`.
3. Open `Assets/Scenes/Lobby.unity` and press Play. For a second player, `File > Build and Run`
   alongside the editor.

The scenes are committed, hand-authored source — open and edit them like any Unity scene. Nothing
needs generating before a first run.

### Regenerating the art

**TilesSkirmish > Regenerate Art and Audio** repaints the procedural sprites in `Assets/Art` and
re-synthesises the sound effects in `Assets/Audio`. It touches assets only, never scenes. Each file
is rewritten in place so its `.meta` — and therefore its GUID — is preserved, which is what keeps
every existing scene reference pointing at the right sprite.

Only run it after changing a painting routine in `Assets/Editor/TilesSkirmishSetup.cs`. The skill art
in `Assets/Art/Skills` is hand-drawn and never painted over; that pass only enforces import settings.

## The loop

Each tick you choose exactly one order, then click a highlighted tile to commit it:

| Order | Effect |
| --- | --- |
| **Move** | Walk up to your class's move range. Terrain-aware pathing, 8-directional. |
| **Attack** | Strike a tile in range that you have line of sight to. |
| **Skill** | Your class ability, on cooldown. |
| **Hold** | Recover 2 HP. |

Resolution order is fixed: guards → movement → attacks and blasts → zone damage → deaths.
Damage is pooled and applied at the end, so a unit that dies this tick still lands its blow.

Movement is genuinely simultaneous — two players who want the same tile **both stay put**, and you
cannot walk into a tile whose occupant is holding position.

## Classes

| Class | HP | Move | Range | Dmg | Sight | Skill |
| --- | --- | --- | --- | --- | --- | --- |
| Knight | 34 | 1 | 1 | 11 | 4 | **Shield Wall** — halve damage taken this tick (cd 3) |
| Archer | 22 | 1 | 4 | 8 | 7 | **Volley** — 3×3 at range 5 for 6 (cd 3) |
| Mage | 20 | 1 | 2 | 7 | 5 | **Fireball** — 3×3 at range 4 for 11, ignores cover (cd 4) |
| Rogue | 24 | 2 | 1 | 13 | 5 | **Shadowstep** — blink 4 tiles through anything (cd 3) |

These numbers live in `Assets/Resources/Classes/Class_*.asset`, one asset per class, along with
that class's portrait, skill art and per-pose board sprites. Tune them in the Inspector — including
while the game is running — rather than editing C#. The table above is a snapshot; the assets win.

Every client reads these from its own build, so two players only agree on the numbers if they are
running the same build. Treat a balance change as a version bump.

## Terrain

| Tile | Behaviour |
| --- | --- |
| Open ground | nothing |
| Woods | passable, **blocks line of sight**, 30% cover |
| Crag | impassable, blocks line of sight |
| Water | impassable, see over it |
| Ruins | passable, **50% cover** |

Cover reduces incoming damage; Fireball ignores it. Woods and crags block both sight and shots,
so they double as ambush points — the fog means an Archer's range is worthless without vision.

## Fog of war and the zone

Visibility is recomputed every tick from your unit's sight radius with Bresenham line of sight.
Terrain stays drawn once explored; **enemies are only drawn while actually in sight**. Dead players
and spectators see everything.

The safe radius starts just inside the map corners and shrinks by 1 every 3 ticks down to 2.
Outside it you take `5 + tick/6` damage per tick.

### Reading the ring

Standing in the mist costs health every single turn, so the board is emphatic about where it is
rather than merely suggestive. Three cues, all in `BattleView`:

| Cue | What it marks | Where |
|---|---|---|
| Burnt, slowly pulsing ground | Already dead — you lose HP here every tick | `RenderTiles` |
| Salmon tile outline | The innermost safe ring: the wall you must not step past | `RenderZone` → `IsZoneWall` |
| Amber pulsing outline | Safe *now*, gone at the end of this turn | `RenderZone`, only when `ZoneShrinksNextResolve` |

Dead ground is pulled 85% of the way to `outsideZoneTint` and then multiplied down to 42–62%
brightness on a shared 2.1 rad/s breath — one breath for the whole field, so it reads as a single
moving thing instead of a per-tile shimmer. The earlier treatment was a flat 45% tint, which over
varied terrain was close to invisible.

The doomed band only appears on the turn it matters. Showing it permanently would put a second
ring on the board at all times and dilute the wall.

Both outlines reuse `highlightSprite` (a hollow rounded square) at sorting order 1, under the
targeting highlights at 2+, so aiming still reads clearly on top of them. Neither needs a new
sprite asset, and neither annotates unexplored ground — fog wins over the mist.

`ZoneShrinksNextResolve` is the single predicate behind both the warning band and the actual
shrink in `ResolveZone`, so the board cannot promise a shrink that does not happen. Read during
planning it means "at the end of this turn"; read from inside `ResolveZone` it means "right now".
Every client can evaluate it unaided, because `TickNumber` and `ZoneRadius` are broadcast and
`zoneShrinkEveryTicks` is baked into the scene.

### Coloured log lines

The battle log is a plain string built on the master and shipped inside the tick payload, so
rich-text markup is applied at the source in `LogInk` (`GameTypes.cs`) and every client renders
the identical line. Legacy uGUI `Text` parses the tags; all 33 `Text` components in the generated
scenes have `m_RichText` on, which is the Unity default.

| Colour | Line |
|---|---|
| `#FFB13C` bold | "The mists close in. Safe ground shrinks to *n*." |
| `#E8C46A` | "The mists stir. Safe ground shrinks at the end of this turn." |
| `#FF6B5A` | "*name* is withering in the mist (*n*)." |

The warning line is appended after `TickNumber++` in `ResolveTick`, so it describes the turn
players are about to plan rather than the one just resolved.

## Architecture

The **master client is the sole authority**. Clients send orders to it; it resolves the whole tick
and broadcasts the result. Everything goes over `PhotonNetwork.RaiseEvent` rather than RPCs, so no
scene `PhotonView` or ViewID assignment is involved — which matters because the scenes are
generated programmatically.

| File | Role |
| --- | --- |
| [GameTypes.cs](Assets/Scripts/GameTypes.cs) | Enums, class table, terrain rules, event codes |
| [BattleMap.cs](Assets/Scripts/BattleMap.cs) | Terrain generation, line of sight, BFS reachability |
| [MatchController.cs](Assets/Scripts/MatchController.cs) | Networking, tick loop, order resolution, zone |
| [FogOfWar.cs](Assets/Scripts/FogOfWar.cs) | Per-client visibility and explored memory |
| [BattleView.cs](Assets/Scripts/BattleView.cs) | Board, fog, zone, units, targeting overlays |
| [BattleHUD.cs](Assets/Scripts/BattleHUD.cs) | Waiting room, order bar, result screen |
| [LobbyUI.cs](Assets/Scripts/LobbyUI.cs) | Class picker, joins the one shared hall |
| [TilesSkirmishSetup.cs](Assets/Editor/TilesSkirmishSetup.cs) | The generator described above |

Terrain comes from a **seed the master broadcasts**, rebuilt locally by every client through an
xorshift32 PRNG (not `System.Random`) so the map is byte-identical everywhere.

## Known limits

- **Fog is presentation-side.** The master broadcasts full state and each client hides what it
  cannot see, so a modified client could see through it. Fine among friends, not for ranked play.
  Server-filtered per-player state is the fix.
- **Late joiners spectate** until the next match, rather than dropping in.
- **There is no server.** Photon Cloud with PUN is a relay and runs no game code, so the "master
  client" is an elected player, not a server. If the master stops getting frames - a hidden browser
  tab on WebGL, where `Application.runInBackground` does not apply - the tick stops advancing for
  everyone. A headless referee client that holds mastership is the smallest real fix.
- **Art is procedural placeholder** — shapes and colours generated in the editor script, not
  drawn assets. Swap the sprites in `Assets/Art` and the look changes with no code edits.

## Knobs

- Tick length, map size, zone pacing → the **Match** object in the Game scene.
- Class stats and skills → the `ClassLibrary.All` table in [GameTypes.cs](Assets/Scripts/GameTypes.cs).
- Terrain density → `BattleMap.Generate`.
- Room name and player cap → [LobbyUI.cs](Assets/Scripts/LobbyUI.cs).
- Ring colours, mist strength and burn range → the **Board** object in the Game scene
  (`outsideZoneStrength`, `outsideZoneBurn`, `zoneWallColor`, `zoneDoomedColor`).
- Battle-log colours → `LogInk` in [GameTypes.cs](Assets/Scripts/GameTypes.cs).

## Tick playback

A resolved tick is not applied instantly. `MatchPhase.Resolving` holds for `resolveSeconds`
(default 1.15s) while the view plays it out:

- movers walk from their old tile to the new one on a smoothstep curve
- attackers lunge toward their target and settle back
- units switch to their **attack** or **guard** artwork for the beat
- hit bursts flash at 42% through, so the blow lands after the swing
- a unit killed this tick stays on screen, faded, until playback ends
- a win is held back until the killing blow has finished playing

Only then does the next planning window open. The master gates the next tick on the same clock,
so every client stays in step.

## Character art

Twelve sprites: four classes x three poses (idle / attack / guard), drawn in the editor script
with signed-distance primitives (`Canvas2D`) and coverage antialiasing rather than hand-authored
pixels. Class colour is baked into the artwork; each unit's **player identity** is the coloured
ellipse at its feet, derived from the actor number, with the local player's in gold.

Note that only the Knight has a self-guard skill, so the archer / mage / rogue guard poses are
generated but currently unused - they are there for whenever those classes get a defensive ability.

## Controls

Mouse works throughout; the keyboard covers everything too.

| Where | Keys |
| --- | --- |
| Lobby | `1`-`4` or `←` `→` pick a class, `Enter` enters the hall, `Esc` quits the game |
| Great Hall | `Enter` calls the muster (needs two players), `Esc` leaves the room |
| Planning | `1`/`Q` Move, `2`/`W` Attack, `3`/`E` Skill, `4`/`R` Hold |
| Aiming | `←` `↑` `→` `↓` move the cursor, `Enter` commits, `Esc` backs out |
| Result | `Enter` fight again, `Esc` leave |
| Anywhere in a room | a **Leave** button is always on screen - top-right in battle, under the muster in the hall |
| Lobby | a **Quit** button sits in the bottom-left corner |

Aiming starts on the nearest visible enemy for Attack and Skill, and on the nearest tile for Move.
The cursor prefers a straight line in the direction pressed and falls back to the closest
targetable tile on that side, so it never gets stuck. `Esc` clears an aim in progress; a **committed
order is not cancelled** - pick another action to replace it.

## Effects and sound

Effect sprites are single frames placed and scaled against the playback clock, not sprite sheets:

| Effect | Timing |
| --- | --- |
| Arrow / mote | crosses from shooter to target over t 0.10 - 0.46 |
| Slash | sweeps through 64 degrees at the target over t 0.32 - 0.72 |
| Blast ring | expands and fades from t 0.38 |
| Ward | pulses on the guarding unit for the whole beat |
| Blink puff | at the old tile before t 0.45, at the new tile after |

Fifteen sound effects are synthesised by the setup script into `Assets/Audio` - additive tones plus
filtered noise written straight to WAV, no external assets. `AudioBank` plays them through a
five-voice pool. Battle sounds are **deduplicated per tick**, so eight players swinging produce one
sword sound rather than eight, and sounds only play for action visible through the fog.

## The clock

Both phases derive from a single **absolute deadline on Photon's server-synced clock**
(`PhotonNetwork.ServerTimestamp`), not from locally accumulated `Time.deltaTime`:

```
msLeft       = nextDeadline - ServerTimestamp
playbackLeft = msLeft - planningMs
ResolveT     = 1 - playbackLeft / resolveMs     // playback beat
TimeLeft     = msLeft / 1000                    // planning window
```

The master stamps `nextDeadline` when it resolves and ships it inside the tick result, so:

- every client shows the **same countdown**, with no drift between machines
- network latency is absorbed - a client receiving the result late starts playback slightly in,
  rather than running a full beat behind everyone else
- a client returning from a backgrounded tab **snaps to the correct time** instead of resuming
  where it left off, and skips animation it missed rather than replaying it
- the master claims the next deadline the instant it resolves, so it cannot double-resolve in the
  frames before its own broadcast round-trips back

Subtraction against `ServerTimestamp` is deliberately plain `int` arithmetic: the timestamp wraps,
and two's-complement wrap-around cancels in the difference.

This makes the clock *consistent*, not *authoritative* - the master still needs frames to run the
resolve step. See the note in Known limits.

## Tile inspector

The panel under your unit describes whatever the pointer is over - or, while aiming by keyboard,
whatever the cursor is on, so inspecting works without a mouse. It reports:

- terrain name and its icon, with the full trait list (cover, line of sight, passability)
- whether the tile is safe ground or inside the mists
- how many tiles away it is from your unit
- the occupant, if one is **currently visible**: name, class, HP and what it hits for

Fog is respected in both directions. A tile you have never scouted reads *"Unscouted"* and nothing
more. A tile you have explored but cannot presently see reads *"Out of sight - anything could be
here"*, rather than quietly revealing that it is empty - the inspector must not leak what the fog
is hiding.

It rebuilds only when the inspected tile changes, so hovering costs nothing per frame.

## Icons

Ten placeholder glyphs are generated into `Assets/Art` as flat white shapes, so the UI can tint
them freely: move, attack, skill, hold, HP, range, sight, clock, players, zone. They appear on the
order buttons, the stat rows in your unit panel, the top bar, and the class strip in the lobby.
Terrain and class icons are not separate assets - the inspector reuses the tile and character
sprites directly. Replace the `icon_*.png` files to restyle without touching code.

## Matchmaking

Everyone meets in one room named `GREAT_HALL`, but Photon partitions matchmaking by **two things
beyond the room name**, and mismatching either puts players in separate rooms that share a name:

**App version.** `PhotonNetwork.ConnectUsingSettings` assigns `GameVersion` from the settings asset
(where it is blank), so setting `PhotonNetwork.GameVersion` *before* connecting is silently
discarded - PUN's own docs say to set it right after. `LobbyUI.Connect` now applies `gameVersion`
immediately after the connect call, so every client authenticates under the same string.

**Region.** With `FixedRegion` blank each client pings and picks its own lowest-latency region, and
rooms do not span regions - two players in different parts of the world both "join GREAT_HALL" and
never see each other. `LobbyUI.fixedRegion` pins everyone to one cluster (default `asia`). It is an
inspector field on the **Lobby** object: set it to whichever region is closest to most of your
players (`eu`, `us`, `usw`, `asia`, `jp`, `au`, `sa`, `in`, `ru`, `cae`), or blank it to go back to
best-ping behaviour if all your players are in one place anyway.

The region is applied to a **copy** of the settings, so pinning it never dirties the shared
`PhotonServerSettings` asset.

### Leaving a room

`OnConnectedToMaster` fires on the first connect *and* every time you come back from a room. Acting
on it unconditionally means leaving a match drops you on the master server, the callback fires, and
you are thrown straight back into the room you just left. `LobbyUI` now only chases a room when the
player actually asked to join.

### Leaving for good

Leaving a *room* and leaving the *game* are separate things, and both exist:

- **Out of a room** — the **Leave** / **Forfeit** buttons in the hall, in battle and on the result
  screen, all of which call `PhotonNetwork.LeaveRoom` and drop you back to the lobby.
- **Out of the game** — a **Quit** button in the lobby's bottom-left corner, or `Esc` from the
  lobby. Both go through `AppExit.Quit` ([AppExit.cs](Assets/Scripts/AppExit.cs)).

`AppExit` exists because the three build targets disagree:

| Target | What quitting means |
| --- | --- |
| Standalone player | `Application.Quit()` |
| Editor | `EditorApplication.isPlaying = false` — `Application.Quit()` is a no-op in play mode |
| WebGL | Nothing useful. A page cannot close its own tab, and `Application.Quit` there only halts the player loop and leaves a dead canvas |

So `AppExit.Supported` is false on WebGL and `LobbyUI` hides the button and drops `[Esc] quit`
from the hint line — worth remembering if this is ever published to Unity Play, where the browser
tab *is* the exit.

The connection is not torn down by hand first. Photon's own `ConnectionHandler.OnApplicationQuit`
disconnects, and the editor raises that callback too when play mode ends, so quitting by hand
would only risk racing the disconnect it was trying to send.

`Esc` is tested before `LobbyUI.Update`'s `busy` guard: an exit that stops working while the game
is stuck connecting is exactly the exit you need.

## Interface chrome

Every panel is built from one 9-sliced frame pair generated by the setup script - `ui_frame_fill`
(rounded fill) and `ui_frame_edge` (matching outline) - kept as two sprites so fill and rim tint
independently. Slicing keeps the corners crisp at any panel size.

Separation comes from four consistent devices rather than from spacing alone:

| Device | Use |
| --- | --- |
| Panel rim | a visible 2px edge marks each surface against the board behind it |
| Header strip | a lighter bar with a small-caps caption tops every panel, with a rule beneath |
| Divider | thin rules split sections inside a panel (identity / stats / skill) |
| Vertical rules | separate the three readouts in the top bar |

The timer rail doubles as the top bar's bottom border, and the order bar carries a matching rule
along its top edge.

Buttons now use `ColorTint`, so hover, press and **disabled** all read - previously the skill button
on cooldown looked identical to an available one. The lobby's class buttons stay untinted because
`LobbyUI` drives their colour itself and `ColorTint` would overwrite it every frame.

### Layout budget

The left column is derived, not eyeballed: 720 reference height, minus the 68px top bar, 10px timer
rail and 104px order bar, leaves 538px. That carries the 292px unit panel, a 12px gap and the 228px
tile inspector; the log matches the same span on the right. The board is 15 world units tall, so the
game camera runs at orthographic size 10.2 centred at y -0.37 to sit inside that column without the
top row slipping under the timer rail.

## Skill art

The four hand-authored 512x512 skill illustrations in `Assets/Art/Skills` are imported by the setup
script at max size 256 (they display around 50px; the full resolution is wasted download). They are
per class, so `BattleHUD` and `LobbyUI` assign them at runtime rather than baking them into scenes:
the lobby's skill card, the unit panel's skill block, and the Skill order button all show the art of
whichever class you picked. On cooldown the art dims rather than disappearing.

They are illustrations, not tintable glyphs, so they sit alongside the generated `icon_*` set rather
than replacing it - the flat glyphs still carry move/attack/hold and the stat rows.

The lobby keeps the two apart deliberately: the **character description** ("Heavy plate. Holds
ground.") is a property of the class, so it sits on its own line above both cards. The **Signature
Skill** card holds only the skill art, its name and cooldown, and what the skill does.
than replacing it - the flat glyphs still carry move/attack/hold and the stat rows.

## Why the start-of-tick snapshot is broadcast

Playback needs to know where each unit *started* the tick. A remote client can infer that from its
own state, because its `Units` are untouched until the tick result arrives - but the **master cannot**.
`ResolveTick` mutates `Units` in place (`ResolveMovement` assigns `Units[i].Cell` directly), so by the
time the master handles its own broadcast the "previous" position is already the new one.

Inferring it locally therefore worked on every client except the host, where `from == to` and units
teleported with no walk, no blink puff at the origin, and no death sound. The start-of-tick cells and
alive flags now travel in the tick payload, so every client - master included - plays back from the
same authoritative snapshot instead of guessing from local state.
