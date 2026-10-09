using System.Collections.Generic;
using System.Text;
using TilesSkirmish;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Plays bot matches headless and counts what came out - the balance harness.
///
/// The rules are the game's own: every turn goes through <c>MatchController.RunTurn</c>, the call a
/// live match resolves through, with the Match object's knobs copied out of the Game scene so a
/// number tuned in the Inspector is the number measured. See <c>MatchController.Sim.cs</c> for why
/// it exists and what a bot match can and cannot tell you.
///
/// Everything here returns the report as a string as well as logging it, because
/// <c>Unity_RunCommand</c> has no other way to hand a table back.
/// </summary>
public static class MatchSim
{
    const string GameScene = "Assets/Scenes/Game.unity";

    /// <summary>
    /// A match still going after this many turns is counted as stalled and abandoned. The mist is
    /// down to one tile by turn 27 on a 14-wide board, so anything near this is two bots refusing
    /// to settle it - which is a finding, not a long match.
    /// </summary>
    const int TurnCap = 150;

    [MenuItem("TilesSkirmish/Measure Balance")]
    public static void MeasureFromMenu()
    {
        FreeForAll(1000, 1, false);
        Duels(150, 1, false);
    }

    /// <summary>
    /// Starts a match against bots with no connection at all, from the Lobby scene in play mode:
    /// Photon's offline mode, a room of one, and three bots seated in it. The Lobby then loads
    /// the Game scene exactly as it does for a real room, and the hall's Call the Muster starts it.
    ///
    /// For looking at the game rather than measuring it - the harness above answers "who wins",
    /// and nothing but the running board answers "does it read". It also means a change can be
    /// tried without a second client, an App Id or a network.
    /// </summary>
    [MenuItem("TilesSkirmish/Play Offline Against Bots")]
    public static void PlayOfflineFromMenu()
    {
        // Whoever was last picked in the lobby, against one each of the other three.
        int mine = Mathf.Clamp(CharacterChoice.Index, 0, ClassLibrary.Count - 1);
        string bots = string.Empty;
        for (int c = 0; c < ClassLibrary.PublicCount; c++)
            if (c != mine) bots += (char)('0' + c);

        PlayOffline((UnitClass)mine, bots);
    }

    /// <summary>
    /// <paramref name="bots"/> is the hall's roster string - one class digit a bot, as
    /// <c>BotRoster</c> keeps it. False while the editor is not playing, or is still connected to
    /// Photon and had to be told to let go first; call again a moment later.
    /// </summary>
    public static bool PlayOffline(TilesSkirmish.UnitClass mine, string bots)
    {
        if (!EditorApplication.isPlaying)
        {
            Debug.LogWarning("Open the Lobby scene and press Play first - this starts a room, not the game.");
            return false;
        }

        if (Photon.Pun.PhotonNetwork.IsConnected && !Photon.Pun.PhotonNetwork.OfflineMode)
        {
            Photon.Pun.PhotonNetwork.Disconnect();
            Debug.Log("Letting go of Photon first - run this again in a moment.");
            return false;
        }

        Photon.Pun.PhotonNetwork.OfflineMode = true;
        if (string.IsNullOrEmpty(Photon.Pun.PhotonNetwork.NickName)) Photon.Pun.PhotonNetwork.NickName = "You";

        var cls = new ExitGames.Client.Photon.Hashtable { { "cls", (byte)mine } };
        Photon.Pun.PhotonNetwork.LocalPlayer.SetCustomProperties(cls);

        return Photon.Pun.PhotonNetwork.CreateRoom("OFFLINE", new Photon.Realtime.RoomOptions
        {
            MaxPlayers = RoomCode.MaxPlayers,
            // Seated by hand, or the hall would fill every seat and ignore the roster asked for.
            CustomRoomProperties = new ExitGames.Client.Photon.Hashtable
            {
                { BotRoster.RoomKey, bots }, { BotRoster.FillKey, false },
            },
        });
    }

    /// <summary>
    /// Who the current room is letting in and who it holds, for checking the hall's door from a
    /// snippet - which cannot name Photon's types to ask for itself.
    /// </summary>
    public static string Door()
    {
        Photon.Realtime.Room room = Photon.Pun.PhotonNetwork.CurrentRoom;
        if (room == null) return "no room";
        return (room.IsOpen ? "open" : "closed") + ", admits " + room.MaxPlayers + " players, holds "
               + room.PlayerCount + ", fill " + BotRoster.Fills(room) + ", by hand '" + BotRoster.Read(room) + "'";
    }

    /// <summary>
    /// Photographs the Game view to <c>Temp/Shots/&lt;name&gt;.png</c> and says where the match
    /// stands, for looking at a running match from outside the editor window. The file lands a
    /// frame later, so read it after this returns.
    /// </summary>
    public static string Shot(string name)
    {
        MatchController match = MatchController.Instance;
        if (!EditorApplication.isPlaying || match == null || match.Map == null) return "no match running";

        System.IO.Directory.CreateDirectory("Temp/Shots");
        ScreenCapture.CaptureScreenshot("Temp/Shots/" + name + ".png");

        var sb = new StringBuilder();
        sb.Append("turn ").Append(match.TurnNumber).Append(' ').Append(match.Phase)
          .Append(" t=").Append(match.Phase == MatchPhase.Resolving ? match.ResolveT.ToString("0.00") : match.TimeLeft.ToString("0.0"))
          .Append("  ").Append(BattleMap.ThemeName(match.Map.Theme))
          .Append("  relic ").Append(match.Relic.Cell).Append(" in ").Append(match.RelicTurnsLeft)
          .Append("  fires ").Append(match.Fires.Count);

        for (int i = 0; i < match.Units.Count; i++)
        {
            UnitState unit = match.Units[i];
            sb.Append('\n').Append(unit.Nick).Append(' ').Append(unit.Class).Append(" at ")
              .Append(match.Map.X(unit.Cell)).Append(',').Append(match.Map.Y(unit.Cell))
              .Append(unit.Alive ? " hp " + unit.Hp : " fallen");
        }
        return sb.ToString();
    }

    static string filmName;
    static float[] filmAt;
    static int filmNext;

    /// <summary>
    /// Photographs the next playback at each of the moments in <paramref name="at"/> - the
    /// resolve clock, 0 to 1, in rising order - to <c>Temp/Shots/&lt;name&gt;-0.png</c> and on.
    ///
    /// <see cref="Shot"/> photographs whenever it is called, and a call from outside the editor
    /// takes longer to arrive than a whole playback takes to run - so anything that only exists
    /// for a third of a second, which is every effect on the board, could only be caught by
    /// luck. This waits inside the editor for the moment instead.
    /// </summary>
    public static void Film(string name, params float[] at)
    {
        filmName = name;
        filmAt = at;
        filmNext = 0;

        EditorApplication.update -= FilmTick;
        EditorApplication.update += FilmTick;
    }

    static void FilmTick()
    {
        MatchController match = MatchController.Instance;
        bool over = !EditorApplication.isPlaying || match == null || filmAt == null || filmNext >= filmAt.Length;

        // Planning again with frames already taken: the playback it was filming has ended.
        if (!over && match.Phase != MatchPhase.Resolving) over = filmNext > 0;
        if (over)
        {
            EditorApplication.update -= FilmTick;
            return;
        }

        if (match.Phase != MatchPhase.Resolving || match.ResolveT < filmAt[filmNext]) return;

        System.IO.Directory.CreateDirectory("Temp/Shots");
        ScreenCapture.CaptureScreenshot("Temp/Shots/" + filmName + "-" + filmNext + ".png");
        filmNext++;
    }

    /// <summary>
    /// Leaves the per-battlefield table off the free-for-all report. For a run of trials, where
    /// the same five rows a dozen times over bury the one row that moved.
    /// </summary>
    public static bool Brief;

    /// <summary>The free-for-all and the duels in one string, for trying a number and reading both.</summary>
    public static string Both(int matches, int perPair)
    {
        return FreeForAll(matches, 1, false) + "\n" + Duels(perPair, 1, false);
    }

    /// <summary>
    /// <paramref name="matches"/> free-for-alls with one of each class on the field - the four
    /// the lobby offers, or all five with <paramref name="withSecret"/>.
    /// </summary>
    public static string FreeForAll(int matches, int firstSeed, bool withSecret)
    {
        int classes = withSecret ? ClassLibrary.Count : ClassLibrary.PublicCount;
        var tally = new Tally(classes);
        MatchController match = NewMatch();

        try
        {
            var roster = new UnitClass[classes];
            for (int m = 0; m < matches; m++)
            {
                // Rotated, so no class always holds the seat that wins a tied kill or is listed
                // first when two pushes meet.
                for (int i = 0; i < classes; i++) roster[i] = (UnitClass)((i + m) % classes);
                Play(match, firstSeed + m, roster, tally);
            }
        }
        finally { Object.DestroyImmediate(match.gameObject); }

        string report = tally.Report("Free-for-all, one of each class (" + classes + " fighters)");
        Debug.Log(report);
        return report;
    }

    /// <summary>
    /// One bot match written out turn by turn: where everyone stood, what each was ordered to
    /// do, and the whole log with nothing held back by the fog. The tables say that a pairing
    /// goes one way; this is how to find out why - which is nearly always something a bot does
    /// that a person would not, and worth knowing before a number is moved to answer it.
    /// </summary>
    public static string Trace(int seed, UnitClass[] classes, int turns)
    {
        return Trace(seed, classes, turns, -1);
    }

    /// <summary>
    /// The same, with every order the bots weighed on turn <paramref name="explain"/> written
    /// under it beside its score.
    /// </summary>
    public static string Trace(int seed, UnitClass[] classes, int turns, int explain)
    {
        var sb = new StringBuilder();
        MatchController match = NewMatch();

        try
        {
            match.SimBegin(seed, classes);
            sb.AppendLine("seed " + seed + ", " + BattleMap.ThemeName(match.Map.Theme) + ", centre "
                          + match.Map.X(match.ZoneCenter) + "," + match.Map.Y(match.ZoneCenter));

            for (int t = 0; t < turns; t++)
            {
                var before = new string[match.Units.Count];
                for (int i = 0; i < match.Units.Count; i++)
                {
                    UnitState u = match.Units[i];
                    before[i] = u.Class + " " + match.Map.X(u.Cell) + "," + match.Map.Y(u.Cell) + " " + u.Hp + "hp";
                }

                var ledger = match.TurnNumber == explain ? new StringBuilder() : null;
                match.SimBots.Ledger = ledger;
                bool going = match.SimStep();
                match.SimBots.Ledger = null;

                MatchController.TurnOutcome turn = match.SimLastTurn;
                if (turn == null) break;

                sb.AppendLine("-- turn " + (match.TurnNumber - 1) + ", ring " + match.ZoneRadius);
                for (int i = 0; i < match.Units.Count; i++)
                {
                    if (turn.StartAlive[i] == 0) continue;
                    int aim = turn.Acting[i].TargetCell;
                    sb.AppendLine("   " + before[i] + ": " + turn.Acting[i].Type
                                  + (match.Map.InBounds(aim) ? " " + match.Map.X(aim) + "," + match.Map.Y(aim) : string.Empty));
                }

                if (ledger != null) sb.Append(ledger);

                string log = TurnLog.Read(turn.Log, (cell, actor) => true);
                sb.AppendLine(System.Text.RegularExpressions.Regex.Replace(log, "<.*?>", string.Empty));

                if (!going) break;
            }
        }
        finally { Object.DestroyImmediate(match.gameObject); }

        return sb.ToString();
    }

    /// <summary>
    /// Every pairing of two different classes, <paramref name="perPair"/> matches each. The row
    /// class's share of the matches that had a winner.
    /// </summary>
    public static string Duels(int perPair, int firstSeed, bool withSecret)
    {
        int classes = withSecret ? ClassLibrary.Count : ClassLibrary.PublicCount;
        var wins = new int[classes, classes];
        var decided = new int[classes, classes];
        var turns = new long[classes, classes];
        MatchController match = NewMatch();

        try
        {
            for (int a = 0; a < classes; a++)
                for (int b = a + 1; b < classes; b++)
                    for (int m = 0; m < perPair; m++)
                    {
                        // Seats swapped every other match, for the reason the free-for-all rotates.
                        bool swap = (m & 1) == 1;
                        var roster = new[] { (UnitClass)(swap ? b : a), (UnitClass)(swap ? a : b) };

                        match.SimBegin(firstSeed + m, roster);
                        int played = 0;
                        while (played < TurnCap && match.SimStep()) played++;

                        turns[a, b] += match.TurnNumber;
                        int winner = match.SimWinner();
                        if (winner < 0) continue;

                        int won = (int)match.Units[winner].Class;
                        int lost = won == a ? b : a;
                        wins[won, lost]++;
                        decided[a, b]++;
                    }
        }
        finally { Object.DestroyImmediate(match.gameObject); }

        var sb = new StringBuilder();
        sb.AppendLine("Duels, " + perPair + " per pairing - the row's share of matches with a winner");
        sb.Append("".PadRight(10));
        for (int b = 0; b < classes; b++) sb.Append(ClassLibrary.Get((UnitClass)b).Name.PadLeft(9));
        sb.AppendLine("   overall");

        for (int a = 0; a < classes; a++)
        {
            sb.Append(ClassLibrary.Get((UnitClass)a).Name.PadRight(10));
            int rowWins = 0, rowGames = 0;
            for (int b = 0; b < classes; b++)
            {
                if (a == b) { sb.Append("-".PadLeft(9)); continue; }

                int games = decided[Mathf.Min(a, b), Mathf.Max(a, b)];
                rowWins += wins[a, b];
                rowGames += games;
                sb.Append((games == 0 ? "n/a" : Percent(wins[a, b], games)).PadLeft(9));
            }
            sb.AppendLine(("   " + Percent(rowWins, rowGames)));
        }

        sb.Append("Average length, turns: ");
        for (int a = 0; a < classes; a++)
            for (int b = a + 1; b < classes; b++)
                sb.Append(ClassLibrary.Get((UnitClass)a).Name[0]).Append('v')
                  .Append(ClassLibrary.Get((UnitClass)b).Name[0]).Append(' ')
                  .Append((turns[a, b] / (float)perPair).ToString("0.0")).Append("  ");

        string report = sb.ToString();
        Debug.Log(report);
        return report;
    }

    /// <summary>
    /// What the map recipes actually grow, over <paramref name="seeds"/> maps: how often each
    /// battlefield comes up, how much of it is each kind of ground, the least walkable map of
    /// each, and how many left ground cut off from the rest (which must be none). With
    /// <paramref name="samples"/>, one map of each drawn in letters.
    ///
    /// **The detour is how far the ground makes you walk**: steps by the shortest path over
    /// steps as the crow flies, between tiles five or more apart. 1.00 is a field you cross in
    /// a straight line. A share of water says how much there is; this says what it does, which
    /// is the thing a player means by "cannot get anywhere" - a fifth of a board in water can
    /// be four ponds or one wall with a single ford in it.
    /// </summary>
    public static string Fields(int seeds, bool samples)
    {
        const int size = 14;
        int themes = BattleMap.ThemeCount;
        var maps = new int[themes];
        var share = new long[themes, 5];
        var cutOff = new int[themes];
        var fewest = new int[themes];
        var detour = new double[themes];
        var worstDetour = new float[themes];
        var winding = new int[themes];
        var sample = new string[themes];
        var reach = new List<int>();
        for (int t = 0; t < themes; t++) fewest[t] = int.MaxValue;

        for (int seed = 1; seed <= seeds; seed++)
        {
            var map = new BattleMap(size, size, seed * 7919);
            int t = (int)map.Theme;
            maps[t]++;

            int walkable = 0, first = -1;
            for (int c = 0; c < map.CellCount; c++)
            {
                share[t, (int)map.At(c)]++;
                if (!map.IsPassable(c)) continue;
                walkable++;
                if (first < 0) first = c;
            }

            fewest[t] = Mathf.Min(fewest[t], walkable);
            map.ReachableCells(first, map.CellCount, reach);
            if (reach.Count + 1 != walkable) cutOff[t]++;

            float walk = Detour(map);
            detour[t] += walk;
            worstDetour[t] = Mathf.Max(worstDetour[t], walk);
            if (walk >= WindingDetour) winding[t]++;

            if (samples && sample[t] == null) sample[t] = Draw(map);
        }

        string[] kinds = { "open", "woods", "crag", "water", "ruins" };
        var sb = new StringBuilder();
        for (int t = 0; t < themes; t++)
        {
            sb.Append(BattleMap.ThemeName((MapTheme)t).PadRight(18)).Append(maps[t].ToString().PadLeft(5)).Append(" maps  ");
            for (int k = 0; k < kinds.Length; k++)
                sb.Append(kinds[k]).Append(' ')
                  .Append((100f * share[t, k] / Mathf.Max(1, maps[t] * size * size)).ToString("0.0")).Append("%  ");
            sb.Append("fewest walkable ").Append(fewest[t])
              .Append("  detour ").Append((detour[t] / Mathf.Max(1, maps[t])).ToString("0.00"))
              .Append(" (worst ").Append(worstDetour[t].ToString("0.00"))
              .Append(", ").Append((100f * winding[t] / Mathf.Max(1, maps[t])).ToString("0.0")).Append("% winding)")
              .Append("  cut off ").Append(cutOff[t]).Append('\n');
            if (samples) sb.Append(sample[t]).Append('\n');
        }

        string report = sb.ToString();
        Debug.Log(report);
        return report;
    }

    /// <summary>A map whose paths run this much longer than its distances counts as winding.</summary>
    const float WindingDetour = 1.25f;

    /// <summary>
    /// Steps walked over steps flown, summed over every pair of walkable tiles five or more
    /// apart - nearer than that and one pond in the way doubles the figure. From every third
    /// tile rather than all of them: a third of the pairs say the same thing in a third of the
    /// time.
    /// </summary>
    static float Detour(BattleMap map)
    {
        var steps = new int[map.CellCount];
        var queue = new Queue<int>();
        long walked = 0, flown = 0;

        for (int from = 0; from < map.CellCount; from += 3)
        {
            if (!map.IsPassable(from)) continue;

            for (int i = 0; i < steps.Length; i++) steps[i] = -1;
            steps[from] = 0;
            queue.Clear();
            queue.Enqueue(from);

            while (queue.Count > 0)
            {
                int at = queue.Dequeue();
                for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int x = map.X(at) + dx, y = map.Y(at) + dy;
                        if ((dx == 0 && dy == 0) || !map.InBounds(x, y)) continue;

                        int next = map.Index(x, y);
                        if (steps[next] >= 0 || !map.IsPassable(next)) continue;

                        steps[next] = steps[at] + 1;
                        queue.Enqueue(next);
                    }
            }

            for (int to = 0; to < map.CellCount; to++)
            {
                if (steps[to] < 0) continue;

                int straight = Mathf.Max(Mathf.Abs(map.X(from) - map.X(to)), Mathf.Abs(map.Y(from) - map.Y(to)));
                if (straight < 5) continue;

                walked += steps[to];
                flown += straight;
            }
        }

        return flown == 0 ? 1f : walked / (float)flown;
    }

    /// <summary>A map in letters, top row first: . open, f woods, # crag, ~ water, r ruins.</summary>
    static string Draw(BattleMap map)
    {
        var sb = new StringBuilder();
        for (int y = map.Height - 1; y >= 0; y--)
        {
            for (int x = 0; x < map.Width; x++)
            {
                TerrainType kind = map.At(map.Index(x, y));
                sb.Append(kind == TerrainType.Forest ? 'f' : kind == TerrainType.Rock ? '#'
                        : kind == TerrainType.Water ? '~' : kind == TerrainType.Ruins ? 'r' : '.');
            }
            sb.Append('\n');
        }
        return sb.ToString();
    }

    static void Play(MatchController match, int seed, UnitClass[] roster, Tally tally)
    {
        match.SimBegin(seed, roster);

        int count = match.Units.Count;
        var fellOn = new int[count];
        var fellTo = new int[count];
        for (int i = 0; i < count; i++) { fellOn[i] = -1; fellTo[i] = -2; }

        int played = 0;
        bool going = true;
        bool lying = false;
        while (going && played < TurnCap)
        {
            going = match.SimStep();
            played++;

            MatchController.TurnOutcome turn = match.SimLastTurn;
            if (turn == null) break;

            for (int i = 0; i < count; i++)
            {
                if (turn.FellTo[i] == -2 || fellOn[i] >= 0) continue;
                fellOn[i] = match.TurnNumber;
                fellTo[i] = turn.FellTo[i];
            }

            // A relic that was not there last turn has just been foretold; one that left the field
            // was lifted by somebody or lost to the mist.
            if (match.Relic.Present && !lying) tally.RelicsRisen++;
            if (turn.RelicGoneFrom >= 0)
            {
                if (turn.RelicTakenBy >= 0) tally.RelicsTaken++; else tally.RelicsLost++;
                if (turn.RelicTakenBy >= 0 && match.TurnNumber - 1 == tally.LastRipeTurn) tally.RelicsTakenRipe++;
            }
            if (match.Relic.Present) tally.LastRipeTurn = match.Relic.RipeTurn;
            lying = match.Relic.Present;

            for (int i = 0; i < count; i++)
            {
                if ((turn.Marks[i] & MatchController.MarkRiposte) != 0) tally.Ripostes++;
                if ((turn.Marks[i] & MatchController.MarkBurned) != 0) tally.Burns++;
            }
        }

        tally.Add(match, fellOn, fellTo, going);
    }

    /// <summary>
    /// Applied to every harness match after the Game scene's knobs, and null unless a caller sets
    /// it. What makes "the same rules with and without" one call each rather than an edit to the
    /// scene and back: <c>MatchSim.Tweak = m => m.relicEveryTurns = 0;</c>, measure, then set
    /// it to null again - it is static, and outlives the snippet that set it.
    /// </summary>
    public static System.Action<MatchController> Tweak;

    /// <summary>
    /// A MatchController of its own, carrying the Game scene's knobs. Hidden and never saved, so a
    /// harness run cannot leave anything in a scene; the caller destroys it.
    /// </summary>
    static MatchController NewMatch()
    {
        var go = new GameObject("Balance harness") { hideFlags = HideFlags.HideAndDontSave };
        var match = go.AddComponent<MatchController>();

        Scene game = SceneManager.GetSceneByPath(GameScene);
        bool opened = !game.isLoaded;
        if (opened) game = EditorSceneManager.OpenScene(GameScene, OpenSceneMode.Additive);

        MatchController source = null;
        foreach (GameObject root in game.GetRootGameObjects())
        {
            source = root.GetComponentInChildren<MatchController>(true);
            if (source != null) break;
        }

        if (source != null) EditorJsonUtility.FromJsonOverwrite(EditorJsonUtility.ToJson(source), match);
        else Debug.LogWarning("No MatchController in " + GameScene + " - measuring with the script's defaults.");

        // The scene's board and HUD came across with the knobs, and a headless match has neither.
        match.view = null;
        match.hud = null;

        if (Tweak != null) Tweak(match);

        if (opened) EditorSceneManager.CloseScene(game, true);
        return match;
    }

    static string Percent(int part, int whole)
    {
        return whole <= 0 ? "n/a" : (100f * part / whole).ToString("0.0") + "%";
    }

    /// <summary>Everything counted across a run of free-for-alls, per class.</summary>
    class Tally
    {
        readonly int classes;
        readonly int[] seats, wins, kills, fellToMist, fellToBlow, relics;
        readonly long[] dealt, taken, place, lasted;
        readonly List<int> lengths = new List<int>();
        int matches, draws, stalled;

        // By battlefield: how many matches each saw, and who won them.
        readonly int[] fieldMatches = new int[BattleMap.ThemeCount];
        readonly int[,] fieldWins;
        readonly long[] fieldTurns = new long[BattleMap.ThemeCount];

        long firstFall;
        int firstFalls;
        readonly int[] endedAtRadius = new int[4];

        public int RelicsRisen, RelicsTaken, RelicsTakenRipe, RelicsLost, LastRipeTurn = -1;
        public int Ripostes, Burns;

        public Tally(int classes)
        {
            this.classes = classes;
            seats = new int[classes];
            wins = new int[classes];
            kills = new int[classes];
            fellToMist = new int[classes];
            fellToBlow = new int[classes];
            relics = new int[classes];
            fieldWins = new int[BattleMap.ThemeCount, classes];
            dealt = new long[classes];
            taken = new long[classes];
            place = new long[classes];
            lasted = new long[classes];
        }

        public void Add(MatchController match, int[] fellOn, int[] fellTo, bool unfinished)
        {
            matches++;
            lengths.Add(match.TurnNumber);
            if (unfinished) stalled++;

            int winner = match.SimWinner();
            if (winner < 0 && !unfinished) draws++;

            int field = (int)match.Map.Theme;
            fieldMatches[field]++;
            fieldTurns[field] += match.TurnNumber;
            if (winner >= 0 && (int)match.Units[winner].Class < classes)
                fieldWins[field, (int)match.Units[winner].Class]++;

            int earliest = int.MaxValue;
            for (int i = 0; i < fellOn.Length; i++)
                if (fellOn[i] >= 0) earliest = Mathf.Min(earliest, fellOn[i]);
            if (earliest != int.MaxValue) { firstFall += earliest; firstFalls++; }

            endedAtRadius[Mathf.Clamp(match.ZoneRadius, 0, endedAtRadius.Length - 1)]++;
            LastRipeTurn = -1;

            int count = match.Units.Count;
            for (int i = 0; i < count; i++)
            {
                UnitState unit = match.Units[i];
                int c = (int)unit.Class;
                if (c >= classes) continue;

                seats[c]++;
                dealt[c] += unit.DamageDealt;
                taken[c] += unit.DamageTaken;
                kills[c] += unit.Kills;
                relics[c] += unit.Relics;
                if (i == winner) wins[c]++;

                // Place is one more than the number who outlasted this fighter. Two who fall on
                // the same turn share the better place, which is what "died together" is.
                int outlasted = 0;
                for (int j = 0; j < count; j++)
                {
                    if (j == i || fellOn[i] < 0) continue;
                    if (fellOn[j] < 0 || fellOn[j] > fellOn[i]) outlasted++;
                }
                place[c] += outlasted + 1;
                lasted[c] += fellOn[i] < 0 ? match.TurnNumber : fellOn[i];

                if (fellOn[i] < 0) continue;
                if (fellTo[i] >= 0) fellToBlow[c]++; else fellToMist[c]++;
            }
        }

        public string Report(string title)
        {
            lengths.Sort();
            long total = 0;
            for (int i = 0; i < lengths.Count; i++) total += lengths[i];

            var sb = new StringBuilder();
            sb.AppendLine(title);
            sb.AppendLine(matches + " matches   turns: mean " + (matches == 0 ? 0f : total / (float)matches).ToString("0.0")
                          + ", median " + At(0.5f) + ", 90th " + At(0.9f) + ", longest " + At(1f)
                          + "   nobody left: " + draws + "   stalled past " + TurnCap + ": " + stalled);
            sb.AppendLine("first fall: turn " + (firstFalls == 0 ? 0f : firstFall / (float)firstFalls).ToString("0.0")
                          + "   ended with the ring at 0: " + Percent(endedAtRadius[0], matches)
                          + ", 1: " + Percent(endedAtRadius[1], matches) + ", 2: " + Percent(endedAtRadius[2], matches)
                          + ", wider: " + Percent(endedAtRadius[3], matches));
            sb.AppendLine("relics per match: risen " + Per(RelicsRisen) + ", taken " + Per(RelicsTaken)
                          + " (" + Percent(RelicsTakenRipe, RelicsTaken) + " of those on the turn they ripened), lost to the mist "
                          + Per(RelicsLost) + "   ripostes " + Per(Ripostes) + "  burns " + Per(Burns));
            sb.AppendLine("Class".PadRight(10) + "Win".PadLeft(8) + "Place".PadLeft(7) + "Dealt".PadLeft(7)
                          + "Taken".PadLeft(7) + "Kills".PadLeft(7) + "Lasted".PadLeft(8) + "ToBlows".PadLeft(9)
                          + "ToMist".PadLeft(8) + "Relics".PadLeft(8));

            for (int c = 0; c < classes; c++)
            {
                float n = Mathf.Max(1, seats[c]);
                sb.AppendLine(ClassLibrary.Get((UnitClass)c).Name.PadRight(10)
                              + Percent(wins[c], seats[c]).PadLeft(8)
                              + (place[c] / n).ToString("0.00").PadLeft(7)
                              + (dealt[c] / n).ToString("0.0").PadLeft(7)
                              + (taken[c] / n).ToString("0.0").PadLeft(7)
                              + (kills[c] / n).ToString("0.00").PadLeft(7)
                              + (lasted[c] / n).ToString("0.0").PadLeft(8)
                              + Percent(fellToBlow[c], seats[c]).PadLeft(9)
                              + Percent(fellToMist[c], seats[c]).PadLeft(8)
                              + (relics[c] / n).ToString("0.00").PadLeft(8));
            }

            if (Brief) return sb.ToString();

            // Who each field favours. Thin per cell - a fifth of the matches each - so it is for
            // spotting a field that hands one class the match, not for reading to a decimal.
            sb.Append("Wins by field".PadRight(18) + "maps".PadLeft(6) + "turns".PadLeft(7));
            for (int c = 0; c < classes; c++) sb.Append(ClassLibrary.Get((UnitClass)c).Name.PadLeft(9));
            sb.AppendLine();
            for (int f = 0; f < BattleMap.ThemeCount; f++)
            {
                sb.Append(BattleMap.ThemeName((MapTheme)f).PadRight(18) + fieldMatches[f].ToString().PadLeft(6)
                          + (fieldMatches[f] == 0 ? 0f : fieldTurns[f] / (float)fieldMatches[f]).ToString("0.0").PadLeft(7));
                for (int c = 0; c < classes; c++) sb.Append(Percent(fieldWins[f, c], fieldMatches[f]).PadLeft(9));
                sb.AppendLine();
            }
            return sb.ToString();
        }

        string Per(int total)
        {
            return matches == 0 ? "0" : (total / (float)matches).ToString("0.00");
        }

        int At(float fraction)
        {
            if (lengths.Count == 0) return 0;
            return lengths[Mathf.Clamp(Mathf.RoundToInt(fraction * (lengths.Count - 1)), 0, lengths.Count - 1)];
        }
    }
}
