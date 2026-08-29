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

    public struct ClassDef
    {
        public string Name;
        public string Blurb;
        public int MaxHp;
        public int MoveRange;
        public int AttackRange;
        public int AttackDamage;
        public int Vision;
        public SkillKind Skill;
        public string SkillName;
        public string SkillText;
        public int SkillRange;
        public int SkillRadius;
        public int SkillDamage;
        public int SkillCooldown;
        public Color Tint;
    }

    public static class ClassLibrary
    {
        public static readonly ClassDef[] All =
        {
            new ClassDef
            {
                Name = "Knight", Blurb = "Heavy plate. Holds ground.",
                MaxHp = 34, MoveRange = 1, AttackRange = 1, AttackDamage = 11, Vision = 4,
                Skill = SkillKind.SelfGuard, SkillName = "Shield Wall",
                SkillText = "Halve all damage taken this tick.",
                SkillRange = 0, SkillRadius = 0, SkillDamage = 0, SkillCooldown = 3,
                Tint = new Color(0.72f, 0.75f, 0.82f),
            },
            new ClassDef
            {
                Name = "Archer", Blurb = "Long sight, longer reach.",
                MaxHp = 22, MoveRange = 1, AttackRange = 4, AttackDamage = 8, Vision = 7,
                Skill = SkillKind.AreaBlast, SkillName = "Volley",
                SkillText = "Arrow storm over a 3x3 area at range 5.",
                SkillRange = 5, SkillRadius = 1, SkillDamage = 6, SkillCooldown = 3,
                Tint = new Color(0.45f, 0.72f, 0.40f),
            },
            new ClassDef
            {
                Name = "Mage", Blurb = "Frail, but cover will not save you.",
                MaxHp = 20, MoveRange = 1, AttackRange = 2, AttackDamage = 7, Vision = 5,
                Skill = SkillKind.AreaBlast, SkillName = "Fireball",
                SkillText = "3x3 blast at range 4. Ignores cover.",
                SkillRange = 4, SkillRadius = 1, SkillDamage = 11, SkillCooldown = 4,
                Tint = new Color(0.72f, 0.45f, 0.82f),
            },
            new ClassDef
            {
                Name = "Rogue", Blurb = "Fast. Hits hardest, dies fastest.",
                MaxHp = 24, MoveRange = 2, AttackRange = 1, AttackDamage = 13, Vision = 5,
                Skill = SkillKind.Teleport, SkillName = "Shadowstep",
                SkillText = "Blink up to 4 tiles, through anything.",
                SkillRange = 4, SkillRadius = 0, SkillDamage = 0, SkillCooldown = 3,
                Tint = new Color(0.85f, 0.55f, 0.35f),
            },
        };

        public const int Count = 4;
        public const int PoseCount = 3;

        public static ClassDef Get(UnitClass unitClass)
        {
            return All[Mathf.Clamp((int)unitClass, 0, All.Length - 1)];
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
