using UnityEngine;

namespace TileRhythm
{
    /// <summary>Survives the Lobby -> Game scene load and remembers the pick between sessions.</summary>
    public static class CharacterChoice
    {
        const string Key = "tilerhythm.character";

        public static int Index
        {
            get { return PlayerPrefs.GetInt(Key, 0); }
            set { PlayerPrefs.SetInt(Key, value); PlayerPrefs.Save(); }
        }
    }
}
