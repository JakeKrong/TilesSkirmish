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
    /// per tick, resolves them all simultaneously, and broadcasts the resulting state. Everything
    /// travels as RaiseEvent rather than RPCs, so no scene PhotonView / ViewID is needed.
    /// </summary>
    public class MatchController : MonoBehaviourPunCallbacks, IOnEventCallback
    {
        public static MatchController Instance { get; private set; }

        [Header("Wiring")]
        public BattleView view;
        public BattleHUD hud;

        [Header("Rules")]
        public int mapWidth = 14;
        public int mapHeight = 14;
        public float planningSeconds = 5f;
        public float resolveSeconds = 1.15f;
        public float warnAtSeconds = 2f;
        public int zoneShrinkEveryTicks = 3;
        public int zoneBaseDamage = 5;
        public int waitHeal = 2;

        public MatchPhase Phase { get; private set; }
        public BattleMap Map { get; private set; }
        public List<UnitState> Units { get; private set; }
        public FogOfWar Fog { get; private set; }
        public int TickNumber { get; private set; }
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

        /// <summary>Tile under the mouse, -1 when the pointer is off the board or over the UI.</summary>
        public int HoverCell { get; private set; }

        /// <summary>What the tile inspector reads: the keyboard cursor if aiming, otherwise the mouse.</summary>
        public int InspectCell { get { return CursorCell >= 0 ? CursorCell : HoverCell; } }

        /// <summary>Playback state, valid while Phase is Resolving. ResolveT runs 0 -> 1.</summary>
        public float ResolveT { get; private set; }
        public int[] PrevCells { get; private set; }
        public byte[] TickActions { get; private set; }
        public int[] TickTargets { get; private set; }

        bool pendingFinish;
        int pendingWinner = -1;
        bool[] prevAlive;
        bool warned;
        bool swingPlayed;
        bool impactPlayed;

        /// <summary>Absolute Photon ServerTimestamp (ms) at which the next tick resolves.</summary>
        int nextDeadline;

        const float SwingAt = 0.15f;
        const float ImpactAt = 0.42f;

        readonly Dictionary<int, Order> submittedOrders = new Dictionary<int, Order>();
        readonly List<int> scratch = new List<int>();
        Camera cam;

        void Awake()
        {
            Instance = this;
            Units = new List<UnitState>();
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

        int PlanningMs { get { return Mathf.RoundToInt(planningSeconds * 1000f); } }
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

            // Both phases are derived from one shared deadline rather than accumulated locally,
            // so every client agrees on the clock and a backgrounded tab snaps straight to the
            // correct time instead of resuming seconds behind.
            int msLeft = MsUntilDeadline();
            int playbackLeft = msLeft - PlanningMs;

            if (Phase == MatchPhase.Resolving)
            {
                ResolveT = Mathf.Clamp01(1f - playbackLeft / (float)ResolveMs);

                if (!swingPlayed && ResolveT >= SwingAt) { swingPlayed = true; PlaySwingSounds(); }
                if (!impactPlayed && ResolveT >= ImpactAt) { impactPlayed = true; PlayImpactSounds(); }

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
                if (me != null && me.Alive && !OrderLocked) AudioBank.PlayTickWarning();
            }

            HandleKeyboard();
            HandleClick();

            if (PhotonNetwork.IsMasterClient && msLeft <= 0) ResolveTick();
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
            }

            hud.Refresh();
            RenderNow();
        }

        void AnnounceResult()
        {
            bool won = PhotonNetwork.InRoom && WinnerActor == PhotonNetwork.LocalPlayer.ActorNumber;
            if (won) AudioBank.PlayVictory();
            else AudioBank.PlayDefeat();
        }

        bool AudibleAt(int index)
        {
            if (Fog == null) return false;
            if (Fog.IsVisible(Units[index].Cell)) return true;
            return PrevCells != null && index < PrevCells.Length && Fog.IsVisible(PrevCells[index]);
        }

        /// <summary>One sound per distinct action, so eight players do not produce eight swings.</summary>
        void PlaySwingSounds()
        {
            if (TickActions == null) return;

            bool moved = false, melee = false, ranged = false, blast = false, blink = false, guard = false;

            for (int i = 0; i < Units.Count && i < TickActions.Length; i++)
            {
                if (!AudibleAt(i)) continue;

                var action = (OrderType)TickActions[i];
                ClassDef def = ClassLibrary.Get(Units[i].Class);

                if (action == OrderType.Move)
                {
                    if (PrevCells != null && i < PrevCells.Length && PrevCells[i] != Units[i].Cell) moved = true;
                }
                else if (action == OrderType.Attack)
                {
                    if (def.AttackRange <= 1) melee = true;
                    else ranged = true;
                }
                else if (action == OrderType.Skill)
                {
                    if (def.Skill == SkillKind.SelfGuard) guard = true;
                    else if (def.Skill == SkillKind.AreaBlast) blast = true;
                    else blink = true;
                }
            }

            if (moved) AudioBank.PlayStep();
            if (melee) AudioBank.PlaySword();
            if (ranged) AudioBank.PlayBow();
            if (blast) AudioBank.PlayFire();
            if (blink) AudioBank.PlayTeleport();
            if (guard) AudioBank.PlayShield();
        }

        void PlayImpactSounds()
        {
            for (int i = 0; i < HitCells.Count; i++)
            {
                if (!Fog.IsVisible(HitCells[i])) continue;
                AudioBank.PlayImpact();
                break;
            }

            if (prevAlive == null) return;
            for (int i = 0; i < Units.Count && i < prevAlive.Length; i++)
            {
                if (!prevAlive[i] || Units[i].Alive) continue;
                AudioBank.PlayDeath();
                break;
            }
        }

        // ------------------------------------------------------------ local input

        void UpdateHover()
        {
            HoverCell = -1;
            if (cam == null || Map == null) return;
            if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()) return;

            int cell;
            if (view.WorldToCell(cam.ScreenToWorldPoint(Input.mousePosition), out cell)) HoverCell = cell;
        }

        void HandleClick()
        {
            if (!Input.GetMouseButtonDown(0)) return;
            if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()) return;
            if (cam == null) return;

            int cell;
            if (!view.WorldToCell(cam.ScreenToWorldPoint(Input.mousePosition), out cell)) return;
            if (!HighlightCells.Contains(cell)) return;

            CursorCell = cell;
            SubmitOrder(PendingType, cell);
        }

        /// <summary>1-4 or QWER pick the action, arrows aim, Enter commits, Escape backs out.</summary>
        void HandleKeyboard()
        {
            UnitState me = LocalUnit();
            if (me == null || !me.Alive) return;

            if (Input.GetKeyDown(KeyCode.Alpha1) || Input.GetKeyDown(KeyCode.Q))
            {
                SelectOrderType(OrderType.Move);
                return;
            }
            if (Input.GetKeyDown(KeyCode.Alpha2) || Input.GetKeyDown(KeyCode.W))
            {
                SelectOrderType(OrderType.Attack);
                return;
            }
            if (Input.GetKeyDown(KeyCode.Alpha3) || Input.GetKeyDown(KeyCode.E))
            {
                SelectOrderType(OrderType.Skill);
                return;
            }
            if (Input.GetKeyDown(KeyCode.Alpha4) || Input.GetKeyDown(KeyCode.R))
            {
                SelectOrderType(OrderType.Wait);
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
            else if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)
                     || Input.GetKeyDown(KeyCode.Space))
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
            AudioBank.PlayUiCancel();
            hud.Refresh();
            RenderNow();
        }

        void MoveCursor(int dx, int dy)
        {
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

        public int LocalUnitIndex()
        {
            if (!PhotonNetwork.InRoom) return -1;
            int actor = PhotonNetwork.LocalPlayer.ActorNumber;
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
            if (type == OrderType.Skill && me.Cooldown > 0)
            {
                AudioBank.PlayUiCancel();
                return;
            }

            PendingType = type;
            HighlightCells.Clear();
            CursorCell = -1;

            if (type == OrderType.Wait)
            {
                SubmitOrder(OrderType.Wait, me.Cell);
                return;
            }

            if (type == OrderType.Skill && def.Skill == SkillKind.SelfGuard)
            {
                SubmitOrder(OrderType.Skill, me.Cell);
                return;
            }

            if (type == OrderType.Move)
            {
                Map.ReachableCells(me.Cell, def.MoveRange, HighlightCells);
            }
            else if (type == OrderType.Attack)
            {
                Map.CellsInSight(me.Cell, def.AttackRange, HighlightCells);
            }
            else if (def.Skill == SkillKind.Teleport)
            {
                Map.CellsInSight(me.Cell, def.SkillRange, scratch);
                for (int i = 0; i < scratch.Count; i++)
                    if (Map.IsPassable(scratch[i])) HighlightCells.Add(scratch[i]);
            }
            else
            {
                Map.CellsInSight(me.Cell, def.SkillRange, HighlightCells);
            }

            CursorCell = PickInitialCursor(me);
            AudioBank.PlayUiMove();

            hud.Refresh();
            RenderNow();
        }

        void SubmitOrder(OrderType type, int targetCell)
        {
            PendingType = type;
            PendingTarget = targetCell;
            OrderLocked = true;
            HighlightCells.Clear();
            CursorCell = -1;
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
            if (!PhotonNetwork.InRoom || PhotonNetwork.CurrentRoom.PlayerCount < 2) return;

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
                        && PhotonNetwork.CurrentRoom.PlayerCount >= 2) BeginMatch();
                    break;

                case NetEvent.MatchState:
                    ApplyMatchState((object[])photonEvent.CustomData);
                    break;

                case NetEvent.SubmitOrder:
                    if (PhotonNetwork.IsMasterClient)
                    {
                        var data = (object[])photonEvent.CustomData;
                        submittedOrders[photonEvent.Sender] = new Order((OrderType)(byte)data[0], (int)data[1]);
                    }
                    break;

                case NetEvent.TickResult:
                    ApplyTickResult((object[])photonEvent.CustomData);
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

        /// <summary>Master builds the roster and the map seed, then broadcasts the opening state.</summary>
        void BeginMatch()
        {
            Player[] players = PhotonNetwork.PlayerList;
            int count = players.Length;
            int seed = Random.Range(int.MinValue, int.MaxValue);

            var map = new BattleMap(mapWidth, mapHeight, seed);

            var actors = new int[count];
            var classes = new byte[count];
            var cells = new int[count];
            var hps = new int[count];
            var alive = new byte[count];
            var cooldowns = new byte[count];
            var nicks = new string[count];
            var taken = new List<int>();

            for (int i = 0; i < count; i++)
            {
                byte classId = ReadClass(players[i]);
                ClassDef def = ClassLibrary.Get((UnitClass)classId);

                actors[i] = players[i].ActorNumber;
                classes[i] = classId;
                cells[i] = PickSpawn(map, i, count, taken);
                hps[i] = def.MaxHp;
                alive[i] = 1;
                cooldowns[i] = 0;
                nicks[i] = string.IsNullOrEmpty(players[i].NickName)
                    ? def.Name + " " + players[i].ActorNumber
                    : players[i].NickName;

                taken.Add(cells[i]);
            }

            int center = map.Index(mapWidth / 2, mapHeight / 2);
            // Just under the corner distance, so the far corners are already unsafe at tick 0.
            int radius = Mathf.RoundToInt(Mathf.Max(mapWidth, mapHeight) * 0.62f);

            // No playback beat before the first tick, so the opening deadline is one planning window.
            nextDeadline = PhotonNetwork.ServerTimestamp + PlanningMs;

            BroadcastState(seed, actors, classes, cells, hps, alive, cooldowns, nicks, center, radius, 0,
                ReceiverGroup.All, 0);
        }

        void BroadcastState(int seed, int[] actors, byte[] classes, int[] cells, int[] hps, byte[] alive,
            byte[] cooldowns, string[] nicks, int center, int radius, int tick,
            ReceiverGroup receivers, int targetActor)
        {
            var payload = new object[]
            {
                seed, actors, classes, cells, hps, alive, cooldowns, nicks, center, radius, tick, nextDeadline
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

        int PickSpawn(BattleMap map, int index, int total, List<int> taken)
        {
            float angle = (index / (float)Mathf.Max(1, total)) * Mathf.PI * 2f;
            int bx = Mathf.Clamp(Mathf.RoundToInt(mapWidth * 0.5f + Mathf.Cos(angle) * mapWidth * 0.36f), 0, mapWidth - 1);
            int by = Mathf.Clamp(Mathf.RoundToInt(mapHeight * 0.5f + Mathf.Sin(angle) * mapHeight * 0.36f), 0, mapHeight - 1);

            int maxRing = Mathf.Max(mapWidth, mapHeight);
            for (int ring = 0; ring <= maxRing; ring++)
            {
                for (int dy = -ring; dy <= ring; dy++)
                {
                    for (int dx = -ring; dx <= ring; dx++)
                    {
                        int x = bx + dx, y = by + dy;
                        if (!map.InBounds(x, y)) continue;

                        int cell = map.Index(x, y);
                        if (!map.IsPassable(cell) || taken.Contains(cell)) continue;
                        return cell;
                    }
                }
            }
            return 0;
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
            TickNumber = (int)d[10];
            nextDeadline = (int)d[11];

            CurrentSeed = seed;
            Map = new BattleMap(mapWidth, mapHeight, seed);
            Fog = new FogOfWar(Map.CellCount);

            Units.Clear();
            for (int i = 0; i < actors.Length; i++)
            {
                Units.Add(new UnitState
                {
                    ActorNumber = actors[i],
                    Nick = nicks[i],
                    Class = (UnitClass)classes[i],
                    Cell = cells[i],
                    Hp = hps[i],
                    Alive = alive[i] != 0,
                    Cooldown = cooldowns[i],
                });
            }

            submittedOrders.Clear();
            HitCells.Clear();
            HighlightCells.Clear();
            OrderLocked = false;
            PendingType = OrderType.Wait;
            WinnerActor = -1;
            pendingFinish = false;
            pendingWinner = -1;
            prevAlive = null;
            warned = false;
            swingPlayed = false;
            impactPlayed = false;
            CursorCell = -1;
            PrevCells = null;
            TickActions = null;
            TickTargets = null;
            ResolveT = 1f;
            Phase = MatchPhase.Planning;
            TimeLeft = planningSeconds;
            Log = "The horns sound. Choose your move.";

            view.BuildMap(Map);
            AudioBank.PlayMatchStart();
            hud.Refresh();
            RenderNow();
        }

        // ------------------------------------------------------------ simulation (master only)

        void ResolveTick()
        {
            // Claim the next deadline immediately: the master must not resolve again in the
            // frames before its own TickResult round-trips back to it.
            nextDeadline = PhotonNetwork.ServerTimestamp + ResolveMs + PlanningMs;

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

            var log = new StringBuilder();
            var damage = new int[count];
            var usedSkill = new bool[count];
            var hits = new List<int>();
            var acting = new Order[count];

            DropDepartedPlayers(log);

            for (int i = 0; i < count; i++)
            {
                Order order;
                acting[i] = submittedOrders.TryGetValue(Units[i].ActorNumber, out order)
                    ? order
                    : new Order(OrderType.Wait, Units[i].Cell);
                Units[i].Guarding = false;
            }

            ResolveGuards(acting, usedSkill, log);
            ResolveMovement(acting, usedSkill, log);
            ResolveOffence(acting, usedSkill, damage, hits, log);
            ResolveZone(damage, log);
            ApplyDamage(acting, damage, log);

            for (int i = 0; i < count; i++)
                if (!usedSkill[i] && Units[i].Cooldown > 0) Units[i].Cooldown--;

            TickNumber++;

            // Evaluated after the increment, so this is a warning about the turn players are about
            // to plan - not the one just resolved.
            if (ZoneShrinksNextResolve)
                log.AppendLine(LogInk.Tint(LogInk.ZoneWarn,
                    "The mists stir. Safe ground shrinks at the end of this turn."));

            BroadcastTick(acting, hits, log.ToString(), startCells, startAlive);
            CheckForWinner();
        }

        void DropDepartedPlayers(StringBuilder log)
        {
            for (int i = 0; i < Units.Count; i++)
            {
                if (!Units[i].Alive) continue;
                if (PhotonNetwork.CurrentRoom.GetPlayer(Units[i].ActorNumber) != null) continue;

                Units[i].Alive = false;
                Units[i].Hp = 0;
                log.AppendLine(Units[i].Nick + " has left the field.");
            }
        }

        void ResolveGuards(Order[] acting, bool[] usedSkill, StringBuilder log)
        {
            for (int i = 0; i < Units.Count; i++)
            {
                if (!Units[i].Alive || acting[i].Type != OrderType.Skill || Units[i].Cooldown > 0) continue;

                ClassDef def = ClassLibrary.Get(Units[i].Class);
                if (def.Skill != SkillKind.SelfGuard) continue;

                Units[i].Guarding = true;
                Units[i].Cooldown = def.SkillCooldown;
                usedSkill[i] = true;
                log.AppendLine(Units[i].Nick + " braces behind " + def.SkillName + ".");
            }
        }

        /// <summary>
        /// Moves are simultaneous: two units that want the same tile both stay put, and a unit
        /// cannot walk into a tile whose occupant is not leaving.
        /// </summary>
        void ResolveMovement(Order[] acting, bool[] usedSkill, StringBuilder log)
        {
            int count = Units.Count;
            var destination = new int[count];
            var moving = new bool[count];

            for (int i = 0; i < count; i++) destination[i] = Units[i].Cell;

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
                }
                else if (acting[i].Type == OrderType.Skill && def.Skill == SkillKind.Teleport
                         && Units[i].Cooldown <= 0)
                {
                    int target = acting[i].TargetCell;
                    if (Map.IsPassable(target) && Map.Distance(Units[i].Cell, target) <= def.SkillRange)
                    {
                        destination[i] = target;
                        moving[i] = true;
                        Units[i].Cooldown = def.SkillCooldown;
                        usedSkill[i] = true;
                        log.AppendLine(Units[i].Nick + " melts into shadow.");
                    }
                }
            }

            // Contested tiles: nobody wins.
            var blocked = new bool[count];
            for (int i = 0; i < count; i++)
            {
                if (!moving[i]) continue;
                for (int j = 0; j < count; j++)
                {
                    if (i == j || !moving[j]) continue;
                    if (destination[j] == destination[i]) { blocked[i] = true; break; }
                }
            }
            for (int i = 0; i < count; i++) if (blocked[i]) moving[i] = false;

            // Walking into someone who is staying fails, and that can cascade.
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
                        changed = true;
                        break;
                    }
                }
            }

            for (int i = 0; i < count; i++)
                if (moving[i]) Units[i].Cell = destination[i];
        }

        void ResolveOffence(Order[] acting, bool[] usedSkill, int[] damage, List<int> hits, StringBuilder log)
        {
            for (int i = 0; i < Units.Count; i++)
            {
                if (!Units[i].Alive) continue;
                ClassDef def = ClassLibrary.Get(Units[i].Class);

                if (acting[i].Type == OrderType.Attack)
                {
                    int target = acting[i].TargetCell;
                    if (Map.Distance(Units[i].Cell, target) > def.AttackRange) continue;
                    if (!Map.HasLineOfSight(Units[i].Cell, target)) continue;

                    hits.Add(target);
                    int victim = UnitAt(target);
                    if (victim < 0 || victim == i) continue;

                    int dealt = ApplyCover(def.AttackDamage, Units[victim], false);
                    damage[victim] += dealt;
                    log.AppendLine(Units[i].Nick + " hits " + Units[victim].Nick + " for " + dealt + ".");
                }
                else if (acting[i].Type == OrderType.Skill && def.Skill == SkillKind.AreaBlast
                         && Units[i].Cooldown <= 0)
                {
                    int center = acting[i].TargetCell;
                    if (Map.Distance(Units[i].Cell, center) > def.SkillRange) continue;
                    if (!Map.HasLineOfSight(Units[i].Cell, center)) continue;

                    Units[i].Cooldown = def.SkillCooldown;
                    usedSkill[i] = true;
                    log.AppendLine(Units[i].Nick + " looses " + def.SkillName + ".");

                    bool ignoresCover = Units[i].Class == UnitClass.Mage;
                    for (int dy = -def.SkillRadius; dy <= def.SkillRadius; dy++)
                    {
                        for (int dx = -def.SkillRadius; dx <= def.SkillRadius; dx++)
                        {
                            int x = Map.X(center) + dx, y = Map.Y(center) + dy;
                            if (!Map.InBounds(x, y)) continue;

                            int cell = Map.Index(x, y);
                            hits.Add(cell);

                            int victim = UnitAt(cell);
                            if (victim < 0 || victim == i) continue;

                            int dealt = ApplyCover(def.SkillDamage, Units[victim], ignoresCover);
                            damage[victim] += dealt;
                            log.AppendLine(Units[i].Nick + " scorches " + Units[victim].Nick + " for " + dealt + ".");
                        }
                    }
                }
            }
        }

        void ResolveZone(int[] damage, StringBuilder log)
        {
            // Same predicate the board paints its warning band from, so the two can never disagree:
            // inside a resolution, "next resolve" is the one we are in.
            if (ZoneShrinksNextResolve)
            {
                ZoneRadius--;
                log.AppendLine(LogInk.Loud(LogInk.Zone,
                    "The mists close in. Safe ground shrinks to " + ZoneRadius + "."));
            }

            int tickDamage = zoneBaseDamage + TickNumber / 6;
            for (int i = 0; i < Units.Count; i++)
            {
                if (!Units[i].Alive || IsInZone(Units[i].Cell)) continue;
                damage[i] += tickDamage;
                log.AppendLine(LogInk.Tint(LogInk.Wither,
                    Units[i].Nick + " is withering in the mist (" + tickDamage + ")."));
            }
        }

        void ApplyDamage(Order[] acting, int[] damage, StringBuilder log)
        {
            for (int i = 0; i < Units.Count; i++)
            {
                if (!Units[i].Alive) continue;

                if (damage[i] > 0)
                {
                    Units[i].Hp -= damage[i];
                }
                else if (acting[i].Type == OrderType.Wait)
                {
                    int max = ClassLibrary.Get(Units[i].Class).MaxHp;
                    Units[i].Hp = Mathf.Min(max, Units[i].Hp + waitHeal);
                }

                if (Units[i].Hp <= 0)
                {
                    Units[i].Hp = 0;
                    Units[i].Alive = false;
                    log.AppendLine(Units[i].Nick + " has fallen.");
                }
            }
        }

        void BroadcastTick(Order[] acting, List<int> hits, string log, int[] startCells, byte[] startAlive)
        {
            int count = Units.Count;
            var cells = new int[count];
            var hps = new int[count];
            var alive = new byte[count];
            var cooldowns = new byte[count];
            var actions = new byte[count];
            var targets = new int[count];

            for (int i = 0; i < count; i++)
            {
                cells[i] = Units[i].Cell;
                hps[i] = Units[i].Hp;
                alive[i] = Units[i].Alive ? (byte)1 : (byte)0;
                cooldowns[i] = (byte)Mathf.Clamp(Units[i].Cooldown, 0, 255);
                actions[i] = (byte)acting[i].Type;
                targets[i] = acting[i].TargetCell;
            }

            var payload = new object[]
            {
                TickNumber, cells, hps, alive, cooldowns, ZoneRadius, hits.ToArray(), log, actions, targets,
                nextDeadline, startCells, startAlive
            };

            PhotonNetwork.RaiseEvent(NetEvent.TickResult, payload,
                new RaiseEventOptions { Receivers = ReceiverGroup.All }, SendOptions.SendReliable);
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

        void ApplyTickResult(object[] d)
        {
            TickNumber = (int)d[0];
            var cells = (int[])d[1];
            var hps = (int[])d[2];
            var alive = (byte[])d[3];
            var cooldowns = (byte[])d[4];
            ZoneRadius = (int)d[5];
            var hits = (int[])d[6];
            string log = (string)d[7];
            TickActions = (byte[])d[8];
            TickTargets = (int[])d[9];
            nextDeadline = (int)d[10];

            // Where everyone stood at the start of the tick, taken from the payload rather than
            // from local state: the master has already mutated its own Units by this point.
            PrevCells = (int[])d[11];
            var startAlive = (byte[])d[12];

            prevAlive = new bool[startAlive.Length];
            for (int i = 0; i < startAlive.Length; i++) prevAlive[i] = startAlive[i] != 0;

            for (int i = 0; i < Units.Count && i < cells.Length; i++)
            {
                Units[i].Cell = cells[i];
                Units[i].Hp = hps[i];
                Units[i].Alive = alive[i] != 0;
                Units[i].Cooldown = cooldowns[i];
            }

            HitCells.Clear();
            HitCells.AddRange(hits);
            if (!string.IsNullOrEmpty(log)) Log = log.TrimEnd();

            submittedOrders.Clear();
            HighlightCells.Clear();
            CursorCell = -1;
            OrderLocked = false;
            PendingType = OrderType.Wait;

            Phase = MatchPhase.Resolving;
            ResolveT = 0f;
            swingPlayed = false;
            impactPlayed = false;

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
        /// can evaluate it without being told, because TickNumber, ZoneRadius and the shrink interval
        /// are all either broadcast or baked into the scene.
        /// </summary>
        public bool ZoneShrinksNextResolve
        {
            get { return TickNumber > 0 && TickNumber % zoneShrinkEveryTicks == 0 && ZoneRadius > 2; }
        }

        /// <summary>
        /// Resolutions left before the mist moves. 0 means the one at the end of this turn,
        /// -1 means it has closed as far as it ever will.
        /// </summary>
        public int TicksUntilShrink
        {
            get
            {
                if (ZoneRadius <= 2) return -1;
                if (TickNumber == 0) return zoneShrinkEveryTicks;

                int since = TickNumber % zoneShrinkEveryTicks;
                return since == 0 ? 0 : zoneShrinkEveryTicks - since;
            }
        }

        int ApplyCover(int baseDamage, UnitState victim, bool ignoresCover)
        {
            float dealt = baseDamage;
            if (!ignoresCover)
            {
                int cover = TerrainLibrary.CoverPercent(Map.At(victim.Cell));
                dealt *= (100 - cover) / 100f;
            }
            if (victim.Guarding) dealt *= 0.5f;
            return Mathf.Max(1, Mathf.RoundToInt(dealt));
        }

        public int AliveCount()
        {
            int n = 0;
            for (int i = 0; i < Units.Count; i++) if (Units[i].Alive) n++;
            return n;
        }

        void RenderNow()
        {
            if (Map == null) return;

            UnitState me = LocalUnit();
            int eye = (me != null && me.Alive) ? me.Cell : -1;
            int vision = me != null ? ClassLibrary.Get(me.Class).Vision : 0;
            Fog.Recompute(Map, eye, vision);

            view.Render(this, Fog);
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
            var cooldowns = new byte[count];
            var nicks = new string[count];

            for (int i = 0; i < count; i++)
            {
                actors[i] = Units[i].ActorNumber;
                classes[i] = (byte)Units[i].Class;
                cells[i] = Units[i].Cell;
                hps[i] = Units[i].Hp;
                alive[i] = Units[i].Alive ? (byte)1 : (byte)0;
                cooldowns[i] = (byte)Mathf.Clamp(Units[i].Cooldown, 0, 255);
                nicks[i] = Units[i].Nick;
            }

            BroadcastState(CurrentSeed, actors, classes, cells, hps, alive, cooldowns, nicks,
                ZoneCenter, ZoneRadius, TickNumber, ReceiverGroup.All, newPlayer.ActorNumber);
        }

        public int CurrentSeed { get; private set; }

        public override void OnPlayerLeftRoom(Player otherPlayer)
        {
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
