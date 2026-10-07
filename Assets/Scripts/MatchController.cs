using System.Collections.Generic;
using System.Text;
using ExitGames.Client.Photon;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using Hashtable = ExitGames.Client.Photon.Hashtable;

namespace TilesSkirmish
{
    /// <summary>
    /// Drives the match. The master client is the only authority: it collects one order per player
    /// per turn, resolves them all simultaneously, and broadcasts the resulting state. Everything
    /// travels as RaiseEvent rather than RPCs, so no scene PhotonView / ViewID is needed.
    /// </summary>
    public partial class MatchController : MonoBehaviourPunCallbacks, IOnEventCallback
    {
        public static MatchController Instance { get; private set; }

        [Header("Wiring")]
        public BattleView view;
        public BattleHUD hud;

        [Header("Rules")]
        public int mapWidth = 14;
        public int mapHeight = 14;
        public float planningSeconds = 5f;

        [Tooltip("The planning window once every unit still standing is a bot. Nobody left alive " +
                 "is choosing anything, and the fallen are only watching - five seconds of an idle " +
                 "board between every turn made the end of a match a wait.")]
        public float botsOnlyPlanningSeconds = 1.5f;

        [Tooltip("Added to the first turn's planning window only. Nobody has seen the map before " +
                 "the horns sound, and five seconds to read the ground, find everyone in sight and " +
                 "choose a first move went mostly on the first two.")]
        public float openingGraceSeconds = 2f;

        public float resolveSeconds = 1.15f;
        public float warnAtSeconds = 2f;
        public int zoneShrinkEveryTurns = 3;

        [Tooltip("The safe radius the mist stops at. Measured as a circle, so 2 is 13 tiles, 1 is " +
                 "the centre and its four neighbours, and 0 is the centre tile alone - which is " +
                 "always ground you can stand on, because the host picks it that way.")]
        public int finalZoneRadius = 0;
        public int zoneBaseDamage = 5;
        public int waitHeal = 2;

        [Header("Relics")]
        [Tooltip("A relic can first be taken at the end of every turn whose number divides by this. " +
                 "0 fields none. One lies on the field at a time: an unclaimed one stays where it " +
                 "is and the next is not sent until it has gone.")]
        public int relicEveryTurns = 5;

        [Tooltip("How many orders everyone gets between a relic being foretold and it being taken, " +
                 "the one on the turn it ripens included. Three is two steps and an arrival, which " +
                 "is what lets a fighter three tiles off contest it rather than watch.")]
        public int relicWarmTurns = 3;

        [Tooltip("Health a relic gives. It may carry its taker past their maximum, by this much " +
                 "and no further - so it is worth taking at full health, and never worth two.")]
        public int relicHeal = 8;

        [Header("Blades")]
        [Tooltip("What a blow struck at arm's length still lands for, in percent of the whole, on " +
                 "a fighter who walked out from under it this turn. 0 and stepping away from a " +
                 "blade costs nothing again. Always at least one short of the whole blow.")]
        public int partingBlowPercent = 50;

        [Tooltip("One Photon hop's worth of slack, budgeted at both ends of the round trip: the " +
                 "host waits this long past the deadline for orders still in flight, and schedules " +
                 "playback to begin this long in the future so every client starts the animation " +
                 "together. Raise it for a room spread across regions; it costs twice this much " +
                 "per turn in dead air.")]
        public int latencyAllowanceMs = 150;

        [Header("Host watchdog")]
        [Tooltip("How far past its own deadline the host may fall before the room takes over from " +
                 "it. Well under Photon's peer timeout, so the room recovers before the server " +
                 "gives up on the host and throws them out of the match.")]
        public int hostStallMs = 2500;

        [Tooltip("Added per place in the takeover queue, so the lowest-numbered client still " +
                 "running frames usually claims the room uncontested.")]
        public int takeoverStaggerMs = 300;

        public MatchPhase Phase { get; private set; }
        public BattleMap Map { get; private set; }
        public List<UnitState> Units { get; private set; }

        /// <summary>Scouting birds on the field, at most one per player. See ResolveScouts.</summary>
        public List<BirdState> Birds { get; private set; }

        /// <summary>The relic on the field, if one lies there. Never null. See ResolveRelic.</summary>
        public RelicState Relic { get; private set; }

        /// <summary>Ground left burning by a blast. See ResolveFires.</summary>
        public List<FireState> Fires { get; private set; }

        public FogOfWar Fog { get; private set; }
        public int TurnNumber { get; private set; }
        public int ZoneCenter { get; private set; }
        public int ZoneRadius { get; private set; }
        public float TimeLeft { get; private set; }
        public OrderType PendingType { get; private set; }
        public int PendingTarget { get; private set; }
        public bool OrderLocked { get; private set; }
        public string Log { get; private set; }
        public int WinnerActor { get; private set; }

        public List<int> HighlightCells { get; private set; }
        public List<int> HitCells { get; private set; }

        /// <summary>Keyboard targeting cursor, -1 when no order type is being aimed.</summary>
        public int CursorCell { get; private set; }

        /// <summary>
        /// Whether the keyboard cursor should be drawn.
        ///
        /// Picking an order pre-aims the cursor so a keyboard player can press Enter straight away,
        /// but painting it immediately put a pulsing white tile on the board that a mouse player
        /// never asked for and could not explain. The cursor now exists from the moment an order is
        /// chosen and only becomes *visible* once an arrow key is actually pressed.
        /// </summary>
        public bool CursorShown { get; private set; }

        /// <summary>Tile under the mouse, -1 when the pointer is off the board or over the UI.</summary>
        public int HoverCell { get; private set; }

        /// <summary>
        /// What the tile inspector reads: the keyboard cursor while it is being used to aim,
        /// otherwise the mouse. A pre-aimed but unshown cursor does not count - it would have the
        /// inspector describing a tile nothing on screen is pointing at.
        /// </summary>
        /// <summary>
        /// The tile an order is genuinely being aimed at, or -1 when none is.
        ///
        /// One answer shared by the aim line, the order icon on the tile and the cover readout that
        /// floats over it, so the three cannot disagree about what you are pointing at. It is
        /// deliberately stricter than <see cref="InspectCell"/>: that describes whatever the pointer
        /// is over, including ground you could never reach, and drawing a line to an illegal tile
        /// would be promising a shot that is not on offer.
        /// </summary>
        public int AimedCell
        {
            get
            {
                if (Phase != MatchPhase.Planning || PendingType == OrderType.Wait) return -1;

                UnitState me = LocalUnit();
                if (me == null || !me.Alive) return -1;

                int cell = InspectCell;
                return cell >= 0 && HighlightCells.Contains(cell) ? cell : -1;
            }
        }

        public int InspectCell
        {
            get { return CursorShown && CursorCell >= 0 ? CursorCell : HoverCell; }
        }

        /// <summary>Playback state, valid while Phase is Resolving. ResolveT runs 0 -> 1.</summary>
        public float ResolveT { get; private set; }

        /// <summary>
        /// The clock every blow is drawn and heard on: <see cref="ResolveT"/> held back by
        /// <see cref="BlowDelay"/> and then run over what is left of the beat. Walks keep the plain
        /// clock. One remap rather than every effect constant nudged by hand, so the gap between the
        /// last step and the first blow is a single number and nothing can be left on the old one.
        /// </summary>
        public float BlowT
        {
            get { return Mathf.Clamp01((ResolveT - BlowDelay) / (1f - BlowDelay)); }
        }
        public int[] PrevCells { get; private set; }
        public byte[] TurnActions { get; private set; }
        public int[] TurnTargets { get; private set; }

        /// <summary>
        /// For each unit, the tile it was shouldered off this turn, or -1. Set only where another
        /// mover wanted the same ground: a walk refused because someone was already standing there
        /// is not a contest and stays -1.
        ///
        /// It exists purely so the view can play the contest out, and the simulation has no use for
        /// it once <see cref="ResolveMovement"/> has returned - a unit that lost a tile simply did
        /// not move, and its cell in the payload already says that. Without it the refusal was
        /// silent, and a tile fought for and lost looked exactly like Hold.
        /// </summary>
        public int[] ShovedOff { get; private set; }

        /// <summary>
        /// For each unit, the tile it walked at and found already held, or -1. The other half of
        /// <see cref="ShovedOff"/>: nobody contested this ground, its occupant simply was not
        /// leaving, so there is no winner and nothing was fought over.
        ///
        /// Kept apart from the contest rather than merged into it because the two read differently
        /// on the board. A shove is a collision - the loser is thrown clear of ground it had a foot
        /// on - where this is a step that was stopped, and drawing them the same way would say a
        /// fight happened where none did.
        /// </summary>
        public int[] Balked { get; private set; }

        /// <summary>
        /// For each unit, the tile it was standing on when a blow drove it back, or -1. Unlike the
        /// two above, this one really moved somebody - their cell in the payload is already the
        /// tile they landed on, and this is where they were thrown *from*.
        ///
        /// Both ends are needed because a unit can walk and then be hit. Given only the
        /// start-of-turn snapshot and the final cell, the view draws one smooth stroll along a line
        /// the unit never took; given the middle, it can walk them to where they stood and throw
        /// them from there. And without any of it a shove is drawn as a stroll, which is the same
        /// class of lie as a contest that looked like Hold.
        /// </summary>
        public int[] KnockedFrom { get; private set; }

        /// <summary>
        /// What each unit's health did in the turn now playing, indexed like Units: negative for
        /// damage taken - blows and mist together, after cover and guarding - and positive for
        /// health recovered by holding. A unit that is hit does not heal, so one signed number
        /// covers both. Null before the first turn resolves. Presentation only: the view pops it
        /// over the unit, and nothing in the simulation reads it back.
        /// </summary>
        public int[] TurnHealthChange { get; private set; }

        /// <summary>
        /// Health each unit was given this turn by something other than holding - a relic -
        /// indexed like Units. Kept apart from
        /// <see cref="TurnHealthChange"/> because it is a second event with its own cause, and
        /// folded into one figure a fighter hit for seven while lifting a relic read "+1".
        /// </summary>
        public int[] TurnBoons { get; private set; }

        /// <summary>
        /// What happened to each unit this turn that the board has to draw and the cells and
        /// health cannot say: <see cref="MarkAmbush"/> and the rest, or'd together. For the view
        /// alone, like <see cref="ShovedOff"/>.
        /// </summary>
        public byte[] TurnMarks { get; private set; }

        /// <summary>Struck a blow out of hiding that landed.</summary>
        public const byte MarkAmbush = 1;

        /// <summary>Turned a blow back from behind a guard.</summary>
        public const byte MarkRiposte = 2;

        /// <summary>Took a relic.</summary>
        public const byte MarkRelic = 4;

        /// <summary>Walked out from under a blade and was caught by it all the same. See PartingBlow.</summary>
        public const byte MarkParting = 8;

        /// <summary>Was burned by ground left burning, rather than by the blast that lit it.</summary>
        public const byte MarkBurned = 16;

        /// <summary>Was left standing on a last breath when every remaining fighter fell together.</summary>
        public const byte MarkLastBreath = 32;

        public bool Marked(int index, byte mark)
        {
            return TurnMarks != null && index >= 0 && index < TurnMarks.Length && (TurnMarks[index] & mark) != 0;
        }

        /// <summary>
        /// The tile a relic left the field from in the turn now playing, or -1, and the unit that
        /// took it - -1 when the mist did. The relic itself is already gone from
        /// <see cref="Relic"/> by the time the turn is drawn, and the view needs somewhere to
        /// play it leaving.
        /// </summary>
        public int RelicGoneFrom { get; private set; }
        public int RelicTakenBy { get; private set; }

        /// <summary>
        /// Whether a unit was alive when the turn now playing began. Only meaningful during
        /// playback; the view asks it so a unit that fell on some earlier turn is not drawn back
        /// onto its death tile just because it is still in the start-of-turn snapshot.
        /// </summary>
        public bool AliveAtTurnStart(int index)
        {
            return prevAlive != null && index >= 0 && index < prevAlive.Length && prevAlive[index];
        }

        bool pendingFinish;
        int pendingWinner = -1;
        bool[] prevAlive;
        bool warned;
        bool swingPlayed;
        bool impactPlayed;
        bool shovePlayed;

        /// <summary>A relic was foretold by the turn now playing, so its horn is owed when planning opens.</summary>
        bool relicRose;

        /// <summary>
        /// The safe radius as this turn's planning opened, and whether the result closed it. A
        /// snapshot rather than the live value, for the reason PrevCells travels in the payload:
        /// the host has already shrunk its own ZoneRadius by the time its result comes back to it.
        /// </summary>
        int zoneRadiusAtOpen;
        bool zoneClosed;

        /// <summary>Absolute Photon ServerTimestamp (ms) at which the next turn resolves.</summary>
        int nextDeadline;

        /// <summary>Set once per stall so the room asks to take over once, not once a frame.</summary>
        bool takeoverAsked;

        /// <summary>Set on whoever won a takeover, and spent by the next resolve's log line.</summary>
        bool announceTakeover;

        /// <summary>
        /// Turn each unit fell on, and turn each one walked out on, by actor number. Both feed the
        /// end-of-match summary and nothing else. Kept apart because "died on turn 11" and "quit on
        /// turn 11" are the same row to the simulation and completely different answers to the only
        /// question a playtest is really asking.
        ///
        /// Both are filled from state every client already has - deaths from the turn payload,
        /// departures from OnPlayerLeftRoom - so the summary needs nothing added to the wire.
        /// </summary>
        readonly Dictionary<int, int> fellOnTurn = new Dictionary<int, int>();
        readonly Dictionary<int, int> leftOnTurn = new Dictionary<int, int>();

        /// <summary>
        /// What each attacker landed on each victim this turn, victim-major, sized to the roster. Set
        /// only while the host resolves: it is what turns a death into a kill for someone, and
        /// <see cref="Strike"/> is the one place that knows who hit whom.
        /// </summary>
        int[] blowsBy;

        /// <summary>
        /// The turn's <see cref="TurnMarks"/> and <see cref="TurnBoons"/> while they are being
        /// written, and what each unit's blows gain this turn for having been struck out of hiding
        /// (percent; 0 for everyone seen). Set only while the host resolves, like blowsBy.
        /// </summary>
        byte[] turnMarks;
        int[] turnBoons;
        int[] strikeBonus;

        /// <summary>
        /// The tile each unit walked off this turn by a plain step that landed, or -1 - a skill
        /// that moved it does not count. What <see cref="PartingBlow"/> asks: a blade follows
        /// someone who turned and walked, not someone who dashed or vanished clear.
        /// </summary>
        int[] walkedFrom;

        /// <summary>
        /// The ring direction each unit charged along this turn, or -1. Written by the run in
        /// <see cref="ResolveMovement"/> and read by the blow in <see cref="ResolveOffence"/>,
        /// which cannot ask the cast again - the cooldown is already spent by then.
        /// </summary>
        int[] chargeHeading;

        /// <summary>
        /// What blows - not the mist - took from each unit on the turn just resolved, indexed like
        /// Units. Host only, and read only by <see cref="BotBrain"/>: a player shot by an archer out
        /// of sight still reads "shoots you for 8" in the log, and a bot that was not told the same
        /// held still to heal on the tile it was being shot on until it died there.
        /// </summary>
        public int[] BlowsTaken { get; private set; }

        const float SwingAt = 0.15f;
        const float ImpactAt = 0.42f;

        /// <summary>
        /// The beat by which every walk, dash and blink has reached its tile. Movement resolves
        /// before any blow, so a unit that stepped out of an arrow's path was never there when it
        /// landed - and the playback has to say so. Walks used to fill the whole beat, which left a
        /// fighter who had dodged still two-thirds of the way onto the struck tile when the burst
        /// went off over him, and a dodge read as a hit. Kept ahead of the earliest blow (the
        /// volley's first arrow and the slash, both at 0.32 on <see cref="BlowT"/>, so 0.40 here).
        ///
        /// 0.30 on an undelayed blow clock was tried first and read as scurrying; the walk got its
        /// time back from holding the blows a moment instead.
        /// </summary>
        public const float ArriveAt = 0.40f;

        /// <summary>How far into the beat the blow clock starts. See <see cref="BlowT"/>.</summary>
        public const float BlowDelay = 0.12f;

        /// <summary>
        /// The beat on which two units contesting one tile meet: the winner arrives here like any
        /// other walker, and the loser is thrown back from here, so this is the instant of the shove -
        /// and the instant its thud has to sound. Shared with the view rather than kept as a second
        /// number in <see cref="BattleView"/>, because a sound drifting off the frame it belongs to
        /// is the one thing everybody notices.
        /// </summary>
        public const float ShoveAt = ArriveAt;

        /// <summary>
        /// Both counters tick down on the turn they are set, so the number is inclusive of the cast
        /// itself: 3 is the turn it was cast plus the two after it.
        /// </summary>
        const int VanishTurns = 3;
        const int RevealTurns = 2;

        /// <summary>
        /// Tiles the muster tries to leave between any two spawns. Three, because that is what the
        /// old fixed ring happened to deliver at eight players and nobody complained about the
        /// openings it gave. It is a preference, not a promise - a crowded map lowers the bar rather
        /// than failing to seat somebody.
        /// </summary>
        const int ElbowRoom = 3;

        /// <summary>
        /// How near the middle a spawn may open. The muster is a ring, so the ground inside it is the
        /// emptiest on the board - which is exactly what a search hunting for elbow room walks toward.
        /// At eight players that seated someone within two tiles of the safe centre in a third of
        /// matches, and on it outright in one in a hundred. That tile is where the mist finally
        /// closes; being handed it at turn 0 is not a start, it is a win with steps.
        /// </summary>
        const int MusterStandoff = 3;


        readonly Dictionary<int, Order> submittedOrders = new Dictionary<int, Order>();
        readonly List<int> scratch = new List<int>();
        Camera cam;

        /// <summary>Plays the bot seats. Only ever consulted on the master - see ResolveTurn.</summary>
        BotBrain bots;

        void Awake()
        {
            Instance = this;
            bots = new BotBrain(this);
            Units = new List<UnitState>();
            Birds = new List<BirdState>();
            Relic = new RelicState();
            Fires = new List<FireState>();
            RelicGoneFrom = -1;
            RelicTakenBy = -1;
            HighlightCells = new List<int>();
            HitCells = new List<int>();
            Phase = MatchPhase.Waiting;
            Log = string.Empty;
            WinnerActor = -1;
        }

        void Start()
        {
            cam = Camera.main;

            // AutomaticallySyncScene can pull a client into this scene a frame or two before its
            // own room join has completed. Bouncing straight back to the lobby in that window sends
            // it Lobby -> Game -> Lobby -> Game, which reads on screen as a hard flicker. Wait for
            // OnJoinedRoom instead, and only leave once Photon has actually dropped us.
            if (!PhotonNetwork.InRoom)
            {
                if (!PhotonNetwork.IsConnected) SceneManager.LoadScene("Lobby");
                return;
            }

            hud.Refresh();
        }

        public override void OnJoinedRoom()
        {
            // Only reached when the join landed after this scene had already loaded.
            hud.Refresh();
        }

        /// <summary>
        /// The planning window for the turn being planned. Shorter once only bots are standing.
        ///
        /// Derived rather than sent, and that constrains it: every client splits the shared
        /// deadline into playback and planning with this figure, so it must come out the same
        /// everywhere. It reads only who is alive and who is a bot, which every client holds
        /// identically once a turn result is applied - which is also why ResolveTurn sets the
        /// deadline again after the turn, when the host's Units match what it is about to send.
        /// </summary>
        public float PlanningSeconds { get { return OnlyBotsStanding() ? botsOnlyPlanningSeconds : planningSeconds; } }

        int PlanningMs { get { return Mathf.RoundToInt(PlanningSeconds * 1000f); } }

        /// <summary>
        /// Whether everyone still standing is a bot. The planning window shortens on it, and the HUD
        /// says so - an unexplained change of pace reads as the game having broken.
        /// </summary>
        public bool OnlyBotsStanding()
        {
            bool anyone = false;
            for (int i = 0; i < Units.Count; i++)
            {
                if (!Units[i].Alive) continue;
                if (!BotRoster.IsBot(Units[i].ActorNumber)) return false;
                anyone = true;
            }
            return anyone;
        }
        int ResolveMs { get { return Mathf.Max(1, Mathf.RoundToInt(resolveSeconds * 1000f)); } }

        /// <summary>
        /// Milliseconds until the deadline on Photon's server-synced clock. Plain int subtraction
        /// is deliberate: ServerTimestamp wraps, and two's-complement wrap-around cancels out.
        /// </summary>
        int MsUntilDeadline()
        {
            return nextDeadline - PhotonNetwork.ServerTimestamp;
        }

        void Update()
        {
            if (Phase != MatchPhase.Resolving && Phase != MatchPhase.Planning) return;
            if (!PhotonNetwork.InRoom) return;

            UpdateHover();

            // Before the Resolving branch returns, so a preview raised during planning is cleared
            // rather than left painted over the playback that follows it.
            UpdatePreview();

            // Both phases are derived from one shared deadline rather than accumulated locally,
            // so every client agrees on the clock and a backgrounded tab snaps straight to the
            // correct time instead of resuming seconds behind.
            int msLeft = MsUntilDeadline();
            int playbackLeft = msLeft - PlanningMs;

            if (Phase == MatchPhase.Resolving)
            {
                ResolveT = Mathf.Clamp01(1f - playbackLeft / (float)ResolveMs);

                if (!swingPlayed && BlowT >= SwingAt) { swingPlayed = true; PlaySwingSounds(); }
                if (!impactPlayed && BlowT >= ImpactAt)
                {
                    impactPlayed = true;
                    PlayImpactSounds();
                    hud.ShowFallen(FallenThisTurn());
                }
                if (!shovePlayed && ResolveT >= ShoveAt) { shovePlayed = true; PlayShoveSounds(); }

                RenderNow();

                if (playbackLeft > 0) return;

                FinishPlayback();
                if (Phase != MatchPhase.Planning) return;
            }

            TimeLeft = Mathf.Max(0f, msLeft / 1000f);

            if (!warned && TimeLeft <= warnAtSeconds && TimeLeft > 0f)
            {
                warned = true;
                UnitState me = LocalUnit();
                if (me != null && me.Alive && !OrderLocked) AudioBank.PlayTurnWarning();
            }

            // Input closes exactly when the clock does, and the host goes on listening for one
            // latency allowance afterwards. That pairing is the point: anything you were *allowed*
            // to enter has a whole hop to reach the host before it stops counting.
            //
            // It used to be the other way round. Input stayed open until your own copy of the
            // result arrived, and the host stopped listening the instant its clock hit zero - so an
            // order given in the last fraction of a second was accepted locally, played its confirm
            // sound, locked the order bar, and then simply never happened. Worse, the host filed it
            // *after* clearing the table, so the straggler sat in submittedOrders and fired on the
            // following turn as a move nobody had asked for.
            if (msLeft > 0)
            {
                HandleKeyboard();
                HandleClick();
                HandleTouchAim();
            }
            else ForgetAimTouch();

            Redraw();

            if (PhotonNetwork.IsMasterClient && msLeft <= -latencyAllowanceMs) ResolveTurn();

            WatchTheHost();
        }

        /// <summary>
        /// How far the host has overrun the deadline it set itself, in milliseconds. Zero on the
        /// host, outside a room, and in any phase where nobody is waiting on a resolve.
        /// </summary>
        public int HostOverdueMs
        {
            get
            {
                if (!PhotonNetwork.InRoom || PhotonNetwork.IsMasterClient) return 0;
                if (Phase != MatchPhase.Planning) return 0;

                // Net of the allowance, because a host sitting in its own grace window is not late
                // - it is doing the thing that stops late orders being dropped.
                int overdue = -MsUntilDeadline() - latencyAllowanceMs;
                return overdue > 0 ? overdue : 0;
            }
        }

        /// <summary>The host has stopped resolving and the board is waiting on nothing.</summary>
        public bool HostStalled { get { return HostOverdueMs >= hostStallMs; } }

        /// <summary>
        /// Takes the room off a host that has stopped resolving turns.
        ///
        /// On WebGL a hidden tab stops the player loop, and PUN's WebGL keepalive is an
        /// InvokeRepeating driven by that same loop rather than the background thread it uses
        /// everywhere else - so a backgrounded host stops answering the server as well as stops
        /// resolving. Photon notices eventually and elects someone new, but that is around ten
        /// seconds of a board that does not move and no word about why, and it ends with the host
        /// dropped from the match rather than merely skipped. Claiming the room earlier keeps the
        /// turn moving and keeps them in it.
        ///
        /// It also covers the case Photon never times out at all: a host throttled rather than
        /// hidden goes on answering pings perfectly well while resolving far too slowly to play
        /// against.
        ///
        /// Every candidate proposes *itself* and never a neighbour. The whole point is that the
        /// new host is demonstrably still running frames, and a client that has frozen cannot
        /// nominate itself. `Room.SetMasterClient` is a compare-and-set on the room's
        /// MasterClientId, so several asking at once is safe - the server takes the first and
        /// refuses the rest - and the stagger only stops a higher-numbered client from beating the
        /// lowest one to it for no reason.
        /// </summary>
        void WatchTheHost()
        {
            if (!HostStalled)
            {
                takeoverAsked = false;
                return;
            }

            if (takeoverAsked) return;
            if (HostOverdueMs < hostStallMs + TakeoverRank() * takeoverStaggerMs) return;

            takeoverAsked = true;
            PhotonNetwork.SetMasterClient(PhotonNetwork.LocalPlayer);
        }

        /// <summary>
        /// This client's place in the queue to take over: how many players that are not the
        /// current host sort ahead of it by actor number. Every client computes the same queue.
        /// </summary>
        int TakeoverRank()
        {
            int mine = PhotonNetwork.LocalPlayer.ActorNumber;
            int host = PhotonNetwork.MasterClient != null ? PhotonNetwork.MasterClient.ActorNumber : -1;

            int rank = 0;
            Player[] players = PhotonNetwork.PlayerList;
            for (int i = 0; i < players.Length; i++)
                if (players[i].ActorNumber != host && players[i].ActorNumber < mine) rank++;

            return rank;
        }

        /// <summary>Closes the playback beat and opens the next planning window (or the result screen).</summary>
        void FinishPlayback()
        {
            ResolveT = 1f;
            HitCells.Clear();

            if (pendingFinish)
            {
                pendingFinish = false;
                WinnerActor = pendingWinner;
                Phase = MatchPhase.Finished;
                if (Fog != null) Fog.RevealAll();
                AnnounceResult();
            }
            else
            {
                Phase = MatchPhase.Planning;
                warned = false;

                // As the planning window it is announced for opens, with the log line that says
                // where - not on the beat the blows landed, where it would be one more sound in
                // the busiest moment of the turn and about none of it.
                if (relicRose) AudioBank.PlayRelicRise();
            }

            relicRose = false;
            hud.Refresh();
            RenderNow();
        }

        void AnnounceResult()
        {
            bool won = PhotonNetwork.InRoom && WinnerActor == PhotonNetwork.LocalPlayer.ActorNumber;
            if (won) AudioBank.PlayVictory();
            else AudioBank.PlayDefeat();

            // Also to the log, so it survives on whichever client can be bothered to look: the
            // player log on a desktop build, the browser console on WebGL.
            Debug.Log(MatchSummary() + "\n" + MatchTallies());
        }

        /// <summary>
        /// A plain-text account of the match, for pasting wherever the playtest is being discussed.
        ///
        /// <paramref name="coloured"/> is for the result screen only, which paints the names as the
        /// log does. Everywhere else this deliberately carries no Ink markup: everything else the HUD prints is rich text, and
        /// `&lt;color=#8FD694&gt;` pasted into Discord is worse than useless. It answers the three
        /// things a playtest can measure - how long a match runs, which class took it, and whether
        /// anyone left before the end. The fourth question, whether five seconds is the right turn
        /// length, is not a number and no summary is going to produce it.
        ///
        /// Length is given in turns first because that is exact and identical on every client. The
        /// time beside it is nominal - turns times the turn length - not a wall clock, so a match
        /// that stalled on a frozen host still reports the length it was played at.
        /// </summary>
        public string MatchSummary(bool coloured = false)
        {
            var sb = new StringBuilder();

            // Two allowances a turn: one waiting for stragglers, one leading into playback.
            float perTurn = planningSeconds + resolveSeconds + latencyAllowanceMs * 2 / 1000f;
            int seconds = Mathf.RoundToInt(TurnNumber * perTurn + openingGraceSeconds);
            sb.Append("TilesSkirmish ").Append(Application.version);

            // Which field it was fought on, because "the Mage won" and "the Mage won in the
            // Deepwood" are different findings.
            if (Map != null) sb.Append(" - ").Append(BattleMap.ThemeName(Map.Theme));

            sb.Append(" - ").Append(Units.Count).Append(Units.Count == 1 ? " player, " : " players, ")
              .Append(TurnNumber).Append(TurnNumber == 1 ? " turn" : " turns")
              .Append(" (~").Append(seconds / 60).Append("m").Append(seconds % 60).Append("s)");

            int[] order = StandingOrder();
            for (int k = 0; k < order.Length; k++)
            {
                UnitState unit = Units[order[k]];
                sb.Append('\n').Append("  ").Append(coloured ? NameOnScreen(unit) : unit.Nick)
                  .Append(" (").Append(ClassLibrary.Get(unit.Class).Name).Append(") ");

                int turn;
                if (unit.ActorNumber == WinnerActor) sb.Append("held the field");
                else if (leftOnTurn.TryGetValue(unit.ActorNumber, out turn)) sb.Append("left on turn ").Append(turn);
                else if (fellOnTurn.TryGetValue(unit.ActorNumber, out turn)) sb.Append("fell on turn ").Append(turn);
                else if (unit.Alive) sb.Append("still standing");
                else sb.Append("fell");
            }

            return sb.ToString();
        }

        /// <summary>
        /// A name as the result screen shows it: in its ring colour, or gold if it is yours - the
        /// same as the battle log, so the colour you watched all match still says who is who.
        /// </summary>
        public string NameOnScreen(UnitState unit)
        {
            return unit.ActorNumber == LocalActorNumber
                ? Ink.YourName(unit.Nick)
                : Ink.Name(unit.ActorNumber, unit.Nick);
        }

        /// <summary>
        /// Seats in the order they lasted: the winner, anyone still standing, then everyone else by
        /// the turn they fell or left, latest first. Seat order was the order people happened to
        /// join the hall, which put the winner wherever they had sat down. Ties keep seat order.
        /// </summary>
        int[] StandingOrder()
        {
            var order = new int[Units.Count];
            var lasted = new int[Units.Count];

            for (int i = 0; i < Units.Count; i++)
            {
                order[i] = i;

                int turn;
                UnitState unit = Units[i];
                if (unit.ActorNumber == WinnerActor) lasted[i] = int.MaxValue;
                else if (leftOnTurn.TryGetValue(unit.ActorNumber, out turn)) lasted[i] = turn;
                else if (fellOnTurn.TryGetValue(unit.ActorNumber, out turn)) lasted[i] = turn;
                else if (unit.Alive) lasted[i] = int.MaxValue - 1;
                else lasted[i] = -1;
            }

            // Insertion sort: eight seats at most, and it is stable, which Array.Sort is not.
            for (int i = 1; i < order.Length; i++)
            {
                int seat = order[i], j = i - 1;
                while (j >= 0 && lasted[order[j]] < lasted[seat]) { order[j + 1] = order[j]; j--; }
                order[j + 1] = seat;
            }
            return order;
        }

        /// <summary>
        /// Damage dealt, damage taken and kills for every seat, in the order of
        /// <see cref="MatchSummary"/>, padded into columns for the log. The screen shows only the
        /// viewer's own (<see cref="YourTallies"/>); the log keeps the whole table because it is
        /// what a playtest pastes, and balance is read across the room, not from one seat.
        /// </summary>
        public string MatchTallies()
        {
            var sb = new StringBuilder();
            AppendTallyRow(sb, "", "Dealt", "Taken", "Kills", "Relics");

            int[] order = StandingOrder();
            for (int k = 0; k < order.Length; k++)
            {
                UnitState unit = Units[order[k]];
                sb.Append('\n');
                AppendTallyRow(sb, unit.Nick, unit.DamageDealt.ToString(),
                    unit.DamageTaken.ToString(), unit.Kills.ToString(), unit.Relics.ToString());
            }
            return sb.ToString();
        }

        static void AppendTallyRow(StringBuilder sb, string name, string dealt, string taken, string kills,
            string relics)
        {
            sb.Append("  ").Append(name.PadRight(20)).Append(dealt.PadLeft(6))
              .Append(taken.PadLeft(7)).Append(kills.PadLeft(7)).Append(relics.PadLeft(8));
        }

        /// <summary>
        /// The viewer's own damage dealt, damage taken and kills, for the result screen's corner,
        /// with the figures in a column of their own. Empty for anyone without a unit in the match -
        /// a spectator has no numbers, and a row of zeros would say they fought and did nothing.
        /// </summary>
        public string YourTallies()
        {
            int index = LocalUnitIndex();
            if (index < 0 || index >= Units.Count) return string.Empty;

            UnitState unit = Units[index];
            return "Damage dealt<pos=80%>" + unit.DamageDealt
                   + "\nDamage taken<pos=80%>" + unit.DamageTaken
                   + "\nKills<pos=80%>" + unit.Kills
                   + "\nRelics<pos=80%>" + unit.Relics;
        }

        /// <summary>
        /// Whether this screen may hear what a unit did this turn: it was in sight where it started
        /// or where it ended. A unit hidden from the viewer is heard nowhere - a footstep inside
        /// your vision from a Rogue you cannot see says where it is as plainly as drawing it would.
        /// </summary>
        bool AudibleAt(int index)
        {
            if (Fog == null) return false;
            if (IsHiddenFrom(Units[index], LocalActorNumber)) return false;
            if (Fog.IsVisible(Units[index].Cell)) return true;
            return PrevCells != null && index < PrevCells.Length && Fog.IsVisible(PrevCells[index]);
        }

        /// <summary>
        /// The one sound a unit that has just vanished still makes: the shroud closing where it
        /// stood, which the board draws for anyone watching that tile. Asked of the tile it left,
        /// never the one it went to - that is the arrival puff's leak all over again.
        /// </summary>
        bool VanishAudibleAt(int index)
        {
            if (Fog == null || PrevCells == null || index >= PrevCells.Length) return false;
            return !IsHiddenFrom(Units[index], LocalActorNumber) || Fog.IsVisible(PrevCells[index]);
        }

        /// <summary>A blow that lands in sight is heard even when whoever threw it is out of sight.</summary>
        bool LandsInSight(int index)
        {
            return Fog != null && TurnTargets != null && index < TurnTargets.Length
                   && TurnTargets[index] >= 0 && Fog.IsVisible(TurnTargets[index]);
        }

        /// <summary>
        /// One sound per distinct cue, so eight players do not produce eight swings. Which sound is
        /// the skill's or the class's own <see cref="SoundCue"/> - never a test on the class here.
        /// </summary>
        void PlaySwingSounds()
        {
            if (TurnActions == null) return;

            bool moved = false;
            var cues = new bool[System.Enum.GetValues(typeof(SoundCue)).Length];

            for (int i = 0; i < Units.Count && i < TurnActions.Length; i++)
            {
                var action = (OrderType)TurnActions[i];
                ClassDef def = ClassLibrary.Get(Units[i].Class);
                bool walked = PrevCells != null && i < PrevCells.Length && PrevCells[i] != Units[i].Cell;

                SkillDef skill = action == OrderType.Move || action == OrderType.Attack
                    ? null
                    : def.SkillAt(ClassLibrary.SkillSlot(action));

                if (skill != null && skill.Kind == SkillKind.Vanish)
                {
                    if (VanishAudibleAt(i)) cues[(int)skill.Cue] = true;
                    continue;
                }

                if (!AudibleAt(i))
                {
                    // Blasts and bolts are seen where they land, so they are heard there too.
                    bool thrown = skill != null && (skill.Kind == SkillKind.AreaBlast || skill.Kind == SkillKind.Bolt);
                    if (thrown && LandsInSight(i)) cues[(int)skill.Cue] = true;
                    continue;
                }

                if (action == OrderType.Move)
                {
                    if (walked) moved = true;
                    continue;
                }

                if (action == OrderType.Attack)
                {
                    cues[(int)def.AttackCue] = true;
                    continue;
                }

                if (skill == null) continue;

                // A dash that was refused its tile went nowhere, and there was nothing to rush through.
                if (skill.Kind == SkillKind.Dash && !walked) continue;

                // A charge is a run and then the class's own blow, so it is heard as both - and
                // as the blow alone when it was stopped before its first step.
                if (skill.Kind == SkillKind.Charge)
                {
                    cues[(int)def.AttackCue] = true;
                    if (!walked) continue;
                }
                cues[(int)skill.Cue] = true;
            }

            if (moved) AudioBank.PlayStep();
            for (int c = 0; c < cues.Length; c++)
                if (cues[c]) AudioBank.Play((SoundCue)c);
        }

        /// <summary>
        /// One thud for all the shoving in a turn, on the beat the figures meet.
        ///
        /// Only a contest makes this sound. A step turned back at a tile somebody was holding is
        /// drawn - see BattleView.BalkCurve - and heard by nobody, which is the whole distinction:
        /// the sound means two fighters wanted the same ground, not that one of them could not
        /// have it. Gated on hearing the unit that was shoved, like every other sound - the clip is
        /// not positional, so it gives away no more than the log line naming them already does.
        /// </summary>
        void PlayShoveSounds()
        {
            for (int i = 0; i < Units.Count; i++)
            {
                if (!AudibleAt(i)) continue;

                // Two different events, one sound. A tile contest and a blow driving someone back
                // are both mass hitting mass, and the clip is already what that sounds like - so
                // the Warlock's shove borrows it rather than earning a near-identical second one.
                bool contested = ShovedOff != null && i < ShovedOff.Length && ShovedOff[i] >= 0;
                bool driven = KnockedFrom != null && i < KnockedFrom.Length && KnockedFrom[i] >= 0;
                if (!contested && !driven) continue;

                AudioBank.PlayShove();
                break;
            }
        }

        void PlayImpactSounds()
        {
            for (int i = 0; i < HitCells.Count; i++)
            {
                if (!Fog.IsVisible(HitCells[i])) continue;
                AudioBank.PlayImpact();
                BoardCamera.Shake(0.05f);
                break;
            }

            if (zoneClosed) AudioBank.PlayMist();

            // Heard by the whole room, like the line that says it was taken: the relic leaving
            // the board is public, whoever lifted it.
            if (RelicGoneFrom >= 0 && RelicTakenBy >= 0) AudioBank.PlayRelicTake();

            // Only your own recovery, and only when it was real: the figure over an opponent's
            // tile already says they held, and a chime for it would be a sound about someone else.
            int local = LocalUnitIndex();
            if (local >= 0 && TurnHealthChange != null && local < TurnHealthChange.Length
                && TurnHealthChange[local] > 0 && Units[local].Alive)
                AudioBank.PlayHeal();

            if (prevAlive == null) return;
            for (int i = 0; i < Units.Count && i < prevAlive.Length; i++)
            {
                if (!prevAlive[i] || Units[i].Alive) continue;
                AudioBank.PlayDeath();

                // Felt as well as heard, where it was seen: the board gives a harder knock for a
                // fall than for a blow. Asked of the fog like the figure over the tile is.
                if (Fog.IsVisible(Units[i].Cell) && !IsHiddenFrom(Units[i], LocalActorNumber)) BoardCamera.Shake(0.11f);
                break;
            }
        }

        // ------------------------------------------------------------ local input

        void UpdateHover()
        {
            HoverCell = -1;
            if (cam == null || Map == null) return;
            if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()) return;
            if (!OnBoard(Input.mousePosition)) return;

            int cell;
            if (view.WorldToCell(cam.ScreenToWorldPoint(Input.mousePosition), out cell)) HoverCell = cell;
        }

        /// <summary>
        /// Whether a screen point is over the board's own viewport. The whole screen on a wide
        /// layout; on a tall one only the gap between the panels (see BoardCamera). A point over a
        /// panel's empty corner is not over a raycast target, so the UI test alone let it through,
        /// and ScreenToWorldPoint then happily named the tile hidden under that panel.
        /// </summary>
        bool OnBoard(Vector3 screen)
        {
            return cam.pixelRect.Contains(screen);
        }

        /// <summary>
        /// A mouse click commits the tile under it; hovering has already shown the shot. A touch
        /// also arrives here as a click, but a finger has no hover, so touch is
        /// <see cref="HandleTouchAim"/>'s and is left alone.
        /// </summary>
        void HandleClick()
        {
            if (Input.touchCount > 0) return;
            if (!Input.GetMouseButtonDown(0)) return;
            if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()) return;
            if (cam == null || !OnBoard(Input.mousePosition)) return;

            int cell;
            if (!view.WorldToCell(cam.ScreenToWorldPoint(Input.mousePosition), out cell)) return;
            if (!HighlightCells.Contains(cell)) return;

            CursorCell = cell;
            SubmitOrder(PendingType, cell);
        }

        // ------------------------------------------------------------ touch aiming
        //
        // A finger has no hover, so on a touch screen the keyboard cursor is the aim - shown
        // cursor, then commit, which is the touch contract this project keeps the cursor for. Two
        // ways in, once an order is picked:
        //
        //  - Tap a tile to aim at it, which draws the line, the cover figure and the inspector,
        //    and tap the same tile again to commit. Committing on the first tap gave a phone player
        //    no way to read a shot before taking it.
        //  - Press, drag the aim where you want it, and lift to commit. The aim follows the finger
        //    over tiles the order can reach and waits on the last of them over ones it cannot, so
        //    the line always shows what lifting will do. Dragged off the board, the aim hides and
        //    lifting cancels the order, as Esc does.
        //
        // A press held still for HoldToDrag counts as a drag too, so lifting it commits.

        /// <summary>
        /// True while a finger aiming an order is off the board: lifting it now cancels, the aim is
        /// hidden so nothing promises a shot that lifting will not take, and the hint says so.
        /// </summary>
        public bool DragCancelling { get; private set; }

        /// <summary>How long a press may rest before it is a drag rather than a tap.</summary>
        const float HoldToDrag = 0.4f;

        int aimFinger = -1;
        Vector2 aimFrom;
        float aimSince;
        bool aimDragging;

        /// <summary>The press landed on the tile already aimed at, so a quick lift is the second tap.</summary>
        bool aimArmed;

        /// <summary>
        /// Whether the aim was showing when the finger left the board, so coming back shows it again
        /// - and only then: an order is pre-aimed for the keyboard, and that tile was never pointed at.
        /// </summary>
        bool aimHidden;

        /// <summary>
        /// Follows one finger from press to lift. A frame with no touches in it is not a lift: a
        /// phone reports a resting finger every frame, but the Device Simulator only reports one in
        /// frames where it moved or changed, and treating the gaps as lifts dropped every aim
        /// before its real lift arrived - so nothing a finger did there ever committed. Only an
        /// Ended or Canceled phase ends a touch; a new press starts over; the turn's end lets go
        /// of whatever is left (see <see cref="ForgetAimTouch"/>).
        /// </summary>
        void HandleTouchAim()
        {
            for (int i = 0; i < Input.touchCount; i++)
            {
                Touch touch = Input.GetTouch(i);

                if (touch.phase == TouchPhase.Began && (aimFinger < 0 || touch.fingerId == aimFinger))
                {
                    if (aimFinger >= 0) ForgetAimTouch();
                    BeginAimTouch(touch);
                    continue;
                }

                // A tap short enough to start and end between two frames arrives as a lift with no
                // press before it. It is still a tap.
                if (touch.phase == TouchPhase.Ended && aimFinger < 0)
                {
                    BeginAimTouch(touch);
                    if (aimFinger == touch.fingerId) EndAimTouch(true);
                    continue;
                }

                if (touch.fingerId != aimFinger) continue;

                if (touch.phase == TouchPhase.Ended) EndAimTouch(true);
                else if (touch.phase == TouchPhase.Canceled) EndAimTouch(false);
                else DragAim(touch);
            }
        }

        void BeginAimTouch(Touch touch)
        {
            // With no order being aimed, a tap only reads the tile, which hovering already does.
            if (HighlightCells.Count == 0 || cam == null) return;
            if (OverUi(touch) || !OnBoard(touch.position)) return;

            aimFinger = touch.fingerId;
            aimFrom = touch.position;
            aimSince = Time.unscaledTime;
            aimDragging = false;

            int cell = CellUnder(touch.position);
            aimArmed = CursorShown && cell >= 0 && cell == CursorCell;
            if (!aimArmed && HighlightCells.Contains(cell)) ShowAim(cell);
        }

        void DragAim(Touch touch)
        {
            if (!aimDragging)
            {
                // About a millimetre and a half: a thumb resting on a tile wobbles further than
                // the ten pixels a mouse is allowed, and a wobble is not a drag.
                float slop = Screen.dpi > 0f ? Mathf.Max(10f, Screen.dpi * 0.06f) : 10f;
                bool moved = (touch.position - aimFrom).sqrMagnitude > slop * slop;
                bool held = Time.unscaledTime - aimSince >= HoldToDrag;
                if (!moved && !held) return;
                aimDragging = true;
            }

            int cell = OverUi(touch) || !OnBoard(touch.position) ? -1 : CellUnder(touch.position);
            bool off = cell < 0;
            if (off != DragCancelling)
            {
                if (off) aimHidden = CursorShown;
                DragCancelling = off;
                CursorShown = !off && aimHidden;
                hud.Refresh();
                RenderNow();
            }

            if (!off && cell != CursorCell && HighlightCells.Contains(cell)) ShowAim(cell);
        }

        void EndAimTouch(bool lifted)
        {
            // A hold is timed here as well as while it rests, because a finger that never moves
            // may never be reported between its press and its lift (see HandleTouchAim).
            bool dragged = aimDragging || Time.unscaledTime - aimSince >= HoldToDrag;
            bool cancelling = DragCancelling;
            bool armed = aimArmed;
            ForgetAimTouch();

            // The system took the touch away - a call, a gesture - which is neither a yes nor a no.
            if (!lifted) return;

            if (dragged && cancelling)
            {
                CancelAiming();
                return;
            }

            if ((dragged || armed) && CursorShown && HighlightCells.Contains(CursorCell))
                SubmitOrder(PendingType, CursorCell);
        }

        /// <summary>Drops whatever a finger was doing, putting a hidden aim back where it was.</summary>
        void ForgetAimTouch()
        {
            aimFinger = -1;
            aimDragging = false;
            aimArmed = false;
            if (!DragCancelling) return;

            DragCancelling = false;
            CursorShown = aimHidden && CursorCell >= 0 && HighlightCells.Count > 0;
            hud.Refresh();
            RenderNow();
        }

        void ShowAim(int cell)
        {
            CursorCell = cell;
            CursorShown = true;
            AudioBank.PlayUiMove();
            hud.Refresh();
            RenderNow();
        }

        int CellUnder(Vector2 screen)
        {
            int cell;
            return view.WorldToCell(cam.ScreenToWorldPoint(screen), out cell) ? cell : -1;
        }

        static bool OverUi(Touch touch)
        {
            return EventSystem.current != null && EventSystem.current.IsPointerOverGameObject(touch.fingerId);
        }

        /// <summary>
        /// Every aimed order is one row under the fingers - Q Move, W Attack, then the skills on E
        /// and R. It used to be 1 2 3 for the fixed orders and Q W for skills, which spread one
        /// decision over two rows under a five-second clock. Move and Attack still never move
        /// whichever class you picked; only the skill keys past them depend on the class.
        /// </summary>
        static readonly KeyCode[] SkillKeys = { KeyCode.E, KeyCode.R };

        /// <summary>
        /// Q W E R order, Space holds, arrows aim, Enter commits, Escape backs out.
        ///
        /// Hold is on Space because it commits the instant it is pressed, and on 3 it sat beside
        /// Attack where a slip spent the turn. Space does not also commit an aim any more: one key
        /// meaning two things depending on whether a cursor is up is exactly that slip again.
        /// </summary>
        void HandleKeyboard()
        {
            UnitState me = LocalUnit();
            if (me == null || !me.Alive) return;

            if (Input.GetKeyDown(KeyCode.Q))
            {
                SelectOrderType(OrderType.Move);
                return;
            }
            if (Input.GetKeyDown(KeyCode.W))
            {
                SelectOrderType(OrderType.Attack);
                return;
            }
            if (Input.GetKeyDown(KeyCode.Space))
            {
                SelectOrderType(OrderType.Wait);
                return;
            }

            for (int slot = 0; slot < ClassLibrary.MaxSkills && slot < SkillKeys.Length; slot++)
            {
                if (!Input.GetKeyDown(SkillKeys[slot])) continue;

                SelectOrderType(ClassLibrary.OrderForSlot(slot));
                return;
            }
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                CancelAiming();
                return;
            }

            if (HighlightCells.Count == 0) return;

            if (Input.GetKeyDown(KeyCode.LeftArrow)) MoveCursor(-1, 0);
            else if (Input.GetKeyDown(KeyCode.RightArrow)) MoveCursor(1, 0);
            else if (Input.GetKeyDown(KeyCode.UpArrow)) MoveCursor(0, 1);
            else if (Input.GetKeyDown(KeyCode.DownArrow)) MoveCursor(0, -1);
            else if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))
            {
                if (CursorCell >= 0) SubmitOrder(PendingType, CursorCell);
            }
        }

        /// <summary>Clears an in-progress aim. A committed order is left alone - re-pick to change it.</summary>
        public void CancelAiming()
        {
            if (HighlightCells.Count == 0) return;

            HighlightCells.Clear();
            CursorCell = -1;
            CursorShown = false;
            AudioBank.PlayUiCancel();
            hud.Refresh();
            RenderNow();
        }

        void MoveCursor(int dx, int dy)
        {
            // The first arrow press is what makes the cursor real on screen. Before that it is a
            // pre-aim that Enter can commit but nothing paints.
            if (!CursorShown)
            {
                CursorShown = true;
                if (CursorCell >= 0)
                {
                    AudioBank.PlayUiMove();
                    RenderNow();
                    return;
                }
            }

            if (CursorCell < 0)
            {
                CursorCell = HighlightCells[0];
                AudioBank.PlayUiMove();
                RenderNow();
                return;
            }

            int cx = Map.X(CursorCell), cy = Map.Y(CursorCell);

            // Straight line first, so aiming feels predictable.
            int reach = Mathf.Max(Map.Width, Map.Height);
            for (int step = 1; step <= reach; step++)
            {
                int nx = cx + dx * step, ny = cy + dy * step;
                if (!Map.InBounds(nx, ny)) break;

                int cell = Map.Index(nx, ny);
                if (!HighlightCells.Contains(cell)) continue;

                CursorCell = cell;
                AudioBank.PlayUiMove();
                RenderNow();
                return;
            }

            // Otherwise the nearest targetable cell on that side, favouring small sideways drift.
            int best = -1;
            float bestScore = float.MaxValue;
            for (int i = 0; i < HighlightCells.Count; i++)
            {
                int cell = HighlightCells[i];
                int ox = Map.X(cell) - cx, oy = Map.Y(cell) - cy;
                if (ox * dx + oy * dy <= 0) continue;

                float score = Mathf.Abs(ox) + Mathf.Abs(oy) + Mathf.Abs(ox * dy - oy * dx) * 2f;
                if (score >= bestScore) continue;

                bestScore = score;
                best = cell;
            }

            if (best < 0) return;

            CursorCell = best;
            AudioBank.PlayUiMove();
            RenderNow();
        }

        /// <summary>Aim starts on a target worth hitting rather than an arbitrary tile.</summary>
        int PickInitialCursor(UnitState me)
        {
            if (HighlightCells.Count == 0) return -1;

            int best = HighlightCells[0];
            int bestScore = int.MaxValue;

            for (int i = 0; i < HighlightCells.Count; i++)
            {
                int cell = HighlightCells[i];
                int occupant = UnitAt(cell);
                bool enemy = occupant >= 0 && Units[occupant].ActorNumber != me.ActorNumber
                             && Fog.IsVisible(cell);

                int score = Map.Distance(me.Cell, cell);
                if (PendingType != OrderType.Move && !enemy) score += 100;
                if (score >= bestScore) continue;

                bestScore = score;
                best = cell;
            }
            return best;
        }

        /// <summary>The local actor number, or -1 outside a room. Birds are owned by actor, not by index.</summary>
        public int LocalActorNumber
        {
            get { return PhotonNetwork.InRoom ? PhotonNetwork.LocalPlayer.ActorNumber : -1; }
        }

        public int LocalUnitIndex()
        {
            if (!PhotonNetwork.InRoom) return -1;
            return UnitIndexOfActor(PhotonNetwork.LocalPlayer.ActorNumber);
        }

        /// <summary>The unit an actor is playing, or -1. Birds are owned by actor, not by index.</summary>
        public int UnitIndexOfActor(int actor)
        {
            for (int i = 0; i < Units.Count; i++)
                if (Units[i].ActorNumber == actor) return i;
            return -1;
        }

        public UnitState LocalUnit()
        {
            int index = LocalUnitIndex();
            return index < 0 ? null : Units[index];
        }

        /// <summary>Called by the HUD buttons. Wait and Shield Wall commit immediately; the rest await a tile click.</summary>
        public void SelectOrderType(OrderType type)
        {
            if (Phase != MatchPhase.Planning) return;

            UnitState me = LocalUnit();
            if (me == null || !me.Alive) return;

            ClassDef def = ClassLibrary.Get(me.Class);
            int slot = ClassLibrary.SkillSlot(type);
            SkillDef skill = def.SkillAt(slot);

            // An empty slot and a slot still cooling both refuse the same way. The order bar hides
            // the button in the first case, but the keyboard can still ask for it.
            if (slot >= 0 && (skill == null || !SkillReady(me, slot)))
            {
                AudioBank.PlayUiCancel();
                return;
            }

            PendingType = type;
            HighlightCells.Clear();
            CursorCell = -1;
            CursorShown = false;

            if (type == OrderType.Wait)
            {
                SubmitOrder(OrderType.Wait, me.Cell);
                return;
            }

            if (skill != null && skill.Kind == SkillKind.SelfGuard)
            {
                SubmitOrder(type, me.Cell);
                return;
            }

            CellsForOrder(me, type, HighlightCells);

            // Pre-aimed but not yet painted - see CursorShown.
            CursorCell = PickInitialCursor(me);
            CursorShown = false;
            AudioBank.PlayUiMove();

            hud.Refresh();
            RenderNow();
        }

        /// <summary>
        /// Whether two actors are on the same side.
        ///
        /// Every player is their own side today - it is a battle royale - so this is an equality
        /// test. It exists as a named rule rather than as `==` scattered through the resolve steps
        /// because everything a player owns has to agree about it: an Archer's arrow should pass
        /// through their own bird, and if allied units or teams ever arrive, this is the one edit.
        /// </summary>
        public static bool IsFriendly(int actorA, int actorB)
        {
            return actorA == actorB;
        }

        /// <summary>
        /// Whether a unit is hidden from a given player. Your own is never hidden from you - you
        /// need to see the piece you are giving orders to.
        ///
        /// This is presentation, like the fog: the master broadcasts everything and each client
        /// declines to draw it. Same caveat as the fog, for the same reason.
        /// </summary>
        public bool IsHiddenFrom(UnitState unit, int viewerActor)
        {
            return unit != null && unit.Hidden && !IsFriendly(unit.ActorNumber, viewerActor);
        }

        /// <summary>
        /// The skill slot the pointer is resting on in the unit panel, or -1. Set by the HUD and
        /// read by the board, which previews that skill's reach - a range described in words is far
        /// harder to judge than the same range drawn on the tiles you would be aiming at.
        /// </summary>
        public int HoveredSkillSlot { get; set; }

        /// <summary>Tiles the hovered skill could reach, or empty when nothing is hovered.</summary>
        public readonly List<int> PreviewCells = new List<int>();

        void UpdatePreview()
        {
            PreviewCells.Clear();

            UnitState me = LocalUnit();
            if (HoveredSkillSlot < 0 || me == null || !me.Alive) return;
            if (ClassLibrary.Get(me.Class).SkillAt(HoveredSkillSlot) == null) return;

            CellsForOrder(me, ClassLibrary.OrderForSlot(HoveredSkillSlot), PreviewCells);
        }

        /// <summary>The skill behind the order currently being aimed, or null if it is not a skill.</summary>
        public SkillDef PendingSkill
        {
            get
            {
                UnitState me = LocalUnit();
                if (me == null) return null;
                return ClassLibrary.Get(me.Class).SkillAt(ClassLibrary.SkillSlot(PendingType));
            }
        }

        /// <summary>
        /// Every tile an order could be aimed at. Pulled out of SelectOrderType so the same answer
        /// serves both jobs it has: painting the range you are about to aim in, and previewing the
        /// range of a skill you are only hovering over in the unit panel. Two versions of "where
        /// does this reach" would eventually disagree, and the preview would start lying.
        /// </summary>
        public void CellsForOrder(UnitState me, OrderType type, List<int> into)
        {
            into.Clear();
            if (me == null || Map == null) return;

            ClassDef def = ClassLibrary.Get(me.Class);

            if (type == OrderType.Move)
            {
                Map.ReachableCells(me.Cell, def.MoveRange, into);
                return;
            }
            if (type == OrderType.Attack)
            {
                Map.CellsInRange(me.Cell, def.AttackRange, into);
                return;
            }

            SkillDef skill = def.SkillAt(ClassLibrary.SkillSlot(type));
            if (skill == null) return;

            switch (skill.Kind)
            {
                case SkillKind.SelfGuard:
                    into.Add(me.Cell);
                    break;

                case SkillKind.Teleport:
                    Map.CellsInRange(me.Cell, skill.Range, scratch);
                    for (int i = 0; i < scratch.Count; i++)
                        if (Map.IsPassable(scratch[i])) into.Add(scratch[i]);
                    break;

                case SkillKind.Dash:
                    // A dash runs in a straight line, and offers exactly the tiles that line can
                    // reach. Anything else and the highlight promises a step resolve refuses.
                    Map.StraightReachCells(me.Cell, skill.Range, into);
                    break;

                case SkillKind.Charge:
                    // The eight lines out, as far as it can run, and nothing about what is on
                    // them: a charge is stopped by whatever it meets, and meeting it is how you
                    // find out. The tile aimed at is how far to run, not where the blow lands -
                    // that is one step further on, from wherever the run ended.
                    Map.LineCells(me.Cell, skill.Range, into);
                    break;

                case SkillKind.Scout:
                    Map.CellsInRange(me.Cell, skill.Range, into);
                    break;

                case SkillKind.Vanish:
                    // Your own tile included: vanishing where you stand is a real choice when every
                    // way out is watched.
                    Map.ReachableCells(me.Cell, skill.Range, into);
                    into.Add(me.Cell);
                    break;

                case SkillKind.Bolt:
                    // Anywhere. The board is the range.
                    for (int cell = 0; cell < Map.CellCount; cell++) into.Add(cell);
                    break;

                case SkillKind.Beam:
                    // Range alone, exactly like a blast, and for the reason CellsInRange exists:
                    // the offer is geometry and nothing else. Dropping tiles with a crag on the
                    // line would look like the careful answer and would be a fog leak - the hole in
                    // your own highlight would tell you a crag was there on ground you had never
                    // scouted. You find out what was in the way by firing at it.
                    Map.CellsInRange(me.Cell, skill.Range, into);
                    break;

                default:
                    // Range alone, like everything else. What a blow from above ignores and what
                    // an ordinary one is stopped by is settled when it is thrown, not when it is
                    // offered - see BattleMap.CellsInRange.
                    Map.CellsInRange(me.Cell, skill.Range, into);
                    break;
            }
        }

        /// <summary>Whether a unit may cast the skill in a slot right now.</summary>
        public static bool SkillReady(UnitState unit, int slot)
        {
            if (unit == null || slot < 0 || slot >= ClassLibrary.MaxSkills) return false;
            return unit.Cooldowns[slot] <= 0;
        }

        void SubmitOrder(OrderType type, int targetCell)
        {
            PendingType = type;
            PendingTarget = targetCell;
            OrderLocked = true;
            HighlightCells.Clear();
            CursorCell = -1;
            CursorShown = false;
            AudioBank.PlayUiConfirm();

            var payload = new object[] { (byte)type, targetCell };
            if (PhotonNetwork.IsMasterClient)
                submittedOrders[PhotonNetwork.LocalPlayer.ActorNumber] = new Order(type, targetCell);
            else
                PhotonNetwork.RaiseEvent(NetEvent.SubmitOrder, payload,
                    new RaiseEventOptions { Receivers = ReceiverGroup.MasterClient }, SendOptions.SendReliable);

            hud.Refresh();
            RenderNow();
        }

        public void RequestStart()
        {
            if (Phase == MatchPhase.Planning) return;
            if (!PhotonNetwork.InRoom || BotRoster.Combatants(PhotonNetwork.CurrentRoom) < 2) return;

            if (PhotonNetwork.IsMasterClient) BeginMatch();
            else
                PhotonNetwork.RaiseEvent(NetEvent.RequestStart, null,
                    new RaiseEventOptions { Receivers = ReceiverGroup.MasterClient }, SendOptions.SendReliable);
        }

        public void LeaveToLobby()
        {
            PhotonNetwork.LeaveRoom();
        }

        // ------------------------------------------------------------ networking

        public void OnEvent(EventData photonEvent)
        {
            switch (photonEvent.Code)
            {
                case NetEvent.RequestStart:
                    if (PhotonNetwork.IsMasterClient && Phase != MatchPhase.Planning
                        && BotRoster.Combatants(PhotonNetwork.CurrentRoom) >= 2) BeginMatch();
                    break;

                case NetEvent.MatchState:
                    ApplyMatchState((object[])photonEvent.CustomData);
                    break;

                case NetEvent.SubmitOrder:
                    // Planning only. The table is cleared as the turn resolves, so an order that
                    // arrives after that is not late for this turn - it is early for the next one,
                    // and it would fire there as an order nobody gave. Better to drop it: the
                    // sender's own client has already reset its order bar and will not know either
                    // way, and the latency allowance exists so that this is the case that never
                    // happens rather than the case that happens quietly.
                    if (PhotonNetwork.IsMasterClient && Phase == MatchPhase.Planning)
                    {
                        var data = (object[])photonEvent.CustomData;
                        submittedOrders[photonEvent.Sender] = new Order((OrderType)(byte)data[0], (int)data[1]);
                    }
                    break;

                case NetEvent.TurnResult:
                    ApplyTurnResult((object[])photonEvent.CustomData);
                    break;

                case NetEvent.MatchOver:
                    pendingWinner = (int)((object[])photonEvent.CustomData)[0];
                    // Let the killing blow finish playing before the result screen drops.
                    if (Phase == MatchPhase.Resolving)
                    {
                        pendingFinish = true;
                        break;
                    }
                    WinnerActor = pendingWinner;
                    Phase = MatchPhase.Finished;
                    if (Fog != null) Fog.RevealAll();
                    AnnounceResult();
                    hud.Refresh();
                    RenderNow();
                    break;
            }
        }

        /// <summary>
        /// Master builds the roster and the map seed, then broadcasts the opening state.
        ///
        /// Bots are seated after the players, and only as many as the room has seats left for. A
        /// human can join a hall the bots had filled - Photon does not count them - and it is the
        /// bot who stands down, not the person who came to play.
        /// </summary>
        void BeginMatch()
        {
            Player[] players = PhotonNetwork.PlayerList;
            string botClasses = BotRoster.Read(PhotonNetwork.CurrentRoom);
            int botCount = Mathf.Clamp(PhotonNetwork.CurrentRoom.MaxPlayers - players.Length, 0, botClasses.Length);
            int count = players.Length + botCount;
            int seed = Random.Range(int.MinValue, int.MaxValue);

            var map = new BattleMap(mapWidth, mapHeight, seed);

            var actors = new int[count];
            var classes = new byte[count];
            var cells = new int[count];
            var hps = new int[count];
            var alive = new byte[count];
            var cooldowns = new byte[count * ClassLibrary.MaxSkills];
            var nicks = new string[count];
            var taken = new List<int>();

            int center = SafeCentre(map);
            int radius = OpeningZoneRadius;

            // The muster ring is evenly spaced and that spacing is the fair part - every seat opens
            // the same distance from its neighbours. Where the ring *sits* used to be just as fixed:
            // seat 0 due east of the middle every match, seat 1 a step round, so after a few games
            // everyone knew their own corner and the opening was the same map every time. So the ring
            // is spun by a random amount and the seats are dealt to its slots out of order. Spacing
            // survives; the places do not.
            //
            // The mist is drawn before anyone is seated because the muster has to answer to it: the
            // opening ring already excludes the far corners, and a search that wanders far enough
            // looking for room can walk a spawn straight out of it.
            float spin = Random.value;
            int[] slots = ShuffledSlots(count);

            for (int i = 0; i < count; i++)
            {
                int seat = i - players.Length;
                bool isBot = seat >= 0;

                byte classId = isBot ? (byte)BotRoster.ClassAt(botClasses, seat) : ReadClass(players[i]);
                ClassDef def = ClassLibrary.Get((UnitClass)classId);

                actors[i] = isBot ? BotRoster.ActorFor(seat) : players[i].ActorNumber;
                classes[i] = classId;
                cells[i] = PickSpawn(map, slots[i], count, spin, taken, center, radius);
                hps[i] = def.MaxHp;
                alive[i] = 1;
                nicks[i] = isBot ? BotRoster.NickFor(seat)
                    : string.IsNullOrEmpty(players[i].NickName)
                        ? def.Name + " " + players[i].ActorNumber
                        : players[i].NickName;

                taken.Add(cells[i]);
            }

            // No playback beat before the first turn, so the opening deadline is one planning window -
            // plus the grace for reading a map nobody has seen yet. It rides in the deadline, which
            // every client already receives, so nothing else needs to know the first turn is longer.
            nextDeadline = PhotonNetwork.ServerTimestamp + PlanningMs
                           + Mathf.RoundToInt(openingGraceSeconds * 1000f);

            Birds.Clear();
            Fires.Clear();
            Relic.Cell = -1;
            BlowsTaken = null;

            BroadcastState(seed, actors, classes, cells, hps, alive, cooldowns, nicks, center, radius, 0,
                ReceiverGroup.All, 0);
        }

        /// <summary>Just under the corner distance, so the far corners are already unsafe at turn 0.</summary>
        int OpeningZoneRadius
        {
            get { return Mathf.RoundToInt(Mathf.Max(mapWidth, mapHeight) * 0.62f); }
        }

        void BroadcastState(int seed, int[] actors, byte[] classes, int[] cells, int[] hps, byte[] alive,
            byte[] cooldowns, string[] nicks, int center, int radius, int turn,
            ReceiverGroup receivers, int targetActor)
        {
            int[] birdOwners, birdCells;
            PackBirds(out birdOwners, out birdCells);

            // At the muster Units is still the *previous* match's roster - ApplyMatchState replaces it
            // when this arrives - so packing it would hand the last match's hiding timers and totals to
            // whoever now sits in each seat. On turn 0 nothing has happened yet, so nothing is sent.
            bool opening = turn == 0;

            var payload = new object[]
            {
                seed, actors, classes, cells, hps, alive, cooldowns, nicks, center, radius, turn, nextDeadline,
                birdOwners, birdCells,
                opening ? new int[0] : PackMarks(),
                opening ? new int[0] : PackTallies(),

                // A late arrival needs both: a relic already foretold is part of the board they
                // are joining, and a fire they cannot see is one they will walk into. Nothing is
                // lying or burning at the muster - BeginMatch clears both before this is packed.
                new[] { Relic.Cell, Relic.RipeTurn, -1, -1 },
                PackFires()
            };

            var options = targetActor > 0
                ? new RaiseEventOptions { TargetActors = new[] { targetActor } }
                : new RaiseEventOptions { Receivers = receivers };

            PhotonNetwork.RaiseEvent(NetEvent.MatchState, payload, options, SendOptions.SendReliable);
        }

        static byte ReadClass(Player player)
        {
            object value;
            if (player.CustomProperties != null && player.CustomProperties.TryGetValue("cls", out value) && value is byte)
                return (byte)value;
            return 0;
        }

        /// <summary>
        /// Deals the seats to the muster's slots out of order. Spinning the ring already moves
        /// everyone, but it moves them rigidly - seat 0 would still open beside seat 1 for ever, and
        /// who you start next to is a class matchup rather than a detail. Dealing the slots also
        /// means the seat with first refusal on contested ground is a different one each match.
        /// </summary>
        public static int[] ShuffledSlots(int count)
        {
            var slots = new int[count];
            for (int i = 0; i < count; i++) slots[i] = i;

            for (int i = count - 1; i > 0; i--)
            {
                int j = Random.Range(0, i + 1);
                int swap = slots[i];
                slots[i] = slots[j];
                slots[j] = swap;
            }
            return slots;
        }

        /// <summary>
        /// One place on the muster ring: an evenly spaced slot, turned by the match's <paramref
        /// name="spin"/>, then the nearest passable tile nobody has claimed yet.
        ///
        /// Public, with ShuffledSlots, because a spawn rule is a distribution rather than a value and
        /// "it compiled" says nothing about it. There is no test assembly here, so the only way to
        /// run ten thousand musters and count what came out is a TilesSkirmish/RunCommand snippet,
        /// and the validator behind that allows no reflection.
        /// </summary>
        public static int PickSpawn(BattleMap map, int slot, int total, float spin, List<int> taken,
            int center, int zoneRadius)
        {
            float angle = (slot / (float)Mathf.Max(1, total) + spin) * Mathf.PI * 2f;

            // A band rather than a circle, so the muster is not the same regular polygon every match.
            // Kept narrow on purpose: the slot spacing is the fairness guarantee and a wide band eats
            // it, and distance from the middle is a head start on the mist that closes on it.
            float reach = 0.36f + Random.Range(-0.05f, 0.05f);
            int bx = Mathf.Clamp(Mathf.RoundToInt(map.Width * 0.5f + Mathf.Cos(angle) * map.Width * reach), 0, map.Width - 1);
            int by = Mathf.Clamp(Mathf.RoundToInt(map.Height * 0.5f + Mathf.Sin(angle) * map.Height * reach), 0, map.Height - 1);

            // A slot is an aiming point, not a tile: the ground under it is often crag or water and
            // the search slides off to find some. Once that slide may pick its own direction, two
            // neighbours can slide toward each other - which opened a quarter of eight-player matches
            // with somebody already inside attack range, against one in three hundred before, because
            // the old search always slid bottom-left and so never closed a gap it had not already
            // opened. Asking for room outright is what makes the free choice of direction safe.
            //
            // Room is also what gives way first when the map cannot satisfy everything: a tight ring
            // is a better opening than one that has collapsed into the middle or spilled into the mist.
            for (int room = ElbowRoom; room >= 0; room--)
            {
                int cell = NearestOpenGround(map, bx, by, taken, room, center, MusterStandoff, zoneRadius);
                if (cell >= 0) return cell;
            }

            // Not one standable, unclaimed tile in the whole band, which takes a map that is very
            // nearly all crag. Anywhere at all beats nowhere; the board is always within
            // Width + Height of any point on it.
            int last = NearestOpenGround(map, bx, by, taken, 0, center, 0, map.Width + map.Height);
            return last >= 0 ? last : 0;
        }

        /// <summary>
        /// The passable tile nearest <paramref name="bx"/>,<paramref name="by"/> that stands in the
        /// band between <paramref name="nearest"/> and <paramref name="farthest"/> of the middle and
        /// at least <paramref name="room"/> tiles clear of every spawn already placed, or -1 if the
        /// map has none. Ties are drawn at random rather than read in order: scanning returned the
        /// bottom-left candidate every time, which herded a spun ring back onto a handful of tiles.
        /// </summary>
        static int NearestOpenGround(BattleMap map, int bx, int by, List<int> taken, int room,
            int center, int nearest, int farthest)
        {
            var candidates = new List<int>();
            int maxRing = Mathf.Max(map.Width, map.Height);

            for (int ring = 0; ring <= maxRing; ring++)
            {
                candidates.Clear();
                for (int dy = -ring; dy <= ring; dy++)
                {
                    for (int dx = -ring; dx <= ring; dx++)
                    {
                        int x = bx + dx, y = by + dy;
                        if (!map.InBounds(x, y)) continue;

                        int cell = map.Index(x, y);
                        if (!map.IsPassable(cell)) continue;
                        if (Crowds(map, cell, taken, room)) continue;

                        // Same sum the zone itself uses, so the muster and the mist cannot disagree
                        // about which tiles are safe at turn 0.
                        int zx = map.X(cell) - map.X(center), zy = map.Y(cell) - map.Y(center);
                        int fromMiddle = zx * zx + zy * zy;
                        if (fromMiddle > farthest * farthest) continue;
                        if (fromMiddle < nearest * nearest) continue;

                        candidates.Add(cell);
                    }
                }
                if (candidates.Count > 0) return candidates[Random.Range(0, candidates.Count)];
            }
            return -1;
        }

        /// <summary>
        /// Whether <paramref name="cell"/> sits within <paramref name="room"/> tiles of a spawn
        /// already placed. Chebyshev, because a diagonal step costs what a straight one does.
        /// </summary>
        static bool Crowds(BattleMap map, int cell, List<int> taken, int room)
        {
            for (int i = 0; i < taken.Count; i++)
            {
                int dx = Mathf.Abs(map.X(cell) - map.X(taken[i]));
                int dy = Mathf.Abs(map.Y(cell) - map.Y(taken[i]));
                if (Mathf.Max(dx, dy) <= room) return true;
            }
            return false;
        }

        void ApplyMatchState(object[] d)
        {
            int seed = (int)d[0];
            var actors = (int[])d[1];
            var classes = (byte[])d[2];
            var cells = (int[])d[3];
            var hps = (int[])d[4];
            var alive = (byte[])d[5];
            var cooldowns = (byte[])d[6];
            var nicks = (string[])d[7];

            ZoneCenter = (int)d[8];
            ZoneRadius = (int)d[9];
            zoneRadiusAtOpen = ZoneRadius;
            zoneClosed = false;
            TurnNumber = (int)d[10];
            nextDeadline = (int)d[11];

            CurrentSeed = seed;
            Map = new BattleMap(mapWidth, mapHeight, seed);
            Fog = new FogOfWar(Map.CellCount);

            Units.Clear();
            for (int i = 0; i < actors.Length; i++)
            {
                var unit = new UnitState
                {
                    ActorNumber = actors[i],
                    Nick = nicks[i],
                    Class = (UnitClass)classes[i],
                    Cell = cells[i],
                    Hp = hps[i],
                    Alive = alive[i] != 0,
                };
                ReadCooldowns(unit, cooldowns, i);
                Units.Add(unit);
            }

            UnpackBirds((int[])d[12], (int[])d[13]);
            UnpackMarks((int[])d[14]);
            if (d.Length > 15) UnpackTallies((int[])d[15]);
            UnpackRelic(d.Length > 16 ? (int[])d[16] : null);
            UnpackFires(d.Length > 17 ? (int[])d[17] : null);
            TurnBoons = null;
            TurnMarks = null;

            submittedOrders.Clear();
            bots.Forget();
            HitCells.Clear();
            HighlightCells.Clear();
            fellOnTurn.Clear();
            leftOnTurn.Clear();
            OrderLocked = false;
            PendingType = OrderType.Wait;
            WinnerActor = -1;
            pendingFinish = false;
            pendingWinner = -1;
            prevAlive = null;
            warned = false;
            swingPlayed = false;
            impactPlayed = false;
            shovePlayed = false;
            CursorCell = -1;
            CursorShown = false;
            PrevCells = null;
            ShovedOff = null;
            Balked = null;
            KnockedFrom = null;
            TurnHealthChange = null;
            TurnActions = null;
            TurnTargets = null;
            ResolveT = 1f;
            Phase = MatchPhase.Planning;
            TimeLeft = planningSeconds;

            // Which country this is, said once at the horns. The seed already told every client,
            // so nothing was sent - and it is the one line of the match that is about the ground
            // rather than about anyone on it.
            Log = "The horns sound over " + Ink.Loud(Ink.Warn, BattleMap.ThemeName(Map.Theme)) + ". "
                  + Ink.Tint(Ink.Mute, BattleMap.ThemeLine(Map.Theme)) + "\nChoose your move.";

            view.BuildMap(Map);
            AudioBank.PlayMatchStart();
            hud.Refresh();
            RenderNow();
        }

        // ------------------------------------------------------------ payload packing

        // Cooldowns travel as one flat byte array with a stride of MaxSkills rather than as an
        // array per slot, so adding a third slot never adds a field to the payload.

        static void ReadCooldowns(UnitState unit, byte[] packed, int index)
        {
            for (int s = 0; s < ClassLibrary.MaxSkills; s++)
            {
                int at = index * ClassLibrary.MaxSkills + s;
                unit.Cooldowns[s] = at < packed.Length ? packed[at] : 0;
            }
        }

        static void WriteCooldowns(UnitState unit, byte[] packed, int index)
        {
            for (int s = 0; s < ClassLibrary.MaxSkills; s++)
                packed[index * ClassLibrary.MaxSkills + s] =
                    (byte)Mathf.Clamp(unit.Cooldowns[s], 0, 255);
        }

        // Hiding and the bolt's lit tile ride together in one array of three shorts per unit. They
        // are separate ideas, but both are small per-unit timers and neither is worth its own
        // field in two payloads.

        const int MarksStride = 3;

        int[] PackMarks()
        {
            var packed = new int[Units.Count * MarksStride];
            for (int i = 0; i < Units.Count; i++)
            {
                packed[i * MarksStride] = Units[i].InvisibleTurns;
                packed[i * MarksStride + 1] = Units[i].RevealCell;
                packed[i * MarksStride + 2] = Units[i].RevealTurns;
            }
            return packed;
        }

        void UnpackMarks(int[] packed)
        {
            if (packed == null) return;

            for (int i = 0; i < Units.Count; i++)
            {
                int at = i * MarksStride;
                if (at + 2 >= packed.Length) break;

                Units[i].InvisibleTurns = packed[at];
                Units[i].RevealCell = packed[at + 1];
                Units[i].RevealTurns = packed[at + 2];
            }
        }

        /// <summary>
        /// Adds the turn to the running totals. A death is a kill for whoever landed the most on
        /// the fallen this turn - blows are simultaneous, so "the last hit" means nothing here, and
        /// crediting everyone who touched them would count one death several times. The mist is
        /// nobody, so a death it alone caused is nobody's kill; ties go to the lower seat, which is
        /// arbitrary but agreed, since only the host decides it.
        /// </summary>
        void Tally(int[] damage, byte[] startAlive)
        {
            int count = Units.Count;
            for (int victim = 0; victim < count; victim++)
            {
                Units[victim].DamageTaken += damage[victim];

                for (int attacker = 0; attacker < count; attacker++)
                    Units[attacker].DamageDealt += blowsBy[victim * count + attacker];

                int killer = KillerOf(victim);
                bool fell = startAlive[victim] != 0 && !Units[victim].Alive;
                if (fell && killer >= 0) Units[killer].Kills++;
            }
        }

        /// <summary>
        /// Who is credited with felling <paramref name="victim"/> this turn: whoever landed the most
        /// on them, or -1 when no blow landed and the mist did it. Read by the log line and by the
        /// tally, so the log and the match record can never name different killers.
        /// </summary>
        int KillerOf(int victim)
        {
            int count = Units.Count, killer = -1, most = 0;
            for (int attacker = 0; attacker < count; attacker++)
            {
                int landed = blowsBy[victim * count + attacker];
                if (landed > most) { most = landed; killer = attacker; }
            }
            return killer;
        }

        // The totals ride as one flat array of four per unit, like the marks above, so another
        // figure is a wider stride rather than another field in two payloads - which is how the
        // relic count joined the first three.

        const int TalliesStride = 4;

        int[] PackTallies()
        {
            var packed = new int[Units.Count * TalliesStride];
            for (int i = 0; i < Units.Count; i++)
            {
                packed[i * TalliesStride] = Units[i].DamageDealt;
                packed[i * TalliesStride + 1] = Units[i].DamageTaken;
                packed[i * TalliesStride + 2] = Units[i].Kills;
                packed[i * TalliesStride + 3] = Units[i].Relics;
            }
            return packed;
        }

        void UnpackTallies(int[] packed)
        {
            if (packed == null) return;

            for (int i = 0; i < Units.Count; i++)
            {
                int at = i * TalliesStride;
                if (at + TalliesStride > packed.Length) break;

                Units[i].DamageDealt = packed[at];
                Units[i].DamageTaken = packed[at + 1];
                Units[i].Kills = packed[at + 2];
                Units[i].Relics = packed[at + 3];
            }
        }

        // The relic rides as four numbers: where it lies and when it ripens, as the board now
        // stands, then where one left the field from this turn and who lifted it. The last two
        // are -1 in a state sync, which describes a board rather than a turn.

        void UnpackRelic(int[] packed)
        {
            bool sent = packed != null && packed.Length >= 4;
            Relic.Cell = sent ? packed[0] : -1;
            Relic.RipeTurn = sent ? packed[1] : 0;
            RelicGoneFrom = sent ? packed[2] : -1;
            RelicTakenBy = sent ? packed[3] : -1;
        }

        // Burning ground, four numbers a tile like the marks and the tallies, so another figure
        // about a fire is a wider stride rather than a field in two payloads.

        const int FireStride = 4;

        int[] PackFires()
        {
            var packed = new int[Fires.Count * FireStride];
            for (int i = 0; i < Fires.Count; i++)
            {
                packed[i * FireStride] = Fires[i].Cell;
                packed[i * FireStride + 1] = Fires[i].OwnerActor;
                packed[i * FireStride + 2] = Fires[i].Turns;
                packed[i * FireStride + 3] = Fires[i].Damage;
            }
            return packed;
        }

        void UnpackFires(int[] packed)
        {
            Fires.Clear();
            if (packed == null) return;

            for (int at = 0; at + FireStride <= packed.Length; at += FireStride)
                Fires.Add(new FireState
                {
                    Cell = packed[at],
                    OwnerActor = packed[at + 1],
                    Turns = packed[at + 2],
                    Damage = packed[at + 3],
                });
        }

        /// <summary>Only living birds are sent; a bird that died this turn simply stops appearing.</summary>
        void PackBirds(out int[] owners, out int[] cells)
        {
            owners = new int[Birds.Count];
            cells = new int[Birds.Count];

            for (int i = 0; i < Birds.Count; i++)
            {
                owners[i] = Birds[i].OwnerActor;
                cells[i] = Birds[i].Cell;
            }
        }

        void UnpackBirds(int[] owners, int[] cells)
        {
            Birds.Clear();
            if (owners == null || cells == null) return;

            for (int i = 0; i < owners.Length && i < cells.Length; i++)
                Birds.Add(new BirdState { OwnerActor = owners[i], Cell = cells[i] });
        }

        // ------------------------------------------------------------ simulation (master only)

        void ResolveTurn()
        {
            // Claim the next deadline immediately: the master must not resolve again in the
            // frames before its own TurnResult round-trips back to it.
            //
            // Playback is scheduled to *start* one latency allowance from now rather than at once,
            // and that fixes the animations. The beat is derived from this absolute deadline, which
            // is what keeps every client in step - but it also meant a client only learned the turn
            // had resolved a hop after it did, and then computed a beat that was already that far
            // along. It did not play the first slice of the animation late; it skipped it. On a
            // 1.15s playback a 250ms hop swallows the first fifth of every turn, which is most of a
            // fireball's flight, so the blast simply appeared on the target tile.
            //
            // Leading the start gives that hop somewhere to happen. ResolveT clamps at 0 until the
            // scheduled moment, so the host holds on the pre-turn board for exactly as long as the
            // slowest client needs to receive the result, and then everybody moves at once.
            int resolvedAt = PhotonNetwork.ServerTimestamp;
            nextDeadline = resolvedAt + latencyAllowanceMs + ResolveMs + PlanningMs;

            TurnOutcome turn = RunTurn(true);

            // Again, now that the turn has happened: the planning window depends on who is still
            // standing, and every client will judge that from the board after this turn. Claimed
            // from the board before it, the turn the last person fell would give the host a long
            // window and everyone else a short one, and their playback beats would disagree.
            nextDeadline = resolvedAt + latencyAllowanceMs + ResolveMs + PlanningMs;

            BroadcastTurn(turn);
            CheckForWinner();
        }

        /// <summary>
        /// What one resolved turn hands on: the orders that were acted on, and everything the view
        /// needs to play them out that the board afterwards no longer says.
        /// </summary>
        public class TurnOutcome
        {
            public Order[] Acting;
            public List<int> Hits;
            public string[] Log;
            public int[] StartCells;
            public byte[] StartAlive;
            public int[] Shoved;
            public int[] Balked;
            public int[] Knocked;
            public int[] HealthChange;
            public int[] Boons;
            public byte[] Marks;
            public int RelicGoneFrom;
            public int RelicTakenBy;

            /// <summary>
            /// For each unit that fell this turn, who is credited (<see cref="KillerOf"/>) or -1
            /// for the mist; -2 for everyone who did not fall. Never sent - the log line and the
            /// tallies already say it to players - but the balance harness counts how each class
            /// dies, and that is not something to scrape back out of prose.
            /// </summary>
            public int[] FellTo;
        }

        /// <summary>
        /// The turn itself: every order gathered and resolved against the board, with nothing sent
        /// and no clock read. Split from <see cref="ResolveTurn"/> so the rules can be run without
        /// a room - the balance harness plays whole bot matches through this and nothing else, so
        /// what it measures is the game and not a copy of it.
        ///
        /// <paramref name="online"/> is false there: nobody can have left a room that does not exist.
        /// </summary>
        TurnOutcome RunTurn(bool online)
        {
            int count = Units.Count;

            // Snapshot before anything is resolved. Resolution mutates Units in place, so the
            // master cannot recover the starting state afterwards the way a remote client can -
            // it has to travel in the payload or the host sees no movement at all.
            var startCells = new int[count];
            var startAlive = new byte[count];
            for (int i = 0; i < count; i++)
            {
                startCells[i] = Units[i].Cell;
                startAlive[i] = Units[i].Alive ? (byte)1 : (byte)0;
            }

            var log = new TurnLog();

            // First line of the turn, because it is the reason for everything odd about the rest
            // of it: the orders that went to the old host are gone and most of the field holds.
            if (announceTakeover)
            {
                announceTakeover = false;
                log.Everyone(LogKind.Field, Ink.Loud(Ink.Zone, "The banners change hands.")
                               + Ink.Tint(Ink.Mute, " Orders sent to the old host went with it - this turn, "
                                                    + "only the new host's own and the bots' stand."));
            }

            var damage = new int[count];
            var hits = new List<int>();
            var acting = new Order[count];

            // Which skill slot each unit actually spent this turn, or -1. A unit issues one order,
            // so one slot at most - which is why this is an index rather than a flag per slot.
            var usedSlot = new int[count];

            // The tile each unit was shouldered off, or -1. Filled by ResolveMovement and read by
            // nothing here - it travels in the payload for the view to animate.
            var shoved = new int[count];

            // The same, for a unit that walked into ground somebody was holding. A separate array
            // rather than a flag on the one above, because they are different events with different
            // readouts: one is a contest that was fought and lost, the other is a door that did not
            // open. The view draws them differently and only the contest makes a sound.
            var balked = new int[count];

            blowsBy = new int[count * count];
            turnMarks = new byte[count];
            turnBoons = new int[count];
            strikeBonus = new int[count];
            walkedFrom = new int[count];
            chargeHeading = new int[count];
            for (int i = 0; i < count; i++)
            {
                walkedFrom[i] = -1;
                chargeHeading[i] = -1;
            }

            if (online) DropDepartedPlayers(log);

            // Bots decide here, against the board as it stands before anything resolves - the same
            // board the players planned against - and never against submittedOrders, which would be
            // reading everyone's hand.
            bots.BeginTurn();

            for (int i = 0; i < count; i++)
            {
                Order order;
                if (BotRoster.IsBot(Units[i].ActorNumber))
                    acting[i] = bots.Decide(i);
                else
                    acting[i] = submittedOrders.TryGetValue(Units[i].ActorNumber, out order)
                        ? order
                        : new Order(OrderType.Wait, Units[i].Cell);
                Units[i].Guarding = false;
                usedSlot[i] = -1;
                shoved[i] = -1;
                balked[i] = -1;
            }

            // Where a beam drove each unit, or -1. Separate from the contest shove above: that one
            // is ground somebody was refused, this one is ground somebody was moved off, and only
            // this one changes where the mist then finds them.
            var knocked = new int[count];
            for (int i = 0; i < count; i++) knocked[i] = -1;
            pendingShoves.Clear();

            ResolveGuards(acting, usedSlot, log);
            ResolveMovement(acting, usedSlot, shoved, balked, log);
            ResolveOffence(acting, usedSlot, damage, hits, log);
            ResolveShoves(knocked, log);

            // After the shoves and before the mist, for the reason the shoves themselves sit
            // there: where a blow leaves you is where the ground then finds you, and being driven
            // into a fire has to cost what being driven into the mist does.
            ResolveFires(damage, hits, log);
            ResolveZone(damage, log);
            var healed = new int[count];
            ApplyDamage(acting, damage, healed, log);
            Tally(damage, startAlive);

            var fellTo = new int[count];
            for (int i = 0; i < count; i++)
                fellTo[i] = startAlive[i] != 0 && !Units[i].Alive ? KillerOf(i) : -2;

            BlowsTaken = new int[count];
            for (int victim = 0; victim < count; victim++)
                for (int attacker = 0; attacker < count; attacker++)
                    BlowsTaken[victim] += blowsBy[victim * count + attacker];
            blowsBy = null;

            // Birds are placed after the blows land, so one cast the same turn an enemy happens to
            // strike that tile is not thrown away before it has seen anything. Birds already on the
            // field were shot down inside ResolveOffence.
            ResolveScouts(acting, usedSlot, log);
            GroundOrphanedBirds(log);

            for (int i = 0; i < count; i++)
            {
                for (int s = 0; s < ClassLibrary.MaxSkills; s++)
                    if (usedSlot[i] != s && Units[i].Cooldowns[s] > 0) Units[i].Cooldowns[s]--;

                // These two count down on the turn they are set as well, so "2" means the turn it
                // was cast plus the one after - which is what the ability promises.
                if (Units[i].InvisibleTurns > 0) Units[i].InvisibleTurns--;
                if (Units[i].RevealTurns > 0) Units[i].RevealTurns--;
            }

            // After the countdown above, so the skills a relic readies stay readied - the cast
            // that took its bearer onto the tile included.
            int relicGoneFrom, relicTakenBy;
            ResolveRelic(log, out relicGoneFrom, out relicTakenBy);

            TurnNumber++;

            // Evaluated after the increment, so this is a warning about the turn players are about
            // to plan - not the one just resolved.
            if (ZoneShrinksNextResolve)
                log.Everyone(LogKind.Field, Ink.Tint(Ink.ZoneWarn, ZoneRadius - 1 <= 0
                    ? "The mists stir. At the end of this turn, one tile is all that stays safe."
                    : ZoneRadius - 1 <= FinalZoneRadius
                    ? "The mists stir. Safe ground shrinks to the final ring at the end of this turn."
                    : "The mists stir. Safe ground shrinks at the end of this turn."));

            ForetellRelic(log);

            var healthChange = new int[count];
            for (int i = 0; i < count; i++) healthChange[i] = healed[i] - damage[i];

            return new TurnOutcome
            {
                Acting = acting,
                Hits = hits,
                Log = log.ToArray(),
                StartCells = startCells,
                StartAlive = startAlive,
                Shoved = shoved,
                Balked = balked,
                Knocked = knocked,
                HealthChange = healthChange,
                Boons = turnBoons,
                Marks = turnMarks,
                RelicGoneFrom = relicGoneFrom,
                RelicTakenBy = relicTakenBy,
                FellTo = fellTo,
            };
        }

        void DropDepartedPlayers(TurnLog log)
        {
            for (int i = 0; i < Units.Count; i++)
            {
                if (!Units[i].Alive || BotRoster.IsBot(Units[i].ActorNumber)) continue;
                if (PhotonNetwork.CurrentRoom.GetPlayer(Units[i].ActorNumber) != null) continue;

                Units[i].Alive = false;
                Units[i].Hp = 0;
                log.Everyone(LogKind.Field, Named(i) + Ink.Tint(Ink.Mute, " has left the field."));
            }
        }

        /// <summary>
        /// The skill a unit is casting this turn, or null when its order is not a skill, the slot
        /// is empty, or it is still on cooldown. Every resolve step starts here, so an unaffordable
        /// skill is refused once rather than in five places.
        /// </summary>
        SkillDef CastThisTurn(Order[] acting, int index, out int slot)
        {
            slot = ClassLibrary.SkillSlot(acting[index].Type);
            if (slot < 0 || !Units[index].Alive || !SkillReady(Units[index], slot)) return null;

            return ClassLibrary.Get(Units[index].Class).SkillAt(slot);
        }

        void ResolveGuards(Order[] acting, int[] usedSlot, TurnLog log)
        {
            for (int i = 0; i < Units.Count; i++)
            {
                int slot;
                SkillDef skill = CastThisTurn(acting, i, out slot);
                if (skill == null || skill.Kind != SkillKind.SelfGuard) continue;

                Units[i].Guarding = true;
                Units[i].Cooldowns[slot] = skill.Cooldown;
                usedSlot[i] = slot;
                log.At(LogKind.Action, Uses(i, skill), Units[i].Cell, Units[i].ActorNumber);
                log.At(LogKind.Effect, Named(i) + " braces behind " + Ink.Bold(skill.Name) + Ink.Tint(Ink.Mute,
                        ": blows land at " + GuardStrength() + " this turn."),
                    Units[i].Cell, Units[i].ActorNumber);
            }
        }

        /// <summary>
        /// Moves are simultaneous: two units that want the same tile both stay put, and a unit
        /// cannot walk into a tile whose occupant is not leaving.
        ///
        /// <paramref name="shoved"/> comes back holding the contested tile for everyone who lost
        /// one, so the view can play the collision rather than leaving the loser standing still.
        /// <paramref name="balked"/> is the same service for the other refusal: the tile each unit
        /// walked at and found somebody already standing on.
        /// </summary>
        void ResolveMovement(Order[] acting, int[] usedSlot, int[] shoved, int[] balked, TurnLog log)
        {
            int count = Units.Count;
            var destination = new int[count];
            var moving = new bool[count];

            // The skill each mover is travelling by, or null for a plain step. Kept so the log can
            // say what each unit did once the contests below have decided whether it worked, rather
            // than announcing a dash that a stronger fighter then refused.
            var travel = new SkillDef[count];
            var start = new int[count];

            // How many steps each charge was aimed for. Zero for everyone who is not charging.
            var strides = new int[count];

            for (int i = 0; i < count; i++)
            {
                destination[i] = Units[i].Cell;
                start[i] = Units[i].Cell;
            }

            for (int i = 0; i < count; i++)
            {
                if (!Units[i].Alive) continue;
                ClassDef def = ClassLibrary.Get(Units[i].Class);

                if (acting[i].Type == OrderType.Move)
                {
                    Map.ReachableCells(Units[i].Cell, def.MoveRange, scratch);
                    if (scratch.Contains(acting[i].TargetCell))
                    {
                        destination[i] = acting[i].TargetCell;
                        moving[i] = true;
                    }
                    continue;
                }

                int slot;
                SkillDef skill = CastThisTurn(acting, i, out slot);
                if (skill == null) continue;

                int target = acting[i].TargetCell;

                if (skill.Kind == SkillKind.Teleport)
                {
                    // A blink ignores terrain entirely: anywhere passable inside the range.
                    if (!Map.IsPassable(target) || Map.Distance(Units[i].Cell, target) > skill.Range) continue;

                }
                else if (skill.Kind == SkillKind.Dash)
                {
                    // A dash is a straight run: nothing impassable may lie on the line, so it cannot
                    // round a crag to land behind it. It still joins the contest below, where two
                    // units wanting one tile are settled by Strength.
                    Map.StraightReachCells(Units[i].Cell, skill.Range, scratch);
                    if (!scratch.Contains(target)) continue;
                }
                else if (skill.Kind == SkillKind.Vanish)
                {
                    // Aiming your own tile is allowed: vanishing on the spot is a real choice when
                    // every neighbouring tile is watched. ReachableCells never returns the start,
                    // so that case is tested separately rather than being quietly rejected.
                    bool standStill = target == Units[i].Cell;
                    if (!standStill)
                    {
                        Map.ReachableCells(Units[i].Cell, skill.Range, scratch);
                        if (!scratch.Contains(target)) continue;
                    }

                    // Set here rather than at the end of the turn so the step itself is already
                    // unseen - the whole point is that nobody watches you take it.
                    Units[i].InvisibleTurns = VanishTurns;
                    // The shroud over the tile left is public - anyone watching that tile saw
                    // someone disappear - so it is witnessed by the tile alone. Where they went is
                    // witnessed only by the Rogue, who is hidden from everyone else.
                    log.At(LogKind.Action, Uses(i, skill), Units[i].Cell, -1, target, Units[i].ActorNumber);
                    log.At(LogKind.Effect, Named(i) + Ink.Tint(Ink.Shadow, " melts into shadow."),
                        Units[i].Cell, -1, target, Units[i].ActorNumber);
                }
                else if (skill.Kind == SkillKind.Charge)
                {
                    // Aimed down one of the eight lines, and counted in steps as a walk is. It
                    // is not a mover in the contest below: where a charge stops depends on who
                    // is standing where once everybody else has finished walking, so it is run
                    // afterwards, on the board they left. See RunCharges.
                    int heading = Map.InBounds(target) ? Map.Heading(Units[i].Cell, target) : -1;
                    if (heading < 0 || Map.Strides(Units[i].Cell, target) > skill.Range) continue;

                    chargeHeading[i] = heading;
                    strides[i] = Map.Strides(Units[i].Cell, target);
                    travel[i] = skill;
                    Units[i].Cooldowns[slot] = skill.Cooldown;
                    usedSlot[i] = slot;
                    continue;
                }
                else
                {
                    continue;
                }

                destination[i] = target;
                moving[i] = true;
                travel[i] = skill;
                Units[i].Cooldowns[slot] = skill.Cooldown;
                usedSlot[i] = slot;
            }

            // Who set out, before the contests below take some of them back off the road.
            var setOut = (bool[])moving.Clone();

            // Contested tiles go to the strongest mover. Equal strength and neither of them takes
            // it, which is the rule the whole board ran on before Strength existed.
            //
            // A deadlock rather than a coin toss is deliberate. Orders are given simultaneously and
            // blind, so the only thing a player can reason about is what the rules guarantee - and
            // "I am stronger, so that tile is mine" is a plan, where "I probably get it" is not.
            // A tie is also usually two of the same class, where a standoff reads as fair.
            var blocked = new bool[count];
            var outmuscled = new bool[count];

            for (int i = 0; i < count; i++)
            {
                if (!moving[i]) continue;
                int mine = ClassLibrary.Get(Units[i].Class).Strength;

                for (int j = 0; j < count; j++)
                {
                    if (i == j || !moving[j] || destination[j] != destination[i]) continue;

                    int theirs = ClassLibrary.Get(Units[j].Class).Strength;
                    if (theirs < mine) continue;

                    blocked[i] = true;
                    if (theirs > mine) outmuscled[i] = true;
                }
            }

            for (int i = 0; i < count; i++)
            {
                if (!blocked[i]) continue;
                moving[i] = false;

                // Kept for the view, which walks the loser onto the tile and throws it back off.
                // Recorded here rather than derived later: once the loop below has run, a unit that
                // lost a contest and one that walked into an occupied tile are both just a unit
                // standing where it started, and only one of them was shoved.
                shoved[i] = destination[i];
            }

            // Walking into someone who is staying fails, and that can cascade.
            //
            // Kept for the view for the same reason the contest above is: once this loop has run, a
            // unit that was turned back at an occupied tile is just a unit standing where it began,
            // which is what Hold looks like. Unlike a contest this one is not logged - the line
            // would have to be witnessed by the tile that turned it back, and a hidden Rogue
            // standing on that tile is exactly who it would be announcing.
            bool changed = true;
            while (changed)
            {
                changed = false;
                for (int i = 0; i < count; i++)
                {
                    if (!moving[i]) continue;
                    for (int j = 0; j < count; j++)
                    {
                        if (i == j || !Units[j].Alive || moving[j]) continue;
                        if (Units[j].Cell != destination[i]) continue;

                        moving[i] = false;
                        balked[i] = destination[i];
                        changed = true;
                        break;
                    }
                }
            }

            for (int i = 0; i < count; i++)
            {
                if (!moving[i]) continue;
                Units[i].Cell = destination[i];

                // A plain step that landed, and nothing else: the tile it left is where a blade
                // swung at it this turn can still find it. See PartingBlow.
                if (travel[i] == null) walkedFrom[i] = start[i];
            }

            RunCharges(strides);

            for (int i = 0; i < count; i++)
            {
                if (setOut[i]) LogTravel(i, travel[i], start[i], destination[i], moving[i], blocked[i], outmuscled[i], log);

                // Said whether or not it got anywhere: a charge stopped on its first step is
                // still a charge, and the blow at the end of it is still coming.
                if (chargeHeading[i] >= 0)
                    log.At(LogKind.Action, Uses(i, travel[i], "charging " + Compass(start[i], acting[i].TargetCell)),
                        start[i], Units[i].ActorNumber, Units[i].Cell, Units[i].ActorNumber);
            }
        }

        /// <summary>
        /// The run of every Charge cast this turn: a step at a time down its line, until the next
        /// tile is one nobody can stand on, one somebody is standing on, or the steps it was
        /// aimed for are spent. The blow comes later, with every other blow - see
        /// <see cref="ResolveOffence"/> - and lands on the tile after the one the run ended on.
        ///
        /// **Run on the board the walkers left, not in the contest with them.** A charge has no
        /// tile it is trying to reach, only a line and whatever is on it, and what is on it is
        /// not known until everyone else has stopped moving. That is also the point of the skill:
        /// a fighter who walks straight back from a Knight is still on the line, one tile
        /// further down it, and is what the run then stops against. Stepping off the line is the
        /// dodge, and standing your ground only means being reached a step sooner.
        ///
        /// It costs two things, both accepted. A walker cannot take the tile a charge is leaving,
        /// because the charger has not left it yet when the walkers are settled. And one charger
        /// behind another on the same line is stopped by a tile that is about to be empty.
        ///
        /// Two charges onto one tile go to the stronger, and level means neither, as for walkers.
        /// </summary>
        void RunCharges(int[] strides)
        {
            int count = Units.Count;

            int longest = 0;
            for (int i = 0; i < count; i++)
                if (chargeHeading[i] >= 0) longest = Mathf.Max(longest, strides[i]);
            if (longest == 0) return;

            var want = new int[count];

            for (int step = 0; step < longest; step++)
            {
                for (int i = 0; i < count; i++)
                {
                    want[i] = -1;
                    if (chargeHeading[i] < 0 || strides[i] <= step) continue;

                    int next = Map.RingStep(Units[i].Cell, chargeHeading[i]);
                    if (next < 0 || !Map.IsPassable(next) || UnitAt(next) >= 0)
                    {
                        strides[i] = 0;
                        continue;
                    }
                    want[i] = next;
                }

                for (int i = 0; i < count; i++)
                {
                    if (want[i] < 0) continue;
                    int mine = ClassLibrary.Get(Units[i].Class).Strength;

                    for (int j = 0; j < count; j++)
                    {
                        if (j == i || want[j] != want[i]) continue;
                        if (ClassLibrary.Get(Units[j].Class).Strength < mine) continue;

                        strides[i] = 0;
                        break;
                    }
                }

                for (int i = 0; i < count; i++)
                    if (want[i] >= 0 && strides[i] > step) Units[i].Cell = want[i];
            }
        }

        /// <summary>
        /// One line for what a mover did, written once the contests are settled so it says what
        /// happened rather than what was tried: a dash or a blink that landed, or a tile that was
        /// fought for and lost.
        ///
        /// A plain step that lands says nothing. Nearly everyone walks nearly every turn, so
        /// "Kim steps north-east." was most of the ACTIONS group, repeating a walk the board had
        /// just drawn and burying the lines that tell you something it does not.
        ///
        /// A unit turned back at somebody's tile is left unsaid, as it always was - the line would
        /// be witnessed by the tile that stopped it, and a hidden Rogue standing there is exactly
        /// who it would be announcing. A vanishing Rogue's cast was logged when it went up, and
        /// where they then stepped is told to them alone.
        /// </summary>
        void LogTravel(int i, SkillDef skill, int from, int to, bool arrived, bool contested, bool outmuscled, TurnLog log)
        {
            int actor = Units[i].ActorNumber;
            bool vanish = skill != null && skill.Kind == SkillKind.Vanish;

            if (arrived)
            {
                if (from == to) return;
                string way = Compass(from, to);

                if (vanish)
                    log.At(LogKind.Action, Named(i) + Ink.Tint(Ink.Shadow, " slips " + way + ", unseen."), to, actor);
                else if (skill != null)
                    log.At(LogKind.Action, Uses(i, skill, skill.Kind == SkillKind.Teleport ? "blinking " + way : "dashing " + way),
                        from, actor, to, actor);
                return;
            }

            if (!contested)
            {
                if (skill != null && !vanish) log.At(LogKind.Action, Uses(i, skill), from, actor);
                return;
            }

            // Witnessed by the tile fought over as well as by the loser, as the contest always was.
            bool skilled = skill != null && !vanish;
            string who = skilled ? Named(i) + " uses " + Ink.Bold(skill.Name) : Named(i);
            string lost = skilled
                ? (outmuscled ? ", but is shouldered off the tile." : ", but another reaches the same tile and neither gives ground.")
                : (outmuscled ? " is shouldered off the tile." : " and another reach the same tile, and neither gives ground.");
            log.At(LogKind.Action, who + Ink.Tint(Ink.Mute, lost), from, actor, to, -1);
        }

        void ResolveOffence(Order[] acting, int[] usedSlot, int[] damage, List<int> hits, TurnLog log)
        {
            for (int i = 0; i < Units.Count; i++)
            {
                if (!Units[i].Alive) continue;
                ClassDef def = ClassLibrary.Get(Units[i].Class);

                // Read before anything below gives the hiding up: throwing a blow reveals whoever
                // threw it, and the blow that did the revealing is the one that earns the ambush.
                strikeBonus[i] = Units[i].Hidden ? def.AmbushPercent : 0;

                if (acting[i].Type == OrderType.Attack)
                {
                    int target = acting[i].TargetCell;
                    if (Map.Distance(Units[i].Cell, target) > def.AttackRange) continue;

                    // Cover, not sight, is what stops a shot. Anything short of total only takes a
                    // bite out of the damage, and ApplyCover does that where the blow lands.
                    //
                    // Said out loud. Targeting offers every tile in range now, including ones with
                    // a crag in the way you may never have seen, so this is a thing a player can
                    // deliberately do - and an order that resolves into complete silence reads as
                    // the order having been dropped, which is a bug we have already had once.
                    // Firing still costs the turn and still gives away that you fired.
                    log.At(LogKind.Action, Named(i) + " attacks.", Units[i].Cell, Units[i].ActorNumber);

                    if (Map.CoverBetween(Units[i].Cell, target) >= 100)
                    {
                        Reveal(i, log);
                        log.Landed(LogKind.Effect,
                            Named(i) + Ink.Tint(Ink.Mute, "'s attack is blocked."),
                            Ink.Tint(Ink.Mute, Unseen(i, null, true) + " is blocked."),
                            Units[i].Cell, Units[i].ActorNumber, target, -1, Units[i].Cell, Units[i].ActorNumber);
                        continue;
                    }

                    Reveal(i, log);
                    Strike(i, target, null, hits, damage, log, strikeBonus[i] > 0 ? "ambushes" : "hits");
                    CleaveFlanks(i, target, def, hits, damage, log);
                    PartingBlow(i, target, def, damage, log);
                    continue;
                }

                // The blow at the end of a charge. Asked of the heading the run left behind rather
                // than of the cast, which reads as spent by now - its cooldown was set as it set off.
                if (chargeHeading[i] >= 0)
                {
                    int ahead = Map.RingStep(Units[i].Cell, chargeHeading[i]);

                    // Off the edge of the board, or into a crag: the run ended against something
                    // that is not there to be hit, the way an attack aimed at a crag is blocked.
                    if (ahead < 0 || Map.CoverBetween(Units[i].Cell, ahead) >= 100) continue;

                    // The class's own attack, struck from wherever the run ended - its damage and
                    // its cover, so there is no second set of numbers to keep in step with the
                    // first. But the point of the sword and not the swing: it lands on the one
                    // tile ahead, cleave or no cleave. Sweeping three, it caught nearly every
                    // way of stepping back from it, and a charge nobody could read was only a
                    // better attack - bot Knights took 87 duels in 100 off Archers with it.
                    Reveal(i, log);
                    Strike(i, ahead, null, hits, damage, log, "charges into");
                    continue;
                }

                int slot;
                SkillDef skill = CastThisTurn(acting, i, out slot);
                if (skill == null) continue;

                if (skill.Kind == SkillKind.Bolt)
                {
                    // No range and no line of sight: the whole idea is striking somewhere you
                    // cannot see, and being shown a glimpse of what you hit.
                    Units[i].Cooldowns[slot] = skill.Cooldown;
                    usedSlot[i] = slot;

                    Units[i].RevealCell = acting[i].TargetCell;
                    Units[i].RevealTurns = RevealTurns;

                    Reveal(i, log);
                    LogThrow(log, i, skill, acting[i].TargetCell);
                    Strike(i, acting[i].TargetCell, skill, hits, damage, log, "strikes");
                    continue;
                }

                if (skill.Kind == SkillKind.Beam)
                {
                    int aim = acting[i].TargetCell;
                    if (Map.Distance(Units[i].Cell, aim) > skill.Range) continue;

                    // Spent whatever it lands on, like every other cast: a crag one tile out does
                    // not un-throw it, and a cast that silently cost nothing reads as a dropped
                    // order. There is no separate "blocked" branch as the blast has, because a beam
                    // has no centre to be denied - BeamCells simply stops at the crag, and the
                    // tiles it did reach are struck.
                    Units[i].Cooldowns[slot] = skill.Cooldown;
                    usedSlot[i] = slot;
                    Reveal(i, log);
                    LogThrow(log, i, skill, aim);

                    BeamCells(skill, Units[i].Cell, aim, beamLine);

                    // The caster's tile is remembered before anything is struck. A shove is
                    // measured from where the blow came from, and if a later beam this same turn
                    // drove the caster somewhere else, the push would be reckoned from a square
                    // they were not standing on when they cast.
                    int cast = Units[i].Cell;

                    for (int c = 0; c < beamLine.Count; c++)
                    {
                        int before = beamLine[c];
                        int dealt = Strike(i, before, skill, hits, damage, log, "blasts");

                        // Only a blow that landed moves anybody. Shoving on presence rather than on
                        // damage meant someone the terrain had completely sheltered was still
                        // thrown a tile backwards - the log saying they were shielded from it while
                        // the board showed them knocked off their feet by it.
                        if (skill.Shove <= 0 || dealt <= 0) continue;

                        // Queued, not applied. Every beam this turn has to resolve against the same
                        // board: shove as you go and the second half of your own line is measured
                        // against tiles the first half just emptied, and two Warlocks firing at
                        // each other would resolve differently depending on unit order.
                        int victim = UnitAt(before);
                        if (victim >= 0) pendingShoves.Add(new Knockback(victim, cast, skill.Shove, i));
                    }
                    continue;
                }

                if (skill.Kind != SkillKind.AreaBlast) continue;

                int center = acting[i].TargetCell;
                if (Map.Distance(Units[i].Cell, center) > skill.Range) continue;

                // The cast happens either way: cooldown spent, hiding broken, and the throw played
                // out by the view, which reads the recorded action rather than whether it landed.
                // You threw it. A crag stopping it in mid-air does not un-throw it, and a cast that
                // silently cost nothing would read as the order having been dropped.
                Units[i].Cooldowns[slot] = skill.Cooldown;
                usedSlot[i] = slot;
                Reveal(i, log);
                LogThrow(log, i, skill, center);

                // Where the blast can *land*. Each cell it then covers works out its own cover from
                // the caster inside Strike, so a unit sheltering at the edge of the blast is spared
                // even though the centre was reachable.
                //
                // A crag stops anything thrown across the ground, a cover-piercing one included:
                // ignoring cover means piercing what is sheltering the target, not lobbing a
                // fireball through a mountain. Only a blow that arcs over the top is exempt.
                if (skill.Cover != CoverRule.FromAbove
                    && Map.CoverBetween(Units[i].Cell, center) >= 100)
                {
                    log.Landed(LogKind.Effect,
                        Named(i) + Ink.Tint(Ink.Mute, "'s ") + Ink.Bold(skill.Name) + Ink.Tint(Ink.Mute, " is blocked."),
                        Ink.Tint(Ink.Mute, Unseen(i, skill, true) + " is blocked."),
                        Units[i].Cell, Units[i].ActorNumber, center, -1, Units[i].Cell, Units[i].ActorNumber);
                    continue;
                }

                BlastCells(skill, center, blastScratch);
                for (int c = 0; c < blastScratch.Count; c++)
                {
                    Strike(i, blastScratch[c], skill, hits, damage, log, "scorches");

                    // What it leaves burning. Queued rather than lit, because a fire lit now would
                    // be standing when this turn's fires bite - and the blast has already taken
                    // its share from whoever was on the tile.
                    if (skill.Burns && Map.IsPassable(blastScratch[c]))
                        pendingFires.Add(new FireState
                        {
                            Cell = blastScratch[c],
                            OwnerActor = Units[i].ActorNumber,
                            Turns = skill.Linger,
                            Damage = skill.LingerDamage,
                        });
                }
            }

        }

        /// <summary>
        /// The parting blow: a blade swung at a tile its target has just walked out of still
        /// catches them, for part of what it would have dealt had they stayed.
        ///
        /// Everyone walks one tile a turn and moves land before blows, so a fighter who stepped
        /// away from a sword was never hit by it - and was then exactly as far away as before,
        /// free to turn round and shoot. Measured over two thousand bot matches, a Knight landed
        /// about one blow a match and a Rogue barely more; five matches in six were settled in
        /// the last three rings, because that was the first time anyone with a blade could reach
        /// anybody. Now turning your back on a blade costs something. Less than standing under
        /// it - the step is still the better half of a bad choice - but no longer nothing.
        ///
        /// The first answer to that was to carry the striker onto the empty tile, and it was
        /// taken out again: it moved a fighter who had only been told to strike, so a careful
        /// swing at a tile that might be empty was no longer a thing a blade could do. This one
        /// leaves the striker where they chose to stand.
        ///
        /// A rule about reach, never about class (<see cref="ClassDef.CatchesRetreat"/>), and
        /// only about a plain step: a dash, a blink or a step into shadow gets clear, which is
        /// what those are for. Only when the swing found nobody - a tile somebody else walked
        /// onto took the blow whole - and never on top of a cleave that already caught them.
        ///
        /// Measured against the tile they left, since that is where the blade met them: its
        /// cover counts and the tile they reached does not. It goes through <see cref="Strike"/>
        /// as its own <see cref="BlowKind"/>, so it is the striker's blow in every way that
        /// matters - theirs to be credited with, and theirs to fell someone by.
        /// </summary>
        void PartingBlow(int attacker, int target, ClassDef def, int[] damage, TurnLog log)
        {
            if (partingBlowPercent <= 0 || !def.CatchesRetreat) return;
            if (Map.Distance(Units[attacker].Cell, target) > 1 || UnitAt(target) >= 0) return;

            int by = Units[attacker].ActorNumber;

            for (int v = 0; v < Units.Count; v++)
            {
                if (!Units[v].Alive || walkedFrom[v] != target) continue;
                if (IsFriendly(by, Units[v].ActorNumber)) return;
                if (blowsBy != null && blowsBy[v * Units.Count + attacker] > 0) return;

                int whole = def.AttackDamage;
                if (strikeBonus[attacker] > 0) whole = Mathf.RoundToInt(whole * (100 + strikeBonus[attacker]) / 100f);
                whole = DamageAfterCover(whole, Units[attacker].Cell, target, CoverRule.AlongTheLine, false);

                int caught = PartingDamage(whole);
                if (caught > 0)
                    Strike(attacker, Units[v].Cell, null, null, damage, log, "catches", BlowKind.Parting, caught);

                // Two fighters never share a tile, so nobody else left this one.
                return;
            }
        }

        /// <summary>What a parting blow lands for, of a blow that would have dealt <paramref name="whole"/>.</summary>
        public int PartingDamage(int whole)
        {
            return ClassLibrary.PartingDamage(whole, partingBlowPercent);
        }

        /// <summary>Fires lit by this turn's blasts, waiting for <see cref="ResolveFires"/> to stand them up.</summary>
        readonly List<FireState> pendingFires = new List<FireState>();

        /// <summary>
        /// Burning ground bites whoever ended the turn standing in it, then burns down a turn, and
        /// only then do this turn's blasts leave their own fires behind.
        ///
        /// It is the Mage's way of saying where somebody may not stand, which is a different thing
        /// from damage. Every blow in this game is aimed at a tile and every step off that tile is
        /// a dodge, so a fighter who keeps moving is very hard to hit - and what makes one readable
        /// is taking tiles away from them. The fire is a few points of that: small enough to walk
        /// through when it matters, certain enough that most people go round.
        ///
        /// Each tile goes through <see cref="Strike"/> on its owner's behalf, so it is theirs in
        /// every way a blow is: it passes through them, it downs a hostile bird, and what it kills
        /// is their kill. An owner who has fallen still owns it - the fire does not go out because
        /// the one who lit it did.
        /// </summary>
        void ResolveFires(int[] damage, List<int> hits, TurnLog log)
        {
            for (int f = 0; f < Fires.Count; f++)
            {
                int owner = UnitIndexOfActor(Fires[f].OwnerActor);
                if (owner < 0) continue;

                // Flashed only where it found someone: a hit burst on every burning tile every
                // turn would be the fire itself drawn twice.
                if (Strike(owner, Fires[f].Cell, null, null, damage, log, "burns", BlowKind.Ground, Fires[f].Damage) > 0)
                    hits.Add(Fires[f].Cell);
            }

            for (int f = Fires.Count - 1; f >= 0; f--)
                if (--Fires[f].Turns <= 0) Fires.RemoveAt(f);

            // A tile burns once. A second blast over ground already alight takes it over rather
            // than stacking on it, so two Mages cannot make one square cost eight.
            for (int p = 0; p < pendingFires.Count; p++)
            {
                Fires.RemoveAll(fire => fire.Cell == pendingFires[p].Cell);
                Fires.Add(pendingFires[p]);
            }
            pendingFires.Clear();
        }

        /// <summary>The fire burning on a tile, or null. One at most - see <see cref="ResolveFires"/>.</summary>
        public FireState FireAt(int cell)
        {
            for (int f = 0; f < Fires.Count; f++)
                if (Fires[f].Cell == cell) return Fires[f];
            return null;
        }

        /// <summary>Resolution's own list. Never reentrant - one blast resolves at a time.</summary>
        readonly List<int> blastScratch = new List<int>();

        /// <summary>The tiles of the beam being resolved. Its own list for the same reason.</summary>
        readonly List<int> beamLine = new List<int>();

        /// <summary>One unit owed a push, and everything needed to work out where to.</summary>
        struct Knockback
        {
            public readonly int Victim;
            public readonly int From;
            public readonly int Tiles;
            public readonly int By;

            public Knockback(int victim, int from, int tiles, int by)
            {
                Victim = victim;
                From = from;
                Tiles = tiles;
                By = by;
            }
        }

        /// <summary>
        /// Pushes owed by blows already struck this turn, applied together once every blow has
        /// landed. Cleared at the top of each turn.
        /// </summary>
        readonly List<Knockback> pendingShoves = new List<Knockback>();

        /// <summary>
        /// Where a unit standing on <paramref name="at"/> goes when driven back by something thrown
        /// from <paramref name="from"/>, or -1 if the ground behind them will not take them.
        ///
        /// The direction is the sign of the offset on each axis, which is the same eight-way
        /// compass the board moves on - measured from the caster's tile rather than from the tile
        /// before it on the line, so a beam that arrives diagonally pushes diagonally.
        ///
        /// Public because the view asks it too. Whether the push happens is a fact about the board,
        /// and a preview that worked it out separately would eventually promise a shove the resolver
        /// refuses - which, for a skill whose whole point is repositioning, is the one lie that
        /// matters.
        /// </summary>
        public int ShoveDestination(int from, int at)
        {
            if (Map == null || from < 0 || at < 0 || from == at) return -1;

            int dx = Map.X(at) - Map.X(from);
            int dy = Map.Y(at) - Map.Y(from);
            int x = Map.X(at) + (dx == 0 ? 0 : (dx > 0 ? 1 : -1));
            int y = Map.Y(at) + (dy == 0 ? 0 : (dy > 0 ? 1 : -1));

            if (!Map.InBounds(x, y)) return -1;

            int behind = Map.Index(x, y);
            if (!Map.IsPassable(behind)) return -1;

            // Nobody home. Birds are not asked about: they do not hold ground, they die to whatever
            // touches their tile, and a unit arriving is something touching it.
            return UnitAt(behind) >= 0 ? -1 : behind;
        }

        /// <summary>
        /// Applies every push owed this turn, after all damage is worked out and before the mist is.
        ///
        /// After the blows, so each beam is measured against the board the turn opened with rather
        /// than one the beam before it rearranged. Before the mist, because being driven into the
        /// mists is the thing a shove is *for*, and a push that did not cost the wither would be a
        /// push into nowhere.
        ///
        /// In unit order and once each. Two Warlocks catching the same target would otherwise walk
        /// it two tiles or fight over the direction, and which of those happened would depend on
        /// the order the units were listed in, which is not a rule anybody can plan against.
        /// </summary>
        void ResolveShoves(int[] knocked, TurnLog log)
        {
            if (pendingShoves.Count == 0) return;

            for (int i = 0; i < Units.Count; i++)
            {
                for (int s = 0; s < pendingShoves.Count; s++)
                {
                    Knockback push = pendingShoves[s];
                    if (push.Victim != i || !Units[i].Alive) continue;
                    if (knocked[i] >= 0) break;

                    int at = Units[i].Cell;
                    for (int step = 0; step < push.Tiles; step++)
                    {
                        int behind = ShoveDestination(push.From, at);
                        if (behind < 0) break;
                        at = behind;
                    }

                    if (at == Units[i].Cell)
                    {
                        // Said out loud. The shove is half the reason to aim this at someone, and a
                        // blow that visibly should have moved them and did not reads as a bug -
                        // the same argument as announcing a blocked shot.
                        // Witnessed where it landed, like the blow that caused it - the caster
                        // learning that their beam pinned somebody in the fog is the beam reporting
                        // what it found.
                        log.At(LogKind.Effect, Named(i) + Ink.Tint(Ink.Mute, " is driven against the ground behind and holds."),
                            Units[i].Cell, Units[i].ActorNumber);
                        break;
                    }

                    // The tile they were *standing on* when it hit, not the one they land on - the
                    // payload's cell array already carries where they end up. This is the other
                    // end, and the view needs both: a unit that walked and was then thrown has to
                    // be drawn walking to here and thrown from here, and from start and finish
                    // alone that is one smooth stroll along a line it never took.
                    knocked[i] = Units[i].Cell;
                    Units[i].Cell = at;
                    log.Landed(LogKind.Effect,
                        Named(push.By) + " drives " + Named(i) + Ink.Tint(Ink.Mute, " back."),
                        Named(i) + Ink.Tint(Ink.Mute, " is driven back."),
                        knocked[i], Units[i].ActorNumber, at, Units[i].ActorNumber,
                        Units[push.By].Cell, Units[push.By].ActorNumber);
                    break;
                }
            }
        }

        /// <summary>
        /// Every tile a blast centred on <paramref name="center"/> lands on: everything within
        /// <see cref="SkillDef.Radius"/> by <see cref="BattleMap.Distance"/>, clipped to the board.
        /// Radius 1 is still the full 3x3; from 2 up the corners go, as they do for reach. A
        /// <see cref="AreaShape.Cross"/> keeps only the tiles in line with the centre - radius 1 is
        /// the target and its four neighbours.
        ///
        /// Shared with the view, which washes these tiles while you are still aiming, for the same
        /// reason <see cref="CellsForOrder"/> is shared: two versions of "what does this hit" would
        /// eventually disagree, and the preview would start lying about the thing it exists to show.
        /// Returns nothing for a skill that is not a blast, so callers do not have to ask twice.
        /// </summary>
        /// <summary>
        /// Every tile a beam covers: the straight run from the caster out to the tile aimed at, the
        /// caster's own square excluded and the target's included. That is exactly
        /// <see cref="BattleMap.LineBetween"/>, which is the point of calling it rather than walking
        /// a line here - the cover sum, the fog check and this have to agree about which tiles the
        /// shot involved, and they only do that by asking the same walk.
        ///
        /// The run stops at the first crag. A beam strikes everything *in the line*, and a mountain
        /// is in the line: without this the tiles past it stayed in the list, the preview washed
        /// them, and <see cref="Strike"/> then quietly dealt nothing to each because cover had
        /// already reached a hundred. Stopping here makes the two answers one answer.
        ///
        /// Shared with the aim preview and the view for the same reason <see cref="BlastCells"/> is.
        /// Returns nothing for a skill that is not a beam, so callers need not ask twice.
        /// </summary>
        public void BeamCells(SkillDef skill, int from, int target, List<int> into)
        {
            BeamFullLine(skill, from, target, into);

            for (int i = 0; i < into.Count; i++)
            {
                // The tile that stops it is still struck - you hit the crag - but nothing beyond it
                // is. Anything short of total only takes a bite, and Strike does that per cell.
                if (Map.CoverAt(into[i]) < 100) continue;
                into.RemoveRange(i + 1, into.Count - i - 1);
                return;
            }
        }

        /// <summary>
        /// The beam's line before terrain is allowed to stop it: pure geometry from the caster to
        /// wherever the line ends.
        ///
        /// Split out for the view, which may not always be allowed to apply the truncation. Where
        /// the crag that stops a beam sits on ground the player has never scouted, stopping the
        /// preview there would report that tile's terrain - so the overlay asks for this instead
        /// and truncates on its own fog-aware terms. See <c>BattleView.KnownBeam</c>.
        /// </summary>
        public void BeamFullLine(SkillDef skill, int from, int target, List<int> into)
        {
            into.Clear();
            if (skill == null || Map == null || from < 0 || target < 0) return;
            if (skill.Kind != SkillKind.Beam) return;
            if (Map.Distance(from, target) > skill.Range) return;

            // Where the line actually ends. Two beams want two different things from the tile you
            // picked: Eldritch Blast stops on it, and Pact Weapon only takes its *direction* and
            // carries a fixed two tiles regardless - you swing through the man in front of you.
            //
            // Both are one walk, because the far end is worked out first and the walk is the same
            // either way. Radius is what says which: nothing, and the line ends where you aimed.
            int end = target;
            if (skill.Radius > 0)
            {
                int dx = Map.X(target) - Map.X(from);
                int dy = Map.Y(target) - Map.Y(from);
                int sx = dx == 0 ? 0 : (dx > 0 ? 1 : -1);
                int sy = dy == 0 ? 0 : (dy > 0 ? 1 : -1);

                // Walked out one tile at a time and stopped at the board's edge, rather than
                // computed and clamped: a clamped endpoint slides along the border and bends the
                // line, which would have a swing at the map edge sweeping sideways along it.
                for (int step = 1; step <= skill.Radius; step++)
                {
                    int x = Map.X(from) + sx * step, y = Map.Y(from) + sy * step;
                    if (!Map.InBounds(x, y)) break;
                    end = Map.Index(x, y);
                }
            }

            Map.LineBetween(from, end, beamScratch);
            into.AddRange(beamScratch);
        }

        /// <summary>
        /// Beam resolution's own list, kept off <c>blastScratch</c> because a beam's callers pass
        /// their own list in and the two would overlap the moment anything asked mid-walk.
        /// </summary>
        readonly List<int> beamScratch = new List<int>();

        public void BlastCells(SkillDef skill, int center, List<int> into)
        {
            into.Clear();
            if (skill == null || Map == null || center < 0) return;
            if (skill.Kind != SkillKind.AreaBlast) return;

            int cx = Map.X(center), cy = Map.Y(center);

            for (int dy = -skill.Radius; dy <= skill.Radius; dy++)
            {
                for (int dx = -skill.Radius; dx <= skill.Radius; dx++)
                {
                    int x = cx + dx, y = cy + dy;
                    if (!Map.InBounds(x, y)) continue;

                    if (skill.Shape == AreaShape.Cross && dx != 0 && dy != 0) continue;

                    int cell = Map.Index(x, y);
                    if (Map.Distance(center, cell) > skill.Radius) continue;
                    into.Add(cell);
                }
            }
        }

        /// <summary>
        /// Drops a unit out of hiding. Throwing anything gives you away, so this is called from
        /// every offensive branch, and again from ApplyDamage for a hidden unit that gets hit.
        /// </summary>
        void Reveal(int index, TurnLog log)
        {
            if (Units[index].InvisibleTurns <= 0) return;

            Units[index].InvisibleTurns = 0;
            log.At(LogKind.Effect, Named(index) + Ink.Tint(Ink.Shadow, " is out of the shadows."),
                Units[index].Cell, Units[index].ActorNumber);
        }

        /// <summary>
        /// One cell taking a blow: records the hit for playback, then hurts whatever hostile thing
        /// is standing on it. Friendly fire does not exist - a blow passes through your own.
        ///
        /// Returns the damage that actually landed, and 0 for every way a blow can come to nothing -
        /// an empty tile, one of your own, or someone the terrain sheltered completely. Callers are
        /// free to ignore it, and most do; what needs it is anything a blow does *besides* damage.
        /// A shove is the first of those, and "the blast was stopped but still threw them across the
        /// field" is exactly the contradiction the return value exists to prevent.
        ///
        /// <paramref name="skill"/> is what was thrown, or null for the class's basic attack. Its
        /// damage and its <see cref="CoverRule"/> are the blow's, so the two cannot be passed in
        /// from different places.
        /// </summary>
        int Strike(int attacker, int cell, SkillDef skill,
            List<int> hits, int[] damage, TurnLog log, string verb,
            BlowKind kind = BlowKind.Thrown, int flat = 0)
        {
            if (hits != null) hits.Add(cell);

            int by = Units[attacker].ActorNumber;

            // A parting blow lands on a fighter, not on a tile: the tile it was swung at has
            // already taken the swing, and a bird over the one they fled to was never under it.
            if (kind != BlowKind.Parting) DownBirdAt(cell, by, log);

            int victim = UnitAt(cell);
            if (victim < 0 || IsFriendly(by, Units[victim].ActorNumber)) return 0;

            // A blow that was thrown takes its numbers from what threw it, and gains whatever its
            // thrower earned by being unseen. The others arrive already measured, and terrain has
            // no further say in them: burning ground is on the tile rather than aimed at it, a
            // blow turned back comes from the next square over, and a parting blow was measured
            // against the tile its target left.
            bool thrown = kind == BlowKind.Thrown;
            int baseDamage = !thrown ? flat
                : skill != null ? skill.Damage : ClassLibrary.Get(Units[attacker].Class).AttackDamage;

            int bonus = thrown && strikeBonus != null ? strikeBonus[attacker] : 0;
            if (bonus > 0) baseDamage = Mathf.RoundToInt(baseDamage * (100 + bonus) / 100f);

            CoverRule cover = !thrown ? CoverRule.Ignored : skill != null ? skill.Cover : CoverRule.AlongTheLine;
            int dealt = ApplyCover(baseDamage, Units[attacker].Cell, Units[victim], cover);

            // Both lines are witnessed where the blow landed, never by the thrower as such: what a
            // shot into the fog found is for those who could see it arrive. Named only to whoever
            // can see the thrower - see TurnLog.

            // Fully covered: the blow never reached them. Said out loud, because a blast that
            // visibly washed over someone and did nothing otherwise reads as a bug.
            if (dealt <= 0)
            {
                string shielded = Named(victim) + Ink.Tint(Ink.Mute, " is shielded from ");
                log.Landed(LogKind.Effect,
                    shielded + Named(attacker) + Ink.Tint(Ink.Mute, "."),
                    shielded + Ink.Tint(Ink.Mute, Unseen(attacker, skill, false) + "."),
                    cell, Units[victim].ActorNumber, Units[attacker].Cell, by);
                return 0;
            }

            damage[victim] += dealt;
            if (blowsBy != null) blowsBy[victim * Units.Count + attacker] += dealt;

            string figure = Ink.Loud(Ink.Bad, dealt.ToString());

            if (kind == BlowKind.Ground)
            {
                if (turnMarks != null) turnMarks[victim] |= MarkBurned;

                // Whose fire it is, to those who can see its owner; a fire, to everyone else.
                log.Landed(LogKind.Effect,
                    Named(victim) + " is burned by " + Named(attacker) + "'s fire for " + figure + ".",
                    Named(victim) + " is burned by the fire for " + figure + ".",
                    cell, Units[victim].ActorNumber, Units[attacker].Cell, by);
                return dealt;
            }

            if (kind == BlowKind.Riposte)
            {
                if (turnMarks != null) turnMarks[attacker] |= MarkRiposte;

                log.Landed(LogKind.Effect,
                    Named(attacker) + "'s guard turns the blow back on " + Named(victim) + " for " + figure + ".",
                    "A guard turns the blow back on " + Named(victim) + " for " + figure + ".",
                    cell, Units[victim].ActorNumber, Units[attacker].Cell, by);
                return dealt;
            }

            if (kind == BlowKind.Parting)
            {
                if (turnMarks != null) turnMarks[victim] |= MarkParting;

                // Witnessed on the tile they left as well as the one they reached. Whoever swung
                // is standing beside the first and may not be able to see the second, and a blow
                // of theirs that landed is theirs to be told of.
                string caught = " catches " + Named(victim) + " turning away, for " + figure + ".";
                log.Landed(LogKind.Effect, Named(attacker) + caught, "A blade" + caught,
                    cell, Units[victim].ActorNumber, walkedFrom[victim], -1, Units[attacker].Cell, by);
                return dealt;
            }

            if (bonus > 0 && turnMarks != null) turnMarks[attacker] |= MarkAmbush;

            string landed = " " + verb + " " + Named(victim) + " for " + figure + ".";
            log.Landed(LogKind.Effect, Named(attacker) + landed, Unseen(attacker, skill, true) + landed,
                cell, Units[victim].ActorNumber, Units[attacker].Cell, by);

            TurnBack(attacker, victim, hits, damage, log);
            return dealt;
        }

        /// <summary>
        /// How a blow came to be on the tile it landed on. Nearly all of them were
        /// <see cref="Thrown"/>; the others exist so that everything else which hurts a fighter
        /// still goes through <see cref="Strike"/> rather than round it.
        /// </summary>
        enum BlowKind : byte
        {
            /// <summary>An attack or a skill, aimed this turn by whoever is striking.</summary>
            Thrown = 0,

            /// <summary>Ground a blast left burning. See <see cref="ResolveFires"/>.</summary>
            Ground = 1,

            /// <summary>A guard turning a blow back on whoever struck it. See <see cref="TurnBack"/>.</summary>
            Riposte = 2,

            /// <summary>A blade catching someone who walked out from under it. See <see cref="PartingBlow"/>.</summary>
            Parting = 3,
        }

        /// <summary>
        /// A guard that turns back a blow struck from the next tile: the Knight's Riposte.
        ///
        /// Shield Wall halves what lands, which is worth having and asks nothing of whoever
        /// attacked - they hit for half and were no worse off for swinging at a raised shield. This
        /// is the half that makes guarding a read: brace on the turn someone closes to strike, and
        /// the blow costs them. Only from the next tile, because a shield does not answer an arrow,
        /// and only a blow that landed, for the reason a shove hangs off the same figure - what a
        /// blow does besides damage must agree with the damage about whether it happened.
        ///
        /// It goes back through <see cref="Strike"/> with the two fighters swapped, so it is the
        /// guard's blow in every way that matters: theirs to be credited with, and theirs to fell
        /// someone by.
        /// </summary>
        void TurnBack(int attacker, int victim, List<int> hits, int[] damage, TurnLog log)
        {
            if (!Units[victim].Guarding) return;

            int riposte = ClassLibrary.Get(Units[victim].Class).RiposteDamage;
            if (riposte <= 0 || Map.Distance(Units[attacker].Cell, Units[victim].Cell) > 1) return;

            Strike(victim, Units[attacker].Cell, null, hits, damage, log, "turns back", BlowKind.Riposte, riposte);
        }

        /// <summary>
        /// Sword Cleave. The blow carries into the two cells flanking the one aimed at - the three
        /// neighbours spanning a quarter of the compass, so a swing to the east catches the
        /// north-east and south-east tiles with it.
        ///
        /// It only applies to a neighbouring target. A class with reach and a cleave would be
        /// striking three tiles from across the field, which is not what a sword does.
        /// </summary>
        void CleaveFlanks(int attacker, int target, ClassDef def, List<int> hits, int[] damage, TurnLog log)
        {
            if (def.Passive != PassiveKind.Cleave) return;

            int direction = Map.RingDirection(Units[attacker].Cell, target);
            if (direction < 0) return;

            for (int side = -1; side <= 1; side += 2)
            {
                int cell = Map.RingStep(Units[attacker].Cell, direction + side);
                if (cell >= 0) Strike(attacker, cell, null, hits, damage, log, "cleaves into");
            }
        }

        /// <summary>
        /// Sends up a bird, replacing whatever the caster already had in the air. One bird per
        /// player: the ability is a moving eye, not an accumulating map.
        /// </summary>
        void ResolveScouts(Order[] acting, int[] usedSlot, TurnLog log)
        {
            for (int i = 0; i < Units.Count; i++)
            {
                int slot;
                SkillDef skill = CastThisTurn(acting, i, out slot);
                if (skill == null || skill.Kind != SkillKind.Scout) continue;

                int target = acting[i].TargetCell;
                if (Map.Distance(Units[i].Cell, target) > skill.Range) continue;

                Units[i].Cooldowns[slot] = skill.Cooldown;
                usedSlot[i] = slot;

                Birds.RemoveAll(b => b.OwnerActor == Units[i].ActorNumber);
                Birds.Add(new BirdState { OwnerActor = Units[i].ActorNumber, Cell = target });

                log.At(LogKind.Action, Uses(i, skill), Units[i].Cell, Units[i].ActorNumber, target, -1);
                log.At(LogKind.Effect, Named(i) + "'s bird takes up its post" + Ink.Tint(Ink.Mute,
                        ", watching everything within " + skill.Radius + (skill.Radius == 1 ? " tile." : " tiles.")),
                    Units[i].Cell, Units[i].ActorNumber, target, -1);
            }
        }

        /// <summary>
        /// A bird falls with the Archer who sent it - killed, or gone from the room. Left up, it went
        /// on watching for nobody and taking blows meant for the living, and a dead player's own
        /// view is the whole board anyway.
        ///
        /// Run once the turn's deaths are settled, so a bird is grounded the turn its owner falls
        /// rather than one turn later. Casting already refuses a dead caster, so a bird cannot be
        /// sent up in the same breath as its Archer dies.
        /// </summary>
        void GroundOrphanedBirds(TurnLog log)
        {
            for (int i = Birds.Count - 1; i >= 0; i--)
            {
                int owner = UnitIndexOfActor(Birds[i].OwnerActor);
                if (owner >= 0 && Units[owner].Alive) continue;

                log.At(LogKind.Fallen, NamedActor(Birds[i].OwnerActor) + Ink.Tint(Ink.Mute, "'s bird falls with them."),
                    Birds[i].Cell, -1, -1, Birds[i].OwnerActor);
                Birds.RemoveAt(i);
            }
        }

        /// <summary>
        /// A bird has one health and no cover, so anything hostile that reaches its tile takes it out
        /// of the sky. Every blow goes through Strike, and Strike calls this, so a new way of dealing
        /// damage cannot quietly forget that birds exist.
        ///
        /// <paramref name="byActor"/> is the actor swinging, or -1 for the mist, which has no side
        /// and spares nothing.
        /// </summary>
        void DownBirdAt(int cell, int byActor, TurnLog log)
        {
            for (int i = Birds.Count - 1; i >= 0; i--)
            {
                if (Birds[i].Cell != cell) continue;
                if (byActor >= 0 && IsFriendly(byActor, Birds[i].OwnerActor)) continue;

                log.At(byActor < 0 ? LogKind.Field : LogKind.Effect,
                    NamedActor(Birds[i].OwnerActor) + Ink.Tint(Ink.Mute, byActor < 0 ? "'s bird is lost to the mist." : "'s bird is brought down."),
                    cell, -1, -1, Birds[i].OwnerActor);
                Birds.RemoveAt(i);
            }
        }

        /// <summary>
        /// How far a bird sees, read off the Scout skill that put it there rather than from a
        /// constant here - the range it was thrown and the square it watches are both numbers you
        /// tune on the class asset, so neither should live in C#.
        ///
        /// Measured by <see cref="BattleMap.Distance"/>, so radius 2 is the 5x5 around it less its corners.
        /// </summary>
        public int BirdVisionFor(int ownerActor)
        {
            for (int i = 0; i < Units.Count; i++)
            {
                if (Units[i].ActorNumber != ownerActor) continue;

                ClassDef def = ClassLibrary.Get(Units[i].Class);
                for (int s = 0; s < ClassLibrary.MaxSkills; s++)
                {
                    SkillDef skill = def.SkillAt(s);
                    if (skill != null && skill.Kind == SkillKind.Scout) return skill.Radius;
                }
            }
            return 0;
        }

        /// <summary>A unit's name as the log prints it - see <see cref="Ink.Name"/>.</summary>
        string Named(int index)
        {
            return Ink.Name(Units[index].ActorNumber, Units[index].Nick);
        }

        /// <summary>
        /// "Kim uses Shadowstep." - every skill is announced the same way, so a reader scanning
        /// the actions sees who used what without learning a verb per ability. What the skill then
        /// did is its own line among the effects. <paramref name="doing"/> adds a clause for the
        /// skills that are a way of moving, where where to is the whole of what happened.
        /// </summary>
        string Uses(int index, SkillDef skill, string doing = null)
        {
            return Named(index) + " uses " + Ink.Bold(skill.Name)
                   + (string.IsNullOrEmpty(doing) ? "." : ", " + doing + ".");
        }

        /// <summary>
        /// A throw that lands somewhere other than where it was thrown from: "Kim uses Volley." for
        /// whoever can see Kim, and "Someone uses Volley." for whoever only saw where it came down.
        /// Named by the same rule as the blow it turns into, so the action line cannot give away the
        /// thrower the effect line was careful not to.
        /// </summary>
        void LogThrow(TurnLog log, int index, SkillDef skill, int target)
        {
            int cell = Units[index].Cell, actor = Units[index].ActorNumber;
            log.Landed(LogKind.Action, Uses(index, skill), "Someone uses " + Ink.Bold(skill.Name) + ".",
                cell, actor, target, -1, cell, actor);
        }

        /// <summary>
        /// What arrived, for a reader who cannot see who threw it: "A shot out of the fog", "A Volley
        /// out of the sky". The skill is named because they watched it land, and a Volley says Archer
        /// as plainly as the arrows coming down do - but not which Archer, nor where they stand.
        /// <paramref name="skill"/> is null for a basic attack.
        ///
        /// Out of the sky for a blow that arrives from above: the same fact
        /// <see cref="SkillDef.Cover"/> records, read rather than restated.
        /// </summary>
        string Unseen(int index, SkillDef skill, bool capital)
        {
            string noun = skill != null ? skill.Name
                : ClassLibrary.Get(Units[index].Class).AttackRange > 1 ? "shot" : "blow";
            bool vowel = noun.Length > 0 && "AEIOUaeiou".IndexOf(noun[0]) >= 0;
            string article = vowel ? (capital ? "An" : "an") : (capital ? "A" : "a");
            string from = skill != null && skill.Cover == CoverRule.FromAbove ? " out of the sky" : " out of the fog";
            return article + " " + (skill != null ? Ink.Bold(noun) : noun) + from;
        }

        /// <summary>
        /// Which way one tile lies from another, in the eight directions the board moves in - up the
        /// screen is north. Only the sign of each axis counts, so a two-tile dash reads the same as
        /// a step.
        /// </summary>
        string Compass(int from, int to)
        {
            int dx = Map.X(to) - Map.X(from), dy = Map.Y(to) - Map.Y(from);
            string ns = dy > 0 ? "north" : dy < 0 ? "south" : string.Empty;
            string ew = dx > 0 ? "east" : dx < 0 ? "west" : string.Empty;
            if (ns.Length > 0 && ew.Length > 0) return ns + "-" + ew;
            return ns.Length > 0 ? ns : ew.Length > 0 ? ew : "in place";
        }

        /// <summary>What a guarded fighter takes, as a reader would say it - see <see cref="GuardFactor"/>.</summary>
        static string GuardStrength()
        {
            return Mathf.Approximately(GuardFactor, 0.5f)
                ? "half strength"
                : Mathf.RoundToInt(GuardFactor * 100f) + "% strength";
        }

        string NamedActor(int actor)
        {
            int index = UnitIndexOfActor(actor);
            return index >= 0 ? Named(index) : "A scout";
        }

        /// <summary>
        /// Repaints the reader's own name in the log gold, as their ring is on the board. The host
        /// writes one log for the whole room, so this is the one part of it done on arrival.
        /// </summary>
        string MarkLocalName(string log)
        {
            int local = LocalUnitIndex();
            return local < 0 ? log : Ink.MarkYou(log, Units[local].ActorNumber, Units[local].Nick);
        }

        void ResolveZone(int[] damage, TurnLog log)
        {
            // Same predicate the board paints its warning band from, so the two can never disagree:
            // inside a resolution, "next resolve" is the one we are in.
            if (ZoneShrinksNextResolve)
            {
                ZoneRadius--;

                // The last shrink says it is the last. Otherwise the endgame looked exactly like the
                // turns before it, and a player holding the centre could not tell whether to keep
                // bracing for another shrink or start fighting for the ground they were on.
                // "Shrinks to 0" says nothing to anyone. The last tile is named for what it is.
                log.Everyone(LogKind.Field, Ink.Loud(Ink.Zone, ZoneRadius <= 0
                    ? "The mists close in. One tile is left - the final ring."
                    : ZoneRadius <= FinalZoneRadius
                    ? "The mists close in. Safe ground shrinks to " + ZoneRadius + " - the final ring."
                    : "The mists close in. Safe ground shrinks to " + ZoneRadius + "."));
            }

            int turnDamage = ZoneDamageThisTurn;
            for (int i = 0; i < Units.Count; i++)
            {
                if (!Units[i].Alive || IsInZone(Units[i].Cell)) continue;
                damage[i] += turnDamage;
                log.At(LogKind.Field, Named(i) + Ink.Tint(Ink.Wither, " is withering in the mist for ")
                       + Ink.Loud(Ink.Wither, turnDamage.ToString()) + Ink.Tint(Ink.Wither, "."),
                       Units[i].Cell, Units[i].ActorNumber);
            }

            // The mist takes birds too, or a scout parked in dead ground would keep watching the
            // one part of the map its owner can never reach. It belongs to no one, so it spares
            // no one - hence the -1.
            //
            // The cells are gathered before anything is downed. DownBirdAt clears the whole tile, so
            // two archers' birds sharing a cell both go in one call, and a loop indexing Birds as it
            // shrank walked off the end - throwing mid-ResolveTurn on the host, after the deadline
            // was claimed and units had moved, so that turn never reached BroadcastTurn.
            var deadGround = new List<int>();
            for (int i = 0; i < Birds.Count; i++)
                if (!IsInZone(Birds[i].Cell) && !deadGround.Contains(Birds[i].Cell))
                    deadGround.Add(Birds[i].Cell);
            for (int i = 0; i < deadGround.Count; i++)
                DownBirdAt(deadGround[i], -1, log);
        }

        /// <summary>What standing in the mist costs at the end of the turn being planned. Bots read it too.</summary>
        public int ZoneDamageThisTurn
        {
            get { return zoneBaseDamage + TurnNumber / 6; }
        }

        /// <summary>
        /// Lands the turn's damage, and heals whoever held without being hit. <paramref name="healed"/>
        /// comes back holding what each unit actually recovered, after the cap, for the pop-ups - a
        /// full-health unit that holds recovers nothing and should not claim "+2".
        /// </summary>
        void ApplyDamage(Order[] acting, int[] damage, int[] healed, TurnLog log)
        {
            int count = Units.Count;
            var fell = new bool[count];

            // How far past nothing each of the fallen was driven. Health floors at zero, so this
            // is the only record of it - and it is what settles a fall nobody survived.
            var sank = new int[count];

            for (int i = 0; i < count; i++)
            {
                if (!Units[i].Alive) continue;

                if (damage[i] > 0)
                {
                    Units[i].Hp -= damage[i];

                    // Being hit gives you away even if the blow was blind - which is what makes a
                    // guessed shot into a hiding place worth taking.
                    Reveal(i, log);
                }
                else if (acting[i].Type == OrderType.Wait)
                {
                    // Up to the maximum and never down to it: a relic can carry a fighter past
                    // theirs, and holding must not take that back.
                    int max = ClassLibrary.Get(Units[i].Class).MaxHp;
                    if (Units[i].Hp < max)
                    {
                        int before = Units[i].Hp;
                        Units[i].Hp = Mathf.Min(max, Units[i].Hp + waitHeal);
                        healed[i] = Units[i].Hp - before;
                    }
                }

                if (Units[i].Hp > 0) continue;

                sank[i] = Units[i].Hp;
                Units[i].Hp = 0;
                Units[i].Alive = false;
                fell[i] = true;
            }

            int spared = LastBreath(fell, sank);
            if (spared >= 0)
            {
                Units[spared].Alive = true;
                Units[spared].Hp = 1;
                fell[spared] = false;
                turnMarks[spared] |= MarkLastBreath;
            }

            for (int i = 0; i < count; i++)
            {
                if (!fell[i]) continue;

                // The loudest line a turn can hold, and it names who did it - the same rule
                // the match record counts kills by, so the two cannot credit different people.
                //
                // Everyone hears that they fell - the alive counter says so anyway, and a
                // death the log kept quiet would only make the counter a mystery. That it was
                // the mist stays with those who saw it fall, and who did it with those who
                // could also see them - a killer in the fog is as anonymous here as their
                // blows were, and one who fired blind learns no more than anyone else.
                int killer = KillerOf(i);
                string fallen = Named(i) + Ink.Loud(Ink.Bad, " has fallen.");
                log.LandedOrElse(LogKind.Fallen, killer >= 0
                        ? Named(i) + Ink.Loud(Ink.Bad, " falls to ") + Named(killer) + Ink.Loud(Ink.Bad, ".")
                        : Named(i) + Ink.Loud(Ink.Wither, " is taken by the mist."),
                    fallen, fallen,
                    Units[i].Cell, Units[i].ActorNumber,
                    killer >= 0 ? Units[killer].Cell : -1, killer >= 0 ? Units[killer].ActorNumber : -1);
            }

            // Public, and it can be: the match is over the moment this is written, and the fog
            // lifts with it.
            if (spared >= 0)
                log.Everyone(LogKind.Fallen, Named(spared) + Ink.Loud(Ink.Good, " is left standing")
                                             + Ink.Tint(Ink.Mute, " on a last breath."));
        }

        /// <summary>
        /// Who stays up when every fighter left would otherwise fall in the same turn, or -1.
        ///
        /// Blows land together, so two fighters trading their last ones both fell and the match
        /// ended with nobody holding the field - one bot match in eight did, nearly all of them on
        /// the final tile, which is exactly the fight the whole match has been building to. Now
        /// the one driven least far past nothing is left standing on a single point of health.
        ///
        /// It is a rule to plan around rather than a coin toss, like the tile contest: "I have
        /// more left than they do, so if we trade I am the one who gets up" is a plan. Level, and
        /// nobody does - there is no fair way to pick between two fighters the turn treated alike.
        /// </summary>
        int LastBreath(bool[] fell, int[] sank)
        {
            if (AliveCount() > 0) return -1;

            int best = -1, fallen = 0;
            bool level = false;

            for (int i = 0; i < fell.Length; i++)
            {
                if (!fell[i]) continue;
                fallen++;

                if (best < 0 || sank[i] > sank[best]) { best = i; level = false; }
                else if (sank[i] == sank[best]) level = true;
            }

            // One fighter falling alone is not a trade. It cannot happen while a match is on -
            // the last one standing has already won - but the rule should not depend on that.
            return fallen < 2 || level ? -1 : best;
        }

        // ------------------------------------------------------------ relics

        /// <summary>A tile as the log names it - the coordinates the inspector's header shows.</summary>
        string Spot(int cell)
        {
            return Ink.Loud(Ink.Relic, Map.X(cell) + "," + Map.Y(cell));
        }

        /// <summary>
        /// Lets the relic be taken by whoever ended the turn alive on its tile, or lost if the mist
        /// has reached it.
        ///
        /// **A relic is a place and a time that everyone knows.** That is all it is for. Every blow
        /// in this game lands on a tile and every step off it is a dodge, so a fighter who keeps
        /// moving is nearly impossible to hit and the middle of a match was four people walking -
        /// in bot matches the first fall came around turn twelve and five in six ended in the last
        /// three rings. Taking a relic means standing on a tile the whole room was told about, at
        /// the end of a turn the whole room was told about. It is the one moment nobody can dodge,
        /// which makes it the one moment worth aiming blind at, and worth walking toward.
        ///
        /// Run after the deaths are settled, so a fighter felled on the tile takes nothing with
        /// them and the relic stays for the next; and after a shove, so being driven off it is a
        /// way of denying it. What it gives is health past the maximum - but never further than
        /// one relic's worth - and every skill made ready, which is worth lifting at full health
        /// and not worth camping for.
        ///
        /// <paramref name="goneFrom"/> is the tile it left the field from this turn, or -1, and
        /// <paramref name="takenBy"/> the unit that lifted it, -1 when the mist had it instead.
        /// </summary>
        void ResolveRelic(TurnLog log, out int goneFrom, out int takenBy)
        {
            goneFrom = -1;
            takenBy = -1;
            if (!Relic.Present) return;

            int cell = Relic.Cell;

            if (!IsInZone(cell))
            {
                log.Everyone(LogKind.Field, Ink.Tint(Ink.Relic, "The relic at ") + Spot(cell)
                                            + Ink.Tint(Ink.Relic, " is lost to the mist."));
                goneFrom = cell;
                Relic.Cell = -1;
                return;
            }

            if (TurnNumber < Relic.RipeTurn) return;

            int taker = UnitAt(cell);

            if (taker < 0)
            {
                // Said once, on the turn it ripens: from here it simply lies there, and a line
                // every turn after would be the log nagging about something the board shows.
                if (TurnNumber == Relic.RipeTurn)
                    log.Everyone(LogKind.Field, Ink.Tint(Ink.Relic, "The relic at ") + Spot(cell)
                                                + Ink.Tint(Ink.Relic, " lies unclaimed.")
                                                + Ink.Tint(Ink.Mute, " End a turn on its tile to take it."));
                return;
            }

            UnitState unit = Units[taker];
            int max = ClassLibrary.Get(unit.Class).MaxHp;

            // Past the maximum by one relic's worth and no further. Max rather than a plain clamp,
            // so a fighter already carrying that much is not healed downwards.
            int before = unit.Hp;
            unit.Hp = Mathf.Max(unit.Hp, Mathf.Min(max + relicHeal, unit.Hp + relicHeal));
            int gained = unit.Hp - before;

            for (int s = 0; s < ClassLibrary.MaxSkills; s++) unit.Cooldowns[s] = 0;

            unit.Relics++;
            turnBoons[taker] += gained;
            turnMarks[taker] |= MarkRelic;

            // Who took it is for those who watched. That it was taken is for everyone - the
            // marker leaving the board says so anyway - and it is the price of taking one: the
            // room now knows somebody is standing on that tile.
            string named = Named(taker) + Ink.Tint(Ink.Relic, " takes the relic")
                           + (gained > 0 ? Ink.Tint(Ink.Mute, ": ") + Ink.Loud(Ink.Good, "+" + gained)
                                           + Ink.Tint(Ink.Mute, ", and every skill ready.")
                                         : Ink.Tint(Ink.Mute, ": every skill ready."));
            string taken = Ink.Tint(Ink.Relic, "The relic at ") + Spot(cell) + Ink.Tint(Ink.Relic, " has been taken.");
            log.LandedOrElse(LogKind.Effect, named, named, taken, cell, unit.ActorNumber, -1, -1);

            goneFrom = cell;
            takenBy = taker;
            Relic.Cell = -1;
        }

        /// <summary>
        /// Sends the next relic, when one is due and none is lying on the field. Called once the
        /// turn counter has moved on, like the mist's warning, so what it announces is about the
        /// turns players are about to plan.
        /// </summary>
        void ForetellRelic(TurnLog log)
        {
            if (relicEveryTurns <= 0 || Relic.Present || AliveCount() < 2) return;

            int ripe = TurnNumber + Mathf.Max(1, relicWarmTurns) - 1;
            if (ripe <= 0 || ripe % relicEveryTurns != 0) return;

            int cell = PickRelicCell(ripe);
            if (cell < 0) return;

            Relic.Cell = cell;
            Relic.RipeTurn = ripe;

            int orders = ripe - TurnNumber + 1;
            log.Everyone(LogKind.Field, Ink.Loud(Ink.Relic, "A relic rises at ") + Spot(cell) + Ink.Loud(Ink.Relic, ".")
                                        + Ink.Tint(Ink.Mute, orders <= 1
                                            ? " Whoever stands on its tile when this turn ends takes it."
                                            : " Whoever stands on its tile at the end of turn " + ripe + " takes it."));
        }

        /// <summary>
        /// Where the next relic lies: any tile a fighter can stand on that will still be a tile
        /// clear of the mist's edge when the relic ripens, drawn evenly. -1 once the ring is too
        /// small to hold one.
        ///
        /// **It asks the map and the mist, and nothing about where anybody is.** Placing it fairly
        /// between the fighters would be the obvious kindness and a fog leak: a relic that always
        /// rose midway between people would tell each of them which way the others were. So it is
        /// luck who it rises nearest - and the announcement is what evens that out, because the
        /// nearest fighter is also the one the whole room now knows where to find.
        ///
        /// Not in the last rings. There the fight is already for one known tile, and a relic on
        /// it would only heal whoever was winning.
        /// </summary>
        int PickRelicCell(int ripeTurn)
        {
            if (Map == null) return -1;

            // The ring as it will stand once the turn the relic ripens on has resolved.
            int radius = ZoneRadius;
            for (int turn = TurnNumber; turn <= ripeTurn; turn++)
                if (turn > 0 && turn % zoneShrinkEveryTurns == 0 && radius > FinalZoneRadius) radius--;

            if (radius < 3) return -1;

            relicScratch.Clear();
            for (int cell = 0; cell < Map.CellCount; cell++)
                if (Map.IsPassable(cell) && IsWithinZone(cell, radius - 1)) relicScratch.Add(cell);

            return relicScratch.Count == 0 ? -1 : relicScratch[Random.Range(0, relicScratch.Count)];
        }

        readonly List<int> relicScratch = new List<int>();

        /// <summary>
        /// Turns left before the relic can be taken, counting the one being planned: 1 is "at the
        /// end of this turn", 0 is "it is lying there now", and -1 is no relic at all. The board,
        /// the inspector and the bots all read the countdown from here.
        /// </summary>
        public int RelicTurnsLeft
        {
            get
            {
                if (Relic == null || !Relic.Present) return -1;
                return Mathf.Max(0, Relic.RipeTurn - TurnNumber + 1);
            }
        }

        void BroadcastTurn(TurnOutcome turn)
        {
            Order[] acting = turn.Acting;
            int count = Units.Count;
            var cells = new int[count];
            var hps = new int[count];
            var alive = new byte[count];
            var cooldowns = new byte[count * ClassLibrary.MaxSkills];
            var actions = new byte[count];
            var targets = new int[count];

            for (int i = 0; i < count; i++)
            {
                cells[i] = Units[i].Cell;
                hps[i] = Units[i].Hp;
                alive[i] = Units[i].Alive ? (byte)1 : (byte)0;
                actions[i] = (byte)acting[i].Type;
                targets[i] = acting[i].TargetCell;
                WriteCooldowns(Units[i], cooldowns, i);
            }

            int[] birdOwners, birdCells;
            PackBirds(out birdOwners, out birdCells);

            var payload = new object[]
            {
                TurnNumber, cells, hps, alive, cooldowns, ZoneRadius, turn.Hits.ToArray(), turn.Log, actions, targets,
                nextDeadline, turn.StartCells, turn.StartAlive, birdOwners, birdCells, PackMarks(), turn.Shoved,
                turn.HealthChange, PackTallies(), turn.Balked, turn.Knocked,
                new[] { Relic.Cell, Relic.RipeTurn, turn.RelicGoneFrom, turn.RelicTakenBy },
                turn.Boons, turn.Marks, PackFires()
            };

            PhotonNetwork.RaiseEvent(NetEvent.TurnResult, payload,
                new RaiseEventOptions { Receivers = ReceiverGroup.Others }, SendOptions.SendReliable);

            // The host applies its own result rather than waiting for the round-trip, and this is
            // not an optimisation - it closes a window the host could be seen through.
            //
            // ResolveTurn has already moved Units to where they ended up. Sent to All and handled
            // through the event, the host spent every frame until its own message came back with
            // the new cells in Units but the phase still Planning - and Planning means PositionFor
            // returns the destination outright, with nothing to interpolate from. So the host, and
            // only the host, watched its piece blink onto the target tile, snap back, and then walk
            // there properly once the message landed.
            //
            // Applying it here puts the mutation and the phase change in the same frame. Playback
            // stays in step with everyone else because the beat is driven by the absolute deadline
            // in the payload, not by when this ran - the host simply starts its beat with no
            // latency to absorb, which is what it should always have done.
            ApplyTurnResult(payload);
        }

        void CheckForWinner()
        {
            int aliveCount = 0, last = -1;
            for (int i = 0; i < Units.Count; i++)
            {
                if (!Units[i].Alive) continue;
                aliveCount++;
                last = i;
            }
            if (aliveCount > 1) return;

            PhotonNetwork.RaiseEvent(NetEvent.MatchOver,
                new object[] { last >= 0 ? Units[last].ActorNumber : -1 },
                new RaiseEventOptions { Receivers = ReceiverGroup.All }, SendOptions.SendReliable);
        }

        void ApplyTurnResult(object[] d)
        {
            TurnNumber = (int)d[0];
            var cells = (int[])d[1];
            var hps = (int[])d[2];
            var alive = (byte[])d[3];
            var cooldowns = (byte[])d[4];
            ZoneRadius = (int)d[5];
            zoneClosed = ZoneRadius < zoneRadiusAtOpen;
            zoneRadiusAtOpen = ZoneRadius;
            var hits = (int[])d[6];
            var log = (string[])d[7];
            TurnActions = (byte[])d[8];
            TurnTargets = (int[])d[9];
            nextDeadline = (int)d[10];

            // Where everyone stood at the start of the turn, taken from the payload rather than
            // from local state: the master has already mutated its own Units by this point.
            PrevCells = (int[])d[11];
            var startAlive = (byte[])d[12];

            // Same reason as PrevCells: the master has already thrown away the fact that anybody
            // was refused a tile, so it comes back off its own wire like everyone else's.
            ShovedOff = (int[])d[16];
            Balked = d.Length > 19 ? (int[])d[19] : null;

            // Appended, and read defensively like every field after it: a client on the previous
            // build simply sees a unit standing somewhere new, which is what it saw before there
            // was a shove at all.
            KnockedFrom = d.Length > 20 ? (int[])d[20] : null;

            // What each unit took or recovered, for the pop-ups. Sent rather than derived from the
            // difference in health: health floors at zero, so a killing blow of ten on someone with
            // three left would have read "-3", and the host has already applied it before this runs.
            TurnHealthChange = d.Length > 17 ? (int[])d[17] : null;

            // The relic as it stands after the turn, and how it left the field if it did. Then what
            // the turn gave each unit and did to it that the view has to draw, and what is burning.
            UnpackRelic(d.Length > 21 ? (int[])d[21] : null);

            // Foretold this turn if its countdown is still whole. Read off what arrived rather
            // than compared with what was here before, for the reason PrevCells travels: the
            // host's own relic was already the new one before this ran.
            relicRose = Relic.Present && RelicTurnsLeft >= Mathf.Max(1, relicWarmTurns);
            TurnBoons = d.Length > 22 ? (int[])d[22] : null;
            TurnMarks = d.Length > 23 ? (byte[])d[23] : null;
            UnpackFires(d.Length > 24 ? (int[])d[24] : null);

            prevAlive = new bool[startAlive.Length];
            for (int i = 0; i < startAlive.Length; i++) prevAlive[i] = startAlive[i] != 0;

            for (int i = 0; i < Units.Count && i < cells.Length; i++)
            {
                Units[i].Cell = cells[i];
                Units[i].Hp = hps[i];
                Units[i].Alive = alive[i] != 0;
                ReadCooldowns(Units[i], cooldowns, i);

                // The turn someone fell, for the summary. Taken from the alive-to-dead edge in the
                // payload, so every client records the same turn without another field on the wire.
                bool wasAlive = i < prevAlive.Length && prevAlive[i];
                if (wasAlive && !Units[i].Alive && !fellOnTurn.ContainsKey(Units[i].ActorNumber))
                    fellOnTurn[Units[i].ActorNumber] = TurnNumber;
            }

            UnpackBirds((int[])d[13], (int[])d[14]);
            UnpackMarks((int[])d[15]);
            if (d.Length > 18) UnpackTallies((int[])d[18]);

            HitCells.Clear();
            HitCells.AddRange(hits);
            Log = ReadLog(log);

            submittedOrders.Clear();
            HighlightCells.Clear();
            CursorCell = -1;
            CursorShown = false;
            OrderLocked = false;
            PendingType = OrderType.Wait;

            Phase = MatchPhase.Resolving;
            ResolveT = 0f;
            swingPlayed = false;
            impactPlayed = false;
            shovePlayed = false;

            hud.Refresh();
            RenderNow();
        }

        // ------------------------------------------------------------ helpers

        public int UnitAt(int cell)
        {
            for (int i = 0; i < Units.Count; i++)
                if (Units[i].Alive && Units[i].Cell == cell) return i;
            return -1;
        }

        public bool IsInZone(int cell)
        {
            return IsWithinZone(cell, ZoneRadius);
        }

        /// <summary>
        /// Zone test against an arbitrary radius. The board uses it with the post-shrink radius to
        /// mark the band of ground the mist is about to take.
        /// </summary>
        public bool IsWithinZone(int cell, int radius)
        {
            if (Map == null) return true;
            int dx = Map.X(cell) - Map.X(ZoneCenter);
            int dy = Map.Y(cell) - Map.Y(ZoneCenter);
            return dx * dx + dy * dy <= radius * radius;
        }

        /// <summary>
        /// Whether the coming resolution pulls the mist in by one. Read during planning it means
        /// "at the end of this turn"; read from inside ResolveZone it means "right now". Every client
        /// can evaluate it without being told, because TurnNumber, ZoneRadius and the shrink interval
        /// are all either broadcast or baked into the scene.
        /// </summary>
        public bool ZoneShrinksNextResolve
        {
            get { return TurnNumber > 0 && TurnNumber % zoneShrinkEveryTurns == 0 && ZoneRadius > FinalZoneRadius; }
        }

        /// <summary>The radius the mist stops at - <see cref="finalZoneRadius"/>, never below 0.</summary>
        public int FinalZoneRadius
        {
            get { return Mathf.Max(0, finalZoneRadius); }
        }

        /// <summary>
        /// Where the mist closes to: the passable tile nearest the middle of the map.
        ///
        /// The final ring is one tile, so that tile must be one you can stand on. This used to be the
        /// middle outright, and the ring stopped at radius 1 for exactly that reason - a crag in the
        /// middle would have left nowhere safe at all. Chosen by the host and broadcast, so no
        /// client has to agree on the search, and ties go to the lower index so it is repeatable.
        /// </summary>
        static int SafeCentre(BattleMap map)
        {
            int mx = map.Width / 2, my = map.Height / 2;
            int best = map.Index(mx, my), bestDistance = int.MaxValue;

            for (int cell = 0; cell < map.CellCount; cell++)
            {
                if (!map.IsPassable(cell)) continue;
                int dx = map.X(cell) - mx, dy = map.Y(cell) - my;
                int distance = dx * dx + dy * dy;
                if (distance >= bestDistance) continue;
                bestDistance = distance;
                best = cell;
            }
            return best;
        }

        /// <summary>
        /// Resolutions left before the mist moves. 0 means the one at the end of this turn,
        /// -1 means it has closed as far as it ever will.
        /// </summary>
        public int TurnsUntilShrink
        {
            get
            {
                if (ZoneRadius <= FinalZoneRadius) return -1;
                if (TurnNumber == 0) return zoneShrinkEveryTurns;

                int since = TurnNumber % zoneShrinkEveryTurns;
                return since == 0 ? 0 : zoneShrinkEveryTurns - since;
            }
        }

        /// <summary>
        /// What a blow actually lands for, after everything between the two of them and whatever
        /// the victim is standing in.
        ///
        /// Cover is measured from the attacker rather than read off the victim's tile, so the same
        /// call answers for a cleave flank and for each cell of a blast without any of them working
        /// it out separately. Total cover returns zero rather than the one-point floor: the floor
        /// exists so a heavily shielded hit still stings, and a shot that never arrived should not.
        ///
        /// Which of the three cover rules applies is the blow's own, not the class's - see
        /// <see cref="CoverRule"/>.
        /// </summary>
        int ApplyCover(int baseDamage, int fromCell, UnitState victim, CoverRule rule)
        {
            return DamageAfterCover(baseDamage, fromCell, victim.Cell, rule, victim.Guarding);
        }

        /// <summary>
        /// <see cref="ApplyCover"/> for a tile rather than a unit, so a bot weighing a shot or a
        /// threat asks the rule the resolver uses instead of keeping a copy that drifts from it.
        /// </summary>
        /// <summary>What a blow keeps against a fighter behind a guard. The log quotes it, so it is named.</summary>
        public const float GuardFactor = 0.5f;

        public int DamageAfterCover(int baseDamage, int fromCell, int victimCell, CoverRule rule, bool guarding)
        {
            float dealt = baseDamage;
            if (rule != CoverRule.Ignored)
            {
                // A blow from overhead never crossed the ground between the two of them, so nothing
                // on that ground gets a say. Only what the victim is standing in does.
                int cover = rule == CoverRule.FromAbove
                    ? Map.CoverAt(victimCell)
                    : Map.CoverBetween(fromCell, victimCell);

                if (cover >= 100) return 0;
                dealt *= (100 - cover) / 100f;
            }
            if (guarding) dealt *= GuardFactor;
            return Mathf.Max(1, Mathf.RoundToInt(dealt));
        }

        public int AliveCount()
        {
            int n = 0;
            for (int i = 0; i < Units.Count; i++) if (Units[i].Alive) n++;
            return n;
        }

        /// <summary>
        /// The fighters still standing as the board shows them. The result arrives already knowing
        /// who fell, and a counter that dropped the moment it did announced the killing blow before
        /// it had been swung - so the turn now playing counts its dead only once the blows land, on
        /// the beat the death sound plays.
        /// </summary>
        public int AliveShown()
        {
            bool landed = Phase != MatchPhase.Resolving || impactPlayed;
            return AliveCount() + (landed ? 0 : FallenThisTurn());
        }

        /// <summary>
        /// How many were alive when the turn now playing began and are not now - the mist, blows and
        /// anyone who left alike, since every one of them is a fighter fewer.
        /// </summary>
        public int FallenThisTurn()
        {
            if (prevAlive == null) return 0;

            int n = 0;
            for (int i = 0; i < Units.Count && i < prevAlive.Length; i++)
                if (prevAlive[i] && !Units[i].Alive) n++;
            return n;
        }

        /// <summary>
        /// Redraws the board without recomputing what you can see.
        ///
        /// Plenty of the board moves on its own: the mist breathes, the closing ring pulses, the
        /// aiming cursor throbs and a scouting bird beats its wings. All of that runs off Time.time,
        /// so a board only redrawn when something happened froze the instant you committed an order
        /// and stopped moving the mouse.
        ///
        /// Vision is deliberately not recomputed here. Nothing moves during planning, so the fog
        /// cannot change, and a full line-of-sight sweep every frame would be paid for nothing.
        /// </summary>
        void Redraw()
        {
            if (Map == null || Fog == null) return;
            view.Render(this, Fog);
        }

        void RenderNow()
        {
            if (Map == null) return;
            RecomputeFog();
            view.Render(this, Fog);
        }

        partial void LiftFog(ref bool lifted);

        /// <summary>What this client can see on the board as it stands. Also what the log is read through.</summary>
        void RecomputeFog()
        {
            // The editor's harness may lift the fog to look at a playback whole - see
            // MatchController.Sim.cs. In a build this call does not exist.
            bool lifted = false;
            LiftFog(ref lifted);

            UnitState me = LocalUnit();
            int eye = (!lifted && me != null && me.Alive) ? me.Cell : -1;
            int vision = me != null ? ClassLibrary.Get(me.Class).Vision : 0;
            Fog.Recompute(Map, eye, vision);

            // Your own birds see for you, and they see over the crag rather than round it - a scout
            // that obeyed line of sight from the ground would be no better than standing there.
            if (eye >= 0)
            {
                int actor = PhotonNetwork.LocalPlayer.ActorNumber;
                for (int i = 0; i < Birds.Count; i++)
                    if (Birds[i].OwnerActor == actor)
                        Fog.RevealAround(Map, Birds[i].Cell, BirdVisionFor(actor));

                // The tile a Wayward Bolt lit, for as long as the flash lasts. Radius 0 is the one
                // cell it struck and nothing around it.
                if (me.RevealTurns > 0) Fog.RevealAround(Map, me.RevealCell, 0);
            }
        }

        /// <summary>
        /// The turn's log as this client may read it - see <see cref="TurnLog"/> for the rule.
        ///
        /// Read through two fogs: the one the turn was planned under, and the one after it. Things
        /// happen mid-turn, between the two, and a fight on the tile you just walked away from was
        /// fought in front of you. Called once the result is applied, so the second fog is the
        /// board playback is about to show, and a unit's hiding is as it stands after the turn -
        /// struck out of it, or still in it.
        /// </summary>
        string ReadLog(string[] entries)
        {
            bool[] before = Fog.CopyVisible();
            RecomputeFog();

            int local = LocalActorNumber;
            string read = TurnLog.Read(entries, (cell, actor) =>
            {
                if (actor >= 0 && actor == local) return true;
                if (cell < 0 || cell >= before.Length) return false;
                if (!before[cell] && !Fog.IsVisible(cell)) return false;

                int index = actor >= 0 ? UnitIndexOfActor(actor) : -1;
                return index < 0 || !IsHiddenFrom(Units[index], local);
            });

            // An empty panel after a turn read as the log having broken; this says it did not.
            return string.IsNullOrEmpty(read)
                ? Ink.Tint(Ink.Mute, "Nothing stirs that you can see.")
                : MarkLocalName(read);
        }

        // ------------------------------------------------------------ room callbacks

        public override void OnPlayerEnteredRoom(Player newPlayer)
        {
            hud.Refresh();
            if (!PhotonNetwork.IsMasterClient || Phase != MatchPhase.Planning || Map == null) return;

            // Catch a late arrival up as a spectator: same payload, current values.
            int count = Units.Count;
            var actors = new int[count];
            var classes = new byte[count];
            var cells = new int[count];
            var hps = new int[count];
            var alive = new byte[count];
            var cooldowns = new byte[count * ClassLibrary.MaxSkills];
            var nicks = new string[count];

            for (int i = 0; i < count; i++)
            {
                actors[i] = Units[i].ActorNumber;
                classes[i] = (byte)Units[i].Class;
                cells[i] = Units[i].Cell;
                hps[i] = Units[i].Hp;
                alive[i] = Units[i].Alive ? (byte)1 : (byte)0;
                nicks[i] = Units[i].Nick;
                WriteCooldowns(Units[i], cooldowns, i);
            }

            BroadcastState(CurrentSeed, actors, classes, cells, hps, alive, cooldowns, nicks,
                ZoneCenter, ZoneRadius, TurnNumber, ReceiverGroup.All, newPlayer.ActorNumber);
        }

        public int CurrentSeed { get; private set; }

        /// <summary>The hall's bot roster is a room property, so seating one arrives here on every client.</summary>
        public override void OnRoomPropertiesUpdate(Hashtable changed)
        {
            if (changed != null && changed.ContainsKey(BotRoster.RoomKey)) hud.Refresh();
        }

        public override void OnPlayerLeftRoom(Player otherPlayer)
        {
            // Recorded here rather than in DropDepartedPlayers because that runs on the host only,
            // and every client should be able to produce the same summary.
            if (!leftOnTurn.ContainsKey(otherPlayer.ActorNumber))
                leftOnTurn[otherPlayer.ActorNumber] = TurnNumber;

            hud.Refresh();
        }

        /// <summary>
        /// Fires on whoever the room lands on, whether the watchdog moved it or Photon did after
        /// the old host timed out.
        /// </summary>
        public override void OnMasterClientSwitched(Player newMasterClient)
        {
            takeoverAsked = false;

            // Orders are raised to ReceiverGroup.MasterClient, not to the room, so everything
            // submitted this turn went to the old host and died with it. The new host holds only
            // its own, and everyone else stands still for one turn. That is a fair price for the
            // room surviving, but unexplained it reads as the game silently dropping inputs.
            if (PhotonNetwork.IsMasterClient) announceTakeover = true;

            hud.Refresh();
        }

        public override void OnLeftRoom()
        {
            SceneManager.LoadScene("Lobby");
        }

        public override void OnDisconnected(DisconnectCause cause)
        {
            SceneManager.LoadScene("Lobby");
        }
    }
}
