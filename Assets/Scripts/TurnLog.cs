using System.Collections.Generic;
using System.Text;

namespace TilesSkirmish
{
    /// <summary>
    /// One turn's battle log, as the host writes it and each client reads it.
    ///
    /// **The log obeys the fog.** It used to be one string built on the host and shown whole to
    /// every client, which made it a readout of the entire board: a player behind the woods read
    /// "Kim hits Sam for 8" and learned two positions they had never seen. So every line now says
    /// where it happened - the tiles it touched and who was on them - and each client keeps only the
    /// lines it could have watched. The host still writes one log for the room; the reading is local,
    /// like everything else the fog decides.
    ///
    /// A line is kept when any of its witnesses is one of these:
    ///
    /// - **the viewer themselves** - you always hear about your own blows, including one aimed into
    ///   ground you cannot see; "aim at anything, find out by firing" means firing tells you
    /// - **a tile the viewer could see** before or after the turn, when the unit on it is not hidden
    ///   from them. A hidden unit's tile tells an onlooker nothing, and a line that said otherwise
    ///   ("... is withering in the mist" over a tile you can see) would point straight at them
    ///
    /// A witness with no unit (-1) is the tile alone - the shroud closing over the tile a Rogue left
    /// is public to whoever sees that tile, even though the Rogue is not. A public line has no
    /// witnesses at all and is kept by everyone: the mist, the host changing, someone leaving.
    ///
    /// A line may also carry a fallback, shown instead when none of its witnesses count. Deaths use
    /// it: the alive counter already tells everyone someone fell, so hiding the line would conceal
    /// nothing and only make the counter a mystery - but who did it stays with those who saw it.
    ///
    /// **Lines are grouped by <see cref="LogKind"/>, not written order.** The resolver writes as it
    /// goes - guards, moves, blows, the mist, deaths - so a turn used to read as one interleaved
    /// stream, with a Fireball's cast, its damage and a stranger's step all jumbled together. Each
    /// line now says what kind it is, the host sorts them into that order before sending, and each
    /// reader heads every group it actually keeps. A line has to make sense on its own for this to
    /// work, since the line written before it may now be in another group - "It is blocked." had to
    /// become "Kim's Fireball is blocked."
    /// </summary>
    public class TurnLog
    {
        const char Field = '';
        const char Pair = ':';
        const char Next = ',';
        const string Public = "*";

        /// <summary>One list per <see cref="LogKind"/>, each in the order its lines were written.</summary>
        readonly List<string>[] groups =
        {
            new List<string>(), new List<string>(), new List<string>(), new List<string>(),
        };

        readonly StringBuilder scratch = new StringBuilder();

        /// <summary>Seen by everyone.</summary>
        public void Everyone(LogKind kind, string text)
        {
            groups[(int)kind].Add((int)kind + Field.ToString() + Public + Field + Field + text);
        }

        /// <summary>Seen by whoever could see <paramref name="cell"/>, or is <paramref name="actor"/>.</summary>
        public void At(LogKind kind, string text, int cell, int actor)
        {
            Add(kind, text, null, cell, actor, -1, -1);
        }

        /// <summary>The same, with two witnesses - usually the two ends of a blow.</summary>
        public void At(LogKind kind, string text, int cellA, int actorA, int cellB, int actorB)
        {
            Add(kind, text, null, cellA, actorA, cellB, actorB);
        }

        /// <summary>
        /// Two witnesses, and a <paramref name="fallback"/> for everyone who was neither.
        /// </summary>
        public void AtOrElse(LogKind kind, string text, string fallback, int cellA, int actorA, int cellB, int actorB)
        {
            Add(kind, text, fallback, cellA, actorA, cellB, actorB);
        }

        void Add(LogKind kind, string text, string fallback, int cellA, int actorA, int cellB, int actorB)
        {
            scratch.Length = 0;
            scratch.Append((int)kind).Append(Field);
            scratch.Append(cellA).Append(Pair).Append(actorA);
            if (cellB >= 0 || actorB >= 0)
                scratch.Append(Next).Append(cellB).Append(Pair).Append(actorB);
            scratch.Append(Field).Append(fallback ?? string.Empty).Append(Field).Append(text);
            groups[(int)kind].Add(scratch.ToString());
        }

        /// <summary>
        /// What travels in the turn payload: one string per line, witnesses attached, already in
        /// group order. Sorted here rather than by each reader, so the order is decided once and
        /// every client lays the turn out the same way.
        /// </summary>
        public string[] ToArray()
        {
            var all = new List<string>();
            for (int i = 0; i < groups.Length; i++) all.AddRange(groups[i]);
            return all.ToArray();
        }

        /// <summary>
        /// Asks whether this reader counts a witness: a tile and the unit on it, or -1 for either.
        /// </summary>
        public delegate bool Witnessed(int cell, int actor);

        /// <summary>
        /// The lines this reader keeps, joined for the log panel with a heading over each group that
        /// has any. Empty when none survive.
        ///
        /// Headings are added here rather than written by the host because only the reader knows
        /// which groups it gets to see. A heading sent with the lines would sit over nothing for
        /// every player whose fog had filtered its whole group away - and "ACTIONS" over an empty
        /// space says actions were taken that you are not being shown.
        /// </summary>
        public static string Read(string[] entries, Witnessed witnessed)
        {
            if (entries == null) return string.Empty;

            var sb = new StringBuilder();
            int group = -1;
            for (int i = 0; i < entries.Length; i++)
            {
                string entry = entries[i];
                int kindEnd = entry.IndexOf(Field);
                int first = kindEnd < 0 ? -1 : entry.IndexOf(Field, kindEnd + 1);
                int second = first < 0 ? -1 : entry.IndexOf(Field, first + 1);
                if (second < 0) continue;

                int kind;
                if (!int.TryParse(entry.Substring(0, kindEnd), out kind)) continue;

                string witnesses = entry.Substring(kindEnd + 1, first - kindEnd - 1);
                string fallback = entry.Substring(first + 1, second - first - 1);
                string text = entry.Substring(second + 1);

                string shown = witnesses == Public || AnyWitnessed(witnesses, witnessed) ? text : fallback;
                if (string.IsNullOrEmpty(shown)) continue;

                if (kind != group)
                {
                    group = kind;
                    if (sb.Length > 0) sb.Append('\n');
                    sb.Append(Heading((LogKind)kind));
                }

                sb.Append('\n');
                sb.Append(shown);
            }
            return sb.ToString();
        }

        /// <summary>
        /// A group's heading: small, spaced capitals in the wording grey, so it reads as a label
        /// over the lines under it rather than as one of them.
        /// </summary>
        static string Heading(LogKind kind)
        {
            string name;
            switch (kind)
            {
                case LogKind.Field: name = "ENVIRONMENT"; break;
                case LogKind.Action: name = "ACTIONS"; break;
                case LogKind.Effect: name = "EFFECTS"; break;
                default: name = "FALLEN"; break;
            }
            return Ink.Tint(Ink.Mute, "<size=78%><cspace=0.12em>" + name + "</cspace></size>");
        }

        static bool AnyWitnessed(string witnesses, Witnessed witnessed)
        {
            string[] pairs = witnesses.Split(Next);
            for (int i = 0; i < pairs.Length; i++)
            {
                int at = pairs[i].IndexOf(Pair);
                if (at < 0) continue;

                int cell, actor;
                if (!int.TryParse(pairs[i].Substring(0, at), out cell)) continue;
                if (!int.TryParse(pairs[i].Substring(at + 1), out actor)) continue;
                if (witnessed(cell, actor)) return true;
            }
            return false;
        }
    }

    /// <summary>
    /// Which group a log line belongs in. The panel shows a turn in this order rather than in the
    /// order the resolver wrote it: the world first, then what everyone did, then what it cost,
    /// then who it cost everything.
    /// </summary>
    public enum LogKind : byte
    {
        /// <summary>The mist closing, stirring and biting; the host changing; someone leaving.</summary>
        Field = 0,

        /// <summary>What each fighter did: steps, attacks, skills used, and tiles fought over.</summary>
        Action = 1,

        /// <summary>What it caused: damage, shelter, shoves, hiding and being found, birds downed.</summary>
        Effect = 2,

        /// <summary>Who fell, and the birds that fell with them.</summary>
        Fallen = 3,
    }
}
