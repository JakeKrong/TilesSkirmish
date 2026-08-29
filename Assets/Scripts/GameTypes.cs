using UnityEngine;

namespace TileRhythm
{
    public enum TerrainType : byte { Plain = 0, Forest = 1, Rock = 2, Water = 3, Ruins = 4 }

    public enum UnitClass : byte { Knight = 0, Archer = 1, Mage = 2, Rogue = 3 }

    public enum OrderType : byte { Wait = 0, Move = 1, Attack = 2, Skill = 3 }

    public enum MatchPhase : byte { Waiting = 0, Planning = 1, Resolving = 2, Finished = 3 }

    /// <summary>Which artwork a unit shows. Sprites are stored flat: class * PoseCount + pose.</summary>
    public enum UnitPose : byte { Idle = 0, Attack = 1, Guard = 2 }

    public enum SkillKind : byte { SelfGuard = 0, AreaBlast = 1, Teleport = 2 }

    /// <summary>Photon custom event codes. Must stay within 0..199.</summary>
    public static class NetEvent
    {
        public const byte RequestStart = 11;
        public const byte MatchState = 12;
        public const byte SubmitOrder = 13;
        public const byte TickResult = 14;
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

        /// <summary>Which pose an action reads as once the tick resolves.</summary>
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

        public static string Describe(TerrainType t)
        {
            return Name(t) + " - " + Traits(t);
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

        public static string Traits(TerrainType t)
        {
            switch (t)
            {
                case TerrainType.Forest: return "Blocks line of sight\n30% cover\nPassable";
                case TerrainType.Rock: return "Blocks line of sight\nImpassable";
                case TerrainType.Water: return "You can see over it\nImpassable";
                case TerrainType.Ruins: return "50% cover\nPassable";
                default: return "No cover\nPassable";
            }
        }
    }

    /// <summary>
    /// Battle-log colours. The log is a plain string that travels inside the tick payload and lands
    /// in a legacy uGUI Text, which parses rich-text tags, so the markup is applied at the source and
    /// every client renders the same line the same way.
    /// </summary>
    public static class LogInk
    {
        /// <summary>The mist actually moving. The loudest thing the log ever says.</summary>
        public const string Zone = "#FFB13C";

        /// <summary>One resolution of warning before it moves.</summary>
        public const string ZoneWarn = "#E8C46A";

        /// <summary>Someone stood in the mist and paid for it.</summary>
        public const string Wither = "#FF6B5A";

        public static string Tint(string hex, string body)
        {
            return "<color=" + hex + ">" + body + "</color>";
        }

        public static string Loud(string hex, string body)
        {
            return "<color=" + hex + "><b>" + body + "</b></color>";
        }
    }
}
