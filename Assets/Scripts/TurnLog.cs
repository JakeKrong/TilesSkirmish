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
    /// - **the viewer themselves** - you always hear about what you did and what was done to you
    /// - **a tile the viewer could see** before or after the turn, when the unit on it is not hidden
    ///   from them. A hidden unit's tile tells an onlooker nothing, and a line that said otherwise
    ///   ("... is withering in the mist" over a tile you can see) would point straight at them
    ///
    /// A witness with no unit (-1) is the tile alone - the shroud closing over the tile a Rogue left
    /// is public to whoever sees that tile, even though the Rogue is not. A public line has no
    /// witnesses at all and is kept by everyone: the mist, the host changing, someone leaving.
    ///
    /// **A blow is witnessed where it lands, and names its thrower only to those who can see
    /// them** (<see cref="Landed(LogKind,string,string,int,int,int,int)"/>). The thrower is not a
    /// witness of the landing: a shot into ground you cannot see is a gamble, and a log that
    /// reported what it found would settle the gamble for you - for an onlooker watching you fire
    /// into the fog as much as for you. And a reader who sees the blow land but not who threw it
    /// reads the line without the name - "A Volley out of the fog scorches Sam for 7" - since a
    /// name is as good as a position when there are four people on the board.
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
        const int Fields = 6;
        static readonly char[] Separator = { Field };

        /// <summary>One list per <see cref="LogKind"/>, each in the order its lines were written.</summary>
        readonly List<string>[] groups =
        {
            new List<string>(), new List<string>(), new List<string>(), new List<string>(),
        };

        readonly StringBuilder scratch = new StringBuilder();

        /// <summary>Seen by everyone.</summary>
        public void Everyone(LogKind kind, string text)
        {
            groups[(int)kind].Add((int)kind + Field.ToString() + Public + Field + Field + Field + Field + text);
        }

        /// <summary>Seen by whoever could see <paramref name="cell"/>, or is <paramref name="actor"/>.</summary>
        public void At(LogKind kind, string text, int cell, int actor)
        {
            Add(kind, text, null, null, cell, actor, -1, -1, -1, -1);
        }

        /// <summary>The same, with two witnesses - usually where something started and ended.</summary>
        public void At(LogKind kind, string text, int cellA, int actorA, int cellB, int actorB)
        {
            Add(kind, text, null, null, cellA, actorA, cellB, actorB, -1, -1);
        }

        /// <summary>
        /// A blow: seen by whoever could see it land on <paramref name="cell"/>, or is the
        /// <paramref name="actor"/> it landed on. Those who can also see the thrower - standing on
        /// <paramref name="byCell"/>, or being <paramref name="byActor"/> - read
        /// <paramref name="text"/>; the rest read <paramref name="unnamed"/>, which must not name them.
        /// </summary>
        public void Landed(LogKind kind, string text, string unnamed, int cell, int actor, int byCell, int byActor)
        {
            Add(kind, text, unnamed, null, cell, actor, -1, -1, byCell, byActor);
        }

        /// <summary>The same, landing on two witnesses - a fighter struck on one tile and thrown to another.</summary>
        public void Landed(LogKind kind, string text, string unnamed,
            int cellA, int actorA, int cellB, int actorB, int byCell, int byActor)
        {
            Add(kind, text, unnamed, null, cellA, actorA, cellB, actorB, byCell, byActor);
        }

        /// <summary>
        /// <see cref="Landed(LogKind,string,string,int,int,int,int)"/>, and a
        /// <paramref name="fallback"/> for everyone who could not see it land.
        /// </summary>
        public void LandedOrElse(LogKind kind, string text, string unnamed, string fallback,
            int cell, int actor, int byCell, int byActor)
        {
            Add(kind, text, unnamed, fallback, cell, actor, -1, -1, byCell, byActor);
        }

        void Add(LogKind kind, string text, string unnamed, string fallback,
            int cellA, int actorA, int cellB, int actorB, int byCell, int byActor)
        {
            scratch.Length = 0;
            scratch.Append((int)kind).Append(Field);
            scratch.Append(cellA).Append(Pair).Append(actorA);
            if (cellB >= 0 || actorB >= 0)
                scratch.Append(Next).Append(cellB).Append(Pair).Append(actorB);
            scratch.Append(Field);
            if (byCell >= 0 || byActor >= 0)
                scratch.Append(byCell).Append(Pair).Append(byActor);
            scratch.Append(Field).Append(fallback ?? string.Empty);
            scratch.Append(Field).Append(unnamed ?? string.Empty);
            scratch.Append(Field).Append(text);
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
                // kind, witnesses, thrower, fallback, unnamed, text - the text last, so it is the
                // one field free to hold anything at all.
                string[] fields = entries[i].Split(Separator, Fields);
                if (fields.Length < Fields) continue;

                int kind;
                if (!int.TryParse(fields[0], out kind)) continue;

                string witnesses = fields[1], thrower = fields[2];

                string shown;
                if (witnesses != Public && !AnyWitnessed(witnesses, witnessed))
                    shown = fields[3];
                else if (thrower.Length == 0 || AnyWitnessed(thrower, witnessed))
                    shown = fields[5];
                else
                    shown = fields[4];

                if (string.IsNullOrEmpty(shown)) continue;

                if (kind != group)
                {
                    group = kind;
                    if (sb.Length > 0) sb.Append('\n').Append(Rule).Append('\n');
                    sb.Append(Heading((LogKind)kind));
                }

                sb.Append('\n');
                sb.Append(shown);
            }
            return sb.ToString();
        }

        /// <summary>
        /// The hairline between two groups, so where one stops and the next starts is seen rather
        /// than read - the heading alone is small grey capitals, and in a busy turn it sank into
        /// the lines around it.
        ///
        /// Drawn out of text because the log is one TMP string, and drawn as a <c>mark</c> rather
        /// than as glyphs. A run of em dashes was tried first: at this size a dash is about a pixel
        /// tall, so depending on where its line fell on the pixel grid the SDF drew it, greyed it or
        /// lost it, and the same turn showed some separators and not others. A mark is a solid quad,
        /// and the negative padding squeezes it down to a hairline. Two orderings matter: the
        /// characters under it are at alpha 1, not 0, because TMP skips a fully transparent glyph
        /// and its mark with it; and the mark opens *before* the alpha drops, because it takes the
        /// alpha in force when it opens.
        ///
        /// A mark runs from its first character to its last, so it is two characters with the
        /// second pinned at <c>pos=97%</c>: the rule spans whatever width the log is laid out in,
        /// the mobile drawer included. A fixed run of characters stopped three-quarters of the way
        /// across and separated nothing; 99% and 100% push the end character over the edge and
        /// wrap it onto a line of its own. Half size, so the rule costs half a line, and dropped a
        /// little, because a half-height line sits its middle high and the rule hugged the text
        /// above it.
        /// </summary>
        const string Rule = "<size=50%><voffset=-0.4em><mark=#9AA0AB66 padding=\"0,0,-25,-25\"><alpha=#01>x<pos=97%>x"
                            + "<alpha=#FF></mark></voffset></size>";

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
