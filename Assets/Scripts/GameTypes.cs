using UnityEngine;

namespace TilesSkirmish
{
    public enum TerrainType : byte { Plain = 0, Forest = 1, Rock = 2, Water = 3, Ruins = 4 }

    public enum UnitClass : byte { Knight = 0, Archer = 1, Mage = 2, Rogue = 3 }

    public enum OrderType : byte { Wait = 0, Move = 1, Attack = 2, Skill = 3 }

    public enum MatchPhase : byte { Waiting = 0, Planning = 1, Resolving = 2, Finished = 3 }

    /// <summary>Which artwork a unit shows. The sprite itself lives on the class asset.</summary>
    public enum UnitPose : byte { Idle = 0, Attack = 1, Guard = 2 }

    public enum SkillKind : byte { SelfGuard = 0, AreaBlast = 1, Teleport = 2 }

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
        public int Cooldown;
        public bool Guarding;
    }

    /// <summary>
    /// Reads the per-class assets in Assets/Resources/Classes and indexes them by
    /// <see cref="ClassDef.Id"/>. The lookup is keyed on that field rather than on load order,
    /// which Resources.LoadAll does not guarantee.
    /// </summary>
    public static class ClassLibrary
    {
        public const int Count = 4;
        public const int PoseCount = 3;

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
            fallback.SkillName = "None";
            fallback.SkillText = string.Empty;
            fallback.SkillCooldown = 99;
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
            if (action != OrderType.Skill) return UnitPose.Idle;

            SkillKind kind = Get(unitClass).Skill;
            if (kind == SkillKind.SelfGuard) return UnitPose.Guard;
            if (kind == SkillKind.AreaBlast) return UnitPose.Attack;
            return UnitPose.Idle;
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

        /// <summary>Percentage of incoming damage removed while standing here.</summary>
        public static int CoverPercent(TerrainType t)
        {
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

        // The trait list the inspector shows used to be a hand-written sentence per terrain type
        // here, in parallel with the predicates above - two places to change every rule. BattleHUD
        // now builds it straight from IsPassable, BlocksVision and CoverPercent.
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
    }
}
