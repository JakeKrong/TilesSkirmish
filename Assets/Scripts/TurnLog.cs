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
    /// </summary>
    public class TurnLog
    {
        const char Field = '';
        const char Pair = ':';
        const char Next = ',';
        const string Public = "*";

        readonly List<string> entries = new List<string>();
        readonly StringBuilder scratch = new StringBuilder();

        /// <summary>Seen by everyone.</summary>
        public void Everyone(string text)
        {
            entries.Add(Public + Field + Field + text);
        }

        /// <summary>Seen by whoever could see <paramref name="cell"/>, or is <paramref name="actor"/>.</summary>
        public void At(string text, int cell, int actor)
        {
            Add(text, null, cell, actor, -1, -1);
        }

        /// <summary>The same, with two witnesses - usually the two ends of a blow.</summary>
        public void At(string text, int cellA, int actorA, int cellB, int actorB)
        {
            Add(text, null, cellA, actorA, cellB, actorB);
        }

        /// <summary>
        /// Two witnesses, and a <paramref name="fallback"/> for everyone who was neither.
        /// </summary>
        public void AtOrElse(string text, string fallback, int cellA, int actorA, int cellB, int actorB)
        {
            Add(text, fallback, cellA, actorA, cellB, actorB);
        }

        void Add(string text, string fallback, int cellA, int actorA, int cellB, int actorB)
        {
            scratch.Length = 0;
            scratch.Append(cellA).Append(Pair).Append(actorA);
            if (cellB >= 0 || actorB >= 0)
                scratch.Append(Next).Append(cellB).Append(Pair).Append(actorB);
            scratch.Append(Field).Append(fallback ?? string.Empty).Append(Field).Append(text);
            entries.Add(scratch.ToString());
        }

        /// <summary>What travels in the turn payload: one string per line, witnesses attached.</summary>
        public string[] ToArray()
        {
            return entries.ToArray();
        }

        /// <summary>
        /// Asks whether this reader counts a witness: a tile and the unit on it, or -1 for either.
        /// </summary>
        public delegate bool Witnessed(int cell, int actor);

        /// <summary>
        /// The lines this reader keeps, joined for the log panel. Empty when none survive.
        /// </summary>
        public static string Read(string[] entries, Witnessed witnessed)
        {
            if (entries == null) return string.Empty;

            var sb = new StringBuilder();
            for (int i = 0; i < entries.Length; i++)
            {
                string entry = entries[i];
                int first = entry.IndexOf(Field);
                int second = first < 0 ? -1 : entry.IndexOf(Field, first + 1);
                if (second < 0) continue;

                string witnesses = entry.Substring(0, first);
                string fallback = entry.Substring(first + 1, second - first - 1);
                string text = entry.Substring(second + 1);

                string shown = witnesses == Public || AnyWitnessed(witnesses, witnessed) ? text : fallback;
                if (string.IsNullOrEmpty(shown)) continue;

                if (sb.Length > 0) sb.Append('\n');
                sb.Append(shown);
            }
            return sb.ToString();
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
}
