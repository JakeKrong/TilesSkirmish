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
    ///
    /// <see cref="Parry"/> is a guard answering a blow - the shield punched out at whoever struck
    /// it. No order asks for it: the view shows it on the beat a Riposte lands, and a class with
    /// no such art goes on standing behind its guard.
    /// </summary>
    public enum UnitPose : byte { Idle = 0, Attack = 1, Guard = 2, Cast = 3, Parry = 4 }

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

        [Tooltip("How far it reaches. Dash and Teleport read this as a move distance.")]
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
                    default: return SoundCue.Blade;
                }
            }
        }

        /// <summary>
        /// How cover works against it, as a named rule: empty for an ordinary shot, which is the
        /// case that needs no explaining. Derived from the rule rather than authored, so a skill
        /// that stops piercing cover stops claiming to.
        /// </summary>
        public string CoverClause(bool spelled = false)
        {
            if (Cover == CoverRule.Ignored)
                return Rule("ignorescover", "Ignores cover", "Ignores cover",
                    "Woods and ruins take nothing off it. A crag in the way still stops it.", spelled);
            if (Cover == CoverRule.FromAbove)
                return Rule("fromabove", "Falls from above", "Falls from above",
                    "Only cover on the tile it lands on counts. Nothing in between does.", spelled);
            return string.Empty;
        }

        /// <summary>
        /// What the shove does, derived from the number for the reason <see cref="CoverClause"/>
        /// is: a skill whose shove is tuned to nothing must stop promising one. The caveat is in
        /// what the word stands for because it is the whole skill in practice - a blow that only
        /// sometimes moves you is one you have to look at the ground to predict.
        /// </summary>
        public string ShoveClause(bool spelled = false)
        {
            if (Shove <= 0) return string.Empty;

            return Rule("knockback" + Shove, "Knocks them back", "Knockback",
                "Driven " + Shove + (Shove == 1 ? " tile" : " tiles")
                + " straight away from you, if the ground behind is open and empty.", spelled,
                string.Empty, " " + Shove + (Shove == 1 ? " tile." : " tiles."));
        }

        /// <summary>Whether this skill leaves burning ground behind it. Both numbers have to be set for it to.</summary>
        public bool Burns { get { return Kind == SkillKind.AreaBlast && Linger > 0 && LingerDamage > 0; } }

        /// <summary>
        /// What the fire left behind does, from the two numbers that decide it - derived for the
        /// reason the others are: a skill tuned to leave nothing must stop promising a fire.
        /// </summary>
        public string LingerClause(bool spelled = false)
        {
            if (!Burns) return string.Empty;

            string lasts = Lasts(Linger);
            return Rule("burning" + Linger + "-" + LingerDamage, spelled ? "Burning ground" : "burning",
                "Burning ground",
                (spelled ? "Lasts " + lasts + " after the blast. " : string.Empty)
                + Ink.Loud(Ink.Bad, LingerDamage.ToString()) + " to any enemy who ends a turn in it.", spelled,
                "Leaves the ground ", " for " + lasts + ".");
        }

        /// <summary>
        /// What a guard turns back on whoever strikes it from the next tile. Empty for a guard that only absorbs.
        ///
        /// The name is all the skill's own sentence says of it; that it is a counterattack, and
        /// what it costs whom, is what the name stands for. "A blow struck from the next tile
        /// costs whoever struck it" was that rule put exactly and read as a tax, not as the guard
        /// hitting back.
        /// </summary>
        public string RiposteClause(bool spelled = false)
        {
            if (Kind != SkillKind.SelfGuard || Riposte <= 0) return string.Empty;

            return Rule("riposte" + Riposte, "Riposte", "Riposte",
                "A counterattack while the guard is up: whoever strikes you from the next tile takes "
                + Ink.Loud(Ink.Bad, Riposte.ToString()) + ".", spelled);
        }

        /// <summary>
        /// What a Vanish gives: the hiding as a named thing, and how long it lasts. The length is
        /// the resolver's own constant, for the reason every clause here is derived - the skill's
        /// authored sentence used to say "3 turns" itself, and would have gone on saying it.
        /// </summary>
        public string VanishClause(bool spelled = false)
        {
            if (Kind != SkillKind.Vanish) return string.Empty;

            string lasts = Lasts(MatchController.VanishTurns);
            return Rule("invisibility", "Invisibility", "Invisibility",
                (spelled ? "Lasts " + lasts + ". " : string.Empty)
                + "Enemies cannot see you, or tell your tile from an empty one. "
                + "Ends when you strike or are struck.", spelled,
                string.Empty, " for " + lasts + ".");
        }

        /// <summary>A length in turns, as the hourglass and a number.</summary>
        static string Lasts(int turns)
        {
            return Glossary.Stat(Glossary.Duration, Ink.Cool, turns.ToString());
        }

        /// <summary>
        /// A named rule as it stands in a description. Underlined, with its sentence kept in the
        /// <see cref="Glossary"/> for whoever points at it - or, <paramref name="spelled"/>, with
        /// the sentence written straight after it, for a panel that is itself what you get by
        /// pointing and so has no way to be asked a second question.
        ///
        /// <paramref name="lead"/> and <paramref name="tail"/> are the rest of the sentence the
        /// name sits in. A row of bare names - "Burns 2 turns. Ignores cover." - was tried, and
        /// read as a list of tags rather than as what the skill does.
        /// </summary>
        static string Rule(string id, string label, string title, string body, bool spelled,
            string lead = "", string tail = ".")
        {
            if (spelled) return Ink.Loud(Ink.Warn, label) + Ink.Tint(Ink.Mute, " - " + body);
            return Ink.Tint(Ink.Mute, lead) + Ink.Loud(Ink.Warn, Glossary.Term(id, label, title, body))
                   + Ink.Tint(Ink.Mute, tail);
        }

        /// <summary>
        /// The skill's numbers as icons in a fixed order - damage, reach, area, cooldown - so every
        /// skill is read the same way. A readout the skill does not have is left out rather than
        /// shown as a dash.
        ///
        /// It was a sentence per skill kind once ("6 damage to a 3x3 area at range 4"), which put
        /// the numbers in a different place in every description, and then a row of labelled
        /// figures ("Damage 6   Range 4   Area 3x3"), which was most of a line of words to say
        /// three numbers. Generated rather than authored for the reason the attack row is: the
        /// numbers are what a balance pass moves, and prose that quoted them went stale the first
        /// time one did - Volley's text still said "range 5" after its range changed.
        /// </summary>
        public string Summary(string separator = "   ")
        {
            var parts = new System.Collections.Generic.List<string>(4);

            if (Damage > 0) parts.Add(Glossary.Stat(Glossary.Damage, Ink.Bad, Damage.ToString()));

            // A bolt reaches anywhere, which is a range worth stating; a guard reaches nowhere.
            // The kinds that go somewhere say how far they carry you, which is not a range.
            if (Kind == SkillKind.Bolt)
                parts.Add(Glossary.Stat(Glossary.Range, Ink.Cool, "anywhere"));
            else if (Kind == SkillKind.Dash || Kind == SkillKind.Teleport || Kind == SkillKind.Vanish)
            {
                if (Range > 0) parts.Add(Glossary.Stat(Glossary.Move, Ink.Cool, Range.ToString()));
            }
            else if (Kind != SkillKind.SelfGuard && Range > 0)
                parts.Add(ReachStat(Range));

            string area = AreaStat();
            if (area.Length > 0) parts.Add(area);

            if (Cooldown > 0) parts.Add(Glossary.Stat(Glossary.Cooldown, Ink.Warn, Cooldown.ToString()));

            return string.Join(separator, parts.ToArray());
        }

        /// <summary>
        /// A reach, for a skill or for the basic attack: the number, or the word for the one reach
        /// that has a word. "Range 1" made a sword read as a short bow.
        /// </summary>
        public static string ReachStat(int range)
        {
            return Glossary.Stat(Glossary.Range, Ink.Cool, range == 1 ? "Melee" : range.ToString());
        }

        /// <summary>
        /// The ground a skill covers. A true square is said as one; anything else is named,
        /// underlined, and drawn for whoever points at it - "radius 2" and "cross, 5 tiles" both
        /// asked the reader to work out a picture that could simply be shown.
        /// </summary>
        string AreaStat()
        {
            // A beam's shape is its length, and its length is its range unless it carries further.
            if (Kind == SkillKind.Beam)
            {
                int length = Radius > 0 ? Radius : Range;
                return Glossary.Stat(Glossary.Area, Ink.Cool, "line " + length, Glossary.Line, length);
            }

            if (Radius < 1) return string.Empty;

            // A bolt's radius is the ground it lights and a bird's the ground it watches, not
            // ground either strikes. Under the area's icon beside a damage figure it would read
            // as a blast.
            bool shown = Kind == SkillKind.Bolt || Kind == SkillKind.Scout;
            string icon = shown ? Glossary.Sight : Glossary.Area;
            string meaning = shown ? Glossary.Watch : null;

            if (Shape == AreaShape.Cross)
                return Glossary.Stat(icon, Ink.Cool, "cross", Glossary.Cross, Radius, meaning);

            // Up to radius 1 an area is a true square. Past that its corners are cut (see
            // BattleMap.Distance), and "5x5" would promise four tiles it does not cover.
            //
            // Sight is a radius at any size. A fighter's own is one number beside the same eye,
            // and "3x3" under it for the bolt was a second way of saying how far something sees.
            if (Radius >= 2 || shown)
                return Glossary.Stat(icon, Ink.Cool, "radius " + Radius, Glossary.Round, Radius, meaning);

            return Glossary.Stat(icon, Ink.Cool, "3x3", meaning);
        }

        /// <summary>
        /// Everything after the numbers: what the kind does with its range when that is not
        /// obvious, the authored <see cref="Text"/>, then the rules it carries by name. The
        /// authored text is left to say what the numbers cannot, and should not repeat them -
        /// but every skill has a sentence of it. Icons and names alone were tried: a row of
        /// figures says how much and how far, and nothing says what the thing *is*.
        ///
        /// <paramref name="spelled"/> writes each named rule out in full on a line of its own,
        /// for the battle inspector - see <see cref="Rule"/>.
        /// </summary>
        public string Details(bool spelled = false)
        {
            var parts = new System.Collections.Generic.List<string>(3);

            // Only the kinds whose "range" is a distance travelled rather than a distance reached
            // need saying; the rest are what the numbers already describe.
            if (Kind == SkillKind.Dash) parts.Add("Moves in a straight line.");
            else if (Kind == SkillKind.Teleport) parts.Add("Blinks there, through anything.");
            else if (Kind == SkillKind.Beam) parts.Add("Strikes everyone in the line.");

            string text = string.IsNullOrEmpty(Text) ? string.Empty : Text.Trim();

            // The vision a bolt grants runs out, and how soon is the resolver's number rather
            // than the sentence's: it said "for a moment", which is a length nobody can plan on.
            if (Kind == SkillKind.Bolt && text.Length > 0)
                text = text.TrimEnd('.') + " for " + Lasts(MatchController.RevealTurns) + ".";

            // What casting it gives the caster - a guard's riposte, a hiding. Part of what the
            // skill does, so it is said in the same breath, "... and gain Riposte.", rather than
            // as a rule tacked on after the full stop. No skill gives two.
            string gained = RiposteClause(spelled);
            if (gained.Length == 0) gained = VanishClause(spelled);

            if (gained.Length > 0 && text.Length > 0 && !spelled)
            {
                // A sentence that already turns on a comma takes one before the "and" as well.
                parts.Add(text.TrimEnd('.') + (text.IndexOf(',') >= 0 ? ", and gain " : " and gain ") + gained);
                gained = string.Empty;
            }
            else if (text.Length > 0) parts.Add(text);

            var rules = new System.Collections.Generic.List<string>(4);
            string shove = ShoveClause(spelled);
            if (shove.Length > 0) rules.Add(shove);

            string linger = LingerClause(spelled);
            if (linger.Length > 0) rules.Add(linger);

            if (gained.Length > 0) rules.Add(gained);

            string clause = CoverClause(spelled);
            if (clause.Length > 0) rules.Add(clause);

            string prose = string.Join(" ", parts.ToArray());
            if (rules.Count == 0) return prose;

            string named = string.Join(spelled ? "\n" : " ", rules.ToArray());
            return prose.Length > 0 ? prose + (spelled ? "\n" : " ") + named : named;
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

        /// <summary>Every order is in and the host has cut the planning window short: the turn it is for, and its new deadline.</summary>
        public const byte TurnCalledEarly = 16;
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
        /// turns that lasts. Wayward Bolt lights the tile it strikes and the ground round it, out
        /// to the skill's Radius; nothing else sets it.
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
        public const int PoseCount = 5;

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
                || skill.Kind == SkillKind.Beam) return UnitPose.Attack;
            return UnitPose.Idle;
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
        /// The tile's rules as three figures on one line - cover, sight, footing - in the colours
        /// the rest of the HUD uses: red is against you, amber is worth noticing, grey is the
        /// absence of either.
        ///
        /// Built from the predicates above rather than written per terrain, so a figure cannot
        /// drift from the rule it shows, and here rather than in BattleHUD because the tile
        /// inspector and the rules page both list it.
        ///
        /// It was a line per rule, and a different number of lines per terrain: two on open
        /// ground, three on woods, with "No cover" and "Passable" spelled out on nearly every tile
        /// of the board. The same three figures in the same three places can be read without
        /// reading, which is what a panel that changes under a moving pointer has to allow.
        ///
        /// Cover is amber rather than green or red because it is not for or against you until you
        /// know which side of it you are on: the same 30% helps when you are behind it and hurts
        /// when you are shooting through it.
        /// </summary>
        public static string Traits(TerrainType t, string separator = "   ")
        {
            int cover = CoverPercent(t);
            bool passable = IsPassable(t), blind = BlocksVision(t);

            return Glossary.Stat(Glossary.Cover, cover > 0 ? Ink.Warn : Ink.Mute, cover + "%")
                   + separator + Glossary.Stat(Glossary.Sight, blind ? Ink.Bad : Ink.Mute, blind ? "blocked" : "clear", Glossary.SeenThrough)
                   + separator + Glossary.Stat(Glossary.Move, passable ? Ink.Mute : Ink.Bad, passable ? "open" : "no", Glossary.Footing);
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
        /// red figure on it was a red mark on a red mark. It was a dark orange for a while, which
        /// separated from that outline in hue and then sank into it in brightness: over a
        /// highlighted tile the figure was the dimmest thing there. A pale amber is lighter than
        /// the tint, the terrain and the plate behind it, which is the whole job.
        ///
        /// Distinct from <see cref="Warn"/>, which is the same terrain described *neutrally* in the
        /// tile inspector, where cover is equally a thing to stand behind. It is only once you are
        /// pointing through it that it is unambiguously against you.
        /// </summary>
        public const string Cover = "#FFC56E";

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

        /// <summary>
        /// The tile an order is given on, where it strikes more than that tile: the middle of a
        /// blast, the tile a cleave is swung at. The reticle's own white, so the tile wearing the
        /// reticle on the board and the one picked out in a shape's picture are plainly the same
        /// tile - and the rest of what is struck keeps the order's colour beside it.
        /// </summary>
        public const string Aim = "#FFFFFF";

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
