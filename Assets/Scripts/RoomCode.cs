using Photon.Realtime;
using UnityEngine;

namespace TilesSkirmish
{
    /// <summary>
    /// Names for both kinds of room - numbered public halls, coded private rooms - and the one
    /// property that tells the two apart.
    /// </summary>
    public static class RoomCode
    {
        /// <summary>
        /// No I, O, 0 or 1: a code is read aloud and typed from a screenshot, and those four are the
        /// ones that get misread. 32 symbols over 5 places is 33 million codes - collisions are rare
        /// enough that retrying on the one that happens is simpler than reserving names.
        /// </summary>
        const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

        public const int Length = 5;

        /// <summary>Room size for both kinds. Four is the design target; eight is the ceiling.</summary>
        public const int MaxPlayers = 8;

        /// <summary>
        /// How far the public join walks before giving up. Eight halls of eight is far past anything
        /// a friends-first game will see; the cap only stops a misbehaving server looping forever.
        /// </summary>
        public const int MaxHalls = 8;

        /// <summary>
        /// Public halls are numbered rather than coded. The spaces are what keep the two namespaces
        /// apart: a typed code is letters and digits only, so it can never name a hall.
        /// </summary>
        public static string HallName(int number)
        {
            return "GREAT HALL " + number;
        }

        /// <summary>Custom room property marking a room that must never be matched at random.</summary>
        public const string PrivateKey = "priv";

        public static string Generate()
        {
            var chars = new char[Length];
            for (int i = 0; i < Length; i++) chars[i] = Alphabet[Random.Range(0, Alphabet.Length)];
            return new string(chars);
        }

        /// <summary>
        /// Upper-cases and strips anything that cannot be part of a code, so a pasted " abcde " or a
        /// lower-case entry still finds the room. Room names are case-sensitive on Photon's side.
        /// </summary>
        public static string Normalise(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return string.Empty;

            var builder = new System.Text.StringBuilder(Length);
            for (int i = 0; i < raw.Length && builder.Length < Length; i++)
            {
                char c = char.ToUpperInvariant(raw[i]);
                if (char.IsLetterOrDigit(c)) builder.Append(c);
            }
            return builder.ToString();
        }

        /// <summary>Accepts a typed character only if it could belong to a code, upper-cased.</summary>
        public static char Validate(char c)
        {
            c = char.ToUpperInvariant(c);
            return char.IsLetterOrDigit(c) && c < 128 ? c : '\0';
        }

        public static RoomOptions Options(bool isPrivate)
        {
            return new RoomOptions
            {
                MaxPlayers = MaxPlayers,

                // Invisible keeps a private room out of any room listing or random match, should
                // either ever be added. It can still be joined by name, which is exactly the code.
                IsVisible = !isPrivate,
                // The bot roster starts present and empty so the first bot added is a
                // compare-and-set like every other - see BotRoster.Write.
                CustomRoomProperties = new ExitGames.Client.Photon.Hashtable
                {
                    { PrivateKey, isPrivate },
                    { BotRoster.RoomKey, string.Empty },
                },
            };
        }

        public static bool IsPrivate(Room room)
        {
            object value;
            return room != null && room.CustomProperties != null
                   && room.CustomProperties.TryGetValue(PrivateKey, out value)
                   && value is bool && (bool)value;
        }
    }
}
