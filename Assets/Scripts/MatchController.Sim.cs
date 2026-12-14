#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;

namespace TilesSkirmish
{
    /// <summary>
    /// Whole matches played with no room, no clock and no screen - every seat a bot, every turn
    /// resolved through <see cref="RunTurn"/>, the call a live match resolves through.
    ///
    /// It exists because balance here is a distribution, not a value, and "it compiled" says nothing
    /// about one. A playtest gives four people's adjectives about one match; this gives a class's
    /// share of a thousand. Bots are not people - they do not bluff and they never get bored - so
    /// what it measures is the rules under one consistent kind of play, which is the right thing to
    /// compare two versions of a rule with and the wrong thing to call a tier list.
    ///
    /// Editor only. Nothing in a build can reach it, and it never touches Photon: the seats are
    /// given bot actor numbers, so <see cref="RunTurn"/> asks <see cref="BotBrain"/> for every order
    /// exactly as it does for a hall's bots.
    /// </summary>
    public partial class MatchController
    {
        /// <summary>The turn <see cref="SimStep"/> last resolved, for a harness that wants its log.</summary>
        public TurnOutcome SimLastTurn { get; private set; }

        /// <summary>
        /// Musters a match on a map grown from <paramref name="seed"/>, one bot per entry of
        /// <paramref name="classes"/>. The same seed gives the same match: the muster and the bots
        /// both draw from UnityEngine.Random, which is seeded here.
        /// </summary>
        public void SimBegin(int seed, UnitClass[] classes)
        {
            // Awake does not run on a component added outside play mode, so nothing it sets up
            // can be assumed.
            if (bots == null) bots = new BotBrain(this);
            if (Units == null) Units = new List<UnitState>();
            if (Birds == null) Birds = new List<BirdState>();
            if (Relic == null) Relic = new RelicState();
            if (Fires == null) Fires = new List<FireState>();
            if (FiresOut == null) FiresOut = new List<int>();
            if (HighlightCells == null) HighlightCells = new List<int>();
            if (HitCells == null) HitCells = new List<int>();

            Random.InitState(seed);

            Map = new BattleMap(mapWidth, mapHeight, seed);
            CurrentSeed = seed;
            ZoneCenter = SafeCentre(Map);
            ZoneRadius = OpeningZoneRadius;
            TurnNumber = 0;
            WinnerActor = -1;

            Units.Clear();
            Birds.Clear();
            Fires.Clear();
            FiresOut.Clear();
            Relic.Cell = -1;
            submittedOrders.Clear();
            bots.Forget();
            BlowsTaken = null;
            SimLastTurn = null;

            int count = classes.Length;
            float spin = Random.value;
            int[] slots = ShuffledSlots(count);
            var taken = new List<int>();

            for (int i = 0; i < count; i++)
            {
                ClassDef def = ClassLibrary.Get(classes[i]);
                int cell = PickSpawn(Map, slots[i], count, spin, taken, ZoneCenter, ZoneRadius);
                taken.Add(cell);

                Units.Add(new UnitState
                {
                    ActorNumber = BotRoster.ActorFor(i),
                    Nick = def.Name + " " + (i + 1),
                    Class = classes[i],
                    Cell = cell,
                    Hp = def.MaxHp,
                    Alive = true,
                });
            }

            Phase = MatchPhase.Planning;
        }

        /// <summary>
        /// Shows this client the whole board while it still has a fighter on it, as a spectator
        /// sees it - for watching a playback that the fog would otherwise cut to one fighter's
        /// view. It lifts this screen's fog and nothing else: the bots still see through their
        /// own, and the log is still read as that fighter would read it.
        ///
        /// Not serialized: this half of the class is not in a build, and a public field the
        /// editor saved into the Game scene was a line there that a player's build never reads.
        /// </summary>
        [System.NonSerialized] public bool SimSeeAll;

        partial void LiftFog(ref bool lifted) { lifted = SimSeeAll; }

        /// <summary>The bots' own minds, for a harness that wants one of their turns explained. See <see cref="BotBrain.Ledger"/>.</summary>
        public BotBrain SimBots { get { return bots; } }

        /// <summary>
        /// Gives the local fighter's order as committing it on the board would, so a match being
        /// watched from the editor can have its own seat played without a hand on the mouse.
        /// </summary>
        public void SimOrder(OrderType type, int cell)
        {
            if (Phase == MatchPhase.Planning) SubmitOrder(type, cell);
        }

        /// <summary>
        /// Picks an order and rests the aiming cursor on a tile without committing it, as the
        /// arrow keys would - so the aim overlay can be photographed on a tile of the caller's
        /// choosing rather than wherever the mouse happens to be over the Game view.
        /// </summary>
        public void SimAim(OrderType type, int cell)
        {
            SelectOrderType(type);
            if (!HighlightCells.Contains(cell)) return;

            CursorCell = cell;
            CursorShown = true;
            hud.Refresh();
            RenderNow();
        }

        /// <summary>
        /// Brings the turn's deadline to now, on the host. With <see cref="planningSeconds"/>
        /// raised to minutes a moment can be set up and photographed without the clock running
        /// out under it, and this is what then lets the turn go without waiting those minutes.
        /// </summary>
        public void SimEndPlanning()
        {
            if (Phase == MatchPhase.Planning && Photon.Pun.PhotonNetwork.IsMasterClient)
                nextDeadline = Photon.Pun.PhotonNetwork.ServerTimestamp;
        }

        /// <summary>
        /// Brings a held deadline back to <paramref name="seconds"/> away, so the clock in the
        /// corner reads like a real turn again.
        ///
        /// The hold that <see cref="planningSeconds"/> buys costs a photograph its header: a
        /// moment set up over several snippets is photographed with ten minutes showing, which is
        /// the one thing in the picture that says it was staged. Call this in the *same* snippet
        /// as the shot - the capture takes that frame, so the turn going a few seconds later no
        /// longer matters. Nothing here lies about the clock: the deadline really does move, and
        /// the turn really does resolve when it says it will.
        /// </summary>
        public void SimShowClock(float seconds)
        {
            if (Phase == MatchPhase.Planning && Photon.Pun.PhotonNetwork.IsMasterClient)
                nextDeadline = Photon.Pun.PhotonNetwork.ServerTimestamp + Mathf.RoundToInt(seconds * 1000f);
        }

        /// <summary>Resolves one turn. False once the match is over, with nothing left to resolve.</summary>
        public bool SimStep()
        {
            if (AliveCount() <= 1) return false;

            SimLastTurn = RunTurn(false);
            return AliveCount() > 1;
        }

        /// <summary>The unit left standing, or -1 while two or more are - or when none is.</summary>
        public int SimWinner()
        {
            if (AliveCount() != 1) return -1;
            for (int i = 0; i < Units.Count; i++)
                if (Units[i].Alive) return i;
            return -1;
        }
    }
}
#endif
