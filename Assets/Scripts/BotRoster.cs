using Photon.Realtime;
using UnityEngine;
using Hashtable = ExitGames.Client.Photon.Hashtable;

namespace TilesSkirmish
{
    /// <summary>
    /// Bots seated in a hall. They are not Photon players - Photon has no such thing as a player
    /// with no connection - so the roster lives in one room property that every client reads, and
    /// the host plays every seat in it (see <see cref="BotBrain"/>).
    ///
    /// A room property rather than host-local state for the same reason the turn deadline is
    /// broadcast: the hall shows the roster to everyone, a rematch has to muster the same bots, and
    /// a host that is replaced mid-match must not take its bots with it.
    /// </summary>
    public static class BotRoster
    {
        /// <summary>
        /// One character per bot, the class id as a digit. A string rather than a byte[] because
        /// adding a bot is a compare-and-set on this value, and Photon compares strings by value.
        /// </summary>
        public const string RoomKey = "bots";

        /// <summary>
        /// Where bot actor numbers start. Photon numbers real actors upward from 1 within a room, and
        /// -1 already means "nobody" all over the simulation (no winner, the mist), so bots take a
        /// range neither will ever reach rather than negatives that collide with the sentinel.
        /// </summary>
        public const int ActorBase = 1000000;

        static readonly string[] Names =
        {
            "Aldric", "Brenna", "Cedric", "Isolde", "Garrick", "Maude", "Osric", "Rowena",
        };

        public static bool IsBot(int actor)
        {
            return actor >= ActorBase;
        }

        public static int ActorFor(int seat)
        {
            return ActorBase + seat;
        }

        /// <summary>Prefixed, so a log line says plainly that the thing hitting you is not a friend.</summary>
        public static string NickFor(int seat)
        {
            return "Bot " + Names[seat % Names.Length];
        }

        public static string Read(Room room)
        {
            object value;
            if (room != null && room.CustomProperties != null
                && room.CustomProperties.TryGetValue(RoomKey, out value) && value is string)
                return (string)value;
            return string.Empty;
        }

        /// <summary>
        /// Whether the muster seats a bot in every seat no player has taken. A room property like
        /// the roster, so the hall's checkbox reads the same for everyone in it.
        ///
        /// On unless it has been switched off, which is why a room that has never heard of the
        /// key fills: a hall of one used to be a hall that could not start until its only player
        /// found the Add a Bot button, and most first matches are a hall of one.
        /// </summary>
        public const string FillKey = "fill";

        public static bool Fills(Room room)
        {
            object value;
            if (room != null && room.CustomProperties != null
                && room.CustomProperties.TryGetValue(FillKey, out value) && value is bool)
                return (bool)value;
            return room != null;
        }

        /// <summary>
        /// Anyone in the hall may, as anyone may seat a bot. The last word wins; there is nothing
        /// to race.
        ///
        /// **Either way the roster seated by hand is emptied.** Ticking the box makes every bot
        /// in the hall one of the hall's own - a seat-filler that stands down for whoever arrives
        /// - so the ones seated by hand are not kept apart to come back later; and unticking it
        /// leaves a hall with no bots at all, to be seated by hand from nothing.
        /// </summary>
        public static void SetFill(Room room, bool on)
        {
            if (room != null) room.SetCustomProperties(new Hashtable { { FillKey, on }, { RoomKey, string.Empty } });
        }

        /// <summary>The seats in a hall, bots and players together. Photon's own cap moves - see <see cref="DoorFor"/>.</summary>
        public const int Seats = RoomCode.MaxPlayers;

        /// <summary>
        /// How many *players* the room should admit, which is what Photon's MaxPlayers counts.
        ///
        /// A bot the hall seated for itself is nobody's, and gives its seat to whoever walks in:
        /// filling, every seat is open to a player. A bot seated by hand was put there by someone
        /// who wanted it there, and Photon - which has never heard of bots - let people walk into
        /// a hall those bots had filled, to find at the muster that one of them had been stood
        /// down. So a seat taken by hand comes off what Photon will admit.
        /// </summary>
        public static int DoorFor(Room room)
        {
            if (room == null || Fills(room)) return Seats;
            return Mathf.Clamp(Seats - Read(room).Length, Mathf.Max(1, room.PlayerCount), Seats);
        }

        /// <summary>How many bots the muster will seat: every empty seat while filling, else the ones seated by hand.</summary>
        public static int Count(Room room)
        {
            if (room == null) return 0;
            return Fills(room) ? Mathf.Max(0, Seats - room.PlayerCount) : Read(room).Length;
        }

        /// <summary>
        /// The bots to muster, one class digit each. Seated by hand it is the room's roster as it
        /// stands. Filling, the classes are worked out here, each against the hall plus the bots
        /// already chosen, so eight seats come out as two of everything rather than as luck.
        ///
        /// Worked out, not rolled: a tie between classes is broken by the seat and the room's
        /// name, never by dice. The hall lists these bots before the muster, on every client, and
        /// a list that every screen rolled for itself would be eight different lists - none of
        /// them the one the host then seats. They do change as people come, go, or change class,
        /// which is the evening-out doing its job.
        /// </summary>
        public static string Muster(Room room)
        {
            if (!Fills(room)) return Read(room);

            int turn = 0;
            string name = room.Name ?? string.Empty;
            for (int i = 0; i < name.Length; i++) turn += name[i];

            string roster = string.Empty;
            for (int seats = Count(room); seats > 0; seats--)
                roster += (char)('0' + (int)PickClass(room, roster, turn + roster.Length));
            return roster;
        }

        public static UnitClass ClassAt(string roster, int seat)
        {
            int id = roster[seat] - '0';
            return (UnitClass)Mathf.Clamp(id, 0, ClassLibrary.Count - 1);
        }

        /// <summary>Humans and bots together - what "enough to muster" is counted against.</summary>
        public static int Combatants(Room room)
        {
            return room == null ? 0 : room.PlayerCount + Count(room);
        }

        /// <summary>
        /// A bot takes a seat a human could have had, so bots and players share the room's cap.
        /// A human arriving after the seats filled still gets in - Photon does not know about bots -
        /// and the muster drops bots from the end to make room (see MatchController.BeginMatch).
        /// </summary>
        public static bool CanAdd(Room room)
        {
            return room != null && !Fills(room) && Combatants(room) < Seats;
        }

        public static void Add(Room room)
        {
            if (!CanAdd(room)) return;

            string roster = Read(room);
            Write(room, roster, roster + (char)('0' + (int)PickClass(room, roster)));
        }

        public static void RemoveLast(Room room)
        {
            string roster = Read(room);
            if (roster.Length == 0) return;

            Write(room, roster, roster.Substring(0, roster.Length - 1));
        }

        /// <summary>
        /// Anyone in the hall may seat or unseat a bot, as anyone may call the muster. The expected
        /// value makes two clicks from two clients a compare-and-set: the second is refused rather
        /// than both writing the same "one more", which would seat one bot for two requests.
        /// </summary>
        static void Write(Room room, string was, string now)
        {
            var props = new Hashtable { { RoomKey, now } };

            // A room made before the key existed has nothing to compare against.
            object present;
            bool hasKey = room.CustomProperties != null && room.CustomProperties.TryGetValue(RoomKey, out present);

            if (hasKey) room.SetCustomProperties(props, new Hashtable { { RoomKey, was } });
            else room.SetCustomProperties(props);
        }

        /// <summary>
        /// The class the hall has least of, humans included, with ties broken at random. Four
        /// Knights against one player is a less interesting first match than one of everything.
        ///
        /// Only the public classes are rolled. A bot turning up as the secret one would hand it to
        /// anybody who filled a hall, which is the one way a hidden class stops being hidden - and
        /// the counting still spans every class, so a human who has unlocked it still tips the
        /// balance the bots are trying to even out.
        /// </summary>
        static UnitClass PickClass(Room room, string roster, int tieBreak = -1)
        {
            var counts = new int[ClassLibrary.Count];

            for (int i = 0; i < roster.Length; i++) counts[(int)ClassAt(roster, i)]++;

            foreach (Player player in room.Players.Values)
            {
                object value;
                if (player.CustomProperties != null && player.CustomProperties.TryGetValue("cls", out value)
                    && value is byte && (byte)value < ClassLibrary.Count)
                    counts[(byte)value]++;
            }

            int fewest = int.MaxValue;
            for (int i = 0; i < ClassLibrary.PublicCount && i < counts.Length; i++)
                fewest = Mathf.Min(fewest, counts[i]);

            int start = tieBreak >= 0 ? tieBreak % ClassLibrary.PublicCount : Random.Range(0, ClassLibrary.PublicCount);
            for (int step = 0; step < ClassLibrary.PublicCount; step++)
            {
                int id = (start + step) % ClassLibrary.PublicCount;
                if (counts[id] == fewest) return (UnitClass)id;
            }
            return UnitClass.Knight;
        }
    }
}
