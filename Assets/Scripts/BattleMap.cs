using System.Collections.Generic;
using UnityEngine;

namespace TilesSkirmish
{
    /// <summary>
    /// xorshift32. Used instead of System.Random so every client generates byte-identical
    /// terrain from the seed the master broadcasts, on any runtime.
    /// </summary>
    public struct Rng
    {
        uint state;

        public Rng(int seed)
        {
            state = seed == 0 ? 2463534242u : (uint)seed;
        }

        public uint NextUInt()
        {
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            return state;
        }

        public int Range(int minInclusive, int maxExclusive)
        {
            if (maxExclusive <= minInclusive) return minInclusive;
            return minInclusive + (int)(NextUInt() % (uint)(maxExclusive - minInclusive));
        }
    }

    /// <summary>
    /// Which kind of country a match is fought over. Drawn from the seed like the terrain itself, so
    /// every client names the same field without being told - and it is only a recipe: the five
    /// kinds of ground and every rule about them are the same on all of them. What changes is how
    /// much of each there is and how it is laid, which is enough to change who the ground favours.
    /// </summary>
    public enum MapTheme : byte
    {
        /// <summary>A little of everything. The field the game was tuned on.</summary>
        Marches = 0,

        /// <summary>Woods over a third of the board: short sight, and cover on most lines.</summary>
        Deepwood = 1,

        /// <summary>Open water you can see across and cannot cross, so the dry ground between is where everyone meets.</summary>
        Fens = 2,

        /// <summary>A walled ruin round the middle, breached in places - the last rings are fought inside it.</summary>
        Keep = 3,

        /// <summary>Ridges of crag: more ground that stops a shot dead, and fewer straight lines.</summary>
        Crags = 4,
    }

    /// <summary>Terrain grid plus the queries the simulation needs: line of sight and reachability.</summary>
    public class BattleMap
    {
        public const int ThemeCount = 5;

        /// <summary>The country this map was grown as. A hand-laid map is the Marches.</summary>
        public MapTheme Theme { get; private set; }

        public static string ThemeName(MapTheme theme)
        {
            switch (theme)
            {
                case MapTheme.Deepwood: return "the Deepwood";
                case MapTheme.Fens: return "the Fens";
                case MapTheme.Keep: return "the Broken Keep";
                case MapTheme.Crags: return "the Crags";
                default: return "the Marches";
            }
        }

        /// <summary>
        /// One line on what the ground is like, for the opening log and the idle inspector. Says
        /// what is there, not how to play it - which class the ground suits is the player's to find.
        /// </summary>
        public static string ThemeLine(MapTheme theme)
        {
            switch (theme)
            {
                case MapTheme.Deepwood: return "Thick woods: short sight, and cover on almost every line.";
                case MapTheme.Fens: return "Open water you can see across but not cross. The dry ground between is where you meet.";
                case MapTheme.Keep: return "A walled ruin stands over the middle. The last rings are fought inside it.";
                case MapTheme.Crags: return "Ridges of crag cut the field up. Few shots here have a clear line.";
                default: return "Mixed country: a little of every kind of ground.";
            }
        }

        static readonly int[] NeighbourX = { 1, -1, 0, 0, 1, 1, -1, -1 };
        static readonly int[] NeighbourY = { 0, 0, 1, -1, 1, -1, 1, -1 };

        // The same eight neighbours again, but walked round the compass from east so that adjacent
        // directions are adjacent indices. The BFS order above is arbitrary and cannot be used for
        // anything that needs to know what is *beside* a direction, which a cleave arc does.
        static readonly int[] RingX = { 1, 1, 0, -1, -1, -1, 0, 1 };
        static readonly int[] RingY = { 0, 1, 1, 1, 0, -1, -1, -1 };

        public const int RingLength = 8;

        public readonly int Width;
        public readonly int Height;

        readonly TerrainType[] cells;
        readonly int[] bfsDistance;
        readonly Queue<int> bfsQueue = new Queue<int>();

        public BattleMap(int width, int height, int seed)
        {
            Width = width;
            Height = height;
            cells = new TerrainType[width * height];
            bfsDistance = new int[width * height];
            Generate(seed);
        }

        /// <summary>
        /// A map laid out by hand rather than grown from a seed, bottom row first. Nothing in a match
        /// uses it - every client rebuilds the field from the broadcast seed - but a picture of the
        /// board that has to show real sight lines (the guide's fog page) can then ask this class,
        /// rather than working out line of sight for itself and disagreeing with the game.
        /// </summary>
        public BattleMap(int width, int height, TerrainType[] layout)
        {
            Width = width;
            Height = height;
            cells = new TerrainType[width * height];
            bfsDistance = new int[width * height];
            for (int i = 0; i < cells.Length && layout != null && i < layout.Length; i++) cells[i] = layout[i];
        }

        public int CellCount { get { return cells.Length; } }

        public int Index(int x, int y) { return y * Width + x; }
        public int X(int cell) { return cell % Width; }
        public int Y(int cell) { return cell / Width; }

        public bool InBounds(int x, int y) { return x >= 0 && y >= 0 && x < Width && y < Height; }
        public bool InBounds(int cell) { return cell >= 0 && cell < cells.Length; }

        public TerrainType At(int cell) { return cells[cell]; }
        public bool IsPassable(int cell) { return InBounds(cell) && TerrainLibrary.IsPassable(cells[cell]); }
        public bool BlocksVision(int cell) { return TerrainLibrary.BlocksVision(cells[cell]); }

        /// <summary>
        /// Octile distance: a diagonal step costs one, but every second one costs two, so ranges are
        /// octagons rather than squares.
        ///
        /// This was Chebyshev, and every range was a square - range 3 reached (3,3), over four tiles
        /// as the eye measures it, and an archer's range 4 covered 80 tiles where a circle of that
        /// size holds about 50. The corners were the best seat on the board and range numbers read
        /// smaller than they were. Range 1 is still all eight neighbours, so melee is untouched.
        ///
        /// Everything that asks "how far" asks this - reach, sight, bird vision and blast areas - so
        /// the offer, the resolve and the fog cannot disagree about a shape. Walking is the one
        /// exception: <see cref="ReachableCells"/> counts steps, because it is a path, not a reach.
        /// </summary>
        public int Distance(int a, int b)
        {
            int dx = Mathf.Abs(X(a) - X(b)), dy = Mathf.Abs(Y(a) - Y(b));
            return Mathf.Max(dx, dy) + Mathf.Min(dx, dy) / 2;
        }

        /// <summary>
        /// Grows the field from the seed: first which country it is, then that country's recipe.
        ///
        /// Every match used to be the one recipe, and the same four blobs of woods in a different
        /// place each time read as the same map. A recipe changes the proportions rather than the
        /// rules - woods over a third of the board, or water everywhere, or a walled ruin in the
        /// middle - and which class the ground favours changes with it. The numbers in each recipe
        /// are blob counts and sizes for <see cref="ScatterBlobs"/>; later kinds overwrite earlier
        /// ones, so the order within a recipe is part of it.
        /// </summary>
        void Generate(int seed)
        {
            var rng = new Rng(seed);
            for (int i = 0; i < cells.Length; i++) cells[i] = TerrainType.Plain;

            Theme = (MapTheme)rng.Range(0, ThemeCount);
            int area = Width * Height;

            switch (Theme)
            {
                case MapTheme.Deepwood:
                    ScatterBlobs(ref rng, TerrainType.Forest, Mathf.Max(10, area / 13), 6, 14);
                    ScatterBlobs(ref rng, TerrainType.Rock, Mathf.Max(1, area / 100), 2, 4);
                    ScatterBlobs(ref rng, TerrainType.Water, Mathf.Max(1, area / 140), 3, 6);
                    ScatterBlobs(ref rng, TerrainType.Ruins, Mathf.Max(2, area / 70), 1, 4);
                    break;

                case MapTheme.Fens:
                    ScatterBlobs(ref rng, TerrainType.Forest, Mathf.Max(2, area / 65), 3, 7);
                    ScatterBlobs(ref rng, TerrainType.Rock, Mathf.Max(1, area / 140), 2, 3);
                    ScatterBlobs(ref rng, TerrainType.Water, Mathf.Max(7, area / 20), 6, 12);
                    ScatterBlobs(ref rng, TerrainType.Ruins, Mathf.Max(2, area / 60), 1, 4);
                    break;

                case MapTheme.Keep:
                    ScatterBlobs(ref rng, TerrainType.Forest, Mathf.Max(3, area / 50), 4, 9);
                    ScatterBlobs(ref rng, TerrainType.Rock, Mathf.Max(1, area / 100), 2, 4);
                    ScatterBlobs(ref rng, TerrainType.Water, Mathf.Max(1, area / 140), 3, 6);
                    RaiseKeep(ref rng);
                    break;

                case MapTheme.Crags:
                    ScatterBlobs(ref rng, TerrainType.Forest, Mathf.Max(2, area / 65), 4, 8);
                    ScatterBlobs(ref rng, TerrainType.Rock, Mathf.Max(8, area / 18), 4, 9);
                    ScatterBlobs(ref rng, TerrainType.Water, Mathf.Max(1, area / 140), 3, 6);
                    ScatterBlobs(ref rng, TerrainType.Ruins, Mathf.Max(2, area / 70), 1, 4);
                    break;

                default:
                    ScatterBlobs(ref rng, TerrainType.Forest, Mathf.Max(3, area / 40), 4, 10);
                    ScatterBlobs(ref rng, TerrainType.Rock, Mathf.Max(2, area / 60), 2, 6);
                    ScatterBlobs(ref rng, TerrainType.Water, Mathf.Max(1, area / 90), 3, 8);
                    ScatterBlobs(ref rng, TerrainType.Ruins, Mathf.Max(2, area / 70), 1, 4);
                    break;
            }

            Connect();
        }

        /// <summary>How far the keep's wall stands from the middle of the map, in tiles.</summary>
        const int KeepReach = 3;

        /// <summary>
        /// The Broken Keep: a square of wall round the middle of the map, a gate in each side, a
        /// cleared yard inside it and rubble in the yard.
        ///
        /// The mist closes on the middle, so this is where the match ends - and a wall of crag
        /// there changes what the end is. Nothing is shot through it, so the last rings are settled
        /// at the gates and in the yard, at arm's length, where the open field settles them from
        /// five tiles off. The wall is broken on purpose: about one stone in four is missing or
        /// fallen to ruins, because a keep with four doors is four tiles everybody knows to aim at.
        /// </summary>
        void RaiseKeep(ref Rng rng)
        {
            int mx = Width / 2, my = Height / 2;

            for (int dy = -KeepReach; dy <= KeepReach; dy++)
            {
                for (int dx = -KeepReach; dx <= KeepReach; dx++)
                {
                    int x = mx + dx, y = my + dy;
                    if (!InBounds(x, y)) continue;

                    int cell = Index(x, y);
                    bool wall = Mathf.Abs(dx) == KeepReach || Mathf.Abs(dy) == KeepReach;

                    if (!wall)
                    {
                        // The yard is cleared, then a few stones are left lying in it.
                        cells[cell] = rng.Range(0, 100) < 22 ? TerrainType.Ruins : TerrainType.Plain;
                        continue;
                    }

                    // A gate in the middle of each side, always open. Ruins rather than bare
                    // ground: whoever holds a gate is standing in cover, which is what a gate is.
                    bool gate = dx == 0 || dy == 0;
                    if (gate) { cells[cell] = TerrainType.Ruins; continue; }

                    int roll = rng.Range(0, 100);
                    if (roll < 72) cells[cell] = TerrainType.Rock;
                    else if (roll < 88) cells[cell] = TerrainType.Ruins;
                    // The rest is left as whatever grew there - a gap, or a tree in one.
                }
            }

            // The middle tile is where the mist closes; it stays ground you can stand on.
            if (InBounds(mx, my)) cells[Index(mx, my)] = TerrainType.Plain;
        }

        /// <summary>
        /// Joins every stretch of walkable ground to the largest one, by opening the shortest way
        /// between them: water becomes a ford of open ground, crag a breach of ruins.
        ///
        /// Nothing used to guarantee this. The one recipe rarely cut the board in two, so it was
        /// left to luck - and a fighter mustered on an island, with the mist coming and no way off,
        /// is a match lost at the muster. The Fens and the Crags make islands routinely, so it is
        /// now a rule: any tile you can stand on, you can walk to any other.
        ///
        /// Pure integer work on the grid, like the rest of generation, so every client carves the
        /// same fords from the same seed.
        /// </summary>
        void Connect()
        {
            var region = new int[cells.Length];

            // Each pass joins at least one region to the main one, so this ends.
            for (int pass = 0; pass < cells.Length; pass++)
            {
                int main;
                if (LabelRegions(region, out main) <= 1) return;

                int from = -1, to = -1, nearest = int.MaxValue;
                for (int a = 0; a < cells.Length; a++)
                {
                    if (region[a] == 0 || region[a] == main) continue;

                    for (int b = 0; b < cells.Length; b++)
                    {
                        if (region[b] != main) continue;

                        // Steps, not reach: a diagonal is one step, and this is a path being cut.
                        int steps = Mathf.Max(Mathf.Abs(X(a) - X(b)), Mathf.Abs(Y(a) - Y(b)));
                        if (steps >= nearest) continue;

                        nearest = steps;
                        from = a;
                        to = b;
                    }
                }

                if (from < 0) return;

                LineBetween(from, to, lineScratch);
                for (int i = 0; i < lineScratch.Count; i++)
                {
                    int cell = lineScratch[i];
                    if (IsPassable(cell)) continue;
                    cells[cell] = cells[cell] == TerrainType.Rock ? TerrainType.Ruins : TerrainType.Plain;
                }
            }
        }

        /// <summary>
        /// Numbers each stretch of connected walkable ground from 1 into <paramref name="region"/>
        /// (0 is ground nobody can stand on) and returns how many there are. <paramref name="main"/>
        /// is the largest, the lowest-numbered of any that tie.
        /// </summary>
        int LabelRegions(int[] region, out int main)
        {
            for (int i = 0; i < region.Length; i++) region[i] = 0;

            int count = 0, largest = 0;
            main = 0;

            for (int start = 0; start < cells.Length; start++)
            {
                if (region[start] != 0 || !IsPassable(start)) continue;

                count++;
                int size = 0;
                region[start] = count;
                bfsQueue.Clear();
                bfsQueue.Enqueue(start);

                while (bfsQueue.Count > 0)
                {
                    int current = bfsQueue.Dequeue();
                    size++;

                    int cx = X(current), cy = Y(current);
                    for (int n = 0; n < NeighbourX.Length; n++)
                    {
                        int nx = cx + NeighbourX[n], ny = cy + NeighbourY[n];
                        if (!InBounds(nx, ny)) continue;

                        int next = Index(nx, ny);
                        if (region[next] != 0 || !IsPassable(next)) continue;

                        region[next] = count;
                        bfsQueue.Enqueue(next);
                    }
                }

                if (size > largest) { largest = size; main = count; }
            }
            return count;
        }

        /// <summary>Drunkard's-walk blobs, which read as organic clumps rather than noise.</summary>
        void ScatterBlobs(ref Rng rng, TerrainType type, int blobCount, int minSize, int maxSize)
        {
            for (int b = 0; b < blobCount; b++)
            {
                int x = rng.Range(0, Width);
                int y = rng.Range(0, Height);
                int size = rng.Range(minSize, maxSize + 1);

                for (int step = 0; step < size; step++)
                {
                    if (InBounds(x, y)) cells[Index(x, y)] = type;
                    switch (rng.Range(0, 4))
                    {
                        case 0: x++; break;
                        case 1: x--; break;
                        case 2: y++; break;
                        default: y--; break;
                    }
                }
            }
        }

        /// <summary>
        /// Whether anything on the line between the two tiles blocks vision. Endpoints are exempt so
        /// you can see and shoot into cover. The line is <see cref="LineBetween"/>'s, so sight is
        /// mutual: if you can see someone, they can see you.
        /// </summary>
        public bool HasLineOfSight(int from, int to)
        {
            if (from == to) return true;

            LineBetween(from, to, sightScratch);
            for (int i = 0; i < sightScratch.Count - 1; i++)
                if (BlocksVision(sightScratch[i])) return false;
            return true;
        }

        /// <summary>Its own list rather than lineScratch, so a sight test inside a cover sum cannot clobber it.</summary>
        readonly List<int> sightScratch = new List<int>();

        /// <summary>Cells reachable within <paramref name="range"/> steps, obeying impassable terrain.</summary>
        public void ReachableCells(int start, int range, List<int> result)
        {
            result.Clear();
            if (range <= 0 || !InBounds(start)) return;

            for (int i = 0; i < bfsDistance.Length; i++) bfsDistance[i] = -1;
            bfsQueue.Clear();

            bfsDistance[start] = 0;
            bfsQueue.Enqueue(start);

            while (bfsQueue.Count > 0)
            {
                int current = bfsQueue.Dequeue();
                int steps = bfsDistance[current];
                if (steps >= range) continue;

                int cx = X(current), cy = Y(current);
                for (int n = 0; n < NeighbourX.Length; n++)
                {
                    int nx = cx + NeighbourX[n], ny = cy + NeighbourY[n];
                    if (!InBounds(nx, ny)) continue;

                    int next = Index(nx, ny);
                    if (bfsDistance[next] >= 0 || !IsPassable(next)) continue;

                    bfsDistance[next] = steps + 1;
                    result.Add(next);
                    bfsQueue.Enqueue(next);
                }
            }
        }

        /// <summary>
        /// Cells within <paramref name="range"/> that a straight run can reach: every tile on the
        /// line from <paramref name="start"/>, the landing tile included, must be passable.
        ///
        /// A dash used to take <see cref="ReachableCells"/>, which finds *any* path - so at range 2
        /// it went round a lone crag by the diagonal and landed directly behind it, while the view
        /// slid the fighter straight across the rock. The rule and the animation disagreed, and the
        /// animation is what players believe. Walking the same line the view draws makes them one
        /// fact: if the slide would cross a crag or water, the tile is not offered.
        ///
        /// The line is <see cref="LineBetween"/>, the walk shots use, so "in the way" means the same
        /// tiles for a dash as for an arrow.
        /// </summary>
        public void StraightReachCells(int start, int range, List<int> result)
        {
            result.Clear();
            if (range <= 0 || !InBounds(start)) return;

            CellsInRange(start, range, straightCandidates);
            for (int i = 0; i < straightCandidates.Count; i++)
            {
                int cell = straightCandidates[i];
                LineBetween(start, cell, straightLine);

                bool clear = true;
                for (int j = 0; j < straightLine.Count && clear; j++)
                    if (!IsPassable(straightLine[j])) clear = false;

                if (clear) result.Add(cell);
            }
        }

        // Its own lists, not lineScratch: callers hand in lists of their own, and CoverBetween's
        // scratch being reused underneath a caller would be the kind of bug that only shows mid-turn.
        readonly List<int> straightCandidates = new List<int>();
        readonly List<int> straightLine = new List<int>();

        /// <summary>
        /// Where <paramref name="to"/> sits on the compass ring around <paramref name="from"/>,
        /// or -1 when the two are not neighbours.
        /// </summary>
        public int RingDirection(int from, int to)
        {
            int dx = X(to) - X(from), dy = Y(to) - Y(from);
            if (Mathf.Abs(dx) > 1 || Mathf.Abs(dy) > 1 || (dx == 0 && dy == 0)) return -1;

            for (int i = 0; i < RingLength; i++)
                if (RingX[i] == dx && RingY[i] == dy) return i;

            return -1;
        }

        /// <summary>One step off <paramref name="from"/> along a ring direction, or -1 off the map.</summary>
        public int RingStep(int from, int direction)
        {
            int d = ((direction % RingLength) + RingLength) % RingLength;
            int x = X(from) + RingX[d], y = Y(from) + RingY[d];
            return InBounds(x, y) ? Index(x, y) : -1;
        }

        /// <summary>
        /// The ring direction of the straight run from <paramref name="from"/> through
        /// <paramref name="to"/>, or -1 when <paramref name="to"/> is not on one of the eight
        /// lines out of it. <see cref="RingDirection"/> for tiles that are not neighbours: a
        /// charge is aimed down a line, and the blow at the end of it lands one more step along.
        /// </summary>
        public int Heading(int from, int to)
        {
            int dx = X(to) - X(from), dy = Y(to) - Y(from);
            if (dx == 0 && dy == 0) return -1;
            if (dx != 0 && dy != 0 && Mathf.Abs(dx) != Mathf.Abs(dy)) return -1;

            int sx = dx == 0 ? 0 : dx > 0 ? 1 : -1, sy = dy == 0 ? 0 : dy > 0 ? 1 : -1;
            for (int i = 0; i < RingLength; i++)
                if (RingX[i] == sx && RingY[i] == sy) return i;

            return -1;
        }

        /// <summary>
        /// Steps a straight run takes between two tiles on one line. Counted as a walk is, a
        /// step a tile whichever way it points - not as <see cref="Distance"/> measures reach,
        /// which charges a diagonal half as much again.
        /// </summary>
        public int Strides(int from, int to)
        {
            return Mathf.Max(Mathf.Abs(X(to) - X(from)), Mathf.Abs(Y(to) - Y(from)));
        }

        /// <summary>
        /// Every tile on the eight lines out of <paramref name="start"/>, up to
        /// <paramref name="strides"/> steps along each. Geometry and nothing else, for the reason
        /// <see cref="CellsInRange"/> is: a line that stopped short at a crag nobody had scouted
        /// would be the highlight reporting the crag.
        /// </summary>
        public void LineCells(int start, int strides, List<int> result)
        {
            result.Clear();
            if (!InBounds(start)) return;

            for (int direction = 0; direction < RingLength; direction++)
            {
                int at = start;
                for (int step = 0; step < strides; step++)
                {
                    at = RingStep(at, direction);
                    if (at < 0) break;
                    result.Add(at);
                }
            }
        }

        /// <summary>
        /// Cells within range - the octagon <see cref="Distance"/> draws - regardless of what is in the way. **What every targeting surface
        /// offers**, and the only shape a range highlight is allowed to have.
        ///
        /// There used to be a second version of this, `CellsInReach`, that dropped any tile with a
        /// hundred percent of cover on the line - a crag between you and it. It looked like the
        /// careful answer and it was a fog leak: the tiles it dropped went missing from the range
        /// wash, so a hole in your own highlight told you a crag was there on ground you had never
        /// scouted. It also meant you could not even try, which is not how not-knowing should feel.
        ///
        /// So the offer is geometry and nothing else, and whether the shot arrives is settled where
        /// it is thrown. You can fire at anything in reach; you find out what was in the way by
        /// firing at it.
        /// </summary>
        public void CellsInRange(int origin, int range, List<int> result)
        {
            result.Clear();
            int ox = X(origin), oy = Y(origin);

            for (int y = oy - range; y <= oy + range; y++)
            {
                for (int x = ox - range; x <= ox + range; x++)
                {
                    if (!InBounds(x, y)) continue;
                    int cell = Index(x, y);
                    if (cell != origin && Distance(origin, cell) <= range) result.Add(cell);
                }
            }
        }

        /// <summary>
        /// Total cover a shot from <paramref name="from"/> to <paramref name="to"/> has to get
        /// through: every tile the line crosses, plus the target's own, capped at 100.
        ///
        /// The same Bresenham walk as <see cref="HasLineOfSight"/>, but adding up rather than
        /// stopping - the two have to agree about which tiles are on the line, or a shot would be
        /// blocked by terrain the sight test never looked at.
        ///
        /// **The shooter's own tile is the one exemption.** Cover is a thing you put between
        /// yourself and an archer, and the square you are firing from is not between anything -
        /// counting it would mean an archer in the woods shot worse for being there. The target's
        /// tile does count, which is what keeps hiding in ruins worth doing; it is simply the last
        /// term in a sum now rather than the only one.
        /// </summary>
        /// <summary>
        /// Cover on one tile and nothing else - what a blow arriving from overhead has to get
        /// through, since it never crossed the ground in between.
        /// </summary>
        public int CoverAt(int cell)
        {
            return TerrainLibrary.CoverPercent(cells[cell]);
        }

        /// <summary>
        /// Every tile a shot from <paramref name="from"/> to <paramref name="to"/> passes through -
        /// the shooter's own square excluded, the target's own included.
        ///
        /// The one place the line is walked. <see cref="CoverBetween"/> sums this, and the view asks
        /// it which tiles a cover figure depends on before deciding whether the player is allowed to
        /// be told the figure at all. Two walks would eventually disagree, and then the board would
        /// be quoting a number worked out from tiles it had decided not to admit to.
        ///
        /// **The same tiles whichever end asks.** Bresenham breaks ties towards the end it starts
        /// from, so walked from the looker it was not symmetric: on one pair in thirteen two tiles
        /// apart - the knight's-move offset - one side could see and shoot the other through a gap
        /// that the other's own line ran into a crag. A unit was shot, turn after turn, by an enemy
        /// its board never showed, and bots, which see through the same fog, held still to heal
        /// while it happened. So the line is always traced from the lower-numbered tile and read
        /// back in whichever direction was asked for.
        /// </summary>
        public void LineBetween(int from, int to, List<int> result)
        {
            result.Clear();

            // Aiming your own tile is legal - Shadowstep and Hold both do it - and it is the one
            // case where the shooter's square is also the target's.
            if (from == to) { result.Add(to); return; }

            int start = Mathf.Min(from, to), end = Mathf.Max(from, to);
            int x0 = X(start), y0 = Y(start);
            int x1 = X(end), y1 = Y(end);
            int dx = Mathf.Abs(x1 - x0), dy = Mathf.Abs(y1 - y0);
            int sx = x0 < x1 ? 1 : -1, sy = y0 < y1 ? 1 : -1;
            int err = dx - dy;

            // Every tile after start, ending on end.
            while (true)
            {
                int e2 = 2 * err;
                if (e2 > -dy) { err -= dy; x0 += sx; }
                if (e2 < dx) { err += dx; y0 += sy; }

                result.Add(Index(x0, y0));
                if (x0 == x1 && y0 == y1) break;
            }

            // Walked from the far end: drop that end, reverse, and finish on the target instead.
            if (start != from)
            {
                result.RemoveAt(result.Count - 1);
                result.Reverse();
                result.Add(to);
            }
        }

        /// <summary>
        /// Reuses one list rather than allocating per call. CoverBetween is asked about every cell
        /// of a square when targeting, so this runs hundreds of times a frame; it is never
        /// reentrant, and nothing here is touched off the main thread.
        /// </summary>
        readonly List<int> lineScratch = new List<int>();

        public int CoverBetween(int from, int to)
        {
            LineBetween(from, to, lineScratch);

            int total = 0;
            for (int i = 0; i < lineScratch.Count; i++)
            {
                total += CoverAt(lineScratch[i]);
                if (total >= 100) return 100;
            }
            return total;
        }

        /// <summary>
        /// The tile a shot from <paramref name="from"/> to <paramref name="to"/> is stopped on, or
        /// -1 if it gets all the way there.
        ///
        /// The same running total <see cref="CoverBetween"/> keeps, returning *where* it crossed a
        /// hundred rather than that it did. The view needs the tile because a blocked projectile
        /// has to die on the thing that stopped it - flying the whole way and then quietly not
        /// exploding says the shot missed, which is a different fact.
        /// </summary>
        public int BlockedAt(int from, int to)
        {
            LineBetween(from, to, lineScratch);

            int total = 0;
            for (int i = 0; i < lineScratch.Count; i++)
            {
                total += CoverAt(lineScratch[i]);
                if (total >= 100) return lineScratch[i];
            }
            return -1;
        }

    }
}
