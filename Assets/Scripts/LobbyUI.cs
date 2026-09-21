using System.Collections.Generic;
using System.Text;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using TMPro;
using Hashtable = ExitGames.Client.Photon.Hashtable;

namespace TilesSkirmish
{
    /// <summary>
    /// Class picker, then into a hall: the fullest open public one, or a private room by code.
    /// </summary>
    public class LobbyUI : MonoBehaviourPunCallbacks
    {
        /// <summary>What the player asked for, held across the connect that may have to come first.</summary>
        enum Intent { None, Public, CreatePrivate, JoinCode }

        [Header("Matchmaking")]

        /// <summary>
        /// The string Photon partitions matchmaking by, taken from Player Settings' version rather
        /// than typed here.
        ///
        /// It used to be an inspector field defaulting to "1", and in a year it was never once
        /// changed - which is exactly the failure it was meant to prevent. Class stats live in
        /// Class_*.asset and every client reads its own copy, so a player whose browser tab was open
        /// before a redeploy (or whose cache served the old build) authenticated under the same "1",
        /// landed in the same room as the new build, and resolved the turn against different
        /// numbers. That reads as a netcode desync and is not one.
        ///
        /// Deriving it means there is one number to bump, it is the number you already bump to make
        /// a build, and it is visible in Player Settings rather than buried on a scene object.
        /// </summary>
        public static string GameVersion { get { return Application.version; } }

        [Tooltip("Region every client is pinned to (eu, us, usw, asia, jp, au, sa, in, ru, cae). " +
                 "Leave blank to pick the lowest-ping region, which puts players in different " +
                 "parts of the world into different clusters - and therefore different rooms.")]
        public string fixedRegion = "asia";

        public Button[] classButtons;
        public TMP_Text[] classLabels;

        /// <summary>
        /// The portrait slot inside each class button. Which Image is a scene concern, so it stays
        /// wired here; which sprite goes in it comes from the class asset, like the label does.
        /// </summary>
        public Image[] classIcons;
        public Button joinButton;
        public TMP_Text statusText;

        [Tooltip("Room code entry. Empty, the button beside it creates a private room; filled, it joins that code.")]
        public TMP_InputField codeInput;
        public Button roomButton;
        public TMP_Text roomButtonLabel;

        [Tooltip("Room button while the code field is empty. Deliberately not the public hall's green.")]
        public Color createRoomColor = new Color(0.169f, 0.310f, 0.400f);

        [Tooltip("Room button once a code is typed - the colour change is the signal that its job changed.")]
        public Color joinRoomColor = new Color(0.439f, 0.349f, 0.165f);

        /// <summary>
        /// Name the player goes by in the hall. Left blank, they get the old auto-generated
        /// "Rogue 421" so the field is never a gate on getting into a match.
        /// </summary>
        public TMP_InputField nameInput;
        public TMP_Text namePlaceholder;

        /// <summary>Closes the game. Hidden on WebGL, where a page cannot shut its own tab.</summary>
        public Button quitButton;

        [Header("How to play")]
        public Button helpButton;
        public Button helpCloseButton;

        /// <summary>The whole overlay, scrim included. Switched off until asked for.</summary>
        public GameObject helpPanel;

        /// <summary>The two text columns. Filled at runtime - see <see cref="FillHelp"/>.</summary>
        public TMP_Text helpLeftText;
        public TMP_Text helpRightText;

        /// <summary>Character description. Belongs to the class, not to its skill, so it sits outside the skill card.</summary>
        public TMP_Text blurbText;

        /// <summary>Three values sitting beside the health / damage / sight icons, in that order.</summary>
        public TMP_Text[] statValues;

        [Tooltip("Areas that raise the stat explanation, one per stat, in the same order.")]
        public RectTransform[] statHitboxes;

        [Tooltip("The explanation popup itself, switched off until a stat is hovered.")]
        public GameObject statTip;
        public TMP_Text statTipText;

        /// <summary>Name of the class, at the head of the character sheet.</summary>
        public TMP_Text sheetTitleText;

        /// <summary>
        /// The ability list. Four rows are built into the sheet; a class with fewer simply hides the
        /// rest, so two abilities read as two rather than as two and a pair of gaps.
        /// </summary>
        public AbilityRow[] abilityRows;

        [Tooltip("Stands in for the basic attack, which has no art of its own.")]
        public Sprite attackIcon;

        [Tooltip("Stands in for an authored ability that was left without an icon.")]
        public Sprite passiveIcon;

        /// <summary>One row of the ability list. Wired in the scene; filled from the class asset.</summary>
        [System.Serializable]
        public class AbilityRow
        {
            public GameObject root;
            public Image icon;
            public TMP_Text nameText;
            public TMP_Text detailText;
        }

        public Color selectedColor = new Color(0.85f, 0.68f, 0.32f);
        public Color normalColor = new Color(0.20f, 0.21f, 0.27f);

        int selected;
        bool busy;
        Intent intent;
        string wantedCode;

        /// <summary>Fresh codes tried after a name clash. One clash in 33 million is already unlucky.</summary>
        int createRetries;

        /// <summary>Which Great Hall the public join is currently trying. Starts at 1 on every attempt.</summary>
        int hallNumber = 1;

        void Start()
        {
            PhotonNetwork.AutomaticallySyncScene = true;
            ValidateWiring();

            // Clamped to the *public* classes, not to every class. Joining writes the pick to
            // PlayerPrefs - the Game scene reads the class from there, so it has to - which means
            // a Warlock match leaves a 4 behind in the prefs. Restoring that would hand him back
            // free on every later launch, and the word is meant to be typed. So the secret survives
            // exactly as long as the screen does.
            selected = Mathf.Clamp(CharacterChoice.Index, 0, ClassLibrary.PublicCount - 1);

            for (int i = 0; i < classButtons.Length; i++)
            {
                int index = i;
                classButtons[i].onClick.AddListener(delegate { Select(index); });
                if (i < classLabels.Length) classLabels[i].text = ClassLibrary.All[i].Name;

                if (classIcons != null && i < classIcons.Length && classIcons[i] != null)
                {
                    classIcons[i].sprite = ClassLibrary.All[i].Icon;
                    classIcons[i].enabled = ClassLibrary.All[i].Icon != null;
                }
            }
            joinButton.onClick.AddListener(JoinHall);

            if (codeInput != null)
            {
                codeInput.characterLimit = RoomCode.Length;
                codeInput.onValidateInput = delegate(string text, int index, char c) { return RoomCode.Validate(c); };
                codeInput.onValueChanged.AddListener(delegate { RefreshRoomButton(); });
            }
            if (roomButton != null) roomButton.onClick.AddListener(PrivateRoom);
            RefreshRoomButton();

            if (nameInput != null)
            {
                nameInput.characterLimit = CharacterChoice.MaxNameLength;
                nameInput.text = CharacterChoice.PlayerName;
                nameInput.onValueChanged.AddListener(OnNameTyped);
            }

            if (quitButton != null)
            {
                // Offered at all only where it does something. See AppExit.Supported.
                quitButton.gameObject.SetActive(AppExit.Supported);
                quitButton.onClick.AddListener(Quit);
            }

            if (helpButton != null) helpButton.onClick.AddListener(delegate { ShowHelp(true); });
            if (helpCloseButton != null) helpCloseButton.onClick.AddListener(delegate { ShowHelp(false); });
            FillHelp();
            ShowHelp(false);

            Refresh();
            ShowIdleHint();
        }

        /// <summary>
        /// Renaming a serialized field drops whatever the scene had wired into it, and the null
        /// guards below would then just render nothing. Say so instead of failing silently.
        /// </summary>
        void ValidateWiring()
        {
            var missing = new List<string>();
            if (quitButton == null) missing.Add("quitButton");
            if (blurbText == null) missing.Add("blurbText");
            if (sheetTitleText == null) missing.Add("sheetTitleText");
            if (statValues == null || statValues.Length < 3) missing.Add("statValues");
            if (abilityRows == null || abilityRows.Length == 0) missing.Add("abilityRows");
            else
                for (int i = 0; i < abilityRows.Length; i++)
                    if (abilityRows[i] == null || abilityRows[i].root == null)
                        missing.Add("abilityRows[" + i + "]");
            if (nameInput == null) missing.Add("nameInput");
            if (helpPanel == null) missing.Add("helpPanel");
            if (helpButton == null) missing.Add("helpButton");
            if (helpCloseButton == null) missing.Add("helpCloseButton");
            if (helpLeftText == null) missing.Add("helpLeftText");
            if (helpRightText == null) missing.Add("helpRightText");
            if (codeInput == null) missing.Add("codeInput");
            if (roomButton == null) missing.Add("roomButton");
            if (roomButtonLabel == null) missing.Add("roomButtonLabel");
            if (missing.Count == 0) return;

            Debug.LogError("LobbyUI is missing scene references: " + string.Join(", ", missing.ToArray())
                           + ".  Select the LobbyUI object in Lobby.unity and reconnect them in the "
                           + "Inspector, or 'git checkout Assets/Scenes/Lobby.unity' to restore the "
                           + "last committed wiring.");
        }

        void ShowHelp(bool show)
        {
            if (helpPanel != null) helpPanel.SetActive(show);

            // The overlay covers the picker, and a name field still holding focus behind it would
            // keep eating the keys the overlay wants.
            if (!show) return;
            foreach (TMP_InputField field in new[] { nameInput, codeInput })
            {
                if (field == null || !field.isFocused) continue;
                field.DeactivateInputField();
                if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
            }
        }

        /// <summary>
        /// Fills the rules overlay.
        ///
        /// The cover figures are read out of <see cref="TerrainLibrary"/> rather than typed in,
        /// for the same reason the character sheet derives its ability rows from the class asset:
        /// a rules page that disagrees with the rules is worse than no rules page at all. Only the
        /// numbers a balance pass would actually move are generated - the prose around them is
        /// authored, because nothing reads prose during a turn.
        /// </summary>
        void FillHelp()
        {
            if (helpLeftText != null) helpLeftText.text = HelpLeft();
            if (helpRightText != null) helpRightText.text = HelpRight();
        }

        static string Heading(string text)
        {
            return Ink.Loud(Ink.Warn, text) + "\n";
        }

        static string Key(string key)
        {
            return Ink.Loud(Ink.Keys, "[" + key + "]");
        }

        /// <summary>The cover table, built from the terrain rules the simulation actually reads.</summary>
        static string CoverLine()
        {
            TerrainType[] shown = { TerrainType.Forest, TerrainType.Ruins, TerrainType.Rock };
            var parts = new List<string>();

            for (int i = 0; i < shown.Length; i++)
            {
                int cover = TerrainLibrary.CoverPercent(shown[i]);
                parts.Add(Ink.Bold(TerrainLibrary.Name(shown[i])) + " "
                          + Ink.Tint(Ink.Warn, cover >= 100 ? "stops anything" : cover + "%"));
            }
            return string.Join(Ink.Tint(Ink.Mute, "   -   "), parts.ToArray());
        }

        static string HelpLeft()
        {
            var sb = new StringBuilder();

            sb.Append(Heading("THE GOAL"));
            sb.AppendLine("Everyone musters on one grid. The mists close in, and the last fighter "
                          + "standing takes the field.");
            sb.AppendLine();

            sb.Append(Heading("A TURN IS FIVE SECONDS"));
            sb.AppendLine("Choose one order, then choose the tile to aim it at. When the clock runs "
                          + "out, every player's order resolves at the " + Ink.Bold("same instant")
                          + " - nobody goes first.");
            sb.AppendLine();
            sb.AppendLine("Orders are given blind, so plan around what the rules promise rather than "
                          + "what you hope. Two fighters stepping into one tile settle it by "
                          + Ink.Bold("Strength") + ": the stronger takes it, the other stays put, and "
                          + "equal Strength means neither moves.");
            sb.AppendLine();

            sb.Append(Heading("YOUR ORDERS"));
            sb.AppendLine(Key("Q") + " " + Ink.Bold("Move") + Ink.Tint(Ink.Mute, " - one tile, any of the eight directions."));
            sb.AppendLine(Key("W") + " " + Ink.Bold("Attack") + Ink.Tint(Ink.Mute, " - strike a tile within your reach. Counting range, every second diagonal step counts as two."));
            sb.AppendLine(Key("E") + " " + Key("R") + " " + Ink.Bold("Skills")
                          + Ink.Tint(Ink.Mute, " - what your class can do that nobody else can, each on its own cooldown."));
            sb.AppendLine(Key("Space") + " " + Ink.Bold("Hold") + Ink.Tint(Ink.Mute, " - stand fast and recover health."));
            sb.AppendLine();
            sb.Append("Pick the order, then the tile. Arrow keys move a cursor and " + Key("Enter")
                      + " commits it, so a mouse is never required.");

            return sb.ToString();
        }

        static string HelpRight()
        {
            var sb = new StringBuilder();

            sb.Append(Heading("TERRAIN STOPS ARROWS"));
            sb.AppendLine("Cover is what stops a shot - not what you can see. Every tile the shot "
                          + "crosses adds its cover, and so does the tile you are aiming at. Reach "
                          + Ink.Loud(Ink.Bad, "100%") + " and the shot cannot be taken at all.");
            sb.AppendLine();
            sb.AppendLine(CoverLine());
            sb.AppendLine();
            sb.AppendLine("The square you fire " + Ink.Bold("from") + " never counts. Cover is something "
                          + "you put between yourself and an archer, not something you stand in and "
                          + "wear - and at arm's length there is nothing in between, so a sword hardly "
                          + "notices it.");
            sb.AppendLine();

            sb.Append(Heading("YOU SEE WHAT YOUR FIGHTER SEES"));
            sb.AppendLine("Woods and crags block line of sight, and an enemy is drawn only while "
                          + "genuinely visible. You can still shoot at ground you cannot see - you "
                          + "simply will not know what is standing on it.");
            sb.AppendLine();

            sb.Append(Heading("THE MISTS"));
            sb.AppendLine("Safe ground shrinks every few turns, and standing outside it costs health "
                          + "every single turn. The board marks the wall you must not step past, and "
                          + "warns you the turn before it moves.");
            sb.AppendLine();

            sb.Append(Heading("READ THE TILE FIRST"));
            sb.Append("Point at any tile - or move the cursor with the arrow keys - and the panel "
                      + "below your fighter says what terrain is there, how far off it is, and exactly "
                      + "what cover would take off your shot.");

            return sb.ToString();
        }

        /// <summary>Remembered as it is typed, so a name survives a crash or an alt-F4.</summary>
        void OnNameTyped(string value)
        {
            CharacterChoice.PlayerName = CharacterChoice.Sanitise(value);
        }

        void Update()
        {
            UpdateStatTip();

            // The rules overlay owns the keyboard while it is up. Escape backs out of it rather
            // than out of the game - quitting the whole game because someone finished reading is
            // the sort of thing you only do to a player once.
            if (helpPanel != null && helpPanel.activeSelf)
            {
                if (Input.GetKeyDown(KeyCode.Escape)) ShowHelp(false);
                return;
            }

            // While the name field has focus the letter keys belong to it. Without this, typing
            // "Dave" would step the class picker on the D and A, and Escape would quit the game
            // mid-word.
            TMP_InputField typing = nameInput != null && nameInput.isFocused ? nameInput
                : codeInput != null && codeInput.isFocused ? codeInput
                : null;

            if (typing != null)
            {
                if (Input.GetKeyDown(KeyCode.Escape))
                {
                    typing.DeactivateInputField();
                    EventSystem.current.SetSelectedGameObject(null);
                }
                else if (!busy && (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)))
                {
                    // Enter does what the button beside the field would: in the code field that is
                    // the private room, not the public hall the rest of the screen defaults to.
                    if (typing == codeInput) PrivateRoom();
                    else JoinHall();
                }
                return;
            }

            // Tested before the busy guard: an exit that stops working while the game is busy
            // connecting is exactly the exit you need.
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                Quit();
                return;
            }

            if (busy) return;

            // Before the picker gets the letter keys, because the word shares two of them with it.
            // Typing "warlock" steps the picker left on the A otherwise, and a secret that visibly
            // rummages through the roster while you spell it is not much of a secret.
            bool spelling = ListenForSecret();

            if (!spelling && (Input.GetKeyDown(KeyCode.LeftArrow) || Input.GetKeyDown(KeyCode.A)))
                Select((selected - 1 + classButtons.Length) % classButtons.Length);
            else if (!spelling && (Input.GetKeyDown(KeyCode.RightArrow) || Input.GetKeyDown(KeyCode.D)))
                Select((selected + 1) % classButtons.Length);
            else if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)
                     || Input.GetKeyDown(KeyCode.Space))
                JoinHall();

            for (int i = 0; i < classButtons.Length && i < 4; i++)
                if (Input.GetKeyDown(KeyCode.Alpha1 + i)) Select(i);
        }

        /// <summary>
        /// A one-line explanation of whichever stat the pointer is resting on.
        ///
        /// Health and Sight almost explain themselves; Strength does not, and a bare number beside
        /// a word the player has never seen in a game before is worth nothing. Rather than write
        /// three labels long enough to explain themselves and wreck the row, the row stays terse
        /// and the explanation appears when asked for.
        /// </summary>
        void UpdateStatTip()
        {
            if (statTip == null || statTipText == null) return;

            int over = -1;
            for (int i = 0; i < statHitboxes.Length && i < StatTips.Length; i++)
            {
                if (statHitboxes[i] == null) continue;
                if (!RectTransformUtility.RectangleContainsScreenPoint(
                        statHitboxes[i], Input.mousePosition, null)) continue;

                over = i;
                break;
            }

            statTip.SetActive(over >= 0);
            if (over < 0) return;

            statTipText.text = Ink.Bold(StatNames[over]) + Ink.Tint(Ink.Mute, "\n" + StatTips[over]);

            // Follows the stat it is describing rather than the pointer: a box that moves with the
            // mouse is harder to read than one that stays put while you look at it.
            var tip = (RectTransform)statTip.transform;
            tip.position = statHitboxes[over].position;

            // Opening rightward from the stat suits the first two, but Sight sits far enough along
            // the row that a full-width box ran off the sheet's edge. Slide it back inside rather
            // than flipping it, so it still starts over the stat it names wherever there is room.
            if (tip.parent is RectTransform sheet)
            {
                const float margin = 12f;
                Vector3 local = tip.localPosition;
                float overflow = local.x + tip.rect.xMax - (sheet.rect.xMax - margin);
                if (overflow > 0f) local.x -= overflow;
                local.x = Mathf.Max(local.x, sheet.rect.xMin + margin - tip.rect.xMin);
                tip.localPosition = local;
            }
        }

        static readonly string[] StatNames = { "Health", "Strength", "Sight" };

        static readonly string[] StatTips =
        {
            "Damage you can take before you fall. Holding your ground recovers 2 a turn.",
            "Who wins a tile two fighters step into. Higher takes it; equal and neither moves.",
            "How far you see. Woods and crags block line of sight, so reach without vision is wasted.",
        };

        /// <summary>Type it on the main page and he is yours for as long as the screen is up.</summary>
        const string SecretWord = "warlock";

        /// <summary>
        /// As much of <see cref="SecretWord"/> as has been typed in a row. Always a prefix of it:
        /// a letter that cannot continue the word drops characters off the front until what is left
        /// can, so "wawarlock" still finds it and no separate reset is needed.
        /// </summary>
        string spelled = string.Empty;

        /// <summary>
        /// Watches the keyboard for the word, and says whether the letter just typed was part of it
        /// so the caller can keep that letter away from the class picker.
        ///
        /// Read from <c>Input.inputString</c> rather than by testing KeyCodes, so it is the
        /// characters the player actually produced - the word is typed the same way on a keyboard
        /// that does not put W, A and K where a US one does.
        /// </summary>
        bool ListenForSecret()
        {
            string typed = Input.inputString;
            for (int i = 0; i < typed.Length; i++)
            {
                spelled += char.ToLowerInvariant(typed[i]);
                while (spelled.Length > 0 && !SecretWord.StartsWith(spelled))
                    spelled = spelled.Substring(1);

                if (spelled != SecretWord) continue;

                spelled = string.Empty;
                RevealSecret();
                return true;
            }

            return spelled.Length > 0;
        }

        /// <summary>
        /// Hands over the hidden class. Deliberately not <see cref="Select"/>: that writes the pick
        /// to PlayerPrefs, and this one is not supposed to outlive the session. Nothing lights up on
        /// the roster either - there is no button for him - so the character sheet changing under
        /// the four unlit portraits is the whole reveal.
        /// </summary>
        void RevealSecret()
        {
            if (selected == (int)UnitClass.Warlock) return;

            selected = (int)UnitClass.Warlock;
            AudioBank.PlayUiConfirm();
            Refresh();
        }

        void Select(int index)
        {
            if (index == selected) return;

            selected = index;
            CharacterChoice.Index = index;
            AudioBank.PlayUiMove();
            Refresh();
        }

        void Refresh()
        {
            for (int i = 0; i < classButtons.Length; i++)
            {
                bool active = i == selected;
                classButtons[i].image.color = active ? selectedColor : normalColor;
                // A small lift makes the selection obvious when navigating by keyboard.
                classButtons[i].transform.localScale = Vector3.one * (active ? 1.10f : 1f);
                if (i < classLabels.Length)
                    classLabels[i].color = active ? selectedColor : new Color(0.68f, 0.66f, 0.60f);
            }

            ClassDef def = ClassLibrary.All[selected];

            if (sheetTitleText != null) sheetTitleText.text = def.Name;

            if (statValues != null && statValues.Length >= 3)
            {
                // Damage is not here on purpose: it belongs to the basic attack, which says so in
                // its own row, and repeating it made the panel look like the attack was a stat.
                statValues[0].text = Ink.Loud(Ink.Good, def.MaxHp.ToString());
                statValues[1].text = Ink.Loud(Ink.Warn, def.Strength.ToString());
                statValues[2].text = Ink.Loud(Ink.Cool, def.Vision.ToString());
            }

            if (blurbText != null) blurbText.text = def.Blurb;

            FillAbilities(def);
        }

        /// <summary>
        /// Lays the class's abilities into the sheet: the basic attack, then a row per skill slot,
        /// then whatever <see cref="ClassDef.ExtraAbilities"/> adds, up to the rows the sheet has.
        ///
        /// Everything except the ExtraAbilities rows is built from what the simulation actually
        /// reads - the combat numbers, the skill assets, the passive enum - rather than from
        /// authored text, so those rows cannot promise something the game does not do. It is the
        /// same rule the tile inspector's trait list follows.
        /// </summary>
        void FillAbilities(ClassDef def)
        {
            if (abilityRows == null || abilityRows.Length == 0) return;

            int row = 0;

            row = Write(row, attackIcon, "Attack", AbilityRole.Attack, 0, AttackText(def));

            for (int slot = 0; slot < def.SkillCount; slot++)
            {
                SkillDef skill = def.SkillAt(slot);
                row = Write(row, skill.Icon, skill.Name, AbilityRole.Active, skill.Cooldown, SkillText(skill));
            }

            if (def.Passive != PassiveKind.None)
                row = Write(row, def.PassiveIcon != null ? def.PassiveIcon : passiveIcon,
                    PassiveName(def.Passive), AbilityRole.Passive, 0, PassiveText(def));

            if (def.ExtraAbilities != null)
            {
                for (int i = 0; i < def.ExtraAbilities.Length; i++)
                {
                    AbilityDef extra = def.ExtraAbilities[i];
                    if (extra == null || string.IsNullOrEmpty(extra.Name)) continue;

                    row = Write(row, extra.Icon != null ? extra.Icon : passiveIcon,
                        extra.Name, extra.Role, extra.Cooldown, extra.Text);
                }
            }

            // Anything the class did not fill is switched off rather than left blank, so the sheet
            // ends where the abilities do.
            for (int i = row; i < abilityRows.Length; i++)
                if (abilityRows[i] != null && abilityRows[i].root != null)
                    abilityRows[i].root.SetActive(false);
        }

        /// <summary>
        /// A skill's row: damage, range and area on the first line, as every skill says them, then
        /// the description under it. Same two pieces, in the same order, as the battle inspector.
        /// Either can be empty - a guard has no numbers - and then the other stands alone.
        /// </summary>
        static string SkillText(SkillDef skill)
        {
            string summary = skill.Summary();
            string details = skill.Details();
            if (summary.Length == 0) return details;
            return details.Length > 0 ? summary + "\n" + Ink.Tint(Ink.Mute, details) : summary;
        }

        static string AttackText(ClassDef def)
        {
            return Ink.Loud(Ink.Bad, def.AttackDamage.ToString()) + " damage at range "
                   + Ink.Loud(Ink.Cool, def.AttackRange.ToString());
        }

        static string PassiveName(PassiveKind passive)
        {
            switch (passive)
            {
                case PassiveKind.Cleave: return "Sword Cleave";
                default: return passive.ToString();
            }
        }

        /// <summary>
        /// Written from the enum and the class's own numbers, not authored on the asset. A passive
        /// is a real rule, so its description has to come from the thing that implements it.
        /// </summary>
        static string PassiveText(ClassDef def)
        {
            switch (def.Passive)
            {
                case PassiveKind.Cleave:
                    return "Every attack sweeps the three tiles facing the target, striking each for "
                           + Ink.Loud(Ink.Bad, def.AttackDamage.ToString()) + ".";
                default:
                    return string.Empty;
            }
        }

        /// <summary>Fills one row and returns the next free index, or the same index if the sheet is full.</summary>
        int Write(int index, Sprite icon, string name, AbilityRole role, int cooldown, string detail)
        {
            if (index >= abilityRows.Length) return index;

            AbilityRow row = abilityRows[index];
            if (row == null || row.root == null) return index + 1;

            row.root.SetActive(true);

            if (row.icon != null)
            {
                row.icon.sprite = icon;
                row.icon.enabled = icon != null;
            }

            if (row.nameText != null)
            {
                row.nameText.text = Ink.Loud(ColourFor(role), string.IsNullOrEmpty(name) ? "-" : name)
                                    + Ink.Tint(Ink.Mute, "   " + Label(role))
                                    + (cooldown > 0
                                        ? Ink.Tint(Ink.Warn, "   cooldown " + cooldown)
                                        : string.Empty);
            }

            if (row.detailText != null) row.detailText.text = Ink.Tint(Ink.Mute, detail);

            return index + 1;
        }

        static string Label(AbilityRole role)
        {
            if (role == AbilityRole.Attack) return "basic";
            return role == AbilityRole.Passive ? "passive" : "skill";
        }

        static string ColourFor(AbilityRole role)
        {
            if (role == AbilityRole.Attack) return Ink.Bad;
            return role == AbilityRole.Passive ? Ink.Good : Ink.Cool;
        }

        void JoinHall()
        {
            Enter(Intent.Public, null);
        }

        /// <summary>The code field's button: an empty field creates a private room, a code joins one.</summary>
        void PrivateRoom()
        {
            string code = RoomCode.Normalise(codeInput != null ? codeInput.text : string.Empty);

            if (code.Length == 0) Enter(Intent.CreatePrivate, null);
            else if (code.Length < RoomCode.Length)
                statusText.text = Ink.Tint(Ink.Warn, "A room code is " + RoomCode.Length + " characters.");
            else Enter(Intent.JoinCode, code);
        }

        /// <summary>
        /// The button changes job the moment a code is typed, and says so by changing colour rather
        /// than by echoing the code back - the code is already in the field right beside it.
        /// </summary>
        void RefreshRoomButton()
        {
            bool joining = RoomCode.Normalise(codeInput != null ? codeInput.text : string.Empty).Length > 0;

            if (roomButtonLabel != null) roomButtonLabel.text = joining ? "Join Room" : "Create Private Room";
            if (roomButton != null && roomButton.image != null)
                roomButton.image.color = joining ? joinRoomColor : createRoomColor;
        }

        void Enter(Intent wanted, string code)
        {
            if (busy) return;
            SetBusy(true);
            AudioBank.PlayUiConfirm();

            intent = wanted;
            wantedCode = code;
            createRetries = 0;
            hallNumber = 1;

            CharacterChoice.Index = selected;
            ClassDef def = ClassLibrary.All[selected];

            string chosen = CharacterChoice.Sanitise(nameInput != null ? nameInput.text : string.Empty);
            CharacterChoice.PlayerName = chosen;

            // An empty field is not an error - fall back to the old generated handle so nobody is
            // blocked from playing by a form field.
            PhotonNetwork.NickName = string.IsNullOrEmpty(chosen)
                ? def.Name + " " + Random.Range(100, 1000)
                : chosen;
            PhotonNetwork.LocalPlayer.SetCustomProperties(new Hashtable { { "cls", (byte)selected } });

            if (PhotonNetwork.IsConnectedAndReady)
            {
                EnterRoom();
            }
            else
            {
                statusText.text = "Connecting...";
                Connect();
            }
        }

        void Connect()
        {
            // Copy the asset's settings so pinning the region does not dirty the shared asset.
            AppSettings settings = PhotonNetwork.PhotonServerSettings.AppSettings.CopyTo(new AppSettings());
            if (!string.IsNullOrEmpty(fixedRegion)) settings.FixedRegion = fixedRegion;

            PhotonNetwork.ConnectUsingSettings(settings);

            // ConnectUsingSettings assigns GameVersion from the asset (which is blank), so ours has
            // to be applied afterwards. It is only sent at the Authenticate step, so this still lands.
            PhotonNetwork.GameVersion = GameVersion;
        }

        void EnterRoom()
        {
            switch (intent)
            {
                case Intent.Public:
                    statusText.text = "Entering " + RoomCode.HallName(hallNumber) + "...";

                    // Halls are walked in order: join Great Hall 1, or create it if nobody is there;
                    // if it is full, OnJoinRoomFailed moves on to 2. So while the first hall has a
                    // seat this is the single shared hall it replaced, and the numbers stay small
                    // and gap-free - a hall that empties is the first one refilled. Join-or-create is
                    // one server operation, so two players arriving together share one new hall.
                    PhotonNetwork.JoinOrCreateRoom(RoomCode.HallName(hallNumber), RoomCode.Options(false), TypedLobby.Default);
                    break;

                case Intent.CreatePrivate:
                    statusText.text = "Opening a private room...";
                    PhotonNetwork.CreateRoom(RoomCode.Generate(), RoomCode.Options(true), TypedLobby.Default);
                    break;

                case Intent.JoinCode:
                    statusText.text = "Looking for room " + wantedCode + "...";
                    PhotonNetwork.JoinRoom(wantedCode);
                    break;

                default:
                    // Nothing was asked for, so nothing is chased - see OnConnectedToMaster.
                    SetBusy(false);
                    ShowIdleHint();
                    break;
            }
        }

        void SetBusy(bool value)
        {
            busy = value;
            joinButton.interactable = !value;
            if (roomButton != null) roomButton.interactable = !value;
            if (codeInput != null) codeInput.interactable = !value;
            if (!value) intent = Intent.None;
        }

        /// <summary>
        /// A fresh code for a creation that clashed with an existing room name. Returns false once
        /// the retries are spent, so a server that rejects every name cannot loop forever.
        /// </summary>
        bool RetryWithNewCode(short returnCode)
        {
            if (returnCode != ErrorCode.GameIdAlreadyExists || createRetries >= 3) return false;
            if (intent != Intent.CreatePrivate) return false;

            createRetries++;
            EnterRoom();
            return true;
        }

        void Quit()
        {
            // Nothing to do where quitting is meaningless, and nothing was advertised either.
            if (!AppExit.Supported) return;

            AudioBank.PlayUiConfirm();
            AppExit.Quit();
        }

        /// <summary>
        /// The status line says nothing until there is something to report. It used to list the
        /// lobby's keys, but the menus are meant to read as buttons, not shortcuts - the keys still
        /// work, they are just no longer advertised.
        /// </summary>
        void ShowIdleHint()
        {
            statusText.text = string.Empty;
        }

        public override void OnConnectedToMaster()
        {
            // Photon fires this on the first connect AND every time we come back from a room.
            // Without this guard, leaving a match drops us here and we immediately rejoin it.
            if (!busy)
            {
                ShowIdleHint();
                return;
            }

            EnterRoom();
        }

        public override void OnJoinedRoom()
        {
            statusText.text = "Joined " + PhotonNetwork.CurrentRoom.Name;
            if (PhotonNetwork.IsMasterClient) PhotonNetwork.LoadLevel("Game");
        }

        public override void OnJoinRoomFailed(short returnCode, string message)
        {
            // A full or closed hall is not a failure, just a sign to try the next one along.
            bool hallTaken = returnCode == ErrorCode.GameFull || returnCode == ErrorCode.GameClosed;
            if (intent == Intent.Public && hallTaken && hallNumber < RoomCode.MaxHalls)
            {
                hallNumber++;
                EnterRoom();
                return;
            }

            string code = intent == Intent.Public ? RoomCode.HallName(hallNumber) : wantedCode;
            SetBusy(false);

            // A code is typed by a person, so the common failures get a sentence rather than a number.
            switch (returnCode)
            {
                case ErrorCode.GameDoesNotExist:
                    statusText.text = Ink.Tint(Ink.Warn, "No room " + code + " is open.")
                                      + Ink.Tint(Ink.Mute, " Codes only work between players on the same version.");
                    break;
                case ErrorCode.GameFull:
                    statusText.text = Ink.Tint(Ink.Warn, "Room " + code + " is full.");
                    break;
                case ErrorCode.GameClosed:
                    statusText.text = Ink.Tint(Ink.Warn, "Room " + code + " is closed.");
                    break;
                default:
                    statusText.text = "Could not join (" + returnCode + "): " + message;
                    break;
            }
        }

        public override void OnCreateRoomFailed(short returnCode, string message)
        {
            if (RetryWithNewCode(returnCode)) return;

            SetBusy(false);
            statusText.text = "Could not create the room (" + returnCode + "): " + message;

            // Both codes mean the dashboard application has a server plugin / WebHook configured.
            // A plain PUN game needs neither, so the App Id points at the wrong kind of app.
            if (returnCode == 32752)
                Debug.LogError("PluginReportedError (32752): the Photon application this App Id belongs to is " +
                               "configured with a server plugin, and the cloud could not load it. Clear the app's " +
                               "Plugin Setup and WebHooks on the Photon dashboard, or create a fresh application of " +
                               "type PUN and use that App Id instead.");
            else if (returnCode == 32751)
                Debug.LogError("PluginMismatch (32751): the room's expected plugin does not match the loaded one. " +
                               "PUN never requests a plugin, so check the app's Plugin Setup on the Photon dashboard.");
        }

        public override void OnDisconnected(DisconnectCause cause)
        {
            SetBusy(false);
            statusText.text = "Disconnected: " + cause;
        }
    }
}
