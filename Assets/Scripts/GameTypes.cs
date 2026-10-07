using UnityEngine;

namespace TilesSkirmish
{
    public enum TerrainType : byte { Plain = 0, Forest = 1, Rock = 2, Water = 3, Ruins = 4 }

    /// <summary>
    /// Warlock is not offered by the lobby's picker. He is reachable only by typing his name on the
    /// main page, and clicking any of the four visible classes drops him again - see
    /// <c>LobbyUI.SecretWord</c>. He is otherwise an ordinary class in every respect, which is the
    /// point: nothing below this line knows he is a secret, so no resolve step has to.
    /// </summary>
    public enum UnitClass : byte { Knight = 0, Archer = 1, Mage = 2, Rogue = 3, Warlock = 4 }

    /// <summary>
    /// One order per unit per turn. Skill and SkillTwo are the two skill slots on
    /// <see cref="ClassDef.Skills"/>; a class that only fills the first never issues SkillTwo.
    /// </summary>
    public enum OrderType : byte { Wait = 0, Move = 1, Attack = 2, Skill = 3, SkillTwo = 4 }

    public enum MatchPhase : byte { Waiting = 0, Planning = 1, Resolving = 2, Finished = 3 }

    /// <summary>
    /// Which artwork a unit shows. The sprite itself lives on the class asset.
    ///
    /// <see cref="Cast"/> is for a blow thrown from the hand rather than struck with the weapon.
    /// It costs nothing to the four classes that have no such art: <see cref="ClassDef.SpriteFor"/>
    /// falls back through Attack to Idle, so a class without a cast sprite simply swings.
    /// </summary>
    public enum UnitPose : byte { Idle = 0, Attack = 1, Guard = 2, Cast = 3 }

    /// <summary>
    /// Which pose a skill leaves its caster in. Auto takes the pose its <see cref="SkillKind"/>
    /// implies, which is what every skill authored before this wanted; the rest override it.
    ///
    /// It has to be a field on the skill rather than a test on the kind, because one kind now
    /// covers two very different blows: Eldritch Blast leaves the hand and Pact Weapon is swung,
    /// and both are <see cref="SkillKind.Beam"/>. The alternative was a second kind that resolved
    /// identically and differed only in the picture, which is how a resolver grows branches that
    /// mean nothing.
    /// </summary>
    public enum PoseChoice : byte { Auto = 0, Idle = 1, Attack = 2, Guard = 3, Cast = 4 }

    /// <summary>
    /// What a <see cref="SkillKind.Beam"/> looks like arriving. The same argument as
    /// <see cref="PoseChoice"/> one layer out: Eldritch Blast and Pact Weapon resolve through
    /// identical code and look nothing alike, and the difference is not something the renderer
    /// should be deducing from range or damage.
    ///
    /// <see cref="Discharge"/> is something arriving down the line - strokes laid on their side.
    /// <see cref="Sweep"/> is a weapon swung through it, which is what a two-tile melee beam is:
    /// drawing that as lightning said the Warlock was casting when he was chopping.
    /// </summary>
    public enum BeamLook : byte { Discharge = 0, Sweep = 1 }

    /// <summary>
    /// How a skill resolves. Each member is handled in exactly one place in MatchController, named
    /// in the comment beside it, so adding a kind is a matter of finding that one switch.
    /// </summary>
    public enum SkillKind : byte
    {
        SelfGuard = 0,   // ResolveGuards
        AreaBlast = 1,   // ResolveOffence
        Teleport = 2,    // ResolveMovement - ignores terrain
        Dash = 3,        // ResolveMovement - a straight run blocked by impassable tiles; contests tiles like a move
        Scout = 4,       // ResolveScouts
        Vanish = 5,      // ResolveMovement - a short step taken unseen
        Bolt = 6,        // ResolveOffence - struck from anywhere on the map, and lights the tile
        Beam = 7,        // ResolveOffence - a straight line out from the caster, striking everything on it
        Charge = 8,      // ResolveMovement runs it and ResolveOffence strikes ahead - the one kind with two steps, being a move and a blow
    }

    /// <summary>
    /// Which sound an attack or a skill makes, played by <c>AudioBank.Play</c>. A field on the skill
    /// or class rather than a test on either, for the same reason as <see cref="CoverRule"/>: the
    /// Archer's Volley and the Mage's Fireball are both area blasts, and giving them different
    /// sounds must not mean a <c>Class == Archer</c> check in the playback code.
    ///
    /// <see cref="Auto"/> takes the natural sound for the skill's kind or the attack's range, so a
    /// new skill is never silent and only the exceptions need authoring.
    /// </summary>
    public enum SoundCue : byte
    {
        Auto = 0,
        Blade = 1,
        Arrow = 2,
        Arcane = 3,
        Fire = 4,
        Volley = 5,
        Lightning = 6,
        Guard = 7,
        Shadow = 8,
        Dash = 9,
        Bird = 10,
        Blink = 11,
        Eldritch = 12,
        Pact = 13,
    }

    /// <summary>
    /// How cover works against a skill. A property of the skill, never of the class carrying it:
    /// cover-piercing used to be a <c>Class == Mage</c> test inside the blast branch, and a second
    /// cover-piercing skill would have meant resolver surgery instead of a tick in the Inspector.
    ///
    /// One field rather than two flags, because the three answers are mutually exclusive and a pair
    /// of booleans can be set to a combination that means nothing.
    /// </summary>
    public enum CoverRule : byte
    {
        /// <summary>
        /// An ordinary shot. Every tile from the caster to the target counts, the target's own tile
        /// included, and a hundred percent stops it dead.
        /// </summary>
        AlongTheLine = 0,

        /// <summary>
        /// It arrives from overhead - called down, or lobbed in an arc. Nothing on the way counts,
        /// because it never went that way; only what the target is standing in does. This is also
        /// why no aim line is drawn for one: there is no line, and drawing one would claim the crag
        /// in the middle had something to do with it.
        /// </summary>
        FromAbove = 1,

        /// <summary>Punches through cover wherever it is, the target's own tile included.</summary>
        Ignored = 2,
    }

    /// <summary>
    /// The outline of a blast's area, read by <c>MatchController.BlastCells</c> and nowhere else -
    /// the resolver, the aim preview, the fire drawn on impact and the bots all ask that one call,
    /// so a shape change is a tick in the Inspector rather than four edits that could disagree.
    /// </summary>
    public enum AreaShape : byte
    {
        /// <summary>Everything within the radius, measured like range: radius 1 is the full 3x3.</summary>
        Round = 0,

        /// <summary>A plus: the target and the tiles straight out from it, no diagonals.</summary>
        Cross = 1,
    }

    /// <summary>
    /// An always-on rule attached to a class. Unlike <see cref="AbilityDef"/> these are real
    /// mechanics, so the character sheet describes them from this enum rather than from authored
    /// text - a passive that says one thing and does another is worse than no passive at all.
    /// </summary>
    public enum PassiveKind : byte
    {
        None = 0,
        Cleave = 1,   // ResolveOffence - the basic attack also strikes the two cells flanking it
    }

    /// <summary>
    /// One skill on a class asset. A class carries up to <see cref="ClassLibrary.MaxSkills"/> of
    /// them and the order bar grows a button per filled slot.
    /// </summary>
    [System.Serializable]
    public class SkillDef
    {
        public string Name;
        public SkillKind Kind;
        [TextArea] public string Text;

        [Tooltip("How far it reaches. Dash and Teleport read this as a move distance, and Charge " +
                 "as the most steps it runs before it strikes.")]
        public int Range;

        [Tooltip("Reach of the affected area, measured like range. For a round Shape 1 is a 3x3 and " +
                 "2 is a 5x5 without its corners; for a cross, 1 is the target and its four " +
                 "neighbours. For a Beam it is how many tiles the line runs from the caster, and 0 " +
                 "means it simply ends on the tile you aimed at - which is the difference between " +
                 "a bolt that stops where you pointed and a swing that carries through.")]
        public int Radius;

        [Tooltip("Outline of a blast's area. Round is everything within the radius; cross is the " +
                 "target and the tiles straight out from it, no diagonals.")]
        public AreaShape Shape;

        public int Damage;

        [Tooltip("How cover works against this skill. Along the line is an ordinary shot; from " +
                 "above skips everything between and counts only the target's own tile, and draws " +
                 "no aim line; ignored punches through the lot.")]
        public CoverRule Cover;

        [Tooltip("Turns before it can be used again. The turn it is cast does not count down.")]
        public int Cooldown;

        [Tooltip("How many tiles a unit struck by this is driven back, directly away from the " +
                 "caster. 0 is every skill that does not shove. The push only happens if the tile " +
                 "behind them is open ground nobody else is standing on - it never crushes anyone " +
                 "into a crag, and it never stacks two units on one tile.")]
        public int Shove;

        [Tooltip("For a blast: how many turns the ground it struck goes on burning afterwards. 0 is " +
                 "every blast that leaves nothing behind. The fire is the caster's - it passes " +
                 "through its owner like any other blow of theirs.")]
        public int Linger;

        [Tooltip("What the burning ground deals to anyone standing in it when a turn ends. Cover " +
                 "takes nothing off it: the fire is on the tile, not thrown at it.")]
        public int LingerDamage;

        [Tooltip("For a Vanish: how much harder, in percent, the caster's blow lands when it is " +
                 "struck out of the hiding this skill gave. 0 is hiding that is only a way to move.")]
        public int Ambush;

        [Tooltip("For a SelfGuard: what a blow struck from the next tile costs whoever struck it. " +
                 "Only a blow the guard actually took - one that came to nothing turns nothing back.")]
        public int Riposte;

        [Tooltip("Which pose the caster strikes. Auto takes the one the Kind implies - which is " +
                 "what every skill wants unless one Kind covers two different-looking blows.")]
        public PoseChoice PoseAs;

        [Tooltip("For a Beam, what it looks like arriving: a discharge down the line, or a weapon " +
                 "swung through it. Read by the view only - it changes nothing about what is hit.")]
        public BeamLook Look;

        [Tooltip("Art for the order-bar button and the lobby's ability row.")]
        public Sprite Icon;

        [Tooltip("What it sounds like when it goes off. Auto picks the sound for its kind.")]
        public SoundCue Sound;

        /// <summary>The sound actually played - <see cref="Sound"/>, or the kind's own when that is Auto.</summary>
        public SoundCue Cue
        {
            get
            {
                if (Sound != SoundCue.Auto) return Sound;
                switch (Kind)
                {
                    case SkillKind.SelfGuard: return SoundCue.Guard;
                    case SkillKind.AreaBlast: return SoundCue.Fire;
                    case SkillKind.Teleport: return SoundCue.Blink;
                    case SkillKind.Dash: return SoundCue.Dash;
                    case SkillKind.Scout: return SoundCue.Bird;
                    case SkillKind.Vanish: return SoundCue.Shadow;
                    case SkillKind.Bolt: return SoundCue.Lightning;
                    case SkillKind.Beam: return SoundCue.Arcane;
                    case SkillKind.Charge: return SoundCue.Dash;
                    default: return SoundCue.Blade;
                }
            }
        }

        /// <summary>
        /// The cover clause both description surfaces say, worded once and derived from the rule
        /// rather than authored, so a skill that stops piercing cover stops claiming to. Empty for
        /// an ordinary shot, which is the case that needs no explaining.
        /// </summary>
        public string CoverClause()
        {
            if (Cover == CoverRule.Ignored) return Ink.Loud(Ink.Warn, "Ignores cover.");
            if (Cover == CoverRule.FromAbove)
                return Ink.Loud(Ink.Warn, "Falls from above - only cover on the tile itself counts.");
            return string.Empty;
        }

        /// <summary>
        /// What the shove does, worded once and derived from the number rather than authored, for
        /// the same reason <see cref="CoverClause"/> is: a skill whose shove is tuned to nothing
        /// must stop promising one. The caveat is stated because it is the whole skill in practice -
        /// a blow that only sometimes moves you is a blow you have to look at the ground to predict.
        /// </summary>
        public string ShoveClause()
        {
            if (Shove <= 0) return string.Empty;

            return Ink.Loud(Ink.Warn, "Drives them back " + Shove + (Shove == 1 ? " tile" : " tiles"))
                   + Ink.Tint(Ink.Mute, " if the ground behind is open.");
        }

        /// <summary>Whether this skill leaves burning ground behind it. Both numbers have to be set for it to.</summary>
        public bool Burns { get { return Kind == SkillKind.AreaBlast && Linger > 0 && LingerDamage > 0; } }

        /// <summary>
        /// What the fire left behind does, from the two numbers that decide it - the third of these
        /// derived clauses, for the reason the first two are derived: a skill tuned to leave nothing
        /// must stop promising a fire.
        /// </summary>
        public string LingerClause()
        {
            if (!Burns) return string.Empty;

            return Ink.Loud(Ink.Warn, "The ground burns for " + Linger + (Linger == 1 ? " turn" : " turns"))
                   + Ink.Tint(Ink.Mute, " after: ") + Ink.Loud(Ink.Bad, LingerDamage.ToString())
                   + Ink.Tint(Ink.Mute, " to any enemy who ends a turn in it.");
        }

        /// <summary>What a blow out of this skill's hiding gains. Empty for hiding that is only a way to move.</summary>
        public string AmbushClause()
        {
            if (Kind != SkillKind.Vanish || Ambush <= 0) return string.Empty;

            // Short on purpose: it is the last clause in a row three lines tall, and a longer one
            // ran on over the next skill's name.
            return Ink.Loud(Ink.Warn, "Ambush:") + Ink.Tint(Ink.Mute, " your blow from hiding lands for ")
                   + Ink.Loud(Ink.Bad, "+" + Ambush + "%") + Ink.Tint(Ink.Mute, ".");
        }

        /// <summary>What a guard turns back on whoever strikes it from the next tile. Empty for a guard that only absorbs.</summary>
        public string RiposteClause()
        {
            if (Kind != SkillKind.SelfGuard || Riposte <= 0) return string.Empty;

            return Ink.Loud(Ink.Warn, "Riposte:") + Ink.Tint(Ink.Mute, " a blow struck from the next tile costs whoever struck it ")
                   + Ink.Loud(Ink.Bad, Riposte.ToString()) + Ink.Tint(Ink.Mute, ".");
        }

        /// <summary>
        /// The skill's numbers in a fixed order - damage, range, area - so every skill is read the
        /// same way. A readout the skill does not have is left out rather than shown as a dash, so
        /// a guard that only affects you has no numbers at all and returns an empty string.
        ///
        /// It used to be a sentence per skill kind ("Moves up to 2 tiles in a straight line",
        /// "6 damage to a 3x3 area at range 4"), which put the numbers in a different place in
        /// every description. Generated rather than authored for the reason the attack row is: the
        /// numbers are what a balance pass moves, and prose that quoted them went stale the first
        /// time one did - Volley's text still said "range 5" after its range changed.
        /// </summary>
        public string Summary(string separator = "   ")
        {
            var parts = new System.Collections.Generic.List<string>(3);

            if (Damage > 0)
                parts.Add(Ink.Tint(Ink.Mute, "Damage ") + Ink.Loud(Ink.Bad, Damage.ToString()));

            // A bolt reaches anywhere, which is a range worth stating; a guard reaches nowhere.
            if (Kind == SkillKind.Bolt)
                parts.Add(Ink.Tint(Ink.Mute, "Range ") + Ink.Loud(Ink.Cool, "global"));
            else if (Kind != SkillKind.SelfGuard && Range > 0)
                parts.Add(Ink.Tint(Ink.Mute, "Range ") + Ink.Loud(Ink.Cool, Range.ToString()));

            // Up to radius 1 an area is a true square. Past that its corners are cut (see
            // BattleMap.Distance), and "5x5" would promise four tiles it does not cover. A single
            // target has no area to speak of.
            // A beam's shape is its length, and its length is its range - so it says what it is
            // instead of a radius it does not have.
            if (Kind == SkillKind.Beam)
            {
                int length = Radius > 0 ? Radius : Range;
                parts.Add(Ink.Tint(Ink.Mute, "Area ") + Ink.Loud(Ink.Cool, "line, " + length
                          + (length == 1 ? " tile" : " tiles")));
                return string.Join(separator, parts.ToArray());
            }

            int span = Radius * 2 + 1;
            // A cross is named by its shape and counted, since "radius 1" alone would read as the
            // 3x3 every other area of that radius is. Four arms of Radius tiles, plus the centre.
            if (Shape == AreaShape.Cross && Radius >= 1)
                parts.Add(Ink.Tint(Ink.Mute, "Area ") + Ink.Loud(Ink.Cool, "cross, " + (Radius * 4 + 1) + " tiles"));
            else if (Radius >= 2)
                parts.Add(Ink.Tint(Ink.Mute, "Area ") + Ink.Loud(Ink.Cool, "radius " + Radius));
            else if (Radius == 1)
                parts.Add(Ink.Tint(Ink.Mute, "Area ") + Ink.Loud(Ink.Cool, span + "x" + span));

            return string.Join(separator, parts.ToArray());
        }

        /// <summary>
        /// Everything after the numbers: what the kind does with its range when that is not
        /// obvious, the authored <see cref="Text"/>, then how cover works against it. The authored
        /// text is left to say what the numbers cannot, and should not repeat them.
        /// </summary>
        public string Details()
        {
            var parts = new System.Collections.Generic.List<string>(3);

            // Only the kinds whose "range" is a distance travelled rather than a distance reached
            // need saying; the rest are what the three numbers already describe.
            if (Kind == SkillKind.Dash) parts.Add("Moves in a straight line.");
            else if (Kind == SkillKind.Charge)
                parts.Add("Run in a straight line, then attack the one tile ahead.");
            else if (Kind == SkillKind.Teleport) parts.Add("Blinks there, through anything.");
            else if (Kind == SkillKind.Beam)
                parts.Add("Strikes everyone in the line, not only what you aimed at.");

            if (!string.IsNullOrEmpty(Text)) parts.Add(Text.Trim());

            string shove = ShoveClause();
            if (shove.Length > 0) parts.Add(shove);

            string linger = LingerClause();
            if (linger.Length > 0) parts.Add(linger);

            string ambush = AmbushClause();
            if (ambush.Length > 0) parts.Add(ambush);

            string riposte = RiposteClause();
            if (riposte.Length > 0) parts.Add(riposte);

            string clause = CoverClause();
            if (clause.Length > 0) parts.Add(clause);

            return string.Join(" ", parts.ToArray());
        }
    }

    /// <summary>What kind of entry an ability row is. Display only - it picks the label and colour.</summary>
    public enum AbilityRole : byte { Attack = 0, Active = 1, Passive = 2 }

    /// <summary>
    /// One line of a class's ability list, as shown on the lobby's character sheet.
    ///
    /// This is presentation, not simulation. Nothing here is read while a turn resolves - the rules
    /// still live in the Combat and Skill fields of <see cref="ClassDef"/> and in MatchController.
    /// The list exists so class design can be tried out in the Inspector without a code change, and
    /// so a class can describe itself in more than one line.
    ///
    /// The Attack and active Skill rows are *generated* from those existing fields rather than
    /// authored here, so the two entries that describe real mechanics cannot drift from them. What
    /// you author here is everything the simulation does not already know how to say.
    /// </summary>
    [System.Serializable]
    public class AbilityDef
    {
        public string Name;
        public AbilityRole Role;
        [TextArea] public string Text;
        public Sprite Icon;

        [Tooltip("Shown as a cooldown badge. 0 means no cooldown, which is what a passive wants.")]
        public int Cooldown;
    }

    /// <summary>Photon custom event codes. Must stay within 0..199.</summary>
    public static class NetEvent
    {
        public const byte RequestStart = 11;
        public const byte MatchState = 12;
        public const byte SubmitOrder = 13;
        public const byte TurnResult = 14;
        public const byte MatchOver = 15;
    }

    public struct Order
    {
        public OrderType Type;
        public int TargetCell;

        public Order(OrderType type, int targetCell)
        {
            Type = type;
            TargetCell = targetCell;
        }
    }

    public class UnitState
    {
        public int ActorNumber;
        public string Nick;
        public UnitClass Class;
        public int Cell;
        public int Hp;
        public bool Alive;
        public bool Guarding;

        /// <summary>
        /// Turns left unseen by other players. Set by a Vanish skill and cleared the moment the
        /// unit attacks or is hurt - so it is a way to move, not a way to fight.
        /// </summary>
        public int InvisibleTurns;

        /// <summary>
        /// A tile this unit's owner can see regardless of distance or line of sight, and how many
        /// turns that lasts. Wayward Bolt lights the tile it strikes; nothing else sets it.
        /// </summary>
        public int RevealCell;
        public int RevealTurns;

        /// <summary>Turns left on each skill slot, indexed the same way as ClassDef.Skills.</summary>
        public int[] Cooldowns = new int[ClassLibrary.MaxSkills];

        /// <summary>
        /// Running totals for the result screen. Counted by the host as blows land and carried
        /// whole in every turn payload rather than as the turn's increment, so a host that takes the
        /// room over mid-match carries on from the last numbers everyone received instead of from
        /// zero. Damage is as landed, after cover - the same figure the pop-ups show - and taken
        /// includes the mist. Nothing reads these during a turn.
        /// </summary>
        public int DamageDealt;
        public int DamageTaken;
        public int Kills;
        public int Relics;

        public bool Hidden { get { return Alive && InvisibleTurns > 0; } }
    }

    /// <summary>
    /// A relic on the field: where it lies, and the turn whose end first lets it be taken. Not a
    /// unit and not terrain - it holds no ground, stops no shot and cannot be struck. Everyone on
    /// the board knows both numbers, which is the whole design: see MatchController.ResolveRelic.
    /// </summary>
    public class RelicState
    {
        public int Cell = -1;
        public int RipeTurn;

        public bool Present { get { return Cell >= 0; } }
    }

    /// <summary>
    /// One tile of ground a blast left burning. It belongs to whoever threw the blast - their own
    /// fire passes through them, and what it kills is theirs - and it outlives them: a fire does
    /// not go out because the Mage who lit it fell.
    /// </summary>
    public class FireState
    {
        public int Cell;
        public int OwnerActor;
        public int Turns;
        public int Damage;
    }

    /// <summary>
    /// A scouting bird. It is not a unit: it never acts, never blocks a tile and cannot be walked
    /// into. All it does is see, and die to the first thing that touches its cell.
    /// </summary>
    public class BirdState
    {
        public int OwnerActor;
        public int Cell;
    }

    /// <summary>
    /// Reads the per-class assets in Assets/Resources/Classes and indexes them by
    /// <see cref="ClassDef.Id"/>. The lookup is keyed on that field rather than on load order,
    /// which Resources.LoadAll does not guarantee.
    /// </summary>
    public static class ClassLibrary
    {
        public const int Count = 5;

        /// <summary>
        /// How many classes the lobby offers and bots are allowed to roll. Everything from here to
        /// <see cref="Count"/> is unlockable only, and the gap is the whole mechanism - there is no
        /// "is secret" flag anywhere, so nothing can forget to check one.
        ///
        /// A human who has unlocked one still plays it normally: the restriction is on what the
        /// picker shows and what the hall hands a bot, not on what a unit may be.
        /// </summary>
        public const int PublicCount = 4;

        /// <summary>
        /// Poses painted per class. Unlike <see cref="MaxSkills"/> this is not on the wire - no
        /// payload carries a pose, and the view derives it from the recorded action - so widening
        /// it costs the art generator a column and nothing else.
        /// </summary>
        public const int PoseCount = 4;

        /// <summary>
        /// Skill slots per class. Raising it widens the order bar and the per-unit cooldown array
        /// that travels in every turn payload, so it is a deliberate cost rather than a free knob.
        /// </summary>
        public const int MaxSkills = 2;

        const string ResourceFolder = "Classes";

        static ClassDef[] cache;
        static ClassDef fallback;

        public static ClassDef[] All
        {
            get
            {
                if (cache == null) Load();
                return cache;
            }
        }

        static void Load()
        {
            cache = new ClassDef[Count];

            ClassDef[] found = Resources.LoadAll<ClassDef>(ResourceFolder);
            for (int i = 0; i < found.Length; i++)
            {
                int slot = (int)found[i].Id;
                if (slot < 0 || slot >= Count) continue;

                if (cache[slot] != null)
                    Debug.LogError("Two class assets both claim " + found[i].Id + ": '"
                                   + cache[slot].name + "' and '" + found[i].name
                                   + "'.  One of them needs a different Id.");

                cache[slot] = found[i];
            }

            for (int i = 0; i < Count; i++)
            {
                if (cache[i] != null) continue;

                Debug.LogError("No class asset supplies " + (UnitClass)i + ".  Expected one in "
                               + "Assets/Resources/" + ResourceFolder + " with its Id set to that class. "
                               + "Falling back to placeholder stats so the match still runs.");
                cache[i] = Fallback();
            }
        }

        /// <summary>
        /// Deliberately useless numbers. A missing asset should be obvious on screen rather than
        /// quietly desyncing two clients that disagree about how hard a Knight hits.
        /// </summary>
        static ClassDef Fallback()
        {
            if (fallback != null) return fallback;

            fallback = ScriptableObject.CreateInstance<ClassDef>();
            fallback.Name = "MISSING";
            fallback.Blurb = "This class has no asset.";
            fallback.MaxHp = 1;
            fallback.MoveRange = 1;
            fallback.AttackRange = 1;
            fallback.AttackDamage = 0;
            fallback.Vision = 1;
            fallback.Skills = new SkillDef[0];
            return fallback;
        }

        public static ClassDef Get(UnitClass unitClass)
        {
            return All[Mathf.Clamp((int)unitClass, 0, Count - 1)];
        }

        public static int SpriteIndex(UnitClass unitClass, UnitPose pose)
        {
            return (int)unitClass * PoseCount + (int)pose;
        }

        /// <summary>Which pose an action reads as once the turn resolves.</summary>
        public static UnitPose PoseFor(UnitClass unitClass, OrderType action)
        {
            if (action == OrderType.Attack) return UnitPose.Attack;

            SkillDef skill = Get(unitClass).SkillAt(SkillSlot(action));
            if (skill == null) return UnitPose.Idle;

            // The skill's own answer wins where it has one. Everything below is the default it is
            // overriding, not a second opinion.
            switch (skill.PoseAs)
            {
                case PoseChoice.Idle: return UnitPose.Idle;
                case PoseChoice.Attack: return UnitPose.Attack;
                case PoseChoice.Guard: return UnitPose.Guard;
                case PoseChoice.Cast: return UnitPose.Cast;
            }

            if (skill.Kind == SkillKind.SelfGuard) return UnitPose.Guard;
            if (skill.Kind == SkillKind.AreaBlast || skill.Kind == SkillKind.Bolt
                || skill.Kind == SkillKind.Beam || skill.Kind == SkillKind.Charge) return UnitPose.Attack;
            return UnitPose.Idle;
        }

        /// <summary>
        /// What a parting blow lands for: <paramref name="percent"/> of what the same blow would
        /// have dealt to a fighter who had stayed under it. Rounded here and nowhere else, so the
        /// resolver, the character sheet and the bots quote one figure - and always at least one
        /// short of the whole, because the rule is that a blow which only caught you leaving is a
        /// lesser blow than one that found you.
        /// </summary>
        public static int PartingDamage(int whole, int percent)
        {
            if (whole <= 0 || percent <= 0) return 0;
            if (percent >= 100) return whole;
            return Mathf.Min(whole - 1, (whole * percent + 50) / 100);
        }

        /// <summary>
        /// Which skill slot an order drives, or -1 for an order that is not a skill. One place
        /// owns the mapping so the enum's numbering is never assumed anywhere else.
        /// </summary>
        public static int SkillSlot(OrderType type)
        {
            if (type == OrderType.Skill) return 0;
            if (type == OrderType.SkillTwo) return 1;
            return -1;
        }

        /// <summary>The order that drives a given slot - the inverse of <see cref="SkillSlot"/>.</summary>
        public static OrderType OrderForSlot(int slot)
        {
            return slot == 1 ? OrderType.SkillTwo : OrderType.Skill;
        }
    }

    public static class TerrainLibrary
    {
        public static bool IsPassable(TerrainType t)
        {
            return t != TerrainType.Rock && t != TerrainType.Water;
        }

        public static bool BlocksVision(TerrainType t)
        {
            return t == TerrainType.Forest || t == TerrainType.Rock;
        }

        /// <summary>
        /// Percentage a shot loses to this tile - whether it crosses it or ends on it.
        /// <see cref="BattleMap.CoverBetween"/> adds these up along the line and 100 stops the shot
        /// outright.
        ///
        /// The one tile that never counts is the shooter's own: cover is what you put between
        /// yourself and an archer, and the square you fire from is not between anything.
        ///
        /// A crag is total. Cover is what stops a shot now rather than line of sight, so rock has
        /// to carry the stopping itself or arrows would pass straight through it - and expressing
        /// it as cover means terrain blocks shots by one rule instead of two.
        /// </summary>
        public static int CoverPercent(TerrainType t)
        {
            if (t == TerrainType.Rock) return 100;
            if (t == TerrainType.Forest) return 30;
            if (t == TerrainType.Ruins) return 50;
            return 0;
        }

        public static string Name(TerrainType t)
        {
            switch (t)
            {
                case TerrainType.Forest: return "Woods";
                case TerrainType.Rock: return "Crag";
                case TerrainType.Water: return "Water";
                case TerrainType.Ruins: return "Ruins";
                default: return "Open ground";
            }
        }

        /// <summary>
        /// The tile's rules, one per line, in the colours the rest of the HUD uses: green helps you,
        /// red is against you, grey is the absence of either.
        ///
        /// This used to be a hand-written sentence per terrain type here, in parallel with the
        /// predicates above - two places to change every rule. It is built from those predicates
        /// instead, so a line cannot drift from the rule it describes, and it is here rather than in
        /// BattleHUD because the tile inspector and the rules page both list it.
        ///
        /// A sight line appears only where sight is remarkable, and there is no cover line on ground
        /// you cannot stand on - except a crag's, see below.
        /// </summary>
        public static string Traits(TerrainType t)
        {
            var lines = new System.Collections.Generic.List<string>();
            bool passable = IsPassable(t);

            if (BlocksVision(t))
                lines.Add(Ink.Loud(Ink.Bad, "Blocks line of sight"));
            else if (!passable)
                // Water is the one tile you can see across but not walk into, and that distinction is
                // the whole reason to inspect it.
                lines.Add(Ink.Tint(Ink.Mute, "You can see over it"));

            // Cover counts for a shot that crosses this tile as well as one that ends on it, which
            // is why a crag gets a cover line despite being ground nobody can stand on: it is the
            // most important thing about that tile rather than noise.
            //
            // Amber rather than the green/red the rest of the list uses, because cover is not for
            // or against you until you know which side of it you are on: the same 30% helps when
            // you are behind it and hurts when you are shooting through it. Ink.Warn is already
            // "worth noticing before it costs you", which is exactly the reading wanted here.
            int cover = CoverPercent(t);
            if (cover >= 100)
                lines.Add(Ink.Loud(Ink.Warn, "Blocks all passing projectiles"));
            else if (cover > 0)
                lines.Add(Ink.Loud(Ink.Warn, "Provides " + cover + "% cover"));
            else if (passable)
                lines.Add(Ink.Tint(Ink.Mute, "No cover"));

            lines.Add(passable ? Ink.Loud(Ink.Good, "Passable") : Ink.Loud(Ink.Bad, "Impassable"));
            return string.Join("\n", lines.ToArray());
        }
    }

    /// <summary>
    /// The game's text colours, and the helpers that apply them.
    ///
    /// Two surfaces carry markup and both read from here. The battle log is a plain string built on
    /// the master client and shipped inside the turn payload, so every client renders the same line
    /// the same way. The HUD colours its own readouts. One vocabulary between them is what stops
    /// amber meaning "the mist is moving" in the log and "you are low on health" two panels away.
    ///
    /// Every uGUI Text in both scenes has rich text enabled, and Unity's text generator strips the
    /// tags before measuring, so markup costs nothing in layout.
    /// </summary>
    public static class Ink
    {
        /// <summary>The mist actually moving. The loudest thing the log ever says.</summary>
        public const string Zone = "#FFB13C";

        /// <summary>One resolution of warning before it moves.</summary>
        public const string ZoneWarn = "#E8C46A";

        /// <summary>Someone stood in the mist and paid for it.</summary>
        public const string Wither = "#FF6B5A";

        /// <summary>In your favour: health, safe ground, cover, an order that is in.</summary>
        public const string Good = "#8FD694";

        /// <summary>Worth noticing before it costs you: cooldowns, the zone, the last few seconds.</summary>
        public const string Warn = "#F2C14E";

        /// <summary>Against you: damage in either direction, blocked ground, dead ground.</summary>
        public const string Bad = "#E5736A";

        /// <summary>
        /// Terrain taking the bite out of a blow you are aiming: the figure on the aim badge.
        ///
        /// Its own entry rather than <see cref="Bad"/> because of where it is read. The badge sits
        /// on the board, on a tile already outlined in the attack tint, which is a salmon red - a
        /// red figure on it was a red mark on a red mark. Dark orange separates from that outline
        /// and from the green underneath it, which is the whole job.
        ///
        /// Distinct from <see cref="Warn"/>, which is the same terrain described *neutrally* in the
        /// tile inspector, where cover is equally a thing to stand behind. It is only once you are
        /// pointing through it that it is unambiguously against you.
        /// </summary>
        public const string Cover = "#D97828";

        /// <summary>
        /// Someone going where you cannot see them, and coming back. Its own colour so a hiding
        /// reads as one thread through the log: you can find the line it started on and see
        /// whether the line that ends it has come yet.
        /// </summary>
        public const string Shadow = "#B39DDB";

        /// <summary>
        /// A relic: where one lies, when it can be taken, who took it. A pale cream rather than
        /// another gold, because gold is <see cref="You"/> and amber is the mist - this is the one
        /// thing in the log that is neither a fighter nor a threat, and it should not read as either.
        /// </summary>
        public const string Relic = "#FFF1C9";

        /// <summary>A measurement with no good or bad in it: range, sight, distance.</summary>
        public const string Cool = "#7FC7E8";

        /// <summary>You, specifically.</summary>
        public const string You = "#FFD966";

        /// <summary>Keycaps, so bracketed keys stop reading as part of the sentence.</summary>
        public const string Keys = "#C7B8E8";

        /// <summary>The wording around the figure that actually matters.</summary>
        public const string Mute = "#9AA0AB";

        public static string Tint(string hex, string body)
        {
            return "<color=" + hex + ">" + body + "</color>";
        }

        /// <summary>A figure the player is meant to read at a glance: coloured and bold.</summary>
        public static string Loud(string hex, string body)
        {
            return "<color=" + hex + "><b>" + body + "</b></color>";
        }

        public static string Bold(string body) { return "<b>" + body + "</b>"; }

        /// <summary>
        /// Stable per-player colour, so you can tell two Knights apart. It is the ring under the
        /// unit on the board and the name in the log, which is what lets you read "the Knight
        /// with the teal ring hit you" off the log without cross-referencing a roster.
        /// </summary>
        public static Color PlayerColor(int actorNumber)
        {
            float hue = Mathf.Repeat(actorNumber * 0.37f, 1f);
            Color c = Color.HSVToRGB(hue, 0.62f, 0.95f);
            c.a = 0.85f;
            return c;
        }

        /// <summary>
        /// A name in the log: bold, in the colour of that unit's ring. Nicknames are typed by
        /// players, so the name itself is not parsed - a nick of "&lt;size=300&gt;" is a nick,
        /// not an instruction to the log.
        ///
        /// The log is one string built on the host, so this cannot know who is reading it and
        /// colours everyone as others see them. <see cref="MarkYou"/> repaints the reader's own
        /// name on arrival, which only works because this is deterministic: the client rebuilds
        /// the exact string the host wrote and swaps it.
        /// </summary>
        public static string Name(int actorNumber, string nick)
        {
            return NameIn("#" + ColorUtility.ToHtmlStringRGB(PlayerColor(actorNumber)), nick);
        }

        /// <summary>Your own name in the log, in the gold of your own ring.</summary>
        public static string MarkYou(string log, int actorNumber, string nick)
        {
            if (string.IsNullOrEmpty(log) || string.IsNullOrEmpty(nick)) return log;
            return log.Replace(Name(actorNumber, nick), YourName(nick));
        }

        /// <summary>Your own name, in the gold of your own ring.</summary>
        public static string YourName(string nick)
        {
            return NameIn(You, nick);
        }

        static string NameIn(string hex, string nick)
        {
            return "<b><color=" + hex + "><noparse>" + nick + "</noparse></color></b>";
        }
    }
}
