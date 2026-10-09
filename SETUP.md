# TilesSkirmish — a medieval battle royale on a grid

Grid-based multiplayer battle royale. Everyone meets in one hall, picks a class, and any player
can call the muster once two are present. The match then runs on a **5-second turn**: you plan one
action, the clock runs out, and every player's action resolves *simultaneously*.

## Running it

1. Open the project in Unity **6000.5.10f1** (PUN 2.55 and URP 17.5 are already imported).
2. Put a working **PUN** App Id in `Window > Photon Unity Networking > Highlight Server Settings`.
3. Open `Assets/Scenes/Lobby.unity` and press Play. For a second player, `File > Build and Run`
   alongside the editor.

The scenes are committed source — open and edit them like any Unity scene, and nothing needs
generating before a first run. Some of the layout is also reproducible from script; see
[Layout as code](#layout-as-code) before rearranging the lobby by hand.

### On an Android phone

**TilesSkirmish > Build Android APK** builds `Build/Android/TilesSkirmish-<version>.apk` for
sideloading - copy it to the phone, allow installs from that source, open it. It takes about ten
minutes, nearly all of it IL2CPP, and is signed with Unity's debug keystore: fine for friends, not
for a store. The version in the file name is the Photon game version, so it says up front whether
the phone can join the same halls as the desktop build beside it.

The settings live in Player Settings, not in the menu item, so a build from the Build Profiles
window comes out the same: **IL2CPP and ARM64 only** (recent phones, Pixel 7 onward among them, no
longer run 32-bit-only apps), **internet permission required** (Photon cannot connect without it,
so it is not left to Unity's automatic detection), and **portrait only**: the phone game is the
[portrait layout](#the-portrait-layout), and turning the phone does nothing. Every screen has its
portrait arrangement: the lobby, How to Play, the battle screen, the hall and the result.

**Nothing is drawn under the camera cutout** (*Render outside safe area* off). With it on, the
punch-hole or notch sat over How to Play in the lobby's top corner, and over the battle screen's
turn count and Leave button - every portrait screen hangs its first row from the very top edge. Off,
Android keeps the app below the cutout, so every screen is clear of it without any layout knowing
cutouts exist. The Device Simulator does not apply this Android setting, so it still shows the top
row under the notch.

**A phone runs at sixty frames a second** (`ScreenSetup.PhoneFrameRate`). Nothing used to ask, and
what Unity gives a phone that does not ask is thirty, to save battery - it ignores the quality
level's vSync there, so the *Medium* level Android builds with made no difference. Thirty shows on
a camera that follows a fighter and on a playback of a second and a bit. Sixty rather than the
screen's own rate, because the board redraws every frame and a 120Hz phone would spend the battery
twice over on a turn-based game. It is set for Android and iOS players only, by a compile-time
test: `Application.isMobilePlatform` is also true for the web build opened in a phone's browser, and
a web build given any target but the default is taken off `requestAnimationFrame` and put on a
timer. The desktop and web builds already follow the display, and are not touched.

### Regenerating the art

**TilesSkirmish > Regenerate Art and Audio** repaints the procedural sprites in `Assets/Art` and
re-synthesises the sound effects in `Assets/Audio`. It touches assets only, never scenes. Each file
is rewritten in place so its `.meta` — and therefore its GUID — is preserved, which is what keeps
every existing scene reference pointing at the right sprite.

Only run it after changing a painting routine in `Assets/Editor/TilesSkirmishSetup.cs` or a sound in
`Assets/Editor/SoundDesign.cs`. The skill art in `Assets/Art/Skills` is external and never painted
over; that pass only enforces import settings. A *new* clip also needs **TilesSkirmish > Wire Audio
Bank**, which points the `AudioBank` in both scenes at every clip by name - the generator itself
never opens a scene.

## The loop

Each turn you choose exactly one order, then click a highlighted tile to commit it. The three orders
every class always has are on `Q` Move, `W` Attack and `Space` Hold, and skills sit on the letters
beside them, `E` then `R`. Split that way, nothing you have learned moves when you change
class, and the order bar carries only those three - the skills are cast from their own tiles in the
unit panel, which already show the art, the cooldown and the key.

| Order | Effect |
| --- | --- |
| **Move** | Walk one tile. Terrain-aware pathing, 8-directional. |
| **Attack** | Strike a tile in range that cover does not wholly block. Seeing it is not required. |
| **Skill E** | Your class's signature ability, on cooldown. |
| **Skill R** | A second ability, if the class has one. Its tile is hidden if it does not. |
| **Hold** | Recover 2 HP. |

The turn does not sit out its clock once everybody has chosen: with every order in, the clock drops
to a second and the turn goes. See [When every order is in](#when-every-order-is-in).

Resolution order is fixed: guards → movement → attacks and blasts → shoves → burning ground →
zone damage → deaths → scouts → the relic. Damage is pooled and applied at the end, so a
unit that dies this turn still lands its blow. Birds are placed last so a scout cast into a tile
someone happens to shell that same turn is not thrown away before it has seen anything, and the
relic is settled after everything, so it goes to whoever is still standing on its tile once the
turn has done its worst.

Movement is genuinely simultaneous. Two fighters stepping into the same tile settle it by
**Strength**: the stronger one takes it and the other stays put. Equal strength and **neither**
moves. You also cannot walk into a tile whose occupant is holding position — strength does not
push anyone off ground they already hold.

The tie is a deadlock rather than a coin toss on purpose. Orders are given blind and resolve at
once, so the only thing worth planning around is what the rules guarantee: *I am stronger, so that
tile is mine* is a plan, and *I probably get it* is not. Ties are usually two of the same class
anyway, where a standoff reads as fair. `ResolveMovement` is the one place to change if you would
rather roll for it.

The contest is played out rather than merely settled — see
[Two fighters, one tile](#two-fighters-one-tile).

Nothing else reads Strength. It is not damage and not a carry limit.

## Classes

Everyone steps one tile a turn. Distance is something a class buys with an ability, not something
it starts with.

**Range is an octagon, not a square.** `BattleMap.Distance` is octile — a diagonal step costs one,
but every second one costs two — so range 1 is still all eight neighbours, while range 3 no longer
reaches (3,3) or (3,2), and range 4 covers 60 tiles instead of 80. It used to be Chebyshev, which made
every corner over four tiles away "range 3" and turned diagonals into the best seat on the board.
Everything that asks how far asks this one function — attack and skill reach, sight, bird vision and
blast areas — so a highlight, a resolve and the fog cannot disagree about a shape. Walking is the
exception: `ReachableCells` counts steps, because it is a path rather than a reach. Every class
moves one tile, so today that changes nothing. The zone is its own true circle and is unaffected.

| Class | HP | Str | Range | Dmg | Sight | Abilities |
| --- | --- | --- | --- | --- | --- | --- |
| Knight | 34 | 4 | 1 | 8 | 4 | **Shield Wall** — halve damage taken this turn, and turn a blow from the next tile back for 4 (cd 3)<br>**Sword Cleave** *(passive)* — every attack strikes the three tiles facing the target |
| Archer | 22 | 2 | 5 | 8 | 6 | **Volley** — 3×3 at range 5 for 7, arcs over cover (cd 3)<br>**Scouting Bird** — a radius-2 eye up to 4 tiles away (cd 3) |
| Mage | 20 | 1 | 2 | 9 | 5 | **Fireball** — a cross of 5 tiles (the target and its four neighbours) at range 4 for 11, ignores cover, and leaves the ground burning two turns for 4 (cd 4)<br>**Wayward Bolt** — 7 damage to any tile on the map, called down from above, and lights the 3×3 round it (cd 4) |
| Rogue | 24 | 3 | 1 | 13 | 5 | **Shadowstep** — vanish and step one tile (cd 4)<br>**Swift Step** — run up to two tiles in a straight line; a crag or water on the line blocks it (cd 1) |
| Warlock *(secret)* | 23 | 2 | 1 | 8 | 5 | **Eldritch Blast** — a line out to range 4 for 10, striking everyone on it, and driving back one tile each one it actually hurts (cd 3)<br>**Pact Weapon** — a swing two tiles deep straight ahead for 12, ignoring cover (cd 4) |

These numbers live in `Assets/Resources/Classes/Class_*.asset`, one asset per class, along with
that class's portrait, skill art and per-pose board sprites. Tune them in the Inspector — including
while the game is running — rather than editing C#. The table above is a snapshot; the assets win.

Every client reads these from its own build, so two players only agree on the numbers if they are
running the same build. Treat a balance change as a version bump.

A class fills up to `ClassLibrary.MaxSkills` skill slots (currently two) and one `PassiveKind`.
Slot 0 is the signature skill: it is the one the unit panel shows the art for, and the one a class
with a single ability fills. Raising the slot count adds a tile to the unit panel and widens the
per-unit cooldown array inside every turn payload, so it is a deliberate cost rather than a free
knob. It no longer widens the order bar: that was the other half of the cost until the skills
moved off it.

### The Warlock is not on the roster

He is the fifth class and the lobby shows four. Type `warlock` anywhere on the main page - on a
phone, as your name in the name field - and the character sheet turns to him; click any of the four
portraits and he is gone again. There is no button of his own, so the sheet changing under four
unlit portraits is the whole reveal.

The name field is the way in on a phone (`BattleHUD.TouchFirst`), which has no keyboard outside a
text field; a desktop keeps the type-anywhere secret it always had. It fires only as the word is
typed (`LobbyUI.OnNameTyped`) - a name remembered from last time is not a summons - and only ever
towards him, so backspacing to a real name afterwards keeps him picked.

The mechanism is a gap rather than a flag. `ClassLibrary.PublicCount` is 4 and `Count` is 5, and
everything that *offers* a class — the lobby picker, and the hall filling seats with bots — counts
to `PublicCount`, while everything that *plays* one counts to `Count`. There is no `IsSecret`
anywhere, so no resolve step, payload or readout has to remember he exists: to all of them he is an
ordinary class. Bots never roll him, because a bot turning up as the secret class would hand it to
anybody who filled a hall.

The unlock does not survive the app. Joining writes the pick to `PlayerPrefs` — the Game scene reads
the class from there, so it must — which means a Warlock match leaves a 4 behind in the prefs.
`LobbyUI.Start` therefore clamps what it restores to `PublicCount - 1`. The word is meant to be
typed, not earned once.

`LobbyUI.ListenForSecret` reads `Input.inputString` rather than testing keycodes, so the word is
typed the same way on a keyboard that does not put W, A and K where a US one does. It also runs
*before* the picker sees the letter keys, and reports whether the letter it just took was part of
the word — A and W both step the picker otherwise, and a secret that visibly rummages through the
roster while you spell it is not much of a secret.

### A beam strikes everything in its line

`SkillKind.Beam` runs a straight line out from the caster and strikes every tile on it. Both of the
Warlock's skills are beams, which is the point of the kind existing: they differ in length, damage,
cover and what they do on arrival, and none of that is worth a second resolve branch.

The two do want different things from the tile you aim at, though, and `SkillDef.Radius` is what
says which:

- **Radius 0** — the line ends on the tile you picked. Eldritch Blast, aimed up to 4 tiles out.
- **Radius n** — the line takes only the *direction* of the tile you picked and runs n tiles
  regardless. Pact Weapon is range 1, radius 2: you point at a neighbour and swing through them
  into the tile beyond.

Both are one walk. The far end is worked out first and then `BattleMap.LineBetween` is asked for the
tiles, which is the same call `CoverBetween` and the aim overlay use — three walks would eventually
disagree about which tiles a shot involved.

**What a beam looks like is `SkillDef.Look`, not a guess from its numbers.** One kind covers a
discharge arriving down the line and a weapon swung through it, and the renderer should not be
deducing which from range or damage — the same argument as `SkillDef.Sound` and `PoseAs`. Drawn as
lightning, Pact Weapon said the Warlock was casting when he was chopping.

`Sweep` shares `DrawWeaponArc` with the Knight's cleave, because the *motion* is the same event — a
blade put through a span of ground — and that is the part worth having one of. Everything that
differs is passed in, and all three of those were the Knight's by default at first, which is why
the swing came out far too big for what it hits:

- **the sprite.** His is a wide crescent, because a cleave covers three tiles of the ring at once.
  A beam covers a straight line, and the crescent scaled to reach the end of one swept a quarter of
  the board. `fx_pact` is a conjured blade instead, drawn grip-at-centre pointing right so the view
  can anchor it on the caster and rotate it about the hand; drawn edge to edge it would pivot on its
  own midpoint, which is a blade thrown end over end rather than swung;
- **the reach.** The blade's point sits at 0.465 of the sprite's width from the pivot, so the size
  is that fraction inverted against a point landing half a tile past the last square struck. Half a
  tile, not more: a blade stopping dead on a tile centre reads as parried, and one carrying a whole
  tile past the last thing it hit is swinging at ground the skill does not touch;
- **the arc.** Forty-five degrees either side is ninety in total, which is exactly the three ring
  tiles a cleave strikes and nothing like a straight line. A sweep gets seventeen, so the blade
  comes down *along* the line rather than fanning across it.

The line stops at the first crag. A beam strikes everything *in* the line and a mountain is in the
line; without the stop, the tiles past it stayed in the list, the preview washed them, and `Strike`
then quietly dealt nothing to each because cover had already reached a hundred. Stopping in
`BeamCells` makes those two answers one answer.

**The preview cannot always apply that stop.** A line that ends one tile short over ground nobody
has scouted says "crag" as plainly as drawing one — the same leak as the aim overlay's cover figure.
So `MatchController.BeamFullLine` hands back the untruncated geometry and `BattleView.KnownBeam`
re-applies the stop only at crags the player has already seen. Over explored ground the two agree
exactly, because both stop on the same predicate. Over unexplored ground the wash over-promises,
which is the honest answer: you find out what was in the way by firing at it.

### Being driven back

`SkillDef.Shove` is how many tiles a blow pushes whoever it hits, directly away from the tile it was
thrown from. A field on the skill, never a test on the class — the same rule as cover-piercing.

Direction is the sign of the offset on each axis, which is the eight-way compass the board already
moves on, measured from the caster's square rather than from the tile before the victim on the line.
A beam arriving diagonally therefore pushes diagonally. The push happens only if the tile behind is
passable and nobody is standing on it: it never crushes anyone into a crag, and it never stacks two
units on one tile. Failing to move is announced, because a blow that visibly should have moved
someone and did not reads as a bug — the same argument as announcing a blocked shot.

**Only a blow that landed moves anybody.** `Strike` returns the damage it dealt — 0 for an empty
tile, one of your own, or someone the terrain sheltered completely — and the shove is queued on that
figure rather than on the victim merely standing there. Queued on presence, a unit that the ruins
had entirely shielded was still thrown a tile backwards: the log saying they were shielded from it
while the board showed them knocked off their feet by it. Partial cover still shoves, because the
blow still arrived; only a blow that came to nothing does nothing.

That return value is what any *other* non-damage consequence should hang off too. A blow's side
effects and its damage must agree about whether it happened.

**Pushes are queued during offence and applied in one pass afterwards**, in unit order and once per
victim. Applied as each beam resolves, the second half of a line would be measured against tiles the
first half had just emptied, and two Warlocks firing at each other would resolve differently
depending on the order the units happened to be listed in.

`ResolveShoves` runs after all damage is worked out and *before* the mist. Being driven into the
mists is what a shove is for, and a push that did not cost the wither would be a push into nowhere.

**The throw is drawn after the walk, on the beat the blast lands.** `KnockedFrom` is appended to the
payload carrying the tile the victim was *standing on* when it hit — not the one they land on, which
the cell array already has. Both ends are needed because a unit can walk and then be hit: from the
start-of-turn snapshot and the final cell alone the view draws one smooth stroll along a line the
unit never took. Given the middle, it walks them to where they were struck and throws them from
there. The step still happens in full first; a unit gives one order, and a knockback that began
before it finished moving would be a blow landing early.

`KnockCurve` overshoots and settles rather than easing to 1. Being shoved is not a movement the
victim chose, so it cannot start gently — the leaving is near-instant, it carries past the tile, and
the fighter picks itself up onto it. An ease to 1 and no further reads as a second walk, which is
exactly what this exists not to look like. It starts at `StrikeAt`, the moment the discharge is
drawn arriving, so cause and effect are legible; the shove sound at `ShoveAt` lands two hundredths
later and reads as the same event.

It borrows `sfx_shove` from the tile contest. Both are mass hitting mass and the clip already is
that, so the second event takes the first one's sound rather than earning a near-identical twin.

### Sword Cleave

The Knight's basic attack carries into the two cells flanking the one aimed at — the three
neighbours spanning a quarter of the compass. Swinging east catches north-east and south-east with
it; swinging north-east catches north and east:

```
hitting right       hitting up-right
    x x .               x . .
    x o .               x o .
    x x .               x x x
```

It applies only to an adjacent target, which for a range-1 class is every target. A class with
reach and a cleave would be striking three tiles from across the field, which is not what a sword
does. `BattleMap` carries a compass-ordered ring for this: the neighbour order the BFS already had
is arbitrary, and cannot answer what is *beside* a direction.

A cleaving attack plays a **blade arc** instead of the ordinary slash: `fx_cleave` drawn a tile out
from the Knight and rotated from 45° behind the target to 45° past it, so the ground the sweep
wipes is exactly the arc the rules damage. The shape of the area is invisible in the numbers, and a
player who only ever sees the tile they clicked would never learn it.

**±45° is a rule, not a look.** Ring steps are 45° apart, so that span *is* the three struck tiles.
Anything the swing needs in the way of weight comes from the blade — the sprite's beads run 98°
back from the leading edge at rising width and opacity, so the trail does the widening and the
effect never claims ground the rules leave alone. The arc radius (0.66 of a sprite drawn three tiles
across, so one tile out) is the other number that must not move.

**The motion snaps.** It used to be a `SmoothStep` across 0.18–0.78 of the beat, and SmoothStep
eases *in* as well as out — the one shape a sword swing is not, because a blade does not creep into
the strike. It is now a quartic ease-out over 0.32–0.62: half the window, opacity up in a frame and
a half, the whole arc crossed in eight frames at 60fps, and the rest follow-through and trail. The
blade passes the target at 0.368, three frames before the impact flash at 0.42, so the swing reads
as causing the hit rather than wandering through it.

Aiming shows it too. While a cleaving class is choosing an attack, the two flanking tiles are
outlined in the footprint's colour - the attack tint lifted, as a blast's tiles are - and the tile
aimed at in **white** among them (see [the aimed tile](#the-aimed-tile-is-white)). They were a
*paler* wash of the attack tint for a long time, so the three would not read as three separate
choices; paler, over a ring of eight tiles the range highlight had already outlined in that tint,
was nothing anyone could see, and the preview's three tiles looked like the other five.

### Aiming a blast shows the square it lands on

The same idea, for the skills with a `Radius`. The range highlight answers *"where may I place
this"* — for Fireball that is eighty tiles — and says nothing at all about the eight neighbours that
come with whichever one you pick. A 3×3 is easy enough to count off in your head and impossible to
count off in five seconds while also reading the board, and the difference between catching two
enemies and one is usually a single tile of placement.

So the whole footprint lights up as you move the cursor, and stays lit once the order is in.

A **scouting bird** had the same preview for the patch it would watch, and lost it: the patch is
outlined once the bird is up instead - see [Scouting birds](#scouting-birds).

The footprint's outline is the skill's own `SkillDef.Shape`: `Round` is everything within the
radius, `Cross` keeps only the tiles in line with the centre. Fireball is a `Cross` - the target and
its four neighbours. `MatchController.BlastCells` is the only reader, and the resolver, this
preview, the fire drawn on impact and the bots all ask it, so changing a shape is an Inspector tick
with nothing else to keep in step.

**It is lighter, not fainter — and that distinction is the whole trick.** The obvious move is the
one the cleave preview makes, dropping the tint's alpha, and here it produces nothing you can see:
`ui_highlight` is an *outline*, not a fill, and every tile of the footprint already has one from the
range wash, so a dimmer ring drawn over a brighter ring is invisible. The footprint is the subset of
the range that matters most, so it has to read as *more* — the tint lifted a quarter of the way to
white and drawn at nearly full opacity (`blastPreviewLift`, `blastPreviewBoost`,
`BattleView.FootprintColor`).

The middle tile is part of it. A ring of eight with a hole in it reads as a donut rather than as a
square, and all nine take the same damage.

#### The aimed tile is white

The tile the order is given on is outlined in the reticle's white, and the rest of what the blow
strikes in the footprint's colour: a blast's middle, the tile a cleave is swung at, the tile a beam
is pointed down the line to (`BattleView.PaintAimedTile`). The footprint was one colour throughout
at first, on the reasoning that the reticle says which tile was placed. That is true and no help in
*moving* one - the question while aiming is "which tile do I shift to shift this", and a thin cross
over a fighter in a field of identical outlines did not answer it at a glance.

- **The lift came down from a half to a quarter to make room for it.** Lifted halfway to white, the
  footprint was too near the white of its own middle to tell from it.
- **Only while aiming.** Once the order is in, that tile wears the committed gold, which is a colour
  of its own already.
- **An order's glyph takes the order's colour on that tile.** The badge in the tile's corner is
  bare white strokes for Move and Attack, and the Attack sword's blade lies exactly along the edge
  now outlined in white - it was simply gone. A skill's art is a picture and needs nothing.
- **The same white is the aimed tile in a shape's pop-up** (`Ink.Aim`, `Glossary.AimedAt`), so the
  picture on the character sheet and the board agree about which tile is which.

The footprint comes from **`MatchController.BlastCells`**, the same call the resolver strikes
through — for the reason `CellsForOrder` is shared, and more so: a preview that worked the square out
for itself would drift from what actually lands, and drift in *this* is the one thing it must not
do.

### Hiding

**Shadowstep** takes the Rogue out of sight and moves them one tile — or none, since aiming your
own tile is allowed and standing still unseen is a real choice when every way out is watched. The
shroud closes over them *before* the step, so what an onlooker sees is someone disappearing rather
than someone appearing elsewhere.

It lasts **the turn it is cast and the two after it**, and ends the instant they strike or are struck.
That is what keeps it a way to move rather than a way to fight: you cannot open from hiding without
leaving it, and a lucky blow into the right tile drags them out. Four turns to recharge.

A hidden unit is not drawn to anyone else — not faded, not drawn. Your own is drawn at
`vanishedAlpha` so you can tell you are hidden while still seeing the piece you are commanding.

**Coming out is drawn too** (`BattleView.RenderUnveils`): the shroud run backwards - the cloud
opening out and thinning, the ring thrown wide - with the figure coming up through it, from nothing
for an onlooker and from the faded piece for its own player. There was nothing here before: a Rogue
whose turns ran out was simply standing there again, and their own cue was a figure a little more
solid than it had been, on the turn it matters most to know you can be seen. The host marks the
turn it happened (`MatchController.MarkUnveiled`, set where the hiding is broken and where it runs
out), because the state only says a fighter is not hidden *now*, which is true of nearly everyone.
It plays from the start of the playback - the state a turn arrives with is the state after it, so
that is when the figure is first drawn - and it is drawn on the figure, only where the figure is
drawn (`Drawn`), so it marks no tile an onlooker could not already see them on.

On the sheet the skill reads *"Step out of sight, or vanish on the spot, and gain
**Invisibility** for ⌛3."* The three is `MatchController.VanishTurns`, quoted by
`SkillDef.VanishClause`; the skill's authored sentence used to say "3 turns" itself, the one number
on the sheet that a balance pass could have left behind.

Two things enforce it and both matter:

| Where | Rule |
| --- | --- |
| `BattleView.RenderUnits` | hiding beats line of sight — a vanished enemy is not drawn standing in the open beside you |
| `BattleHUD.DescribeOccupant` | a hidden tile reads exactly like an empty one |
| `BattleView.DrawVanish` | the puff at the tile stepped *to* is drawn only for the Rogue |

That third one was a leak for a while and is the easiest kind to miss, because it is not a readout
at all. The shroud closing over the tile the Rogue *left* is public and should be — it is what makes
the ability read. The puff at the far end is a different thing wearing the same art: a marker on the
tile they are now standing on, played to the whole room, pointing at exactly what vanishing exists
to hide. An onlooker did not see the Rogue, but they saw where to swing.

The inspector is the easy one to forget. A panel that says *"No one here"* for an empty tile and
anything else for a hidden one has given the position away as surely as drawing the unit would
have. Like the fog, this is presentation-side: the master broadcasts everything and each client
declines to draw it, so a modified client could see through it. Same caveat, same reason.

### Wayward Bolt

The Mage's second skill has **no range at all** — it strikes any tile on the map for 7, seen or
not, and grants vision of that tile and the ground round it for two turns, the one it is cast on
included (`UnitState.RevealCell` / `RevealTurns`, revealed out to the skill's own `Radius` - 1, so
the 3×3). The sheet says so in those words - *"...and grants vision around it for ⌛2."* - with the
two read off `MatchController.RevealTurns`; it said *"lights the ground around it for a moment"*,
which is a length nobody can plan on and a different verb from the bird's for the same thing
(see [Icons and underlined words](#icons-and-underlined-words)). The radius is what the
bolt *shows*, never what it hits: the blow is still the one tile, and the character sheet puts it
under the eye rather than the area icon so the two are not confused - *radius 1*, as the bird's is
*radius 2* and a fighter's own sight is one number beside the same eye. It read *3x3* for a while,
a second way of saying how far something sees. It was radius 0, the struck tile alone, before.

It is mostly a way to buy information, and it is the answer to hiding: damage drops a unit out of
the shadows whether or not the blow was aimed at something the caster could see. Aiming it washes
the whole board in a much fainter highlight than an ordinary range — at that size the usual wash is
a sheet of colour rather than a range, and the point being made is "anywhere".

It is **called down from above** — `CoverRule.FromAbove` — so only what the target is standing in
takes anything off it, and no aim line is drawn while you point at a tile, because nothing travels
there. That is a correction as much as a design choice: see
[Not everything travels along the ground](#not-everything-travels-along-the-ground) for how badly the
line rule was blanking it.

Note that *"seen or not"* stopped being what makes it special once cover replaced line of sight as
what stops a shot — every attack can now be aimed at ground its owner cannot see. What is left is
unlimited range, near-immunity to cover, and the reveal, which is still a real ability but a
narrower one than it was. Worth watching in a playtest rather than pre-emptively rebalancing.

The reveal grew back some of that once blind blows stopped reporting what they found (see
[Blows are witnessed where they land](#blows-are-witnessed-where-they-land)). The lit ground is in
your fog when the turn's log is read, so the bolt is the one blow thrown into the dark that comes
back with an answer - by the ordinary rule, not an exception to it.

### Scouting birds

The Archer sends a bird up to 4 tiles away — **seen or not**, because being able to look behind the
crag is the whole ability. It watches the radius-2 octagon around it and **ignores line of sight**: a scout
bound by the same rule as a pair of eyes on the ground would be worth nothing.

Both numbers are the Scout `SkillDef`'s own `Range` and `Radius`, read straight off the class
asset — how far it is thrown and how much it sees are balance knobs, so neither belongs in C#.
`Radius` is measured like range (see [Classes](#classes)), so 2 is the 5×5 less its four corners.

One bird per player. Casting again replaces the one already up. A bird has no health worth the
name — anything **hostile** that touches its tile takes it down, and the mist takes one left in
dead ground, so a scout cannot be parked forever over the part of the map its owner can never
reach. Its owner's own blows pass straight through it: bird deaths go through the same
`IsFriendly` check as damage to a fighter (see [Sides](#sides)).

A bird also **falls with its Archer**. Once the owner is killed or leaves, `GroundOrphanedBirds`
takes it down at the end of that same turn, after the deaths are settled. Left up, it went on
watching for nobody and soaking up blows meant for the living. A dead Archer cannot send a new one,
because casting already refuses a caster who is not alive.

Every blow lands through one `Strike`, and `Strike` is what kills birds, so a new way of dealing
damage cannot quietly forget they exist.

A bird obeys the fog like everything else, so an enemy can only shoot the one they can see. Your
own is always visible, because it lights its own tile.

Nothing is previewed while you aim one. Once it has landed, the ground it is watching has **one
faint line round the whole of it, in the gold of its ring** (`BattleView.RenderBirdWatch`,
`birdWatchColor`, `birdWatchWidth`) for as long as it is up - on its owner's screen only. Sight you
have by standing somewhere explains itself; sight a bird lends does not, and the line is what says
which lit tiles go dark when it is shot down. The patch comes from `FogOfWar.CellsAround`, the call
that opens it, so the line cannot claim a tile the bird does not see.

**The ground a Wayward Bolt lit gets the same line**, in the bolt's purple and fainter
(`boltLightColor`), for as long as its light lasts and from the moment the stroke lands. It is the
same question - which of these tiles am I only seeing for now - and one routine draws both
(`OutlinePatch`).

**The line glows, slightly, and the glow breathes** (`BattleView.WatchStroke`). The line alone was
a border, and a border reads as a fact about the ground. What it marks is sight on loan - a bird
that can be shot down, a light gone in a turn - and a line that is lit and slowly breathing says
the ground inside is being held open by something. Slight on purpose: it lies under every aim made
across it. The glow is **a run of soft discs along the line, not a soft-edged bar**: a bar the
width of the glow was drawn first and was right along a side, but each turn of the line is five
short strokes, and a bar far wider than it is long is a sliver - five of them fanned round a corner
drew a small starburst at every turn of the patch. Each disc carries the light of the length it
stands for, so a side and a corner come out equally bright.

It is the patch's edge and not an outline on each tile. The first version outlined all twenty-one,
which was a second range wash on a board that already has one while you aim. A side is drawn
wherever the tile past it is not watched, the board's own edge included.

**It is the tile highlight with the inner sides left out, not a second kind of line.** A hairline
on the gap between tiles with wide round corners was tried first and looked like something else
drawn on the board. So the stroke, how far it sits inside the tile and the turn of its corner are
`ui_highlight`'s own measurements (`birdWatchWidth` 0.075, `birdWatchInset` 0.0625,
`birdWatchRound` 0.14, all fractions of a tile) - change the sprite and these follow by hand.

The line is walked by the corners between tiles: it turns wherever an odd number of the four tiles
round a corner are watched, each side stops short of a turn, and the turn is filled with five short
strokes bending inside the one tile of the four that differs from the rest - the same curve whether
the patch juts out there or is notched.

**A bird that is lost goes down rather than blinking out.** A dead bird is simply absent from the
turn's payload, so it used to vanish on the first frame of the playback, before the blow that
killed it had been thrown. `MatchController.BirdsLost` is the birds that were up when the turn
began and are not after it - compared against the last payload's birds, not against `Birds`, which
on the host is already the outcome when its own result arrives. `BattleView.RenderBirdFalls` draws
each one hovering as before until the blows land (`hitFlashStart`), flushed like a struck fighter,
then tumbling forward to its own shadow and fading by `t 0.94`. Shot down, taken by the mist and
fallen with its Archer all play the same. A bird its owner *replaced* is not in the list - that
one was called back, not killed - and still simply goes.

It is seen by whoever can see the tile, and by its owner regardless: the owner's sight of that tile
was the bird's own and leaves their fog with it, but they were watching through it when it was hit
and the log tells them it fell in any case.

### Nothing to aim with once the match is over

The world's rim and everything drawn to help give an order - ranges, the hover outline, the cursor,
the committed tile, the aim line, the doomed band, the bird's line - are drawn only while a match
is being played (`BattleView.InBattle`: planning or resolving). They used to carry on under the
result screen, where the mouse went on outlining tiles on a board nobody was playing. What happened
on the board - fires, the relic, birds, the last blow's aftermath - stays.

It is drawn flying rather than perched: three frames of a wingbeat cycled 0-1-2-1, a third of a
tile above the ground, with its owner's ring on the tile below. The ring is the bird's shadow and
its ownership mark at once — without something on the ground, a sprite that far up its own tile
reads as belonging to the tile above it.

On the turn it is cast the bird **flies there**: straight from the archer to the target over
`t 0.08 - 0.68` of the playback beat, climbing to cruising height as it leaves. It is deliberately
not drawn sitting on the tile during that flight — a bird cast this turn exists in the state the
instant the turn resolves, so without `BattleView.StillInFlight` you got one copy already perched
and a second still crossing the board.

### Riposte

`SkillDef.Riposte` is what a blow struck from the next tile costs whoever struck it, when it lands
on a raised guard. Shield Wall's is 4.

Halving what lands is worth having and asks nothing of the attacker - they hit for half and were no
worse off for swinging at a shield. This is the half that makes guarding a *read*: brace on the turn
someone closes to strike, and the blow costs them. Only from the next tile, because a shield does
not answer an arrow; only a blow that landed, for the reason a shove hangs off the same figure.

It goes back through `Strike` with the two fighters swapped (`BlowKind.Riposte`), so it is the
guard's blow in every way that matters - theirs to be credited with, and theirs to fell someone by.

**The Knight answers with the shield.** On the beat the blow lands he turns on whoever struck him,
goes from the square guard to the parry pose (`UnitPose.Parry` - see
[Character art](#character-art)) and punches the shield out `parryReach` of a tile; the striker,
who came in on a lunge, is thrown back off it to `rebuffRecoil` past their own tile and steps home.
The ward still flashes gold for as long as the parry takes. It was only the flash before, and a
ring changing colour over a figure standing still said that something had happened and not what.

| Piece | Rule |
| --- | --- |
| Who was struck | travels in the turn payload: `TurnedBackOn`, one unit index per unit or -1, the first striker where a guard answered two. Only `Strike` knows - which blows count is reach, cover and what landed - and the view working it out again from the orders would be a second copy of the rule |
| When | from `hitFlashStart` to `ParryUntil` on the blow clock. Nothing about a figure moves before the blow that causes it has landed; a shield that came up early would say a blow was on its way |
| The shield's direction | shown only to a screen that can see the striker (`BattleView.ParryTarget`), **your own Knight included**. A shield thrown out to the north-east says somebody is standing there, and the log already keeps a striker it cannot see anonymous even to the fighter struck. Unseen, the parry is the pose on the spot, facing the way it already was |
| The striker's recoil | no fog test. It runs back along the striker's own lunge, at the tile they named themselves, and the figure over their head already says a guard answered |
| A guard that fell this turn | no parry - going down is the last thing a figure does |

The two curves are opposites on purpose. A lunge is a sine: the striker chooses to go and chooses
to come back. The parry is out in the first fifth of its window, held, and home slowly, because a
reaction has to be all the way out on the frame the blow arrives or it reads as flinching after
being hit - and the striker leaves a moment *after* that, when the shield is at full reach, so it
is cause and then effect on two figures a tile apart.

It was first built with a quarter-tile reach and no recoil. The parry pose already holds the shield
a third of a tile out and the striker is leaning in by `lungeDistance` from the next tile over, so
the shield was drawn over the striker's whole body: a bash that hid the thing it hit.

The sheet says only that the guard **gains** it - *"Halve all damage taken this turn and gain
Riposte."* - and the name's own pop-up says what it is: *"A counterattack while the guard is up:
whoever strikes you from the next tile takes 4."* It was put as *"a blow struck from the next tile
costs whoever struck it 4"*, which is the rule exactly and read as a tax rather than as the guard
hitting back.

### Burning ground

`SkillDef.Linger` and `LingerDamage`: how many turns the ground a blast struck goes on burning, and
what it deals to anyone standing in it when a turn ends. Fireball's are 2 and 4.

**It is the Mage's way of saying where somebody may not stand**, which is a different thing from
damage. A fighter who keeps moving is very hard to hit, and what makes one readable is taking tiles
away from them. Four points is small enough to walk through when it matters and certain enough that
most people go round - and a relic's tile set alight on the turn it ripens is a decision for
whoever wanted it.

- The fire is its caster's. It passes through them like any blow of theirs, it downs a hostile
  bird, and what it kills is their kill (`ResolveFires` sends each tile through `Strike` on its
  owner's behalf, as `BlowKind.Ground`). It outlives them: a fire does not go out because the one
  who lit it fell.
- It bites **after the shoves and before the mist**, for the reason the shoves sit where they do:
  being driven into a fire has to cost what being driven into the mist does.
- A fire lit this turn does not bite this turn - the blast already took its share - so `Linger 2`
  is the two turns *after* the one it was thrown on.
- A tile burns once. A second blast over ground already alight takes it over rather than stacking.
- Cover takes nothing off it, and a guard still halves it.

**Only on tiles the viewer can see**, on the board and in the inspector alike - it is an effect, and
an effect obeys the fog. The inspector says whose it is and how long it has, in the icons the sheet
uses: *"Burning [damage]4 ⌛2"*, or *"Your fire [damage]4 to enemies ⌛2"*. It gutters on its last
turn, so "this goes out" reads off the board.

Each tile is **two short trails of fire**, one behind where a fighter stands and one before, set
off to opposite sides, under a glow no wider than the tile (`BattleView.PaintFire`,
`PaintFireTrail`). A trail is a white-hot bed along the ground and three banks of `fx_flame`
standing on it, dark red at the back, orange, then yellow, wide enough to overlap and lower towards
its ends. Which side each trail leans to is the tile's own hash, so the five tiles of a Fireball do
not repeat one arrangement. What it was before, and why not:

- **Three tongues round the tile's middle** read as a count of candles - fire is brightest and
  unbroken at the bottom and only comes apart at the top, which is what a trail's shared bed is for.
- **One body from edge to edge along the foot of the tile**, built so tiles side by side read as a
  single line. They did, as a bar across the bottom of each tile with the rest of it unlit: a
  burning skirting board. Two trails at two heights put the fire on the tile's area, and each stops
  short of the sides, so a burning tile is plainly *that* tile. Its glow was 1.6 tiles across and
  washed half of each neighbour, which read as them burning too.

**A fire is drawn through the whole of its last turn.** The state that arrives with a turn is the
state after it, so a fire burning down to nothing had already left `Fires` while its last bite was
still being played. `MatchController.FiresOut` lists the tiles that went out, or were lit over, in
the turn now playing - noted by the host as it resolves and worked out by a client from the two
lists - and the view keeps those burning until the playback ends.

### Sides

`MatchController.IsFriendly` is the single answer to "are these two on the same side". Today every
player is their own side, so it is an equality test on actor number — but it is a named rule rather
than an `==` scattered through the resolve steps, because everything a player owns has to agree
about it. Adding teams, summons or allied NPCs is one edit there rather than an audit of every
place something takes damage.

## Terrain

| Tile | Behaviour |
| --- | --- |
| Open ground | nothing |
| Woods | passable, **blocks line of sight**, 30% cover |
| Crag | impassable, blocks line of sight, **100% cover** |
| Water | impassable, see over it, no cover |
| Ruins | passable, **50% cover** |

Cover counts for a shot that crosses a tile as well as one that ends on it. The only tile that never
counts is the shooter's own — see
[The shooter's own tile never counts](#the-shooters-own-tile-never-counts).

### Sight and cover answer different questions

**Line of sight decides what you can see. Cover decides what you can hit.** They used to be the same
test, which meant a tree between you and a tile made that tile unshootable as well as invisible —
one rule quietly doing two jobs, and doing the second one as a hard yes or no.

Cover is now the only thing that stops a shot. `BattleMap.CoverBetween` walks the same Bresenham line
`HasLineOfSight` does and **adds up** the cover of every tile it crosses, plus the target's own,
capped at 100. Reaching 100 stops the shot outright; anything short of it takes that percentage off
the damage. So one wood is a 30% tax, three in a row stop the arrow, and a crag stops it alone.

That last part is why a crag is 100% rather than the 0% it used to carry: it stopped shots only as a
side effect of blocking vision, and with that gone it had to hold the stopping itself. The result is
the same board behaviour expressed as one rule instead of two.

### The shooter's own tile never counts

That is the single exemption, and it is the one asymmetry in the rule. **Cover is what you put
between yourself and an archer, and the square you are firing from is not between anything** — so an
archer standing in woods is neither helped nor hindered by them when loosing. Counting it would mean
taking cover made your own shots worse, which is nobody's idea of cover.

Everything from the first step onward does count, the target's own tile included. That is what keeps
standing in ruins worth doing: it is simply the last term in a sum now rather than the only one, and
a shot that also crosses a wood on the way finds 80% waiting rather than 50%.

Cover is measured **from the attacker** inside `ApplyCover` rather than read off the victim's tile,
so a cleave flank and every cell of a blast each work out their own figure without any of them
asking separately.

What this changes in play: you can now fire into ground you cannot see, and you simply will not know
what is on it. Measured over 40 seeds, expected damage delivered to a random reachable tile:

| Range | Old rule (line of sight) | Now | |
| --- | --- | --- | --- |
| 1 — Knight, Rogue | 96.1% | 96.1% | unchanged, and necessarily so |
| 2 — Mage | 89.6% | 92.3% | |
| 4 | 79.7% | 84.7% | the Archer's attack when measured; it has since reached 5 |
| 5 — Archer, Volley | 75.5% | 81.3% | measured on Volley, which has been 5, then 4, and is 5 again alongside the attack |

Range 1 being *exactly* unchanged is not a coincidence and is worth keeping as a check on any future
edit here: at one tile the only thing on the line is the target's own square, so the sum has to
reduce to what the old rule already did. If that row ever moves, the walk is counting the wrong
tiles.

### Sight is mutual

**If you can see someone, they can see you.** Bresenham breaks ties towards the end it starts from,
so a line walked from the looker is not the same line walked back. Measured over 40 seeds, 2.8% of
tile pairs within six had one-way sight, and it clustered on the knight's-move offset: **7.7% of
pairs two tiles apart**. One side saw and shot the other through a gap while the other's own line ran
into a crag, so a unit could be shot turn after turn by an enemy its board never drew. Bots, which
see through the same fog, stood still and healed while it happened.

`LineBetween` therefore always walks from the lower-numbered tile of the two and reads the result
back in whichever direction was asked for, and `HasLineOfSight` asks it rather than walking its own
line. One-way pairs are now zero. Cover inherits the same fix: a shot from A to B and one from B to A
cross the same tiles, and only the endpoint rule (shooter exempt, target counted) differs.

### Aim at anything in range; find out by firing

**Targeting is geometry and nothing else.** Every surface that offers tiles offers `CellsInRange` —
the square of the reach, clipped to the board, and no test of what is in the way.

There used to be a second version, `CellsInReach`, that dropped any tile with a hundred percent of
cover on the line. It looked like the careful answer and it was **a fog leak**: the tiles it dropped
went missing from the range wash, so a hole in your own highlight told you a crag was there on ground
you had never scouted. Measured over 40 seeds, an Archer standing anywhere passable had 11.2% of its
in-range tiles withheld, and 5.0% of those holes pointed at cover the archer had never seen — enough
that 13.5% of standing positions leaked at least one crag they had no business knowing about. It
also meant you could not even *try*, which is not how not-knowing should feel.

So the offer is the reach, and **whether the shot arrives is settled where it is thrown**:

- a fully covered line deals no damage and **says so in the log** — *"X's shot is blocked."* An order
  that resolves into silence reads as the order having been dropped, which is a bug this project has
  already had once;
- firing still costs the turn, still breaks your hiding, and the throw still plays out — the view
  animates the recorded action, not whether it landed. **A blast still spends its cooldown**: you
  threw it, and a crag stopping it in mid-air does not un-throw it;
- the cursor badge says *"blocked"* as soon as ground you have already scouted adds up to a hundred,
  wherever the tile you are pointing at happens to be, and stays quiet only when the answer would
  depend on ground you have not seen.

**A cover-piercing blow is stopped too, and says so.** `AimCover` used to return nothing at all for
`CoverRule.Ignored`, on the reasoning that nothing stops it. Only half of that is true, and it was
the wrong half: ignoring cover means piercing what shelters the *target*, not lobbing a fireball
through a mountain, and `ResolveOffence` has always refused the throw outright when the line to the
centre reaches a hundred. So the badge stayed silent, the blocking cross never appeared, and the
Mage could spend a four-turn cooldown on a crag he was looking at. It still owes no *percentage* —
ruins take nothing off it — so everything below a hundred is suppressed and only the stop is
reported.

Worth noting a hundred can be reached without a crag: two tiles of ruins on the line make it, and
the resolver refuses the throw there too. A beam is the exception, and deliberately — it stops at a
tile that is *itself* total, because a beam is blocked by a wall rather than by haze, while what it
loses to accumulated cover is taken off its damage per tile.

Which gives the intended shape: you can shoot into the dark, and what you learn is worth what you
paid for it. **What you learn is the ground, never who was on it.** A shot stopped short tells you
something solid stood in the way, because you watched your own arrow stop. Whether one that got
through found anybody, nothing tells you - not the log, not a sound, not a figure over the tile.
Firing blind is a gamble, and a confirmation would settle the gamble for you; see
[Blows are witnessed where they land](#blows-are-witnessed-where-they-land). The ways to look are
the ones that cost something: a scouting bird, Wayward Bolt's light, or walking there.

### Not everything travels along the ground

Cover along the line is the rule for anything *thrown across* the board. Some things are not, and
`SkillDef.Cover` — a `CoverRule` on the skill itself rather than a rule about the class carrying it —
says which of three ways a blow meets terrain:

| `CoverRule` | Cover counted | Aim line drawn | Who has it |
| --- | --- | --- | --- |
| `AlongTheLine` | every tile from the caster to the target, the target's own included | yes | basic attacks, and every skill not listed below |
| `FromAbove` | the target's own tile and nothing else | **no** | Volley, Wayward Bolt |
| `Ignored` | none at all | yes | Fireball |

One field rather than a pair of flags, because the three are mutually exclusive and two booleans can
be set to a combination that means nothing. Giving a second skill any of these is an asset edit, not
another branch in the resolver.

**`FromAbove` is one fiction with three consequences**, which is the reason it is one field. An
archer's volley goes up and comes down, and a wayward bolt is called down out of the sky — so the
crag halfway there was never in the way. That means: nothing on the line taxes the damage, and
**no aim line is drawn**, because drawing one would claim the ground between had something to do
with it.

`Ignored` is narrower than it sounds: it pierces what is *sheltering the target*, not the mountain
in between. A crag still stops a fireball landing past it.

Neither of those changes what you may **aim at** — every targeting surface offers range and nothing
else. See [Aim at anything in range; find out by firing](#aim-at-anything-in-range-find-out-by-firing).

#### What this fixed

Wayward Bolt has no range limit, so its Bresenham line crosses most of the board — and under
`AlongTheLine` those lines routinely summed past 100%. Measured over 40 seeds of a 16×16 board,
every passable tile to every other:

| | Old (`AlongTheLine`) | Now (`FromAbove`) |
| --- | --- | --- |
| Average damage kept | 56.7% | 95.5% |
| Dealt **zero** | 26.3% of shots | never — a unit cannot stand on a 100% crag |

Broken out by distance, the share of bolts that landed for nothing was 4.4% at 1–3 tiles, 16.1% at
4–6, 30.3% at 7–10 and **47.0% at 11 or more** — that is, the skill failed most often at exactly the
range that is its whole reason to exist, and said so with *"is shielded from"* as though it were
working as designed. The doc used to claim the bolt ignored cover; it never did.

Across the 715,988 shot pairs within 5 tiles, the new rule is never *harsher* than the old one — it
is unchanged in 70% of them and takes less off in the other 30% — so nothing on the board became a
worse place to stand.

Woods and crags are still the ambush terrain, but for a sharper reason: they hide you outright while
only taxing what shoots back.

## Battlefields

Every match is fought over one of five kinds of country, drawn from the seed like the terrain
itself (`BattleMap.Theme`), so every client names the same field without being told. **It is only a
recipe**: the five kinds of ground and every rule about them are the same on all of them. What
changes is how much of each there is and how it is laid.

| Field | What grows there (3,000 maps) | What it is like |
| --- | --- | --- |
| **The Marches** | 81% open, 8% woods, 4% crag, 4% water, 2% ruins | The one recipe the game used to have |
| **The Deepwood** | 35% woods | Short sight, and cover on almost every line |
| **The Fens** | 20% water | You can see across it and cannot cross it; the dry ground between is where everyone meets |
| **The Broken Keep** | 8% crag, 6% ruins | A walled ruin round the middle, a gate in each side - the last rings are fought inside it |
| **The Crags** | 20% crag | Ridges that stop a shot dead; few lines are clear |

It used to be the one recipe, and the same four blobs of woods in a different place each time read
as the same map. The field is named at the horns - *"The horns sound over the Fens."* - on the
idle inspector for the rest of the match, and in the match summary, because "the Mage won" and "the
Mage won in the Deepwood" are different findings. Each also washes the whole board in one colour
(`BattleView.themeTints`), kept close to white: it is there so two fields do not open on the same
picture, not to repaint the terrain.

**Any tile you can stand on, you can walk to any other.** Nothing used to guarantee that; the one
recipe rarely cut the board in two, so it was left to luck. The Fens and the Crags make islands
routinely, so `BattleMap.Connect` now joins every stretch of walkable ground to the largest by the
shortest way between them - water becomes a ford of open ground, crag a breach of ruins. Over
3,000 maps, none left ground cut off, and the least walkable (a Crags) still had 139 of 196 tiles.

**Connected is not the same as crossable.** A ford guarantees a way and says nothing of how long it
is, and the Fens as first written grew maps that played as mazes: two ponds joined into a wall, one
ford in it, and the mist coming. `MatchSim.Fields` measures that as the **detour** - steps by the
shortest path over steps as the crow flies, between tiles five or more apart, so 1.00 is a field
you cross in a straight line - and counts a map at 1.25 or more as *winding*. The Fens' ponds were
cut from 6-12 tiles of drunkard's walk to 5-10, and their number left alone (nine): the count is
what makes it the Fens, and the length is what made it a maze.

| The Fens, 615 maps | Ponds of 6-12 | Ponds of 5-10 (now) |
| --- | --- | --- |
| Water | 22.3% | 19.6% |
| Least walkable map | 136 tiles | 141 tiles |
| Detour, mean | 1.15 | 1.10 |
| Detour, worst map | 1.94 | 1.69 |
| Winding maps | 13.8% | 6.0% |

Fewer ponds of the old length was the other way to do it. Eight left more water and more winding
maps than this (20.1%, 7.6%); seven went further than was asked (17.9%, 4.4%) and did it by
thinning the ponds out. The Crags are now the more winding field, at 7.7% (mean 1.11, worst 1.75),
and nobody has complained of them. Every other field is at 1.02 or under.

**The Keep is the one field with a plan** (`RaiseKeep`): a square of crag three tiles out from the
middle, a gate of ruins in each side, a cleared yard with rubble in it. The mist closes on the
middle, so a wall there changes what the end *is* - nothing is shot through it, so the last rings
are settled at the gates and in the yard, at arm's length. About one stone in four is missing or
fallen, because a keep with four doors is four tiles everybody knows to aim at.

No field hands a class the match - the wins by field are under [Balance](#balance), with the rest
of what the bots measure.

## Relics

Every fifth turn a relic can be taken (`relicEveryTurns`, on the **Match** object), and it is
foretold three orders ahead (`relicWarmTurns`): *"A relic rises at 8,11. Whoever stands on its tile
at the end of turn 5 takes it."* It gives **+8 health, past your maximum** - by one relic's worth
and no further - **and readies every skill** (`relicHeal`).

**A relic is a place and a time that everyone knows, and that is all it is for.** Every blow lands
on a tile and every step off it is a dodge, so the middle of a match was four people walking.
Taking a relic means standing on a tile the whole room was told about, at the end of a turn the
whole room was told about. It is the one moment nobody can dodge - which makes it the one moment
worth aiming blind at, and worth walking toward. What it gives only has to be worth the walk:
health past the limit is worth lifting at full health, and capped at one relic it is never worth
camping for.

| Rule | Why |
| --- | --- |
| Lifted by whoever is alive on its tile **when the turn has resolved** | A fighter felled on the tile takes nothing with them, and being shoved off it is a way of denying it |
| Unclaimed, it **lies there** until someone ends a turn on it or the mist takes its tile | One on the field at a time; the next is not sent until it has gone |
| Placed from **the map and the mist alone** (`PickRelicCell`) | A relic that rose fairly between the fighters would tell each of them which way the others were. It is luck who it rises nearest - and the nearest fighter is the one the whole room now knows where to find |
| On ground still a tile clear of the mist's edge when it ripens; **none once the ring is under three** | There the fight is already for one known tile, and a relic on it would only heal whoever was winning |

**It is the one thing on the board the fog does not hide.** `BattleView.RenderRelic` draws it for
everyone - light on the tile, a shaft up through it, the cup hanging over it and the turns left
beside it - and the inspector describes it on ground the reader has never scouted. An objective
only the nearest fighter can see is not an objective. The cup hangs *above* the tile, so a fighter
standing there does not cover it - and it does not ask whether anyone is: drawn the same over an
empty tile and over a hidden Rogue, it cannot say which it is over.

Everything *around* it still obeys the fog. Who lifted it is told to those who watched; everyone
else reads *"The relic at 8,11 has been taken."* - which is public anyway, the marker having left
the board, and is the price of taking one: the room now knows somebody is standing on that tile.

The number beside it counts this turn too, so **1** means *when this turn ends*, and a relic with
no number is one to go and stand on. **Until the turn it can
be lifted it is drawn as a ghost of itself, and held dead steady** - it used to pulse the whole
time, quicker as the turn neared, and a ghost that brightens and dims reads as one coming and
going - - the cup at `relicUnripeAlpha` and its light at
`relicUnripeLight`, both on the **Board** object - and it comes up solid only once it is lying
there to be taken, the count gone. Through the turn the count reads **1** it is still a ghost:
ending that turn on its tile does lift it, and it was drawn solid for that turn once, which read as
a relic you could already have a turn before anyone could. It turns solid as that turn's playback
begins, so one taken at the first chance still stands in its full light for half the playback
before it is lifted. On a phone, where the
camera follows the fighter, a cup and a chevron on the edge of the view point towards one that is
off it (`PointAtRelic`) - **not yet tried on a device**.

It is heard by the whole room both ways: a horn a long way off when it is foretold
(`sfx_relic_rise`, as the planning window it is announced for opens) and a swell when it is lifted
(`sfx_relic_take`).

In bot free-for-alls 2.7 rise a match, 2.25 are lifted - 60% of those on the turn they ripen - and
0.5 are lost to the mist. The Knight takes the most, 0.82 a match, and the Archer the fewest, 0.43.

## Fog of war and the zone

Visibility is recomputed every turn from your unit's sight radius with Bresenham line of sight.
Terrain stays drawn once explored; **enemies are only drawn while actually in sight**. Dead players
and spectators see everything. Your own scouting birds add their radius-2 patch on top, with no line-of-sight
test — see [Scouting birds](#scouting-birds).

The safe radius starts just inside the map corners and shrinks by 1 every 3 turns down to
`finalZoneRadius` on the **Match** object - 0 by default, which is **one tile**. Outside it you take
`5 + turn/6` damage per turn.

One tile holds one unit, so the last ring is a fight for a single square: whoever holds it is safe,
and everyone else withers until they take it. The radius used to stop at 1 (the centre and its four
neighbours), which two fighters could share while trading misses for as long as they liked - see
[Bots](#bots).

The ring closes on the passable tile nearest the middle of the map (`SafeCentre`), not on the middle
itself. That is what made the clamp at 1 unnecessary: it existed because the middle might be a crag,
and a one-tile ring on a crag is a map with nowhere safe at all. The host picks it and broadcasts it,
so no client has to repeat the search. Over 1,000 generated maps the middle itself was impassable
on 97, which is how often the clamp was earning its keep. Nothing guarantees the chosen tile is
*reachable* on foot, but in the same sample it always sat in the main body of the map (the smallest
region it was part of was 155 tiles).

The last shrink announces itself: the warning the turn before and the shrink itself both name it
*the final ring* in the battle log, and the top bar's readout gains the word *final*.
Until then the endgame looked exactly like the turns before it, and someone holding the centre could
not tell whether to brace for another shrink or start fighting for the ground they were on.

### Where everyone opens

The muster seats everyone on a ring about the middle of the map, evenly spaced. **The spacing is the
fair part and never changes; where the ring sits is drawn fresh every match.** `PickSpawn` turns the
whole ring by a random fraction and `ShuffledSlots` deals the seats to its slots out of order, so
neither the tile you open on nor the player you open beside is a property of your seat. It used to be
both: seat 0 opened due east of the middle in 92% of matches, on one of seven tiles, and a few games
was enough to learn your own corner. After the change seat 0 opens on about 140 different tiles and
the busiest of them accounts for 2.3%.

The slot's own distance from the middle wanders by half a tile either way, so the muster is a band
rather than a regular polygon. It is kept narrow deliberately - the even spacing is the whole
fairness guarantee, and distance from the middle is a head start on the ring that closes on it.

A slot is an aiming point, not a tile: the ground under it is often crag or water, and the search
then walks outward to the nearest tile that will take a fighter. Three guards decide what it will
accept, and **each one is there because removing the fixed ring broke something the fixed ring had
been hiding**:

| Guard | Why |
| --- | --- |
| `ElbowRoom` - three tiles clear of every spawn already placed | The old search always slid bottom-left, so it never closed a gap it had not already opened. Once the slide may pick any direction, two neighbours can slide *toward* each other: 24% of eight-player matches opened with somebody already inside attack range, against 0.3% before. |
| No nearer the middle than `MusterStandoff` | The inside of a ring is the emptiest ground on the board, which is exactly where a search hunting for elbow room goes. It seated someone within two tiles of `SafeCentre` in a third of eight-player matches, and on it outright in one in a hundred - and that tile is where the mist finally closes. |
| No further out than the opening safe radius | The opening ring already excludes the far corners, so a search with enough reason to wander can walk a spawn straight into the mist. The test is the same sum `IsWithinZone` uses, so the muster and the mist cannot disagree about which ground is safe at turn 0. |

Elbow room is what gives way first when the map cannot satisfy all three, then the band, because a
tight ring is a better opening than a collapsed one. Over 20,000 generated matches at two, four and
eight players, no spawn ever landed in the mist, inside the standoff, on impassable ground or on a
tile another spawn already held - and eight-player crowding came out *better* than the fixed ring it
replaced, never closer than three tiles where the old one managed two.

### Reading the ring

Standing in the mist costs health every single turn, so the board is emphatic about where it is
rather than merely suggestive. Two cues, both in `BattleView`:

| Cue | What it marks | Where |
|---|---|---|
| Burnt, slowly pulsing ground | Already dead — you lose HP here every turn | `RenderTiles` |
| Red blinking outline | Safe *now*, gone at the end of this turn | `RenderZone`, only when `ZoneShrinksNextResolve` |

Dead ground is pulled 85% of the way to `outsideZoneTint` and then multiplied down to 42–62%
brightness on a shared 2.1 rad/s breath — one breath for the whole field, so it reads as a single
moving thing instead of a per-tile shimmer. The earlier treatment was a flat 45% tint, which over
varied terrain was close to invisible.

The doomed band only appears on the turn it matters, and it is the only outline the ring has. There
used to be a second, permanent salmon outline on the innermost safe ring - "the wall". With both on
the board it read as a ring about to close every turn, and the one warning that meant *this* turn had
to compete with a marking that meant nothing new. The burnt ground already says where the mist is;
the outline is only for where it is going next.

The outline reuses `highlightSprite` (a hollow rounded square) at sorting order 1, under the
targeting highlights at 2+, so aiming still reads clearly on top of it. It never annotates
unexplored ground — fog wins over the mist.

`ZoneShrinksNextResolve` is the single predicate behind both the warning band and the actual
shrink in `ResolveZone`, so the board cannot promise a shrink that does not happen. Read during
planning it means "at the end of this turn"; read from inside `ResolveZone` it means "right now".
Every client can evaluate it unaided, because `TurnNumber` and `ZoneRadius` are broadcast and
`zoneShrinkEveryTurns` is baked into the scene.

### The log obeys the fog

The log used to be one string shown whole to every client, which made it a readout of the entire
board: a player behind the woods read *"Kim hits Sam for 8"* and learned two positions they had
never seen. Now the host writes a [`TurnLog`](Assets/Scripts/TurnLog.cs), in which every line names
its **witnesses** - the tiles it touched and the unit on each - and each client keeps only the lines
it could have watched (`MatchController.ReadLog`). A line is kept when any witness is:

- **you** - you always hear about what you did and what was done to you
- **a tile you could see** before or after the turn, provided the unit on it is not hidden from you.
  Both fogs count because things happen between them: a fight on the tile you just walked off was
  fought in front of you

Some lines are public outright: the mist, the host changing, someone leaving. A witness with no unit
is the tile alone - the shroud over the tile a Rogue vanished from is public to whoever watches that
tile, while where it went is witnessed only by the Rogue. And a hidden unit never makes its own tile
count, or *"... is withering in the mist"* over a tile you can see would point straight at it.

**Deaths are public, but not the killer.** The alive counter already tells everyone someone fell, so
hiding the line would only turn the counter into a mystery. Those who saw the fall *and* can see who
did it read *"X falls to Y"*; everyone else reads *"X has fallen."* A turn with nothing visible says
*"Nothing stirs that you can see."* rather than leaving the last turn's lines up, which read as the
log having stuck.

Dead players and spectators see the whole board, so they read the whole log.

### Blows are witnessed where they land

A blow's lines - the damage, the shelter, the shove, the fall it causes - are witnessed by the tile
it **landed** on and the unit standing there, and **name the thrower only to whoever can see the
thrower**. `TurnLog.Landed` carries both: the landing witnesses decide whether you read the line at
all, and the thrower's tile and actor decide which of its two wordings you get. Both travel in every
entry, so adding them changed the turn payload: a version bump, like the group prefix.

| You can see where it lands | You can see the thrower | You read |
| --- | --- | --- |
| yes | yes, or it is you | *"Bo shoots Sam for 7."* |
| yes | no | *"A shot out of the fog hits Sam for 7."* |
| no | yes, or it is you | only the action - *"Bo attacks."* |
| no | no | nothing |

The thrower used to be a witness of every blow they threw, which made blind fire report what it
found: an arrow loosed into the woods came back as *"You hit Sam for 8"*, a name and a position for
the price of a turn. Taking that away is what makes shooting into the dark a gamble, and it applies
to onlookers for the same reason - watching Kim fire into the fog tells you no more than Kim learns.

The unnamed wording names **what** arrived, never who threw it: *"A **Volley** out of the sky
scorches Sam for 7"*, *"Sam is shielded from a shot out of the fog"*, *"Someone uses **Fireball**."*
The skill is fair to name because the reader watched it land, and a Volley says Archer as plainly
as the arrows coming down do - but not which Archer, nor where they stand. With four people on the
board a name is very nearly a position, which is why it is held back at all. "Out of the sky" is
`CoverRule.FromAbove` read rather than restated: the same fact that withholds the aim line.

**The board keeps the same secret.** A projectile is drawn only over tiles the viewer can see
(`BattleView.DrawProjectile`), and an Eldritch Blast's discharge starts half a tile before the
first struck tile they can see rather than at the caster. Both used to be drawn the whole way from
the thrower's tile whenever either end was visible, which put an arrow springing out of the fog
exactly where the archer stood - a marker as plain as drawing them, while the log was careful not
to say their name. Clipped, a shot comes out of the fog and goes back into it: it says which way it
came, and nothing about how far. Volley and Wayward Bolt already drew their throw only to those who
could see the thrower.

The resolver's damage figures and kill credit are untouched - `blowsBy`, `KillerOf` and the match
summary still know exactly who did what. Only what each reader is *told* changed, which is also why
bots need nothing: they already treat a blow from nobody in sight as a blow from nobody
(`BlowsTaken`).

### A fighter fewer

There is no kill feed. When someone falls, a red **-1** appears beside the alive count in the top bar
and fades over a couple of seconds (`BattleHUD.ShowFallen`), and the log says who for anyone who
wants to look. The count is public anyway - see the deaths paragraph above - so the pop gives away
nothing, and a feed naming the fallen in a corner of the board would be one more thing to read in a
five-second turn and one more strip of a phone screen the board does not get.

It goes up on the beat the turn's blows land, with the death sound, not when the result arrives.
The result already knows who fell, and the counter used to drop the moment it came in - announcing
the killing blow before it had been swung. `MatchController.AliveShown` holds the turn's dead back
until then; departures count the same, since a fighter who left is a fighter fewer.

### The log reads in groups

A turn's log is shown in four groups, each under a small heading, rather than in the order the
resolver happened to write it:

| Group | Holds |
| --- | --- |
| **ENVIRONMENT** | the mist closing, stirring and biting (*withering* lines, birds lost to it), the host changing, someone leaving |
| **ACTIONS** | what each fighter did, short of plain steps: *"Bo attacks."*, *"Sam uses **Shadowstep**."*, and tiles fought over |
| **EFFECTS** | what it caused: damage, shelter, blocked shots, shoves, hiding and being found, a guard going up, birds downed or posted |
| **FALLEN** | who fell, and the birds that fell with them |

Resolution used to write straight into one stream, so a Fireball's cast, its damage, a stranger's
step and the mist all came out interleaved. Each line now carries its `LogKind`, `TurnLog` keeps a
list per kind, and `ToArray` sends them in group order - so the host decides the order once and the
payload's shape is unchanged apart from the kind prefix on each entry. **That prefix is a wire
format change: treat it as a version bump**, like any other change to what a turn carries.

The headings are added by the **reader**, in `TurnLog.Read`, not sent by the host. Only the reader
knows which groups its fog lets through, and a heading sent with the lines would sit over nothing
for every player whose view had filtered its whole group away - "ACTIONS" above an empty space says
actions were taken you are not being shown.

**A hairline separates the groups**, added by the reader for the same reason: it goes only between
groups that survived the fog. The headings alone are small grey capitals, and in a busy turn they
sank into the lines around them. The log is one TMP string, so the rule is drawn out of text - a TMP
`<mark>` from one character at alpha 1 to another pinned at `<pos=97%>`, squeezed to a hairline by
negative padding (`TurnLog.Rule`). The pin is what makes it run the full width of whatever the log is
laid out in, the mobile drawer included: a fixed run of characters stopped three-quarters of the way
across and separated nothing, and 99% or 100% push the end character over the edge and wrap it onto
a line of its own. Em dashes were tried first and are about a pixel tall at this size: depending on
where each one's line fell on the pixel grid the SDF drew it, greyed it or lost it, so one turn showed
some separators and not others. The comment on `Rule` records the tag orderings that matter.

Two things follow from sorting. **Every line has to stand on its own**, because the line written
before it may now be in another group: *"It is blocked."* became *"Kim's **Fireball** is blocked."*
And a fighter's order and its result are separate lines in separate groups by design - the order
in ACTIONS, the damage or effect in EFFECTS - so the order line can be witnessed by the fighter alone
while the result keeps its own witnesses. A blow landing on you from someone in the fog shows its
damage under EFFECTS with no matching *"attacks"* line, and that is the fog working, not a line lost.

**Every skill is announced the same way**, *"Kim uses **Skill**."*, where it used to be a verb per
ability ("braces behind", "looses", "calls down", "sends up", "darts ahead"). What a skill then did
is its own line among the effects - *"Kim braces behind **Shield Wall**: blows land at half strength
this turn."*, *"Sam melts into shadow."*, *"Ada's bird takes up its post, watching everything within
2 tiles."* The guard's figure is `MatchController.GuardFactor`, the constant the damage rule
multiplies by, so the line cannot disagree with the blow.

**Movement is logged once it is settled**, by `LogTravel` after the contests, so a line says what
happened rather than what was tried: *"uses **Swift Step**, dashing north"*, or *"uses **Swift
Step**, but is shouldered off the tile."* Directions are the eight compass points, north being up
the screen. A step turned back at somebody's tile is still not logged - the line would be witnessed
by that tile, and a hidden Rogue standing on it is exactly who it would name. A vanished Rogue's own
step is told to the Rogue alone (*"slips east, unseen."*).

**A plain step that lands is not logged at all.** *"Kim steps north-east."* was most of every
turn's ACTIONS - nearly everyone walks nearly every turn - and it repeated a walk the board had just
drawn, burying the lines that say something the board does not. What is left in ACTIONS is what
costs or decides something: an attack, a skill (and the cooldown it spent), and a tile fought over,
whose outcome a step alone would not explain.

### Coloured log lines

The battle log is built on the master and shipped inside the turn payload, so rich-text markup is
applied at the source in `Ink` (`GameTypes.cs`) and every client renders the identical line.
TextMeshPro parses the same `<color>` and `<b>` tags the legacy labels did.

`Ink` is shared by the log and the HUD, so a colour means one thing everywhere: green is in your
favour, red is against you, amber wants noticing before it costs you, blue is a plain measurement,
grey is the wording around the figure that matters.

| Colour | Line |
|---|---|
| `#FFB13C` bold | "The mists close in. Safe ground shrinks to *n*." |
| `#FFB13C` bold | "The mists close in. Safe ground shrinks to *n* - the final ring." |
| `#FFB13C` bold | "The mists close in. One tile is left - the final ring." (radius 0; "shrinks to 0" read as nothing) |
| `#E8C46A` | "The mists stir. Safe ground shrinks at the end of this turn." |
| `#E8C46A` | "The mists stir. Safe ground shrinks to the final ring at the end of this turn." |
| `#E8C46A` | "The mists stir. At the end of this turn, one tile is all that stays safe." |
| `#FF6B5A` | "*name* is withering in the mist for **n**." |
| `#E5736A` bold | "*name* falls to *name*." - the killer is `KillerOf`, the rule the match record counts kills by |
| `#FF6B5A` bold | "*name* is taken by the mist." |
| `#B39DDB` (`Shadow`) | "*name* melts into shadow." / "*name* is out of the shadows." |
| `#9AA0AB` (`Mute`) | Blocked shots, shielded blows, shoves, downed birds, someone leaving |

The warning line is appended after `TurnNumber++` in `ResolveTurn`, so it describes the turn
players are about to plan rather than the one just resolved.

Inside the lines, three things always look the same:

- **Names** (`Ink.Name`) are bold, in the colour of the ring under that unit on the board
  (`Ink.PlayerColor`, which the ring reads too), so a log line can be matched to a piece without a
  roster. Your own name is gold, as your ring is. The host writes one log for everyone, so it
  cannot know who is reading; it colours everyone as others see them, and each client swaps its
  own name for the gold one on arrival (`Ink.MarkYou`). That swap is an exact string replace, which
  is why `Name` must stay deterministic. Nicknames are wrapped in `<noparse>` because players type them.
- **Damage figures** are bold `Bad` red: "*name* hits *name* for **7**."
- **Skill names** are bold: "*name* uses **Fireball**."

## Architecture

The **master client is the sole authority**. Clients send orders to it; it resolves the whole turn
and broadcasts the result. Everything goes over `PhotonNetwork.RaiseEvent` rather than RPCs, so no
scene `PhotonView` or ViewID assignment is involved — which matters because parts of the scenes are
rebuilt from script (see [Layout as code](#layout-as-code)).

| File | Role |
| --- | --- |
| [MatchSim.cs](Assets/Editor/MatchSim.cs) | The balance harness and offline play - see [Balance](#balance) |
| [MatchController.Sim.cs](Assets/Scripts/MatchController.Sim.cs) | The harness's way into the resolver; editor only |
| [GameTypes.cs](Assets/Scripts/GameTypes.cs) | Enums, class table, terrain rules, event codes |
| [Glossary.cs](Assets/Scripts/Glossary.cs) | The icons and underlined words descriptions are built from - see [Icons and underlined words](#icons-and-underlined-words) |
| [GlossaryTip.cs](Assets/Scripts/GlossaryTip.cs) | The lobby pop-up that answers them |
| [BattleMap.cs](Assets/Scripts/BattleMap.cs) | Terrain generation, line of sight, BFS reachability |
| [MatchController.cs](Assets/Scripts/MatchController.cs) | Networking, turn loop, order resolution, zone |
| [BotRoster.cs](Assets/Scripts/BotRoster.cs) | The hall's bots: room property, seats, actor numbers |
| [BotBrain.cs](Assets/Scripts/BotBrain.cs) | Plays the bot seats on the master - see [Bots](#bots) |
| [FogOfWar.cs](Assets/Scripts/FogOfWar.cs) | Per-client visibility and explored memory |
| [BattleView.cs](Assets/Scripts/BattleView.cs) | Board, fog, zone, units, targeting overlays |
| [BattleHUD.cs](Assets/Scripts/BattleHUD.cs) | Waiting room, order bar, result screen |
| [LobbyUI.cs](Assets/Scripts/LobbyUI.cs) | Class picker, joins a hall, and writes the How to Play guide |
| [TilesSkirmishSetup.cs](Assets/Editor/TilesSkirmishSetup.cs) | The generator described above |
| [SoundDesign.cs](Assets/Editor/SoundDesign.cs) | The sound half of it - see [Sound](#sound) |
| [UiBuilder.cs](Assets/Editor/UiBuilder.cs) | Scene layout as code - see below |
| [GlyphSheet.cs](Assets/Editor/GlyphSheet.cs) | Packs the text icons into a TMP sprite asset - see [Icons](#icons) |
| [GuidePictures.cs](Assets/Editor/GuidePictures.cs) | Photographs the board for the guide - see [How to Play](#how-to-play) |

Terrain comes from a **seed the master broadcasts**, rebuilt locally by every client through an
xorshift32 PRNG (not `System.Random`) so the map is byte-identical everywhere.

## Known limits

- **Fog is presentation-side.** The master broadcasts full state and each client hides what it
  cannot see, so a modified client could see through it. Fine among friends, not for ranked play.
  Server-filtered per-player state is the fix.
- **Late joiners spectate** until the next match, rather than dropping in.
- **There is no server.** Photon Cloud with PUN is a relay and runs no game code, so the "master
  client" is an elected player, not a server. If the host stops getting frames - a hidden browser
  tab on WebGL, where `Application.runInBackground` does not apply - it stops resolving turns.
  The room now takes the host's job away from it rather than waiting; see
  [When the host stops answering](#when-the-host-stops-answering). A headless referee client that
  always holds mastership is still the only fix that removes the problem rather than surviving it.
- **Art is procedural placeholder** — shapes and colours generated in the editor script, not
  drawn assets. Swap the sprites in `Assets/Art` and the look changes with no code edits.

## Knobs

- Turn length, map size, zone pacing and the final safe radius (`finalZoneRadius`) → the **Match**
  object in the Game scene. `botsOnlyPlanningSeconds` is the shorter window once only bots stand,
  and `allInSeconds` is what the clock drops to once every order is in (0 leaves it alone).
- How often a relic can be taken, how far ahead it is foretold and what it gives (`relicEveryTurns`,
  `relicWarmTurns`, `relicHeal` - 0 for the first fields none) → the **Match** object too. The
  lobby's guide quotes them from its own copy.
- What a skill leaves burning or turns back (`Linger`, `LingerDamage`, `Riposte`) → the skill, on
  its class asset.
- Which battlefields there are and what grows on each → `BattleMap.Generate`.
- The relic's light, how faint it and its cup are before it can be lifted, the fire's two colours,
  the wash over each battlefield, the flush a struck fighter takes and how strong the haze over
  the mist is → the **Board** object (`relicLight`, `relicUnripeAlpha`, `relicUnripeLight`,
  `fireOuter`, `fireInner`, `themeTints`, `struckTint`, `mistHazeAlpha`).
- Class stats, skills and passives → `Assets/Resources/Classes/Class_*.asset`, in the Inspector.
- Terrain density → `BattleMap.Generate`.
- Room name and player cap → [LobbyUI.cs](Assets/Scripts/LobbyUI.cs).
- Aim line thickness and opacity, reticle size, and the size and corner offset of the two badges →
  the **Board** object (`aimLineWidth`, `aimLineAlpha`, `aimCrossScale`, `aimIconScale`,
  `aimBadgeOffset`, `aimLabelScale`)
- How far the blast footprint outshines the range wash it sits on → the **Board** object
  (`blastPreviewLift`, `blastPreviewBoost`)
- How strong the line round a scouting bird's watched ground is, and its stroke, inset and corner →
  the **Board** object (`birdWatchColor`, `birdWatchWidth`, `birdWatchInset`, `birdWatchRound`)
- Ring colours, mist strength and burn range → the **Board** object in the Game scene
  (`outsideZoneStrength`, `outsideZoneBurn`, `zoneDoomedColor`).
- How a lost tile is fought over → the **Board** object (`shoveReach`, `shoveRecoil`, `shoveThrow`),
  and how far a step turned back at an occupied tile leans before returning (`balkReach`).
  The beat they meet on is `MatchController.ShoveAt`, shared with the thud rather than duplicated.
- How far a guard punches its shield out, and how far the striker is thrown back off it → the
  **Board** object (`parryReach`, `rebuffRecoil`). See [Riposte](#riposte).
- Which weapon a class's Attack order is drawn as, and its parry pose → `AttackIcon` and
  `ParryPose` on its class asset.
- Text colours (log and HUD) → `Ink` in [GameTypes.cs](Assets/Scripts/GameTypes.cs).
- How bots weigh risk against reward → the constants at the top of
  [BotBrain.cs](Assets/Scripts/BotBrain.cs) and the multipliers in its `Position` (see [Bots](#bots)).

## Turn playback

A resolved turn is not applied instantly. `MatchPhase.Resolving` holds for `resolveSeconds`
(default 1.15s) while the view plays it out:

- movers walk from their old tile to the new one on a smoothstep curve, arriving by
  `MatchController.ArriveAt` (40% through) — before any blow lands
- attackers lunge toward their target and settle back
- two fighters who wanted one tile collide on it, and the loser is thrown back off
- units switch to their **attack** or **guard** artwork for the beat
- hit bursts flash at 42% through the *blow clock*, so the blow lands after the swing — see below
- a fighter that is struck flushes red and jolts for a fifth of a beat, on the beat the blow lands
  (`BattleView.StruckPulse`), and the board itself takes a small knock (`BoardCamera.Shake`) - a
  twentieth of a tile for a blow in sight, a tenth for a fall
- a unit killed this turn **stands until it is struck and then goes down**: over backwards, sinking
  and fading, its ring closing under it and a pale wisp going up off the tile. It used to be drawn
  faded for the whole playback, from the first frame, which told everyone watching who was about
  to die before the blow that did it had been swung
- a win is held back until the killing blow has finished playing

### Two fighters, one tile

Losing a contested tile used to be silent. The rules settle it — the stronger fighter takes the
ground and the weaker stays put — but *staying put* is what Hold looks like, so a move that was
made, fought for and lost was drawn as no move at all. The only word for it was a line in the log,
and the board contradicted it.

Both of them now walk onto the tile. The winner arrives at `MatchController.ShoveAt` like any other
walker — it is the same beat as `ArriveAt`, see below — and the loser reaches `shoveReach` — just over half way,
far enough to put a foot on the tile and stand shoulder to shoulder — and is thrown back from
exactly that moment: hard and decelerating for `shoveThrow` of what is left, out past its own
ground by `shoveRecoil`, then a short step back onto the tile it started on.

The overshoot is the part that carries it. A single ease back to the starting tile reads as a
fighter *thinking better of it*; being hurled past your own ground and having to walk back is what
being hit looks like. A deadlock — equal Strength, so neither takes the tile — plays as both of
them doing this at once, which is exactly the fact the rules are stating.

### Moves land before blows

Movement resolves before any attack, so a unit that stepped off the tile an arrow was aimed at was
never there when it landed. Walks used to fill the whole beat while blows landed from t 0.32, which
left a fighter who had dodged still most of the way onto the struck tile when the burst went off
over him — a dodge read as a hit.

Two clocks fix it. Every walk, dash and blink arrives by `MatchController.ArriveAt` (t 0.40) on the
plain `ResolveT`, and the fade into or out of the woods follows the same curve
(`BattleView.WalkProgress`). Everything that is a *blow* — projectiles, slashes, blasts, bolts, the
lunge, hit flashes, pop-ups, the swing and impact sounds, the bird — runs on `MatchController.BlowT`
instead: `ResolveT` held back by `BlowDelay` (0.12) and then run over the rest of the beat. The
earliest blow, at 0.32 on that clock, lands at 0.40 on the plain one, as the last step settles.
Every effect timing in this document is on the blow clock except the shove, the blink puff and the
vanish shroud, which travel with a figure and so stay on the walk's.

Arriving by 0.30 with no delay was tried first and read as scurrying; the walk bought its time back
by holding the blows a moment. The shove shares `ArriveAt`: the winner used to be the only walker who
arrived early, and once every walk is brisk there is nothing left to arrive early *relative to*.

`ShovedOff` carries the contested tile per unit in the turn payload. It is there for the view alone:
by the time the turn is resolved a fighter that lost a tile and one that never moved are the same
unit standing on the same cell, and only one of them was shoved.

**The collision is only drawn when its other half is on screen.** A figure bouncing off a tile says
somebody was standing there to bounce it, which is a readout of that somebody's position exactly the
way drawing them would be — the same rule that keeps the Rogue's arrival puff off everyone else's
screen and cover figures off unexplored ground. So if the winner is behind the mist or vanished, the
loser goes on standing still, the way the board always showed it. Your own fighter is the one
exception and only looks like one: the log already names you as having been shouldered off, and the
tile is the one you aimed at yourself.

The thud is `shove`, played once for the whole turn's shoving on the same beat. It used to be the
impact clip dropped a fourth, which moved a blow landing out of the way without changing its shape;
its own clip is described under [Sound](#sound).

### A step that was simply barred

A contest is not the only way a move is refused. **You cannot walk into a tile whose occupant is not
leaving** — strength does not push anyone off ground they already hold — and that refusal used to be
the silent one the shove no longer is. Nothing was fought over, so nothing was logged and nothing
was drawn, and a step into a held tile looked exactly like Hold.

`Balked` carries that tile per unit alongside `ShovedOff`, and the view leans the figure `balkReach`
of the way towards it by the same `ShoveAt` beat, then eases it home. **Two beats, not the shove's
three, and no overshoot.** The shove goes out of its way to be thrown *past* its own ground because
a plain ease back reads as a fighter thinking better of it — which is wrong for a body-check and
very nearly right here. A recoil would claim a blow nobody struck.

| | Shove | Balk |
| --- | --- | --- |
| What happened | two movers wanted one tile | the tile was already held |
| How far it gets | `shoveReach`, just over half — a foot on the tile | `balkReach`, a fifth — never reaches it |
| How it comes back | hurled past its own ground, then steps on | eases home |
| Logged | yes, naming the contest | no |
| Heard | yes, one thud for the turn | no |

**Neither the line nor the sound is an oversight.** A log line would have to be witnessed by the tile
that turned the step back, and the unit most likely to stop a step without contesting it is a Rogue
who has vanished onto that tile — the line would announce exactly what `Vanish` bought. The sound is
held back for the opposite reason: it is the thing that says *two fighters wanted this ground*, and
spending it on every blocked step would make the distinction worthless.

The fog rule is the shove's, and it bites harder. A figure leaning at a tile and coming back says
somebody is standing on it, so the lean is only drawn when whoever is standing there is drawn too.
Your own fighter is the exception for the same reason it is for the shove: you named that tile, and
the board was already telling you the step failed by leaving you where you were.

### A blocked shot dies on the thing that stopped it

A projectile aimed through total cover flies as far as the tile that blocks it and no further —
`BattleMap.BlockedAt` returns *where* the running cover total crossed a hundred, which is the same
walk `CoverBetween` sums. A blast stopped that way draws no burst either.

Flying the whole way and then quietly failing to go off says the shot **missed**, which is a
different fact from being **stopped**, and the log already says "blocked" — the two would be telling
the player different stories about the same turn. Measured over 40 seeds, 70% of blocked shots now
visibly stop short; the other 30% were aimed at the blocking tile itself and already ended there.

**The flight is cut, never re-aimed.** The obvious implementation — hand the draw call the blocking
tile as its endpoint — is wrong twice, and shipped that way first:

- **It bends the shot.** Cover is found by a Bresenham walk, and those cells do not all sit on the
  straight line between the two tiles. Aiming at the blocker instead of the target visibly veered
  the projectile toward it: **50.1% of blocked shots were off their true line**, by up to 26.6°.
- **It slows it down.** The flight window is a fixed slice of the beat, so a shorter trip over the
  same window is a slower projectile. A third of blocked shots stop before halfway, and all of them
  crawled.

`BattleView.FlightCutoff` returns *how far along* the flight the shot gets — the blocking tile
projected onto the line, so a blocker sitting off to one side still gives the right moment — and
`DrawProjectile` stops drawing past it. The projectile flies its own line at its own speed and
stops existing where it is stopped, which is what being stopped looks like. The same cutoff decides
whether the burst plays, so the two cannot disagree.

#### The aim line stops there too

Firing was the only way to find that out. While aiming, the dashes ran the whole way to the reticle
whatever stood in between — a promise the shot arrives — and the one thing contradicting it was the
word *blocked* badged into the corner of the tile the shot never reaches.

So the line is cut at the tile that stops it and a small cross is drawn there, two dashes of the
same sprite at right angles: the line's own vocabulary, so it reads as the line ending rather than
as a new mark to learn. It sits at `AimOrder` with the reticle rather than down with the dashes,
because the tile that stops a shot is often one somebody is standing in — ruins and a fighter come
to a hundred together — and a mark behind them would be no mark at all. Aiming there stays legal;
the rules let you fire into a crag, and this says what firing gets you.

Nothing is drawn when the blocker **is** the target: the line already ends on that tile and the
reticle already marks it, and a cross on top would be the third mark on one square.

**It obeys the fog by construction.** The cross and the cover figure come off one walk
(`BattleView.AimCover`, which is `KnownCover` returning the tile its running total reached a hundred
on), so the cross appears exactly when the badge reads *blocked*, on the tile that made it so. That
walk gives up at the first unexplored tile, so a crag nobody has seen still stops the shot when it
is fired and says nothing beforehand — the line runs its full length, as it did before. Anything
else would draw terrain the player has not earned, which is the rule in *The figure obeys the fog*.

### What a class throws

`ClassDef.Projectile` and `ProjectileTint` — the sprite drawn for a class's ranged basic attack and
for any skill it hurls across the ground. Empty means an arrow, which is what everyone but the Mage
uses; the Mage throws `fx_bolt`, a bright head with a tapering tail, tinted ember.

*Hurls across the ground* is the limit of it. A Bolt is not thrown at all — nothing crosses the
board — so its wind-up is drawn in `fx_spark` instead, and the Mage's ember stays with the two
things the Mage actually throws. See [Effects and sound](#effects-and-sound).

This replaced a `Class == Mage` test sitting in the renderer, which meant a second spellcaster
needed another branch rather than a sprite in the Inspector — the same argument `SkillDef.Cover`
settles for the rules. The Mage was also borrowing `fx_puff` for its Fireball mote: that is a puff
of *smoke*, and tinted orange it reads as a small orange cloud rather than as something thrown hard.
A tail also gives the mote a direction, which a round puff never had.

A skill's projectile is drawn larger than a basic attack's (`SkillBoltScale` 0.62 against
`BasicBoltScale` 0.48). They are otherwise the same mote now, and an incoming one whose size you
cannot judge is one you cannot decide whether to run from — the same holds for the Archer's arrow
against their Volley.

Only then does the next planning window open. The master gates the next turn on the same clock,
so every client stays in step.

Playback does not begin the instant the host resolves — it is scheduled one `latencyAllowanceMs`
into the future so every client can receive the result and start together. See
[One latency allowance, budgeted at both ends](#one-latency-allowance-budgeted-at-both-ends);
without it, a client's animations began part-way through rather than late.

### The board redraws every frame, planning included

Playback obviously has to redraw continuously, but so does planning. The mist breathes, the closing
ring pulses, the aiming cursor throbs and a scouting bird beats its wings — all of it off
`Time.time`. The board used to be redrawn only when something happened, so it froze the moment you
committed an order and stopped moving the mouse, and a bird sat mid-flap until you touched
something.

`MatchController.Redraw` runs every frame during planning and deliberately does **not** recompute
the fog. Nothing moves while orders are being given, so visibility cannot change, and a full
line-of-sight sweep per frame would be paid for nothing. `RenderNow` is still the call for "the
world changed" — it recomputes vision and then draws.

## Terrain art

Five 64px tiles, painted by the same `Canvas2D` primitives as the units over a noise-tinted,
edge-darkened base. Detail keeps clear of the middle of a tile, because a unit standing there covers
it — except on a **crag**, where nobody can stand, and in **woods**, where a unit is meant to be half
hidden.

A crag fills its tile: a ridge of leaning peaks climbing nearly to the top edge, a lower rank of rock
in front, and no ground showing anywhere. It was five small boulders on grey ground, which read as
stony ground you could walk across, and looked easier going than the woods beside it — so the
impassable tile looked like the passable one. Filling the tile edge to edge also means a row of
crags joins up into one range instead of repeating a stamp. Each rank is one polygon silhouette
(`Canvas2D.Polygon`) rather than a fan of triangles, which would leave a faint seam down every
shared edge.

It is kept the same brightness as the other terrain. A pale crag outshone the units and fought the
range highlight drawn over the tiles, and it has to stay readable under the fog's dimming tint,
where the old boulders turned into an unreadable smudge.

**Woods** are a close stand of pines: thirteen spires and four shrubs, in a cool blue-green over a
dark floor, grown larger toward the front of the tile so the stand has depth. They were four round
broadleaf crowns in the grass's own green, and next to a plain tile they barely separated. The notched
spire is unlike anything else on the board, and a conifer blue-green parts from yellow-green grass at
a glance. Pines all cut to one size read as a plantation, so they run from 0.15 at the back to 0.24
at the front.

A unit in the woods is drawn faded, so the tile was checked with units standing on it: an enemy
almost disappears, which is what woods are for, and your own unit only fades halfway, so you can
still track it.

**Ruins** are passable cover and have to look like both. There is stonework on every side — a broken
wall corner, a snapped column, a stump, a fallen column drum — and a path of flagstones up the
middle. The path is what makes it read as walkable. The flagstones are only slightly lighter than
the earth, with no lit top edge, so they read as floor rather than rubble; in the paler stone colour
they looked like more loose blocks, and the tile looked blocked.

## Character art

Seventeen sprites: five classes x three poses (idle / attack / guard), plus a fourth **cast** pose
for the Warlock alone and a fifth **parry** pose for the Knight alone. All drawn in the editor script with signed-distance primitives (`Canvas2D`) and
coverage antialiasing rather than hand-authored pixels. Class colour is baked into the artwork; each
unit's **player identity** is the coloured ellipse at its feet, derived from the actor number, with
the local player's in gold.

Note that only the Knight and the Warlock have a self-guard or parry, so the archer / mage / rogue
guard poses are generated but currently unused - they are there for whenever those classes get a
defensive ability.

`UnitPose.Cast` is for a blow that leaves the hand rather than one struck with the weapon, and it
costs the other four classes nothing: `ClassDef.SpriteFor` falls back from Cast to Attack, so the
generator paints no cast sprite for them at all. Painting one anyway would put four duplicate PNGs
under version control, each with its own `.meta`, for a pose those classes can never strike. Unlike
`MaxSkills`, `PoseCount` is not on the wire — no payload carries a pose, the view derives it from
the recorded action — so widening it cost the art generator a column and nothing else.

`UnitPose.Parry` is the same bargain from the other side: a guard answering a blow, which only a
guard with a [Riposte](#riposte) can do. `SpriteFor` falls back from Parry to Guard, so the
generator paints it for the Knight and nobody else. No order asks for it - `PoseFor` never returns
it - and the view shows it for the third of a second a Riposte lands in.

It is built on the attack's stride rather than on the guard, because the guard is front-on and
square - a man standing behind a wall - and this one has a direction, for `BattleView` to mirror at
whoever struck. The shield is out in front at the reach of the arm, larger than the one he carries
at his side and drawn last: it is the one thing in the picture that has to be read. The sword goes
back over the rear shoulder rather than out in front, because out in front *is* the attack pose,
and which hand is forward is how the two are told apart at a glance.

Which pose a skill leaves its caster in is `SkillDef.PoseAs`, defaulting to Auto, which takes the
pose the `SkillKind` implies. It has to be a field because one kind now covers two very different
blows: Eldritch Blast leaves the hand and Pact Weapon is swung, and both are `SkillKind.Beam`. The
alternative was a second kind that resolved identically and differed only in the picture.

A weapon is laid out by one routine rather than per pose. `Sword` walks an axis from the hand -
pommel, dark leather grip, crossguard, then a blade that tapers to a point - so the three Knight
poses cannot disagree about where the hilt ends. They used to: the idle sword was a single steel
capsule with the guard crossing its middle, which read as a blade pointing both ways, and the guard
pose's was a bare stick with no hilt and nothing joining it to the arm, so it read as a sword lying
on the tile behind him. A fist drawn last, over the grip, is what makes the weapon held rather than
merely adjacent.

The taper itself is `Blade`, one routine under both weapons: a capsule for the flat and a triangle
for the last few pixels, the capsule stopping short so its round cap is exactly the base the
triangle springs from. It was inline in `Sword` while the Rogue's knife stayed a plain capsule, and
a capsule ends in a half-circle - at 48 pixels to the unit that reads as a rod, not as something
that stabs. The point stays where the caller put it and only the end narrows, so sharpening a blade
does not lengthen it.

`Bow` is the same argument for the Archer: the limbs as an arc and the string strung between the
two tips, with both ends of the string taken from `ArcEnd` rather than typed alongside the arc.
Typed alongside is how they came apart — all three poses had the string a fifth of the sprite
inboard of the wood, hanging down the archer's chest and touching no limb at either end. Given a
nock the string is instead two straight runs back to it, because **full draw is the one moment a
bowstring is not a straight line**, and that is the moment the attack pose is drawn at.

That pose also holds its bow now. The bow arm is bare rather than sleeved — an arm in the tunic's
own green against the tunic only widens the torso, and the contour traces the silhouette, so it
draws no line between them either — and it runs low, coming up to the grip, leaving open canvas
under the shaft. Arm and arrow along one line is anatomically right and unreadable: the shaft is a
couple of pixels and the arm is twice that, so the arrow became a stripe painted down the arm. The
gap is what makes two things of it.

In the guard pose both hands are on the shield, so the sword hangs point-down behind it, high
enough that its crossguard clears the rim - the whole hilt is hidden and only blade and point show
below. That is why the guard's stance is wider than the idle's: the gap between the boots is what
the blade is read against, and squeezed between idle-width legs it read as a third leg. The shield
carries its gold cross in every pose, not just this one - the side-on shield's cross keeps a
legible bar weight rather than being scaled straight down from the front-on one, which would put it
under a pixel wide.

Every figure is painted facing right, and `BattleView` mirrors it to face left. `FacingFor` reads
the turn being played - the target cell for anything aimed, the destination for a plain walk - and
turns the sprite towards it, so a Knight swinging west swings at what he is hitting rather than away
from it.

It answers three things, not two: left, right, or **nothing**. A Wait, or a blow struck straight up
the board, has no side to it and does not turn anyone - the figure holds the way it was last turned,
through that wait and through every beat after playback ends. A unit that spun back to face right
the moment its swing finished read as the animation being over rather than as the unit standing
where it left off.

Holding it means remembering it, and `BattleView.facings` is the one thing the view keeps about a
unit rather than reading off the match. It has to be: the turn payload carries the turn being played
and nothing before it, so a unit that struck west three turns ago and has waited since has no
direction left in the state to derive one from. It is cosmetic and it costs nothing on the wire -
every figure starts facing right, so a client that joins late simply agrees a little later. The
scouting bird needs no memory at all: it is turned away from the archer who sent it, which is the
direction it flew in on, and it never moves once placed.

Mirroring gives left and right, not up and down, so the Knight's attack pose is still a whole body
rather than the idle with the sword moved: a blow struck north cannot point at anything and has to
read as a swing on its own terms - a stride, the weight forward, the plume trailing behind the helm,
and the blade swept out into empty canvas where nothing else in the figure competes with it. The
legs are the rear one braced under the hip and the front one bent at the knee onto a planted foot -
two thin capsules thrown out at opposite angles, which is what the stride was first drawn as, read
as flailing under a torso this wide.

Three more, `unit_bird_0..2`, are the Archer's scout - one wingbeat, cycled 0-1-2-1 so no frame of
the loop shows it holding still. The wings carry the whole read at the size it is drawn, so they
are painted large and the body small; a bird in true proportion just looks like a dart.

It keeps its own russet colours instead of being tinted per player. Ownership is marked the way a
unit's is, with a coloured ring on the ground - a coloured bird multiplied by a player colour goes
to mud, and the ring doubles as the shadow that pins it to its tile.

The near wing is drawn twice, once oversized in the contour colour. The outline pass only traces
the silhouette, so on the downstroke - where that wing lies across the body and the tail - it is
the only thing stopping the wing from dissolving into the bird.

## Controls

Mouse works throughout; the keyboard covers everything too.

| Where | Keys |
| --- | --- |
| Lobby | `1`-`4` or `←` `→` pick a class, `Enter` enters a public hall, `Esc` quits the game |
| Room code field | `Enter` creates a private room when empty, joins the typed code otherwise; `Esc` leaves the field |
| Great Hall | `Enter` calls the muster (needs two players), `Esc` leaves the room |
| Planning | `Q` Move, `W` Attack, `E` / `R` skills, `Space` Hold |
| Aiming | `←` `↑` `→` `↓` move the cursor, `Enter` commits, `Esc` backs out |
| Result | `Enter` fight again, `Esc` leave |
| How to Play | `←` `→` (or `↑` `↓`, `Page Up` `Page Down`) turn pages, `Home` / `End` jump to either end, `Esc` closes it and *only* it; on a touch screen a sideways swipe turns pages too |
| Anywhere in a room | a **Leave** button is always on screen - top-right in battle, under the muster in the hall |
| Lobby | a **Quit** button sits in the bottom-left corner (not on a phone, whose back button quits), and **How to Play** under the status line - in portrait both sit small above the title |
| Battle, portrait | `L` opens and shuts the log drawer; `Esc` or any order key shuts it |
| Touch | tap an order or skill; **tap a tile to aim, tap the same tile again to commit** - or **press, drag the aim and lift**, lifting off the board to cancel; tap a skill or the passive to read it; in the lobby, tap a stat to explain it |

**A finger aims in two taps.** A mouse previews by hovering - the aim line, the cover figure, the
inspector - and commits on the click. A finger has no hover, and with one tap doing both a phone
player committed every shot without seeing what it would cost. So on touch the first tap on a tile
puts the keyboard cursor there, which draws everything the hover would, and a second tap on the same
tile commits; a tap elsewhere moves the aim instead. It is the cursor's own path - shown cursor,
then Enter - which is the touch contract CLAUDE.md keeps the cursor for, so there is no third aiming
code path. Tapping a skill tile or the passive leaves the pointer resting on it, so the inspector
describes it until the next tap, the way hovering does.

**Or it drags.** Press, drag the aim where you want it, and lift to commit
(`MatchController.HandleTouchAim`, the same cursor again). Two taps read a shot well but are slow
under a five-second clock, and a finger already on the glass wants to slide rather than lift and
press twice. The rules are what keep it honest:
- **The line always shows what lifting does.** The aim follows the finger over tiles the order can
  reach and waits on the last of them over ones it cannot - it never jumps to a tile you did not
  point at.
- **Off the board is the way out.** Dragged over a panel or past the board's edge, the aim hides,
  the hint reads *lift to cancel*, and lifting drops the order as `Esc` does. Back on the board,
  the aim comes back.
- **Holding counts.** A press held still for 0.4s is a drag, so lifting it commits the tile under
  it. A quick tap stays a tap, so the two-tap preview still works for anyone who wants to read a
  shot first.
- **A drag is a real movement.** About a millimetre and a half from `Screen.dpi`, since a thumb
  resting on a tile wobbles further than the ten pixels a mouse is allowed.
- **Only a lift ends a touch.** A frame with no touches in it is not one. A phone reports a resting
  finger every frame, but the Device Simulator only in frames where it moved or changed, and the
  first version took those gaps for lifts - it dropped every aim before the real lift arrived, so in
  the Simulator no tap ever committed. A hold is timed at the lift as well for the same reason, and
  a tap short enough to arrive as a lift with no press before it is still a tap.

A mouse is unchanged: hover previews, click commits.

The lobby and the hall show **no key hints at all** — not on the buttons, not in the status line or
the line under the muster. The keys above still work there; the menus just read as buttons rather
than shortcuts. Battle is different: the order bar keeps `[Q]` `[W]` `[Spc]` (the full word shrank its caption below its neighbours') and the planning prompt
names its keys, because there the key is the quickest way to act under a five-second clock.

Every aimed order sits on one row - `Q` `W` `E` `R` - where it used to be `1` `2` `3` plus `Q` `W`,
spreading one decision across two rows. Hold is on `Space` because it commits on the press and on `3`
it sat one slip from Attack. For the same reason `Space` no longer commits an aim: pressed mid-aim it
drops the aim and holds, so the key means one thing whether or not a cursor is up. The
result screen's buttons and the guide's Controls page still show keys too - except on a phone,
where the buttons drop them and the guide talks about taps instead.
`TilesSkirmish/Rebuild Menu Buttons` owns those captions and colours: buttons that sit together never
share a colour — green enters, blue opens a private room (gold once it would join one), slate
explains, red leaves.

### How to Play

A **How to Play** button under the lobby's status line raises a full-screen guide of ten pages,
with a contents list down the left: *The Goal*, *The Great Hall*, *A Turn*, *Your Orders*, *The
Fighters*, *Terrain*, *Cover*, *Sight and Fog*, *The Mist* and *Controls*. It replaced a single
page of two text columns, which had grown to cover all of that in one wall of prose with nothing
to look at.

Every page is one of two layouts, both built by `TilesSkirmish/Rebuild How To Play` and switched
between by `LobbyUI` rather than rearranged at runtime:

| Layout | Pages | Holds |
| --- | --- | --- |
| Picture | Goal, Hall, Turn, Cover, Sight and Fog, Mist | a picture with a line under it, a boxed tip, and the text in a column beside |
| Cards | Orders, Fighters, Terrain, Controls | up to five cards across the top - a glyph, portrait or tile, a name and a few lines - and two columns of text under them |

The cards sit in a `HorizontalLayoutGroup`, so the four class cards and the five terrain cards
share the width without any page placing them. Two columns under them rather than one because a
single line across the page ran well past a hundred characters.

**Keys and touch.** `←` `→` (and `↑` `↓`, `Page Up` `Page Down`) turn pages, `Home` and `End` jump
to either end, and `Esc` closes it - and while it is up `Esc` closes *only* it, because quitting the
whole game when someone finished reading is the sort of thing you do to a player once. Every one
of those has a button: **Previous** and **Next** either side of a page counter, a contents row per
page, and **Back** under the contents. The guide's buttons have uGUI navigation switched off, or the
arrow keys would move a selection between rows on the same press that turns the page. It opens on
the page it was closed on. The frame is opaque, unlike the other panels - at their 96% the character
sheet behind read through the text columns as a faint second page.

**The copy is not in the builder.** `LobbyUI` writes every page at runtime, and every figure in it is
read from what the simulation reads, so a rules page cannot disagree with the rules:

- class stats, skills and passives from the class assets, **public classes only** - the guide
  counts to `ClassLibrary.PublicCount`, since a rules page listing the Warlock would be the secret
  printed on the menu
- the terrain cards' rules from `TerrainLibrary.Traits`, the same lines the tile inspector shows
- cover figures from `TerrainLibrary.CoverPercent`, and which skills ignore cover or fall from above
  from each skill's `Cover` field - so a skill that stops piercing cover drops out of the sentence
- the Scouting Bird's radius and the Rogue's hiding skill found by `SkillKind`, not by name -
  and the skills named in *A Turn*'s **Moves always come first** section likewise, as every skill
  whose kind is a way of moving, so the rule that moves resolve before any attack or skill lists
  exactly the skills it covers
- seats and room-code length from `RoomCode`

**On a phone the copy talks about taps** (`BattleHUD.TouchFirst`, the same test the battle HUD's
wording uses). *Your Orders* says tap a tile to aim and tap it again to commit, and its cards drop
their keys. *Terrain* says tap a tile to read it. *Controls* becomes a page of taps: orders on the
bar, the two-tap and drag aim, tapping to read, the log drawer, and swiping through the guide itself. A page
of keys a phone does not have would be the one page with nothing in it for its reader. Wording
follows the device and layout the shape, so the Device Simulator - which does not count as a phone -
shows the portrait layout with the desktop copy. The one sentence that depended on layout, *the sheet
beside it*, now says *its sheet* everywhere.

The numbers that live on the **Match** object in the Game scene - the turn length, the heal for
holding, how often the mist shrinks, what it costs and where it stops - cannot be read from the
lobby at runtime. `Rebuild How To Play` copies them into `LobbyUI.guideRules` from the scene itself,
so they are the scene's own figures rather than ones typed from memory, **but only as of the last
rebuild**: re-run it after changing any of them. The Health stat tip on the character sheet reads
the same copy. The prose around the numbers is authored, because nothing reads prose during a turn.

#### The pictures

Five of the pictures are photographs of the board rendered by `TilesSkirmish/Render Guide Pictures`
([GuidePictures.cs](Assets/Editor/GuidePictures.cs)) into `Assets/Art/Guide`; the sixth, the Great
Hall, is the hall backdrop. Each is a small field laid out by hand - terrain as rows of letters,
fighters, and single frames of the effects the board animates - staged in a scratch scene that is
closed unsaved, with every sprite, colour, size and sorting order read off the **Board** in the Game
scene. A highlight in the guide is the highlight a player sees.

- **No numbers are drawn into them.** A cover figure baked into a PNG is a rules readout nobody
  re-renders when a balance pass moves it; the text beside the picture carries the figures.
- **The fog picture is the game's fog**, not a drawing of it: `FogOfWar.Recompute` over a real
  `BattleMap` built from the picture's layout (the hand-laid constructor exists for this), so the
  blind spot behind the woods is the one a player would have. The cover picture checks its own
  claims the same way - that the shot crosses woods and that the crag stands between the archer
  and the second enemy - and warns if an edit to the layout breaks either.
- **Public classes only**, for the reason the text is.
- The Fireball is drawn a beat after it lands, deeper than the in-game frame, whose flash reads as a
  pale disc once it stands still.

Files are overwritten in place so their GUIDs survive, and a second run is a zero diff. The first
photograph after a domain reload came out different from every one after it - sprites not yet loaded
at full resolution - so one picture is taken and thrown away before any are kept. Re-run after
**Regenerate Art and Audio**, or after changing anything a picture shows; `Rebuild How To Play`
renders them itself only if they are missing.

Aiming starts on the nearest visible enemy for Attack and Skill, and on the nearest tile for Move.
The cursor prefers a straight line in the direction pressed and falls back to the closest
targetable tile on that side, so it never gets stuck. `Esc` clears an aim in progress; a **committed
order is not cancelled** - pick another action to replace it.

## Effects and sound

Effect sprites are single frames placed and scaled against the playback clock, not sprite sheets:

Which one a skill gets is decided by its `SkillDef` fields, never by the class holding it. A blast
whose `Cover` is `FromAbove` is drawn as a volley rather than as a throw - the same field that tells
the aim overlay to withhold its line, because a blow that never crossed the ground should not be
drawn crossing it either. The Mage's Fireball ignores cover rather than arcing over it, so it keeps
the mote and the burst ring; give a second class a lobbed blast and it gets the arrows for free.

Both blast effects put something on every tile they cover, and both take those tiles from
`MatchController.BlastCells` - the call the resolver strikes through - so what is drawn on is what
took damage, the same argument as the cleave arc. The volley drops an arrow on each; the Fireball
sets each alight. Each is placed and staggered by a hash of its own cell, so every client sees the
same patter with nothing sent to arrange it, and **each is withheld on a tile the viewer cannot
see**: fire or an arrow on unexplored ground reports that ground as plainly as drawing what stands
on it. The volley's shot leaving is withheld the same way unless the Archer's own tile is visible.
A projectile crossing the board is meant to be seen coming; an arrow springing out of nothing and
vanishing is only a marker on the tile it sprang from.

The Fireball was one ring expanding and fading, which is a fine shape for a shockwave and no shape
at all for an explosion - it read as a bubble being blown. What carries it now is the core: it snaps
to full in a couple of frames and decays, where the ring it replaced eased open over half the beat.
Everything in it is tinted from what the class throws, so a second thrower with a different mote
gets a blast in its own colour without another branch in the renderer.

| Effect | Timing |
| --- | --- |
| Arrow / mote | crosses from shooter to target over t 0.10 - 0.46 |
| Slash | sweeps through 64 degrees at the target over t 0.32 - 0.72 |
| Cleave arc | a tapered blade swept 90 degrees across the three struck tiles, t 0.18 - 0.78 |
| Bird launch | flies straight to the scouted tile over t 0.08 - 0.68, mirrored to its heading but never rotated - a banking bird flying west would be upside down |
| Bird lost | hovers until t 0.42, flushed as it is struck, tumbles forward to its shadow and fades by t 0.94 |
| Blast | a white core snapping open at t 0.42, two shockwaves out to t 0.86, embers thrown clear, and fire on every covered tile burning down to smoke by t 0.94 |
| Volley | the shot climbs away over t 0.04 - 0.20, then one arrow falls on each struck tile, landing over t 0.32 - 0.46 and standing in the ground until t 0.68 |
| Shove | both fighters converge on the contested tile by t 0.40, then the loser is thrown back out past its own tile and steps onto it by t 1.00 |
| Balk | a step into a held tile leans `balkReach` of the way by t 0.40 and eases back to its own tile by t 1.00 — no overshoot, and silent |
| Ward | pulses on the guarding unit for the whole beat; struck gold over t 0.42 - 0.74 when the guard turned a blow back |
| Burning ground | wall clock, not the beat: two short trails of flame per tile at two heights, each a bright bed under three banks of tongues on their own hash, over a glow, with sparks rising. Ground lit this turn waits for the blast at t 0.42; ground that went out this turn burns on to the end of it |
| Relic | wall clock: light, shaft and cup, beating faster as it nears - a ghost of itself until the turn it can be lifted, solid from then. Lifted, it bursts and the cup rises over t 0.50 - 0.98 |
| Mist haze | wall clock: long low banks over the dead ground, shifting a fifth of a tile over twenty seconds. None within a tile and a half of the ring, full strength three tiles further out, and thinner as the ring closes (`mistHazeAlpha`) |
| Fall | the figure goes over from t 0.42 to 0.96 and a wisp rises from t 0.50 |
| Blink puff | at the old tile before t 0.40, at the new tile after — it changes tiles as the figure does |
| Vanish shroud | a cloud and a ring closing *in* on the caster to t 0.45, then a puff at the tile stepped to — **that second puff is drawn only for the Rogue**, see [Hiding](#hiding) |
| Out of the shadows | the shroud backwards over the first half of the beat, on the walk's clock: the cloud opening and thinning over a figure that comes up through it. Drawn on the figure and only where the figure is drawn, see [Hiding](#hiding) |
| Wayward Bolt | a spark gathers on the caster's staff to t 0.24 and is let go upward by t 0.36; over the target, a ring collapses to t 0.38 and lightning falls - three strokes flashed hard, dim, hard, out by t 0.56 |

The Bolt is the one effect with two ends and nothing in between, and they are **gated separately**:
the wind-up needs the caster's tile to be visible, the strike needs the struck tile, and neither
stands in for the other. That is the skill working as designed rather than an edge case - it is cast
without range or line of sight, so from the target's end it should be a stroke out of a clear sky,
and from the caster's end a spark going up over a board where nothing happens that you can see.

The wind-up is drawn in `fx_spark` and the same arc blue as the strokes that fall, **not** in
whatever the caster's class throws. It took `ClassDef.Projectile` for a while, which for the Mage
is an ember with a tail: the caster lobbed a small fading firebolt into the air and lightning came
down a board away, as if two different things had happened. What is gathered here *is* the stroke
that lands, so it is lit as that stroke. The spark is four arms, each kinked twice and thrown out
from a bright core thick to thin — five even legs of one width was the first try and it read as a
spider. It is shown between a seventh and half a tile across, so nothing in it can rely on detail
surviving: the read at that size is a hard core with a few spikes off it, and the zigzag is what
those spikes are made of rather than something to be counted.

`fx_lightning_0..2` are three separate strokes rather than one flashed on and off. The channel is
redrawn between flashes instead of re-lit, because a single frame brightening and dimming reads as
a light being switched rather than as a strike; every path ends near the middle of the sprite so the
point of contact does not wander off the tile from one frame to the next. Each is drawn far wider
than it looks in the file - stood on the struck tile it is stretched about three times taller than
it is wide, which flattens every kink towards vertical, so the zigzag is authored at the shape it is
*displayed* at, the same argument as the 9-sliced frames being drawn at the size they are shown.

### Sound

Twenty-five sound effects are synthesised by `SoundDesign.cs` into `Assets/Audio` and written
straight to WAV. Two more - the Warlock's `eldritch` and `pact` - are **supplied rather than
synthesised**, and they are the only clips in the game that are. That distinction is why they sit in
their own `SourcedBankClips` table: `Regenerate Art and Audio` will not rebuild them, so a missing
one warns rather than erroring, because "regenerate first" is real advice for every other clip and
useless for these. `AudioBank.Play` falls back to near neighbours for both - the beam is lit like the
Mage's stroke, the pact weapon is still a blade - so a gap is never silence, and a silent cast is
indistinguishable from an order that never resolved.

Sourced clips are imported with the same settings as the synthesised ones — uncompressed PCM,
decompressed on load, since they are one-shots fired mid-turn and a decode on first play is a hitch
exactly when the turn is busiest — but **not converted to match them**. They keep their own rate and
their stereo. Folding them to mono to match the generated set is what made them sound thin: two
channels summed cancel each other wherever they disagree, which is precisely the width somebody put
there on purpose. Nothing in this game is positional, so the pool plays them as recorded.

They are also **played straight — at pitch and at full gain**, where every synthesised clip is
wobbled a few percent. That wobble exists so sounds firing constantly do not turn mechanical, and
both halves of the argument invert here: a recognisable authored sound resampled either way each
cast is one the player never hears twice the same, and a skill on a three-turn cooldown has no
repetition to disguise. The wobble was only taking the edges off something already shaped. The
fallbacks keep theirs, being synthesised clips doing their usual job.

The first set was plain tones over smoothed noise
and sounded like an 8-bit handheld; the toolkit now does what recorded foley is mostly made of:
swept resonant filters for whooshes, fire and wind; modal synthesis (inharmonic partials) for wood,
steel and mail; a hard-damped Karplus-Strong for the bowstring's slap; fast amplitude flutter for
flame, cloth and thunder; additive brass that brightens on the attack for the horns; and a small
reverb so nothing stops dead.

**The palette is a medieval battlefield, leaning realistic.** Wood, steel, mail, bowstrings, fire,
drums and horns - and nothing that rings like a menu. The interface is low wooden knocks, pieces
moved on a war table; an earlier pass used marimba notes and bells, and pitched that high anything
that fires on every cursor step reads as a toy. The clock warning is a war drum for the same reason,
and no clip in the game is a bell. Every clip
draws from its own xorshift stream seeded by its file name, so regenerating is byte-identical and
adding a clip does not disturb any other.

**Which sound an attack or skill makes is a field, not a class check.** `ClassDef.AttackSound` and
`SkillDef.Sound` hold a `SoundCue`; left on `Auto`, an attack guesses from its range (blade or arrow)
and a skill from its `SkillKind`. Four are authored: the Mage's staff is `Arcane` rather than an
arrow, the Archer's Volley is `Volley` rather than the Fireball's `Fire` - both area blasts, and
telling them apart must not mean `Class == Archer` in the playback code - and the Warlock's two make
the same point twice over, since Eldritch Blast and Pact Weapon are *both* `SkillKind.Beam` and
sound nothing alike.

| Moment | Clip |
| --- | --- |
| Selecting, confirm, cancel | `ui_move` a low weighted thud; `ui_confirm` a clatter of pieces into one firm knock; `ui_cancel` a lower, muffled knock |
| Moving | `step` - two booted footfalls, heel then sole, on earth; Swift Step is `dash`, a rush of air and a cloak snapping |
| Basic attacks | `sword` a heavy swing with a damped glint of steel (Knight, Rogue); `bow` the string's slap and the fletching hissing away (Archer); `arcane` a flung bolt of fire (Mage) |
| Shield Wall | `shield` - wooden shields thudding into line, iron bosses clanking, mail jingling |
| Fireball | `fire` - flame catching in a "fwoomp", a fluttering roar, embers |
| Volley | `volley` - a ragged line of bows loosed, shafts hissing overhead, a scatter of thunks |
| Wayward Bolt | `lightning` - a crack and thunder rolling in |
| Scouting Bird | `bird` - wingbeats and a falcon's cry |
| Shadowstep | `vanish` - a cloak swept round and smoke closing in |
| Eldritch Blast | `eldritch` - supplied, not synthesised. At 1.9s it outlasts the 1.15s playback and tails into planning, as `lightning` already does |
| Pact Weapon | `pact` - supplied, not synthesised |
| A blow lands | `impact` - a saturated body thud, a slap of cloth, and a crack on top |
| Two fighters collide over a tile | `shove` - mass against mass, mail shaken by it, and boots dragging through grit |
| Somebody falls | `death` - a soldier going down in mail, and the dropped sword clattering |
| The mists close in | `mist` - gusting wind, a thin whistle, a low rumble and a dark semitone drone |
| A relic is foretold | `relic_rise` - one horn a long way off, calling a rising fourth over a single soft drum. The muster's horn heard from across the valley, to everyone |
| A relic is lifted | `relic_take` - the heal's warm swell an octave fuller, over a low drum, with a breath of brass as it opens. To everyone |
| You recovered by holding | `heal` - a slow warm swell, to the healed player only |
| Clock warning, match start, result | `turn` two war-drum beats; `start` war drums and horns; `victory` / `defeat` fanfares |

`AudioBank` plays them through an eight-voice pool - a reused voice keeps its old one-shot but
bends its pitch, so the pool has to be wide enough for a busy beat. Battle sounds are
**deduplicated per turn**, one per distinct cue, so eight players swinging produce one sword sound
rather than eight.

`impact` and `shove` are the pair most at risk of being confused, and what separates them is *when*
the brightness arrives rather than how much of it there is. Measured in 20ms windows above 3.5kHz,
`impact` is loudest in its very first one and falls away from there - the crack of something giving
way, at the moment it gives. `shove` starts quiet up there and peaks two windows later, because
what is bright in it is mail being shaken by a collision that has already happened, and under that
its thump is pitched lower and rings half again as long. `shove` was the impact clip dropped a
fourth for a while, which moved the crack without removing it: a blow landing in a lower room.

**A sound obeys the fog exactly as drawing does.** A unit is heard where it started or ended the
turn if either is in sight - and never if it is hidden from you, because a footstep inside your
vision from a Rogue you cannot see places it as surely as drawing it would. Shadowstep's own sound
is asked of the tile the Rogue *left*, where the shroud is drawn, never the one it went to. A
Fireball or bolt landing in sight is heard even when its caster is not, since the blast is drawn
there too. The heal chime plays only to its owner.

### Health pop-ups

Everyone whose health moved in a turn gets a figure over their tile on the beat the blows land, which
rises and fades over `popupSeconds` (the **Board** object, with `popupScale` and `popupRise`). Damage
is red - `-8`, blows and mist together, after cover and guarding - and health recovered by holding is
green - `+2`, only what was actually recovered, so a unit already at full health holding shows
nothing. A unit that is hit does not heal by holding, so that is one figure per unit per turn.

A relic lifted is a **second** green figure, a third of a tile above the
first (`MatchController.TurnBoons`), rather than added to it: a fighter hit for seven while lifting
a relic read *"+1"*, which is true and says neither thing.

The amounts travel in the turn payload as one signed number per unit
(`MatchController.TurnHealthChange`) rather than being worked out from the health change, for two
reasons. Health floors at zero, so a killing blow of ten on someone
with three left would have read `-3`. And the host has already applied the damage by the time it
handles its own result - the same reason the start-of-turn snapshot is broadcast.

The timing is real time, not a slice of the playback beat, so the figure outlives the turn's
animation and is still readable once the next planning window has opened under it.

**Who gets a figure is who gets drawn**: it asks `BattleView.Drawn` at that instant. A number over a
tile the viewer cannot see says someone is standing there as plainly as drawing them would, so a
blow landing in the fog pops nothing on that screen, even when the battle log names it.

## The clock

Both phases derive from a single **absolute deadline on Photon's server-synced clock**
(`PhotonNetwork.ServerTimestamp`), not from locally accumulated `Time.deltaTime`:

```
msLeft       = nextDeadline - ServerTimestamp
playbackLeft = msLeft - planningMs
ResolveT     = 1 - playbackLeft / resolveMs     // playback beat
TimeLeft     = msLeft / 1000                    // planning window
```

The master stamps `nextDeadline` when it resolves and ships it inside the turn result, so:

- every client shows the **same countdown**, with no drift between machines
- a client returning from a backgrounded tab **snaps to the correct time** instead of resuming
  where it left off, and skips animation it missed rather than replaying it
- the master claims the next deadline the instant it resolves, so it cannot double-resolve in the
  frames before its own broadcast round-trips back

### One latency allowance, budgeted at both ends

A shared absolute deadline keeps everyone in step, and left to itself it pays for that by **eating
the front of every animation**. A client only learns the turn resolved a hop after it did, and then
derives a beat that is already that far along — so it does not start the playback late, it starts it
part-way through. This was written up here as latency being "absorbed", which is a generous word for
it: on a 1.15s playback a 250ms hop swallowed the first fifth of every turn, and a projectile is
only drawn between `ResolveT` 0.10 and 0.46. Most of a fireball's flight, gone. At 500ms the mote
appeared for the last few frames of its arc, after the burst at 0.38 had already started — which
reads exactly as the blast going off on the target tile with nothing thrown at it.

The same hop was dropping orders in the other direction. Input stayed open until *your* copy of the
result arrived, while the host stopped listening the instant its own clock hit zero, so an order
given in the last fraction of a second was accepted locally — confirm sound, order bar locked — and
then never happened. Worse, the host filed it *after* clearing the table, leaving it in
`submittedOrders` to fire on the following turn as a move nobody had given.

`latencyAllowanceMs` (default 150) is one Photon hop's worth of slack, spent at both ends of the
round trip:

| | Before | Now |
| --- | --- | --- |
| Host stops accepting orders | at the deadline | one allowance past it |
| Client stops accepting input | when the result arrives | at the deadline |
| Playback is scheduled to start | the moment the host resolved | one allowance later |

The two halves are a pair. Input closing exactly when the clock does is what makes the grace window
a *network* allowance rather than extra thinking time: anything you were allowed to enter has a
whole hop to reach the host before it stops counting. And leading the playback start gives that same
hop somewhere to happen — `ResolveT` clamps at 0 until the scheduled moment, so the host holds on
the pre-turn board while the slowest client catches up, and then everybody moves at once.

Measured against the beat arithmetic, the share of the animation a client never sees:

| One-way hop | Before | Now |
| --- | --- | --- |
| 40ms | 3.5% | none |
| 80ms | 7.0% | none |
| 120ms | 10.4% | none |
| 200ms | 17.4% | 4.3% |
| 350ms | 30.4% | 17.4% |

Orders arriving after the host has resolved are now **dropped** rather than held for the next turn —
the allowance exists so that this is the case that never happens, rather than the case that happens
quietly.

The cost is two allowances of dead air a turn: 6.15s becomes 6.45s, a 4.9% longer turn. The playback
itself is not shortened; only its start moves.

Subtraction against `ServerTimestamp` is deliberately plain `int` arithmetic: the timestamp wraps,
and two's-complement wrap-around cancels in the difference.

This makes the clock *consistent*, not *authoritative* - the master still needs frames to run the
resolve step. Which is why the room watches whether it is getting them.

### When the host stops answering

The host is an elected player, so a host that stops running frames stops resolving turns and the
board sits still for everyone. On WebGL that is one alt-tab away: a hidden tab stops the player
loop, and PUN's WebGL keepalive is an `InvokeRepeating` driven by that same loop rather than the
background thread it uses on every other platform, so the host stops answering the server too.

Photon does eventually notice and elect someone new. But it takes around ten seconds of a board that
does not move and no word about why - which reads as a crash - and it ends with the host **dropped
from the match** rather than merely skipped. It also does nothing at all for the case it cannot see:
a host throttled rather than hidden answers pings perfectly well while resolving far too slowly to
play against.

So the room claims the job earlier, in `MatchController.WatchTheHost`:

| Piece | Rule |
| --- | --- |
| `HostOverdueMs` | how far the host has overrun the deadline it set itself; zero on the host, and in any phase where nobody is waiting on a resolve |
| `hostStallMs` | how much overrun is a stall rather than a slow round-trip. Default 2.5s - comfortably past normal latency, comfortably inside Photon's own peer timeout |
| `takeoverStaggerMs` | added per place in the queue, so the lowest-numbered client still running frames usually claims it uncontested |

Two things about it are load-bearing. **A candidate proposes itself, never a neighbour**: the whole
point is that the new host is demonstrably still running frames, and a client that has frozen cannot
nominate itself - electing "the lowest actor number" would happily hand the room to another corpse.
And **`Room.SetMasterClient` is a compare-and-set** on the room's `MasterClientId`, so several
clients asking at once is safe: the server takes the first and refuses the rest. The stagger is
politeness, not correctness.

The handover costs exactly one turn. Orders are raised to `ReceiverGroup.MasterClient` rather than to
the room, so everything submitted that turn went to the old host and went down with it; the new host
holds only its own order, which it stored locally before raising. The log says so in as many words,
because a turn where everyone stands still is otherwise indistinguishable from the game dropping
inputs.

While the room is being claimed the top bar reads *"waiting for the host..."* instead of a clock
frozen at 0.0s. That is the part that matters most: the stall was always survivable, but it was
never legible.

### The first turn is longer

The first planning window gets `openingGraceSeconds` (2s) on top of the usual five. Nobody has seen
the map before the horns sound, and five seconds to read the ground, find who is in sight and choose
a first move went mostly on the first two. It is added to the opening deadline and nowhere else:
every client already derives its clock from that deadline, so nothing has to be told that the first
turn is special. The timer bar sits full through the grace and then drains as usual.

**The opening window is `planningSeconds` itself, never `PlanningSeconds`.** The derived one asks
who is standing, and at the muster `Units` is still the roster of the match before: a rematch after
a bot had won took the bots-only second for its first turn, and opened on three seconds to read a
new map where the first match of the session had seven. It showed up as *"sometimes there is no
extra time on the first round"* - sometimes being whenever the last match had gone to a bot.
Anything else `BeginMatch` reads off `Units` has the same trap, for the reason `BroadcastState`
already sends no marks or tallies on turn 0.

### The muster waits for the clock

**For the first second in a room there is no server clock to read.** Every room is a fresh
connection to a game server, and `PhotonNetwork.ServerTimestamp` is zero until that server's
timestamp has come back over it - one round trip on UDP, and on a WebSocket (the web build, and the
editor while its build target is WebGL) whenever the next ping carries it. Traced in the editor from
the moment of joining:

| | Before | Now |
| --- | --- | --- |
| The hall is on screen, its button live | 602ms, clock 0 | 422ms, clock 0 |
| *Call the Muster* pressed at once | deadline stamped `0 + 7000` | muster owed; the hall says *"The muster is called..."* |
| The server's clock arrives | 917ms, reading 1,243,157,079 | 930ms |
| | turn 0 is a billion ms overdue and resolves on the spot | the muster is called, 7ms later |
| The first turn resolves | 1.1s after joining, nobody having moved | about 7.2s after the muster: the opening window and one allowance |

That is the report *"entering the hall and quickly pressing start, the timer sometimes goes up to an
absurd amount"*. Whether the opening turn came out a billion milliseconds overdue or weeks away
depended on the sign of that server's tick count, which wraps every 49 days - so one server skipped
the first turn and another showed a countdown in the millions of seconds, and *sometimes* was
whichever the room landed on, and whether the button was pressed inside the gap. The trace is the
first of those. The second is the same subtraction against a server whose count has gone negative,
and was not caught in the act.

`MatchController.ClockReady` is the test - offline, or a timestamp that is not zero - and it is
asked at both ends:

- **The host does not stamp a deadline without a clock.** `BeginMatch` called too early sets
  `MusterOwed` and returns; `Update` calls it the frame the clock can be read, having checked again
  that this is still the host and there are still two to fight. The hall's button goes quiet and
  its hint says the muster was heard, or the wait reads as a press that missed.
- **Nobody derives a countdown without one.** `MsUntilDeadline` holds the phase at its start - a
  full window, or a playback not yet begun - until the clock arrives, then snaps to the true time.
  That is the client who walked in a moment before somebody else called the muster. It matters
  beyond the readout: a deadline that looks long past is exactly what `WatchTheHost` takes a dead
  host for, and a client with no clock would have asked for the room.

Anything new that stamps or reads the deadline goes through those two, never `ServerTimestamp`
directly.

### When only bots are left

Once every unit still standing is a bot, the planning window drops from `planningSeconds` to
`botsOnlyPlanningSeconds` (1s): nobody alive is choosing anything, and the fallen are only
watching. Playback is untouched.

The length is derived, not sent - `PlanningSeconds` reads only who is alive and who is a bot - and
that has one consequence. Every client splits the shared deadline into playback and planning with
this figure, so it must agree everywhere, and clients judge it from the board *after* the turn.
The host therefore sets the deadline a second time at the end of `ResolveTurn`, once its own board
matches what it is about to send. Claimed only from the pre-turn board, the turn the last person
fell would have given the host a five-second window and everyone else a one-second one.

**The screen says so.** A small notice - *"Only bots remain - fast-forwarding to the end"* - sits
under the timer rail, centred over the board, for as long as `OnlyBotsStanding` holds and two or
more are left (with one left the result screen is the notice). Unannounced, the clock suddenly
running at a third of its pace looked like the game racing out of control in front of the players
who had fallen and were watching it finish. It is a dark pill rather than bare text because it sits
over the board's top row. Built by `Rebuild Unit Panel` (`BotsNotice`), shown by
`BattleHUD.UpdateBotsNotice`.

### When every order is in

Once everyone a person is steering has given an order, the clock drops to `allInSeconds` (1s) and
the turn resolves when that runs out. Five seconds is sized for the hardest decision of a match and
most turns do not hold one: against a hall of bots, everything after your own click was a wait on
a clock nobody was using.

**The deadline is moved; the turn is not resolved ahead of it.** `MatchController.CallTheTurnEarly`
stamps a new `nextDeadline` on the host and sends it to the room as `NetEvent.TurnCalledEarly`,
and everything downstream of the deadline goes on exactly as it did - input closes when the clock
does, the host listens one [allowance](#one-latency-allowance-budgeted-at-both-ends) past it, and
`WatchTheHost` measures a stalled host from it. Resolving on the spot would have been less code and
wrong twice over:

- Every client derives its clock from the deadline, so a result that arrived ahead of it would
  land on screens still counting down - input cut off mid-aim, with nothing having said why.
- An order can be given again until the clock runs out, and the order bar says so. Resolved the
  instant the last order landed, whoever committed last would lock everybody else's in. The second
  that is left is the same second for everyone.

| | Rule |
| --- | --- |
| Waited for | every living fighter with a person behind it who is still in the room |
| Not waited for | bots, who choose as the turn resolves; the fallen; and anyone who has walked out, whose fighter falls at the resolve anyway |
| Only bots standing | never called early - that turn has `botsOnlyPlanningSeconds`, and it is that knob's to set |
| Less than `allInSeconds` left already | nothing happens. The clock is only ever moved nearer |
| An order changed inside the second | stands, and does not win the window back - or one player picking again and again could hold the turn open |
| The turn after a host takeover | the new host holds only its own order, so it is called early only if the others give theirs again |

It is asked every frame on the host rather than as each order arrives (`EveryOrderIsIn`), for the
reason `KeepTheDoor` is: an order landing is one of the moments that can settle it, somebody
leaving the room is another, and that list is the kind that grows.

**The event names its turn.** It carries the turn number beside the deadline, and a client applies
it only while planning that turn. The room can change hands between its being sent and its
landing, and a deadline from the turn before, applied to the one after, would close a planning
window that had only just opened.

**The screen says so**, for the reason it says when only bots are left - a clock that jumps without
a word reads as the game having broken. The order hint becomes *"Order set: Hold. Every order is
in - pick again to change it."*, a phone's narrower row drops the second half, and the fallen, whose
hint is otherwise empty, are told *"Every order is in."* The timer bar is still measured against
the whole window, so it drops to a fifth and drains from there.

Nothing about it is in the turn payload, so a client on the build before simply has the result
arrive while its clock still shows time, and a host on the build before never calls a turn early.
The board cannot disagree either way - only that second of the clock.

## Tile inspector

The panel under your unit describes whatever the pointer is over - or, while aiming by keyboard,
whatever the cursor is on, so inspecting works without a mouse. It reports:

- terrain name and its icon, then its three rules as figures on one line: cover, line of sight,
  footing
- **that it is inside the mists**, when it is — safe ground says nothing at all
- how many tiles away it is from your unit
- the occupant, if one is **currently visible**: name and class, then a row of icons carrying
  health, strength, and its attack's damage and range - the last two set close together with a gap
  before them, because they are one fact about one attack rather than two loose numbers, and reading
  them as a pair is what tells you whether you are standing inside its reach

The zone line only appears for dead ground. Safe is almost the whole board almost all of the time,
and a row reading "normal" on nearly every tile teaches a player to stop reading the panel — the
board already carries three separate cues for where the ring is.

**Cover reads amber** in the trait list, not the green-good / red-bad the rest of it uses. The same
30% is help when you are behind it and an obstacle when you are shooting through it, so it has no
fixed side — `Ink.Warn` already means "worth noticing before it costs you". The list also gives a
**crag** a cover line despite it being ground nobody can stand on, which would have been noise before
and is now the most important thing about it.

The three are always the same three in the same places - a shield and a percentage, an eye and
*clear* or *blocked*, the move arrows and *open* or *no* - from `TerrainLibrary.Traits`, which the
guide's terrain cards read too. It was a line per rule, and a different number of lines per
terrain, with "No cover" and "Passable" spelled out on nearly every tile of the board; before that
it read "30% cover, crossed or stood in", which is the rule stated correctly and four extra words on
a line you read on every tile you point at. That the figure counts both ways is what the amber is
already saying, and it is written out once here rather than on every hover. What else lies on the
tile is a short line each: *In the mist*, *Relic - in 3 turns · +8 health, refresh skills CD*,
*Burning [damage]4 ⌛2*.

What the panel does *not* carry is the cover on the shot you are lining up. That reads on the board
instead — see [Aiming reads on the board](#aiming-reads-on-the-board).

### Aiming reads on the board

Four cues, all anchored on the tile being aimed at rather than in a panel, all drawn by
`BattleView.RenderAim`:

| Cue | Where | Says |
|---|---|---|
| A white dotted line from your fighter | along the shot | which of the highlighted tiles you are actually pointing at |
| An open white cross | the middle of the tile | this is the one |
| The skill's own art, or the order's glyph | bottom-right corner | what you are about to do there |
| A pale amber figure, e.g. *-30%* | top-right corner | what cover will take off the shot, when there is anything to say |

The line is the one cue that is not always drawn: a `CoverRule.FromAbove` skill has no line, because
nothing travels along one — see [Not everything travels along the ground](#not-everything-travels-along-the-ground).

**The badge shows the skill's own illustration where it has one.** `icon_skill` is a sparkle: it says
"a skill", which the lit button already said, where the skill's art says *which* skill — and both
skill slots share that one glyph, so without this a Mage aiming Fireball and a Mage aiming Wayward
Bolt drew the same badge. The per-order array is the fallback, and all Move and Attack ever have.

That art is hand-drawn and authored at whatever size it was drawn at, which surfaced a latent bug:
`PaintAt` takes a *localScale*, and a localScale only means "this fraction of a tile" for a sprite
whose bounds are exactly one unit. Every generated sprite is — they are painted at a
pixels-per-unit equal to their pixel size — so passing `tileSize * scale` straight through worked
for as long as the badge only ever showed one of those. The first skill illustration to reach it
rendered about three tiles wide. `BattleView.FitBox` now normalises by the sprite's own bounds, so
the scale means the same thing for any sprite.

None of it tells a careful player something they could not work out. That is the point: at a
five-second turn there is no time to work anything out. A wash of highlighted tiles says where you
*could* aim, and finding the one-tile-brighter square among forty of them is a job the line does
instantly. The glyph answers "with what", which until now lived only on a button at the other end of
the screen.

**The middle of the tile belongs to the cross, and the two badges are pushed into the corners.** The
glyph used to sit in the middle at nearly half a tile across, on top of whoever was standing there;
you aim at a tile in order to read it, and an annotation that covers the thing being read defeats
itself. The cross is drawn **above the units** for the opposite reason — it sat below them at first
and disappeared behind exactly the tiles worth aiming at — and its **middle is left open** so the
fighter shows through it. Both corner badges sit one diagonal offset out, so they stay a matched
pair rather than drifting apart as they are tuned.

The cross is **diagonal, not upright**: `icon_move` is a four-way arrow on the vertical and
horizontal, and while a move is being aimed the two are within a tile of each other.

The cover figure used to be a line in the tile inspector, which sits in the bottom-left corner — so
reading what a shot would cost meant looking away from the shot to find out. Cover is a property of
the **line** between two tiles rather than of either end, and the number belongs where that line
lands.

**It only ever says what you lose, and only when there is something to say.** Three cases draw
nothing at all:

- a clear shot, because a *"-0%"* over every tile you point at is noise that teaches you to stop
  reading it;
- a `CoverRule.Ignored` skill, because nothing takes cover off it — and *"ignores cover"* is a fact
  about the skill rather than about the tile, true of every square you could point it at. A label
  that never varies is a label nobody reads. The skill's entry in the unit panel says it once,
  where there is room to say it properly;
- a figure that would rest wholly on ground the player has not explored — a blow from above aimed at
  a tile never seen, or a line whose seen tiles add up to nothing — see below.

A fully covered tile reads **"blocked"** rather than *"-100%"* — the arithmetic is not the point, the
consequence is. Anything short of that reads *"-50% DMG"*: a bare percentage beside the reticle
could as easily be hit chance, and the suffix says which number is shrinking.

The label sits on exactly the tiles the range tint paints, and a thin outline was not enough to lift
orange text off a red-orange highlight. So the strokes are dilated, rimmed, and set on a dark
translucent plate (a TMP `<mark>`). The plate carries contrast only; the colour inside it still comes
from `Ink`.

It is **pale amber**, through `Ink.Cover`, on a plate that is nearly opaque. For a while it was a
dark orange, which separated from the attack tint in hue and then sank into it in brightness - over
a highlighted tile the figure was the dimmest thing there. It was `Ink.Bad` red on the reasoning that this is damage
coming off your own blow, which is what the log paints red when it comes off your health — and that
ignored where it is read. The badge sits on the board, on a tile already outlined in the attack tint,
which is a salmon red: a red figure on it was a red mark on a red mark. Amber separates from both
that outline and the green under it, and is lighter than either. The cover *trait* in the tile inspector stays amber, because
there the same terrain is equally a thing to stand behind; it is only once you are pointing through
it that it is unambiguously against you.

#### The figure obeys the fog, but not further than it has to

The figure is derived from terrain, so printing it over ground nobody has been to hands the terrain
out for free: *"-50%"* on an unexplored tile says **ruins** as plainly as drawing them would.

Wayward Bolt makes that unmissable — it can be aimed at any tile on the map, including ground the
caster has never seen — but an ordinary shot has the same leak, because its range reaches past its
sight and cover accumulates over tiles on the way that may be unexplored too. So
`BattleView.KnownCover` reasons about **every tile the figure is summed from**, not just the target,
asking `BattleMap.LineBetween` for exactly the tiles `CoverBetween` would add up.

It **walks** that line rather than demanding the whole of it be known, because what the seen tiles
add up to is yours. Cover only ever accumulates, so an unexplored tile can add to the total and never
take from it: the explored tiles' sum is a **floor** the real figure cannot fall below, wherever
along the line the gaps are. The badge says so with a plus — *"-30%+ DMG"*, this much at least and
whatever the unseen tiles add. It is not a reading of the hidden ground, because nothing about the
hidden ground could make it wrong. A floor of a hundred is a verdict, *"blocked"*, whatever lies in
the gaps.

The cross that marks where a blocked shot dies follows the same reasoning. Over explored ground it is
the tile the resolver will stop the shot on. Past a gap it is the furthest the shot can get: it may
die sooner, on something the player has not seen, and they find that out by firing.

This went in two steps. The badge first answered all or nothing, and then learned that a *"blocked"*
reached on seen ground owes the unexplored tiles nothing — measured across 556,877 Archer shots over
40 seeds, that took it from answering 97.6% of them to 98.2%, with zero figures drawn from
unexplored ground and zero verdicts contradicting the resolver. But anything short of a hundred still
went silent at the first unexplored tile, which left an Archer looking at two woods on the way into
the fog with no figure at all, as if the woods were not there. The floor is the rest of the same
argument: the answer must not *depend* on hidden ground, which is a different thing from hidden
ground being absent.

That is `LineBetween`'s reason to exist. The line is walked in **one** place and both the sum and the
fog check read it, so the board can never quote a number worked out from tiles it had decided not to
admit to. Extracting it left `CoverBetween` byte-identical — checked over all 2,621,440 cell-to-cell
pairs across 40 seeds, zero mismatches against the walk it replaced.

All four read from **`MatchController.AimedCell`**, one answer shared between them so they cannot
disagree about what you are pointing at. It is deliberately stricter than `InspectCell`: that
describes whatever the pointer is over, including ground you could never reach, and drawing a line to
an illegal tile would be promising a shot that is not on offer.

The line is **dashes, not a bar**, and **white, not the order's colour**. A solid bar between two
tiles reads as a wall or a beam — something the board *contains* — where a dotted one reads as an
annotation drawn over it, and it stays legible across the range wash that a solid line of the same
colour sinks into. The colour is left alone for the same reason: the order's tint already covers
every highlighted tile and the badge on the target, and a third copy of it competes with the one cue
that has to win, which is where the line ends. Dash length, gap, thickness and opacity are all
Inspector fields.

Each dash is its own sprite, `ui_aim_dot` — rounded, soft-edged, and drawn at 40% opacity. A
hard-edged rectangle laid end to end reads as a dashed *rule*, a piece of diagram; the rounding and
the falloff turn each one back into a mark, and the opacity keeps it an annotation rather than
something the board contains.

The corner radius stops just short of the half-width, which is where the dash would become a
capsule: a row of lozenges reads as beads on a thread — a thing in the world again, just a
friendlier one — and leaving a flat side down the middle keeps the row reading as a line. The
feather is deliberately most of the sprite's width before it is stretched, because nothing about
the mark should have a hard edge.

It is painted square and stretched into the dash's aspect by the view, so the rounding and the
falloff come out wider along the line than across it. That works in its favour — the stretch is
along the direction of travel, so the ends soften more than the sides and each dash tapers toward
the next — and it saves writing a non-square encoder for one sprite.

The figure is **not part of the overlay pool**, and that mattered. Pooled overlays are swept by the
disable loop at the end of `RenderOverlays`, so anything not drawn this frame turns itself off; a
kept GameObject has to be put away by hand on every path that draws nothing. `RenderAim` returned
early without doing that, so the last figure you aimed at stayed on the board through the whole
resolution and into the next turn — a number describing a shot that had already happened. Every
early exit hides it now.

The figure is world-space TextMeshPro made on demand and kept, the way the overlay pool is, rather
than a canvas element — it has to sit on a tile, and the camera is a fixed orthographic size so it
never has to fight a projection to stay legible. Its rect is pivoted on its **left edge** so the
transform position is the corner the text grows out of, rather than its middle sitting on that
corner and half the figure spreading back across the reticle. Its font, the dash and cross sprites (`ui_aim_dot` and
`ui_aim_cross`, each painted at a pixels-per-unit equal to its size and therefore exactly one tile)
and the order glyphs are wired by `Rewire UI References`; **without that pass they are null and none
of this draws.**

Fog is respected in both directions. A tile you have never scouted reads *"Unscouted"* and nothing
more. A tile you have explored but cannot presently see reads *"Out of sight - anything could be
here"*, rather than quietly revealing that it is empty - the inspector must not leak what the fog
is hiding. A tile holding a **hidden** unit reads exactly like an empty one, for the same reason:
see [Hiding](#hiding).

It rebuilds only when what it is describing changes, so hovering costs nothing per frame.

### It doubles as the skill inspector

Resting the pointer on a skill tile in the unit panel hands this panel over to that skill: what it
does, how many turns it takes to recharge, and how far it reaches. The reach is drawn **on the
board** at the same time, dimmer than a live aim — a range given as a number of tiles is far harder
to judge than the same range drawn on the tiles you would be aiming at.

One panel rather than two, because they are never both wanted: the pointer is only ever in one
place, and a second box would have to go somewhere the board currently is.

The header caption says which job it is doing — **TILE** with the coordinates in the corner,
**SKILL** with the key that casts it, **PASSIVE** with *always on* when the pointer is on the
passive tile, and **INSPECT** over *"Hover a tile or skill"* before any of them.
It used to be scene text reading TILE whatever the panel held.

Beside the skill's name is whether it can be cast: *ready*, or *On CD: 2 ⌛* - that it is cooling,
and the turns that has left to run (`BattleHUD.ReadyLabel`). The hourglass and not the clock, on
purpose: the clock on the line below is the skill's cooldown, the figure that never changes, and
this is a wait already under way, counted down like a fire's turns left. Under one picture they
would be two different numbers both labelled "cooldown". It read *"ready in 2"*, which named the
state it was not in.

That word - *ready*, *On CD*, a passive's *passive* - is set at 70% of the name's size and kept in
one piece (`BattleHUD.Status`). It has to be: the name's line is 218 units wide, and at the name's
own size *"Scouting Bird   ready in 3"* was already a line and a word, the figure wrapped down onto
the row of icons underneath. That was true of the three longest skill names - Scouting Bird,
Wayward Bolt, Eldritch Blast - and went unseen because it takes casting one and then pointing at it.
**A new skill name longer than those needs measuring against that line**, in the running game.

Above the rule are the skill's figures as icons on one line - **damage, reach, area, cooldown**,
in that order for every skill, leaving out any the skill does not have. Below the rule is the
description, and under it each rule the skill carries by name, **written out**: *"Riposte - A
counterattack while the guard is up: whoever strikes you from the next tile takes 4."* The lobby's sheet only names those and
answers when the name is pointed at; this panel is itself what pointing gets you, so nothing in it
can be asked a second question, and it carries no underlines for the same reason. A bolt's range
reads *anywhere* rather than a digit, a reach of one reads *Melee*, and a kind whose range is a
distance travelled shows it under the move arrows and gets one generated clause (*"Straight line
only."*).

### The aiming cursor is not shown until it is used

Choosing an order pre-aims the keyboard cursor so `Enter` can commit straight away, but it is not
drawn until an arrow key is actually pressed. Painting it immediately put a pulsing white tile on
the board that a mouse player never asked for and could not account for. `InspectCell` follows the
same rule, or the panel would describe a tile nothing on screen is pointing at.

## Icons

Nineteen placeholder glyphs are generated into `Assets/Art` as flat white shapes, so the UI can tint
them freely: move, attack, skill, hold, HP, range, sight, clock, players, zone, strength, area,
cover, tick, damage, duration - and the attack three more times, as a bow, a staff and a dagger.
They appear on the order buttons, the stat rows in your unit panel, the top bar, and the class
strip in the lobby. Strength is a flexed arm, and a lean one: its bicep was once a ball as wide as
the arm is long.

**The Attack order carries the weapon of whoever is playing.** `ClassDef.AttackIcon` is the glyph,
set on the class asset like its portrait: the sword for the Knight, `icon_attack_bow` for the
Archer, `icon_attack_staff` for the Mage, `icon_attack_dagger` for the Rogue. Left empty it is the
sword, which is what the Warlock has. It is read in the three places the Attack order is drawn for
a particular class:

| Where | Reads it |
| --- | --- |
| The Attack button on the order bar | `BattleHUD.RefreshBattle`, into `attackOrderIcon` - the fallen keep theirs on a dark bar, and someone only watching gets the sword back |
| The Attack row of the character sheet | `LobbyUI.FillAbilities` |
| The badge on the tile being aimed at | `BattleView.OrderIcon`, the way a skill's own art already replaces the sparkle there |

How to Play keeps the sword: its cards speak for no class.

This does not break *one picture means one thing*, below. All four still mean "your basic attack"
and only say whose - but they do have to be told from each other at the 26px the order bar shows
them, so each is drawn against the sword: the sword is the one upright, parallel-sided shape, the
bow is at full draw across the tile, the staff leans with an orb in an open crook, and the dagger
lies on the diagonal with a blade that narrows the whole way from the guard. That blade springs
from the *middle* of its guard: two shapes that only meet are each half-covered along the line
they meet on, and the pair of halves drew a grey hair across the blade just above the hilt.

**One picture means one thing.** Three of them were doing two jobs, and each read as the wrong one:

| Glyph | Was | Why it moved |
| --- | --- | --- |
| **damage** - three raked cuts | the Attack button's sword | a skill's damage figure read as "its basic attack". The sword is an order; this is what any blow takes off |
| **area** - the jagged outline of a blast | nine tiles in a grid | beside *cross* or *line 4* the picture went on saying 3x3. It has to mean "covers ground" and leave which ground to the word next to it. Uneven spikes, turned off the vertical, no dot in the middle: even and upright it was a cog |
| **duration** - the hourglass | (the Hold button's glyph) | how many turns a thing lasts, beside the clock that is how long until it is ready again |
| **hold** - a raised palm | the hourglass | the hourglass went to duration, and on the one order that spends no time it had been the same picture meaning two things |

**Ten of them are also drawn inside text.** `GlyphSheet.Build` (`TilesSkirmish/Build Glyph Sheet`,
and the last step of `Regenerate Art and Audio`) reads those PNGs back into one sheet,
`Assets/Art/glyph_sheet.png`, and fills the TextMeshPro sprite asset
`Assets/Resources/Sprite Assets/Glyphs.asset`, which a text finds by the name in the tag -
`<sprite="Glyphs" name="range" tint=1>` - so no text needs one assigned. Which ten, and in what
order, is `Glossary.Icons`. See [Icons and underlined words](#icons-and-underlined-words).
Terrain and class icons are not separate assets - the inspector reuses the tile and character
sprites directly. Replace the `icon_*.png` files to restyle without touching code.

## Matchmaking

The lobby offers two ways in, both built in [LobbyUI.cs](Assets/Scripts/LobbyUI.cs) with the room
settings kept in [RoomCode.cs](Assets/Scripts/RoomCode.cs):

- **Enter the Hall** — walks numbered halls in order: `JoinOrCreateRoom("GREAT HALL 1")`, and if
  that answers *full* or *closed*, `OnJoinRoomFailed` tries `GREAT HALL 2`, up to `RoomCode.MaxHalls`.
  While the first hall has a seat this is the single shared hall it always was, and the numbers stay
  small and gap-free — a hall that empties is the first one refilled. Join-or-create is one server
  operation, so two players arriving together share one new hall rather than making one each.
- **The room code row** — one field, one button. Empty, the button is blue and reads *Create Private
  Room*, which opens a room named with a five-character code (no `I`, `O`, `0` or `1`) and
  `IsVisible = false`. Once anything is typed it turns gold and reads *Join Room*: the colour, not
  an echo of the code, is the signal that its job changed, since the code is already in the field
  beside it. `Enter` in the field does the same as the button.

The roster header in the hall names the room — *GREAT HALL 1 (3/8)* or *Private room K7QXM (3/8)*.
Hall names contain spaces and codes are letters and digits only, so a typed code can never reach a
public hall. A private room is marked by the `priv` custom room property as well as by being
invisible, because the roster needs a fact to read.

**A hall is closed while its match is fought.** The host sets `IsOpen` false at the muster and
true again at the result (`MatchController.KeepTheDoor`), so Photon answers a knock with
*GameClosed* and the walk steps on to the next hall, exactly as it does past a full one; a code
typed for a private room mid-match reads *"is in the middle of a match"*. A hall used to stay open
throughout, and whoever walked in watched somebody else's game until it ended. The catch-up a late
arrival is sent (`OnPlayerEnteredRoom`) is still there for the one who slips in as the door shuts.

**How many players a hall admits depends on who seated its bots** (`BotRoster.DoorFor`, also kept
by the host). Photon counts players and has never heard of bots, so its `MaxPlayers` is moved to
suit: eight while the hall fills its own seats, because those bots give way to whoever arrives,
and eight less the bots seated by hand otherwise, because those were put there on purpose. The
hall's own seat count is `BotRoster.Seats` and never `room.MaxPlayers`, which is now only the door.

Neither hall numbers nor codes are a namespace of their own. Photon partitions matchmaking by **two things beyond the room
name**, and mismatching either puts players in separate rooms that can share a name - which for codes
means a code read out to a friend on a different version or region says *no room is open*:

**App version.** `PhotonNetwork.ConnectUsingSettings` assigns `GameVersion` from the settings asset
(where it is blank), so setting `PhotonNetwork.GameVersion` *before* connecting is silently
discarded - PUN's own docs say to set it right after. `LobbyUI.Connect` applies it immediately after
the connect call, so every client authenticates under the same string.

That string is `LobbyUI.GameVersion`, which reads **Player Settings' version** rather than a field
typed on the Lobby object. It was an inspector field defaulting to `"1"` and was never once changed,
which is precisely the failure it existed to prevent: class stats live in `Class_*.asset` and every
client reads its own copy, so a player still running the previous build authenticated under the same
`"1"`, joined the same room, and resolved turns against different numbers. That looks like a desync
bug and is not one.

**So bumping the version in Player Settings is what separates one build's players from the next's**,
and it is the one number to change. Treat it as part of making a build, alongside tagging the commit
you built from - a balance change is a version bump, and now there is a single place to make it.

Change it **in the Inspector, not in `ProjectSettings.asset`**. The editor keeps Player Settings in
memory and does not reliably re-read that file when something else edits it, so hand-editing the
YAML while the editor is open gives you a repository that says `0.1.0` and a running editor that
still says `1.0` - and a build made from that session ships the stale one. Which is the same
mismatched-version bug this whole arrangement exists to prevent, arriving through a different door.

### Bots

**Fill empty slots with bots** is a checkbox beside the hall's roster, **ticked unless someone
unticks it** (`F` does the same, unadvertised). Ticked, the muster seats a bot in every seat no
player has taken - a hall of one starts as eight - and the roster lists those bots by name and
class like any other, **dimmed**: they are there because nobody is, and stand down for whoever
arrives. It is a room property, `fill`, read as on where the room has never set it.

Their classes are worked out, not rolled (`BotRoster.Muster`): each against the hall and the bots
already chosen, so the seats come out as an even spread, with a tie broken by the seat and the
room's name. Every client therefore lists the same bots the host will seat. They change as people
come, go or change class, which is the evening-out doing its job.

**The roster shows every seat.** One nothing will fill reads *- empty slot -*, dimmed, so the list
never ends early and leaves the reader wondering whether the hall is waiting for someone.

Unticked, **Add a Bot** and **Remove a Bot** under it seat them by hand (`+` and `-` do the
same), up to the hall's eight seats, and a lone player plus one bot is enough to start. A bot
seated by hand **keeps its seat**: nobody joining can take it. While the box is ticked the two
buttons are greyed. **Ticking or unticking empties the roster seated by hand** - ticked, every bot
in the hall is one of the hall's own, and unticking then leaves a hall with none, to be seated
from nothing. Anyone in the hall may use any of the three, as anyone may call the muster. Built by
`TilesSkirmish/Rebuild Hall Bot Buttons`.

**Where they live.** Photon has no notion of a player without a connection, so a bot is not a Photon
player. The roster is one room property, `bots` ([BotRoster.cs](Assets/Scripts/BotRoster.cs)): a
string with one class-id digit per bot. A room property rather than host-local state because the
hall shows it to everyone, a rematch musters the same bots, and a replaced host must not take its bots
with it. Adding a bot is a compare-and-set on the old string, so two clicks from two clients seat one
bot each rather than both writing the same "one more". A new bot takes whichever class the hall has
fewest of, humans included.

**Seats.** Bots and humans share `RoomCode.MaxPlayers`. Photon does not count bots, so a human can
still join a hall the bots have filled - and at the muster it is the bot who stands down: `BeginMatch`
seats players first, then only as many bots as seats remain.

**Actor numbers** start at `BotRoster.ActorBase` (1,000,000). Every unit is keyed by actor number, so
bots needed numbers of their own; Photon numbers real actors upward from 1, and `-1` already means
"nobody" (no winner, the mist that downs birds for no side), so negatives would have collided with
the sentinel. `DropDepartedPlayers` skips bots - they are never in the room to be missed.

**Who plays them.** The master, at the moment the turn resolves: `ResolveTurn` asks
[BotBrain.cs](Assets/Scripts/BotBrain.cs) for each bot's order where it would otherwise read
`submittedOrders`. Nothing about a bot travels on the wire except its unit in the ordinary payload, and
a host takeover hands the bots over with the room. It decides against the pre-turn board, never
against the orders the humans have already sent.

**A bot sees what a player in its seat would.** It keeps its own `FogOfWar`, recomputed from its eye,
its bird and its bolt's lit tile exactly as `RenderNow` does for a person, and asks `IsHiddenFrom`
like the board. Without that it would walk straight to a hiding Rogue and aim at people behind a crag
it had never looked past. What it saw and lost it remembers for four turns, and forgets early if it
looks at the spot and finds it empty.

**How it chooses.** It scores every order it could give - every tile it could walk to, every tile it
could strike, every skill aimed everywhere it can go - and gives the best, plus a little noise so two
bots are not deadlocked over one tile forever. Scores are rough hit points:

- **Offence** - expected damage to known enemies on the struck tiles (cleave flanks and blast areas
  included), times the chance they are still there, plus a bonus for a kill.
- **Danger** - what each known enemy could land on the tile next turn from where it stands, less for
  one who could not see the tile or when the bot is hidden, multiplied by a fear that grows as health
  drops. Healthy bots trade blows; hurt ones back off, hold for the heal, or vanish.
- **The mist** - certain damage, so weighed above a blow that only might land, and measured in walking
  steps to safe ground rather than as the crow flies, so a bot behind a lake goes round it.
- **The fight** - a pull to its own attack range from the enemy cheapest to finish, and credit for the
  blow a tile sets up next turn. With nobody known it heads for a wandering point inside the ring.

Every damage figure comes from the resolver's own rules - `DamageAfterCover` (which `ApplyCover` now
calls), `BlastCells`, `CellsForOrder` - so a bot can never want a shot the turn would refuse, and a
balance change reaches the bots without touching them.

The first test matches found two failures the notes above now guard against: two healthy melee bots
circling out of each other's reach because only the blow they would *take* for closing was counted,
and a Knight standing in the mist until it died rather than step past a Rogue. Watch for both when
tuning the weights; they are the constants at the top of `BotBrain` and the multipliers in `Position`.

Playtesting found two more:

- **Archers never volleyed.** Every skill was charged a small toll for spending its cooldown, which
  is right for Shield Wall and wrong for a damage skill. Volley shares the attack's range and hit for
  less, so it never beat the arrow it replaced unless it caught two people at once. A skill that deals
  damage now leans the other way: a ready one unused is a turn of its damage thrown away, while the
  attack is there every turn.
- **Rogues went passive once hidden.** Striking from hiding cost a flat penalty for giving the
  hiding up, and nerve scaled with health - and a Rogue usually vanishes because it is hurt. It spent
  every unseen turn waiting. Now a blow from hiding is a bonus (`AmbushBonus`) that lands more
  reliably (`AmbushHitChance`, since the target cannot see it coming), a hidden bot closes in whatever
  its health, and Shadowstep can be used to approach as well as to escape. "Hidden" in the danger
  term means hidden *next* turn (`HiddenNextTurn`), so a bot on its last unseen turn plans to be seen.

And then the dodge, which is two halves that only work together:

- **Knights stood still and were shot.** Moves resolve before blows, and blows land on *tiles*, so an
  enemy who can see a bot aims at the tile it is on, and any step off it is a dodge. `ThreatAt` scored
  every tile in reach alike, which made stepping aside look no safer than standing. A hurt Knight at
  the edge of a Mage's range saw a step closer as walking into the fire, so it held and was hit on
  every turn it waited: standing Knights took a blow on 48% of turns, moving ones 7%. A tile other
  than the one the bot stands on now carries only `LeadChance` of the threat, or the full blast if it
  is inside the footprint aimed at the bot's own tile (`BlastSpill`).
- **Then nobody hit anybody.** With only that half, every bot under fire stepped and every blow went
  to the tile its target had just left. Matches doubled in length and one in eleven ran past 300
  turns. `Whereabouts` is the attacking half: a foe that can see it is in the bot's reach is expected
  to move (`FlinchStay` it holds), and one still out of its own reach to step towards the bot
  (`ChaseShare`). So a Knight walking straight at an Archer gets the arrow on the tile it walks onto,
  as a person leading the shot would place it.

**Rogues vanished from the bots' minds, too.** A bot forgets someone it lost sight of when it looks
at the tile they were on and finds it empty - and a hidden unit's tile always looks empty. So the
bot watching a Rogue vanish looked at the tile, saw nobody, and forgot the Rogue the same turn it
hid. That the Rogue is hidden is known to whoever watched it vanish (the shroud and the *melts into
shadow* line reach anyone who could see the tile it left), so a bot that had it in sight the turn
before may know it (`Sighting.SawVanish`); *where* is not. A bot that had already lost sight of it
knows only that it is gone, like a person would. A hidden foe is now
kept, not forgotten by looking, and spread evenly over every tile it could have reached since it was
last seen (`HidingReach`: the vanish step, plus its longest stride for each other turn), less the
tiles the bot can see someone else standing on, with the mist weighed at a fifth
(`MistHiding`) because it would be paying to stand there. Every blow a bot considers reads that
spread through `Whereabouts`, and the Mage's Bolt is weighed on each tile of it. In the open it is a
thin guess and rarely worth a blind swing; in the last rings it is a handful of tiles, worth a
blind swing - and once the ring is one tile, a Rogue hiding safely can only be on it.

**Endgames used to stall.** With the final ring at radius 1 it never closed any further, and waiting
heals, so two dodgers inside it could outlast the mist: about 2% of 4-player bot matches passed 300
turns, nearly all of them two melee fighters or two Mages dancing. That was a rule gap rather than a
bot bug, and the fix was the rule - the ring now ends on one tile, which two units cannot share, so
someone is always standing in the mist and its damage grows every six turns. Not yet re-measured.

**And then the one tile became a siege.** A Knight on 2 HP held the last safe tile; the Knight and
Rogue beside it, both near full health, walked at that tile for three turns and died in the mist
without swinging once. Two faults, both about a step that cannot land:

- A move was scored as if it had arrived, less a flat 3 for somebody standing there. But a step
  onto a tile whose occupant stays is simply refused (see [The loop](#the-loop)), so
  the bot was pricing "stand in the mist again" as "be safe". `Landing` now scores a step as the
  chance it lands times the tile, plus the chance it is turned back times where the bot already
  stands. `Refused` is that chance: an occupant in sight who is expected to hold, or a tile another
  bot has already claimed with equal or greater Strength - which is also what keeps two equal bots
  from deadlocking over it, so the flat 3 for a claimed tile went too. `Cornered` asks the same.
- `Whereabouts` expected a threatened foe to step aside, and counted stepping into the mist as a way
  to do it. A foe on safe ground no longer dodges into the mist, and one with nowhere else to go
  holds. That made the 2 HP Knight a near-certain kill instead of a likely miss.

Priced honestly, walking at the tile is worth nothing while it is held, the blow that clears it is
worth a kill, and the tile is free the turn after.

**Hurt bots held still to be shot.** A bot at or under 40% health, on a tile an enemy could hit,
chose Hold about one time in twenty, and those holds ended in death 27% of the time in 4-player
matches (39% in 1v1), with another 21-30% taking a hit and so never getting the heal. Tracing
the decisions showed that the bot nearly always *knew of no enemy at all*. With nobody in sight,
holding to heal is the right call. Three causes, three fixes:

- **One-way sight**, now fixed in the rules - see *Sight is mutual* above.
- **Blows from nobody.** An Archer's arrow (range 5) outreaches a Knight's eye (4), and anyone can
  fire blind into the woods at a remembered tile. A person struck like that still reads "*shoots you
  for 8*", because the victim is always a witness to the log line. The host now keeps
  `MatchController.BlowsTaken`, the blow damage (not mist) each unit took on the turn just resolved,
  which it already knew and used to throw away. A bot that took some from nobody in sight who could
  reach it treats its own tile as aimed at (`unseenBlow` in `ThreatAt`: all of it on the tile, a
  `LeadChance` share on any other).
- **Cornered.** When every way of ending the turn - holding, guarding, stepping, a relocating skill -
  still leaves enough coming to kill it (`Cornered`, with the mist counted), the heal is worth
  nothing, its blows count double (`CorneredStrike`), and it presses in whatever its health. It has
  nothing left to protect, so it spends its last order on the blow that might win or draw the match.
  Shield Wall is one of the ways out, so a Knight that can survive by guarding guards.

After all three, hurt bots under fire hold half as often, and a hold ends in death 8% of the time
(11% in 1v1). Most of the holds that remain end untouched: the mist on every side and nothing in
reach, where standing still is right.

**And then the new rules** (version 0.5.0), each learned from what a player in the seat knows:

- **Relics.** Its tile and turn are public, so a bot maps the walk to it (`MapRelic`) and values
  ending the turn on it at what it would actually gain (`RelicWorth`: the health, the cooldowns,
  and keeping both from someone else) less the heat of standing on an announced square. While it
  is still rising, every tile from which the bot can still arrive on time is worth the same, so it
  stays in reach rather than walking straight at it. An enemy in sight a step from a ripening relic
  is expected onto it (`RelicLure`), and a blow at the tile with nobody in sight is weighed at the
  chance an unaccounted fighter is there (`RelicGuess`) - nothing, if the bot can see the tile and
  every tile beside it.
- **Fire.** A bot avoids ground it can see burning, and expects an enemy not to dodge into it -
  which is the fire doing its job (`CouldStepTo`).
- **A foe that is coming.** A foe that cannot reach the bot from where it stands was expected to
  hold its ground as often as one under threat (`FlinchStay`), so an Archer shot at the tile a
  Knight was on every turn of his walk in, and missed every one. It is now expected to keep
  coming (`ClosingStay`), and the shot goes where it is going.
- **Ground the mist will reach.** Safety was measured as the crow flies, so a spit of land in the
  Fens three tiles from the centre read as three tiles of margin, and an Archer died at the end
  of one on full health. `MapHeart` counts the walk to the centre, and `Position` charges for
  ground further off on foot than the ring is wide.
- **Riposte.** A blow at a Knight whose guard is ready is docked a guess at being turned back
  (`RiposteRisk`), and a Knight with a blade at his elbow braces a turn sooner (`RiposteHope`).

## Balance

**Measured, not argued.** [MatchSim.cs](Assets/Editor/MatchSim.cs) plays bot matches headless - no
room, no clock, no screen - and counts what came out. Every turn goes through
`MatchController.RunTurn`, the call a live match resolves through, with the **Match** object's knobs
copied out of the Game scene, so what it measures is the game and not a copy of it. `ResolveTurn`
was split for this: it now claims the deadline, calls `RunTurn`, and broadcasts.

```
MatchSim.FreeForAll(1000, 1, false)   one of each class; shares, length, where matches end, relics
MatchSim.Duels(150, 1, false)         every pairing of two classes
MatchSim.Fields(3000, true)           what the map recipes grow, and that nothing is cut off
```

A thousand free-for-alls take about ten seconds; **TilesSkirmish > Measure Balance** runs the first
two. Bots are not people - they do not bluff and never get bored - so this compares two versions
of a rule under one consistent kind of play. It does not rank the classes.

Free-for-alls, one of each of the four, two thousand matches a side:

| | 0.4.0 | This build (0.5.1) |
| --- | --- | --- |
| Knight wins | 27.4% | 31.2% |
| Archer wins | 29.9% | 21.1% |
| Mage wins | 14.5% | 23.4% |
| Rogue wins | 14.8% | 14.5% |
| Nobody left standing | 13.5% | 9.9% |
| Match length, turns | 25.1 | 25.4 |
| First fall, turn | about 12 | 13.4 |
| Ended before the last three rings | 15% | 16% |

**0.5.1 is 0.5.0 with shorter ponds in the Fens** - a different map from the same seed, which is
why it is a different version: two builds in one hall would be standing on different ground.

**What this build has over 0.4.0 is relics, the five battlefields, burning ground and Riposte, and
two fixes to the bots. Every class number is 0.4.0's.** The fire is what moved the Mage; nothing
here moved the Rogue, who lands 14 damage a match, or the Knight's 11. One match in ten still
ends with nobody standing, and five in six are settled in the last three rings - which is what
the rules listed under [Tried and taken out](#tried-and-taken-out) were for, and is open again.

By battlefield, the same two thousand:

| Field | Knight | Archer | Mage | Rogue |
| --- | --- | --- | --- | --- |
| The Marches | 30.1% | 23.7% | 20.5% | 13.6% |
| The Deepwood | 36.7% | 18.1% | 18.8% | 11.4% |
| The Fens | 28.1% | 22.4% | 25.7% | 18.0% |
| The Broken Keep | 33.2% | 22.5% | 25.1% | 9.7% |
| The Crags | 27.8% | 19.2% | 26.8% | 19.2% |

**Shortening the Fens' ponds moved no class.** On the same two thousand seeds its row was 26.9%,
21.4%, 26.0%, 17.3% before and is the one above after; a match there runs half a turn longer (23.3
to 23.8) and fewer end with nobody standing. The other four rows are the same matches to the
decimal, as they should be - a recipe is only read on its own field. See
[Battlefields](#battlefields) for what the change was for, which was the walking and not the wins.

With the Warlock as a fifth: Knight 27.0%, Mage 19.7%, Archer 16.8%, Rogue 12.9%, Warlock 12.2%
(measured before the Fens changed, and not again).

The duels - the row's share of matches with a winner:

| | Knight | Archer | Mage | Rogue | Warlock |
| --- | --- | --- | --- | --- | --- |
| Knight | - | 68% | 23% | 75% | 84% |
| Archer | 32% | - | 47% | 18% | 46% |
| Mage | 77% | 53% | - | 56% | 63% |
| Rogue | 25% | 82% | 44% | - | 78% |
| Warlock | 16% | 54% | 37% | 22% | - |

That table is from after the Fens changed. Before it the Knight's row read 66, 25, 74, 88, and the
largest move anywhere is four points (Archer against Mage, 51 to 47; Mage against Rogue, 60 to 56).
About thirty of a pairing's 150 matches are fought in the Fens, so four points is six of those
going the other way on a different map - not a finding about either class.

The two bot fixes are worth two or three points a class: with both switched off the same matches
come out Knight 33.0%, Mage 20.4%, Archer 19.9%, Rogue 16.8%. See [Bots](#bots) for what they are.

**Wayward Bolt's light going from the struck tile to the 3×3 round it moved nothing a bot can
show.** A thousand free-for-alls either side: Mage 22.4% to 22.3%, Knight 30.0% to 30.3%, Archer
20.2% to 20.5%, Rogue 15.4% unchanged, and no duel pairing by more than half a point. A bot spends
the bolt on damage and barely reads the glimpse; a person hunting a hidden Rogue will, so this one
wants a playtest rather than a table.

### Tried and taken out

Six rules were built for this version, measured, played, and removed again. They are in the
branch's history (`0c5e11f` and `8568ccf`) with their bot logic, their effects and their guide
text, and this is what each did - so the next attempt starts from what is known rather than from
nothing.

| Rule | What it was | What it did in bot matches | Why it went |
| --- | --- | --- | --- |
| Pressing the attack | A melee blow that found its tile empty carried the striker onto it | Knight's damage 11.5 to 22.8 a match; matches ending before the last three rings 12% to 34% | It moved a fighter who had only been told to strike: a careful swing from ground you meant to keep was gone |
| Second wind | Five health back for a kill, every class | - | Hard to see coming, and tied to no class in particular |
| Parting blow | A foe who walked out from under a melee blow was still caught, for half | Alone: Rogue 15% to 30% of wins, first fall from turn 12 to turn 10 | Back to the drawing board |
| Charge | Knight skill: run two tiles down a line, attack the one tile ahead | Alone: Knight's damage 8 to 16 a match. With the parting blow: the four within 23.7% - 26.4%, and bot Archers losing 87 duels in 100 to Knights | Back to the drawing board |
| Ambush | A blow out of Shadowstep's hiding landed for +50% | 0.6 - 1.0 a match | To be rethought |
| Last breath | When the last blows would fell everyone, the least hurt survived on 1 | Matches with nobody left standing 13.5% to 0.5% | Removed with the rest |

Two things were learned that outlast the rules. **An order to strike should not move the striker** -
the objection to pressing was not its numbers. And **a rule that applies to everyone and is
written on no character sheet reads as arbitrary** - second wind did what it was for and was
still the first thing to go.

**To find out why rather than how often:**

```
MatchSim.Trace(8, new[] { UnitClass.Knight, UnitClass.Archer }, 40)      one match, turn by turn, fog lifted
MatchSim.Trace(8, new[] { UnitClass.Knight, UnitClass.Archer }, 40, 22)  and every order the bots weighed on turn 22
MatchSim.Tweak = m => m.relicEveryTurns = 0;                             a knob, for the runs that follow
```

A table says that bots lose a pairing; a trace says what the bot thought it was choosing between
when it did the thing that lost it (`BotBrain.Ledger`), which is nearly always something a person
would not do and is worth knowing before a number is moved to answer it. Two of the bots' own
mistakes were found this way while a pairing was being chased - an Archer dying in the mist on
full health at the end of a spit of land in the Fens, and another shooting at the tile a Knight
had just left on every turn of his walk in. Both were the bot and neither was the class - see
[Bots](#bots). `Tweak` is what makes *the same rules with and without* one call a side rather than
an edit to the scene and back; it is static, so set it to null again.

**To look at a change rather than measure it**, `TilesSkirmish > Play Offline Against Bots` (from
the Lobby scene, in play mode) starts a real match on Photon's offline mode with three bots - no
second client, no App Id, no network. `MatchSim.Shot("name")` photographs the Game view to
`Temp/Shots`, and `MatchController.Instance.SimSeeAll = true` lifts that screen's fog so a playback
can be watched whole. `MatchSim.Film("name", 0.3f, 0.5f, 0.7f)` photographs the *next playback* at
those moments of its clock: a call from outside the editor takes longer to arrive than a playback
takes to run, so anything that only exists for a third of a second - which is every effect on the
board - could otherwise only be caught by luck. For a moment that has to be *held* rather than
caught - an aim, a pop-up - raise `planningSeconds` to minutes before the muster, put the cursor
where it is wanted with `SimAim(order, cell)`, and let the turn go with `SimEndPlanning()` when
the photograph is taken. An order that is *given* (`SimOrder`) no longer needs letting go: yours is
the only order a room of bots waits for, so the turn is [called early](#when-every-order-is-in) and
resolves a second later - raise `allInSeconds` as well to hold that second open. A change of text
or layout has to be looked at this way: the How to Play
pages do not shrink their text, and two of them ran on under the page buttons before anyone opened
them.

## Match summary

The result screen carries a plain-text account of the match in its **bottom-left corner**, and
`MatchController` logs the same string - the player log on a desktop build, the browser console on
WebGL:

```
TilesSkirmish 0.5.0 - the Fens - 4 players, 23 turns (~2m21s)
  Jake (Rogue) held the field
  Sam (Knight) fell on turn 18
  Ali (Archer) fell on turn 11
  Kim (Mage) left on turn 7
```

It exists because a playtest that is only remembered is a playtest that produces adjectives. This
answers the three things that are actually countable - how long a match ran, which class took it,
and whether anyone left before the end. The fourth question, whether five seconds is the right turn
length, is not a number and no summary is going to produce it.

Length is given in **turns** first because that is exact and identical on every client; the time
beside it is nominal, turns times the turn length plus the opening grace, rather than a wall clock - so a match that stalled
on a frozen host still reports the length it was played at rather than the length it took.

Two details. The logged copy carries **no `Ink` markup**, unlike everything else the HUD prints,
because `<color=#8FD694>` pasted into Discord is worse than useless. The copy on the result screen is
the same text with the names painted as the battle log paints them (`MatchSummary(true)`,
`NameOnScreen`) - each in its ring colour, yours in gold - and so is the winner's name above it, so
the colour you watched all match still says who is who at the end. And "fell on turn 11" and "left on turn
11" are tracked separately (`fellOnTurn`, `leftOnTurn`) even though they are the same row to the
simulation, because *did anyone quit* is one of the questions being asked. Both are filled from
state every client already has - deaths from the alive-to-dead edge in the turn payload, departures
from `OnPlayerLeftRoom` - so the summary added nothing to the wire.

A WebGL build cannot put it on the clipboard without a user gesture and the sandbox will not let the
page hand over a file, so being legible enough to screenshot is the whole of the design.

It sits in the corner rather than under the result because it started out inside the result text,
which put four lines of turn counts directly beneath the word *"Victory."* — the two things on that
screen with the least in common, competing for the same centre. One is the answer to the match and
wants to land on its own; the other is a record to be read at leisure. The `ResultCard` and both
buttons are centred, so the entire left edge of that screen was empty anyway. Built by
`TilesSkirmish/Rebuild Result Summary`.

Rows are in the order people **lasted**: the winner, anyone still standing, then everyone else by
the turn they fell or left, latest first (`StandingOrder`). They used to be in seat order, which is
the order people happened to join the hall and put the winner wherever they had sat down.

### Damage and kills

The **bottom-right corner** holds the viewer's own damage dealt, damage taken and kills
(`YourTallies`), and nothing for a spectator, since a row of zeros would say they fought and did
nothing. The log gets the table for every seat, in the record's order (`MatchTallies`), because it is
what a playtest pastes, and balance is read across the room rather than from one seat:

```
                       Dealt  Taken  Kills  Relics
  Bot Brenna              39      0      0       1
  Bot Cedric              44     29      1       0
```

Relics lifted ride with the other three (`TalliesStride` is four now), and the result screen's
corner gains the line.

These, unlike the rest of the summary, are **not** derivable on every client: only the host knows
who landed which blow. `Strike` records it per attacker and victim for the turn (`blowsBy`), and
`Tally` folds that into three running totals on each `UnitState`, which travel **whole** in every
turn payload (and in the resync a late joiner gets) rather than as the turn's increment. So a host
that takes the room over mid-match carries on from the last numbers everyone received instead of
from zero.

- **Damage** is as landed, after cover and guard, and uncapped by the health that was left, which
  is the figure the pop-ups show. Taken includes the mist. Waiting heals, so a unit can take more
  than its maximum over a match.
- **A kill** belongs to whoever landed the most on the fallen that turn. Blows are simultaneous, so
  "the last hit" means nothing, and crediting everyone who touched them would count one death
  several times. Ties go to the lower seat. A death the mist alone caused is nobody's kill.

The opening broadcast sends these, and the hiding marks, as empty arrays. At the muster `Units` is
still the previous match's roster, so packing it handed the last match's hiding timers to whoever
now sat in each seat.

**Region.** With `FixedRegion` blank each client pings and picks its own lowest-latency region, and
rooms do not span regions - two players in different parts of the world both "enter the hall" and
never see each other, and a room code from one region finds nothing in another. `LobbyUI.fixedRegion` pins everyone to one cluster (default `asia`). It is an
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
| Android | `Application.Quit()`, from the phone's back button - it arrives as `Esc`, which the lobby quits on |

So `AppExit.Supported` is false on WebGL and `LobbyUI` hides the button and drops `[Esc] quit`
from the hint line — worth remembering if this is ever published to Unity Play, where the browser
tab *is* the exit. A phone hides the button too, through `AppExit.Offered`: quitting works there,
but the back button already does it, and a Quit button is not something phone apps carry. The two
are kept apart because hiding the button must not also stop the back button quitting - `LobbyUI.Quit`
asks `Supported`, the button asks `Offered`.

The connection is not torn down by hand first. Photon's own `ConnectionHandler.OnApplicationQuit`
disconnects, and the editor raises that callback too when play mode ends, so quitting by hand
would only risk racing the disconnect it was trying to send.

`Esc` is tested before `LobbyUI.Update`'s `busy` guard: an exit that stops working while the game
is stuck connecting is exactly the exit you need.

## Typography

Two faces, both SIL Open Font License, in `Assets/Fonts`. **Cinzel** carries titles, buttons, class
names and panel headers; **Alegreya** takes everything else. One face cannot do both jobs - a heavy
medieval display face at the 15px the tile inspector uses is unreadable.

Point sizes did not survive the change one-to-one. Alegreya's x-height is 46.7% of its em against
the outgoing LiberationSans' 52.3%, so body text is set 1.12x larger to hold the same optical size;
Cinzel's cap height is 70.0% against 68.6%, near enough 1:1. Alegreya also sets on 136% line height
against 115%, so body labels carry `lineSpacing -10` or every wrapped block would have grown by a
third on top of the size bump.

Both font assets use a **dynamic** atlas. A player nickname can contain any character, and a static
atlas silently drops whatever it was not told about up front; LiberationSans is the fallback for the
same reason.

Button captions auto-size within a floor rather than wrap. Cinzel is wider than the Arial it
replaced and the order bar was sized to the old metrics - "Attack  [2]" broke onto a second line.
Body copy is deliberately excluded: it is meant to wrap, and letting it pick its own size would put
the same information at three sizes in one panel.

A caption's ceiling is the size it was first fitted at, and rerunning the fit keeps it. Once a
label auto-sizes, its font size reads back as whatever it last shrank to, so a fit that re-read it
capped every caption that had ever shrunk at the size it shrank to - the room button went from 21
to 17.5 in one run, and lower again whenever it next shrank. To resize a
fitted caption, change its max: the font size field no longer drives it. The fit reaches buttons
on inactive panels too, so whether a caption is fitted does not depend on which panels were open
in the editor.

## Interface chrome

Every panel is built from one 9-sliced frame pair generated by the setup script - `ui_frame_fill`
(the plate) and `ui_frame_edge` (its rim) - kept as two sprites so fill and rim tint independently.
Slicing keeps the corners crisp at any panel size. `ui_frame_header` is the title strip, cut to sit
against the inside of the rim.

The frame is a **cut-corner plate with a single rim**: corners clipped at 45 degrees, one 2px rule
round the edge, a lit top over a darkened foot, and nothing else. The numbers that matter:

| | |
| --- | --- |
| Plate | stops 2px inside its rect |
| Rim | the next 2px - so content is clear of the frame **4px in from the rect**, on every side |
| Corner cut | 7px, which takes only the corner triangle |
| 9-slice border | 12px, so anything 24px or taller draws its corners unsquashed |

It replaced a frame that read as riveted plate - an outer stroke, a second rule set in from it and a
stud in each corner - and was thrown out for what that cost. The decoration reached 16px in from
every edge, which on a 34px button left 15px of clear height for a caption that wanted 21: every
label and icon in the game sat on the trim. Its corner blocks were 29px, more than half the height
of any button, so Unity squashed them to fit and no two buttons had the same corners. The rule the
replacement is built on: **what is inside a frame's rect belongs to its content.** Ornament, if a
frame ever gets any, hangs outside the rect.

A cut rather than a radius because a cut costs nothing: a caption or an icon never reaches the
corner triangle, where a round corner with the same presence needs a radius that eats into the row
beside it.

Three constraints shape how the sprites are drawn:

- They are **white and tinted per panel**, so no colour can be baked in. The bevel is scaled RGB
  rather than a colour, which survives any tint. The rim takes the same light as the plate, harder -
  one flat rule reads as a wireframe drawn round the panel, a bright top over a dark foot as its edge.
- They are **9-sliced**, so Unity stretches the middle rows. A gradient across the whole sprite would
  be smeared into a streak. `BevelBands` confines the shading to the top and bottom border bands and
  eases each into the flat middle value.
- The rim is **one distance field**, not a smaller plate laid over a bigger one: a scaled-down twin
  is thinner along the cuts than along the sides. The title strip's cut is derived from the same
  numbers, so it follows the inside of the rim rather than being typed to match it.

The plate's 2px margin is about where the old frame's edge fell on a button, so nothing laid out
against the old frames moved: the sprites were repainted in place and neither scene changed.

### Backdrops

`Assets/Art/Backgrounds` holds the painted menu art, imported at BC7 by `ImportBackgrounds`. Each
backdrop is followed by `ui_scrim`, a vignette that darkens everything and darkens the corners harder
than the middle.

The scrim is the point, not decoration. The backdrops are painterly and the interface on top of them
is flat vector; pushing the painting back until it reads as *atmosphere* rather than as artwork
competing for attention is what lets two styles share a screen. An earlier pass that skipped that
step put three illustration styles in one scene and was rightly thrown out.

Note that `hall.png` is 888x500 and already blocky at 1:1 - it will look blocky on screen whatever
the import settings say. Only a better source fixes that.

A backdrop **covers the screen at its own proportions** and crops what overhangs (an
`AspectRatioFitter` in envelope mode, set by `Build Backdrops`). It used to stretch to the screen,
which on a 16:9 monitor was close enough to go unnoticed - `menu.png` is 16:10 and was 11% too wide -
and on a phone held upright squashed the art to under a quarter of its width.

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

### Layout as code

The scenes were generated once and that generator is gone, so for a long while every layout change
was hand-dragged into 5,000 lines of YAML. [UiBuilder.cs](Assets/Editor/UiBuilder.cs) puts the parts
that matter back under version control as intent rather than coordinates, behind menu items:

| Menu item | Does |
| --- | --- |
| `Rebuild Lobby Layout` | The two-column lobby and the character sheet |
| `Rebuild Order Bar` | The three order buttons |
| `Rebuild Menu Buttons` | Captions and colours of the lobby and hall buttons |
| `Rebuild Unit Panel` | The in-battle unit panel, its row of skill tiles, and the tile inspector's stat row |
| `Build Backdrops` | Backdrop + scrim behind the Great Hall |
| `Convert UI to TextMeshPro` | One-shot migration; a no-op once there is no legacy `Text` left |
| `Rewire UI References` | Reconnects `LobbyUI` / `BattleHUD` fields by path |
| `Fit Button Labels` | Re-applies the auto-size floor to button captions |
| `Rebuild Portrait Layout` | Records the portrait arrangement into the canvas's `LayoutVariants` - see [The portrait layout](#the-portrait-layout) |

Every routine is idempotent find-or-create: it looks each child up by name, creates it only if
absent, then sets its properties. Re-running is always safe and anything the script does not know
about is left alone.

One rule worth knowing before editing it: `Place` derives **pivot from anchor** on any axis that is
not stretched, so every x and y in the layout reads as "distance from that edge". The first build
left pivots at centre and a 480px row anchored 58px inside the panel hung 182px out past its edge.

### The character sheet

The lobby's right-hand column shows the class name, blurb, three stats (health, strength, sight)
and up to four ability rows, in this order:

1. the basic attack, from `AttackDamage` and `AttackRange`
2. one row per filled skill slot, from that `SkillDef`
3. the passive, if the class has one
4. anything in `ClassDef.ExtraAbilities`

Everything except the last is **generated** from what the simulation actually reads, so it cannot
drift from what the game does. That includes the passive: its name and description come from the
`PassiveKind` enum and the class's own numbers, not from text typed onto the asset. A passive is a
real rule, and one that says something other than what it does is worse than no passive at all. It
is the same rule the tile inspector's trait list follows.

A skill row reads in two parts. First **its figures**, from `SkillDef.Summary()`: icons rather
than words, always *damage · reach · area · cooldown* in that order, with damage in red, reach and
area in blue and the cooldown in amber. A readout the skill does not have is left out, not shown as
a dash. Then, on the next line, `SkillDef.Details()`: a generated clause for kinds whose range is a
distance travelled, the authored `Text`, then each rule the skill carries, as a sentence with the
rule's name underlined in it - *Leaves the ground <u>burning</u> for 2 turns*, *<u>Ignores
cover</u>*, *<u>Knocks them back</u> 1 tile*. The in-battle skill inspector shows
the same two pieces, so the lobby and the battle cannot quote two sets of numbers or describe one
skill in two shapes. **Skill `Text` must not repeat a number, or a shape**: Volley's prose still
said "range 5" after its range dropped to 4, which is exactly why the numbers moved into generated
text. The prose says what the figures cannot - and **every skill has a sentence of it**. A pass
that cut it to icons and bare rule names (*"Burns 2 turns. Ignores cover."*) was tried and went too
far: the figures say how much and how far, and nothing was left saying what the thing is.

### Icons and underlined words

Every figure in a description is an icon and a value, and every rule with a name is the name,
underlined. Both are TextMeshPro links, written by [Glossary.cs](Assets/Scripts/Glossary.cs), and
[GlossaryTip.cs](Assets/Scripts/GlossaryTip.cs) answers them in the lobby: rest the pointer on one,
or press and hold it, and a pop-up gives its name and the sentence it stands for.

- **An icon** names itself (*Range - How many tiles away it can be aimed*). One picture can mean
  two things - the eye is a fighter's sight on their sheet, ground revealed on a skill, and
  see-through on a tile - so the link carries the meaning, not the picture.
- **A named rule** (`Glossary.Term`) keeps the sentence the description used to spell out, quoting
  the skill's own numbers, so it is derived like everything else on the sheet. What casting a skill
  gives its caster is said in the skill's own sentence, as a thing gained: *"Halve all damage taken
  this turn and gain Riposte."*, *"Step out of sight, or vanish on the spot, and gain Invisibility
  for ⌛3."* (`SkillDef.Details`; a sentence that already turns on a comma takes one before the
  *and*).
- **How long a thing lasts is the hourglass and a number** (`Glossary.Duration`), wherever it is
  said: *"Leaves the ground burning for ⌛2."*, the hiding above, the turns a burning tile has left
  in the battle inspector. The clock stays the cooldown.
- **A shape that is not a plain square** is named and underlined beside the area icon - *cross*,
  *radius 2*, *line 4*, and the Knight's *sweep* - and its pop-up **draws it** as a little board,
  lit where it strikes, with the caster's tile marked where it is measured from them and the tile
  the order is given on in white (`Glossary.AimedAt`; the words for it in the sentence above are
  white too). What is lit is `Glossary.Covers`, which measures as `BattleMap.Distance` does. A
  blast's 3x3 is just said.
- **The sweep's pop-up draws two boards** (`Glossary.Pictures`): swung straight ahead and swung at
  a corner. Aimed straight the three tiles are a wall and aimed at a corner they wrap it, and one
  picture of the first left the second to be found out on the board. Both sit in the same frame -
  the eight tiles round the fighter, who is in the middle - so they can be told apart at a glance.
- **A reach of one is *Melee***, for a skill and for the basic attack alike.
- **Sight a skill hands out is "vision", and the skill "grants" it.** The eye beside a skill's
  radius answers *Grants vision - Ground it shows you, through fog* (`Glossary.Watch`; it was
  titled *Lights*), and the two skills that do it say it the same way in their own sentences:
  Scouting Bird *"Grants vision around where it lands, through woods and crags, until it is struck
  down."*, Wayward Bolt *"Strikes any tile, seen or not, and grants vision around it for ⌛2."*
  One *watched* and the other *lit*, which were two words for one thing and neither of them the
  word a player would use for it.

The pop-up is a copy of the stat tip, made at runtime, so the two look alike. The screen hands it
the texts to watch each frame - the sheet's rows, or the guide's cards while the guide is up,
because the sheet is still there underneath it. A finger asks by pressing: the tip rises at once,
stays after the finger lifts, and goes when the next touch lands elsewhere or drags the page.
**The battle inspector has no pop-ups** - see [It doubles as the skill
inspector](#it-doubles-as-the-skill-inspector).

`ExtraAbilities` is the one authored list, and it is presentation only - nothing in it is read
while a turn resolves. It exists so a class idea can be written down and looked at before anything
implements it. Rows a class does not fill are switched off, so two abilities read as two rather
than as two and a pair of blanks.

**The sheet's body scrolls inside its frame**, under the header (`SheetPanel/SheetScroll`). It is
meant to grow, and a frame that stays where the layout put it is what lets it: on a wide screen the
body is exactly as tall as its viewport today, so nothing moves until there is more to show; on a
tall one it scrolls whenever the class has more than the frame holds. Every part of the sheet lives
in the body except the stat tip, which stays on the panel so the scroll's edge cannot clip it, and
which answers only stats that are scrolled into view. Picking a class starts its sheet at the top.

Two things are deliberately absent from the panel. The attack row does **not** report move range:
every class steps one tile, so the line said the same thing four times, and move range is not part
of an attack in any case. And **damage is not a stat row** — it belongs to the basic attack, which
reports it in its own row; listing it beside health and sight made the attack read as an attribute.

Hovering a stat explains it. Health and Sight nearly explain themselves, but Strength is a word
nobody has met in a game before and a bare number beside it is worth nothing. The alternative was
three labels long enough to explain themselves, which wrecks the row. The popup follows the stat
rather than the pointer — a box that moves while you are trying to read it is worse than one that
sits still.

### The unit panel in battle

Not the same panel, and deliberately shorter: class, name, **health, strength and attack damage,
sight**, then a row of skill art with the turns left painted over anything still recharging.

Attack range and move range are not here, for the reasons above - the board draws both the moment
you pick the order. The attack's damage was taken off for a while, on the grounds that it never
moves during a match, and came back: *how hard do I hit* is the question a trade is weighed with,
and the lobby that said it is a screen you have left. It shares Strength's row rather than taking
one of its own, because a fourth row would have cost the tile inspector 30 of the 86px it grows
into (see [Layout budget](#layout-budget)). Strength took the slot because it is said nowhere else in battle and it
settles every tile two people step into at once, which is a thing you decide moves on. The skill row used
to be one picture beside a stack of *"Shadowstep — ready in 2"* lines, which spent the panel's whole
width restating what a number on the icon says. Hovering a tile is what gets you the words, in the
[tile inspector](#it-doubles-as-the-skill-inspector) below.

Once your fighter has fallen, or you joined after the muster and are only watching, the panel says
so in place of the health figure and the **stat icons go with the numbers**. For a while only the
numbers were blanked: four glyphs went on labelling nothing, and because *"You fight again next
round"* wraps onto the Strength row, the attack sword was drawn straight across it. The icons are
serialized fields on `BattleHUD` like the values beside them, wired by `Rewire UI References`, so
hiding them is not a lookup by name that a rename could silently break.

The tiles sit **beside** the three stats rather than under them. Three short numbers left a
panel width of nothing to their right, and the 88px that buys goes to the inspector below, which
is the panel that actually runs out of room - it carries a whole skill description when you rest
on one of these tiles.

Each tile carries its key in the bottom-right corner and its cooldown **across the middle of the
art**, under a scrim. The number used to be a chip in the same corner the key is in now, which is
where you put something a player is allowed to miss - and the turns left on a skill is the one
thing about a recharging one you have to read. The tile is also the button: clicking it casts,
because the order bar no longer has anything to click.

**A skill tile wears the order buttons' frame** - the same cut-corner plate and the same rim as
Move, Attack and Hold, in a purple of their weight (`UiBuilder.SkillPlate`; purple is the colour a
skill's aim is washed in on the board). It is the same thing they are, an order given by pressing
it, and as bare art beside the stat icons it read as a picture of itself: the two orders a class is
chosen for were the only ones that did not look pressable.

- The art is a child of the tile now (`Art`), six units in from its edge. Four clears a frame's
  straight sides, but the plate's corners are cut and a square picture four in puts its own
  corners out through the cuts.
- The rim is the tile's last child, over the cooldown's scrim, so a cooling skill is a dimmed
  picture in a frame that is still a frame.
- 56 square on a 60 pitch from 176 is as large as two go: the stat values end at 168, and the
  second tile ends at 292 of a panel 300 wide whose own frame wants the last four.
- On a phone the tiles are already in the bar beside those buttons, and are now framed like them.

**A passive gets a tile too**, after the class's skills - the Knight's Sword Cleave sits beside
Shield Wall. It shows the class's `PassiveIcon` with a strip reading **PASSIVE** along its foot
where a skill tile carries its key, and it is neither a button nor a raycast target: there is
nothing to cast, and a tile that lit up under the pointer like its neighbours would promise that
there was. `BattleHUD.ShowPassiveTile` slides it up against the last skill the class actually has,
so a one-skill class shows two tiles side by side rather than a skill, a gap and the passive.
**It has no frame, and is a size down from the skills** (48 against 56, centred on their row): a
frame is what says "press me" in this panel, and this is the one tile there is nothing to press on.

**With both skill slots filled, the passive sits beside the class's name instead.** A third tile
in the row hangs 36 units out over the panel's right edge. No class fills both slots and has a
passive today - the Knight did for a draft, which is how it was found and why it has been looked
at on screen. A wider panel was the first thought and does not fit: on a
16:10 screen this one already stops five units short of the board. The right-hand end of the name
row is empty, and the passive reads there as what it is - a thing the class has, rather than a
third thing to cast. The phone's bar has a sixth slot for it and is left alone; **that slot has
not been looked at on a device with a class that fills it.**

Resting the pointer on it hands the inspector a **PASSIVE** view - name, *always on*, and
`ClassDef.PassiveText()`, the same words the lobby's sheet uses. Both screens read that one method
(it moved out of `LobbyUI` for this), so the rule cannot be described two ways. Like the skill
descriptions it is found by the pointer's position rather than by a hover event, which is what lets a
finger read it: a tap leaves the pointer resting on the tile until the next one. On a phone the
tiles drop their key chips, since there is no E to press.

### Layout budget

The left column is derived, not eyeballed: 720 reference height, minus the 68px top bar, 10px timer
rail, an 8px gap under it and the 104px order bar, leaves 530px. That carries the 204px unit panel,
a 12px gap and the tile inspector, which starts at 228px and grows downward into the 86px still
under it; the log matches the same span on the right.

That budget only holds if the canvas really is 720 tall, so the Game canvas scaler **matches
height**, not the halfway blend it had. At 0.5 a browser window wider than 16:9 got a shorter
canvas, and the columns — placed from the screen's centre with their tops exactly on the timer rail
— rose over the countdown. The HUD is two vertical stacks with the board between, so height is the
axis that runs out; a wider window now spends its extra on width, which is also how the fixed
orthographic camera behaves. `Rebuild Unit Panel` sets the scaler and the gap. The unit panel was 292px until its skill tiles came up
beside its stats, and every one of those 88px went to the inspector, which had 6px of slack
before and now has room for the longest skill description a class can hold. The board is 15 world units tall, so the
game camera runs at orthographic size 10.2 centred at y -0.37 to sit inside that column without the
top row slipping under the timer rail.

## The portrait layout

A phone held upright gets a second arrangement of the same screens. **Which one a screen gets is
decided by its shape and nothing else** - `LayoutVariants.IsPortrait`, taller than wide - so a
desktop window is landscape, a phone browser is portrait, and dragging a window narrow switches it
live. Wording is a separate question: keys on buttons and the aiming hint follow whether the device
is a phone (`BattleHUD.TouchFirst`), because a tall desktop window still has a keyboard.

### Two layouts, one scene

The scenes stay authored as the landscape layout - it is what every rebuild routine measures
against, and what the desktop game has always been. **TilesSkirmish > Rebuild Portrait Layout**
([UiBuilderPortrait.cs](Assets/Editor/UiBuilderPortrait.cs)) places the portrait version on the live
scene with the same `Place` calls, reads back what that produced into the canvas's
[`LayoutVariants`](Assets/Scripts/LayoutVariants.cs), and puts every rect it touched back before
saving. Recording Place's results rather than restating its arguments keeps one description of the
pivot rule and the anchors. The restore is exact: rects, parents and sibling order all come back,
checked by dumping the hierarchy before and after.

At runtime `LayoutVariants` reads the landscape side off the scene as it loads and swaps in the
stored portrait side when the screen is tall, then raises `ShapeChanged` so whatever lays itself out
at runtime on top of those rects - the inspector's height, the passive tile's slot, the button
captions - does it again. Only the portrait side is stored, so a landscape rebuild can never leave a
stale copy behind to be restored over its work. The rule that comes with it: **an element a
landscape routine adds has no portrait placement until Rebuild Portrait Layout gives it one.**

Before raising `ShapeChanged` it runs `Canvas.ForceUpdateCanvases`. The canvas scaler only works out
the new scale just before the next render, so without it a listener measuring text in a stretched
rect measured it across the old shape's width - the guide's cards came back from a switch a line
too short for their captions. That also runs the layout pass the render would have, which is why
**a component that fights the portrait layout is switched by `LayoutVariants`, not by a listener**:
the guide's card row has a `HorizontalLayoutGroup` that lays the cards across a wide screen, and left
on until a listener got to it, it had already squeezed five cards across 450 and the stacking
measured captions a few dozen units wide. Such components go in `portraitOff`, switched before any
rect moves.

Every element stays the same object in both shapes - reparented at most, as the skill tiles are - so
`BattleHUD` and `LobbyUI` hold one set of references and their wiring checks see nothing different.
Coming home from a portrait parent, an element goes back to its landscape sibling index: `SetParent`
appends, uGUI draws siblings in order, and the lobby's title and sheet would otherwise have come back
drawn over the How to Play overlay. What exists in one shape only - the log drawer's two buttons, the
lobby's scrolling page and its dock band, the guide's Contents button, scroll and footer hairline -
is built switched off and turned on by its portrait placement.

### The battle screen in portrait

Units here and in the sections after are the portrait canvas's: **450 across, matched on width**, and anything from about 800 to
1000 tall depending on the phone. Everything hangs off the top or the bottom edge and only the
board's gap stretches, because a fixed position in the middle would land somewhere different on
every phone.

| From the top | Height | What |
| --- | --- | --- |
| 0 | 64 | Top bar, in two rows: turn and Leave, then the alive count and the safe radius |
| 64 | 6 | Timer rail |
| 76 | 170 | The inspector, in two columns - the tile on the left, the occupant or a skill's description on the right |
| 254 | the rest | **The board's gap** (`BoardArea`) |
| 212 from the bottom | 128 | The order bar: the hint and the Log button, then Move, Attack, Hold, the skills and the passive in one centred row of 66px squares |
| 80 from the bottom | 76 | Your fighter, as one strip: art, name, and health, strength, damage and sight on a row |

**What you are looking at is above the board, and what you are is below it.** Your fighter's strip
used to sit between the timer and the inspector - the one panel that does not change, between the
two read every turn. It went to the bottom edge, under the orders, after a playtest on a phone. The
board's gap is the same 466 units shorter than the screen that it was; only which side of it each
panel is on has changed. The order bar is a band and the strip a framed panel drawn before it, so
the two are placed clear of each other rather than the strip inside the band.

**The inspector sits side by side** because a phone has width to spare and no height; stacked, the
occupant pushed the panel two rows down the board.

**It has a fixed height, and never covers the board.** It used to rest at 132 and grow to whichever
column ended lower - and since even open ground needed 152, every tile spilled it over the board's
top rows, a crag in the mist by most of three. Now it is `BattleHUD.PortraitInspectRest` (170) tall
whatever it shows, read by both the panel and the builder, and the board's gap starts under it.
Three things make the content fit:
- **The tile column is wide enough** (196) that *In the mists - takes damage* and *Blocks all
  passing projectiles* each fit on one line.
- **How far away a tile is rides in the header** beside its coordinates (*13,12 · 7 away*), one line
  fewer under the tile, in both shapes.
- **What still does not fit shrinks** (`BattleHUD.ShrinkInspectorText`): on a tall screen the trait
  list and the right-hand column auto-size within their boxes, down to 11, and the heading line - a
  tile's name, or a skill's name and whether it is ready - shrinks onto one line instead of wrapping
  onto the list under it. The worst cases are a crag in the mist (14.4) and Wayward Bolt (about 14).
  On a wide screen none of it applies and the panel grows as before.

**A figure never breaks across lines.** The occupant's four numbers sit in boxes cut close to their
digits, because it is the drawn gap that groups an icon with its number. In portrait the health box
was 38 wide. At full health a Knight's figure measures 35.3, a Warlock's 36.0, a Rogue's 37.2, an
Archer's 37.9 - and a Mage's *20/20* 39.8, a nought being wider than a 2, a 3 or a 4. So
hers alone broke at the stroke and read as 20 over /20. The box is 46 now, and the four values are
set never to wrap (`BuildInspectStats`), in both shapes: a number a unit too long for its box runs a
unit past it, which nobody sees, where wrapping it is the first thing anybody sees.

The board's gap does not move with what is inspected: a viewport that jumped with every tile would
be worse than any of this.

**The skills and the passive leave the unit panel for the order bar**, because on a phone the thumb
is at the bottom and these are buttons. They move together: `ShowPassiveTile` slides the passive
along from the first skill tile's position, which only means anything while the two share a parent.
The order buttons become squares with their glyph above a centred name, and drop the key from their
caption in portrait - `Move` rather than `Move  [Q]`.

**The row is centred on what it shows.** It was laid out from the bar's left edge with a slot for
every tile a class could have, which is six - three orders, two skills, a passive. No class has
six: it is two skills, or a skill and a passive. So every row stopped a slot short of the right
edge and sat 36 units left of the middle. The tiles now hang from the middle of the bar, placed as
a row of five, and `BattleHUD.CentreOrderRow` moves them along for whatever is really showing -
five for every class today, six if one is ever given both, and three for the fallen and for anyone
watching, whose skills are put away. It moves every skill tile, shown or not, because
`ShowPassiveTile` reads the row's pitch off the first two.

**The log is a drawer.** On a wide screen it keeps its column; on a tall one it is shut until the Log
button opens it, over the board above the order bar. It shuts from its own Close button, the Log
button again, `Esc`, or by picking any order - the board under it is what you are about to aim at,
and a drawer left open over it costs a turn to the five-second clock.

### The hall and the result in portrait

**The Great Hall** is one column: the heading, the roster under it, the fill checkbox on a row of
its own and then *Add a Bot* and *Remove a Bot* side by side under the roster instead of beside it, and *Call the Muster*, *Leave the Hall* and the
hint at the bottom in thumb reach. The top half hangs from the top edge and the buttons from the
bottom one, so a taller phone opens a gap in the middle rather than pushing the muster off screen.

**The result** keeps its landscape shape, narrowed: the card and its two buttons a little above the
middle, the match record and your own numbers in the bottom corners. Hung from the top instead, the
card left the lower half of a tall phone empty above two lines of small print. In portrait the
*"[Enter] fight again [Esc] leave"* line under the result goes - it wrapped to two lines across the
narrow card and only repeated what the buttons say - and on a phone the buttons drop their keys too.

### The lobby in portrait

**A fixed top, a scrolling sheet, a pinned dock.** The dock along the bottom holds the name, *Enter
the Hall*, the room code and its button, and the status line: the one act of getting into a match,
in thumb reach, with the status line in sight of the button whose progress it reports. Above it the
screen reads the way the wide one does left to right - *Quit* (not on a phone) and *How to Play*
small above the title, the four portraits, then the character sheet, stretched from under the
portraits down to the dock and scrolling inside its own frame. The picker stays put, so trying class
after class never scrolls it away. A dark band with a hairline sits behind the dock (`Dock`,
portrait only).

It began as one scrolling page holding the title, the portraits and the sheet together. The sheet
scrolls on its own instead because it is meant to grow, and a page that scrolled the picker away to
read the bottom of a long sheet would only have got worse as it did.

**One row of four portraits**, 92 across, rather than a two-by-two grid of bigger ones, so the sheet
starts straight under them and a tap on a portrait changes something already on screen. The chosen
one still lifts by scaling about its centre, so its pivot is put back to the middle after `Place`
hangs it from the top.

**The sheet's body fits its class.** On a wide screen fixed rows read fine. Across a phone, rows
sized for the wordiest skill spread the Knight's three one-liners down a screen and a half before
ending on a row of nothing. So `LobbyUI.FitSheet`, after every pick and every shape switch, lets the
blurb take the lines it needs - three for the Warlock, one for everyone else - moves everything under
it down by as much, makes each ability row as tall as its own text, and ends the body under the last
row, which is how far it scrolls. It works from where the portrait layout placed each part, and
moves only parts that layout placed - the body's own rect included - so `LayoutVariants` putting
them back is all a switch to landscape needs.

**A tap explains a stat.** The stat tip follows the mouse on a desktop. A touch screen reports the
pointer wherever the last finger lifted - after a scroll, any stat at all - so once a touch is seen
the tip answers taps instead: a tap on a stat raises it and keeps it up, the next tap anywhere puts
it away, and a drag is the page scrolling rather than a question.

**A tap is not a scroll.** EventSystem's default drag threshold is ten pixels, chosen for mice. On a
phone that is well under a millimetre, so a thumb resting on a portrait wobbled past it, the page
took the tap for the start of a scroll and the pick never arrived. `LobbyUI.Start` raises it to about
a millimetre and a half from `Screen.dpi`.

### How to Play in portrait

**The frame fills the screen** and the page scrolls between its title and a footer. The footer has
*Previous*, the page count and *Next* in a row, with *Back* under them in thumb reach. A hairline
marks where the page stops above the footer, so the last line showing reads as more below rather
than as a rendering fault.

**The contents open over the page.** A wide screen has them in a column beside the page; a tall one
has no beside. So a **Contents** button in the header opens the ten titled chapters in the page's
place, and turning to any page shuts them again - from a chapter, *Previous*, *Next* or a swipe. The
button reads *Close* while they are open, and `Esc` (a phone's back gesture) shuts them before it
shuts the guide. Titled rather than a strip of numbers, because a phone reader looking for one topic
looks for it by name.

**Each page is one column, fitted to its text.**
- **Picture pages** read picture, caption, the *In short* box, then the text, all the width of the
  page.
- **Card pages** stack their cards as rows with the art at the left and the title and caption beside
  it, read from the left, then the two text columns one under the other. Five cards across 450 left
  each a column of one word a line.

`LobbyUI.FitGuidePage` sizes every part to its own text and stacks them on each page turn, and the
page scrolls by the total. A new page starts at its top.

**A sideways swipe turns the page** on a touch screen, whatever its shape: left for the next, right
for the one before. It has to run at least a centimetre and twice as far across as up or down, so
scrolling the page never turns it. A swipe that starts on a button counts as a press of that button
rather than a swipe; otherwise a short one along *Next* would turn two pages.

### The follow camera

[`BoardCamera`](Assets/Scripts/BoardCamera.cs) leaves the Game camera exactly as the scene has it on
a wide screen. On a tall one it sets the camera's viewport to `BoardArea`, so the board is drawn
between the panels and never under them, and follows your fighter **eleven tiles across**: about 41
canvas units a tile instead of the 27 that fitting all fourteen would give, which is what a finger
needs, and still five tiles either side - the longest attack range any class has. Sight runs one
further and Wayward Bolt reaches the whole map; both wait on scrolling, which is its own piece of
work. The view is clamped to just past the board's edges (`edgeMargin`), so near a corner your
fighter drifts off centre and the world's rim comes into view, rather than a wide band of nothing.

**The world has a rim.** Unscouted ground is tinted almost exactly the colour of the void past the
board, so at the edge the last row of fog simply ran on into nothing and there was no telling where
the world stopped. `BattleView.DrawWorldRim` draws a thin light line round the whole board, a tile-gap
outside the outermost tiles. The board's size is no secret, so unlike nearly everything else on the
board it does not ask the fog. It is drawn in both shapes; on a wide screen the whole rim is always in
view.

**The rest of the screen is cleared.** A camera clears only its own viewport, so with the board's
narrowed to the gap, nothing cleared the strips between and around the panels - they kept showing
the last full-screen frame, which was the Great Hall: its heading and backdrop ghosted behind the
battle HUD all match. On a tall screen `BoardCamera` keeps a second camera behind the board's that
draws nothing and clears the whole screen to the board's background colour.

With no living fighter of your own - fallen, or spectating - it fits the whole board into the gap
instead, as the fog already shows you all of it.

Tap and hover tests in `MatchController` refuse any point outside the camera's viewport
(`OnBoard`). A point over a panel's empty corner is not over a raycast target, so the UI test alone
let it through, and the camera then named the tile hidden under that panel.

## Skill art

The external skill illustrations live in `Assets/Art/Skills` and are imported by the setup
script at max size 256 (they display around 50px; the full resolution is wasted download). The
folder is **scanned**, not listed, so dropping a new drawing in and pointing a `SkillDef` at it
needs no code change.

Art belongs to the **skill**, not the class - it is a field on `SkillDef`, so a class with two of
them has two pictures. A passive can carry one too, on `ClassDef.PassiveIcon`, falling back to a
generic glyph. `BattleHUD` and `LobbyUI` assign them at runtime rather than baking them into
scenes: the character sheet's ability rows, the unit panel's skill block, and each skill button on
the order bar all show whichever skill they are actually about. On cooldown the art dims rather
than disappearing.

**All of them are placeholder**, and they do not agree with each other: five are 512x512, while
`Scouting_Bird` is 64x64 and `Swift_Step` and `Sword_Cleave` are 48x48 - below the 256 the importer
caps at, so those three are soft at the ~50px they display and cannot be shown larger. They also
read as three different styles beside each other and a fourth beside the flat generated board art.

This is accepted, not overlooked: every art asset in the project is placeholder, and replacement is
gated on a decision to publish that has not been made. See [CREDITS.md](CREDITS.md) for where each
file came from - recorded now because provenance is free to write down today and guesswork later.

They are illustrations, not tintable glyphs, so they sit alongside the generated `icon_*` set rather
than replacing it - the flat glyphs still carry move/attack/hold and the stat rows.

## Why the start-of-turn snapshot is broadcast

Playback needs to know where each unit *started* the turn. A remote client can infer that from its
own state, because its `Units` are untouched until the turn result arrives - but the **master cannot**.
`ResolveTurn` mutates `Units` in place (`ResolveMovement` assigns `Units[i].Cell` directly), so by the
time the master handles its own broadcast the "previous" position is already the new one.

Inferring it locally therefore worked on every client except the host, where `from == to` and units
teleported with no walk, no blink puff at the origin, and no death sound. The start-of-turn cells and
alive flags now travel in the turn payload, so every client - master included - plays back from the
same authoritative snapshot instead of guessing from local state. The damage each unit took rides
along for the same reason - see [Health pop-ups](#health-pop-ups).

### And why the host applies its own result rather than receiving it

The same mutation left a second, narrower hole, and it survived the snapshot fix because it happens
*before* playback rather than during it.

`BroadcastTurn` used to raise the result to `ReceiverGroup.All` and let the host pick up its own
message off the network like everybody else. But `ResolveTurn` has already moved `Units` to where
they ended up, and the phase does not become `Resolving` until that message lands. So for every frame
of the round-trip the host rendered with the new cells in `Units` and the phase still `Planning` -
and `Planning` means `PositionFor` returns the destination outright, with nothing to interpolate
from. The host, and only the host, watched its own piece blink onto the target tile, snap back, and
then walk there properly once its message arrived.

It now raises to `ReceiverGroup.Others` and calls `ApplyTurnResult` on the payload directly, putting
the mutation and the phase change in the same frame. Playback stays in step with everyone else
because the beat is driven by the absolute deadline carried *in* the payload rather than by when the
apply ran - the host simply starts its beat with no latency to absorb, which is what it should
always have done.

The ordering around it is unchanged and slightly safer: `CheckForWinner` still runs after the
broadcast, and now finds the phase already `Resolving`, so a win still defers to the end of playback
rather than racing it.
