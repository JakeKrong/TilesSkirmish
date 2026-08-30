using UnityEngine;

namespace TilesSkirmish
{
    /// <summary>Survives the Lobby -> Game scene load and remembers the pick between sessions.</summary>
    public static class CharacterChoice
    {
        const string Key = "tilerhythm.character";
        const string NameKey = "tilerhythm.playername";

        /// <summary>Long enough for a real name, short enough not to break the roster layout.</summary>
        public const int MaxNameLength = 16;

        public static int Index
        {
            get { return PlayerPrefs.GetInt(Key, 0); }
            set { PlayerPrefs.SetInt(Key, value); PlayerPrefs.Save(); }
        }

        /// <summary>What the player typed in the lobby. Empty means "pick one for me".</summary>
        public static string PlayerName
        {
            get { return PlayerPrefs.GetString(NameKey, string.Empty); }
            set { PlayerPrefs.SetString(NameKey, value); PlayerPrefs.Save(); }
        }

        /// <summary>
        /// Trims, collapses inner whitespace and clips to <see cref="MaxNameLength"/>. Photon shows
        /// nicknames verbatim in the roster, so a padded or oversized one would wreck the column.
        /// </summary>
        public static string Sanitise(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return string.Empty;

            var builder = new System.Text.StringBuilder(raw.Length);
            bool lastWasSpace = false;

            for (int i = 0; i < raw.Length; i++)
            {
                char c = raw[i];
                bool space = char.IsWhiteSpace(c);

                if (space)
                {
                    // Leading whitespace never starts a name, and runs collapse to one space.
                    if (builder.Length == 0 || lastWasSpace) continue;
                    builder.Append(' ');
                }
                else
                {
                    if (char.IsControl(c)) continue;
                    builder.Append(c);
                }

                lastWasSpace = space;
                if (builder.Length >= MaxNameLength) break;
            }

            return builder.ToString().TrimEnd();
        }
    }
}
