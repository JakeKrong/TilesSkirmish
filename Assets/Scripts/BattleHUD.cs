using System.Collections.Generic;
using System.Text;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;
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
        public TMP_Text selfDamageText;
        public TMP_Text selfRangeText;
        public TMP_Text selfSightText;
        public TMP_Text selfSkillText;

        [Header("Tile inspector")]
        [Tooltip("The panel itself. Grown downwards to fit whatever the trait list needs.")]
        public RectTransform inspectPanel;

        [Tooltip("Divider between the terrain block and the occupant block. Follows the trait text.")]
        public RectTransform inspectUnitRule;

        public TMP_Text inspectTitleText;
        public Image inspectTerrainIcon;
        public TMP_Text inspectTerrainText;
        public TMP_Text inspectTraitsText;
        public Image inspectUnitIcon;
        public TMP_Text inspectUnitText;

        [Header("Orders")]
        public TMP_Text logText;
        public TMP_Text orderHintText;
        public Button moveButton;
        public Button attackButton;
        public Button skillButton;

        [Tooltip("Second skill slot. Hidden for a class that only fills the first.")]
        public Button skillTwoButton;

        public Button waitButton;

        [Tooltip("Captions on the two skill buttons. Set per class, since the skill names differ.")]
        public TMP_Text skillButtonLabel;
        public TMP_Text skillTwoButtonLabel;

        [Header("Result")]
        public TMP_Text resultText;
        public Button rematchButton;
        public Button leaveButton;

        [Header("Icons")]
        public Sprite[] terrainIcons;   // indexed by TerrainType

        [Header("Skill art")]
        public Image selfSkillIcon;
        public Image skillButtonIcon;
        public Image skillTwoButtonIcon;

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

            moveButton.onClick.AddListener(delegate { match.SelectOrderType(OrderType.Move); });
            attackButton.onClick.AddListener(delegate { match.SelectOrderType(OrderType.Attack); });
            skillButton.onClick.AddListener(delegate { match.SelectOrderType(OrderType.Skill); });
            waitButton.onClick.AddListener(delegate { match.SelectOrderType(OrderType.Wait); });

            if (skillTwoButton != null)
                skillTwoButton.onClick.AddListener(delegate { match.SelectOrderType(OrderType.SkillTwo); });

            Refresh();
        }

        /// <summary>Same guard as the lobby: a broken scene should complain, not quietly render blanks.</summary>
        void ValidateWiring()
        {
            var missing = new List<string>();
            if (selfSkillIcon == null) missing.Add("selfSkillIcon");
            if (skillButtonIcon == null) missing.Add("skillButtonIcon");
            if (skillTwoButton == null) missing.Add("skillTwoButton");
            if (skillTwoButtonIcon == null) missing.Add("skillTwoButtonIcon");
            if (skillButtonLabel == null) missing.Add("skillButtonLabel");
            if (skillTwoButtonLabel == null) missing.Add("skillTwoButtonLabel");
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
                turnText.text = TurnLabel() + Ink.Tint(Ink.Warn, "resolving");
                UpdateInspector();
                return;
            }

            if (match.Phase != MatchPhase.Planning) return;

            float fraction = match.planningSeconds <= 0f ? 0f : match.TimeLeft / match.planningSeconds;
            timerFill.fillAmount = Mathf.Clamp01(fraction);

            // The last couple of seconds go red: the turn resolves whether or not an order is in.
            turnText.text = TurnLabel() + Ink.Loud(match.TimeLeft <= 2f ? Ink.Bad : Ink.Cool,
                                              match.TimeLeft.ToString("0.0") + "s");
            UpdateInspector();
        }

        /// <summary>A keycap, so the bracketed keys stop reading as part of the sentence.</summary>
        static string Key(string key) { return Ink.Loud(Ink.Keys, "[" + key + "]"); }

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
            builder.AppendLine(Ink.Tint(Ink.Mute, "In the hall (")
                               + Ink.Loud(Ink.Cool, PhotonNetwork.CurrentRoom.PlayerCount.ToString())
                               + Ink.Tint(Ink.Mute, "):"));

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
            rosterText.text = builder.ToString();

            bool enough = PhotonNetwork.CurrentRoom.PlayerCount >= 2;
            startButton.interactable = enough;
            startHintText.text = enough
                ? Ink.Tint(Ink.Mute, "Anyone may call the muster.        ") + Key("Enter")
                  + Ink.Tint(Ink.Mute, " begin        ") + Key("Esc") + Ink.Tint(Ink.Mute, " leave")
                : Ink.Tint(Ink.Warn, "At least two combatants are needed.")
                  + Ink.Tint(Ink.Mute, "        ") + Key("Esc") + Ink.Tint(Ink.Mute, " leave");
        }

        void RefreshBattle()
        {
            UnitState me = match.LocalUnit();
            bool resolving = match.Phase == MatchPhase.Resolving;

            if (me == null || !me.Alive)
            {
                selfClassIcon.enabled = me != null;
                if (me != null) selfClassIcon.sprite = IconForClass(me.Class);

                selfNameText.text = me == null
                    ? Ink.Tint(Ink.Mute, "Spectating")
                    : Ink.Loud(Ink.Bad, "Fallen");
                selfHpText.text = Ink.Tint(Ink.Mute,
                    me == null ? "Joined after the muster" : "You fight again next round");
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
                selfNameText.text = Ink.Bold(def.Name);

                selfHpText.text = Ink.Loud(HpColour(me.Hp, def.MaxHp), me.Hp.ToString())
                                  + Ink.Tint(Ink.Mute, " / " + def.MaxHp);
                selfDamageText.text = Ink.Loud(Ink.Bad, def.AttackDamage.ToString());
                selfRangeText.text = Ink.Loud(Ink.Cool, def.AttackRange.ToString())
                                     + Ink.Tint(Ink.Mute, "   (move ")
                                     + Ink.Loud(Ink.Cool, def.MoveRange.ToString())
                                     + Ink.Tint(Ink.Mute, ")");
                selfSightText.text = Ink.Loud(Ink.Cool, def.Vision.ToString());

                // The unit panel lists every slot the class fills, one line each. The order bar
                // below carries the same readiness on the buttons themselves.
                builder.Length = 0;
                for (int slot = 0; slot < def.SkillCount; slot++)
                {
                    SkillDef skill = def.SkillAt(slot);
                    if (slot > 0) builder.Append("\n");
                    builder.Append(Ink.Bold(skill.Name) + "  " + ReadyLabel(me, slot));
                }
                selfSkillText.text = builder.ToString();

                ShowSkillArt(def, me);
                SetOrderButtons(!resolving);
                ConfigureSkillButtons(def, me, resolving);

                if (resolving)
                    orderHintText.text = Ink.Tint(Ink.Warn, "The turn plays out...");
                else if (match.OrderLocked)
                    orderHintText.text = Ink.Tint(Ink.Mute, "Order set: ")
                                         + Ink.Loud(Ink.Good, match.PendingType.ToString())
                                         + Ink.Tint(Ink.Mute, ".  Waiting for the turn - pick again to change it.");
                else if (match.HighlightCells.Count > 0)
                    orderHintText.text = Ink.Tint(Ink.Mute, "Aiming ")
                                         + Ink.Loud(Ink.Warn, match.PendingType.ToString())
                                         + Ink.Tint(Ink.Mute, " - click a tile, or ") + Key("arrows")
                                         + Ink.Tint(Ink.Mute, " to aim and ") + Key("Enter")
                                         + Ink.Tint(Ink.Mute, " to commit, ") + Key("Esc")
                                         + Ink.Tint(Ink.Mute, " to back out.");
                else
                    orderHintText.text = OrderKeyHint(def);
            }

            // Amber once the field is down to the last few: the endgame is worth noticing.
            int alive = match.AliveCount();
            aliveText.text = Ink.Loud(alive <= 2 ? Ink.Warn : Ink.Good, alive.ToString())
                             + Ink.Tint(Ink.Mute, " / " + match.Units.Count);
            zoneText.text = Ink.Tint(Ink.Mute, "safe radius ")
                            + Ink.Loud(Ink.Warn, match.ZoneRadius.ToString());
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
                inspectTerrainText.text = Ink.Tint(Ink.Mute, "Hover a tile");
                inspectTraitsText.text = string.Empty;
                inspectUnitIcon.enabled = false;
                inspectUnitText.text = string.Empty;
                return;
            }

            TerrainType terrain = match.Map.At(cell);
            inspectTitleText.text = Ink.Tint(Ink.Mute, "Tile ")
                                    + Ink.Bold(match.Map.X(cell) + "," + match.Map.Y(cell));

            bool known = match.Fog == null || match.Fog.IsExplored(cell);
            if (!known)
            {
                inspectTerrainIcon.enabled = false;
                inspectTerrainText.text = Ink.Loud(Ink.Mute, "Unscouted");
                inspectTraitsText.text = Ink.Tint(Ink.Mute, "You have not seen this ground.");
                inspectUnitIcon.enabled = false;
                inspectUnitText.text = string.Empty;
                return;
            }

            inspectTerrainIcon.enabled = terrainIcons != null && terrainIcons.Length > 0;
            if (inspectTerrainIcon.enabled)
                inspectTerrainIcon.sprite = terrainIcons[Mathf.Clamp((int)terrain, 0, terrainIcons.Length - 1)];

            inspectTerrainText.text = Ink.Bold(TerrainLibrary.Name(terrain));

            builder.Length = 0;
            AppendTraits(terrain);
            builder.AppendLine();
            builder.Append(match.IsInZone(cell)
                ? Ink.Loud(Ink.Good, "Safe ground")
                : Ink.Loud(Ink.Bad, "In the mists - takes damage"));

            UnitState me = match.LocalUnit();
            if (me != null)
            {
                builder.AppendLine();
                builder.Append(Ink.Loud(Ink.Cool, match.Map.Distance(me.Cell, cell).ToString())
                               + Ink.Tint(Ink.Mute, " tiles away"));
            }
            inspectTraitsText.text = builder.ToString();

            DescribeOccupant(cell);
        }

        /// <summary>
        /// The tile's rules, in the colours the rest of the HUD uses: green helps you, red is against
        /// you, grey is the absence of either.
        ///
        /// Built from the same predicates the simulation reads - <see cref="TerrainLibrary"/>'s
        /// <c>BlocksVision</c>, <c>CoverPercent</c> and <c>IsPassable</c> - rather than from a
        /// hand-written sentence per terrain type, so a line here cannot drift from the rule it
        /// describes. Which lines appear is unchanged: a sight line only where sight is remarkable,
        /// and no cover line on ground you cannot stand on.
        /// </summary>
        void AppendTraits(TerrainType terrain)
        {
            bool passable = TerrainLibrary.IsPassable(terrain);

            if (TerrainLibrary.BlocksVision(terrain))
                builder.AppendLine(Ink.Loud(Ink.Bad, "Blocks line of sight"));
            else if (!passable)
                // Water is the one tile you can see across but not walk into, and that distinction is
                // the whole reason to inspect it.
                builder.AppendLine(Ink.Tint(Ink.Mute, "You can see over it"));

            if (passable)
            {
                int cover = TerrainLibrary.CoverPercent(terrain);
                builder.AppendLine(cover > 0
                    ? Ink.Loud(Ink.Good, cover + "% cover")
                    : Ink.Tint(Ink.Mute, "No cover"));
            }

            builder.Append(passable
                ? Ink.Loud(Ink.Good, "Passable")
                : Ink.Loud(Ink.Bad, "Impassable"));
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
                inspectUnitText.text = match.Fog != null && !match.Fog.IsVisible(cell)
                    ? Ink.Tint(Ink.Warn, "Out of sight - anything could be here.")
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
            builder.AppendLine(Ink.Tint(Ink.Mute, def.Name + "   ")
                               + Ink.Loud(HpColour(unit.Hp, def.MaxHp), unit.Hp + " / " + def.MaxHp)
                               + Ink.Tint(Ink.Mute, " HP"));
            builder.Append(Ink.Tint(Ink.Mute, "hits for ")
                           + Ink.Loud(Ink.Bad, def.AttackDamage.ToString())
                           + Ink.Tint(Ink.Mute, " at range ")
                           + Ink.Loud(Ink.Cool, def.AttackRange.ToString()));
            inspectUnitText.text = builder.ToString();
        }

        /// <summary>
        /// The key line under the order bar, naming each skill rather than saying "Skill". Hold is
        /// always [5] whether or not the class fills its second slot, so the one order that never
        /// goes away never moves.
        /// </summary>
        string OrderKeyHint(ClassDef def)
        {
            builder.Length = 0;
            builder.Append(Ink.Tint(Ink.Mute, "Choose an action:  "));
            builder.Append(Key("1") + Ink.Tint(Ink.Mute, " Move   "));
            builder.Append(Key("2") + Ink.Tint(Ink.Mute, " Attack   "));

            for (int slot = 0; slot < def.SkillCount; slot++)
                builder.Append(Key((slot + 3).ToString())
                               + Ink.Tint(Ink.Mute, " " + def.SkillAt(slot).Name + "   "));

            builder.Append(Key("5") + Ink.Tint(Ink.Mute, " Hold"));
            return builder.ToString();
        }

        /// <summary>Dimmed while on cooldown, so an unavailable skill reads as one at a glance.</summary>
        static Color ArtTint(bool ready)
        {
            return ready ? Color.white : new Color(0.45f, 0.45f, 0.50f, 0.8f);
        }

        static string ReadyLabel(UnitState unit, int slot)
        {
            int left = unit.Cooldowns[slot];
            return left > 0 ? Ink.Tint(Ink.Warn, "ready in " + left) : Ink.Loud(Ink.Good, "ready");
        }

        /// <summary>Skill art is per class, so it is assigned at runtime rather than baked into the scene.</summary>
        void ShowSkillArt(ClassDef def, UnitState me)
        {
            if (selfSkillIcon == null) return;

            SkillDef signature = def.SkillAt(0);
            Sprite art = signature != null ? signature.Icon : null;

            selfSkillIcon.enabled = art != null;
            selfSkillIcon.sprite = art;
            selfSkillIcon.color = ArtTint(MatchController.SkillReady(me, 0));
        }

        /// <summary>
        /// One button per filled skill slot. A class with a single skill hides the second button
        /// rather than showing a dead one, and Hold keeps its own key either way.
        /// </summary>
        void ConfigureSkillButtons(ClassDef def, UnitState me, bool resolving)
        {
            for (int slot = 0; slot < ClassLibrary.MaxSkills; slot++)
            {
                Button button = slot == 0 ? skillButton : skillTwoButton;
                Image icon = slot == 0 ? skillButtonIcon : skillTwoButtonIcon;
                TMP_Text label = slot == 0 ? skillButtonLabel : skillTwoButtonLabel;
                if (button == null) continue;

                SkillDef skill = def.SkillAt(slot);
                button.gameObject.SetActive(skill != null);
                if (skill == null) continue;

                bool ready = MatchController.SkillReady(me, slot);
                button.interactable = !resolving && ready;

                if (label != null)
                    label.text = skill.Name + Ink.Tint(Ink.Keys, "  [" + (slot + 3) + "]")
                                 + (ready ? string.Empty : Ink.Tint(Ink.Warn, "  " + me.Cooldowns[slot]));

                if (icon != null)
                {
                    icon.enabled = skill.Icon != null;
                    icon.sprite = skill.Icon;
                    icon.color = ArtTint(ready);
                }
            }
        }

        void HideSkillArt()
        {
            if (selfSkillIcon != null) selfSkillIcon.enabled = false;
            if (skillButtonIcon != null) skillButtonIcon.enabled = false;
            if (skillTwoButtonIcon != null) skillTwoButtonIcon.enabled = false;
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

            // The skill buttons are set by ConfigureSkillButtons, which also knows about cooldown.
            // Off is unconditional though, or a dead player keeps a live-looking skill button.
            if (!interactable)
            {
                skillButton.interactable = false;
                if (skillTwoButton != null) skillTwoButton.interactable = false;
            }
        }

        void RefreshResult()
        {
            rematchButton.interactable = PhotonNetwork.InRoom && PhotonNetwork.CurrentRoom.PlayerCount >= 2;

            if (match.WinnerActor < 0)
            {
                resultText.text = Ink.Loud(Ink.Mute, "No one is left standing.") + "\n\n" + ResultKeys();
                return;
            }

            bool isLocal = PhotonNetwork.InRoom
                           && match.WinnerActor == PhotonNetwork.LocalPlayer.ActorNumber;

            string name = "Someone";
            for (int i = 0; i < match.Units.Count; i++)
                if (match.Units[i].ActorNumber == match.WinnerActor) name = match.Units[i].Nick;

            resultText.text = (isLocal
                                  ? Ink.Tint(Ink.Good, "You hold the field.\n") + Ink.Loud(Ink.Good, "Victory.")
                                  : Ink.Loud(Ink.Cool, name) + Ink.Tint(Ink.Mute, " holds the field."))
                              + "\n\n" + ResultKeys();
        }

        static string ResultKeys()
        {
            return Key("Enter") + Ink.Tint(Ink.Mute, " fight again        ")
                   + Key("Esc") + Ink.Tint(Ink.Mute, " leave");
        }
    }
}
