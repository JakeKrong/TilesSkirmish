using System.Collections.Generic;
using UnityEngine;

namespace TilesSkirmish
{
    /// <summary>
    /// Per-client visibility. Terrain stays drawn once explored; enemies are only drawn while
    /// actually in sight. Note this is presentation-side fog - the master broadcasts full state,
    /// so a modified client could see through it. Fine for a friendly build, not for ranked play.
    /// </summary>
    public class FogOfWar
    {
        readonly bool[] visible;
        readonly bool[] explored;

        public FogOfWar(int cellCount)
        {
            visible = new bool[cellCount];
            explored = new bool[cellCount];
        }

        public bool IsVisible(int cell) { return cell >= 0 && cell < visible.Length && visible[cell]; }
        public bool IsExplored(int cell) { return cell >= 0 && cell < explored.Length && explored[cell]; }

        /// <summary>What is in sight right now, kept so it can be compared with what comes after.</summary>
        public bool[] CopyVisible()
        {
            return (bool[])visible.Clone();
        }

        public void RevealAll()
        {
            for (int i = 0; i < visible.Length; i++)
            {
                visible[i] = true;
                explored[i] = true;
            }
        }

        /// <summary>
        /// Opens a patch of vision - the octagon every radius is, see BattleMap.Distance - that owes
        /// nothing to line of sight, laid over whatever
        /// Recompute already worked out. This is what a scouting bird gives you: it is above the
        /// woods and the crag, so the rule that stops you seeing through them does not apply.
        /// </summary>
        public void RevealAround(BattleMap map, int centre, int radius)
        {
            CellsAround(map, centre, radius, patch);
            for (int i = 0; i < patch.Count; i++)
            {
                visible[patch[i]] = true;
                explored[patch[i]] = true;
            }
        }

        readonly List<int> patch = new List<int>();

        /// <summary>
        /// The tiles <see cref="RevealAround"/> opens, centre included. Public so the board can
        /// show where a bird would see before it is sent, from the one rule that decides what it
        /// does see - a preview working the patch out for itself could promise a tile the bird
        /// then does not watch.
        /// </summary>
        public static void CellsAround(BattleMap map, int centre, int radius, List<int> into)
        {
            into.Clear();
            if (centre < 0 || !map.InBounds(centre)) return;

            int ox = map.X(centre), oy = map.Y(centre);
            for (int y = oy - radius; y <= oy + radius; y++)
            {
                for (int x = ox - radius; x <= ox + radius; x++)
                {
                    if (!map.InBounds(x, y)) continue;

                    int cell = map.Index(x, y);
                    if (map.Distance(centre, cell) <= radius) into.Add(cell);
                }
            }
        }

        public void Recompute(BattleMap map, int fromCell, int radius)
        {
            for (int i = 0; i < visible.Length; i++) visible[i] = false;

            if (fromCell < 0)
            {
                RevealAll();
                return;
            }

            int ox = map.X(fromCell), oy = map.Y(fromCell);
            for (int y = oy - radius; y <= oy + radius; y++)
            {
                for (int x = ox - radius; x <= ox + radius; x++)
                {
                    if (!map.InBounds(x, y)) continue;

                    int cell = map.Index(x, y);
                    if (map.Distance(fromCell, cell) > radius) continue;
                    if (!map.HasLineOfSight(fromCell, cell)) continue;

                    visible[cell] = true;
                    explored[cell] = true;
                }
            }
        }
    }
}
