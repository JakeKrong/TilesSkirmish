using System.Collections.Generic;
using System.Text;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;
using UnityEngine.UI;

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
        public Text rosterText;
        public Button startButton;
        public Button leaveHallButton;
        public Text startHintText;

        [Header("Top bar")]
        public Text tickText;
        public Image timerFill;
        public Text aliveText;
        public Text zoneText;
        public Button forfeitButton;

        [Header("Your unit")]
        public Image selfClassIcon;
        public Text selfNameText;
        public Text selfHpText;
        public Text selfDamageText;
        public Text selfRangeText;
        public Text selfSightText;
        public Text selfSkillText;

        [Header("Tile inspector")]
        [Tooltip("The panel itself. Grown downwards to fit whatever the trait list needs.")]
        public RectTransform inspectPanel;

        [Tooltip("Divider between the terrain block and the occupant block. Follows the trait text.")]
        public RectTransform inspectUnitRule;

        public Text inspectTitleText;
        public Image inspectTerrainIcon;
        public Text inspectTerrainText;
        public Text inspectTraitsText;
        public Image inspectUnitIcon;
        public Text inspectUnitText;

        [Header("Orders")]
        public Text logText;
        public Text orderHintText;
        public Button moveButton;
        public Button attackButton;
        public Button skillButton;
        public Button waitButton;

        [Header("Result")]
        public Text resultText;
        public Button rematchButton;
        public Button leaveButton;

        [Header("Icons")]
        public Sprite[] terrainIcons;   // indexed by TerrainType

        [Header("Skill art")]
        public Image selfSkillIcon;
        public Image skillButtonIcon;

        readonly StringBuilder builder = new StringBuilder();
        int lastInspected = -2;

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

            moveButton.onClick.AddListener(delegate { match.SelectOrderType(OrderType.Move); });
            attackButton.onClick.AddListener(delegate { match.SelectOrderType(OrderType.Attack); });
            skillButton.onClick.AddListener(delegate { match.SelectOrderType(OrderType.Skill); });
            waitButton.onClick.AddListener(delegate { match.SelectOrderType(OrderType.Wait); });

            Refresh();
        }

        /// <summary>Same guard as the lobby: a broken scene should complain, not quietly render blanks.</summary>
        void ValidateWiring()
        {
            var missing = new List<string>();
            if (selfSkillIcon == null) missing.Add("selfSkillIcon");
            if (skillButtonIcon == null) missing.Add("skillButtonIcon");
            if (inspectTerrainIcon == null) missing.Add("inspectTerrainIcon");
            if (inspectUnitIcon == null) missing.Add("inspectUnitIcon");
            if (leaveHallButton == null) missing.Add("leaveHallButton");
            if (forfeitButton == null) missing.Add("forfeitButton");
            if (terrainIcons == null || terrainIcons.Length == 0) missing.Add("terrainIcons");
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

        void Update()
        {
            HandleMenuKeys();

            if (match.Phase == MatchPhase.Resolving)
            {
                timerFill.fillAmount = 1f;
                tickText.text = "Tick " + match.TickNumber + "  -  resolving";
                UpdateInspector();
                return;
            }

            if (match.Phase != MatchPhase.Planning) return;

            float fraction = match.planningSeconds <= 0f ? 0f : match.TimeLeft / match.planningSeconds;
            timerFill.fillAmount = Mathf.Clamp01(fraction);
            tickText.text = "Tick " + match.TickNumber + "  -  " + match.TimeLeft.ToString("0.0") + "s";
            UpdateInspector();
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
            builder.AppendLine("In the hall (" + PhotonNetwork.CurrentRoom.PlayerCount + "):");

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

                builder.AppendLine("  " + nick + "  -  " + ClassLibrary.Get((UnitClass)classId).Name
                                   + (players[i].IsMasterClient ? "  (host)" : string.Empty));
            }
            rosterText.text = builder.ToString();

            bool enough = PhotonNetwork.CurrentRoom.PlayerCount >= 2;
            startButton.interactable = enough;
            startHintText.text = enough
                ? "Anyone may call the muster.        [Enter] begin        [Esc] leave"
                : "At least two combatants are needed.        [Esc] leave";
        }

        void RefreshBattle()
        {
            UnitState me = match.LocalUnit();
            bool resolving = match.Phase == MatchPhase.Resolving;

            if (me == null || !me.Alive)
            {
                selfClassIcon.enabled = me != null;
                if (me != null) selfClassIcon.sprite = IconForClass(me.Class);

                selfNameText.text = me == null ? "Spectating" : "Fallen";
                selfHpText.text = me == null ? "Joined after the muster" : "You fight again next round";
                selfDamageText.text = string.Empty;
                selfRangeText.text = string.Empty;
                selfSightText.text = string.Empty;
                selfSkillText.text = string.Empty;
                HideSkillArt();

                SetOrderButtons(false);
                orderHintText.text = string.Empty;
            }
            else
            {
                ClassDef def = ClassLibrary.Get(me.Class);

                selfClassIcon.enabled = true;
                selfClassIcon.sprite = IconForClass(me.Class);
                selfNameText.text = def.Name;

                selfHpText.text = me.Hp + " / " + def.MaxHp;
                selfDamageText.text = def.AttackDamage.ToString();
                selfRangeText.text = def.AttackRange.ToString() + "   (move " + def.MoveRange + ")";
                selfSightText.text = def.Vision.ToString();
                selfSkillText.text = def.SkillName + (me.Cooldown > 0 ? "\nready in " + me.Cooldown : "\nready");
                ShowSkillArt(me.Class, me.Cooldown <= 0);

                SetOrderButtons(!resolving);
                if (!resolving) skillButton.interactable = me.Cooldown <= 0;

                if (resolving)
                    orderHintText.text = "The tick plays out...";
                else if (match.OrderLocked)
                    orderHintText.text = "Order set: " + match.PendingType
                                         + ".  Waiting for the tick - pick again to change it.";
                else if (match.HighlightCells.Count > 0)
                    orderHintText.text = "Aiming " + match.PendingType
                                         + " - click a tile, or [arrows] to aim and [Enter] to commit, [Esc] to back out.";
                else
                    orderHintText.text = "Choose an action:  [1] Move   [2] Attack   [3] Skill   [4] Hold";
            }

            aliveText.text = match.AliveCount() + " / " + match.Units.Count;
            zoneText.text = "safe radius " + match.ZoneRadius;
            logText.text = match.Log;
        }

        /// <summary>Rebuilt only when the inspected tile changes, so hovering costs nothing per frame.</summary>
        void UpdateInspector()
        {
            int cell = match.InspectCell;
            if (cell == lastInspected) return;
            lastInspected = cell;

            RebuildInspector(cell);
            LayOutInspector();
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

                // An occupant is three lines, but a long nickname can wrap it to four.
                float unitHeight = Mathf.Max(inspectUnitText.preferredHeight,
                    inspectUnitIcon != null && inspectUnitIcon.enabled
                        ? inspectUnitIcon.rectTransform.rect.height : 0f);
                contentBottom = blockTop - unitHeight;
            }

            if (inspectPanel == null) return;

            // Pivot is centred, so the panel has to be moved by half of whatever it grows by for
            // its top edge to stay where it is.
            float top = inspectPanel.anchoredPosition.y + inspectPanel.sizeDelta.y * 0.5f;
            float height = Mathf.Max(120f, -contentBottom + bottomPad);

            inspectPanel.sizeDelta = new Vector2(inspectPanel.sizeDelta.x, height);
            inspectPanel.anchoredPosition =
                new Vector2(inspectPanel.anchoredPosition.x, top - height * 0.5f);
        }

        void RebuildInspector(int cell)
        {
            if (cell < 0 || match.Map == null)
            {
                inspectTitleText.text = "Tile";
                inspectTerrainIcon.enabled = false;
                inspectTerrainText.text = "Hover a tile";
                inspectTraitsText.text = string.Empty;
                inspectUnitIcon.enabled = false;
                inspectUnitText.text = string.Empty;
                return;
            }

            TerrainType terrain = match.Map.At(cell);
            inspectTitleText.text = "Tile " + match.Map.X(cell) + "," + match.Map.Y(cell);

            bool known = match.Fog == null || match.Fog.IsExplored(cell);
            if (!known)
            {
                inspectTerrainIcon.enabled = false;
                inspectTerrainText.text = "Unscouted";
                inspectTraitsText.text = "You have not seen this ground.";
                inspectUnitIcon.enabled = false;
                inspectUnitText.text = string.Empty;
                return;
            }

            inspectTerrainIcon.enabled = terrainIcons != null && terrainIcons.Length > 0;
            if (inspectTerrainIcon.enabled)
                inspectTerrainIcon.sprite = terrainIcons[Mathf.Clamp((int)terrain, 0, terrainIcons.Length - 1)];

            inspectTerrainText.text = TerrainLibrary.Name(terrain);

            builder.Length = 0;
            builder.Append(TerrainLibrary.Traits(terrain));
            builder.AppendLine();
            builder.Append(match.IsInZone(cell) ? "Safe ground" : "In the mists - takes damage");

            UnitState me = match.LocalUnit();
            if (me != null)
            {
                builder.AppendLine();
                builder.Append(match.Map.Distance(me.Cell, cell) + " tiles away");
            }
            inspectTraitsText.text = builder.ToString();

            DescribeOccupant(cell);
        }

        void DescribeOccupant(int cell)
        {
            int index = match.UnitAt(cell);
            bool visible = index >= 0 && (match.Fog == null || match.Fog.IsVisible(cell));

            if (!visible)
            {
                inspectUnitIcon.enabled = false;
                inspectUnitText.text = match.Fog != null && !match.Fog.IsVisible(cell)
                    ? "Out of sight - anything could be here."
                    : "No one here.";
                return;
            }

            UnitState unit = match.Units[index];
            ClassDef def = ClassLibrary.Get(unit.Class);
            bool isYou = unit.ActorNumber == PhotonNetwork.LocalPlayer.ActorNumber;

            inspectUnitIcon.sprite = def.Icon;
            inspectUnitIcon.enabled = def.Icon != null;

            builder.Length = 0;
            builder.AppendLine(isYou ? unit.Nick + "  (you)" : unit.Nick);
            builder.AppendLine(def.Name + "   " + unit.Hp + " / " + def.MaxHp + " HP");
            builder.Append("hits for " + def.AttackDamage + " at range " + def.AttackRange);
            inspectUnitText.text = builder.ToString();
        }

        /// <summary>Skill art is per class, so it is assigned at runtime rather than baked into the scene.</summary>
        void ShowSkillArt(UnitClass unitClass, bool ready)
        {
            Sprite art = ClassLibrary.Get(unitClass).SkillIcon;
            // Dimmed while on cooldown, so the button reads as unavailable at a glance.
            Color tint = ready ? Color.white : new Color(0.45f, 0.45f, 0.50f, 0.8f);

            if (selfSkillIcon != null)
            {
                selfSkillIcon.enabled = art != null;
                selfSkillIcon.sprite = art;
                selfSkillIcon.color = tint;
            }
            if (skillButtonIcon != null)
            {
                skillButtonIcon.enabled = art != null;
                skillButtonIcon.sprite = art;
                skillButtonIcon.color = tint;
            }
        }

        void HideSkillArt()
        {
            if (selfSkillIcon != null) selfSkillIcon.enabled = false;
            if (skillButtonIcon != null) skillButtonIcon.enabled = false;
        }

        static Sprite IconForClass(UnitClass unitClass)
        {
            return ClassLibrary.Get(unitClass).Icon;
        }

        void SetOrderButtons(bool interactable)
        {
            moveButton.interactable = interactable;
            attackButton.interactable = interactable;
            skillButton.interactable = interactable;
            waitButton.interactable = interactable;
        }

        void RefreshResult()
        {
            rematchButton.interactable = PhotonNetwork.InRoom && PhotonNetwork.CurrentRoom.PlayerCount >= 2;

            if (match.WinnerActor < 0)
            {
                resultText.text = "No one is left standing.\n\n[Enter] fight again        [Esc] leave";
                return;
            }

            bool isLocal = PhotonNetwork.InRoom
                           && match.WinnerActor == PhotonNetwork.LocalPlayer.ActorNumber;

            string name = "Someone";
            for (int i = 0; i < match.Units.Count; i++)
                if (match.Units[i].ActorNumber == match.WinnerActor) name = match.Units[i].Nick;

            resultText.text = (isLocal
                                  ? "You hold the field.\nVictory."
                                  : name + " holds the field.")
                              + "\n\n[Enter] fight again        [Esc] leave";
        }
    }
}
