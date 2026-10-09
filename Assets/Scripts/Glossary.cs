using System.Collections.Generic;

namespace TilesSkirmish
{
    /// <summary>
    /// The small pictures and underlined words a description is built from, and what each one
    /// says when it is pointed at.
    ///
    /// A skill's row used to spell everything out - "Damage 11   Range 4   Area cross, 5 tiles",
    /// then a sentence per rule - and a sheet of four such rows was a page of prose nobody read
    /// twice. The figures are icons now and a rule with a name is the name, underlined; the
    /// sentence it replaced is here, shown when the word is hovered or held (<see cref="GlossaryTip"/>).
    ///
    /// Both are TextMeshPro links. The link's id is all a text carries, so what an id means is
    /// kept here: fixed for an icon, and written down as the description is generated for a term,
    /// whose explanation quotes the skill's own numbers. That keeps the rule the rest of the
    /// descriptions follow - nothing here is authored beside the number it describes.
    /// </summary>
    public static class Glossary
    {
        /// <summary>The TMP sprite asset the icons are cut from, found by name under Resources/Sprite Assets.</summary>
        public const string Sheet = "Glyphs";

        public const string Damage = "damage";
        public const string Range = "range";
        public const string Area = "area";
        public const string Cooldown = "cooldown";
        public const string Cover = "cover";
        public const string Sight = "sight";
        public const string Move = "move";
        public const string Health = "hp";
        public const string Strength = "strength";

        /// <summary>
        /// How many turns a thing lasts once it has begun: ground left burning, a hiding, a skill
        /// still cooling. The hourglass, where <see cref="Cooldown"/> is the clock - this is a
        /// count that is running down or will, and that is how long a skill takes to come back,
        /// the figure on its sheet. One picture for both would leave the reader to work out
        /// which from the sentence round it.
        /// </summary>
        public const string Duration = "duration";

        /// <summary>The icons, in the order they sit on the sheet. The editor's sheet builder reads this.</summary>
        public static readonly string[] Icons =
        {
            Damage, Range, Area, Cooldown, Cover, Sight, Move, Health, Strength, Duration,
        };

        const string StatPrefix = "stat:";
        const string ShapePrefix = "shape:";

        struct Entry
        {
            public string Title, Body;
        }

        static readonly Dictionary<string, Entry> terms = new Dictionary<string, Entry>();

        /// <summary>An icon on its own, in the text's current colour, naming itself when pointed at.</summary>
        public static string Icon(string icon, string meaning = null)
        {
            return "<link=\"" + StatPrefix + (meaning ?? icon) + "\">" + Sprite(icon) + "</link>";
        }

        /// <summary>
        /// An icon and the figure it labels, as one thing to point at. <paramref name="meaning"/>
        /// is given when one picture stands for two things - the eye is how far a fighter sees on
        /// their sheet and the ground a skill reveals on a skill's.
        /// </summary>
        public static string Stat(string icon, string colour, string value, string meaning = null)
        {
            return "<link=\"" + StatPrefix + (meaning ?? icon) + "\">" + Ink.Tint(colour, Sprite(icon))
                   + Gap + Ink.Loud(colour, value) + "</link>";
        }

        /// <summary>
        /// An icon and an underlined shape beside it. Two links rather than one because a link
        /// cannot hold another, and the shape is the one with a picture to show.
        /// </summary>
        public static string Stat(string icon, string colour, string label, string shape, int size, string meaning = null)
        {
            return Ink.Tint(colour, Icon(icon, meaning)) + Gap
                   // The colour goes outside the underline: TMP draws a rule in whatever colour was in
                   // force where it opened, and opened first it came out in the row's amber or grey.
                   + "<link=\"" + ShapePrefix + shape + ":" + size + "\">" + Ink.Loud(colour, "<u>" + label + "</u>") + "</link>";
        }

        /// <summary>A named rule, underlined, with the sentence it stands for kept for whoever asks.</summary>
        public static string Term(string id, string label, string title, string body)
        {
            terms[id] = new Entry { Title = title, Body = body };
            return "<link=\"" + id + "\"><u>" + label + "</u></link>";
        }

        const string Gap = "<space=0.2em>";

        static string Sprite(string icon)
        {
            return "<sprite=\"" + Sheet + "\" name=\"" + icon + "\" tint=1>";
        }

        public const string Round = "round", Cross = "cross", Line = "line", Sweep = "sweep";

        /// <summary>
        /// The sweep again, aimed at a corner. Not a shape a description names - nothing links to
        /// it - but the second picture the sweep's own pop-up draws: aimed straight the three
        /// tiles are a wall, aimed at a corner they wrap it, and one picture of the first left
        /// the second to be found out on the board.
        /// </summary>
        public const string SweepCorner = "sweepcorner";

        /// <summary>
        /// What a link says when pointed at: a name, a line under it, and for a shape the shape
        /// itself and how big to draw it. False for an id nothing was ever written down for.
        /// </summary>
        public static bool Lookup(string id, out string title, out string body, out string shape, out int size)
        {
            title = body = shape = null;
            size = 0;
            if (string.IsNullOrEmpty(id)) return false;

            if (id.StartsWith(ShapePrefix))
            {
                string[] parts = id.Split(':');
                if (parts.Length < 3 || !int.TryParse(parts[2], out size)) return false;
                shape = parts[1];
                return DescribeShape(shape, size, out title, out body);
            }

            if (id.StartsWith(StatPrefix)) return DescribeStat(id.Substring(StatPrefix.Length), out title, out body);

            Entry entry;
            if (!terms.TryGetValue(id, out entry)) return false;
            title = entry.Title;
            body = entry.Body;
            return true;
        }

        static bool DescribeStat(string stat, out string title, out string body)
        {
            body = null;
            switch (stat)
            {
                case Damage: title = "Damage"; body = "Health it takes off whoever it strikes."; return true;
                case Range: title = "Range"; body = "How many tiles away it can be aimed."; return true;
                case Area: title = "Area"; body = "The ground it covers."; return true;
                case Cooldown: title = "Cooldown"; body = "Turns before it can be used again."; return true;
                case Duration: title = "Duration"; body = "How many turns it lasts."; return true;
                case Cover: title = "Cover"; body = "What a shot loses crossing this tile or ending on it."; return true;
                case Sight: title = "Sight"; body = "How many tiles they can see."; return true;
                case Move: title = "Movement"; body = "How many tiles it carries you."; return true;
                case Health: title = "Health"; return true;
                case Strength: title = "Strength"; body = "Who wins a tile two fighters step into."; return true;
                case Watch: title = "Grants vision"; body = "Ground it shows you, through fog."; return true;
                case SeenThrough: title = "Line of sight"; body = "Whether you can see past this tile."; return true;
                case Footing: title = "Footing"; body = "Whether a fighter can stand on this tile."; return true;
                default: title = null; return false;
            }
        }

        /// <summary>
        /// The eye, on a skill: vision it grants rather than a fighter's own sight. "Grants
        /// vision" and not "Lights", which is what the bolt does to get there and said nothing of
        /// a bird - the two skills hand out the same thing, and their sentences name it the same way.
        /// </summary>
        public const string Watch = "watch";

        /// <summary>The eye, on a tile: whether it can be seen past.</summary>
        public const string SeenThrough = "seenthrough";

        /// <summary>The move arrows, on a tile: whether it can be stood on.</summary>
        public const string Footing = "footing";

        static bool DescribeShape(string shape, int size, out string title, out string body)
        {
            switch (shape)
            {
                case Cross:
                    title = "Cross";
                    body = Aimed("The tile you aim at") + " and the " + size * 4 + " straight out from it. No diagonals.";
                    return true;
                case Round:
                    title = "Radius " + size;
                    body = "Every tile within " + size + " of " + Aimed("the one you aim at") + ".";
                    return true;
                case Line:
                    title = "Line";
                    body = "The " + size + (size == 1 ? " tile" : " tiles") + " straight out from you, towards your aim.";
                    return true;
                case Sweep:
                    title = "Sweep";
                    body = Aimed("The tile you aim at") + " and the one either side of it - straight on, or round a corner.";
                    return true;
                default:
                    title = body = null;
                    return false;
            }
        }

        /// <summary>
        /// The words in a shape's sentence that mean the tile the order is given on, in the
        /// colour that tile is drawn in - in the picture under the sentence, and on the board.
        /// </summary>
        static string Aimed(string words) { return Ink.Loud(Ink.Aim, words); }

        /// <summary>
        /// Whether a shape covers the tile at <paramref name="dx"/>, <paramref name="dy"/> from the
        /// one it is drawn round - the aimed tile for an area, the caster for a line or a sweep,
        /// which are drawn heading right. Distance is the board's own measure
        /// (<see cref="BattleMap.Distance"/>), so a radius is cut at the corners here as it is there.
        /// </summary>
        public static bool Covers(string shape, int size, int dx, int dy)
        {
            int ax = dx < 0 ? -dx : dx, ay = dy < 0 ? -dy : dy;
            switch (shape)
            {
                case Cross: return (dx == 0 || dy == 0) && ax + ay <= size;
                case Round: return (ax > ay ? ax : ay) + (ax < ay ? ax : ay) / 2 <= size;
                case Line: return dy == 0 && dx >= 1 && dx <= size;
                case Sweep: return dx == 1 && ay <= 1;

                // The corner, and the two tiles of the ring either side of it.
                case SweepCorner: return dx >= 0 && dy >= 0 && dx <= 1 && dy <= 1 && dx + dy > 0;
                default: return false;
            }
        }

        /// <summary>
        /// Whether the tile at <paramref name="dx"/>, <paramref name="dy"/> is the one the order
        /// is given on, where a shape has one to show: the middle of an area, and the tile a
        /// sweep is swung at. A line has none - its picture is its whole length, and where along
        /// that the aim falls is the skill's range, which a shape does not know.
        /// </summary>
        public static bool AimedAt(string shape, int dx, int dy)
        {
            switch (shape)
            {
                case Cross:
                case Round: return dx == 0 && dy == 0;
                case Sweep: return dx == 1 && dy == 0;
                case SweepCorner: return dx == 1 && dy == 1;
                default: return false;
            }
        }

        /// <summary>Whether a shape is drawn out from the caster, who then gets a tile of their own in the picture.</summary>
        public static bool FromCaster(string shape) { return shape == Line || shape == Sweep || shape == SweepCorner; }

        /// <summary>
        /// The pictures a shape's pop-up draws, side by side. One for nearly everything; two for
        /// the sweep, because which three tiles it takes depends on where it is aimed.
        /// </summary>
        public static string[] Pictures(string shape)
        {
            return shape == Sweep ? SweepPictures : new[] { shape };
        }

        static readonly string[] SweepPictures = { Sweep, SweepCorner };
    }
}
