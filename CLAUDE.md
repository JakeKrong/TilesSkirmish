# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

TilesSkirmish is a Unity 6 (6000.5.10f1) / URP 2D / Photon PUN 2.55 grid battle royale.
[SETUP.md](SETUP.md) is the design document and is kept current — read the section for whatever you
are touching before changing it, and update it in the same commit. This file covers only what SETUP.md
does not: how to drive the project, and the invariants that are easy to break.

## Working in this project

There is no CLI build, no linter and **no test suite** (`com.unity.test-framework` is installed but
nothing under `Assets` defines a test assembly). Verification is done through the running editor:

- **`Unity_RunCommand`** compiles and executes a C# snippet inside the open editor. This is the only
  way to invoke editor code, inspect scene objects, or check a value. It is also how you run any of
  the `TilesSkirmish/*` menu items headlessly — call the static method directly.
- **`Unity_GetConsoleLogs`** is the compile check. After any script edit, Unity recompiles on focus;
  read the console before assuming the edit landed.
- **`Unity_Camera_Capture`** / **`Unity_SceneView_Capture2DScene`** for anything visual. Art and
  layout changes must be looked at — the compile-and-wire loop catches breakage, not ugliness, and
  a previous art pass shipped three clashing illustration styles because nobody looked.

- **`MatchSim`** ([MatchSim.cs](Assets/Editor/MatchSim.cs)) plays whole bot matches headless through
  `MatchController.RunTurn`, the call a live match resolves through, and counts what came out:
  `MatchSim.FreeForAll(1000, 1, false)` for class shares, match length and where matches end,
  `MatchSim.Duels(150, 1, false)` for the pairings, `MatchSim.Fields(3000, true)` for what the map
  recipes grow and how far the ground makes you walk (the *detour* - a share of water says how much
  there is, not whether it is four ponds or one wall). A thousand free-for-alls take about ten
  seconds. **Measure before and after any
  change to a rule or a class number** - a balance edit with no table behind it is a guess, and the
  tables in SETUP.md's *Balance* section are what the next edit is compared against. Bots are not
  people; it compares two versions of a rule, it does not rank the classes.
- **`MatchSim.PlayOffline`** (or `Play Offline Against Bots`, from the Lobby scene in play mode)
  starts a real match with no connection, and `MatchSim.Shot("name")` photographs the Game view to
  `Temp/Shots`. `MatchController.Instance.SimSeeAll = true` lifts that screen's fog so a playback can
  be watched whole. This is the way to *look* at a change; the camera-capture tools do not draw the HUD.
  A playback is over in a second and a snippet takes longer than that to arrive, so
  `MatchSim.Film("name", 0.3f, 0.5f, 0.7f)` photographs the *next* one at those moments of its
  clock - the only way to see an effect on purpose. To set a moment up rather than wait for it,
  `Units[i].Cell`, `Relic.Cell` and `Relic.RipeTurn` can simply be written on the host.
  A snippet takes longer to arrive than a planning window lasts, so to *hold* a moment set
  `planningSeconds = 600` before `RequestStart()`, aim with `SimAim(order, cell)` - which rests
  the cursor on a tile without committing - and let the turn go with `SimEndPlanning()`. An aim or
  a pop-up raised and photographed in the same snippet is in the picture. That hold costs the
  picture its header, though - ten minutes on the turn clock is the one thing in a screenshot that
  says it was staged - so call `SimShowClock(4.2f)` in the *same* snippet as the shot: it brings
  the deadline back to a real reading, and the turn going a few seconds later no longer matters
  because the capture already took that frame.
  An order that is *given* (`SimOrder`) lets the turn go by itself a second later: yours is the
  only order a room of bots waits for, so the turn is called early. Set `allInSeconds` long as
  well to hold that second, or to 0 to switch the rule off. To make a bot strike on a chosen turn,
  stand it beside you and write your own `Hp` low - at full health it sidesteps as often as not.
  **To look at the portrait layout**, make the Game view a phone before entering play mode -
  `PlayModeWindow.SetCustomRenderingResolution(1080, 2400, "Phone")`, and `1080, 1920` for the
  shortest one - and put it back to `1920, 1080` afterwards; it is the owner's Game view.
- **`MatchSim.Trace(seed, classes, turns)`** writes one bot match out turn by turn with the fog
  lifted, and with a fourth argument every order the bots weighed on that turn beside its score.
  **When a table says bots lose a pairing, read a trace before moving a number**: twice in one
  session the answer was a bot doing something no person would - dying in the mist at the end of a
  spit of land, shooting at the tile a Knight had just left - and neither was the class.
  `MatchSim.Tweak = m => m.relicEveryTurns = 0;` changes a knob for the runs that follow, for
  measuring the same rules with and without; it is static, so set it back to null.

**Leave play mode before editing a script.** The editor recompiles under a running scene and keeps
playing, with every listener that was added in code gone: the lobby's buttons then do nothing when
clicked, and nothing in the console says why.

`Unity_RunCommand` constraints learned the hard way: its snippets cannot name Photon's own types
(`Hashtable`, `RoomOptions`) - that assembly is not referenced - so anything that needs them goes
in an editor script and is called from the snippet; the class must be `internal class CommandScript`;
the validator rejects reflection, so use public API only; `result.Log` only expands `{0}` and `{1}`,
so build longer messages with a `StringBuilder` and log the finished string; `Image` is ambiguous in
the wrapper, so write `UnityEngine.UI.Image` in full; `Regex` is not referenced either. The result
echoes the whole snippet back, so keep them short. Two screenshots asked for in one snippet are
the same frame - a change made in a snippet is on screen for the *next* one.

The Photon App Id is committed in `PhotonServerSettings.asset` on the understanding that **this repo
stays private**. A public WebGL build embeds it extractably — that needs a separate Photon app.

## Editor menu items

Everything generated lives behind `TilesSkirmish/` and every routine is idempotent, so re-running is
always safe:

| Menu item | Source | Does |
| --- | --- | --- |
| `Regenerate Art and Audio` | `TilesSkirmishSetup.cs`, `SoundDesign.cs` | Repaints every sprite in `Assets/Art`, re-synthesises the WAVs in `Assets/Audio` |
| `Build Glyph Sheet` | `GlyphSheet.cs` | Packs the icons descriptions draw inline into the TMP sprite asset under `Resources/Sprite Assets` - the last step of the regeneration, and rerun after changing `Glossary.Icons` |
| `Wire Audio Bank` | `SoundDesign.cs` | Points `AudioBank` in both scenes at every clip - run after adding one |
| `Preview Art Sheet` | `ArtPreview.cs` | Contact sheet of the generated sprites |
| `Rebuild Lobby Layout` | `UiBuilder.cs` | Two-column lobby and the character sheet, whose parts live in a body that scrolls inside its frame - add new sheet rows there, then rerun `Rebuild Portrait Layout` |
| `Rebuild Order Bar` | `UiBuilder.cs` | The five order buttons |
| `Rebuild Unit Panel` | `UiBuilder.cs` | The in-battle unit panel, its skill and passive tiles, the tile inspector's stat row, and the bots-only notice |
| `Rebuild How To Play` | `UiBuilder.cs` | The ten-page guide and the lobby button that raises it; copies the Match object's turn, heal and mist figures into the lobby - rerun after changing them |
| `Render Guide Pictures` | `GuidePictures.cs` | Photographs the board for the guide into `Assets/Art/Guide` - rerun after regenerating art |
| `Rebuild Result Summary` | `UiBuilder.cs` | The match record in the result screen's corner |
| `Rebuild Hall Bot Buttons` | `UiBuilder.cs` | The fill-with-bots checkbox and Add / Remove a Bot beside the hall's roster |
| `Rebuild Menu Buttons` | `UiBuilder.cs` | Captions and colours of the lobby and hall buttons |
| `Build Backdrops` | `UiBuilder.cs` | Backdrop + scrim behind the Great Hall |
| `Rewire UI References` | `UiBuilder.cs` | Reconnects `LobbyUI` / `BattleHUD` / `BattleView` fields by path |
| `Fit Button Labels` | `UiBuilder.cs` | Re-applies the auto-size floor to button captions |
| `Convert UI to TextMeshPro` | `UiBuilder.cs` | One-shot migration; a no-op now |
| `Clear Font Atlases` | `FontMaintenance.cs` | Empties the TMP dynamic font cache — see below |
| `Build Android APK` | `AndroidBuild.cs` | Sideloadable APK into `Build/Android`, named by version - about ten minutes of IL2CPP. `Unity_RunCommand` refuses `BuildPipeline` itself, so call `AndroidBuild.Build()` |
| `Measure Balance` | `MatchSim.cs` | A thousand bot free-for-alls and the duel matrix, logged as tables - see *Working in this project* |
| `Play Offline Against Bots` | `MatchSim.cs` | From the Lobby in play mode: a room with no connection and three bots in it |
| `Rebuild Portrait Layout` | `UiBuilderPortrait.cs` | Records each screen's portrait arrangement - battle, hall, result, lobby and How to Play - into its canvas's `LayoutVariants`, then restores the landscape scenes - rerun after any routine adds an element |

## Invariants

**Sprite GUIDs must not move.** Every generated PNG is overwritten in place so its `.meta` survives;
scenes and the `Class_*.asset` files reference sprites by GUID. Deleting and recreating a sprite
breaks every reference to it. After regenerating, `git diff --quiet -- 'Assets/Art/*.meta'` must pass,
and running the generator twice must produce zero diff (the painters and the synth are seeded).

**Run `TilesSkirmish/Clear Font Atlases` before committing.** Both TMP fonts use a dynamic atlas, so
any editor session that renders text writes rasterised glyphs, atlas pixels and OpenType tables back
into the committed `.asset` — and re-serialises them in a different order each time, which made an
unrelated commit read as +27,000 lines. None of it is source; it rebuilds on demand. If a diff ever
looks absurd, `git checkout -- Assets/Fonts` is the escape.

**Layout is code where `UiBuilder` owns it.** The original scene generator is gone, so hand-dragging
is the fallback, not the default. In `Place`, pivot is derived from anchor on any unstretched axis —
every coordinate reads as "distance from that edge". Both `LobbyUI` and `BattleHUD` run a
`ValidateWiring` guard at start that names any field whose scene reference dropped; renaming a
serialized field means re-running `Rewire UI References`.

**The scenes are the landscape layout; portrait is data.** `Rebuild Portrait Layout` places the
portrait version with `Place`, records the result into the canvas's `LayoutVariants`, and restores
every rect before saving - after running it, the scene's landscape rects must be unchanged (dump the
hierarchy before and after; only new elements may appear). `LayoutVariants.IsPortrait` is the one
test for which layout applies, and it is screen shape, never platform; `BattleHUD.TouchFirst` decides
wording, and the one input a phone needs that a keyboard does not (the Warlock typed as a name), but
never layout. Anything laid out at runtime on top of the builder's rects listens to
`LayoutVariants.ShapeChanged`, because a shape switch resets those rects under it. A *component*
that fights one shape - a layout group the portrait layout stacks by hand - goes in
`LayoutVariants.portraitOff` through the recorder's `SwitchOff`, never toggled by a listener:
`LayoutVariants` runs a layout pass before raising the event (so listeners measure at the new
canvas scale), and a group still on by then has already undone the portrait rects.

**New 9-sliced UI sprites must be authored at `pixelsPerUnit 100`.** A uGUI Image scales a sprite by
`canvas.referencePixelsPerUnit / sprite.pixelsPerUnit`; the frames were drawn at 48px, displayed at
×2.083, and looked blurry until they were redrawn at the size they are shown.

**What is inside a frame's rect belongs to its content.** The frame is a cut-corner plate with one
2px rim, clear of content 4px in from the rect, with 12px slices so anything 24px or taller keeps
its corners. The frame before it carried a second rule and corner studs 16px into every edge and
29px slices that Unity squashed on every button - captions and icons sat on the trim everywhere.
Ornament goes outside the rect (an overhanging child), never back inside it, and the slice stays
small: two of them have to fit in the shortest button.

**Anything that appears in text goes through `Ink`** (`GameTypes.cs`) — one palette shared by the
battle log and the HUD, so a colour means the same thing everywhere.

**Derive descriptions from the numbers the simulation reads.** The tile inspector's trait list is
built from the `TerrainLibrary` predicates; the character sheet's attack, skill and passive rows are
built from `ClassDef`'s combat fields, its `SkillDef[]` and its `PassiveKind`, and the sentence
behind an underlined word is written by the clause that names it (`Glossary.Term`). Only
`ExtraAbilities` is authored prose, and nothing reads it during a turn. Don't add a parallel
description table.

**Anything reachable by the mouse must be reachable by the keyboard cursor.** `CursorCell` /
`CursorShown` / `InspectCell` is not a convenience for keyboard players — it is the touch contract.
A finger has no hover state, so the cursor path (first input inspects, second commits) is the only
model that ports to a phone, and mobile is a real target. Hover already carries two whole surfaces —
the tile inspector via `UpdateHover`, the skill inspector via `HoveredSkill` — and each new
hover-only affordance is a HUD rewrite deferred rather than avoided. Touch now runs on it
(`MatchController.HandleTouchAim`): a first tap on a tile shows the cursor there and a second on the
same tile commits, a drag moves the cursor under the finger and lifting commits it, and the skill and
passive tiles are found by pointer position, so a tap leaves them described. Whatever touch adds
must keep the cursor showing exactly what lifting will do.

**Anything the fog hides, hiding hides too — effects included.** A vanished unit must be invisible on
the board *and* indistinguishable from an empty tile in the inspector — `IsHiddenFrom` is the one
predicate, and both surfaces ask it. A readout that treats "hidden" and "empty" differently leaks the
position as surely as drawing the unit would. **So does an effect**: `DrawVanish` played its arrival
puff to the whole room for a while, which put a marker on the tile the Rogue had just hidden on. An
effect is not exempt for being decoration — ask who is allowed to see it before drawing it anywhere
but the caster's own screen. **So does a name**: with four people on the board, *"Bo shoots you"*
is nearly a position. A log line about a blow goes through `TurnLog.Landed` — witnessed where it
landed, never by the thrower as such, and naming the thrower only to readers who can see them — so
blind fire confirms nothing and a shot out of the fog stays anonymous. **And a number computed from hidden ground is a readout of that
ground**: the aim overlay's cover figure is derived from terrain, so `-50%` over an unexplored tile
said "ruins" as plainly as drawing them. `BattleView.KnownCover` reasons about every tile the figure
is summed from, which is why `BattleMap.LineBetween` exists — one walk, so the sum and the fog check
cannot disagree about which tiles were involved. Before showing any derived figure, ask what it is
derived *from*. **And then ask how much of it you actually need**: that check began as "withhold
unless the whole line is known", which was over-cautious — cover only accumulates, so what the seen
tiles add up to is a floor the unexplored ones can only raise (*"-30%+"*), and a floor of a hundred
is a verdict. The rule is that the answer must not *depend* on hidden ground, not that hidden ground
must be absent.

**A bot perceives through its own fog, and estimates through the resolver's rules.** `BotBrain`
runs on the host, which holds the whole board, so every fact it reads about another unit must pass
its own `FogOfWar` and `IsHiddenFrom` first - the fog rule above applies to bots as much as to
screens. And any damage it predicts goes through `DamageAfterCover` / `BlastCells` /
`CellsForOrder`, never a local copy of the arithmetic, so a balance change cannot leave bots wanting
shots the turn refuses. Bot actor numbers start at `BotRoster.ActorBase`; test `BotRoster.IsBot`,
never a sign, because `-1` already means "nobody". What is public a bot may use as a player would -
the relic's tile and turn, the alive count - and a fire it cannot see it learns of by walking in.

**A client taking the room over proposes itself, never a neighbour.** `WatchTheHost` exists because
a host that stopped running frames cannot resolve turns — so the replacement has to be a client that
demonstrably *is* running, and the only client that can prove that is the one doing the asking.
Electing "the lowest actor number" reads as tidier and hands the room to another corpse.
`Room.SetMasterClient` is a compare-and-set, so simultaneous askers are already safe; the stagger is
politeness, not correctness.

**Damage goes through `Strike`, and `Strike` asks `MatchController.IsFriendly` first.** That one
call is also what kills scouting birds, so anything new that deals damage inherits both the
friendly-fire rule and bird deaths for free. Don't hand-roll a damage path beside it, and don't
write `== attacker` — sides are a named rule so teams would be one edit. Burning ground and the
Knight's Riposte are not thrown at anything and still go through it, as a `BlowKind`: a new way of
hurting someone is a new kind, never a second path. And what a blow does *besides* damage - a
shove, a riposte - hangs off the figure `Strike` returns, so a blow that came to nothing does nothing.

**A relic is the one thing on the board the fog does not hide, and that is the whole of it.** Its
tile and its turn are announced to the room, drawn through the fog and described on unscouted
ground, because an objective only the nearest fighter can see is not an objective. Everything
*around* it still obeys the fog: who lifted it is told only to those who watched, and a hidden
Rogue under it is drawn exactly as an empty tile is. It is placed from the map and the mist alone,
never from where anyone stands - a relic that rose fairly between the fighters would tell each
which way the others were.

**An order to strike never moves the striker, and a rule everyone has belongs on a sheet.** Six
rules were built for 0.5.0 and taken out again after being played - SETUP.md's *Tried and taken
out* has each one, what it measured, and why it went. Two of the reasons are the owner's taste
rather than a number, and apply to whatever is tried next: a melee blow that carried the striker
onto an empty tile was refused for moving a fighter who had only been told to strike, and health
back for a kill for being a rule on every class that no character sheet showed. Read that table
before proposing a mechanic; the code for all six is in the branch's history.

**A class's skills live in `ClassDef.Skills`, capped at `ClassLibrary.MaxSkills`.** Read a slot
through `SkillAt`, never by indexing — it returns null for an empty or half-authored slot instead of
throwing mid-resolution. Each `SkillKind` is handled in exactly one resolve step, named in the
comment beside the enum member. What a skill does is a field on the skill, never a test on the class
holding it — cover-piercing used to be `Class == Mage` inside the blast branch, which meant a second
cover-piercing skill needed resolver surgery instead of a tick in the Inspector. How terrain meets a
blow is now one such field, `SkillDef.Cover`, and **one field rather than a pair of flags on
purpose**: the three answers are mutually exclusive, and two booleans can be set to a combination
that means nothing. It is also the field the *view* reads to decide whether to draw an aim line at
all — a blow that arrives from above has no line, and that is the same fact as its ignoring the
ground in between, not a second one to keep in step. Raising `MaxSkills` widens the order bar and the per-unit cooldown
array in every turn payload, so it is not a free knob.

## Architecture notes

SETUP.md's *Architecture* section has the file-by-file map. The three things worth knowing before
reading any of it:

**The master client is the sole authority, and it is an elected player, not a server.** Photon Cloud
is a relay running no game code. Clients submit orders; the master resolves the whole turn and
broadcasts the result. If the master stops getting frames, the turn stops for everyone.

**All networking is `PhotonNetwork.RaiseEvent`**, never RPCs — event codes are the `NetEvent`
constants in `GameTypes.cs`. This is deliberate: no scene `PhotonView` or ViewID assignment is
involved, which is what lets parts of the scenes be rebuilt from script.

**Both clocks derive from one absolute deadline on `PhotonNetwork.ServerTimestamp`**, not accumulated
`deltaTime`, so every client shows the same countdown and a backgrounded tab snaps back into step.
The subtraction is plain `int` arithmetic on purpose — the timestamp wraps and two's-complement
wrap-around cancels in the difference. Don't "fix" it with a cast or a long.

**That clock reads zero for the first second in a room.** Every room is a new connection to a game
server, and `ServerTimestamp` is 0 until the server's timestamp comes back over it - with the hall
already on screen and its button live. A muster called in that gap stamped the opening deadline
from zero, and the first turn either resolved the instant the clock arrived or counted down from
millions of seconds, depending on the sign of that server's tick count. So nothing stamps a deadline
without asking `MatchController.ClockReady` (the muster waits - `MusterOwed`), and nothing reads one
except through `MsUntilDeadline`, which holds the phase at its start until there is a clock. A
deadline that looks long past is also what `WatchTheHost` takes a dead host for.

A shared deadline keeps clients in step and, left alone, **pays for it by eating the front of every
animation** — a client learns the turn resolved a hop late and derives a beat already that far
along, so playback starts part-way through rather than late. `latencyAllowanceMs` is one hop of
slack spent at both ends of the round trip: the host waits that long past the deadline for orders
still in flight, and schedules playback to begin that long in the future. The two halves are a pair
— input closes exactly when the clock does, which is what makes the grace a network allowance
rather than extra thinking time. Anything scheduled off this deadline has the same trap: ask whether
the client that has to *receive* the schedule can still act on all of it.

**A turn ends sooner by moving that deadline, never by resolving ahead of it.** With every order in,
`CallTheTurnEarly` stamps a nearer deadline and tells the room (`NetEvent.TurnCalledEarly`, which
names its turn so a stale one cannot close the next window). Resolving on the spot is less code and
breaks two things at once: the result lands on clients still counting down, and whoever committed
last locks everyone else's order, which the bar says can be changed until the clock runs out. The
deadline only ever moves nearer.

**What the view needs from a blow travels with the turn; the view does not work it out again.**
`ShovedOff`, `KnockedFrom` and `TurnedBackOn` are in the payload because only the resolver knows
which step was contested or which blow a guard answered - and each names a tile or a fighter, so
the view asks the fog before drawing a direction from one (`ShoveTarget`, `ParryTarget`).

Class stats live in `Assets/Resources/Classes/Class_*.asset`, not in C#, and each client reads its
own copy — treat a balance change as a version bump. Terrain is rebuilt locally by every client from
a broadcast seed through an xorshift32 PRNG (**not** `System.Random`, whose output is not guaranteed
stable across runtimes) — so **a change to a map recipe is a version bump too**, and a worse one to
miss: two builds in one room would be standing on different maps.

## Conventions

Commit subjects are imperative and describe the change in the game's terms, not the code's — "Fade
units standing in the woods", "Draw the panel frames at the size they are displayed". Work happens on
a branch off `main` and lands through a PR. Comments in this codebase explain *why* a thing is the way
it is, often the failure that shaped it; match that rather than narrating the syntax.
