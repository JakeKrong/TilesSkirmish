using System.Collections.Generic;
using System.Text;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using TMPro;

namespace TilesSkirmish
{
    /// <summary>Waiting room, order bar, tile inspector and result screen. Never mutates match state.</summary>
    public class BattleHUD : MonoBehaviour
    {
        public MatchController match;

        [Header("Panels")]
        public GameObject waitingPanel;
        public GameObject battlePanel;
        public GameObject resultPanel;

        [Header("Waiting room")]
        public TMP_Text rosterText;
        public Button startButton;
        public Button leaveHallButton;
        public TMP_Text startHintText;

        [Tooltip("Seat and unseat bots. Either works for anyone in the hall, like the muster itself.")]
        public Button addBotButton;
        public Button removeBotButton;

        [Tooltip("Fill every empty seat with a bot at the muster. Ticked unless the room says otherwise; " +
                 "seating bots by hand is for when it is not.")]
        public Toggle fillBotsToggle;

        [Header("Top bar")]
        public TMP_Text turnText;
        public Image timerFill;
        public TMP_Text aliveText;
        public TMP_Text zoneText;
        public Button forfeitButton;

        [Header("Your unit")]
        public Image selfClassIcon;
        public TMP_Text selfNameText;
        public TMP_Text selfHpText;
        public TMP_Text selfStrengthText;
        public TMP_Text selfDamageText;
        public TMP_Text selfSightText;

        [Tooltip("The glyphs beside those numbers. Hidden with them once there is no fighter to " +
                 "describe: left up, the sword sat across the wrapped 'next round' line.")]
        public Image selfHpIcon;
        public Image selfStrengthIcon;
        public Image selfDamageIcon;
        public Image selfSightIcon;

        /// <summary>
        /// One entry per skill slot in the unit panel: the art, and the turns left painted over it.
        /// Hovering one hands the tile inspector over to that skill - see <see cref="HoveredSkill"/>.
        /// </summary>
        [System.Serializable]
        public class SkillTile
        {
            public GameObject root;
            public Image icon;

            [Tooltip("The tile is how a skill is chosen with a mouse. It stopped being only a " +
                     "readout when the order bar stopped carrying skill buttons.")]
            public Button button;

            [Tooltip("Scrim and number over the whole tile. Switched off entirely while ready, so " +
                     "an available skill is clean art rather than art with a box on it.")]
            public GameObject badge;

            public TMP_Text cooldown;

            [Tooltip("Which key casts it, in the tile's corner. The order bar used to say this.")]
            public TMP_Text keyLabel;
        }

        public SkillTile[] skillTiles;

        [Tooltip("The class's passive, after its skills: art to rest the pointer on for the rule, and " +
                 "nothing to click or key to press - it is always on. Hidden for a class without one. " +
                 "Uses the skill tile's shape; its button, badge and cooldown are left empty.")]
        public SkillTile passiveTile;

        [Tooltip("The small notice under the timer once only bots are left standing and the turns " +
                 "run on the short clock.")]
        public GameObject botsNotice;
        public TMP_Text botsNoticeText;

        [Header("Tile inspector")]
        [Tooltip("The panel itself. Grown downwards to fit whatever the trait list needs.")]
        public RectTransform inspectPanel;

        [Tooltip("Divider between the terrain block and the occupant block. Follows the trait text.")]
        public RectTransform inspectUnitRule;

        [Tooltip("The caption in the header strip. It said TILE while describing a skill, because " +
                 "it was scene text from before the panel took on its second job.")]
        public TMP_Text inspectHeaderText;

        public TMP_Text inspectTitleText;
        public Image inspectTerrainIcon;
        public TMP_Text inspectTerrainText;
        public TMP_Text inspectTraitsText;
        public Image inspectUnitIcon;
        public TMP_Text inspectUnitText;

        [Tooltip("The occupant's numbers, as icons. Hidden whenever there is no occupant to describe.")]
        public RectTransform inspectStatRow;
        public TMP_Text inspectStatHp;
        public TMP_Text inspectStatStrength;
        public TMP_Text inspectStatDamage;
        public TMP_Text inspectStatRange;

        [Header("Orders")]
        public TMP_Text logText;

        [Tooltip("The log's panel. A column of its own on a wide screen; on a tall one a drawer over " +
                 "the board, shut until asked for - a phone has no column to spare for it.")]
        public GameObject logPanel;

        [Tooltip("Opens and shuts the drawer. Only shown on a tall screen - see LayoutVariants.")]
        public Button logButton;

        [Tooltip("The drawer's own close, in its header.")]
        public Button logCloseButton;

        public TMP_Text orderHintText;
        // Three orders, which is every order every class always has. The skills left this bar for
        // their own tiles in the unit panel: a bar that grows a button per skill slot is a bar that
        // has to be rebuilt to raise MaxSkills, and two of its five buttons spent their width
        // restating a name and a number the tile was already showing.
        public Button moveButton;
        public Button attackButton;
        public Button waitButton;

        [Tooltip("The glyph on the Attack button. The scene gives it the sword; in a match it is " +
                 "the weapon of whoever is playing - ClassDef.AttackIcon.")]
        public Image attackOrderIcon;

        /// <summary>
        /// The sword the scene put on the Attack button, kept for a class with no weapon glyph of
        /// its own. Taken the first time the button is dressed rather than in Start, because the
        /// match can ask for a refresh before this object has started.
        /// </summary>
        Sprite swordIcon;
        bool swordKept;

        [Header("Result")]
        public TMP_Text resultText;
        public Button rematchButton;
        public Button leaveButton;

        [Tooltip("Match record, in the bottom-left corner of the result screen. Kept out of the " +
                 "result text so turn counts do not sit directly under 'Victory.'")]
        public TMP_Text matchSummaryText;

        [Tooltip("Your own damage dealt, damage taken and kills, in the bottom-right corner of the " +
                 "result screen.")]
        public TMP_Text matchStatsText;

        [Header("Icons")]
        public Sprite[] terrainIcons;   // indexed by TerrainType

        readonly StringBuilder builder = new StringBuilder();
        int lastInspected = -2;

        /// <summary>Health reads as a fraction, not a count - 8 HP is healthy on one class and dire on another.</summary>
        static string HpColour(int hp, int max)
        {
            float left = max <= 0 ? 0f : hp / (float)max;
            if (left <= 0.34f) return Ink.Bad;
            if (left <= 0.67f) return Ink.Warn;
            return Ink.Good;
        }

        void Start()
        {
            // Before any wiring: a stale scene would otherwise throw on the first null reference
            // and never reach the diagnostic.
            ValidateWiring();

            startButton.onClick.AddListener(match.RequestStart);
            rematchButton.onClick.AddListener(match.RequestStart);
            leaveButton.onClick.AddListener(match.LeaveToLobby);
            if (leaveHallButton != null) leaveHallButton.onClick.AddListener(Leave);
            if (forfeitButton != null) forfeitButton.onClick.AddListener(Leave);
            if (addBotButton != null) addBotButton.onClick.AddListener(AddBot);
            if (removeBotButton != null) removeBotButton.onClick.AddListener(RemoveBot);
            if (fillBotsToggle != null) fillBotsToggle.onValueChanged.AddListener(SetFill);

            moveButton.onClick.AddListener(delegate { PickOrder(OrderType.Move); });
            attackButton.onClick.AddListener(delegate { PickOrder(OrderType.Attack); });
            waitButton.onClick.AddListener(delegate { PickOrder(OrderType.Wait); });

            // A skill is chosen on its own tile now. The slot is captured per iteration rather than
            // read off the loop variable, which would hand every tile the last slot.
            if (skillTiles != null)
                for (int i = 0; i < skillTiles.Length; i++)
                {
                    SkillTile tile = skillTiles[i];
                    if (tile == null || tile.button == null) continue;

                    OrderType order = ClassLibrary.OrderForSlot(i);
                    tile.button.onClick.AddListener(delegate { PickOrder(order); });
                }

            if (botsNoticeText != null)
                botsNoticeText.text = Ink.Loud(Ink.Warn, "Only bots remain")
                                      + Ink.Tint(Ink.Mute, "  -  fast-forwarding to the end");

            if (logButton != null) logButton.onClick.AddListener(ToggleLog);
            if (logCloseButton != null) logCloseButton.onClick.AddListener(CloseLog);

            CaptionOrders();
            ShrinkInspectorText(LayoutVariants.IsPortrait);

            // The result screen's buttons name their keys as the order bar's do, and a phone has
            // neither an Enter nor an Esc to press.
            if (TouchFirst)
            {
                DropKey(rematchButton);
                DropKey(leaveButton);
            }

            Refresh();
        }

        void OnEnable() { LayoutVariants.ShapeChanged += OnShapeChanged; }
        void OnDisable() { LayoutVariants.ShapeChanged -= OnShapeChanged; }

        /// <summary>
        /// The builder's rects have just been swapped for the other shape's, which undid everything
        /// laid out at runtime on top of them - the inspector's height, the passive tile's slot - so
        /// all of it is laid out again.
        /// </summary>
        void OnShapeChanged()
        {
            CaptionOrders();
            ShrinkInspectorText(LayoutVariants.IsPortrait);

            // The inspector lays itself out only when what it shows changes, so it is told to
            // forget what it last showed - otherwise it kept the other shape's height.
            lastInspected = -2;
            Refresh();
        }

        string[] orderCaptions;
        TextAlignmentOptions[] orderAlignments;

        /// <summary>
        /// The order buttons' captions. The scene's are written for a keyboard, "Move  [Q]", beside
        /// the glyph. A portrait button is a square with the glyph above its name, so the name goes
        /// under it, centred, and without the key - and a phone drops the key in any shape, since
        /// the brackets are noise when there is no Q to press.
        /// </summary>
        void CaptionOrders()
        {
            Button[] buttons = { moveButton, attackButton, waitButton };
            string[] names = { "Move", "Attack", "Hold" };
            bool compact = LayoutVariants.IsPortrait;

            if (orderCaptions == null)
            {
                orderCaptions = new string[buttons.Length];
                orderAlignments = new TextAlignmentOptions[buttons.Length];
                for (int i = 0; i < buttons.Length; i++)
                {
                    TMP_Text label = CaptionOf(buttons[i]);
                    if (label == null) continue;
                    orderCaptions[i] = label.text;
                    orderAlignments[i] = label.alignment;
                }
            }

            for (int i = 0; i < buttons.Length; i++)
            {
                TMP_Text label = CaptionOf(buttons[i]);
                if (label == null) continue;

                label.text = compact || TouchFirst ? names[i] : orderCaptions[i];
                label.alignment = compact ? TextAlignmentOptions.Center : orderAlignments[i];
            }
        }

        /// <summary>
        /// Whether this is a device you hold rather than one you type at. It decides wording - keys
        /// on buttons, the aiming hint - and nothing about layout, which follows the screen's shape:
        /// a phone browser can be wide and a desktop window can be tall. LobbyUI asks it too.
        /// </summary>
        public static bool TouchFirst { get { return Application.isMobilePlatform; } }

        static TMP_Text CaptionOf(Button button)
        {
            return button != null ? button.GetComponentInChildren<TMP_Text>(true) : null;
        }

        bool logOpen;

        /// <summary>
        /// A wide screen always shows the log, in its own column. A tall one keeps it in a drawer
        /// over the board, shut unless asked for: reading it in a five-second turn was never the
        /// point, and on a phone it would have cost the board a whole column.
        /// </summary>
        void ShowLog()
        {
            if (logPanel == null) return;

            bool shown = !LayoutVariants.IsPortrait || logOpen;
            if (logPanel.activeSelf != shown) logPanel.SetActive(shown);
        }

        void ToggleLog()
        {
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
            logOpen = !logOpen;
            if (logOpen) AudioBank.PlayUiConfirm(); else AudioBank.PlayUiCancel();
            ShowLog();
        }

        void CloseLog()
        {
            if (!logOpen) return;

            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
            logOpen = false;
            AudioBank.PlayUiCancel();
            ShowLog();
        }

        /// <summary>
        /// A clicked button stays selected, and uGUI's Submit fires on Enter and Space. Left alone,
        /// the next Enter re-picked the order instead of committing the aim, and Space clicked the
        /// button again on top of holding - so an order button lets go of focus once it has spoken.
        ///
        /// Picking an order shuts the log drawer: the board under it is what you are about to aim
        /// at, and a drawer left open over it would cost a turn to the five-second clock.
        /// </summary>
        void PickOrder(OrderType type)
        {
            if (logOpen) { logOpen = false; ShowLog(); }
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
            match.SelectOrderType(type);
        }

        /// <summary>Same guard as the lobby: a broken scene should complain, not quietly render blanks.</summary>
        void ValidateWiring()
        {
            var missing = new List<string>();
            if (skillTiles == null || skillTiles.Length < ClassLibrary.MaxSkills) missing.Add("skillTiles");
            if (inspectHeaderText == null) missing.Add("inspectHeaderText");
            if (inspectTerrainIcon == null) missing.Add("inspectTerrainIcon");
            if (inspectUnitIcon == null) missing.Add("inspectUnitIcon");
            if (inspectStatRow == null) missing.Add("inspectStatRow");
            if (inspectStatHp == null) missing.Add("inspectStatHp");
            if (inspectStatStrength == null) missing.Add("inspectStatStrength");
            if (inspectStatDamage == null) missing.Add("inspectStatDamage");
            if (inspectStatRange == null) missing.Add("inspectStatRange");
            if (selfDamageText == null) missing.Add("selfDamageText");
            if (selfHpIcon == null) missing.Add("selfHpIcon");
            if (selfStrengthIcon == null) missing.Add("selfStrengthIcon");
            if (selfDamageIcon == null) missing.Add("selfDamageIcon");
            if (selfSightIcon == null) missing.Add("selfSightIcon");
            if (leaveHallButton == null) missing.Add("leaveHallButton");
            if (forfeitButton == null) missing.Add("forfeitButton");
            if (addBotButton == null) missing.Add("addBotButton");
            if (removeBotButton == null) missing.Add("removeBotButton");
            if (fillBotsToggle == null) missing.Add("fillBotsToggle");
            if (matchSummaryText == null) missing.Add("matchSummaryText");
            if (matchStatsText == null) missing.Add("matchStatsText");
            if (terrainIcons == null || terrainIcons.Length == 0) missing.Add("terrainIcons");
            if (passiveTile == null || passiveTile.root == null || passiveTile.icon == null) missing.Add("passiveTile");
            if (botsNotice == null) missing.Add("botsNotice");
            if (botsNoticeText == null) missing.Add("botsNoticeText");
            if (logPanel == null) missing.Add("logPanel");
            if (logButton == null) missing.Add("logButton");
            if (logCloseButton == null) missing.Add("logCloseButton");
            if (attackOrderIcon == null) missing.Add("attackOrderIcon");
            if (missing.Count == 0) return;

            Debug.LogError("BattleHUD is missing scene references: " + string.Join(", ", missing.ToArray())
                           + ".  Select the HUD object in Game.unity and reconnect them in the "
                           + "Inspector, or 'git checkout Assets/Scenes/Game.unity' to restore the "
                           + "last committed wiring.");
        }

        void Leave()
        {
            AudioBank.PlayUiCancel();
            match.LeaveToLobby();
        }

        /// <summary>
        /// The roster lives in a room property, so nothing changes here until the server echoes it
        /// back through MatchController.OnRoomPropertiesUpdate - which is also what redraws the hall.
        /// </summary>
        void AddBot()
        {
            if (!PhotonNetwork.InRoom || !BotRoster.CanAdd(PhotonNetwork.CurrentRoom))
            {
                AudioBank.PlayUiCancel();
                return;
            }

            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
            AudioBank.PlayUiConfirm();
            BotRoster.Add(PhotonNetwork.CurrentRoom);
        }

        void RemoveBot()
        {
            if (!PhotonNetwork.InRoom || BotRoster.Fills(PhotonNetwork.CurrentRoom)
                || BotRoster.Read(PhotonNetwork.CurrentRoom).Length == 0)
            {
                AudioBank.PlayUiCancel();
                return;
            }

            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
            AudioBank.PlayUiCancel();
            BotRoster.RemoveLast(PhotonNetwork.CurrentRoom);
        }

        /// <summary>
        /// A roster line at under a quarter of its strength. Every colour in it is given the alpha, because a colour
        /// tag sets all four channels and would put back what an alpha tag before it took away.
        /// Ink's colours are six digits, so the two more go straight after them.
        /// </summary>
        static string Dimmed(string line)
        {
            const string open = "<color=#";
            var dim = new StringBuilder(line);
            for (int at = line.LastIndexOf(open, System.StringComparison.Ordinal); at >= 0;
                 at = at > 0 ? line.LastIndexOf(open, at - 1, System.StringComparison.Ordinal) : -1)
                dim.Insert(at + open.Length + 6, "38");
            return dim.ToString();
        }

        /// <summary>
        /// The checkbox, by a click or by its key. It writes the room property and nothing else:
        /// the tick itself is set from the room when the server echoes it back, like the roster,
        /// so two people clicking at once both end up looking at what the room actually holds.
        /// </summary>
        void SetFill(bool on)
        {
            if (!PhotonNetwork.InRoom) return;

            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
            if (on) AudioBank.PlayUiConfirm(); else AudioBank.PlayUiCancel();
            BotRoster.SetFill(PhotonNetwork.CurrentRoom, on);
        }

        /// <summary>How long the "-1" beside the alive count stays up, and how much of that is the fade.</summary>
        const float FallenPopSeconds = 2.6f;
        const float FallenFadeSeconds = 1.2f;

        float fallenPopAt = float.NegativeInfinity;
        int fallenPop;
        bool fallenPopShown;

        /// <summary>
        /// Puts a red "-1" beside the alive count, on the beat the turn's blows land. It is the
        /// whole of the kill feed: the count already tells everyone someone fell, which is public,
        /// and the log drawer says who for anyone who wants to look. A feed naming them in the
        /// corner of the board would be one more thing to read in a five-second turn, and one more
        /// strip of a phone screen the board does not get.
        /// </summary>
        public void ShowFallen(int count)
        {
            if (count <= 0) return;

            fallenPop = count;
            fallenPopAt = Time.unscaledTime;
            ShowAlive();
        }

        /// <summary>
        /// The alive count, and the "-n" while it is up. Amber once the field is down to the last
        /// few: the endgame is worth noticing.
        /// </summary>
        void ShowAlive()
        {
            int alive = match.AliveShown();
            string text = Ink.Loud(alive <= 2 ? Ink.Warn : Ink.Good, alive.ToString())
                          + Ink.Tint(Ink.Mute, " / " + match.Units.Count);

            float age = Time.unscaledTime - fallenPopAt;
            fallenPopShown = age < FallenPopSeconds;
            if (fallenPopShown)
            {
                float fade = 1f - Mathf.InverseLerp(FallenPopSeconds - FallenFadeSeconds, FallenPopSeconds, age);
                string alpha = Mathf.RoundToInt(fade * 255f).ToString("X2");
                text += "  " + Ink.Loud(Ink.Bad + alpha, "-" + fallenPop);
            }

            aliveText.text = text;
        }

        void Update()
        {
            HandleMenuKeys();
            UpdateBotsNotice();

            // Redrawn each frame only while it fades, plus the one frame that clears it.
            if (fallenPopShown && aliveText != null && battlePanel.activeSelf) ShowAlive();

            if (match.Phase == MatchPhase.Resolving)
            {
                timerFill.fillAmount = 1f;
                turnText.text = TurnLabel() + Ink.Tint(Ink.Warn, "resolving");
                UpdateInspector();
                return;
            }

            if (match.Phase != MatchPhase.Planning) return;

            float window = match.PlanningSeconds;
            float fraction = window <= 0f ? 0f : match.TimeLeft / window;
            timerFill.fillAmount = Mathf.Clamp01(fraction);

            // A host that has stopped resolving leaves the clock sitting on 0.0s, which reads as
            // the game having crashed. Say what is actually happening instead - the watchdog is
            // already moving the room, and this is the second or two before it lands.
            if (match.HostStalled)
                turnText.text = TurnLabel() + Ink.Loud(Ink.Warn, "waiting for the host...");
            else
                // The last couple of seconds go red: the turn resolves whether or not an order is in.
                turnText.text = TurnLabel() + Ink.Loud(match.TimeLeft <= 2f ? Ink.Bad : Ink.Cool,
                                                  match.TimeLeft.ToString("0.0") + "s");

            UpdateInspector();
        }

        /// <summary>
        /// Says why the clock has gone quick. Once every fighter still standing is a bot, nobody alive
        /// is choosing anything and the planning window drops to <c>botsOnlyPlanningSeconds</c> -
        /// which, unannounced, looks like the game racing out of control in front of the players
        /// who have fallen and are watching it finish.
        ///
        /// Two fighters or more: with one left the match is already over and the result screen is
        /// the notice.
        /// </summary>
        void UpdateBotsNotice()
        {
            if (botsNotice == null) return;

            bool inBattle = match.Phase == MatchPhase.Planning || match.Phase == MatchPhase.Resolving;
            bool show = inBattle && match.OnlyBotsStanding() && match.AliveCount() >= 2;
            if (botsNotice.activeSelf != show) botsNotice.SetActive(show);
        }

        /// <summary>A keycap, so the bracketed keys stop reading as part of the sentence.</summary>
        static string Key(string key) { return Ink.Loud(Ink.Keys, "[" + key + "]"); }

        /// <summary>
        /// The key that casts a skill slot. Skills follow Move and Attack along the same row, so Q
        /// and W mean the same thing no matter who you picked - see MatchController.SkillKeys,
        /// which is where the binding actually lives.
        /// </summary>
        static string SkillKeyLabel(int slot)
        {
            string[] keys = { "E", "R" };
            return slot >= 0 && slot < keys.Length ? keys[slot] : "?";
        }

        string TurnLabel()
        {
            return Ink.Tint(Ink.Mute, "Turn ") + Ink.Bold(match.TurnNumber.ToString())
                   + Ink.Tint(Ink.Mute, "  -  ");
        }

        /// <summary>Enter drives the primary action on each panel; Escape backs out of the room.</summary>
        void HandleMenuKeys()
        {
            bool submit = Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)
                          || Input.GetKeyDown(KeyCode.Space);

            if (match.Phase == MatchPhase.Waiting)
            {
                if (submit && startButton.interactable)
                {
                    AudioBank.PlayUiConfirm();
                    match.RequestStart();
                }
                else if (Input.GetKeyDown(KeyCode.Escape))
                {
                    Leave();
                }
                // Unadvertised, like the rest of the hall's keys.
                else if (Input.GetKeyDown(KeyCode.Equals) || Input.GetKeyDown(KeyCode.KeypadPlus))
                {
                    AddBot();
                }
                else if (Input.GetKeyDown(KeyCode.Minus) || Input.GetKeyDown(KeyCode.KeypadMinus))
                {
                    RemoveBot();
                }
                else if (Input.GetKeyDown(KeyCode.F) && PhotonNetwork.InRoom)
                {
                    SetFill(!BotRoster.Fills(PhotonNetwork.CurrentRoom));
                }
                return;
            }

            if (match.Phase == MatchPhase.Planning || match.Phase == MatchPhase.Resolving)
            {
                // The drawer is reachable from the keyboard too, as everything the pointer can reach
                // must be. Escape and any order key shut it, as picking an order button does.
                if (!LayoutVariants.IsPortrait) return;

                if (Input.GetKeyDown(KeyCode.L)) ToggleLog();
                else if (logOpen && (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.Q)
                                     || Input.GetKeyDown(KeyCode.W) || Input.GetKeyDown(KeyCode.E)
                                     || Input.GetKeyDown(KeyCode.R) || Input.GetKeyDown(KeyCode.Space)))
                    CloseLog();
                return;
            }

            if (match.Phase != MatchPhase.Finished) return;

            if (submit && rematchButton.interactable)
            {
                AudioBank.PlayUiConfirm();
                match.RequestStart();
            }
            else if (Input.GetKeyDown(KeyCode.Escape))
            {
                Leave();
            }
        }

        public void Refresh()
        {
            bool inBattle = match.Phase == MatchPhase.Planning || match.Phase == MatchPhase.Resolving;

            waitingPanel.SetActive(match.Phase == MatchPhase.Waiting);
            battlePanel.SetActive(inBattle);
            resultPanel.SetActive(match.Phase == MatchPhase.Finished);

            lastInspected = -2; // force the inspector to rebuild against the new state

            if (match.Phase == MatchPhase.Waiting) RefreshWaiting();
            else if (inBattle) RefreshBattle();
            else RefreshResult();
        }

        void RefreshWaiting()
        {
            if (!PhotonNetwork.InRoom) return;

            builder.Length = 0;
            // The room's name heads the roster. For a private room it is the invitation - the code
            // is the only way in - and for a public one it is which hall of several you landed in.
            Room room = PhotonNetwork.CurrentRoom;
            builder.AppendLine((RoomCode.IsPrivate(room) ? Ink.Tint(Ink.Mute, "Private room ") : string.Empty)
                               + Ink.Loud(Ink.Warn, room.Name)
                               + Ink.Tint(Ink.Mute, "  (" + BotRoster.Combatants(room) + "/" + BotRoster.Seats + "):"));

            Player[] players = PhotonNetwork.PlayerList;
            for (int i = 0; i < players.Length; i++)
            {
                object value;
                byte classId = 0;
                if (players[i].CustomProperties != null
                    && players[i].CustomProperties.TryGetValue("cls", out value) && value is byte)
                    classId = (byte)value;

                string nick = string.IsNullOrEmpty(players[i].NickName)
                    ? "Player " + players[i].ActorNumber
                    : players[i].NickName;

                bool isYou = players[i].ActorNumber == PhotonNetwork.LocalPlayer.ActorNumber;

                builder.AppendLine("  " + Ink.Loud(isYou ? Ink.You : Ink.Cool, nick)
                                   + Ink.Tint(Ink.Mute, "  -  " + ClassLibrary.Get((UnitClass)classId).Name)
                                   + (players[i].IsMasterClient
                                       ? Ink.Tint(Ink.Warn, "  (host)")
                                       : string.Empty));
            }
            // Bots after the players, in the order they will be seated - and so in the order they
            // stand down if a late human needs the seat.
            //
            // The roster is every seat in the hall, so what the muster will be can be read off
            // it. Bots the hall is seating for itself are listed like the ones seated by hand,
            // but dimmed: they are there because nobody is, and stand down for whoever arrives.
            // A seat nothing will fill says so, rather than leaving the list to end early and
            // the reader to wonder whether the hall is waiting for someone.
            bool fills = BotRoster.Fills(room);
            string bots = BotRoster.Muster(room);
            for (int i = 0; i < bots.Length; i++)
            {
                string line = "  " + Ink.Loud(Ink.Cool, BotRoster.NickFor(i))
                              + Ink.Tint(Ink.Mute, "  -  " + ClassLibrary.Get(BotRoster.ClassAt(bots, i)).Name);
                builder.AppendLine(fills ? Dimmed(line) : line);
            }

            for (int seat = room.PlayerCount + bots.Length; seat < BotRoster.Seats; seat++)
                builder.AppendLine(Dimmed("  " + Ink.Tint(Ink.Mute, "- empty slot -")));

            rosterText.text = builder.ToString();

            // A muster called in the first moment of a new room waits on the server's clock, for
            // less than a second. The button goes quiet and the hint says it was heard, or the
            // wait reads as a press that missed and gets pressed again.
            bool owed = match.MusterOwed;
            bool enough = BotRoster.Combatants(room) >= 2;
            startButton.interactable = enough && !owed;
            if (fillBotsToggle != null) fillBotsToggle.SetIsOnWithoutNotify(fills);
            if (addBotButton != null) addBotButton.interactable = BotRoster.CanAdd(room);
            if (removeBotButton != null) removeBotButton.interactable = !fills && bots.Length > 0;

            // No key hints here, as in the lobby: the keys still work, the hall just doesn't list them.
            startHintText.text = owed
                ? Ink.Tint(Ink.Good, "The muster is called...")
                : enough
                    ? Ink.Tint(Ink.Mute, "Anyone may call the muster.")
                    : Ink.Tint(Ink.Warn, "At least two combatants are needed - add a bot to fight alone.");
        }

        void RefreshBattle()
        {
            UnitState me = match.LocalUnit();
            bool resolving = match.Phase == MatchPhase.Resolving;

            // The Attack button carries your own weapon. Set for the fallen too, whose bar is
            // dark but still theirs, and back to the sword for someone only watching.
            if (attackOrderIcon != null)
            {
                if (!swordKept)
                {
                    swordIcon = attackOrderIcon.sprite;
                    swordKept = true;
                }

                Sprite weapon = me != null ? ClassLibrary.Get(me.Class).AttackIcon : null;
                attackOrderIcon.sprite = weapon != null ? weapon : swordIcon;
            }

            if (me == null || !me.Alive)
            {
                selfClassIcon.enabled = me != null;
                if (me != null) selfClassIcon.sprite = IconForClass(me.Class);

                selfNameText.text = me == null
                    ? Ink.Tint(Ink.Mute, "Spectating")
                    : Ink.Loud(Ink.Bad, "Fallen");
                selfHpText.text = Ink.Tint(Ink.Mute,
                    me == null ? "Joined after the muster" : "You fight again next round");
                selfStrengthText.text = string.Empty;
                selfDamageText.text = string.Empty;
                selfSightText.text = string.Empty;
                ShowStatIcons(false);
                HideSkillTiles();

                SetOrderButtons(false);

                // The fallen watch the same clock, and it drops for them too.
                orderHintText.text = match.CalledEarly && !resolving
                    ? Ink.Tint(Ink.Mute, "Every order is in.")
                    : string.Empty;
            }
            else
            {
                ClassDef def = ClassLibrary.Get(me.Class);

                selfClassIcon.enabled = true;
                selfClassIcon.sprite = IconForClass(me.Class);
                selfNameText.text = Ink.Bold(def.Name);

                selfHpText.text = Ink.Loud(HpColour(me.Hp, def.MaxHp), me.Hp.ToString())
                                  + Ink.Tint(Ink.Mute, " / " + def.MaxHp);
                // Attack and move range stay off: the board draws both the moment you pick the
                // order. The attack's damage came back beside Strength - it was taken off for never
                // changing during a match, but "how hard do I hit" is the question you weigh a trade
                // with, and the lobby that says it is a screen you have left.
                selfStrengthText.text = Ink.Loud(Ink.Warn, def.Strength.ToString());
                selfDamageText.text = Ink.Loud(Ink.Bad, def.AttackDamage.ToString());
                selfSightText.text = Ink.Loud(Ink.Cool, def.Vision.ToString());
                ShowStatIcons(true);

                ShowSkillTiles(def, me, resolving);
                SetOrderButtons(!resolving);

                // The portrait hint shares its row with the log button, a third of the width the
                // landscape line has, so it says only what the moment needs. A finger is told about
                // the second tap and the drag, which nothing else on screen would teach it.
                bool compact = LayoutVariants.IsPortrait;

                if (resolving)
                    orderHintText.text = Ink.Tint(Ink.Warn, "The turn plays out...");
                else if (match.OrderLocked)
                    orderHintText.text = Ink.Tint(Ink.Mute, "Order set: ")
                                         + Ink.Loud(Ink.Good, OrderName(def, match.PendingType))
                                         // Called early, this is the one line that says why the
                                         // clock has just dropped to a second. The narrow row has
                                         // room for that or for how to change an order, and how to
                                         // change one was on it until a moment ago.
                                         + (match.CalledEarly
                                             ? Ink.Tint(Ink.Mute, compact ? ". " : ".  ")
                                               + Ink.Tint(Ink.Warn, "Every order is in")
                                               + Ink.Tint(Ink.Mute, compact ? "." : " - pick again to change it.")
                                             : Ink.Tint(Ink.Mute, compact
                                                 ? ". Pick again to change it."
                                                 : ".  Waiting for the turn - pick again to change it."));
                else if (match.HighlightCells.Count > 0)
                    orderHintText.text = Ink.Tint(Ink.Mute, "Aiming ")
                                         + Ink.Loud(Ink.Warn, OrderName(def, match.PendingType))
                                         // Off the board mid-drag the aim is hidden, and this is the
                                         // one place left to say what lifting will do.
                                         + (match.DragCancelling
                                             ? Ink.Tint(Ink.Mute, " - lift to ") + Ink.Loud(Ink.Bad, "cancel") + Ink.Tint(Ink.Mute, ".")
                                         : TouchFirst
                                             ? Ink.Tint(Ink.Mute, " - tap twice, or drag and lift.")
                                             : compact
                                                 ? Ink.Tint(Ink.Mute, " - click a tile.")
                                                 : Ink.Tint(Ink.Mute, " - click a tile, or ") + Key("arrows")
                                                   + Ink.Tint(Ink.Mute, " to aim and ") + Key("Enter")
                                                   + Ink.Tint(Ink.Mute, " to commit, ") + Key("Esc")
                                                   + Ink.Tint(Ink.Mute, " to back out."));
                else
                    orderHintText.text = TouchFirst || compact
                        ? Ink.Tint(Ink.Mute, "Choose an order.")
                        : OrderKeyHint(def);
            }

            ShowAlive();
            // "final" once the mist has stopped, so the readout answers whether it will shrink again.
            zoneText.text = Ink.Tint(Ink.Mute, "safe radius ")
                            + Ink.Loud(Ink.Warn, match.ZoneRadius.ToString())
                            + (match.TurnsUntilShrink < 0 ? Ink.Tint(Ink.Mute, " final") : string.Empty);
            logText.text = match.Log;
            ShowLog();
        }

        /// <summary>
        /// Rebuilt only when what is being inspected changes, so hovering costs nothing per frame.
        ///
        /// The panel has two jobs now: it describes the tile under the pointer, and it describes a
        /// skill when the pointer is on one of the unit panel's skill tiles instead. One panel
        /// rather than two because they are never both wanted - the pointer is in one place - and a
        /// second box would have to go somewhere the board is not.
        /// </summary>
        void UpdateInspector()
        {
            int skill = HoveredSkill();
            bool passive = skill < 0 && HoveringPassive();

            // The passive has no reach to wash onto the board, so the board is told about skills only.
            match.HoveredSkillSlot = skill;

            // Encoded into one key so any kind of change triggers exactly one rebuild.
            int inspecting = skill >= 0 ? -100 - skill : passive ? -200 : match.InspectCell;
            if (inspecting == lastInspected) return;
            lastInspected = inspecting;

            if (skill >= 0) RebuildSkillInspector(skill);
            else if (passive) RebuildPassiveInspector();
            else RebuildInspector(match.InspectCell);

            LayOutInspector();
        }

        /// <summary>
        /// Hands the tile inspector over to a skill: what it does, what it costs in turns, and how
        /// far it reaches. The reach is also drawn on the board itself while the pointer rests
        /// here - a number of tiles is much harder to judge than the tiles.
        /// </summary>
        void RebuildSkillInspector(int slot)
        {
            UnitState me = match.LocalUnit();
            SkillDef skill = ClassLibrary.Get(me.Class).SkillAt(slot);
            if (skill == null) return;

            // The header already says SKILL, so the corner gives the key that casts it - which is
            // E or R, not the slot number this used to print.
            SetInspectHeader("SKILL");
            inspectTitleText.text = TouchFirst ? string.Empty : Key(SkillKeyLabel(slot));

            inspectTerrainIcon.sprite = skill.Icon;
            inspectTerrainIcon.enabled = skill.Icon != null;
            inspectTerrainText.text = Ink.Bold(skill.Name) + StatusGap + ReadyLabel(me, slot);

            // The figures above the rule, in the order every skill gives them, and the description
            // below it - the same two pieces the character sheet shows, so the lobby and the
            // battle cannot describe one skill in two different shapes. One difference: this
            // panel is what pointing at a skill gets you, so nothing in it can be pointed at in
            // turn, and a rule the sheet only names is written out here.
            inspectTraitsText.text = Unlinked(skill.Summary());

            inspectUnitIcon.enabled = false;
            ShowStatRow(false);
            inspectUnitText.text = Ink.Tint(Ink.Mute, Unlinked(skill.Details(true)));
        }

        /// <summary>
        /// The inspector's third job: the passive, in the same shape a skill takes - art, name, the
        /// rule - so the one thing on the panel you cannot cast reads like the things you can, less
        /// a key and a cooldown. The rule is <see cref="ClassDef.PassiveText"/>, the words the
        /// lobby's sheet uses, so the two screens cannot describe it differently.
        /// </summary>
        void RebuildPassiveInspector()
        {
            UnitState me = match.LocalUnit();
            ClassDef def = ClassLibrary.Get(me.Class);

            SetInspectHeader("PASSIVE");
            inspectTitleText.text = Ink.Tint(Ink.Mute, "always on");

            inspectTerrainIcon.sprite = def.PassiveIcon;
            inspectTerrainIcon.enabled = def.PassiveIcon != null;
            inspectTerrainText.text = Ink.Bold(def.PassiveName) + StatusGap + Status(Ink.Loud(Ink.Good, "passive"));

            inspectTraitsText.text = Ink.Tint(Ink.Mute, "Nothing to cast - it is always in effect.");

            inspectUnitIcon.enabled = false;
            ShowStatRow(false);
            inspectUnitText.text = Ink.Tint(Ink.Mute, Unlinked(def.PassiveText()));
        }

        /// <summary>
        /// A description without its underlines. An underline says "ask me", and in the lobby a
        /// pop-up answers; nothing answers here, where the reach is drawn on the board instead.
        /// </summary>
        static string Unlinked(string text)
        {
            return text.Replace("<u>", string.Empty).Replace("</u>", string.Empty);
        }

        /// <summary>
        /// Slides the occupant block to sit directly under the trait list and sizes the panel to
        /// match, keeping its top edge pinned.
        ///
        /// The trait list runs from two lines on open ground to five on woods that the mist has
        /// taken, and wraps on top of that - up to 117px against the 62px box it was given. With
        /// vertical overflow left on, the surplus printed straight through the divider and over the
        /// occupant's name. Measuring the text instead fixes the overlap without leaving a hole
        /// under the short cases.
        /// </summary>
        void LayOutInspector()
        {
            if (inspectTraitsText == null || inspectUnitRule == null) return;

            const float ruleGap = 10f;      // trait text to divider
            const float blockGap = 12f;     // divider to occupant block
            const float bottomPad = 14f;    // occupant block to panel edge

            RectTransform traits = inspectTraitsText.rectTransform;
            float traitsBottom = traits.anchoredPosition.y - inspectTraitsText.preferredHeight;

            if (LayoutVariants.IsPortrait)
            {
                LayOutInspectorColumns(traitsBottom, bottomPad);
                return;
            }

            float ruleY = traitsBottom - ruleGap;
            inspectUnitRule.anchoredPosition =
                new Vector2(inspectUnitRule.anchoredPosition.x, ruleY);

            float blockTop = ruleY - blockGap;
            if (inspectUnitIcon != null)
            {
                RectTransform icon = inspectUnitIcon.rectTransform;
                icon.anchoredPosition = new Vector2(icon.anchoredPosition.x, blockTop - 2f);
            }

            float contentBottom = blockTop;
            if (inspectUnitText != null)
            {
                RectTransform unit = inspectUnitText.rectTransform;
                unit.anchoredPosition = new Vector2(unit.anchoredPosition.x, blockTop);

                // An occupant is two lines, but a long nickname can wrap it to three.
                float unitHeight = Mathf.Max(inspectUnitText.preferredHeight,
                    inspectUnitIcon != null && inspectUnitIcon.enabled
                        ? inspectUnitIcon.rectTransform.rect.height : 0f);
                contentBottom = blockTop - unitHeight;
            }

            // The stat row goes under whatever the block came out as, so a nickname that wraps
            // pushes it down instead of being written over by it.
            if (inspectStatRow != null && inspectStatRow.gameObject.activeSelf)
            {
                const float statGap = 4f;
                inspectStatRow.anchoredPosition =
                    new Vector2(inspectStatRow.anchoredPosition.x, contentBottom - statGap);
                contentBottom -= statGap + inspectStatRow.rect.height;
            }

            FitInspectPanel(contentBottom, bottomPad, 120f);
        }

        /// <summary>
        /// The portrait inspector: the tile on the left and the occupant - or a skill's description
        /// - on the right, both from the top, which Rebuild Portrait Layout placed. A phone has width
        /// to spare and no height, and stacked the two pushed the panel two rows down the board.
        /// Only the stat row moves, to sit under however many lines the occupant came to; the panel
        /// keeps its height and the text fits itself to it.
        /// </summary>
        void LayOutInspectorColumns(float traitsBottom, float bottomPad)
        {
            float rightBottom = 0f;
            if (inspectUnitText != null)
            {
                RectTransform unit = inspectUnitText.rectTransform;
                float unitHeight = Mathf.Max(inspectUnitText.preferredHeight,
                    inspectUnitIcon != null && inspectUnitIcon.enabled
                        ? inspectUnitIcon.rectTransform.rect.height : 0f);
                rightBottom = unit.anchoredPosition.y - unitHeight;
            }

            if (inspectStatRow != null && inspectStatRow.gameObject.activeSelf)
            {
                const float statGap = 4f;
                inspectStatRow.anchoredPosition =
                    new Vector2(inspectStatRow.anchoredPosition.x, rightBottom - statGap);
            }

            // A fixed height, never grown. It used to grow to the longer column, and the board's
            // gap starts under the panel at rest, so every tile but the plainest - and every long
            // skill - spilled the panel over the top rows of the board. The texts shrink to fit
            // their boxes instead (ShrinkInspectorText), which the builder sized for this height.
            SetInspectHeight(PortraitInspectRest);
        }

        /// <summary>
        /// The portrait inspector's height. Rebuild Portrait Layout leaves exactly this much room
        /// above the board's viewport and sizes the inspector's text boxes to it, so the two read it
        /// from here. Tall enough for woods' three traits beside a fighter's name and numbers at
        /// full size; a crag in the mist, or the wordiest skill, shrinks its text a little.
        /// </summary>
        public const float PortraitInspectRest = 170f;

        void FitInspectPanel(float contentBottom, float bottomPad, float least)
        {
            SetInspectHeight(Mathf.Max(least, -contentBottom + bottomPad));
        }

        void SetInspectHeight(float height)
        {
            if (inspectPanel == null) return;

            // Pivot is centred, so the panel has to be moved by half of whatever it grows by for
            // its top edge to stay where it is.
            float top = inspectPanel.anchoredPosition.y + inspectPanel.sizeDelta.y * 0.5f;
            inspectPanel.sizeDelta = new Vector2(inspectPanel.sizeDelta.x, height);
            inspectPanel.anchoredPosition =
                new Vector2(inspectPanel.anchoredPosition.x, top - height * 0.5f);
        }

        // The inspector texts' sizes as the scene has them, taken before anything here changes
        // them; -1 until then.
        float traitsFontSize = -1f;
        float unitFontSize = -1f;
        float terrainFontSize = -1f;
        TextWrappingModes terrainWrapping;

        /// <summary>
        /// On a tall screen the inspector's texts shrink to fit their boxes rather than run out of
        /// the panel, which has a fixed height there. The heading line - a tile's name, or a skill's
        /// name and whether it is ready - also keeps to one line: across the narrow tile column
        /// "Wayward Bolt   ready" wrapped onto the trait list under it. A wide screen grows the
        /// panel to whatever they need instead, at their own size.
        /// </summary>
        void ShrinkInspectorText(bool tall)
        {
            ShrinkToFit(inspectTraitsText, ref traitsFontSize, tall);
            ShrinkToFit(inspectUnitText, ref unitFontSize, tall);

            if (inspectTerrainText == null) return;
            if (terrainFontSize < 0f) terrainWrapping = inspectTerrainText.textWrappingMode;
            ShrinkToFit(inspectTerrainText, ref terrainFontSize, tall);
            inspectTerrainText.textWrappingMode = tall ? TextWrappingModes.NoWrap : terrainWrapping;
        }

        static void ShrinkToFit(TMP_Text text, ref float size, bool on)
        {
            if (text == null) return;
            if (size < 0f) size = text.fontSize;

            text.enableAutoSizing = on;
            text.fontSizeMax = size;
            text.fontSizeMin = Mathf.Min(size, 11f);
            if (!on) text.fontSize = size;
        }

        void RebuildInspector(int cell)
        {
            if (cell < 0 || match.Map == null)
            {
                // Neither a tile nor a skill yet, so the header does not claim to be either.
                SetInspectHeader("INSPECT");
                inspectTitleText.text = string.Empty;
                inspectTerrainIcon.enabled = false;
                inspectTerrainText.text = Ink.Tint(Ink.Mute, TouchFirst ? "Tap a tile or skill" : "Hover a tile or skill");

                // With nothing to describe, the panel says which field this is. It is said once at
                // the horns and the log moves on; this is where it can still be found on turn nine.
                inspectTraitsText.text = match.Map == null
                    ? string.Empty
                    : Ink.Loud(Ink.Warn, Capitalised(BattleMap.ThemeName(match.Map.Theme))) + "\n"
                      + Ink.Tint(Ink.Mute, BattleMap.ThemeLine(match.Map.Theme));
                inspectUnitIcon.enabled = false;
                inspectUnitText.text = string.Empty;
                ShowStatRow(false);
                return;
            }

            TerrainType terrain = match.Map.At(cell);
            SetInspectHeader("TILE");

            // How far away it is rides in the header beside the coordinates, rather than as the
            // last line of the trait list - one line fewer under the tile, which on a phone is the
            // line that pushed the list past its panel.
            UnitState me = match.LocalUnit();
            inspectTitleText.text = Ink.Bold(match.Map.X(cell) + "," + match.Map.Y(cell))
                                    + (me != null
                                        ? Ink.Tint(Ink.Mute, "  ·  ")
                                          + Ink.Loud(Ink.Cool, match.Map.Distance(me.Cell, cell).ToString())
                                          + Ink.Tint(Ink.Mute, " away")
                                        : string.Empty);

            bool known = match.Fog == null || match.Fog.IsExplored(cell);
            if (!known)
            {
                inspectTerrainIcon.enabled = false;
                inspectTerrainText.text = Ink.Loud(Ink.Mute, "Unscouted");
                inspectTraitsText.text = Ink.Tint(Ink.Mute, "Not seen yet.") + FieldLines(cell);
                inspectUnitIcon.enabled = false;
                inspectUnitText.text = string.Empty;

                // Left on, the last fighter inspected kept their numbers under ground nobody has seen.
                ShowStatRow(false);
                return;
            }

            inspectTerrainIcon.enabled = terrainIcons != null && terrainIcons.Length > 0;
            if (inspectTerrainIcon.enabled)
                inspectTerrainIcon.sprite = terrainIcons[Mathf.Clamp((int)terrain, 0, terrainIcons.Length - 1)];

            inspectTerrainText.text = Ink.Bold(TerrainLibrary.Name(terrain));

            builder.Length = 0;
            builder.Append(TerrainLibrary.Traits(terrain, "  "));

            // Only the exception is worth a line. Safe ground is almost the whole board almost all
            // of the time, and a row that says "normal" on nearly every tile teaches a player to
            // stop reading the panel.
            if (!match.IsInZone(cell))
            {
                builder.AppendLine();
                builder.Append(Ink.Loud(Ink.Bad, "In the mist"));
            }
            builder.Append(FieldLines(cell));
            inspectTraitsText.text = builder.ToString();

            DescribeOccupant(cell);
        }

        /// <summary>
        /// What lies on a tile besides its terrain, each on a line of its own and starting with a
        /// line break: a relic, and ground left burning.
        ///
        /// The two obey the fog differently, and on purpose. A relic's tile and turn are announced
        /// to the whole room, so it is described even on ground the reader has never seen - a
        /// panel that went quiet about it there would be withholding something the log had just
        /// said. A fire is an effect like any other: described only while the tile is in sight.
        ///
        /// The numbers are the Match object's own and the fire's own, so neither can drift from
        /// what the turn does.
        /// </summary>
        string FieldLines(int cell)
        {
            string lines = string.Empty;

            if (match.Relic != null && match.Relic.Present && match.Relic.Cell == cell)
            {
                int left = match.RelicTurnsLeft;
                lines += "\n" + Ink.Loud(Ink.Relic, left <= 1 ? "Relic - end this turn here"
                             : "Relic - in " + left + " turns")
                         + Ink.Tint(Ink.Mute, "  ·  ") + Ink.Loud(Ink.Good, "+" + match.relicHeal)
                         + Ink.Tint(Ink.Mute, " health, refresh skills CD");
            }

            FireState fire = match.Fog == null || match.Fog.IsVisible(cell) ? match.FireAt(cell) : null;
            if (fire != null)
            {
                bool yours = MatchController.IsFriendly(fire.OwnerActor, match.LocalActorNumber);
                lines += "\n" + Ink.Loud(yours ? Ink.Warn : Ink.Bad, yours ? "Your fire" : "Burning")
                         + "  " + Glossary.Stat(Glossary.Damage, Ink.Bad, fire.Damage.ToString())
                         + Ink.Tint(Ink.Mute, yours ? " to enemies" : string.Empty)
                         + "  " + Glossary.Stat(Glossary.Duration, Ink.Cool, fire.Turns.ToString());
            }

            return lines;
        }

        static string Capitalised(string text)
        {
            return string.IsNullOrEmpty(text) ? text : char.ToUpperInvariant(text[0]) + text.Substring(1);
        }


        void DescribeOccupant(int cell)
        {
            int index = match.UnitAt(cell);

            // Hiding has to hold here as firmly as the fog does. An inspector that says "No one
            // here" for an empty tile and something else for a vanished one has given the game away
            // just as surely as drawing them would have.
            if (index >= 0 && match.IsHiddenFrom(match.Units[index], match.LocalActorNumber)) index = -1;

            bool visible = index >= 0 && (match.Fog == null || match.Fog.IsVisible(cell));

            if (!visible)
            {
                inspectUnitIcon.enabled = false;
                ShowStatRow(false);
                inspectUnitText.text = match.Fog != null && !match.Fog.IsVisible(cell)
                    ? Ink.Tint(Ink.Warn, "Out of sight.")
                    : Ink.Tint(Ink.Mute, "No one here.");
                return;
            }

            UnitState unit = match.Units[index];
            ClassDef def = ClassLibrary.Get(unit.Class);
            bool isYou = unit.ActorNumber == PhotonNetwork.LocalPlayer.ActorNumber;

            inspectUnitIcon.sprite = def.Icon;
            inspectUnitIcon.enabled = def.Icon != null;

            builder.Length = 0;
            builder.AppendLine(Ink.Loud(isYou ? Ink.You : Ink.Cool, unit.Nick)
                               + (isYou ? Ink.Tint(Ink.You, "  (you)") : string.Empty));
            builder.Append(Ink.Tint(Ink.Mute, def.Name));
            inspectUnitText.text = builder.ToString();

            // The numbers come off the row of icons below rather than out of a sentence. Health
            // keeps its colour, because how hurt something is is the one figure here that moves.
            ShowStatRow(true);
            if (inspectStatHp != null)
                inspectStatHp.text = Ink.Loud(HpColour(unit.Hp, def.MaxHp), unit.Hp.ToString())
                                     + Ink.Tint(Ink.Mute, "/" + def.MaxHp);
            if (inspectStatStrength != null)
                inspectStatStrength.text = Ink.Loud(Ink.Warn, def.Strength.ToString());
            if (inspectStatDamage != null)
                inspectStatDamage.text = Ink.Loud(Ink.Bad, def.AttackDamage.ToString());
            if (inspectStatRange != null)
                inspectStatRange.text = Ink.Loud(Ink.Cool, def.AttackRange.ToString());
        }

        /// <summary>
        /// The occupant's stat row, shown only while there is an occupant to describe. One call
        /// rather than eight, because the icons have no text to blank and would otherwise sit there
        /// over an empty tile.
        /// </summary>
        void ShowStatRow(bool shown)
        {
            if (inspectStatRow != null) inspectStatRow.gameObject.SetActive(shown);
        }

        void SetInspectHeader(string caption)
        {
            if (inspectHeaderText != null) inspectHeaderText.text = caption;
        }

        /// <summary>
        /// The key line under the order bar, naming each skill rather than saying "Skill". It reads
        /// in keyboard order - Q W, the skills on E R - and Hold comes last because Space is off
        /// that row.
        /// </summary>
        string OrderKeyHint(ClassDef def)
        {
            builder.Length = 0;
            builder.Append(Ink.Tint(Ink.Mute, "Choose an action:  "));
            builder.Append(Key("Q") + Ink.Tint(Ink.Mute, " Move   "));
            builder.Append(Key("W") + Ink.Tint(Ink.Mute, " Attack   "));

            for (int slot = 0; slot < def.SkillCount; slot++)
                builder.Append(Key(SkillKeyLabel(slot))
                               + Ink.Tint(Ink.Mute, " " + def.SkillAt(slot).Name + "   "));

            builder.Append(Key("Space") + Ink.Tint(Ink.Mute, " Hold"));

            return builder.ToString();
        }

        /// <summary>
        /// What an order is called on screen. The enum's own names leaked through here: the hint
        /// said "Wait" for the button captioned Hold, and "SkillTwo" for Swift Step.
        /// </summary>
        static string OrderName(ClassDef def, OrderType type)
        {
            switch (type)
            {
                case OrderType.Wait: return "Hold";
                case OrderType.Move: return "Move";
                case OrderType.Attack: return "Attack";
            }

            SkillDef skill = def.SkillAt(ClassLibrary.SkillSlot(type));
            return skill != null ? skill.Name : "Skill";
        }

        /// <summary>Dimmed while on cooldown, so an unavailable skill reads as one at a glance.</summary>
        static Color ArtTint(bool ready)
        {
            return ready ? Color.white : new Color(0.45f, 0.45f, 0.50f, 0.8f);
        }

        /// <summary>
        /// Whether the skill in a slot can be cast, beside its name in the inspector: "ready", or
        /// "On CD: 2 [hourglass]" - that it is cooling, and the turns that has left to run.
        ///
        /// The hourglass and not the clock, on purpose. The clock on the line below is the
        /// skill's cooldown, the figure that never changes; this is a wait already under way,
        /// counted down like a fire's turns left, and the two side by side under one picture
        /// would be two different numbers both labelled "cooldown". It read "ready in 2", which
        /// named the state it was not in.
        /// </summary>
        static string ReadyLabel(UnitState unit, int slot)
        {
            int left = unit.Cooldowns[slot];
            if (left <= 0) return Status(Ink.Loud(Ink.Good, "ready"));

            return Status(Ink.Tint(Ink.Warn, "On CD: ") + Ink.Loud(Ink.Warn, left.ToString())
                          + "<space=0.2em>" + Ink.Tint(Ink.Warn, Glossary.Icon(Glossary.Duration)));
        }

        /// <summary>
        /// The word beside a skill's or a passive's name in the inspector, set smaller than the
        /// name and kept in one piece.
        ///
        /// Smaller because it has to fit: the name's line is 218 units and at the name's own
        /// size "Scouting Bird   ready in 3" was already a line and a word, with the figure
        /// wrapped down onto the row of icons underneath - true of the three longest skill
        /// names, and nobody had cast them and then looked. In one piece so that a name too
        /// long even for this takes the whole label to the next line and not its last word.
        /// </summary>
        static string Status(string label)
        {
            return "<size=70%><nobr>" + label + "</nobr></size>";
        }

        /// <summary>The space between a name and its <see cref="Status"/>. Two, not three: the line has none to spare.</summary>
        const string StatusGap = "  ";

        /// <summary>
        /// The unit panel's skill row: art only, with the turns left painted over anything still
        /// cooling. It used to be one picture and a stack of "ready in 2" lines, which spent the
        /// panel's whole width restating what a number on the icon says.
        /// </summary>
        /// <summary>
        /// The skill tiles: art, the key that casts it, and the turns left over the middle of it.
        ///
        /// The tile carries the whole skill now that the order bar does not. The cooldown sits in
        /// the centre rather than in a corner chip because it is the one thing about a recharging
        /// skill you need to read, and a corner is where you put something you are allowed to miss.
        /// </summary>
        void ShowSkillTiles(ClassDef def, UnitState me, bool resolving)
        {
            if (skillTiles == null) return;

            for (int slot = 0; slot < skillTiles.Length; slot++)
            {
                SkillTile tile = skillTiles[slot];
                if (tile == null || tile.root == null) continue;

                SkillDef skill = def.SkillAt(slot);
                tile.root.SetActive(skill != null);
                if (skill == null) continue;

                bool ready = MatchController.SkillReady(me, slot);

                if (tile.icon != null)
                {
                    tile.icon.enabled = skill.Icon != null;
                    tile.icon.sprite = skill.Icon;
                    tile.icon.color = ArtTint(ready);
                }

                if (tile.button != null) tile.button.interactable = !resolving && ready;
                if (tile.keyLabel != null)
                {
                    tile.keyLabel.text = SkillKeyLabel(slot);

                    // The key's chip is the label's parent. A phone has no E to press.
                    Transform chip = tile.keyLabel.transform.parent;
                    if (chip != null && chip != tile.root.transform) chip.gameObject.SetActive(!TouchFirst);
                }

                if (tile.badge != null) tile.badge.SetActive(!ready);
                if (tile.cooldown != null && !ready)
                    tile.cooldown.text = Ink.Loud(Ink.Warn, me.Cooldowns[slot].ToString());
            }

            // Before the passive, which is placed from where the skill tiles have ended up.
            CentreOrderRow(def.SkillCount + (def.Passive != PassiveKind.None ? 1 : 0));
            ShowPassiveTile(def);
        }

        /// <summary>
        /// Centres the phone's order row on what it is showing: Move, Attack and Hold, and
        /// <paramref name="extra"/> tiles after them - the class's skills and its passive.
        ///
        /// The row was laid out from the bar's left edge with a slot for every tile a class could
        /// have, which is six. No class has six - two skills, or a skill and a passive - so every
        /// row stopped a slot short of the right edge and sat 36 units left of the middle.
        ///
        /// Rebuild Portrait Layout hangs every tile in the row from the middle of the bar, so an
        /// x here is a distance from the centre line and the bar's width never comes into it.
        /// Every skill tile is moved, shown or not: ShowPassiveTile reads the row's pitch off the
        /// first two, and one left behind would have it measure the gap this just opened.
        /// Landscape is left alone - its three buttons are centred in the scene and its tiles
        /// live in the unit panel.
        /// </summary>
        void CentreOrderRow(int extra)
        {
            if (!LayoutVariants.IsPortrait || moveButton == null || attackButton == null || waitButton == null) return;

            var move = (RectTransform)moveButton.transform;
            var attack = (RectTransform)attackButton.transform;
            float pitch = attack.anchoredPosition.x - move.anchoredPosition.x;
            float x = -(2 + extra) * 0.5f * pitch;

            SlideTo(move, x);
            SlideTo(attack, x + pitch);
            SlideTo((RectTransform)waitButton.transform, x + pitch * 2f);

            if (skillTiles == null) return;
            for (int slot = 0; slot < skillTiles.Length; slot++)
                if (skillTiles[slot] != null && skillTiles[slot].root != null)
                    SlideTo((RectTransform)skillTiles[slot].root.transform, x + pitch * (3 + slot));
        }

        static void SlideTo(RectTransform rect, float x)
        {
            rect.anchoredPosition = new Vector2(x, rect.anchoredPosition.y);
        }

        /// <summary>
        /// The passive after the last skill the class actually has, so a one-skill class shows two
        /// tiles side by side rather than a skill, a gap where the second would be, and the passive.
        ///
        /// Placed from the skill tiles' own positions, so the row keeps whatever pitch Rebuild Unit
        /// Panel gave it. Never interactable: there is nothing to cast, and a tile that lit up under
        /// the pointer like its neighbours would promise that there was.
        ///
        /// **Beside the class's name when the row is full.** The landscape panel holds two tiles
        /// beside the stats, and a third hangs 36 units out over its right edge. No class fills
        /// both skill slots and has a passive today; the Knight did for a draft, which is how
        /// this was found and why it has been looked at on screen. The panel cannot simply be
        /// widened: on a 16:10 screen it already stops five units short of the board.
        /// So the passive moves up to the right-hand end of the name row, which is empty, and
        /// reads there as what it is - a thing the class has, rather than a third thing to cast.
        /// The phone's bar has a sixth slot for it, and is left alone.
        /// </summary>
        void ShowPassiveTile(ClassDef def)
        {
            if (passiveTile == null || passiveTile.root == null) return;

            bool has = def.Passive != PassiveKind.None;
            passiveTile.root.SetActive(has);
            if (!has) return;

            if (passiveTile.icon != null)
            {
                passiveTile.icon.sprite = def.PassiveIcon;
                passiveTile.icon.enabled = def.PassiveIcon != null;
                passiveTile.icon.color = Color.white;
            }

            if (skillTiles == null || skillTiles.Length == 0 || skillTiles[0] == null || skillTiles[0].root == null) return;

            var first = (RectTransform)skillTiles[0].root.transform;
            float pitch = skillTiles.Length > 1 && skillTiles[1] != null && skillTiles[1].root != null
                ? ((RectTransform)skillTiles[1].root.transform).anchoredPosition.x - first.anchoredPosition.x
                : first.sizeDelta.x + 6f;

            // Centred on the skills' row, not hung from its top edge: the skills are framed and a
            // little larger in the unit panel, and the passive beside them is neither. The two
            // share an anchor and a pivot, so half the difference in height, taken the way the
            // pivot grows, is the whole correction - and nothing at all in the bar on a phone,
            // where they are one size.
            var tile = (RectTransform)passiveTile.root.transform;
            float drop = (first.rect.height - tile.rect.height) * (0.5f - first.pivot.y);
            tile.anchoredPosition = first.anchoredPosition + new Vector2(pitch * def.SkillCount, drop);

            var panel = tile.parent as RectTransform;
            if (LayoutVariants.IsPortrait || panel == null) return;

            float edge = panel.rect.width - PassiveInset;
            if (tile.anchoredPosition.x + tile.rect.width > edge)
                tile.anchoredPosition = new Vector2(edge - tile.rect.width, PassiveByName);
        }

        /// <summary>How far in from the panel's right edge the passive sits beside the name, and how far down from its top.</summary>
        const float PassiveInset = 14f;
        const float PassiveByName = -37f;

        void HideSkillTiles()
        {
            if (skillTiles == null) return;

            for (int i = 0; i < skillTiles.Length; i++)
                if (skillTiles[i] != null && skillTiles[i].root != null)
                    skillTiles[i].root.SetActive(false);

            if (passiveTile != null && passiveTile.root != null) passiveTile.root.SetActive(false);

            // Three buttons and nothing after them, so the fallen and the watching see a centred
            // row too rather than the left three of five.
            CentreOrderRow(0);
        }

        /// <summary>
        /// The stat glyphs go with the numbers. Blanking only the numbers left four icons labelling
        /// nothing, and the fallen and spectating lines wrap onto the Strength row, so the sword
        /// was drawn straight across "next round".
        /// </summary>
        void ShowStatIcons(bool shown)
        {
            if (selfHpIcon != null) selfHpIcon.enabled = shown;
            if (selfStrengthIcon != null) selfStrengthIcon.enabled = shown;
            if (selfDamageIcon != null) selfDamageIcon.enabled = shown;
            if (selfSightIcon != null) selfSightIcon.enabled = shown;
        }

        /// <summary>
        /// Whether the pointer is on the passive tile. Hover-only, like the skill tiles' own
        /// descriptions - which makes it a second surface for the touch rework to carry, since a
        /// finger has no hover and there is no key for a thing you never cast.
        /// </summary>
        bool HoveringPassive()
        {
            if (passiveTile == null || passiveTile.root == null || !passiveTile.root.activeSelf) return false;
            if (match.Phase != MatchPhase.Planning) return false;

            var rect = passiveTile.root.transform as RectTransform;
            return rect != null && RectTransformUtility.RectangleContainsScreenPoint(rect, Input.mousePosition, null);
        }

        /// <summary>
        /// Which skill tile the pointer is over, or -1.
        ///
        /// Tested by rectangle rather than through EventSystem callbacks, which is what lets the
        /// same tile be hovered for its description and clicked to cast without the two paths
        /// having to agree about anything. The tiles were plain images until the order bar stopped
        /// carrying skill buttons; now they are the only way a mouse can choose one.
        /// </summary>
        int HoveredSkill()
        {
            if (skillTiles == null || match.Phase != MatchPhase.Planning) return -1;

            UnitState me = match.LocalUnit();
            if (me == null || !me.Alive) return -1;

            for (int slot = 0; slot < skillTiles.Length; slot++)
            {
                SkillTile tile = skillTiles[slot];
                if (tile == null || tile.root == null || !tile.root.activeSelf) continue;

                var rect = tile.root.transform as RectTransform;
                if (rect == null) continue;

                // Screen-space overlay canvas, so the camera argument is null.
                if (RectTransformUtility.RectangleContainsScreenPoint(rect, Input.mousePosition, null))
                    return slot;
            }
            return -1;
        }

        static Sprite IconForClass(UnitClass unitClass)
        {
            return ClassLibrary.Get(unitClass).Icon;
        }

        void SetOrderButtons(bool interactable)
        {
            moveButton.interactable = interactable;
            attackButton.interactable = interactable;
            waitButton.interactable = interactable;

            // The tiles are set by ShowSkillTiles, which also knows about cooldown. Off is
            // unconditional though, or a dead player keeps a live-looking skill.
            if (interactable || skillTiles == null) return;

            for (int i = 0; i < skillTiles.Length; i++)
                if (skillTiles[i] != null && skillTiles[i].button != null)
                    skillTiles[i].button.interactable = false;
        }

        void RefreshResult()
        {
            rematchButton.interactable = PhotonNetwork.InRoom && BotRoster.Combatants(PhotonNetwork.CurrentRoom) >= 2;

            if (match.WinnerActor < 0)
            {
                resultText.text = Ink.Loud(Ink.Mute, "No one is left standing.") + ResultKeys();
                ShowSummary();
                return;
            }

            bool isLocal = PhotonNetwork.InRoom
                           && match.WinnerActor == PhotonNetwork.LocalPlayer.ActorNumber;

            string name = Ink.Loud(Ink.Cool, "Someone");
            for (int i = 0; i < match.Units.Count; i++)
                if (match.Units[i].ActorNumber == match.WinnerActor) name = match.NameOnScreen(match.Units[i]);

            resultText.text = (isLocal
                                  ? Ink.Tint(Ink.Good, "You hold the field.\n") + Ink.Loud(Ink.Good, "Victory.")
                                  : name + Ink.Tint(Ink.Mute, " holds the field."))
                              + ResultKeys();
            ShowSummary();
        }

        /// <summary>
        /// The match summary, in the bottom-left corner rather than under the result.
        ///
        /// It used to sit inside the result text, which put four lines of turn counts directly
        /// beneath "Victory." - the two things on that screen with the least in common competing
        /// for the same centre. One is the answer to the match and wants to land on its own; the
        /// other is a record to be read at leisure, or screenshotted, and belongs out of the way.
        ///
        /// Still on screen rather than only in the log because a WebGL build cannot reach the
        /// clipboard without a user gesture and the sandbox will not let the page hand over a file,
        /// so being legible enough to screenshot is the whole of the design.
        /// </summary>
        void ShowSummary()
        {
            if (matchSummaryText != null) matchSummaryText.text = Ink.Tint(Ink.Mute, match.MatchSummary(true));
            if (matchStatsText != null) matchStatsText.text = Ink.Tint(Ink.Mute, match.YourTallies());
        }

        /// <summary>
        /// The keys under the result, with the gap above them. Nothing on a phone, which has neither
        /// key, nor in portrait, where the line wraps to two across the narrow card and only repeats
        /// what the two buttons under it already say.
        /// </summary>
        static string ResultKeys()
        {
            if (TouchFirst || LayoutVariants.IsPortrait) return string.Empty;

            return "\n\n" + Key("Enter") + Ink.Tint(Ink.Mute, " fight again        ")
                   + Key("Esc") + Ink.Tint(Ink.Mute, " leave");
        }

        /// <summary>"Again  [Enter]" to "Again": the caption up to its bracketed key.</summary>
        static void DropKey(Button button)
        {
            TMP_Text label = CaptionOf(button);
            if (label == null) return;

            int key = label.text.IndexOf('[');
            if (key > 0) label.text = label.text.Substring(0, key).TrimEnd();
        }
    }
}
