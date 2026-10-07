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

        [Tooltip("The contents list down the guide's left edge, one button per page. Clicking one " +
                 "turns straight to it.")]
        public Button[] helpChapterButtons;
        public TMP_Text[] helpChapterLabels;

        public TMP_Text helpTitleText;

        [Tooltip("Where you are in the guide - \"3 / 10\" - between the two page buttons.")]
        public TMP_Text helpPageText;
        public Button helpPrevButton;
        public Button helpNextButton;

        [Tooltip("A picture page: the picture, a line about it, a tip under that, and the text beside it.")]
        public GameObject helpPictureLayout;
        public Image helpPicture;
        public TMP_Text helpCaptionText;
        public GameObject helpTip;
        public TMP_Text helpTipText;
        public TMP_Text helpBesideText;

        [Tooltip("A card page: a row of cards across the top and two columns of text under them.")]
        public GameObject helpCardLayout;
        public GuideCard[] helpCards;

        /// <summary>The two columns under the cards. Filled at runtime - see <see cref="FillHelp"/>.</summary>
        public TMP_Text helpLeftText;
        public TMP_Text helpRightText;

        [Tooltip("The row the cards sit in. Its layout group lays them across on a wide screen; on a " +
                 "tall one LayoutVariants switches it off and FitGuidePage stacks them instead.")]
        public HorizontalLayoutGroup helpCardRow;

        [Tooltip("Portrait only: the page scrolls in this, between the title and the footer.")]
        public ScrollRect helpScroll;

        [Tooltip("The contents list. Beside the page on a wide screen; on a tall one it opens over the " +
                 "page from helpContentsButton.")]
        public GameObject helpContents;
        public Button helpContentsButton;
        public TMP_Text helpContentsLabel;

        /// <summary>One card in a row of them: a picture, a name, and a few lines under it.</summary>
        [System.Serializable]
        public class GuideCard
        {
            public GameObject root;
            public Image icon;
            public TMP_Text titleText;
            public TMP_Text captionText;
        }

        /// <summary>
        /// The pictures and glyphs the guide shows. Every one is an asset the game already draws with
        /// or one rendered from those - see TilesSkirmish/Render Guide Pictures - so what the guide
        /// shows is what the board looks like.
        /// </summary>
        [System.Serializable]
        public class GuideArt
        {
            public Sprite battle;
            public Sprite hall;
            public Sprite turn;
            public Sprite cover;
            public Sprite fog;
            public Sprite mist;

            public Sprite move;
            public Sprite attack;
            public Sprite skill;
            public Sprite hold;
            public Sprite players;
            public Sprite range;
            public Sprite clock;

            [Tooltip("Indexed by TerrainType, as the board's own terrain sprites are.")]
            public Sprite[] terrain;
        }

        public GuideArt guideArt = new GuideArt();

        /// <summary>
        /// The numbers the guide quotes that live on the Match object in the Game scene, which the
        /// lobby cannot reach at runtime. Rebuild How To Play copies them across, so they are the
        /// scene's own figures rather than ones typed from memory - but only as of that rebuild.
        /// </summary>
        [System.Serializable]
        public class GuideRules
        {
            public float turnSeconds = 5f;
            public int holdHeal = 2;
            public int mistEveryTurns = 3;
            public int mistDamage = 5;
            public int finalMistRadius = 0;
            public int relicEveryTurns = 5;
            public int relicWarmTurns = 3;
            public int relicHeal = 8;
            public int partingBlowPercent = 50;
        }

        [Tooltip("Copied from the Match object by TilesSkirmish/Rebuild How To Play. Re-run it after " +
                 "changing the turn length, the heal for holding or the mist's pacing there.")]
        public GuideRules guideRules = new GuideRules();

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

        [Tooltip("The sheet's body, which scrolls inside its frame under the header. On a tall screen " +
                 "it is sized to the class in it - see FitSheet.")]
        public ScrollRect sheetScroll;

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

        public override void OnEnable()
        {
            base.OnEnable();
            LayoutVariants.ShapeChanged += OnShapeChanged;
        }

        public override void OnDisable()
        {
            LayoutVariants.ShapeChanged -= OnShapeChanged;
            base.OnDisable();
        }

        /// <summary>A switch puts the portrait placements back under the fitted sheet and guide, so both are fitted again.</summary>
        void OnShapeChanged()
        {
            sheetParts = null;
            FitSheet();

            if (helpPanel == null || !helpPanel.activeSelf) return;
            ShowContents();
            FitGuidePage();
        }

        void Start()
        {
            PhotonNetwork.AutomaticallySyncScene = true;
            ValidateWiring();

            // Ten pixels is EventSystem's default, chosen for mice. On a phone that is well under a
            // millimetre, so a thumb resting on a portrait to pick it wobbles further, the page takes
            // the tap for the start of a scroll and the pick never arrives. About a millimetre and a
            // half instead, wherever the screen says how dense it is.
            if (EventSystem.current != null && Screen.dpi > 0f)
                EventSystem.current.pixelDragThreshold = Mathf.Max(EventSystem.current.pixelDragThreshold,
                    Mathf.RoundToInt(Screen.dpi * 0.06f));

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
                // Not where it does nothing, and not on a phone, whose back button quits. See AppExit.
                quitButton.gameObject.SetActive(AppExit.Offered);
                quitButton.onClick.AddListener(Quit);
            }

            if (helpButton != null) helpButton.onClick.AddListener(delegate { ShowHelp(true); });
            if (helpCloseButton != null) helpCloseButton.onClick.AddListener(delegate { ShowHelp(false); });
            if (helpPrevButton != null) helpPrevButton.onClick.AddListener(delegate { TurnPage(-1); });
            if (helpNextButton != null) helpNextButton.onClick.AddListener(delegate { TurnPage(1); });
            if (helpContentsButton != null) helpContentsButton.onClick.AddListener(ToggleContents);
            if (helpChapterButtons != null)
                for (int i = 0; i < helpChapterButtons.Length; i++)
                {
                    int page = i;
                    if (helpChapterButtons[i] != null)
                        helpChapterButtons[i].onClick.AddListener(delegate { ShowPage(page, true); });
                }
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
            if (helpTitleText == null) missing.Add("helpTitleText");
            if (helpPageText == null) missing.Add("helpPageText");
            if (helpPrevButton == null) missing.Add("helpPrevButton");
            if (helpNextButton == null) missing.Add("helpNextButton");
            if (helpPictureLayout == null) missing.Add("helpPictureLayout");
            if (helpPicture == null) missing.Add("helpPicture");
            if (helpCaptionText == null) missing.Add("helpCaptionText");
            if (helpTip == null) missing.Add("helpTip");
            if (helpTipText == null) missing.Add("helpTipText");
            if (helpBesideText == null) missing.Add("helpBesideText");
            if (helpCardLayout == null) missing.Add("helpCardLayout");
            if (helpCards == null || helpCards.Length == 0) missing.Add("helpCards");
            else
                for (int i = 0; i < helpCards.Length; i++)
                    if (helpCards[i] == null || helpCards[i].root == null)
                        missing.Add("helpCards[" + i + "]");

            // One button per page, so a page added to the guide without a rebuild would be one
            // the contents list cannot reach.
            int chapters = helpChapterButtons == null ? 0 : helpChapterButtons.Length;
            if (chapters < GuidePageCount) missing.Add("helpChapterButtons (" + chapters + " of " + GuidePageCount + ")");
            if (guideArt == null || guideArt.battle == null) missing.Add("guideArt");
            if (codeInput == null) missing.Add("codeInput");
            if (roomButton == null) missing.Add("roomButton");
            if (roomButtonLabel == null) missing.Add("roomButtonLabel");
            if (sheetScroll == null || sheetScroll.content == null) missing.Add("sheetScroll");
            if (helpCardRow == null) missing.Add("helpCardRow");
            if (helpScroll == null) missing.Add("helpScroll");
            if (helpContents == null) missing.Add("helpContents");
            if (helpContentsButton == null) missing.Add("helpContentsButton");
            if (helpContentsLabel == null) missing.Add("helpContentsLabel");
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

            // Opens where it was left, so a player who closed it to try something and came back is
            // still on the page they were reading.
            ShowPage(helpPage, false);
        }

        // ================================================================ the guide
        //
        // Ten pages, each either a picture with text beside it or a row of cards with text under
        // them. The copy is written here rather than in the builder, and every number in it is read
        // from what the simulation reads - the class assets, TerrainLibrary, RoomCode, and the
        // Match object's knobs by way of guideRules - for the reason the character sheet derives
        // its rows: a rules page that disagrees with the rules is worse than no rules page at all.
        // The prose around the numbers is authored, because nothing reads prose during a turn.

        /// <summary>Pages in the guide. The builder makes one contents button per page, so they have to agree.</summary>
        public const int GuidePageCount = 10;

        /// <summary>Cards a page can hold. The builder makes this many slots.</summary>
        public const int GuideCardSlots = 5;

        class GuidePage
        {
            public string Title;

            public Sprite Picture;
            public string Caption;
            public string Tip;
            public string Beside;

            /// <summary>Non-null makes this a card page, which ignores the four fields above.</summary>
            public GuideCardData[] Cards;
            public string Left;
            public string Right;
        }

        struct GuideCardData
        {
            public Sprite Icon;

            /// <summary>A white glyph, tinted to the sheet's gold. Portraits and tiles carry their own colour.</summary>
            public bool Glyph;
            public string Title;
            public string Caption;
        }

        GuidePage[] guide;
        int helpPage;

        static readonly Color GlyphTint = new Color(0.85f, 0.72f, 0.42f, 1f);
        static readonly Color ChapterIdle = new Color(0.16f, 0.17f, 0.22f, 1f);
        static readonly Color ChapterCurrent = new Color(0.30f, 0.26f, 0.18f, 1f);

        /// <summary>
        /// Builds the pages. Once, at Start: the class assets and the rules they quote do not change
        /// while the lobby is up, and the picture pages hold sprites rather than anything that moves.
        /// </summary>
        void FillHelp()
        {
            guide = new[]
            {
                GoalPage(), HallPage(), TurnPage(), OrdersPage(), FightersPage(),
                TerrainPage(), CoverPage(), SightPage(), MistPage(), ControlsPage(),
            };

            if (guide.Length != GuidePageCount)
                Debug.LogError("The guide has " + guide.Length + " pages but GuidePageCount says "
                               + GuidePageCount + ". Change the constant and re-run Rebuild How To Play.");

            for (int i = 0; helpChapterLabels != null && i < helpChapterLabels.Length; i++)
            {
                bool used = i < guide.Length;
                if (helpChapterButtons != null && i < helpChapterButtons.Length && helpChapterButtons[i] != null)
                    helpChapterButtons[i].gameObject.SetActive(used);
                if (used && helpChapterLabels[i] != null)
                    helpChapterLabels[i].text = Ink.Tint(Ink.Mute, (i + 1) + "   ") + guide[i].Title;
            }
        }

        void TurnPage(int step)
        {
            ShowPage(helpPage + step, true);
        }

        /// <summary>
        /// Lays one page into the overlay. Stops at either end rather than wrapping: a guide that
        /// jumps from the last page back to the first reads as having started over.
        /// </summary>
        void ShowPage(int index, bool sound)
        {
            if (guide == null || guide.Length == 0) return;

            index = Mathf.Clamp(index, 0, guide.Length - 1);
            if (sound && index != helpPage) AudioBank.PlayUiMove();
            helpPage = index;

            GuidePage page = guide[index];
            bool cards = page.Cards != null;

            if (helpTitleText != null) helpTitleText.text = page.Title;
            if (helpPageText != null) helpPageText.text = (index + 1) + "  /  " + guide.Length;
            if (helpPrevButton != null) helpPrevButton.interactable = index > 0;
            if (helpNextButton != null) helpNextButton.interactable = index < guide.Length - 1;

            if (helpPictureLayout != null) helpPictureLayout.SetActive(!cards);
            if (helpCardLayout != null) helpCardLayout.SetActive(cards);

            if (cards)
            {
                for (int i = 0; helpCards != null && i < helpCards.Length; i++)
                {
                    GuideCard slot = helpCards[i];
                    if (slot == null || slot.root == null) continue;

                    // The row lays the cards out itself, so switching the spares off is what lets
                    // four cards share the width five would.
                    bool used = i < page.Cards.Length;
                    slot.root.SetActive(used);
                    if (!used) continue;

                    GuideCardData data = page.Cards[i];
                    if (slot.icon != null)
                    {
                        slot.icon.sprite = data.Icon;
                        slot.icon.enabled = data.Icon != null;
                        slot.icon.color = data.Glyph ? GlyphTint : Color.white;
                    }
                    if (slot.titleText != null) slot.titleText.text = data.Title;
                    if (slot.captionText != null) slot.captionText.text = data.Caption;
                }

                if (helpLeftText != null) helpLeftText.text = page.Left;
                if (helpRightText != null) helpRightText.text = page.Right;
            }
            else
            {
                if (helpPicture != null)
                {
                    helpPicture.sprite = page.Picture;
                    helpPicture.enabled = page.Picture != null;
                }
                if (helpCaptionText != null) helpCaptionText.text = "<i>" + page.Caption + "</i>";
                if (helpTip != null) helpTip.SetActive(!string.IsNullOrEmpty(page.Tip));
                if (helpTipText != null) helpTipText.text = page.Tip;
                if (helpBesideText != null) helpBesideText.text = page.Beside;
            }

            for (int i = 0; helpChapterButtons != null && i < helpChapterButtons.Length; i++)
            {
                if (helpChapterButtons[i] == null) continue;
                bool current = i == index;

                if (helpChapterButtons[i].image != null)
                    helpChapterButtons[i].image.color = current ? ChapterCurrent : ChapterIdle;
                if (helpChapterLabels != null && i < helpChapterLabels.Length && helpChapterLabels[i] != null)
                    helpChapterLabels[i].color = current ? selectedColor : new Color(0.82f, 0.80f, 0.76f);
            }

            // Turning to a page is also how the contents shut, from a chapter or from either button.
            contentsOpen = false;
            ShowContents();
            FitGuidePage();

            // A new page starts at its top, not wherever the last one was scrolled to.
            if (helpScroll != null && helpScroll.content != null)
            {
                helpScroll.StopMovement();
                helpScroll.content.anchoredPosition = new Vector2(helpScroll.content.anchoredPosition.x, 0f);
            }
        }

        // ---- the guide on a tall screen

        /// <summary>Whether the contents are open over the page. Only means anything in portrait.</summary>
        bool contentsOpen;

        /// <summary>
        /// The contents sit beside the page on a wide screen. On a tall one there is no beside, so
        /// they open over the page from the header's button and shut again on any page turn - the
        /// way a phone reader skims for a topic, by name, rather than paging through ten to find it.
        /// </summary>
        void ShowContents()
        {
            bool tall = LayoutVariants.IsPortrait;
            bool open = tall && contentsOpen;

            if (helpContents != null) helpContents.SetActive(!tall || open);

            // Only in portrait: the scroll is the portrait layout's own, and LayoutVariants keeps it
            // off on a wide screen.
            if (helpScroll != null && tall) helpScroll.gameObject.SetActive(!open);
            if (helpContentsLabel != null) helpContentsLabel.text = open ? "Close" : "Contents";
            if (helpTitleText != null && open) helpTitleText.text = "Contents";
        }

        void ToggleContents()
        {
            // Shutting them is turning back to the page they were opened over.
            if (contentsOpen)
            {
                ShowPage(helpPage, false);
                return;
            }

            contentsOpen = true;
            AudioBank.PlayUiMove();
            ShowContents();
        }

        const float GuideFoot = 16f;
        const float CardGap = 8f;
        const float CardPad = 12f;

        /// <summary>
        /// The card title and caption alignments as the scene has them: centred under the art on a
        /// wide screen. Taken the first time this runs, before anything here has changed them.
        /// </summary>
        TextAlignmentOptions[] cardAlignment;

        /// <summary>
        /// Lays the page out down a tall screen. On a wide one the frame is fixed and the text fits
        /// it; across 450 the same text runs several times as tall, so every part takes the height
        /// its own text needs, stacked in reading order, and the page scrolls by the total.
        ///
        /// A picture page reads picture, caption, the In Short box, then the text. A card page
        /// stacks its cards as rows - five across 450 left each a column of one word a line - with
        /// the art at the left of each, then the two columns one under the other.
        ///
        /// Only what the portrait layout placed is moved, so LayoutVariants putting those back is
        /// all a switch to landscape needs. It also owns the card row's layout group, which has to
        /// be off before any layout pass sees the stacked cards - see LayoutVariants.portraitOff.
        /// </summary>
        void FitGuidePage()
        {
            bool tall = LayoutVariants.IsPortrait;
            AlignCards(tall);

            if (!tall || guide == null || helpScroll == null || helpScroll.content == null) return;

            float bottom = guide[helpPage].Cards != null ? StackCards() : StackPicture();
            RectTransform content = helpScroll.content;
            content.sizeDelta = new Vector2(content.sizeDelta.x, bottom + GuideFoot);
        }

        float StackPicture()
        {
            if (helpPicture == null || helpCaptionText == null || helpBesideText == null) return 0f;

            // The picture stays where the layout hung it; its rim runs two past it.
            RectTransform picture = helpPicture.rectTransform;
            float y = -picture.anchoredPosition.y + picture.rect.height + 2f + 10f;

            y = Stack(helpCaptionText.rectTransform, y, Preferred(helpCaptionText)) + 12f;

            if (helpTip != null && helpTip.activeSelf && helpTipText != null)
            {
                RectTransform tipText = helpTipText.rectTransform;
                float tip = -tipText.anchoredPosition.y + Preferred(helpTipText) + 14f;
                y = Stack((RectTransform)helpTip.transform, y, tip) + 20f;
            }

            return Stack(helpBesideText.rectTransform, y, Preferred(helpBesideText));
        }

        float StackCards()
        {
            float y = 0f;
            for (int i = 0; helpCards != null && i < helpCards.Length; i++)
            {
                GuideCard slot = helpCards[i];
                if (slot == null || slot.root == null || !slot.root.activeSelf) continue;

                // As tall as the caption runs or the art stands, whichever reaches further down.
                float height = 0f;
                if (slot.captionText != null)
                    height = -slot.captionText.rectTransform.anchoredPosition.y + Preferred(slot.captionText);
                if (slot.icon != null)
                    height = Mathf.Max(height, -slot.icon.rectTransform.anchoredPosition.y + slot.icon.rectTransform.rect.height);

                y = Stack((RectTransform)slot.root.transform, y, height + CardPad) + CardGap;
            }

            if (helpCardRow != null) Stack((RectTransform)helpCardRow.transform, 0f, Mathf.Max(0f, y - CardGap));
            y += 12f;

            if (helpLeftText != null) y = Stack(helpLeftText.rectTransform, y, Preferred(helpLeftText)) + 18f;
            if (helpRightText != null) y = Stack(helpRightText.rectTransform, y, Preferred(helpRightText));
            return y;
        }

        /// <summary>Centred under the art across a wide screen; beside it, read from the left, down a tall one.</summary>
        void AlignCards(bool tall)
        {
            if (helpCards == null) return;

            if (cardAlignment == null)
            {
                cardAlignment = new TextAlignmentOptions[helpCards.Length * 2];
                for (int i = 0; i < helpCards.Length; i++)
                {
                    if (helpCards[i] == null) continue;
                    if (helpCards[i].titleText != null) cardAlignment[i * 2] = helpCards[i].titleText.alignment;
                    if (helpCards[i].captionText != null) cardAlignment[i * 2 + 1] = helpCards[i].captionText.alignment;
                }
            }

            for (int i = 0; i < helpCards.Length; i++)
            {
                if (helpCards[i] == null) continue;
                if (helpCards[i].titleText != null)
                    helpCards[i].titleText.alignment = tall ? TextAlignmentOptions.TopLeft : cardAlignment[i * 2];
                if (helpCards[i].captionText != null)
                    helpCards[i].captionText.alignment = tall ? TextAlignmentOptions.TopLeft : cardAlignment[i * 2 + 1];
            }
        }

        /// <summary>
        /// Hangs a rect from its parent's top at the given depth and gives it the given height,
        /// returning where it ends. Everything the portrait guide stacks is pivoted at its top edge,
        /// which is what Place makes of a rect anchored there.
        /// </summary>
        static float Stack(RectTransform rect, float top, float height)
        {
            rect.anchoredPosition = new Vector2(rect.anchoredPosition.x, -top);
            rect.sizeDelta = new Vector2(rect.sizeDelta.x, height);
            return top + height;
        }

        static float Preferred(TMP_Text text)
        {
            return text.GetPreferredValues(text.text, text.rectTransform.rect.width, 0f).y;
        }

        Vector2 swipeFrom;
        bool swiping;

        /// <summary>
        /// A sideways swipe turns the page on a touch screen: left for the next, right for the one
        /// before. Up and down stay the page's own scroll, so only a swipe at least a centimetre
        /// long and twice as wide as it is tall counts. One that starts on a button is a press of
        /// that button, not a swipe - a short one along Next would otherwise turn two pages.
        /// </summary>
        void HandleGuideSwipe()
        {
            if (Input.touchCount == 0) return;

            Touch touch = Input.GetTouch(0);
            if (touch.phase == TouchPhase.Began)
            {
                swipeFrom = touch.position;
                swiping = !OverButton(touch.position);
                return;
            }

            if (touch.phase == TouchPhase.Canceled) swiping = false;
            if (touch.phase != TouchPhase.Ended || !swiping) return;
            swiping = false;

            Vector2 travel = touch.position - swipeFrom;
            float least = Screen.dpi > 0f ? Screen.dpi * 0.4f : Screen.width * 0.12f;
            if (Mathf.Abs(travel.x) < least || Mathf.Abs(travel.x) < Mathf.Abs(travel.y) * 2f) return;

            TurnPage(travel.x < 0f ? 1 : -1);
        }

        static readonly List<RaycastResult> swipeHits = new List<RaycastResult>();

        static bool OverButton(Vector2 screen)
        {
            if (EventSystem.current == null) return false;

            swipeHits.Clear();
            EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = screen }, swipeHits);
            return swipeHits.Count > 0 && swipeHits[0].gameObject.GetComponentInParent<Selectable>() != null;
        }

        /// <summary>Keys while the guide is up. It owns the keyboard - see <see cref="Update"/>.</summary>
        void HandleGuideKeys()
        {
            // Escape - a phone's back gesture, too - shuts the contents before the guide itself.
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                if (contentsOpen && LayoutVariants.IsPortrait) ShowPage(helpPage, false);
                else ShowHelp(false);
            }
            else if (Input.GetKeyDown(KeyCode.LeftArrow) || Input.GetKeyDown(KeyCode.UpArrow)
                     || Input.GetKeyDown(KeyCode.PageUp))
                TurnPage(-1);
            else if (Input.GetKeyDown(KeyCode.RightArrow) || Input.GetKeyDown(KeyCode.DownArrow)
                     || Input.GetKeyDown(KeyCode.PageDown))
                TurnPage(1);
            else if (Input.GetKeyDown(KeyCode.Home)) ShowPage(0, true);
            else if (Input.GetKeyDown(KeyCode.End)) ShowPage(GuidePageCount - 1, true);
        }

        static string Heading(string text)
        {
            return Ink.Loud(Ink.Warn, text) + "\n";
        }

        static string Key(string key)
        {
            return Ink.Loud(Ink.Keys, "[" + key + "]");
        }

        /// <summary>A card's key line, or nothing on a phone, which has no keys to name.</summary>
        static string KeyLine(bool touch, string keys)
        {
            return touch ? string.Empty : keys + "\n";
        }

        static GuideCardData Card(Sprite icon, bool glyph, string title, string caption)
        {
            return new GuideCardData { Icon = icon, Glyph = glyph, Title = title, Caption = caption };
        }

        /// <summary>Small counts in words, which read better in a sentence than digits do.</summary>
        static string Count(int n)
        {
            string[] words = { "no", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten" };
            return n >= 0 && n < words.Length ? words[n] : n.ToString();
        }

        static string Seconds(float seconds)
        {
            int whole = Mathf.RoundToInt(seconds);
            return Mathf.Approximately(seconds, whole) ? Count(whole) : seconds.ToString("0.#");
        }

        /// <summary>
        /// The classes the guide may mention. Counts to PublicCount, never to Count: the hidden
        /// class is found by typing his name, and a rules page listing him would be the secret
        /// printed on the menu.
        /// </summary>
        static IEnumerable<ClassDef> PublicClasses()
        {
            ClassDef[] all = ClassLibrary.All;
            for (int i = 0; i < ClassLibrary.PublicCount && i < all.Length; i++)
                yield return all[i];
        }

        /// <summary>Every public skill a test picks out, in the skill colour, joined as a list.</summary>
        static string SkillsWhere(System.Func<SkillDef, bool> test)
        {
            var names = new List<string>();
            foreach (ClassDef def in PublicClasses())
                for (int slot = 0; slot < def.SkillCount; slot++)
                {
                    SkillDef skill = def.SkillAt(slot);
                    if (skill != null && test(skill)) names.Add(Ink.Loud(Ink.Cool, skill.Name));
                }

            if (names.Count <= 1) return names.Count == 1 ? names[0] : string.Empty;
            return string.Join(", ", names.GetRange(0, names.Count - 1).ToArray()) + " and " + names[names.Count - 1];
        }

        /// <summary>The public classes passing <paramref name="test"/>, named and joined as a sentence wants them.</summary>
        static string ClassesWhere(System.Func<ClassDef, bool> test)
        {
            var names = new List<string>();
            foreach (ClassDef def in PublicClasses())
                if (test(def)) names.Add(Ink.Loud(Ink.Cool, def.Name));

            if (names.Count <= 1) return names.Count == 1 ? names[0] : string.Empty;
            return string.Join(", ", names.GetRange(0, names.Count - 1).ToArray()) + " or " + names[names.Count - 1];
        }

        /// <summary>The first public skill of a kind, with the class holding it, or null.</summary>
        static SkillDef FindSkill(SkillKind kind, out ClassDef owner)
        {
            foreach (ClassDef def in PublicClasses())
                for (int slot = 0; slot < def.SkillCount; slot++)
                {
                    SkillDef skill = def.SkillAt(slot);
                    if (skill == null || skill.Kind != kind) continue;
                    owner = def;
                    return skill;
                }

            owner = null;
            return null;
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

        // ---------------------------------------------------------------- pages

        GuidePage GoalPage()
        {
            var sb = new StringBuilder();
            sb.Append(Heading("A BATTLE ROYALE ON TILES"));
            sb.AppendLine("Up to " + Count(RoomCode.MaxPlayers) + " fighters muster on one field, each one of "
                          + Count(ClassLibrary.PublicCount) + " classes with its own weapon and skills. There "
                          + "are no teams: everyone else on the board is an enemy.");
            sb.AppendLine();
            // Kept short: this column holds about four sections of this length and no more, and
            // a fifth ran on under the page buttons.
            sb.Append(Heading("LAST ONE STANDING"));
            sb.AppendLine("The match ends when a single fighter is left alive. If the last blows fell "
                          + "everyone at once, whoever was hurt least is left standing.");
            sb.AppendLine();
            sb.Append(Heading("THE MIST CLOSES IN"));
            sb.AppendLine("Safe ground shrinks as the match goes on, and standing outside it costs health every "
                          + "turn - so everyone is driven toward the middle, and toward each other.");

            // Only while the Match object fields them: with relics switched off, the page must not
            // promise one.
            if (guideRules.relicEveryTurns > 0)
            {
                sb.AppendLine();
                sb.Append(Heading("RELICS"));
                sb.Append("Every " + Count(guideRules.relicEveryTurns) + " turns a relic rises on a tile "
                          + Ink.Bold("everyone is told about") + ", " + Count(guideRules.relicWarmTurns)
                          + " turns ahead. Stand on it as it ripens for "
                          + Ink.Loud(Ink.Good, "+" + guideRules.relicHeal) + " health, past your limit, and every "
                          + "skill ready - with the whole field knowing where to aim.");
            }

            return new GuidePage
            {
                Title = "The Goal",
                Picture = guideArt.battle,
                Caption = "A turn in full swing: every fighter's order lands at once.",
                Tip = "New here? " + Ink.Bold("A Turn") + " and " + Ink.Bold("Your Orders")
                      + " are all you need for a first match.",
                Beside = sb.ToString(),
            };
        }

        GuidePage HallPage()
        {
            var sb = new StringBuilder();
            sb.Append(Heading("PICK A FIGHTER"));
            // "Its sheet", not "the sheet beside it": on a tall screen the sheet is under the picker.
            sb.AppendLine("Choose a class on the main page. Its sheet lists its health, strength and "
                          + "sight, and every ability with its real numbers.");
            sb.AppendLine();
            sb.Append(Heading("ENTER THE HALL"));
            sb.AppendLine(Ink.Bold("Enter the Hall") + " seats you in the first public hall with room - up to "
                          + Count(RoomCode.MaxPlayers) + " fighters each. To play with friends, press "
                          + Ink.Bold("Create Private Room") + " and share the " + Count(RoomCode.Length)
                          + "-character code. They type it into the room code box and press "
                          + Ink.Bold("Join Room") + ".");
            sb.AppendLine();
            sb.Append(Heading("CALL THE MUSTER"));
            sb.Append("Anyone in the hall may start the match once two fighters are present. "
                      + Ink.Bold("Add a Bot") + " fills a seat with a computer fighter, so one player and one bot "
                      + "are enough. Arrive while a match is on and you watch until the next muster.");

            return new GuidePage
            {
                Title = "The Great Hall",
                Picture = guideArt.hall,
                Caption = "The Great Hall, where fighters gather before the muster.",
                Tip = "Try a few rounds against bots first. They fight by the same rules, and nobody minds "
                      + "you learning.",
                Beside = sb.ToString(),
            };
        }

        GuidePage TurnPage()
        {
            // The skills that are a way of moving, read off their kind, so the sentence names what a
            // player will actually find on the sheet and drops one that stops being a move.
            string travel = SkillsWhere(s => s.Kind == SkillKind.Dash || s.Kind == SkillKind.Teleport
                                             || s.Kind == SkillKind.Vanish || s.Kind == SkillKind.Charge);

            var sb = new StringBuilder();
            // Four sections, and this column holds no more: the first two used to be separate and
            // were folded together to make room for the blade's, which ran on under the page
            // buttons as a fifth. Look at the page after editing it - the text does not shrink.
            sb.Append(Heading("ONE ORDER, THEN EVERYONE AT ONCE"));
            sb.AppendLine("Each turn you have " + Seconds(guideRules.turnSeconds) + " seconds to pick an order and "
                          + "the tile to aim it at; give none and your fighter holds. Then every order resolves "
                          + "together: guards go up, fighters move, attacks and skills land, the mist bites.");
            sb.AppendLine();
            sb.Append(Heading("MOVES ALWAYS COME FIRST"));
            sb.AppendLine("Every fighter finishes moving before " + Ink.Bold("any attack or skill lands")
                          + (travel.Length > 0 ? " - " + travel + " included" : string.Empty)
                          + ". Step off a tile and the blow hits empty ground; step on and it hits you. "
                          + "A fighter who falls still lands their own blow.");

            // Named by who actually does it, read off the classes, so the sentence goes if no
            // class fights at arm's length and never lists one that does not - and goes with the
            // rule, if the Match object switches it off.
            string blades = ClassesWhere(d => d.CatchesRetreat);
            if (blades.Length > 0 && guideRules.partingBlowPercent > 0)
            {
                string share = guideRules.partingBlowPercent == 50
                    ? "half"
                    : guideRules.partingBlowPercent + "%";

                sb.AppendLine();
                sb.Append(Heading("A BLADE FOLLOWS"));
                sb.AppendLine("Walk out from under a blow struck at arm's length and it " + Ink.Bold("still "
                              + "catches you, for " + share) + ": step back from the " + blades + " and you are "
                              + "hurt less, not spared."
                              + (travel.Length > 0 ? " A skill that moves you gets clear." : string.Empty));
            }
            sb.AppendLine();
            sb.Append(Heading("TWO FIGHTERS, ONE TILE"));
            sb.Append("If both step into the same tile, the higher " + Ink.Bold("Strength") + " takes it and the "
                      + "other stays put. Equal Strength and neither moves. Strength never pushes anyone off "
                      + "a tile they stay on.");

            return new GuidePage
            {
                Title = "A Turn",
                Picture = guideArt.turn,
                Caption = "Your fighter wears the gold ring. Pick Move and the tiles it can reach light up.",
                Tip = "Moves resolve before attacks and skills. Step off a tile and whatever was aimed at it "
                      + "lands on empty ground.",
                Beside = sb.ToString(),
            };
        }

        GuidePage OrdersPage()
        {
            // "One tile" only while it is true of every class; the sentence would lie the moment one
            // class walked further, so then it points at the sheet instead.
            int step = -1;
            foreach (ClassDef def in PublicClasses())
                step = step < 0 || step == def.MoveRange ? def.MoveRange : 0;
            string walk = step > 0
                ? "Step " + Count(step) + (step == 1 ? " tile" : " tiles") + ", in any of the eight directions."
                : "Walk, in any of the eight directions. How far is on your class's sheet.";

            // On a phone the page talks about taps, and the cards lose the keys a phone does not have.
            // Wording follows the device, as BattleHUD's does; the layout follows the screen's shape.
            bool touch = BattleHUD.TouchFirst;

            var left = new StringBuilder();
            left.Append(Heading("AIMING"));
            left.AppendLine(touch
                ? "Pick an order, then tap a tile to aim at it. The tiles you may choose light up, a dotted "
                  + "line runs to the one you are aiming at, and the inspector shows what is there. Tap the "
                  + "same tile again to commit - or press, drag the aim where you want it, and lift."
                : "Pick an order, then its tile: click the tile, or steer the cursor with the arrow "
                  + "keys and press " + Key("Enter") + ". The tiles you may choose light up, and a "
                  + "dotted line runs to the one you are pointing at.");
            left.AppendLine();
            left.Append(Heading("CHANGING YOUR MIND"));
            left.Append(touch
                ? "Until that second tap the aim is only a look - tap another tile to move it. Mid-drag, "
                  + "drag off the board and lift to drop the order. A committed order stays in until you "
                  + "pick a different one."
                : Key("Esc") + " drops an aim you have not committed. A committed order stays in until "
                  + "you pick a different one.");

            var right = new StringBuilder();
            right.Append(Heading("RANGE"));
            right.AppendLine("Reach is counted in steps, and every second diagonal step counts as two - so a long "
                             + "reach is a rough circle rather than a square.");
            right.AppendLine();
            right.Append(Heading("SKILLS"));
            right.Append((touch
                             ? "Tap a skill and the inspector shows its reach, damage and area before you aim it. A "
                             : "Point at a skill in your panel to see its reach, damage and area before you use it. A ")
                         + "number over its picture counts the turns until it is ready again.");

            return new GuidePage
            {
                Title = "Your Orders",
                Cards = new[]
                {
                    Card(guideArt.move, true, "Move", KeyLine(touch, Key("Q")) + walk
                         + Ink.Tint(Ink.Mute, " Always before any attack.")),
                    Card(guideArt.attack, true, "Attack", KeyLine(touch, Key("W")) + "Strike a tile within reach of your weapon."),
                    Card(guideArt.skill, true, "Skills", KeyLine(touch, Key("E") + " " + Key("R"))
                         + "Your class's own abilities. Each needs turns to recover after use."),
                    Card(guideArt.hold, true, "Hold", KeyLine(touch, Key("Space")) + "Stand fast and recover "
                         + Ink.Loud(Ink.Good, guideRules.holdHeal.ToString()) + " health, if nothing hits you."),
                },
                Left = left.ToString(),
                Right = right.ToString(),
            };
        }

        GuidePage FightersPage()
        {
            var cards = new List<GuideCardData>();
            foreach (ClassDef def in PublicClasses())
            {
                var caption = new StringBuilder();
                caption.AppendLine(Ink.Loud(Ink.Good, def.MaxHp.ToString()) + Ink.Tint(Ink.Mute, " health   ")
                                   + Ink.Loud(Ink.Warn, def.Strength.ToString()) + Ink.Tint(Ink.Mute, " str   ")
                                   + Ink.Loud(Ink.Cool, def.Vision.ToString()) + Ink.Tint(Ink.Mute, " sight"));
                caption.AppendLine(Ink.Tint(Ink.Mute, "Attack ") + Ink.Loud(Ink.Bad, def.AttackDamage.ToString())
                                   + Ink.Tint(Ink.Mute, " at range ") + Ink.Loud(Ink.Cool, def.AttackRange.ToString()));

                var skills = new List<string>();
                for (int slot = 0; slot < def.SkillCount; slot++)
                    skills.Add(Ink.Loud(Ink.Cool, def.SkillAt(slot).Name));
                caption.Append(string.Join(Ink.Tint(Ink.Mute, "  -  "), skills.ToArray()));

                if (def.Passive != PassiveKind.None)
                    caption.Append("\n" + Ink.Loud(Ink.Good, def.PassiveName) + Ink.Tint(Ink.Mute, " passive"));

                cards.Add(Card(def.Icon, false, def.Name, caption.ToString()));
            }

            var left = new StringBuilder();
            left.Append(Heading("HEALTH, STRENGTH, SIGHT"));
            left.Append(Ink.Bold("Health") + " is the damage you can take before you fall. " + Ink.Bold("Strength")
                        + " decides who wins a tile two fighters step into - and nothing else. " + Ink.Bold("Sight")
                        + " is how many tiles you can see, though woods and crags still block the view.");

            var right = new StringBuilder();
            right.Append(Heading("READ THE SHEET"));
            right.Append("Pick a class on the main page and its sheet shows every ability in full: damage, reach, "
                         + "area, and how many turns it needs to recover. Reach, toughness and sight are traded "
                         + "against each other. There is no best class, only a plan.");

            return new GuidePage
            {
                Title = "The Fighters",
                Cards = cards.ToArray(),
                Left = left.ToString(),
                Right = right.ToString(),
            };
        }

        GuidePage TerrainPage()
        {
            TerrainType[] kinds = { TerrainType.Plain, TerrainType.Forest, TerrainType.Ruins, TerrainType.Water, TerrainType.Rock };
            var cards = new GuideCardData[kinds.Length];
            for (int i = 0; i < kinds.Length; i++)
            {
                Sprite tile = guideArt.terrain != null && (int)kinds[i] < guideArt.terrain.Length
                    ? guideArt.terrain[(int)kinds[i]] : null;
                cards[i] = Card(tile, false, TerrainLibrary.Name(kinds[i]), TerrainLibrary.Traits(kinds[i]));
            }

            var left = new StringBuilder();
            // Every battlefield the generator can grow, by the names it gives them, so a sixth
            // added there is a sixth named here.
            var fields = new List<string>();
            for (int theme = 0; theme < BattleMap.ThemeCount; theme++)
                fields.Add(Ink.Loud(Ink.Warn, BattleMap.ThemeName((MapTheme)theme)));

            left.Append(Heading("EVERY FIELD IS DIFFERENT"));
            left.AppendLine("Each match is fought over one of " + Count(BattleMap.ThemeCount) + " kinds of country - "
                            + string.Join(", ", fields.GetRange(0, fields.Count - 1).ToArray()) + " or "
                            + fields[fields.Count - 1] + " - laid out afresh from these kinds of ground. Nobody "
                            + "can cross a crag or water, but any ground you can stand on, you can walk to.");
            left.AppendLine();
            left.Append(Heading("HIDING IN THE WOODS"));
            left.Append("Woods block the view through them, and an enemy standing in the woods is drawn faded "
                        + "even when you can see the tile.");

            var right = new StringBuilder();
            right.Append(Heading("READ THE TILE FIRST"));
            right.Append((BattleHUD.TouchFirst
                             ? "Tap any tile and the tile inspector "
                             : "Point at any tile - or move the cursor onto it - and the tile inspector ")
                         + "names the ground, lists these rules, and says who is standing there and "
                         + "how many tiles away it is.");

            return new GuidePage
            {
                Title = "Terrain",
                Cards = cards,
                Left = left.ToString(),
                Right = right.ToString(),
            };
        }

        GuidePage CoverPage()
        {
            var sb = new StringBuilder();
            sb.Append(Heading("COVER STOPS SHOTS"));
            sb.AppendLine("Every tile a shot passes over adds its cover, and so does the tile it lands on:");
            sb.AppendLine(CoverLine());
            sb.AppendLine("The total comes off the damage. At " + Ink.Loud(Ink.Bad, "100%") + " the shot never arrives.");
            sb.AppendLine();
            sb.Append(Heading("YOUR OWN TILE NEVER COUNTS"));
            sb.AppendLine("Cover is what stands between you and the shooter, not what you stand in. At arm's "
                          + "length nothing is between, so only the target's own tile counts.");

            // Read off the skills rather than named here, so a skill that stops piercing cover drops
            // out of the sentence instead of being wrongly promised.
            string ignoring = SkillsWhere(s => s.Damage > 0 && s.Cover == CoverRule.Ignored);
            string above = SkillsWhere(s => s.Damage > 0 && s.Cover == CoverRule.FromAbove);
            if (ignoring.Length > 0 || above.Length > 0)
            {
                sb.AppendLine();
                sb.Append(Heading("SOME BLOWS IGNORE IT"));
                if (ignoring.Length > 0) sb.Append(ignoring + " pays cover no attention at all. ");
                if (above.Length > 0)
                    sb.Append(above + " fall from above, so only cover on the tile they land on counts.");
                sb.AppendLine();
            }

            sb.AppendLine();
            sb.Append(Heading("SEE IT BEFORE YOU SHOOT"));
            sb.Append("While you aim, the target tile shows what cover will take off - or "
                      + Ink.Loud(Ink.Bad, "blocked") + " if the shot cannot get there.");

            return new GuidePage
            {
                Title = "Cover",
                Picture = guideArt.cover,
                Caption = "Aiming through woods at an enemy in the ruins: both tiles take their share.",
                Tip = "Behind woods or ruins you are a poor target. Beside an enemy, only the tile you stand on "
                      + "still helps.",
                Beside = sb.ToString(),
            };
        }

        GuidePage SightPage()
        {
            var sb = new StringBuilder();
            sb.Append(Heading("YOU SEE WHAT YOUR FIGHTER SEES"));
            sb.AppendLine("Your view reaches as many tiles as your Sight, and woods and crags block it. Ground "
                          + "you have seen stays on the map, dimmed, but fighters are shown only while you can "
                          + "actually see them.");
            sb.AppendLine();
            sb.Append(Heading("SHOOTING BLIND"));
            sb.AppendLine("You may still aim at ground you cannot see. Whether the blow found anyone, nothing "
                          + "will tell you.");

            ClassDef scoutOwner, hideOwner;
            SkillDef scout = FindSkill(SkillKind.Scout, out scoutOwner);
            SkillDef hide = FindSkill(SkillKind.Vanish, out hideOwner);
            if (scout != null || hide != null)
            {
                sb.AppendLine();
                sb.Append(Heading("EYES ELSEWHERE"));
                if (scout != null)
                    sb.Append("The " + scoutOwner.Name + "'s " + Ink.Loud(Ink.Cool, scout.Name)
                              + " watches everything within " + Count(scout.Radius) + " tiles of where it lands. ");
                if (hide != null)
                    sb.Append("The " + hideOwner.Name + "'s " + Ink.Loud(Ink.Cool, hide.Name)
                              + " works the other way: a hidden fighter is not drawn at all, even out in the "
                              + "open beside you, until they strike or are struck.");
                sb.AppendLine();
            }

            sb.AppendLine();
            sb.Append(Heading("THE LOG KEEPS SECRETS TOO"));
            sb.Append("The battle log reports only what you could have seen, and names only who you could see.");

            return new GuidePage
            {
                Title = "Sight and Fog",
                Picture = guideArt.fog,
                Caption = "The woods throw a blind spot behind them - but a scouting bird can see into it.",
                Tip = "If you cannot see a tile, assume someone is standing on it.",
                Beside = sb.ToString(),
            };
        }

        GuidePage MistPage()
        {
            int every = Mathf.Max(1, guideRules.mistEveryTurns);
            bool oneTile = guideRules.finalMistRadius <= 0;

            var sb = new StringBuilder();
            sb.Append(Heading("SAFE GROUND SHRINKS"));
            sb.AppendLine("Every " + (every == 1 ? "turn" : Count(every) + " turns") + " the safe circle closes "
                          + "in by a tile, until " + (oneTile
                              ? "only " + Ink.Bold("the single tile") + " at its centre is left."
                              : "it reaches a radius of " + Count(guideRules.finalMistRadius) + "."));
            sb.AppendLine();
            sb.Append(Heading("THE MIST HURTS"));
            sb.AppendLine("Ending a turn in the mist costs " + Ink.Loud(Ink.Bad, guideRules.mistDamage.ToString())
                          + " health, and a little more the longer the match runs. It adds up fast.");
            sb.AppendLine();
            sb.Append(Heading("READ THE WARNING"));
            sb.AppendLine("Ground already lost is burnt dark red. The turn before the circle shrinks, the ground "
                          + "about to go is outlined in blinking red. The top bar shows the safe radius, and "
                          + "says " + Ink.Bold("final") + " once it stops.");
            sb.AppendLine();
            sb.Append(Heading(oneTile ? "THE LAST TILE" : "THE LAST CIRCLE"));
            sb.Append(oneTile
                ? "One tile holds one fighter. At the very end, whoever holds the centre is safe and "
                  + "everyone else withers - so the last fight is for that one square."
                : "The last circle is small, and everyone left is standing in it. The endgame is a fight "
                  + "for that ground.");

            return new GuidePage
            {
                Title = "The Mist",
                Picture = guideArt.mist,
                Caption = "The mist has burnt the edges red. The outlined band goes next turn.",
                Tip = "Head for the middle early. Arrive late and you fight your way in past whoever got "
                      + "there first.",
                Beside = sb.ToString(),
            };
        }

        GuidePage ControlsPage()
        {
            if (BattleHUD.TouchFirst) return TouchControlsPage();

            string lobby = Key("1") + Ink.Tint(Ink.Mute, " to ") + Key(ClassLibrary.PublicCount.ToString())
                           + Ink.Tint(Ink.Mute, " pick a class\n") + Key("Enter") + Ink.Tint(Ink.Mute, " enter the hall");
            // Only where quitting is possible - a browser tab cannot close itself. See AppExit.
            if (AppExit.Supported) lobby += "\n" + Key("Esc") + Ink.Tint(Ink.Mute, " quit");

            var left = new StringBuilder();
            left.Append(Heading("MOUSE AND TOUCH"));
            left.Append("Every key has a button. Click an order, then its tile, and point at a tile to inspect it "
                        + "before you commit. A " + Ink.Bold("Leave") + " button stays in the top-right corner "
                        + "throughout a battle.");

            var right = new StringBuilder();
            right.Append(Heading("THIS GUIDE"));
            right.Append("The arrow keys turn its pages and " + Key("Esc") + " closes it. It is always one click "
                         + "away, under " + Ink.Bold("How to Play") + " on the main page.");

            return new GuidePage
            {
                Title = "Controls",
                Cards = new[]
                {
                    Card(guideArt.skill, true, "Main Page", lobby),
                    Card(guideArt.players, true, "Great Hall", Key("Enter") + Ink.Tint(Ink.Mute, " call the muster\n")
                         + Key("+") + " " + Key("-") + Ink.Tint(Ink.Mute, " add or remove a bot\n")
                         + Key("Esc") + Ink.Tint(Ink.Mute, " leave")),
                    Card(guideArt.attack, true, "Orders", Key("Q") + Ink.Tint(Ink.Mute, " move   ")
                         + Key("W") + Ink.Tint(Ink.Mute, " attack\n") + Key("E") + " " + Key("R")
                         + Ink.Tint(Ink.Mute, " skills\n") + Key("Space") + Ink.Tint(Ink.Mute, " hold")),
                    Card(guideArt.range, true, "Aiming", Key("Arrows") + Ink.Tint(Ink.Mute, " move the cursor\n")
                         + Key("Enter") + Ink.Tint(Ink.Mute, " commit\n") + Key("Esc") + Ink.Tint(Ink.Mute, " back out")),
                    Card(guideArt.clock, true, "After a Match", Key("Enter") + Ink.Tint(Ink.Mute, " fight again\n")
                         + Key("Esc") + Ink.Tint(Ink.Mute, " leave the room")),
                },
                Left = left.ToString(),
                Right = right.ToString(),
            };
        }

        /// <summary>
        /// The Controls page on a phone. A page of keys a phone does not have would be the one page
        /// of the guide with nothing in it for the reader, so it teaches the taps instead - the two
        /// that aim above all, since one tap that only looks is the thing no other game taught them.
        /// </summary>
        GuidePage TouchControlsPage()
        {
            var left = new StringBuilder();
            left.Append(Heading("NO KEYBOARD NEEDED"));
            left.Append("Everything is a tap. A " + Ink.Bold("Leave") + " button stays in the top-right corner "
                        + "throughout a battle, and when a match ends, fighting again and leaving are buttons too.");

            var right = new StringBuilder();
            right.Append(Heading("THIS GUIDE"));
            right.Append("Swipe sideways, or use " + Ink.Bold("Previous") + " and " + Ink.Bold("Next")
                         + ", to turn its pages, and " + Ink.Bold("Contents") + " to jump straight to one. "
                         + Ink.Bold("Back") + " closes it, and so does your phone's own back.");

            return new GuidePage
            {
                Title = "Controls",
                Cards = new[]
                {
                    Card(guideArt.attack, true, "Orders",
                        "Tap Move, Attack, a skill or Hold on the bar along the bottom."),
                    Card(guideArt.range, true, "Aiming",
                        "Tap a tile to aim, and " + Ink.Bold("tap it again") + " to commit. Or "
                        + Ink.Bold("drag") + " the aim and lift to commit - lift off the board to cancel."),
                    Card(guideArt.skill, true, "Reading",
                        "Tap a tile, a skill or your passive and the inspector describes it."),
                    Card(guideArt.clock, true, "The Log",
                        "Log opens the battle log over the board. Close, or Log again, shuts it."),
                },
                Left = left.ToString(),
                Right = right.ToString(),
            };
        }

        /// <summary>Remembered as it is typed, so a name survives a crash or an alt-F4.</summary>
        void OnNameTyped(string value)
        {
            CharacterChoice.PlayerName = CharacterChoice.Sanitise(value);

            // A phone has no keyboard outside a text field, so there the word works as a name. Only
            // there: a keyboard can type it anywhere on the page, which is the secret as it was meant.
            // Only as it is typed, too - a name remembered from last time is not a summons - and only
            // ever towards him, so backspacing to a real name keeps him picked.
            if (BattleHUD.TouchFirst
                && string.Equals(value.Trim(), SecretWord, System.StringComparison.OrdinalIgnoreCase))
                RevealSecret();
        }

        void Update()
        {
            UpdateStatTip();

            // The rules overlay owns the keyboard while it is up. Escape backs out of it rather
            // than out of the game - quitting the whole game because someone finished reading is
            // the sort of thing you only do to a player once.
            if (helpPanel != null && helpPanel.activeSelf)
            {
                HandleGuideSwipe();
                HandleGuideKeys();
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

            if (Input.touchCount > 0) touched = true;
            int over = touched ? TappedStat() : StatAt(Input.mousePosition);

            statTip.SetActive(over >= 0);
            if (over < 0) return;

            statTipText.text = Ink.Bold(StatNames[over]) + Ink.Tint(Ink.Mute, "\n" + StatTip(over));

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

        int StatAt(Vector2 screen)
        {
            // A stat scrolled out of the sheet's body is still there to hit-test, under the header
            // or past the frame's foot. Only what can be seen can be asked about.
            if (sheetScroll != null && sheetScroll.viewport != null
                && !RectTransformUtility.RectangleContainsScreenPoint(sheetScroll.viewport, screen, null))
                return -1;

            for (int i = 0; i < statHitboxes.Length && i < StatNames.Length; i++)
                if (statHitboxes[i] != null
                    && RectTransformUtility.RectangleContainsScreenPoint(statHitboxes[i], screen, null))
                    return i;
            return -1;
        }

        /// <summary>Set by the first touch. From then on the tip answers taps, not the pointer.</summary>
        bool touched;

        /// <summary>The stat a finger last tapped, or -1 once it tapped anything else.</summary>
        int tappedStat = -1;
        Vector2 touchFrom;

        /// <summary>
        /// A finger has no hover, and the pointer a touch screen reports is wherever the last finger
        /// lifted - after a scroll that is any old stat, which then explained itself unasked. So on
        /// a touch screen a tap on a stat raises its tip and keeps it up, the next tap anywhere
        /// else puts it away, and a drag is the page scrolling rather than a question.
        /// </summary>
        int TappedStat()
        {
            if (Input.touchCount == 0) return tappedStat;

            Touch touch = Input.GetTouch(0);
            float slop = EventSystem.current != null ? EventSystem.current.pixelDragThreshold : 10f;
            bool dragged = (touch.position - touchFrom).sqrMagnitude > slop * slop;

            if (touch.phase == TouchPhase.Began) touchFrom = touch.position;
            else if (touch.phase == TouchPhase.Moved && dragged) tappedStat = -1;
            else if (touch.phase == TouchPhase.Ended) tappedStat = dragged ? -1 : StatAt(touch.position);
            return tappedStat;
        }

        static readonly string[] StatNames = { "Health", "Strength", "Sight" };

        /// <summary>
        /// What each stat means. Health quotes the heal for holding, which lives on the Match object
        /// and reaches the lobby the way the guide's numbers do - see <see cref="guideRules"/>.
        /// </summary>
        string StatTip(int stat)
        {
            switch (stat)
            {
                case 0:
                    return "Damage you can take before you fall. Holding your ground recovers "
                           + guideRules.holdHeal + " a turn.";
                case 1:
                    return "Who wins a tile two fighters step into. Higher takes it; equal and neither moves.";
                default:
                    return "How far you see. Woods and crags block line of sight, so reach without vision is wasted.";
            }
        }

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
            FitSheet();

            // A new class is read from its name down, not from wherever the last one was scrolled to.
            if (sheetScroll != null && sheetScroll.content != null)
            {
                sheetScroll.StopMovement();
                sheetScroll.content.anchoredPosition = new Vector2(sheetScroll.content.anchoredPosition.x, 0f);
            }
        }

        // ---- the sheet on a tall screen

        /// <summary>
        /// The sheet's parts and where the portrait layout placed each, taken at the first fit after
        /// a switch. Every fit starts from these, so fitting a second class does not pile its
        /// offsets on top of the first's.
        /// </summary>
        RectTransform[] sheetParts;
        Vector2[] sheetPlaced;

        const float AbilityGap = 12f;
        const float SheetFoot = 12f;

        /// <summary>
        /// On a tall screen the sheet's body is sized to the class in it, and scrolls in the frame
        /// by that. Rows sized for the wordiest skill spread the Knight's three one-liners down a
        /// screen and a half, then ended on a row of nothing. So the blurb takes the lines it
        /// needs, everything under it moves down by as much, each ability takes its own text's
        /// height, and the body ends under the last of them. A wide screen keeps its fixed rows.
        ///
        /// Only what the portrait layout placed is moved - Rebuild Portrait Layout places every
        /// part this touches, the body included - because LayoutVariants putting those back is what
        /// undoes this on a switch to landscape.
        /// </summary>
        void FitSheet()
        {
            if (!LayoutVariants.IsPortrait || sheetScroll == null || blurbText == null || abilityRows == null) return;

            RectTransform body = sheetScroll.content;
            if (body == null) return;

            if (sheetParts == null)
            {
                sheetParts = new RectTransform[body.childCount];
                sheetPlaced = new Vector2[sheetParts.Length];
                for (int i = 0; i < sheetParts.Length; i++)
                {
                    sheetParts[i] = (RectTransform)body.GetChild(i);
                    sheetPlaced[i] = sheetParts[i].anchoredPosition;
                }
            }

            RectTransform blurb = blurbText.rectTransform;
            float extra = Mathf.Max(0f,
                blurbText.GetPreferredValues(blurbText.text, blurb.rect.width, 0f).y - blurb.rect.height);

            // Everything hung from the sheet's top below the blurb's own top: the stats, the rules,
            // the ability heading and rows. The tip places itself over whichever stat it explains.
            float firstRow = 0f;
            for (int i = 0; i < sheetParts.Length; i++)
            {
                RectTransform part = sheetParts[i];
                if (part == blurb || part.gameObject == statTip || part.anchorMin.y < 1f) continue;
                if (sheetPlaced[i].y >= PlacedY(blurb)) continue;

                part.anchoredPosition = sheetPlaced[i] - new Vector2(0f, extra);
                if (abilityRows.Length > 0 && abilityRows[0] != null && abilityRows[0].root == part.gameObject)
                    firstRow = sheetPlaced[i].y - extra;
            }

            float top = -firstRow;
            for (int i = 0; i < abilityRows.Length; i++)
            {
                AbilityRow row = abilityRows[i];
                if (row == null || row.root == null || !row.root.activeSelf) continue;

                var rect = (RectTransform)row.root.transform;
                rect.anchoredPosition = new Vector2(rect.anchoredPosition.x, -top);

                // The detail hangs from the row's top under the name; the row is as tall as the
                // detail is long, or as the icon if that is longer.
                float height = 0f;
                if (row.detailText != null)
                {
                    RectTransform detail = row.detailText.rectTransform;
                    height = -detail.anchoredPosition.y
                             + row.detailText.GetPreferredValues(row.detailText.text, detail.rect.width, 0f).y;
                }
                if (row.icon != null)
                    height = Mathf.Max(height, -row.icon.rectTransform.anchoredPosition.y + row.icon.rectTransform.rect.height);

                top += height + AbilityGap;
            }

            body.sizeDelta = new Vector2(body.sizeDelta.x, top - AbilityGap + SheetFoot);
        }

        float PlacedY(RectTransform part)
        {
            for (int i = 0; i < sheetParts.Length; i++)
                if (sheetParts[i] == part) return sheetPlaced[i].y;
            return part.anchoredPosition.y;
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

            row = Write(row, attackIcon, "Attack", AbilityRole.Attack, 0, AttackText(def, guideRules.partingBlowPercent));

            for (int slot = 0; slot < def.SkillCount; slot++)
            {
                SkillDef skill = def.SkillAt(slot);
                row = Write(row, skill.Icon, skill.Name, AbilityRole.Active, skill.Cooldown, SkillText(skill));
            }

            if (def.Passive != PassiveKind.None)
                row = Write(row, def.PassiveIcon != null ? def.PassiveIcon : passiveIcon,
                    def.PassiveName, AbilityRole.Passive, 0, def.PassiveText());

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

        static string AttackText(ClassDef def, int partingPercent)
        {
            string numbers = Ink.Loud(Ink.Bad, def.AttackDamage.ToString()) + " damage at range "
                             + Ink.Loud(Ink.Cool, def.AttackRange.ToString());

            // What the attack does besides its numbers, from the rule rather than typed here.
            string parting = def.PartingClause(partingPercent);
            return parting.Length > 0 ? numbers + "\n" + Ink.Tint(Ink.Mute, parting) : numbers;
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
