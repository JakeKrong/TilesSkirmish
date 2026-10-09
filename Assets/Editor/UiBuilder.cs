using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Rebuilds the parts of Lobby.unity and Game.unity that are easier to describe as code than to
/// maintain as five thousand lines of hand-dragged YAML.
///
/// The scenes were generated once, long ago, and the generator that made them is gone - so every
/// layout change since has been manual. This puts the UI back under version control as *intent*
/// rather than as coordinates: what a panel is for, not where a designer last dropped it.
///
/// Every routine here is idempotent find-or-create. It looks each child up by name, creates it only
/// if it is absent, and then sets its properties. Re-running is always safe, and anything you add by
/// hand that this file does not know about is left alone.
/// </summary>
public static partial class UiBuilder
{
    const string LobbyScene = "Assets/Scenes/Lobby.unity";
    const string GameScene = "Assets/Scenes/Game.unity";

    /// <summary>Frames in the scouting bird's wingbeat, as painted by the setup script.</summary>
    const int BirdFrames = 3;

    const string DisplayFontPath = "Assets/Fonts/Cinzel SDF.asset";
    const string BodyFontPath = "Assets/Fonts/Alegreya SDF.asset";

    /// <summary>
    /// Point sizes do not carry across a typeface change. Alegreya's x-height is 46.7% of its em
    /// against LiberationSans' 52.3%, so the same number renders visibly smaller - the first
    /// specimen at the old sizes was noticeably too small to read. 52.3/46.7 is the correction.
    /// </summary>
    const float BodyScale = 1.12f;

    /// <summary>Cinzel's cap height is 70.0% against LiberationSans' 68.6% - near enough 1:1.</summary>
    const float DisplayScale = 1.00f;

    /// <summary>
    /// Alegreya sets on 136% line height against LiberationSans' 115%. Left alone, every wrapped
    /// block - the battle log, skill text, the tile inspector - would grow by a third on top of the
    /// size bump. TMP's lineSpacing is a percentage of font size, so a negative value pulls it back.
    /// </summary>
    const float BodyLineSpacing = -10f;

    /// <summary>
    /// Objects that carry the display face. Everything else is body text.
    ///
    /// Keyed on name because that is what survives the component swap - a Text is destroyed and a
    /// TextMeshProUGUI put in its place, so nothing about the old component can be used to decide.
    /// "Title" covers both the lobby's masthead and each panel's header strip; "Label" is the text
    /// inside a button.
    /// </summary>
    static readonly HashSet<string> DisplayFaceObjects = new HashSet<string>
    {
        "Title", "Label", "Heading", "Subtitle",
        "ClassLabel0", "ClassLabel1", "ClassLabel2", "ClassLabel3",
    };

    [MenuItem("TilesSkirmish/Convert UI to TextMeshPro")]
    public static void ConvertUiToTextMeshPro()
    {
        int converted = ConvertScene(LobbyScene) + ConvertScene(GameScene);
        Debug.Log("Converted " + converted + " labels to TextMeshPro across both scenes.");

        RewireLobby();
        RewireHud();
    }

    // ================================================================ rewiring
    //
    // Retyping a serialized field from Text to TMP_Text drops whatever the scene had in it - Unity
    // keeps the stored fileID but refuses the type, so the field reads null. Only the fields whose
    // type actually changed are reconnected here; Buttons, Images and RectTransforms kept theirs and
    // are deliberately left alone rather than re-pointed on the strength of a path string.

    [MenuItem("TilesSkirmish/Rewire UI References")]
    public static void RewireUiReferences()
    {
        RewireLobby();
        RewireHud();
    }

    // ================================================================ the lobby's character sheet

    const int AbilityRows = 4;

    /// <summary>
    /// Rebuilds the lobby into two columns and puts a full-height character sheet on the right.
    ///
    /// The old single-column stack had no room for this: between the blurb and the name field there
    /// were about 208 vertical pixels, and four ability rows need more than twice that. But the
    /// canvas is 1280 wide and the content only ever spanned 780 of it, so the space was there all
    /// along - sideways. Picking it up is what makes the sheet possible without shrinking anything.
    /// </summary>
    [MenuItem("TilesSkirmish/Rebuild Lobby Layout")]
    public static void RebuildLobbyLayout()
    {
        Scene scene = EditorSceneManager.OpenScene(LobbyScene, OpenSceneMode.Single);
        Transform canvas = FindCanvas(scene);
        var lobby = FindBehaviour<TilesSkirmish.LobbyUI>(scene);
        if (canvas == null || lobby == null) { Debug.LogError("Lobby scene is not as expected."); return; }

        var display = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(DisplayFontPath);
        var body = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(BodyFontPath);

        const float leftX = -318f;    // centre of the picker column
        const float rightX = 322f;    // centre of the character sheet

        // ---- left column: title, picker, name, join
        Place(canvas, "Title", leftX, 296f, 620f, 66f);
        Place(canvas, "Subtitle", leftX, 246f, 620f, 26f);

        for (int i = 0; i < 4; i++)
        {
            float x = leftX - 187.5f + i * 125f;
            Place(canvas, "Class" + i, x, 150f, 112f, 112f);
            Place(canvas, "ClassLabel" + i, x, 74f, 125f, 26f);
        }

        Place(canvas, "NameField", leftX, -20f, 400f, 44f);
        Place(canvas, "JoinButton", leftX, -84f, 400f, 52f);
        RoomRow(canvas, leftX);
        Place(canvas, "Status", leftX, -198f, 620f, 44f);

        // Owned by Rebuild How To Play, but it sits under the status line, so it moves when the
        // column above it grows. Only moved, never created: an empty rect named HelpButton would
        // make that routine skip cloning the real button.
        if (canvas.Find("HelpButton") != null) Place(canvas, "HelpButton", leftX, HelpButtonY, 400f, 44f);

        LobbyButtons(canvas, lobby);

        // The old two-panel split is what the sheet replaces, and the blurb moves inside it. Left in
        // place they would keep drawing their stale contents behind the new column.
        Remove(canvas, "StatPanel");
        Remove(canvas, "SkillPanel");
        Remove(canvas, "Blurb");

        // ---- right column: the sheet
        RectTransform sheet = Place(canvas, "SheetPanel", rightX, 24f, 588f, 606f);
        Panel(sheet, canvas);

        Transform sheetT = sheet.transform;
        var topLeft = new Vector2(0f, 1f);
        var topStretch = new Vector2(1f, 1f);

        RectTransform header = Place(sheetT, "Header", 0f, -3f, -6f, 34f, topLeft, topStretch);
        HeaderStrip(header, sheetT);
        RectTransform headerTitle = Place(header.transform, "Title", 14f, 0f, 300f, 22f,
            new Vector2(0f, 0.5f), new Vector2(0f, 0.5f));
        Label(headerTitle, display, 14, "CHARACTER", TextAlignmentOptions.Left, new Color(0.74f, 0.71f, 0.66f));

        // Every y below is the distance from the top of the sheet's scrolling body - the header's
        // bottom, SheetBodyTop down the panel - to that item's own top edge, and every x the
        // distance in from its left edge. That only reads correctly because Place matches pivot
        // to anchor.
        Transform bodyT = SheetBody(sheet);

        RectTransform name = Place(bodyT, "SheetName", 22f, -6f, 420f, 40f, topLeft, topLeft);
        Label(name, display, 30, "Knight", TextAlignmentOptions.TopLeft, new Color(0.94f, 0.91f, 0.85f));

        RectTransform blurb = Place(bodyT, "SheetBlurb", 22f, -48f, 544f, 46f, topLeft, topLeft);
        Label(blurb, body, 18, "", TextAlignmentOptions.TopLeft, new Color(0.63f, 0.62f, 0.59f));

        Rule(bodyT, canvas, "StatRule", -104f);

        string[] statNames = { "Health", "Strength", "Sight" };
        string[] statIcons = { "icon_hp", "icon_strength", "icon_sight" };
        for (int i = 0; i < 3; i++)
        {
            float x = 26f + i * 186f;
            RectTransform icon = Place(bodyT, "StatIcon" + i, x, -120f, 26f, 26f, topLeft, topLeft);
            Sprite(icon, canvas, statIcons[i]);

            RectTransform label = Place(bodyT, "StatName" + i, x + 34f, -118f, 130f, 20f, topLeft, topLeft);
            Label(label, body, 15, statNames[i], TextAlignmentOptions.TopLeft, new Color(0.58f, 0.57f, 0.54f));

            // Label only seeds an empty caption, so it will not repaint one that already reads
            // "Damage". These three are the builder's to own, so they are set outright.
            label.GetComponent<TMP_Text>().text = statNames[i];

            RectTransform value = Place(bodyT, "StatValue" + i, x + 34f, -140f, 130f, 32f, topLeft, topLeft);
            Label(value, body, 25, "", TextAlignmentOptions.TopLeft, Color.white);

            // One rectangle covering the icon, the name and the number, so pointing anywhere near
            // a stat explains it. Nothing is drawn - it exists only to be hit-tested.
            Place(bodyT, "StatHover" + i, x - 4f, -112f, 176f, 62f, topLeft, topLeft);
        }

        // On the panel, not in the body: it opens over the stat it explains and must not be
        // clipped by the scroll's edge, nor scroll away from under the pointer.
        StatTip(sheetT, canvas, body);
        sheetT.Find("StatTip").SetAsLastSibling();

        Rule(bodyT, canvas, "AbilityRule", -182f);

        RectTransform abilityHeading = Place(bodyT, "AbilityHeading", 22f, -194f, 300f, 20f, topLeft, topLeft);
        Label(abilityHeading, display, 13, "ABILITIES", TextAlignmentOptions.TopLeft, new Color(0.60f, 0.58f, 0.55f));

        for (int i = 0; i < AbilityRows; i++)
        {
            RectTransform row = Place(bodyT, "Ability" + i, 0f, -222f - i * 84f, -28f, 80f,
                topLeft, topStretch);

            RectTransform icon = Place(row.transform, "Icon", 8f, -6f, 44f, 44f, topLeft, topLeft);
            Sprite(icon, canvas, null);

            RectTransform title = Place(row.transform, "Name", 62f, -2f, 466f, 26f, topLeft, topLeft);
            Label(title, body, 19, "", TextAlignmentOptions.TopLeft, Color.white);

            // Three lines, not two: a skill gives its damage, range and area on a line of their own
            // before the description, and the longer descriptions still wrap once under that. The
            // box runs to the row pitch rather than the row's 80px, which is gap nothing drew in.
            RectTransform detail = Place(row.transform, "Detail", 62f, -26f, 472f, 58f, topLeft, topLeft);
            Label(detail, body, 15, "", TextAlignmentOptions.TopLeft, new Color(0.60f, 0.59f, 0.56f));
        }

        WireSheet(lobby, canvas);

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("Rebuilt the lobby layout.");
    }

    /// <summary>
    /// 22px clear of the Quit button's top edge, which sits 24px up from the bottom-left corner and
    /// shares this column's left edge.
    /// </summary>
    const float HelpButtonY = -250f;

    // The sheet's frame, and the body that scrolls inside it: under the header, and clear of the
    // frame's bottom border, which is drawn inside the rect.
    const float SheetHeight = 606f;
    const float SheetBodyTop = 40f;
    const float SheetBodyFoot = 12f;

    /// <summary>Path to the sheet's scrolling body, which every part of the sheet but its tip lives in.</summary>
    const string SheetBodyPath = "SheetPanel/SheetScroll/Viewport/Content/";

    /// <summary>
    /// The sheet's contents scroll inside its frame, so whatever the sheet grows to hold - and it is
    /// meant to grow - the frame stays where the layout put it. The header stays put above the
    /// scroll. On a wide screen the body is exactly as tall as the viewport, so it does not move
    /// until there is more to show; on a tall one LobbyUI.FitSheet sizes it to the class.
    ///
    /// The parts that used to hang straight off the panel are moved into the body first: Place
    /// finds by name under the parent it is given, and would otherwise build an empty twin of
    /// each one beside the original.
    /// </summary>
    static Transform SheetBody(RectTransform sheet)
    {
        RectTransform scroll = Place(sheet, "SheetScroll", 0f, (SheetBodyFoot - SheetBodyTop) * 0.5f,
            0f, -(SheetBodyTop + SheetBodyFoot), Vector2.zero, Vector2.one);
        RectTransform content = VerticalScroll(scroll, SheetHeight - SheetBodyTop - SheetBodyFoot);

        // No bounce: on a wide screen the body usually fits, and a frame that wobbles under the
        // mouse wheel with nothing to scroll looks broken.
        scroll.GetComponent<ScrollRect>().movementType = ScrollRect.MovementType.Clamped;

        var parts = new List<Transform>();
        foreach (Transform child in sheet)
            if (child != scroll && child.name != "Edge" && child.name != "Header" && child.name != "StatTip")
                parts.Add(child);
        foreach (Transform part in parts) part.SetParent(content, false);

        Transform header = sheet.Find("Header");
        if (header != null) scroll.SetSiblingIndex(header.GetSiblingIndex() + 1);
        return content;
    }

    /// <summary>
    /// The private-room row under the public join: a code field and one button whose caption
    /// LobbyUI switches between creating a room and joining the typed code.
    ///
    /// One button rather than two because the field already says which is meant - an empty field
    /// cannot be joined, and a typed code is never what you want to create. Both are clones of the
    /// controls above them, so they inherit the scene's styling rather than guessing at it.
    /// </summary>
    static void RoomRow(Transform canvas, float columnX)
    {
        Transform name = canvas.Find("NameField");
        Transform join = canvas.Find("JoinButton");
        if (name == null || join == null) { Debug.LogError("No NameField / JoinButton to clone the room row from."); return; }

        if (canvas.Find("CodeField") == null) Object.Instantiate(name.gameObject, canvas).name = "CodeField";
        if (canvas.Find("RoomButton") == null) CloneButton(join.gameObject, canvas, "RoomButton");

        // uGUI draws siblings in order, so a clone - which Instantiate appends last - drew on top of
        // the How to Play overlay. Slotted in straight after the join button, the row sits among
        // the rest of the column and everything later in the hierarchy stays over it.
        canvas.Find("CodeField").SetSiblingIndex(join.GetSiblingIndex() + 1);
        canvas.Find("RoomButton").SetSiblingIndex(join.GetSiblingIndex() + 2);
        KeepOverlayOnTop(canvas);

        // Same 400px span as the controls above: 170 of field, 8 of gap, 222 of button.
        const float y = -142f;
        float left = columnX - 200f;
        Place(canvas, "CodeField", left + 85f, y, 170f, 44f);
        Place(canvas, "RoomButton", left + 178f + 111f, y, 222f, 44f);

        var field = canvas.Find("CodeField").GetComponent<TMP_InputField>();
        if (field != null)
        {
            field.text = string.Empty;
            field.characterLimit = TilesSkirmish.RoomCode.Length;
            field.lineType = TMP_InputField.LineType.SingleLine;

            // Same reason CloneButton strips click handlers: whatever the name field had wired in
            // the scene would otherwise fire for the code field too.
            foreach (var evt in new UnityEngine.Events.UnityEventBase[] { field.onValueChanged, field.onEndEdit, field.onSubmit })
                for (int i = evt.GetPersistentEventCount() - 1; i >= 0; i--)
                    UnityEditor.Events.UnityEventTools.RemovePersistentListener(evt, i);

            var placeholder = field.placeholder as TMP_Text;
            if (placeholder != null) placeholder.text = "Room code";
        }

        // The clone brings the join button's caption rect, a fixed 320px - wider than this whole
        // button, so auto-size saw plenty of room and the caption ran out past both edges.
        // Stretched to the button, auto-size has the real width to fit into.
        Transform caption = canvas.Find("RoomButton/Label");
        if (caption != null) Place(caption.parent, "Label", 0f, 0f, -24f, -8f, Vector2.zero, Vector2.one);
    }

    // ---- menu button captions and colours
    //
    // The lobby and hall advertise no keys anywhere - "Enter the Hall  [Enter]" doubled a caption's
    // length to name a shortcut the menus don't need to teach. The keys still work. The in-battle
    // order bar keeps its [Q] [W] [Spc], where the key is the fastest way to give an order.
    //
    // Buttons that sit together never share a colour, so each reads as its own action at a glance:
    // green goes in, blue opens a room of your own (turning gold once a code makes it a join), slate
    // explains, red leaves.

    static readonly Color EnterTint = new Color(0.24f, 0.40f, 0.28f);
    static readonly Color HelpTint = new Color(0.25f, 0.27f, 0.34f);
    static readonly Color LeaveTint = new Color(0.34f, 0.20f, 0.22f);

    [MenuItem("TilesSkirmish/Rebuild Menu Buttons")]
    public static void RebuildMenuButtons()
    {
        Scene lobbyScene = EditorSceneManager.OpenScene(LobbyScene, OpenSceneMode.Single);
        Transform canvas = FindCanvas(lobbyScene);
        var lobby = FindBehaviour<TilesSkirmish.LobbyUI>(lobbyScene);
        if (canvas == null || lobby == null) { Debug.LogError("Lobby scene is not as expected."); return; }

        LobbyButtons(canvas, lobby);
        SeedButtonCaption(canvas, "HelpPanel/Frame/CloseButton", "Back");

        EditorSceneManager.MarkSceneDirty(lobbyScene);
        EditorSceneManager.SaveScene(lobbyScene);

        Scene game = EditorSceneManager.OpenScene(GameScene, OpenSceneMode.Single);
        Transform hall = FindCanvas(game) != null ? FindCanvas(game).Find("WaitingPanel") : null;
        if (hall == null) { Debug.LogError("No WaitingPanel in " + GameScene); return; }

        SeedButtonCaption(hall, "StartButton", "Call the Muster");
        Tint(hall, "StartButton", EnterTint);
        SeedButtonCaption(hall, "LeaveHallButton", "Leave the Hall");
        Tint(hall, "LeaveHallButton", LeaveTint);

        EditorSceneManager.MarkSceneDirty(game);
        EditorSceneManager.SaveScene(game);
        Debug.Log("Rebuilt the menu and hall buttons.");
    }

    /// <summary>
    /// Add and remove a bot, in a short column beside the hall's roster - beside rather than under
    /// it, because the gap between the roster and the muster button is where the eye goes to start
    /// the match, and a second pair of buttons there competes with the one that matters.
    ///
    /// Cloned from the leave button so they inherit the hall's styling, and wired here like the
    /// result summary is, since nothing else knows they exist.
    /// </summary>
    [MenuItem("TilesSkirmish/Rebuild Hall Bot Buttons")]
    public static void RebuildHallBotButtons()
    {
        Scene scene = EditorSceneManager.OpenScene(GameScene, OpenSceneMode.Single);
        Transform canvas = FindCanvas(scene);
        var hud = FindBehaviour<TilesSkirmish.BattleHUD>(scene);
        Transform hall = canvas != null ? canvas.Find("WaitingPanel") : null;
        if (hall == null || hud == null) { Debug.LogError("Game scene is not as expected."); return; }

        Transform template = hall.Find("LeaveHallButton");
        if (template == null) { Debug.LogError("No LeaveHallButton to copy in " + GameScene); return; }

        // The roster panel is 560 wide on the centre line, so its right edge is at 280.
        // Three rows centred on the roster panel's own middle, which sits 30 above the screen's.
        BotButton(hall, template, "AddBotButton", "Add a Bot", HelpTint, 30f);
        BotButton(hall, template, "RemoveBotButton", "Remove a Bot", LeaveTint, -30f);
        FillToggle(hall, canvas, template.GetComponentInChildren<TMP_Text>(true));

        var so = new SerializedObject(hud);
        so.FindProperty("addBotButton").objectReferenceValue = Find<Button>(hall, "AddBotButton");
        so.FindProperty("removeBotButton").objectReferenceValue = Find<Button>(hall, "RemoveBotButton");
        so.FindProperty("fillBotsToggle").objectReferenceValue = Find<Toggle>(hall, "FillBotsToggle");
        so.ApplyModifiedPropertiesWithoutUndo();

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("Hall bot buttons rebuilt.");
    }

    /// <summary>
    /// The checkbox over the two bot buttons: fill every empty seat at the muster. Over them
    /// because it decides whether they do anything - ticked, the seats fill themselves and the
    /// buttons are greyed.
    ///
    /// The whole row takes the click, not the box alone: a 26px square is a poor target for a
    /// mouse and no target at all for a thumb.
    /// </summary>
    static void FillToggle(Transform hall, Transform canvas, TMP_Text like)
    {
        RectTransform row = Place(hall, "FillBotsToggle", 420f, 90f, 220f, 46f);
        var hit = Ensure<Image>(row.gameObject);
        hit.color = new Color(0f, 0f, 0f, 0f);
        hit.raycastTarget = true;

        var left = new Vector2(0f, 0.5f);
        RectTransform box = Place(row, "Box", 0f, 0f, 26f, 26f, left, left);
        Panel(box, canvas);

        // A tick, and a little larger than its box so the stroke breaks the frame as a pen's would.
        RectTransform check = Place(box, "Check", 1f, 1f, 24f, 24f);
        var mark = Ensure<Image>(check.gameObject);
        mark.sprite = AssetDatabase.LoadAssetAtPath<UnityEngine.Sprite>("Assets/Art/icon_tick.png");
        mark.preserveAspect = true;
        mark.color = new Color(0.85f, 0.72f, 0.42f, 1f);
        mark.raycastTarget = false;

        RectTransform label = Place(row, "Label", 36f, 0f, 184f, 46f, left, left);
        Label(label, like != null ? like.font : null, 17, "Fill empty slots with bots",
            TextAlignmentOptions.Left, StatInk);

        var toggle = Ensure<Toggle>(row.gameObject);
        toggle.targetGraphic = box.GetComponent<Image>();
        toggle.graphic = mark;
        toggle.isOn = true;
    }

    static void BotButton(Transform hall, Transform template, string name, string caption, Color tint, float y)
    {
        if (hall.Find(name) == null) CloneButton(template.gameObject, hall, name);

        Place(hall, name, 420f, y, 220f, 46f);
        RectTransform label = Place(hall.Find(name), "Label", 0f, 0f, 220f, 46f);
        label.GetComponent<TMP_Text>().text = caption;
        Tint(hall, name, tint);
    }

    static void LobbyButtons(Transform canvas, TilesSkirmish.LobbyUI lobby)
    {
        SeedButtonCaption(canvas, "JoinButton", "Enter the Hall");
        Tint(canvas, "JoinButton", EnterTint);

        // Seeded from LobbyUI's own field so the scene's resting colour and the one the script
        // restores when the code field is cleared cannot drift apart.
        SeedButtonCaption(canvas, "RoomButton", "Create Private Room");
        Tint(canvas, "RoomButton", lobby.createRoomColor);

        Tint(canvas, "HelpButton", HelpTint);

        SeedButtonCaption(canvas, "QuitButton", "Quit");
        Tint(canvas, "QuitButton", LeaveTint);
    }

    static void Tint(Transform parent, string button, Color colour)
    {
        Transform found = parent.Find(button);
        var image = found != null ? found.GetComponent<Image>() : null;
        if (image != null) image.color = colour;
    }

    /// <summary>
    /// The stat explanation popup. Built once, parked at the sheet's top-left and moved onto
    /// whichever stat is being hovered at runtime; it starts switched off.
    /// </summary>
    static void StatTip(Transform sheet, Transform canvas, TMP_FontAsset body)
    {
        RectTransform tip = Place(sheet, "StatTip", 26f, -196f, 300f, 96f,
            new Vector2(0f, 1f), new Vector2(0f, 1f));

        // Pivoted at its own bottom-left so it sits above and to the right of the stat it is
        // moved onto, rather than covering it.
        tip.pivot = new Vector2(0f, 0f);
        Panel(tip, canvas);

        RectTransform text = Place(tip, "TipText", 14f, -12f, 272f, 72f,
            new Vector2(0f, 1f), new Vector2(0f, 1f));
        Label(text, body, 15, "", TextAlignmentOptions.TopLeft, new Color(0.86f, 0.85f, 0.82f));

        tip.gameObject.SetActive(false);
    }

    // ================================================================ unit panel

    /// <summary>
    /// The in-battle unit panel: identity, three stats, then a row of skill art.
    ///
    /// Two rows leave in this pass. Attack range belongs to the attack and is on the attack's own
    /// row in the lobby; move range is one tile for every class, so the line said the same thing to
    /// everyone. The single skill picture and its stack of "ready in 2" lines become one tile per
    /// skill, with the turns left painted over the art instead of spelled out beside it.
    /// </summary>
    /// <summary>
    /// The rules overlay, and the button in the lobby that raises it.
    ///
    /// A guide of pages rather than one wall of text: a contents list down the left, and each page
    /// either a picture with text beside it or a row of cards with text under them. Both layouts are
    /// built here and LobbyUI switches between them, so no page moves anything at runtime.
    ///
    /// The copy is not here - LobbyUI writes it at runtime so every figure comes from what the
    /// simulation reads. The one bridge this routine builds is <c>guideRules</c>: the turn length,
    /// the heal for holding and the mist's pacing live on the Match object in Game.unity, which the
    /// lobby cannot reach, so they are copied across from there on every rebuild.
    /// </summary>
    [MenuItem("TilesSkirmish/Rebuild How To Play")]
    public static void RebuildHowToPlay()
    {
        // Rendered before the lobby is opened: the renderer borrows the Board from Game.unity, and
        // opening that alongside the lobby is simplest when the lobby is not yet open to be saved.
        if (AssetDatabase.LoadAssetAtPath<UnityEngine.Sprite>(GuidePictures.Folder + "/guide_battle.png") == null)
            GuidePictures.RenderAll();

        Scene scene = EditorSceneManager.OpenScene(LobbyScene, OpenSceneMode.Single);
        Transform canvas = FindCanvas(scene);
        var lobby = FindBehaviour<TilesSkirmish.LobbyUI>(scene);
        if (canvas == null || lobby == null) { Debug.LogError("Lobby scene is not as expected."); return; }

        var display = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(DisplayFontPath);
        var body = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(BodyFontPath);

        // ---- the button, under the status line where the left column already reads downward
        Transform quit = canvas.Find("QuitButton");
        if (quit == null) { Debug.LogError("No QuitButton to clone the help button from."); return; }

        if (canvas.Find("HelpButton") == null) CloneButton(quit.gameObject, canvas, "HelpButton");
        Place(canvas, "HelpButton", -318f, HelpButtonY, 400f, 44f);
        SeedButtonCaption(canvas, "HelpButton", "How to Play");

        // ---- the overlay: scrim first so everything else sits on top of it
        RectTransform panel = Place(canvas, "HelpPanel", 0f, 0f, 0f, 0f, Vector2.zero, Vector2.one);

        RectTransform scrim = Place(panel.transform, "Scrim", 0f, 0f, 0f, 0f, Vector2.zero, Vector2.one);
        var scrimImage = Ensure<Image>(scrim.gameObject);
        scrimImage.sprite = AssetDatabase.LoadAssetAtPath<UnityEngine.Sprite>("Assets/Art/ui_solid.png");
        scrimImage.color = new Color(0.02f, 0.02f, 0.04f, 0.86f);
        scrimImage.raycastTarget = true;   // swallows clicks meant for the picker behind it
        scrim.SetSiblingIndex(0);

        RectTransform frame = Place(panel.transform, "Frame", 0f, 0f, GuideWidth, GuideHeight);
        Panel(frame, canvas);

        // Opaque, unlike the other panels. At their 96% the character sheet behind read through the
        // guide's text columns as a faint second page - fine behind a board, not behind prose.
        frame.GetComponent<Image>().color = new Color(0.13f, 0.14f, 0.18f, 1f);
        Transform frameT = frame.transform;

        RectTransform header = Place(frameT, "Header", 0f, -3f, -6f, 34f, TopLeft, TopStretch);
        HeaderStrip(header, frameT);
        RectTransform headerTitle = Place(header.transform, "Title", 16f, 0f, 400f, 22f,
            new Vector2(0f, 0.5f), new Vector2(0f, 0.5f));
        Label(headerTitle, display, 14, "HOW TO PLAY", TextAlignmentOptions.Left,
            new Color(0.74f, 0.71f, 0.66f));

        // The two text columns the single-page overlay had. The card layout below has columns of
        // its own, and these would otherwise go on drawing their last text behind every page.
        Remove(frameT, "LeftColumn");
        Remove(frameT, "RightColumn");

        GuideContents(frameT, quit, body);
        GuidePictureLayout(frameT, canvas, body, display);
        GuideCardLayout(frameT, canvas, body, display);
        GuideFooter(frameT, quit, display);

        WireHelp(lobby, canvas);
        CopyGuideRules(lobby);
        KeepOverlayOnTop(canvas);
        Tint(canvas, "HelpButton", HelpTint);

        // Left on in the scene it would cover the lobby in the editor and confuse the next person
        // to open it. LobbyUI.Start switches it off at runtime regardless.
        panel.gameObject.SetActive(false);

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("How to Play rebuilt.");
    }

    // The guide's frame, and the grid everything in it is placed on. Every x below is the distance
    // in from the frame's left edge and every y the distance down from its top - Place matches
    // pivot to anchor, so the numbers read that way.
    //
    // 1160 wide leaves 60 either side of the 1280 canvas; the contents take 224 of it, a rule at
    // 256, and the page 872 from 272 to 1144.

    const float GuideWidth = 1160f;
    const float GuideHeight = 640f;
    const float ContentsX = 16f;
    const float ContentsWidth = 224f;
    const float PageX = 272f;
    const float PageWidth = 872f;
    const float PageTop = -108f;
    const float PageHeight = 470f;
    const float FooterY = -586f;

    /// <summary>432x243 is 16:9, the shape GuidePictures renders at twice this size.</summary>
    const float PictureWidth = 432f;
    const float PictureHeight = 243f;

    const float CardRowHeight = 222f;

    static readonly Vector2 TopLeft = new Vector2(0f, 1f);
    static readonly Vector2 TopStretch = new Vector2(1f, 1f);

    /// <summary>
    /// One button per page down the left, so every page is one click away and the list says where
    /// you are. A button rather than a label because a finger has no arrow keys.
    /// </summary>
    static void GuideContents(Transform frame, Transform template, TMP_FontAsset body)
    {
        RectTransform contents = Place(frame, "Contents", ContentsX, -50f, ContentsWidth, 500f, TopLeft, TopLeft);

        var fill = AssetDatabase.LoadAssetAtPath<UnityEngine.Sprite>("Assets/Art/ui_frame_fill.png");
        for (int i = 0; i < TilesSkirmish.LobbyUI.GuidePageCount; i++)
        {
            RectTransform chapter = Place(contents, "Chapter" + i, 0f, -i * 50f, ContentsWidth, 44f, TopLeft, TopLeft);

            var image = Ensure<Image>(chapter.gameObject);
            image.sprite = fill;
            image.type = Image.Type.Sliced;
            image.raycastTarget = true;

            // Tinted by the button over whatever colour LobbyUI gives the row, so hover still reads
            // on the current page's gold as well as on the slate of the rest.
            var button = Ensure<Button>(chapter.gameObject);
            button.targetGraphic = image;
            button.transition = Selectable.Transition.ColorTint;
            ColorBlock colours = button.colors;
            colours.normalColor = new Color(0.86f, 0.86f, 0.86f, 1f);
            colours.highlightedColor = Color.white;
            colours.pressedColor = new Color(0.70f, 0.70f, 0.70f, 1f);
            colours.selectedColor = colours.normalColor;
            button.colors = colours;

            // The guide steps its own pages on the arrow keys. uGUI navigation left on would move
            // the selection between these rows on the same keypress, and Enter on the selected row
            // would then turn to whatever page the arrows had wandered onto.
            var none = new Navigation { mode = Navigation.Mode.None };
            button.navigation = none;

            RectTransform label = Place(chapter, "Label", 14f, 0f, ContentsWidth - 24f, 44f,
                new Vector2(0f, 0.5f), new Vector2(0f, 0.5f));
            Label(label, body, 17, "", TextAlignmentOptions.Left, new Color(0.82f, 0.80f, 0.76f));
            label.GetComponent<TMP_Text>().textWrappingMode = TextWrappingModes.NoWrap;
        }

        // Nothing beyond the page count, in case the guide has shrunk since the last build.
        for (int i = TilesSkirmish.LobbyUI.GuidePageCount; contents.Find("Chapter" + i) != null; i++)
            Remove(contents, "Chapter" + i);

        RectTransform rule = Place(frame, "ContentsRule", 256f, -50f, 1f, 578f, TopLeft, TopLeft);
        var ruleImage = Ensure<Image>(rule.gameObject);
        ruleImage.sprite = AssetDatabase.LoadAssetAtPath<UnityEngine.Sprite>("Assets/Art/ui_solid.png");
        ruleImage.color = new Color(0.34f, 0.36f, 0.44f, 0.7f);
        ruleImage.raycastTarget = false;
    }

    /// <summary>
    /// A page with a picture: the picture top-left with a line about it under that, a tip boxed
    /// beneath, and the page's text in a column to the right. The page title sits above both
    /// layouts and belongs to neither, so it is built with this one and shared.
    /// </summary>
    static void GuidePictureLayout(Transform frame, Transform canvas, TMP_FontAsset body, TMP_FontAsset display)
    {
        RectTransform title = Place(frame, "PageTitle", PageX, -46f, PageWidth, 44f, TopLeft, TopLeft);
        Label(title, display, 28, "", TextAlignmentOptions.Left, new Color(0.94f, 0.91f, 0.85f));

        RectTransform titleRule = Place(frame, "PageRule", PageX, -94f, PageWidth, 1f, TopLeft, TopLeft);
        var ruleImage = Ensure<Image>(titleRule.gameObject);
        ruleImage.sprite = AssetDatabase.LoadAssetAtPath<UnityEngine.Sprite>("Assets/Art/ui_solid.png");
        ruleImage.color = new Color(0.34f, 0.36f, 0.44f, 0.7f);
        ruleImage.raycastTarget = false;

        RectTransform layout = Place(frame, "PictureLayout", PageX, PageTop, PageWidth, PageHeight, TopLeft, TopLeft);
        Transform l = layout.transform;

        // A 2px rim, in the panel edge's colour, so the picture reads as set into the page rather
        // than pasted onto it.
        RectTransform rim = Place(l, "PictureRim", 0f, 0f, PictureWidth + 4f, PictureHeight + 4f, TopLeft, TopLeft);
        var rimImage = Ensure<Image>(rim.gameObject);
        rimImage.sprite = AssetDatabase.LoadAssetAtPath<UnityEngine.Sprite>("Assets/Art/ui_solid.png");
        rimImage.color = new Color(0.40f, 0.43f, 0.52f, 1f);
        rimImage.raycastTarget = false;

        RectTransform picture = Place(l, "Picture", 2f, -2f, PictureWidth, PictureHeight, TopLeft, TopLeft);
        var pictureImage = Ensure<Image>(picture.gameObject);
        pictureImage.color = Color.white;
        pictureImage.preserveAspect = true;
        pictureImage.raycastTarget = false;

        RectTransform caption = Place(l, "Caption", 0f, -(PictureHeight + 12f), PictureWidth + 4f, 40f, TopLeft, TopLeft);
        Label(caption, body, 15, "", TextAlignmentOptions.TopLeft, new Color(0.62f, 0.61f, 0.58f));

        RectTransform tip = Place(l, "Tip", 0f, -(PictureHeight + 62f), PictureWidth + 4f, 104f, TopLeft, TopLeft);
        var tipImage = Ensure<Image>(tip.gameObject);
        tipImage.sprite = AssetDatabase.LoadAssetAtPath<UnityEngine.Sprite>("Assets/Art/ui_frame_fill.png");
        tipImage.type = Image.Type.Sliced;
        tipImage.color = new Color(0.19f, 0.18f, 0.16f, 1f);
        tipImage.raycastTarget = false;

        RectTransform accent = Place(tip, "Accent", 0f, 0f, 4f, 0f, new Vector2(0f, 0f), new Vector2(0f, 1f));
        var accentImage = Ensure<Image>(accent.gameObject);
        accentImage.sprite = AssetDatabase.LoadAssetAtPath<UnityEngine.Sprite>("Assets/Art/ui_solid.png");
        accentImage.color = new Color(0.85f, 0.68f, 0.32f, 1f);
        accentImage.raycastTarget = false;

        RectTransform tipHeading = Place(tip, "Heading", 20f, -12f, 300f, 20f, TopLeft, TopLeft);
        Label(tipHeading, display, 13, "IN SHORT", TextAlignmentOptions.TopLeft, new Color(0.85f, 0.68f, 0.32f));

        RectTransform tipText = Place(tip, "TipText", 20f, -36f, PictureWidth - 34f, 62f, TopLeft, TopLeft);
        Label(tipText, body, 16, "", TextAlignmentOptions.TopLeft, new Color(0.86f, 0.85f, 0.82f));

        // 24 of gutter after the picture's rim, then the rest of the page.
        float besideX = PictureWidth + 28f;
        RectTransform beside = Place(l, "Beside", besideX, 0f, PageWidth - besideX, PageHeight, TopLeft, TopLeft);
        Label(beside, body, 16, "", TextAlignmentOptions.TopLeft, new Color(0.82f, 0.80f, 0.76f));
    }

    /// <summary>
    /// A page of cards: up to five across the top, each a picture, a name and a few lines, with two
    /// columns of text under the row. The row is a layout group, so the four class cards and the
    /// five terrain cards each share the width without the page placing them.
    /// </summary>
    static void GuideCardLayout(Transform frame, Transform canvas, TMP_FontAsset body, TMP_FontAsset display)
    {
        RectTransform layout = Place(frame, "CardLayout", PageX, PageTop, PageWidth, PageHeight, TopLeft, TopLeft);
        Transform l = layout.transform;

        RectTransform row = Place(l, "Row", 0f, 0f, PageWidth, CardRowHeight, TopLeft, TopLeft);
        var group = Ensure<HorizontalLayoutGroup>(row.gameObject);
        group.spacing = 12f;
        group.childAlignment = TextAnchor.UpperCenter;
        group.childControlWidth = true;
        group.childControlHeight = true;
        group.childForceExpandWidth = true;
        group.childForceExpandHeight = true;

        var fill = AssetDatabase.LoadAssetAtPath<UnityEngine.Sprite>("Assets/Art/ui_frame_fill.png");
        for (int i = 0; i < TilesSkirmish.LobbyUI.GuideCardSlots; i++)
        {
            RectTransform card = Place(row, "Card" + i, 0f, 0f, 160f, CardRowHeight, TopLeft, TopLeft);
            var image = Ensure<Image>(card.gameObject);
            image.sprite = fill;
            image.type = Image.Type.Sliced;
            image.color = new Color(0.18f, 0.19f, 0.24f, 1f);
            image.raycastTarget = false;

            RectTransform icon = Place(card, "Icon", 0f, -14f, 68f, 68f, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f));
            var iconImage = Ensure<Image>(icon.gameObject);
            iconImage.preserveAspect = true;
            iconImage.raycastTarget = false;

            RectTransform cardTitle = Place(card, "Title", 0f, -90f, -16f, 26f, TopLeft, TopStretch);
            Label(cardTitle, display, 17, "", TextAlignmentOptions.Top, new Color(0.94f, 0.91f, 0.85f));

            RectTransform cardCaption = Place(card, "Caption", 0f, -120f, -16f, 96f, TopLeft, TopStretch);
            Label(cardCaption, body, 15, "", TextAlignmentOptions.Top, new Color(0.82f, 0.80f, 0.76f));
        }

        // Two columns rather than one: at this width a single line of body text runs to well past
        // a hundred characters, which is further than an eye tracks back comfortably.
        const float gutter = 24f;
        float columnWidth = (PageWidth - gutter) * 0.5f;
        float columnTop = -(CardRowHeight + 20f);
        float columnHeight = PageHeight + columnTop;

        RectTransform left = Place(l, "LeftColumn", 0f, columnTop, columnWidth, columnHeight, TopLeft, TopLeft);
        Label(left, body, 16, "", TextAlignmentOptions.TopLeft, new Color(0.82f, 0.80f, 0.76f));

        RectTransform right = Place(l, "RightColumn", columnWidth + gutter, columnTop, columnWidth, columnHeight, TopLeft, TopLeft);
        Label(right, body, 16, "", TextAlignmentOptions.TopLeft, new Color(0.82f, 0.80f, 0.76f));
    }

    /// <summary>Back under the contents it closes, and the page buttons either side of a counter under the page.</summary>
    static void GuideFooter(Transform frame, Transform template, TMP_FontAsset display)
    {
        GuideButton(frame, template, "CloseButton", "Back", ContentsX, ContentsWidth, LeaveTint);
        GuideButton(frame, template, "PrevButton", "Previous", PageX, 180f, HelpTint);
        GuideButton(frame, template, "NextButton", "Next", PageX + PageWidth - 180f, 180f, HelpTint);

        RectTransform counter = Place(frame, "PageCounter", PageX + 180f, FooterY, PageWidth - 360f, 44f, TopLeft, TopLeft);
        Label(counter, display, 16, "", TextAlignmentOptions.Center, new Color(0.62f, 0.61f, 0.58f));
    }

    static void GuideButton(Transform frame, Transform template, string name, string caption, float x, float width, Color tint)
    {
        if (frame.Find(name) == null) CloneButton(template.gameObject, frame, name);
        Place(frame, name, x, FooterY, width, 44f, TopLeft, TopLeft);

        // The clone brings the Quit button's caption rect, sized for that button. Stretched to this
        // one, auto-size has the real width to fit into - the room row learned the same thing.
        Transform label = frame.Find(name + "/Label");
        if (label != null) Place(label.parent, "Label", 0f, 0f, -24f, -8f, Vector2.zero, Vector2.one);
        SeedButtonCaption(frame, name, caption);
        Tint(frame, name, tint);

        var button = frame.Find(name).GetComponent<Button>();
        if (button == null) return;
        button.navigation = new Navigation { mode = Navigation.Mode.None };

        // Previous on the first page and Next on the last are switched off, and the template's
        // disabled tint was too close to its resting one to say so.
        ColorBlock colours = button.colors;
        colours.disabledColor = new Color(0.45f, 0.45f, 0.45f, 0.45f);
        button.colors = colours;
    }

    /// <summary>
    /// Copies the Match object's knobs the guide quotes into the lobby. The lobby cannot read the
    /// Game scene at runtime, so this copy is the only way those figures reach it - which means it
    /// is only as fresh as the last rebuild. Stale by design is still better than typed by hand.
    /// </summary>
    static void CopyGuideRules(TilesSkirmish.LobbyUI lobby)
    {
        Scene game = EditorSceneManager.OpenScene(GameScene, OpenSceneMode.Additive);
        var match = FindBehaviour<TilesSkirmish.MatchController>(game);
        if (match == null)
        {
            EditorSceneManager.CloseScene(game, true);
            Debug.LogError("No MatchController in " + GameScene + " - the guide keeps its old figures.");
            return;
        }

        var so = new SerializedObject(lobby);
        SerializedProperty rules = so.FindProperty("guideRules");
        rules.FindPropertyRelative("turnSeconds").floatValue = match.planningSeconds;
        rules.FindPropertyRelative("holdHeal").intValue = match.waitHeal;
        rules.FindPropertyRelative("mistEveryTurns").intValue = match.zoneShrinkEveryTurns;
        rules.FindPropertyRelative("mistDamage").intValue = match.zoneBaseDamage;
        rules.FindPropertyRelative("finalMistRadius").intValue = match.finalZoneRadius;
        rules.FindPropertyRelative("relicEveryTurns").intValue = match.relicEveryTurns;
        rules.FindPropertyRelative("relicWarmTurns").intValue = match.relicWarmTurns;
        rules.FindPropertyRelative("relicHeal").intValue = match.relicHeal;
        so.ApplyModifiedPropertiesWithoutUndo();

        EditorSceneManager.CloseScene(game, true);
    }

    /// <summary>
    /// Copies an existing button so a new one inherits the scene's styling instead of guessing at
    /// it. Persistent click handlers are stripped for the reason the order bar strips them: the
    /// clone would fire the original's action as well as its own.
    /// </summary>
    static GameObject CloneButton(GameObject template, Transform parent, string name)
    {
        var clone = Object.Instantiate(template, parent);
        clone.name = name;
        clone.SetActive(true);

        var button = clone.GetComponent<Button>();
        if (button != null)
            for (int i = button.onClick.GetPersistentEventCount() - 1; i >= 0; i--)
                UnityEditor.Events.UnityEventTools.RemovePersistentListener(button.onClick, i);

        return clone;
    }

    /// <summary>
    /// The rules overlay must be the canvas's last child, since uGUI has no layers of its own - later
    /// siblings simply draw on top. Anything a rebuild adds to the lobby afterwards would otherwise
    /// render over it, and its scrim would still swallow the clicks, so it looks broken twice over.
    /// </summary>
    static void KeepOverlayOnTop(Transform canvas)
    {
        Transform overlay = canvas.Find("HelpPanel");
        if (overlay != null) overlay.SetAsLastSibling();
    }

    static void WireHelp(TilesSkirmish.LobbyUI lobby, Transform canvas)
    {
        var so = new SerializedObject(lobby);
        const string frame = "HelpPanel/Frame/";

        so.FindProperty("helpButton").objectReferenceValue = Find<Button>(canvas, "HelpButton");
        so.FindProperty("helpPanel").objectReferenceValue = FindObject(canvas, "HelpPanel");
        so.FindProperty("helpCloseButton").objectReferenceValue = Find<Button>(canvas, frame + "CloseButton");
        so.FindProperty("helpPrevButton").objectReferenceValue = Find<Button>(canvas, frame + "PrevButton");
        so.FindProperty("helpNextButton").objectReferenceValue = Find<Button>(canvas, frame + "NextButton");
        so.FindProperty("helpTitleText").objectReferenceValue = Label(canvas, frame + "PageTitle");
        so.FindProperty("helpPageText").objectReferenceValue = Label(canvas, frame + "PageCounter");

        so.FindProperty("helpPictureLayout").objectReferenceValue = FindObject(canvas, frame + "PictureLayout");
        so.FindProperty("helpPicture").objectReferenceValue = Find<Image>(canvas, frame + "PictureLayout/Picture");
        so.FindProperty("helpCaptionText").objectReferenceValue = Label(canvas, frame + "PictureLayout/Caption");
        so.FindProperty("helpTip").objectReferenceValue = FindObject(canvas, frame + "PictureLayout/Tip");
        so.FindProperty("helpTipText").objectReferenceValue = Label(canvas, frame + "PictureLayout/Tip/TipText");
        so.FindProperty("helpBesideText").objectReferenceValue = Label(canvas, frame + "PictureLayout/Beside");

        so.FindProperty("helpCardLayout").objectReferenceValue = FindObject(canvas, frame + "CardLayout");
        so.FindProperty("helpLeftText").objectReferenceValue = Label(canvas, frame + "CardLayout/LeftColumn");
        so.FindProperty("helpRightText").objectReferenceValue = Label(canvas, frame + "CardLayout/RightColumn");
        so.FindProperty("helpCardRow").objectReferenceValue = Find<HorizontalLayoutGroup>(canvas, frame + "CardLayout/Row");
        so.FindProperty("helpContents").objectReferenceValue = FindObject(canvas, frame + "Contents");

        // Rebuild Portrait Layout's, and absent until that has run once.
        so.FindProperty("helpScroll").objectReferenceValue = Find<ScrollRect>(canvas, frame + "GuideScroll");
        so.FindProperty("helpContentsButton").objectReferenceValue = Find<Button>(canvas, frame + "Header/ContentsButton");
        so.FindProperty("helpContentsLabel").objectReferenceValue = Label(canvas, frame + "Header/ContentsButton/Label");

        SerializedProperty cards = so.FindProperty("helpCards");
        cards.arraySize = TilesSkirmish.LobbyUI.GuideCardSlots;
        for (int i = 0; i < cards.arraySize; i++)
        {
            string card = frame + "CardLayout/Row/Card" + i;
            SerializedProperty element = cards.GetArrayElementAtIndex(i);
            element.FindPropertyRelative("root").objectReferenceValue = FindObject(canvas, card);
            element.FindPropertyRelative("icon").objectReferenceValue = Find<Image>(canvas, card + "/Icon");
            element.FindPropertyRelative("titleText").objectReferenceValue = Label(canvas, card + "/Title");
            element.FindPropertyRelative("captionText").objectReferenceValue = Label(canvas, card + "/Caption");
        }

        SerializedProperty chapters = so.FindProperty("helpChapterButtons");
        SerializedProperty chapterLabels = so.FindProperty("helpChapterLabels");
        chapters.arraySize = TilesSkirmish.LobbyUI.GuidePageCount;
        chapterLabels.arraySize = TilesSkirmish.LobbyUI.GuidePageCount;
        for (int i = 0; i < chapters.arraySize; i++)
        {
            string chapter = frame + "Contents/Chapter" + i;
            chapters.GetArrayElementAtIndex(i).objectReferenceValue = Find<Button>(canvas, chapter);
            chapterLabels.GetArrayElementAtIndex(i).objectReferenceValue = Label(canvas, chapter + "/Label");
        }

        // The pictures GuidePictures renders, the hall's own backdrop, and the glyphs and tiles the
        // HUD and the board already draw with - nothing painted for the guide alone.
        SerializedProperty art = so.FindProperty("guideArt");
        art.FindPropertyRelative("battle").objectReferenceValue = GuideSprite(GuidePictures.Folder + "/guide_battle.png");
        art.FindPropertyRelative("turn").objectReferenceValue = GuideSprite(GuidePictures.Folder + "/guide_turn.png");
        art.FindPropertyRelative("cover").objectReferenceValue = GuideSprite(GuidePictures.Folder + "/guide_cover.png");
        art.FindPropertyRelative("fog").objectReferenceValue = GuideSprite(GuidePictures.Folder + "/guide_fog.png");
        art.FindPropertyRelative("mist").objectReferenceValue = GuideSprite(GuidePictures.Folder + "/guide_mist.png");
        art.FindPropertyRelative("hall").objectReferenceValue = GuideSprite("Assets/Art/Backgrounds/hall.png");

        string[] glyphs = { "move", "attack", "skill", "hold", "players", "range", "clock" };
        foreach (string glyph in glyphs)
            art.FindPropertyRelative(glyph).objectReferenceValue = GuideSprite("Assets/Art/icon_" + glyph + ".png");

        // Indexed by TerrainType, the order BattleView's own terrainSprites use.
        string[] tiles = { "plain", "forest", "rock", "water", "ruins" };
        SerializedProperty terrain = art.FindPropertyRelative("terrain");
        terrain.arraySize = tiles.Length;
        for (int i = 0; i < tiles.Length; i++)
            terrain.GetArrayElementAtIndex(i).objectReferenceValue = GuideSprite("Assets/Art/terrain_" + tiles[i] + ".png");

        so.ApplyModifiedPropertiesWithoutUndo();
    }

    static UnityEngine.Sprite GuideSprite(string path)
    {
        var sprite = AssetDatabase.LoadAssetAtPath<UnityEngine.Sprite>(path);
        if (sprite == null) Debug.LogWarning("The guide has no " + path + " - run TilesSkirmish/Render Guide Pictures.");
        return sprite;
    }

    static T Find<T>(Transform root, string path) where T : Component
    {
        Transform found = root.Find(path);
        return found != null ? found.GetComponent<T>() : null;
    }

    static GameObject FindObject(Transform root, string path)
    {
        Transform found = root.Find(path);
        return found != null ? found.gameObject : null;
    }

    /// <summary>
    /// The match record in the bottom-left corner of the result screen, and your own damage and
    /// kills in the bottom-right.
    ///
    /// A corner rather than the middle: the ResultCard and both buttons are centred, so the whole
    /// left edge of that screen is empty, and a turn-by-turn record has no business sitting under
    /// the word "Victory."
    /// </summary>
    [MenuItem("TilesSkirmish/Rebuild Result Summary")]
    public static void RebuildResultSummary()
    {
        Scene scene = EditorSceneManager.OpenScene(GameScene, OpenSceneMode.Single);
        Transform canvas = FindCanvas(scene);
        var hud = FindBehaviour<TilesSkirmish.BattleHUD>(scene);
        if (canvas == null || hud == null) { Debug.LogError("Game scene is not as expected."); return; }

        Transform panel = canvas.Find("ResultPanel");
        if (panel == null) { Debug.LogError("No ResultPanel in " + GameScene); return; }

        var body = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(BodyFontPath);

        // Anchored to the panel's bottom-left, so x and y read as the inset from that corner.
        var bottomLeft = new Vector2(0f, 0f);
        RectTransform summary = Place(panel, "MatchSummary", 30f, 28f, 520f, 150f, bottomLeft, bottomLeft);
        Label(summary, body, 15, "", TextAlignmentOptions.BottomLeft, new Color(0.62f, 0.61f, 0.58f));

        // Its twin in the other corner: the same inset, type and colour, narrower because it only
        // ever holds three short rows.
        var bottomRight = new Vector2(1f, 0f);
        RectTransform stats = Place(panel, "MatchStats", -30f, 28f, 190f, 150f, bottomRight, bottomRight);
        Label(stats, body, 15, "", TextAlignmentOptions.BottomLeft, new Color(0.62f, 0.61f, 0.58f));

        var so = new SerializedObject(hud);
        so.FindProperty("matchSummaryText").objectReferenceValue = summary.GetComponent<TMP_Text>();
        so.FindProperty("matchStatsText").objectReferenceValue = stats.GetComponent<TMP_Text>();
        so.ApplyModifiedPropertiesWithoutUndo();

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("Result summary rebuilt.");
    }

    [MenuItem("TilesSkirmish/Rebuild Unit Panel")]
    public static void RebuildUnitPanel()
    {
        Scene scene = EditorSceneManager.OpenScene(GameScene, OpenSceneMode.Single);
        Transform canvas = FindCanvas(scene);
        if (canvas == null) { Debug.LogError("No Canvas in " + GameScene); return; }

        Transform panel = canvas.Find("BattlePanel/SelfPanel");
        if (panel == null) { Debug.LogError("No BattlePanel/SelfPanel in " + GameScene); return; }

        TMP_FontAsset body = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(BodyFontPath);
        var topLeft = new Vector2(0f, 1f);

        Remove(panel, "RangeIcon");
        Remove(panel, "RangeValue");
        Remove(panel, "SkillArt");
        Remove(panel, "Skill");

        // Strength does not appear anywhere else in battle and settles every tile two people step
        // into at once, which is a thing you decide moves on.
        RectTransform strengthIcon = Place(panel, "StrengthIcon", 18f, -135f, 22f, 22f, topLeft, topLeft);
        Sprite(strengthIcon, canvas, "icon_strength");
        RectTransform strengthValue = Place(panel, "StrengthValue", 48f, -136f, 36f, 24f, topLeft, topLeft);
        Label(strengthValue, body, 19, "", TextAlignmentOptions.Left, StatInk);

        // The basic attack's damage, on Strength's row rather than a row of its own: two short
        // numbers left most of that row empty, and a fourth row would have cost the tile inspector
        // below 30 of the 86px it has to grow into. The value box is cut close for the reason the
        // inspector's are - it is the drawn gap that groups an icon with its number.
        RectTransform damageIcon = Place(panel, "DamageIcon", 96f, -135f, 22f, 22f, topLeft, topLeft);
        Sprite(damageIcon, canvas, "icon_damage");
        RectTransform damageValue = Place(panel, "DamageValue", 126f, -136f, 42f, 24f, topLeft, topLeft);
        Label(damageValue, body, 19, "", TextAlignmentOptions.Left, StatInk);

        Place(panel, "SightIcon", 18f, -165f, 22f, 22f, topLeft, topLeft);
        Place(panel, "SightValue", 48f, -166f, 120f, 24f, topLeft, topLeft);

        // The stat values used to run the panel's width. They stop at 168 now, because the skill
        // tiles sit beside them rather than under them.
        Narrow(panel, "HpValue", 120f);
        Narrow(panel, "SightValue", 120f);

        BuildInspectStats(canvas, body);

        // The skills come up beside the three stats instead of sitting under a rule of their own.
        // Three short numbers left a panel's width of nothing to their right, and the 88px that
        // buys goes to the inspector below - which is the panel that actually runs out of room,
        // since it carries a skill's whole description when you rest on one of these tiles.
        Remove(panel, "SkillRule");

        for (int slot = 0; slot < TilesSkirmish.ClassLibrary.MaxSkills; slot++)
        {
            RectTransform tile = Place(panel, "SkillTile" + slot,
                SkillTileX + slot * SkillTilePitch, SkillTileY, SkillTileSize, SkillTileSize, topLeft, topLeft);

            // Framed as Move, Attack and Hold are - the same plate, the same rim - because it is
            // the same thing: an order you give by pressing it. As bare art beside the stat icons
            // a skill read as a picture of itself, one more readout in a panel of readouts, and
            // the two orders a class is chosen for were the only ones that did not look pressable.
            //
            // The tile is how a mouse casts a skill now that the order bar has no button for one,
            // so unlike every other image in these panels it has to be hit-testable. Board clicks
            // are already gated on IsPointerOverGameObject, so this takes nothing from the map.
            var plate = Ensure<Image>(tile.gameObject);
            plate.sprite = AssetDatabase.LoadAssetAtPath<UnityEngine.Sprite>("Assets/Art/ui_frame_fill.png");
            plate.type = Image.Type.Sliced;
            plate.preserveAspect = false;
            plate.color = SkillPlate;
            plate.raycastTarget = true;

            // The art, in from the frame on every side. Six units and not the four that clears
            // a frame's straight edges: the plate's corners are cut, and a square picture four in
            // puts its own corners out through the cuts.
            RectTransform picture = Place(tile, "Art", 0f, 0f, -SkillArtInset * 2f, -SkillArtInset * 2f,
                Vector2.zero, Vector2.one);
            picture.SetSiblingIndex(0);

            var art = Ensure<Image>(picture.gameObject);
            art.preserveAspect = true;
            art.raycastTarget = false;

            // The button tints the art, as it always has: a skill that cannot be cast is a dim
            // picture in a frame that is still there.
            Ensure<Button>(tile.gameObject).targetGraphic = art;

            // The cooldown covers the whole tile and prints down the middle of it. It used to be a
            // chip in the corner, which is where you put something a player is allowed to miss -
            // and the turns left on a skill is the one thing about a recharging one you must read.
            RectTransform badge = Place(tile, "CooldownBadge", 0f, 0f, 0f, 0f, Vector2.zero, Vector2.one);

            var scrim = Ensure<Image>(badge.gameObject);
            scrim.sprite = AssetDatabase.LoadAssetAtPath<UnityEngine.Sprite>("Assets/Art/ui_frame_fill.png");
            scrim.type = Image.Type.Sliced;
            scrim.color = new Color(0.06f, 0.06f, 0.09f, 0.72f);
            scrim.raycastTarget = false;

            RectTransform count = Place(badge, "Cooldown", 0f, 0f, 0f, 0f, Vector2.zero, Vector2.one);
            Label(count, body, 26, "", TextAlignmentOptions.Center, Color.white);

            badge.gameObject.SetActive(false);

            // The key, in the corner the cooldown left. It is what the order bar's caption used to
            // say, and the only thing on the tile that never changes.
            var corner = new Vector2(1f, 0f);
            RectTransform key = Place(tile, "KeyBadge", -SkillArtInset, SkillArtInset, 20f, 18f, corner, corner);

            var chip = Ensure<Image>(key.gameObject);
            chip.sprite = AssetDatabase.LoadAssetAtPath<UnityEngine.Sprite>("Assets/Art/ui_frame_fill.png");
            chip.type = Image.Type.Sliced;
            chip.color = new Color(0.08f, 0.08f, 0.11f, 0.85f);
            chip.raycastTarget = false;

            RectTransform keyText = Place(key, "KeyLabel", 0f, 0f, 0f, 0f, Vector2.zero, Vector2.one);
            Label(keyText, body, 13, "", TextAlignmentOptions.Center, KeyInk);

            // The rim, last and so over everything: the cooldown's scrim darkens the picture and
            // the plate, and the frame goes on being a frame round it.
            RectTransform edge = Place(tile, "Edge", 0f, 0f, 0f, 0f, Vector2.zero, Vector2.one);
            edge.SetAsLastSibling();

            var rim = Ensure<Image>(edge.gameObject);
            rim.sprite = AssetDatabase.LoadAssetAtPath<UnityEngine.Sprite>("Assets/Art/ui_frame_edge.png");
            rim.type = Image.Type.Sliced;
            rim.color = ButtonRim;
            rim.raycastTarget = false;
        }

        PassiveTile(panel, body, topLeft);
        BotsNotice(canvas, body);

        Resize(panel, 204f);
        ClearTimer(canvas);
        RaiseInspector(canvas);

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("Rebuilt the unit panel and the inspector's stat row.");
    }

    // A skill tile, in the unit panel: 56 square on a 60 pitch from 176, which is as large as two
    // of them go - the stat values end at 168 on the left, and the second tile's far edge is 292
    // of a panel 300 wide whose own frame wants the last four and a little air before it.
    const float SkillTileX = 176f, SkillTileY = -118f, SkillTileSize = 56f, SkillTilePitch = 60f;

    /// <summary>How far in from the tile's edge its art starts. See where the tiles are built.</summary>
    const float SkillArtInset = 6f;

    /// <summary>
    /// The plate behind a skill's art. Purple, the colour a skill's aim is washed in on the board,
    /// at the weight of the order buttons' blue, red and slate - so it is one more of those and
    /// not one of them over again.
    /// </summary>
    static readonly Color SkillPlate = new Color(0.31f, 0.22f, 0.42f);

    /// <summary>The order buttons' rim: white, a little over a fifth there. The skill tiles wear the same one.</summary>
    static readonly Color ButtonRim = new Color(1f, 1f, 1f, 0.22f);

    /// <summary>
    /// The class's passive, as a tile after its skills. Built at the slot past the last skill tile;
    /// BattleHUD slides it up against the last skill the class actually has, so a one-skill class
    /// shows two tiles side by side. A class with every skill slot filled and a passive as well
    /// would run it past the panel's right edge - none does today - and BattleHUD then seats
    /// it beside the class's name instead. A wider panel was the first thought and does not fit:
    /// on a 16:10 screen this one already ends five units short of the board.
    ///
    /// Not a button, and not a raycast target: nothing is cast from it. Where a skill tile carries
    /// its key in the corner, this carries a strip reading PASSIVE along its foot, so the one tile
    /// you cannot use does not read as a skill that simply happens to be ready.
    /// </summary>
    static void PassiveTile(Transform panel, TMP_FontAsset body, Vector2 topLeft)
    {
        // Unframed, and a size down from the skills beside it, on purpose: a frame is what says
        // "press me" in this panel now, and this is the one tile there is nothing to press on.
        // BattleHUD seats it against the last skill and centres it on that row.
        RectTransform tile = Place(panel, "PassiveTile",
            SkillTileX + TilesSkirmish.ClassLibrary.MaxSkills * SkillTilePitch, -122f, 48f, 48f, topLeft, topLeft);

        var art = Ensure<Image>(tile.gameObject);
        art.preserveAspect = true;
        art.raycastTarget = false;

        var foot = new Vector2(0f, 0f);
        RectTransform strip = Place(tile, "PassiveBadge", 0f, 0f, 0f, 14f, foot, new Vector2(1f, 0f));
        var chip = Ensure<Image>(strip.gameObject);
        chip.sprite = AssetDatabase.LoadAssetAtPath<UnityEngine.Sprite>("Assets/Art/ui_solid.png");
        chip.color = new Color(0.08f, 0.08f, 0.11f, 0.85f);
        chip.raycastTarget = false;

        RectTransform word = Place(strip, "Label", 0f, 0f, 0f, 0f, Vector2.zero, Vector2.one);
        Label(word, body, 10, "PASSIVE", TextAlignmentOptions.Center, PassiveInk);
        word.GetComponent<TMP_Text>().characterSpacing = 4f;

        tile.gameObject.SetActive(false);
    }

    /// <summary>Ink.Good, restated because the builder cannot see the runtime palette.</summary>
    static readonly Color PassiveInk = new Color(0.56f, 0.84f, 0.58f);

    /// <summary>
    /// The notice that only bots are left standing, under the timer rail and centred over the
    /// board. A dark pill rather than bare text: it sits over the board's top row, and text laid
    /// straight onto terrain is text you have to hunt for. Starts switched off; BattleHUD shows it.
    /// </summary>
    static void BotsNotice(Transform canvas, TMP_FontAsset body)
    {
        Transform battle = canvas.Find("BattlePanel");
        if (battle == null) { Debug.LogError("No BattlePanel to put the bots notice on."); return; }

        var topCentre = new Vector2(0.5f, 1f);
        RectTransform notice = Place(battle, "BotsNotice", 0f, -84f, 400f, 26f, topCentre, topCentre);

        var pill = Ensure<Image>(notice.gameObject);
        pill.sprite = AssetDatabase.LoadAssetAtPath<UnityEngine.Sprite>("Assets/Art/ui_frame_fill.png");
        pill.type = Image.Type.Sliced;
        pill.color = new Color(0.08f, 0.08f, 0.11f, 0.88f);
        pill.raycastTarget = false;

        RectTransform text = Place(notice, "Text", 0f, 0f, -16f, 0f, Vector2.zero, Vector2.one);
        Label(text, body, 15, "", TextAlignmentOptions.Center, StatInk);

        // Last among its siblings, so it draws over the board's panels rather than under them.
        notice.SetAsLastSibling();
        notice.gameObject.SetActive(false);
    }

    /// <summary>The parchment the panels write their numbers in.</summary>
    static readonly Color StatInk = new Color(0.91f, 0.89f, 0.83f);

    /// <summary>Ink.Keys, restated because the builder cannot see the runtime palette.</summary>
    static readonly Color KeyInk = new Color(0.85f, 0.72f, 0.42f);

    /// <summary>Trims a label that used to run the panel's width, leaving where it starts alone.</summary>
    static void Narrow(Transform panel, string name, float width)
    {
        Transform found = panel.Find(name);
        if (found == null) return;

        var rt = (RectTransform)found;
        rt.sizeDelta = new Vector2(width, rt.sizeDelta.y);
    }

    /// <summary>
    /// Resizes a panel about its top edge. The pivot is centred, so one that changes height has to
    /// move by half the change or it grows in both directions at once.
    /// </summary>
    static void Resize(Transform panel, float height)
    {
        var rt = (RectTransform)panel;
        float top = rt.anchoredPosition.y + rt.sizeDelta.y * 0.5f;

        rt.sizeDelta = new Vector2(rt.sizeDelta.x, height);
        rt.anchoredPosition = new Vector2(rt.anchoredPosition.x, top - height * 0.5f);
    }

    /// <summary>
    /// Drops the unit panel and the battle log to sit a clear gap under the timer bar, and makes
    /// the canvas scale by height.
    ///
    /// Both columns were placed with their top edges exactly on the timer's bottom edge, measured
    /// from the screen's centre. With the scaler matching halfway between width and height, a
    /// window wider than 16:9 - which is most browser windows - gives a canvas shorter than 720,
    /// so those edges rose over the timer. The HUD is two vertical stacks with the board between
    /// them, so height is the axis that runs out: matching it keeps the canvas 720 tall at any
    /// aspect and spends the difference on width, where the board has room to give.
    /// </summary>
    static void ClearTimer(Transform canvas)
    {
        var scaler = canvas.GetComponent<CanvasScaler>();
        if (scaler != null) scaler.matchWidthOrHeight = 1f;

        Transform timer = canvas.Find("BattlePanel/TimerTrack");
        if (timer == null) { Debug.LogError("No BattlePanel/TimerTrack in " + GameScene); return; }

        var timerRt = (RectTransform)timer;
        const float gap = 8f;
        // Distance from the canvas top to the first free pixel under the timer.
        float below = -(timerRt.anchoredPosition.y - timerRt.sizeDelta.y * 0.5f) + gap;

        // The log keeps its bottom edge, which already clears the order bar, and gives up the gap.
        PinTop(canvas.Find("BattlePanel/SelfPanel"), below, false);
        PinTop(canvas.Find("BattlePanel/LogPanel"), below, true);
    }

    /// <summary>
    /// Moves a centre-anchored panel's top edge to <paramref name="fromTop"/> px under the
    /// canvas top at the 720px reference height, either sliding it or shrinking it from above.
    /// </summary>
    static void PinTop(Transform panel, float fromTop, bool keepBottom)
    {
        if (panel == null) return;

        var rt = (RectTransform)panel;
        float halfCanvas = ReferenceHeight * 0.5f;
        float top = halfCanvas - fromTop;
        float height = keepBottom
            ? top - (rt.anchoredPosition.y - rt.sizeDelta.y * 0.5f)
            : rt.sizeDelta.y;

        rt.sizeDelta = new Vector2(rt.sizeDelta.x, height);
        rt.anchoredPosition = new Vector2(rt.anchoredPosition.x, top - height * 0.5f);

        // The log's text box was cut to the old panel height and would print past the new edge.
        Transform log = panel.Find("LogText");
        if (log != null)
        {
            var logRt = (RectTransform)log;
            logRt.sizeDelta = new Vector2(logRt.sizeDelta.x, height + logRt.anchoredPosition.y - 21f);
        }
    }

    const float ReferenceHeight = 720f;

    /// <summary>
    /// Puts the tile inspector back under the unit panel, keeping the 12px gap between them.
    ///
    /// Only its top edge is set here. Its height belongs to BattleHUD, which grows the panel
    /// against whatever the tile it is describing came out as - so the builder owns where the
    /// panel starts and the runtime owns where it ends.
    /// </summary>
    static void RaiseInspector(Transform canvas)
    {
        Transform self = canvas.Find("BattlePanel/SelfPanel");
        Transform inspect = canvas.Find("BattlePanel/InspectPanel");
        if (self == null || inspect == null) return;

        var selfRt = (RectTransform)self;
        var inspectRt = (RectTransform)inspect;

        const float gap = 12f;
        float top = selfRt.anchoredPosition.y - selfRt.sizeDelta.y * 0.5f - gap;
        inspectRt.anchoredPosition =
            new Vector2(inspectRt.anchoredPosition.x, top - inspectRt.sizeDelta.y * 0.5f);
    }

    /// <summary>
    /// The occupant's stats in the tile inspector, as icons rather than a sentence.
    ///
    /// It used to read "hits for 11 at range 1", which is two of the four numbers that matter and
    /// spends a whole line saying so in words you stop reading after the second time. Strength was
    /// missing entirely - the stat that decides who takes a contested tile was nowhere on the
    /// surface you use to size up the thing standing on one.
    ///
    /// Damage and range sit together with a wider gap before them, because they are one fact about
    /// one attack rather than two independent stats, and reading them as a pair is what tells you
    /// whether you are inside its reach.
    ///
    /// Only the row is built here. Where it sits is <see cref="TilesSkirmish.BattleHUD"/>'s, which
    /// already lays this panel out against however many lines the occupant took.
    /// </summary>
    static void BuildInspectStats(Transform canvas, TMP_FontAsset body)
    {
        Transform inspect = canvas.Find("BattlePanel/InspectPanel");
        if (inspect == null) { Debug.LogError("No BattlePanel/InspectPanel in " + GameScene); return; }

        var topLeft = new Vector2(0f, 1f);
        RectTransform row = Place(inspect, "UnitStats", 16f, -196f, 268f, 22f, topLeft, topLeft);

        // Icon x, value x, value width. The value boxes are cut close to the one or two digits
        // that go in them, because it is the *drawn* gap that groups these and a box wider than its
        // number pushes the next icon away for no reason anyone can see. What is left is a wide
        // space before the attack pair and a narrow one inside it.
        float[] iconX = { 0f, 76f, 140f, 186f };
        float[] valueX = { 22f, 98f, 162f, 208f };
        float[] valueW = { 52f, 22f, 24f, 24f };
        string[] art = { "icon_hp", "icon_strength", "icon_damage", "icon_range" };
        string[] names = { "Hp", "Strength", "Damage", "Range" };

        for (int i = 0; i < names.Length; i++)
        {
            RectTransform icon = Place(row, names[i] + "Icon", iconX[i], 0f, 20f, 20f, topLeft, topLeft);
            Sprite(icon, canvas, art[i]);

            RectTransform value = Place(row, names[i] + "Value", valueX[i], -1f, valueW[i], 22f,
                topLeft, topLeft);
            Label(value, body, 16, "", TextAlignmentOptions.Left, StatInk);

            // A figure never breaks. These boxes are cut close on purpose, and a number a hair
            // too long for one wrapped at its stroke - "20" over "/20" - where running a unit
            // past the box would not have shown at all.
            value.GetComponent<TMP_Text>().textWrappingMode = TextWrappingModes.NoWrap;
        }

        row.gameObject.SetActive(false);
    }

    // ================================================================ order bar

    /// <summary>
    /// Three order buttons: Move, Attack, Hold. Every class always has exactly these, so the bar
    /// is the same bar whoever is playing and its keys are the number row, 1 2 3.
    ///
    /// The skills used to sit here too, one button per slot. They now live on their own tiles in
    /// the unit panel, which already showed the art and the cooldown - the buttons were spending
    /// 344px of the bar restating a name and a number, and a bar with a button per skill slot is a
    /// bar that has to be rebuilt to raise MaxSkills.
    /// </summary>
    [MenuItem("TilesSkirmish/Rebuild Order Bar")]
    public static void RebuildOrderBar()
    {
        Scene scene = EditorSceneManager.OpenScene(GameScene, OpenSceneMode.Single);
        Transform canvas = FindCanvas(scene);
        if (canvas == null) { Debug.LogError("No Canvas in " + GameScene); return; }

        Transform bar = canvas.Find("BattlePanel/OrderBar");
        if (bar == null) { Debug.LogError("No BattlePanel/OrderBar in " + GameScene); return; }

        Remove(bar, "SkillButton");
        Remove(bar, "SkillTwoButton");

        // Hold sits third, beside Move and Attack: the three orders every class always has. Its key
        // is Space rather than the next letter along, because Hold commits on the press and must
        // not be one slip from Attack.
        //
        // 160-wide buttons on a 172 pitch: the same 12px gap the four-button bar had, recentred.
        string[] order = { "MoveButton", "AttackButton", "WaitButton" };
        const float pitch = 172f;
        float first = -pitch * (order.Length - 1) * 0.5f;

        for (int i = 0; i < order.Length; i++)
        {
            Transform found = bar.Find(order[i]);
            if (found == null) { Debug.LogError("Order bar is missing " + order[i] + "."); continue; }

            var rt = (RectTransform)found;
            rt.anchoredPosition = new Vector2(first + pitch * i, rt.anchoredPosition.y);
            found.SetSiblingIndex(i + 1);   // after TopRule, before OrderHint
        }

        SeedButtonCaption(bar, "MoveButton", "Move  [Q]");
        SeedButtonCaption(bar, "AttackButton", "Attack  [W]");
        // [Spc], not [Space]: the full word auto-sized the caption to 14.6 against its neighbours'
        // 17-19 and still met the frame. The prompt line under the bar spells it out.
        SeedButtonCaption(bar, "WaitButton", "Hold  [Spc]");
        FitButtonLabels(scene);

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("Rebuilt the order bar with " + order.Length + " buttons.");
    }

    /// <summary>
    /// Captions for the orders that never change. The two skill buttons are deliberately not here:
    /// BattleHUD writes those every refresh from the class's own skill names.
    /// </summary>
    static void SeedButtonCaption(Transform bar, string button, string caption)
    {
        Transform found = bar.Find(button + "/Label");
        var label = found != null ? found.GetComponent<TMP_Text>() : null;
        if (label != null) label.text = caption;
    }

    static void WireSheet(TilesSkirmish.LobbyUI lobby, Transform canvas)
    {
        var so = new SerializedObject(lobby);

        so.FindProperty("sheetTitleText").objectReferenceValue = Label(canvas, SheetBodyPath + "SheetName");
        so.FindProperty("blurbText").objectReferenceValue = Label(canvas, SheetBodyPath + "SheetBlurb");

        SerializedProperty stats = so.FindProperty("statValues");
        stats.arraySize = 3;
        for (int i = 0; i < 3; i++)
            stats.GetArrayElementAtIndex(i).objectReferenceValue =
                Label(canvas, SheetBodyPath + "StatValue" + i);

        SerializedProperty boxes = so.FindProperty("statHitboxes");
        boxes.arraySize = 3;
        for (int i = 0; i < 3; i++)
            boxes.GetArrayElementAtIndex(i).objectReferenceValue =
                canvas.Find(SheetBodyPath + "StatHover" + i);

        Transform tip = canvas.Find("SheetPanel/StatTip");
        so.FindProperty("statTip").objectReferenceValue = tip != null ? tip.gameObject : null;
        so.FindProperty("statTipText").objectReferenceValue = Label(canvas, "SheetPanel/StatTip/TipText");

        // Not the sheet, but wired here for the same reason the sheet is: this is the one routine
        // both Rebuild Lobby Layout and Rewire UI References call, so neither can forget it.
        so.FindProperty("codeInput").objectReferenceValue = Find<TMP_InputField>(canvas, "CodeField");
        so.FindProperty("roomButton").objectReferenceValue = Find<Button>(canvas, "RoomButton");
        so.FindProperty("roomButtonLabel").objectReferenceValue = Label(canvas, "RoomButton/Label");

        so.FindProperty("sheetScroll").objectReferenceValue = Find<ScrollRect>(canvas, "SheetPanel/SheetScroll");

        SerializedProperty rows = so.FindProperty("abilityRows");
        rows.arraySize = AbilityRows;
        for (int i = 0; i < AbilityRows; i++)
        {
            Transform row = canvas.Find(SheetBodyPath + "Ability" + i);
            SerializedProperty element = rows.GetArrayElementAtIndex(i);

            element.FindPropertyRelative("root").objectReferenceValue = row.gameObject;
            element.FindPropertyRelative("icon").objectReferenceValue = row.Find("Icon").GetComponent<Image>();
            element.FindPropertyRelative("nameText").objectReferenceValue = row.Find("Name").GetComponent<TMP_Text>();
            element.FindPropertyRelative("detailText").objectReferenceValue = row.Find("Detail").GetComponent<TMP_Text>();
        }

        so.FindProperty("attackIcon").objectReferenceValue =
            AssetDatabase.LoadAssetAtPath<UnityEngine.Sprite>("Assets/Art/icon_attack.png");
        so.FindProperty("passiveIcon").objectReferenceValue =
            AssetDatabase.LoadAssetAtPath<UnityEngine.Sprite>("Assets/Art/icon_skill.png");

        so.ApplyModifiedProperties();
    }

    // ---- small builders, all find-or-create

    static RectTransform Place(Transform parent, string name, float x, float y, float w, float h)
    {
        return Place(parent, name, x, y, w, h, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
    }

    static RectTransform Place(Transform parent, string name, float x, float y, float w, float h,
        Vector2 anchorMin, Vector2 anchorMax)
    {
        Transform found = parent.Find(name);
        GameObject go = found != null
            ? found.gameObject
            : new GameObject(name, typeof(RectTransform));

        if (found == null) go.transform.SetParent(parent, false);

        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;

        // Pivot follows the anchor on any axis that is not stretched. Left it at the centre, a rect
        // anchored to the panel's left edge grows both ways from that point - a 480px row anchored
        // 58px in reached 182px out past the edge, which is exactly how the first build came out.
        // Matching them means x and y read as "distance from that edge", which is how the numbers
        // below are written.
        rt.pivot = new Vector2(
            Mathf.Approximately(anchorMin.x, anchorMax.x) ? anchorMin.x : 0.5f,
            Mathf.Approximately(anchorMin.y, anchorMax.y) ? anchorMin.y : 0.5f);

        rt.anchoredPosition = new Vector2(x, y);
        rt.sizeDelta = new Vector2(w, h);
        return rt;
    }

    /// <summary>Gives a rect the standard panel look: 9-sliced fill with a matching edge on top.</summary>
    static void Panel(RectTransform rect, Transform canvas)
    {
        var image = Ensure<Image>(rect.gameObject);
        image.sprite = AssetDatabase.LoadAssetAtPath<UnityEngine.Sprite>("Assets/Art/ui_frame_fill.png");
        image.type = Image.Type.Sliced;
        image.color = new Color(0.13f, 0.14f, 0.18f, 0.96f);

        RectTransform edge = Place(rect.transform, "Edge", 0f, 0f, 0f, 0f, Vector2.zero, Vector2.one);
        var edgeImage = Ensure<Image>(edge.gameObject);
        edgeImage.sprite = AssetDatabase.LoadAssetAtPath<UnityEngine.Sprite>("Assets/Art/ui_frame_edge.png");
        edgeImage.type = Image.Type.Sliced;
        edgeImage.color = new Color(0.40f, 0.43f, 0.52f, 1f);
        edgeImage.raycastTarget = false;
        edge.SetSiblingIndex(0);
    }

    static void HeaderStrip(RectTransform rect, Transform parent)
    {
        var image = Ensure<Image>(rect.gameObject);
        image.sprite = AssetDatabase.LoadAssetAtPath<UnityEngine.Sprite>("Assets/Art/ui_frame_header.png");
        image.type = Image.Type.Sliced;
        image.color = new Color(0.19f, 0.20f, 0.26f, 1f);
        image.raycastTarget = false;
    }

    static void Rule(Transform parent, Transform canvas, string name, float y)
    {
        RectTransform rule = Place(parent, name, 0f, y, -36f, 1f, new Vector2(0f, 1f), new Vector2(1f, 1f));
        var image = Ensure<Image>(rule.gameObject);
        image.sprite = AssetDatabase.LoadAssetAtPath<UnityEngine.Sprite>("Assets/Art/ui_solid.png");
        image.color = new Color(0.34f, 0.36f, 0.44f, 0.7f);
        image.raycastTarget = false;
    }

    static void Sprite(RectTransform rect, Transform canvas, string artName)
    {
        var image = Ensure<Image>(rect.gameObject);
        if (artName != null)
            image.sprite = AssetDatabase.LoadAssetAtPath<UnityEngine.Sprite>("Assets/Art/" + artName + ".png");
        image.color = new Color(0.85f, 0.72f, 0.42f, 1f);
        image.raycastTarget = false;
        image.preserveAspect = true;
    }

    static void Label(RectTransform rect, TMP_FontAsset font, int size, string text,
        TextAlignmentOptions align, Color colour)
    {
        var label = Ensure<TextMeshProUGUI>(rect.gameObject);
        label.font = font;
        label.fontSize = size;
        label.alignment = align;
        label.color = colour;
        label.richText = true;
        label.raycastTarget = false;
        label.overflowMode = TextOverflowModes.Overflow;
        label.textWrappingMode = TextWrappingModes.Normal;
        if (font != null && font.name.StartsWith("Alegreya")) label.lineSpacing = BodyLineSpacing;

        // Only seed placeholder copy on a fresh label; never stamp over what the game already wrote.
        if (!string.IsNullOrEmpty(text) && string.IsNullOrEmpty(label.text)) label.text = text;
    }

    /// <summary>Deletes a child if it is there. Safe to call when it has already gone.</summary>
    static void Remove(Transform parent, string name)
    {
        Transform found = parent.Find(name);
        if (found != null) Object.DestroyImmediate(found.gameObject);
    }

    static T Ensure<T>(GameObject go) where T : Component
    {
        T existing = go.GetComponent<T>();
        return existing != null ? existing : go.AddComponent<T>();
    }

    // ================================================================ backdrops

    /// <summary>Tint applied over the scrim. Warm, to sit with the hall's amber rather than fight it.</summary>
    static readonly Color ScrimTint = new Color(0.06f, 0.05f, 0.07f, 1f);

    [MenuItem("TilesSkirmish/Build Backdrops")]
    public static void BuildBackdrops()
    {
        Scene game = EditorSceneManager.OpenScene(GameScene, OpenSceneMode.Single);
        Transform canvas = FindCanvas(game);
        Transform waiting = canvas != null ? canvas.Find("WaitingPanel") : null;

        if (waiting == null) { Debug.LogError("No WaitingPanel in " + GameScene); return; }

        // Inside the waiting panel rather than on the Canvas: the hall is where players gather, and
        // the backdrop has to disappear along with that screen when the match starts.
        Backdrop(waiting, "Assets/Art/Backgrounds/hall.png");

        EditorSceneManager.MarkSceneDirty(game);
        EditorSceneManager.SaveScene(game);

        // The lobby has no wrapper panel - its content sits straight on the Canvas - so the backdrop
        // goes there, and the whole screen is the menu anyway.
        Scene lobby = EditorSceneManager.OpenScene(LobbyScene, OpenSceneMode.Single);
        Transform lobbyCanvas = FindCanvas(lobby);
        if (lobbyCanvas == null) { Debug.LogError("No Canvas in " + LobbyScene); return; }

        Backdrop(lobbyCanvas, "Assets/Art/Backgrounds/menu.png");

        EditorSceneManager.MarkSceneDirty(lobby);
        EditorSceneManager.SaveScene(lobby);
        Debug.Log("Built both backdrops.");
    }

    /// <summary>
    /// Creates - or updates - a full-bleed backdrop and its scrim as the first two children of
    /// <paramref name="parent"/>, so they draw behind everything already there.
    /// </summary>
    static void Backdrop(Transform parent, string spritePath)
    {
        var art = AssetDatabase.LoadAssetAtPath<Sprite>(spritePath);
        if (art == null) { Debug.LogError("No sprite at " + spritePath); return; }

        var scrimSprite = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Art/ui_scrim.png");

        Image backdrop = FullBleed(parent, "Backdrop", 0);
        backdrop.sprite = art;
        backdrop.color = Color.white;
        backdrop.type = Image.Type.Simple;
        backdrop.preserveAspect = false;   // full bleed: letterboxing a menu backdrop looks broken
        backdrop.raycastTarget = false;

        // Full bleed at the art's own proportions, cropping whatever overhangs. Stretched to the
        // screen instead, it was near enough on a 16:9 monitor and squashed to under a quarter of
        // its width on a phone held upright.
        var fitter = Ensure<AspectRatioFitter>(backdrop.gameObject);
        fitter.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
        fitter.aspectRatio = art.rect.width / art.rect.height;

        Image scrim = FullBleed(parent, "Scrim", 1);
        scrim.sprite = scrimSprite;
        scrim.color = ScrimTint;
        scrim.type = Image.Type.Simple;
        scrim.raycastTarget = false;
    }

    /// <summary>Find-or-create a stretched-to-fill Image at a fixed sibling index.</summary>
    static Image FullBleed(Transform parent, string name, int siblingIndex)
    {
        Transform existing = parent.Find(name);
        GameObject go;

        if (existing != null)
        {
            go = existing.gameObject;
        }
        else
        {
            go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.transform.SetParent(parent, false);
        }

        go.transform.SetSiblingIndex(siblingIndex);

        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        rt.pivot = new Vector2(0.5f, 0.5f);

        return go.GetComponent<Image>();
    }

    /// <summary>Re-fits button captions without touching anything else. Safe to run at any time.</summary>
    [MenuItem("TilesSkirmish/Fit Button Labels")]
    public static void FitAllButtonLabels()
    {
        foreach (string path in new[] { LobbyScene, GameScene })
        {
            Scene scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            FitButtonLabels(scene);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }
        Debug.Log("Refitted button captions in both scenes.");
    }

    static void RewireLobby()
    {
        Scene scene = EditorSceneManager.OpenScene(LobbyScene, OpenSceneMode.Single);
        var lobby = FindBehaviour<TilesSkirmish.LobbyUI>(scene);
        if (lobby == null) { Debug.LogError("No LobbyUI in " + LobbyScene); return; }

        var so = new SerializedObject(lobby);
        Transform canvas = FindCanvas(scene);
        if (canvas == null) { Debug.LogError("No Canvas in " + LobbyScene); return; }

        SetText(so, canvas, "statusText", "Status");
        SetText(so, canvas, "namePlaceholder", "NameField/Placeholder");
        SetArray(so, canvas, "classLabels", new[] { "ClassLabel0", "ClassLabel1", "ClassLabel2", "ClassLabel3" });

        Transform field = canvas.Find("NameField");
        so.FindProperty("nameInput").objectReferenceValue =
            field != null ? field.GetComponent<TMP_InputField>() : null;

        so.ApplyModifiedProperties();

        // The character sheet is described in exactly one place. This routine used to name those
        // fields itself, against the single-skill layout that came before SheetPanel - so running
        // it after the sheet was rebuilt silently nulled blurbText and resized statValues back to
        // four empty slots. Delegating means the two can no longer disagree.
        WireSheet(lobby, canvas);
        if (canvas.Find("HelpPanel") != null) WireHelp(lobby, canvas);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("Rewired LobbyUI.");
    }

    static void RewireHud()
    {
        Scene scene = EditorSceneManager.OpenScene(GameScene, OpenSceneMode.Single);
        var hud = FindBehaviour<TilesSkirmish.BattleHUD>(scene);
        if (hud == null) { Debug.LogError("No BattleHUD in " + GameScene); return; }

        var so = new SerializedObject(hud);
        Transform canvas = FindCanvas(scene);
        if (canvas == null) { Debug.LogError("No Canvas in " + GameScene); return; }

        SetText(so, canvas, "rosterText", "WaitingPanel/RosterPanel/Roster");
        SetText(so, canvas, "startHintText", "WaitingPanel/StartHint");
        so.FindProperty("addBotButton").objectReferenceValue = Find<Button>(canvas, "WaitingPanel/AddBotButton");
        so.FindProperty("removeBotButton").objectReferenceValue = Find<Button>(canvas, "WaitingPanel/RemoveBotButton");
        so.FindProperty("fillBotsToggle").objectReferenceValue = Find<Toggle>(canvas, "WaitingPanel/FillBotsToggle");

        SetText(so, canvas, "turnText", "BattlePanel/TopBar/Turn");
        SetText(so, canvas, "aliveText", "BattlePanel/TopBar/Alive");
        SetText(so, canvas, "zoneText", "BattlePanel/TopBar/Zone");

        SetText(so, canvas, "selfNameText", "BattlePanel/SelfPanel/Name");
        SetText(so, canvas, "selfHpText", "BattlePanel/SelfPanel/HpValue");
        SetText(so, canvas, "selfStrengthText", "BattlePanel/SelfPanel/StrengthValue");
        SetText(so, canvas, "selfDamageText", "BattlePanel/SelfPanel/DamageValue");
        SetText(so, canvas, "selfSightText", "BattlePanel/SelfPanel/SightValue");
        SetComponent<Image>(so, canvas, "selfHpIcon", "BattlePanel/SelfPanel/HpIcon");
        SetComponent<Image>(so, canvas, "selfStrengthIcon", "BattlePanel/SelfPanel/StrengthIcon");
        SetComponent<Image>(so, canvas, "selfDamageIcon", "BattlePanel/SelfPanel/DamageIcon");
        SetComponent<Image>(so, canvas, "selfSightIcon", "BattlePanel/SelfPanel/SightIcon");

        SerializedProperty tiles = so.FindProperty("skillTiles");
        tiles.arraySize = TilesSkirmish.ClassLibrary.MaxSkills;
        for (int slot = 0; slot < TilesSkirmish.ClassLibrary.MaxSkills; slot++)
        {
            Transform tile = canvas.Find("BattlePanel/SelfPanel/SkillTile" + slot);
            if (tile == null) { Debug.LogError("No SkillTile" + slot + " - run Rebuild Unit Panel."); continue; }

            SerializedProperty element = tiles.GetArrayElementAtIndex(slot);
            Transform badge = tile.Find("CooldownBadge");

            element.FindPropertyRelative("root").objectReferenceValue = tile.gameObject;
            // The art is a child now: the tile's own image is the frame's plate.
            Transform art = tile.Find("Art");
            if (art == null) { Debug.LogError("SkillTile" + slot + " has no Art - run Rebuild Unit Panel."); continue; }

            element.FindPropertyRelative("icon").objectReferenceValue = art.GetComponent<Image>();
            element.FindPropertyRelative("button").objectReferenceValue = tile.GetComponent<Button>();
            element.FindPropertyRelative("badge").objectReferenceValue = badge.gameObject;

            Transform key = tile.Find("KeyBadge/KeyLabel");
            element.FindPropertyRelative("keyLabel").objectReferenceValue =
                key != null ? key.GetComponent<TMP_Text>() : null;
            element.FindPropertyRelative("cooldown").objectReferenceValue =
                badge.Find("Cooldown").GetComponent<TMP_Text>();
        }

        Transform passive = canvas.Find("BattlePanel/SelfPanel/PassiveTile");
        if (passive == null) Debug.LogError("No PassiveTile - run Rebuild Unit Panel.");
        SerializedProperty passiveTile = so.FindProperty("passiveTile");
        passiveTile.FindPropertyRelative("root").objectReferenceValue = passive != null ? passive.gameObject : null;
        passiveTile.FindPropertyRelative("icon").objectReferenceValue = passive != null ? passive.GetComponent<Image>() : null;
        passiveTile.FindPropertyRelative("keyLabel").objectReferenceValue =
            passive != null ? Label(passive, "PassiveBadge/Label") : null;

        so.FindProperty("botsNotice").objectReferenceValue = FindObject(canvas, "BattlePanel/BotsNotice");
        SetText(so, canvas, "botsNoticeText", "BattlePanel/BotsNotice/Text");

        SetText(so, canvas, "inspectHeaderText", "BattlePanel/InspectPanel/Header/Title");
        SetText(so, canvas, "inspectTitleText", "BattlePanel/InspectPanel/Coords");
        SetText(so, canvas, "inspectTerrainText", "BattlePanel/InspectPanel/Terrain");
        SetText(so, canvas, "inspectTraitsText", "BattlePanel/InspectPanel/Traits");
        SetText(so, canvas, "inspectUnitText", "BattlePanel/InspectPanel/Unit");

        Transform statRow = canvas.Find("BattlePanel/InspectPanel/UnitStats");
        so.FindProperty("inspectStatRow").objectReferenceValue =
            statRow != null ? statRow.GetComponent<RectTransform>() : null;
        SetText(so, canvas, "inspectStatHp", "BattlePanel/InspectPanel/UnitStats/HpValue");
        SetText(so, canvas, "inspectStatStrength", "BattlePanel/InspectPanel/UnitStats/StrengthValue");
        SetText(so, canvas, "inspectStatDamage", "BattlePanel/InspectPanel/UnitStats/DamageValue");
        SetText(so, canvas, "inspectStatRange", "BattlePanel/InspectPanel/UnitStats/RangeValue");

        SetText(so, canvas, "logText", "BattlePanel/LogPanel/LogText");
        SetText(so, canvas, "orderHintText", "BattlePanel/OrderBar/OrderHint");
        SetComponent<Image>(so, canvas, "attackOrderIcon", "BattlePanel/OrderBar/AttackButton/Icon");
        SetText(so, canvas, "resultText", "ResultPanel/ResultCard/ResultText");

        so.ApplyModifiedProperties();

        // The log drawer's buttons exist once Rebuild Portrait Layout has made them.
        if (canvas.Find("BattlePanel/OrderBar/LogButton") != null) WirePortraitHud(hud, canvas);

        // The board's sprites are scene references to generated art. The older ones were wired by
        // hand before there was a builder; these arrived after, so they are wired here.
        var view = FindBehaviour<TilesSkirmish.BattleView>(scene);
        if (view != null)
        {
            var viewSo = new SerializedObject(view);

            SerializedProperty birds = viewSo.FindProperty("birdSprites");
            birds.arraySize = BirdFrames;
            for (int i = 0; i < BirdFrames; i++)
                birds.GetArrayElementAtIndex(i).objectReferenceValue =
                    AssetDatabase.LoadAssetAtPath<UnityEngine.Sprite>("Assets/Art/unit_bird_" + i + ".png");

            viewSo.FindProperty("cleaveSprite").objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<UnityEngine.Sprite>("Assets/Art/fx_cleave.png");

            SerializedProperty strokes = viewSo.FindProperty("lightningSprites");
            strokes.arraySize = TilesSkirmishSetup.LightningFrames;
            for (int i = 0; i < TilesSkirmishSetup.LightningFrames; i++)
                strokes.GetArrayElementAtIndex(i).objectReferenceValue =
                    AssetDatabase.LoadAssetAtPath<UnityEngine.Sprite>("Assets/Art/fx_lightning_" + i + ".png");

            // What a Bolt is gathered as. It borrowed the caster's projectile until the Mage's
            // wind-up read as an ember thrown up rather than as lightning being wound.
            viewSo.FindProperty("sparkSprite").objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<UnityEngine.Sprite>("Assets/Art/fx_spark.png");

            // What lies on the field: the relic, the light it stands in, and the flame burning
            // ground is drawn in. Without these wired the relic is announced and never drawn.
            viewSo.FindProperty("glowSprite").objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<UnityEngine.Sprite>("Assets/Art/fx_glow.png");
            viewSo.FindProperty("flameSprite").objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<UnityEngine.Sprite>("Assets/Art/fx_flame.png");
            viewSo.FindProperty("relicSprite").objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<UnityEngine.Sprite>("Assets/Art/fx_relic.png");

            // birdFlapRate changed meaning from frames-per-second to wingbeats-per-second, so the
            // value already serialized into the scene needed restating. Eased off again since:
            // a hovering bird beating three times a second reads as panic.
            viewSo.FindProperty("birdFlapRate").floatValue = 2.2f;

            // ui_solid did the job while the line was one stretched bar. A dash is a mark rather
            // than a rule, and a hard-edged rectangle will not read as one however short it is cut.
            viewSo.FindProperty("aimLineSprite").objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<UnityEngine.Sprite>("Assets/Art/ui_aim_dot.png");

            viewSo.FindProperty("aimCrossSprite").objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<UnityEngine.Sprite>("Assets/Art/ui_aim_cross.png");

            // Indexed by OrderType, so slot 0 (Wait) stays empty and both skill slots share a glyph.
            // Aiming an order is aiming an order; which of the two buttons it came from is already
            // said by the button that is lit.
            string[] icons = { null, "icon_move", "icon_attack", "icon_skill", "icon_skill" };
            SerializedProperty orderIcons = viewSo.FindProperty("orderIcons");
            orderIcons.arraySize = icons.Length;
            for (int i = 0; i < icons.Length; i++)
                orderIcons.GetArrayElementAtIndex(i).objectReferenceValue = icons[i] == null
                    ? null
                    : AssetDatabase.LoadAssetAtPath<UnityEngine.Sprite>("Assets/Art/" + icons[i] + ".png");

            // The body face, not the display one: this is a number read at a glance at 5px on a
            // tile, which is exactly what Cinzel is bad at.
            viewSo.FindProperty("aimFont").objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(BodyFontPath);

            viewSo.ApplyModifiedProperties();
        }

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("Rewired BattleHUD and BattleView.");
    }

    /// <summary>
    /// The Canvas is its own root object, a sibling of the one holding LobbyUI or BattleHUD - so it
    /// has to be found across the whole scene rather than under the behaviour's own root.
    /// </summary>
    static Transform FindCanvas(Scene scene)
    {
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            var canvas = root.GetComponentInChildren<Canvas>(true);
            if (canvas != null) return canvas.transform;
        }
        return null;
    }

    static T FindBehaviour<T>(Scene scene) where T : Component
    {
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            T found = root.GetComponentInChildren<T>(true);
            if (found != null) return found;
        }
        return null;
    }

    static void SetText(SerializedObject so, Transform canvas, string field, string path)
    {
        SerializedProperty property = so.FindProperty(field);
        if (property == null) { Debug.LogError("No field '" + field + "' on " + so.targetObject); return; }

        TMP_Text label = Label(canvas, path);
        if (label == null) Debug.LogError("Nothing at '" + path + "' for field '" + field + "'.");
        property.objectReferenceValue = label;
    }

    /// <summary>SetText's sibling for anything that is not a label - a Button, an Image.</summary>
    static void SetComponent<T>(SerializedObject so, Transform canvas, string field, string path)
        where T : Component
    {
        SerializedProperty property = so.FindProperty(field);
        if (property == null) { Debug.LogError("No field '" + field + "' on " + so.targetObject); return; }

        Transform found = canvas.Find(path);
        var component = found != null ? found.GetComponent<T>() : null;
        if (component == null)
            Debug.LogError("No " + typeof(T).Name + " at '" + path + "' for field '" + field + "'.");

        property.objectReferenceValue = component;
    }

    static void SetArray(SerializedObject so, Transform canvas, string field, string[] paths)
    {
        SerializedProperty property = so.FindProperty(field);
        if (property == null) { Debug.LogError("No field '" + field + "' on " + so.targetObject); return; }

        property.arraySize = paths.Length;
        for (int i = 0; i < paths.Length; i++)
        {
            TMP_Text label = Label(canvas, paths[i]);
            if (label == null) Debug.LogError("Nothing at '" + paths[i] + "' for '" + field + "[" + i + "]'.");
            property.GetArrayElementAtIndex(i).objectReferenceValue = label;
        }
    }

    static TMP_Text Label(Transform canvas, string path)
    {
        Transform found = canvas.Find(path);
        return found != null ? found.GetComponent<TMP_Text>() : null;
    }

    static int ConvertScene(string scenePath)
    {
        Scene scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);

        var display = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(DisplayFontPath);
        var body = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(BodyFontPath);
        if (display == null || body == null)
        {
            Debug.LogError("Font assets missing - run the font generation step first.");
            return 0;
        }

        // The input field holds references to its own text and placeholder children. Those children
        // are about to be destroyed and replaced, so the field has to come off first and go back on
        // afterwards, rewired to whatever replaced them.
        var inputHosts = new List<GameObject>();
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            foreach (InputField field in root.GetComponentsInChildren<InputField>(true))
            {
                inputHosts.Add(field.gameObject);
                Object.DestroyImmediate(field);
            }
        }

        int count = 0;
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            foreach (Text legacy in root.GetComponentsInChildren<Text>(true))
            {
                Replace(legacy, display, body);
                count++;
            }
        }

        foreach (GameObject host in inputHosts) RestoreInputField(host);
        FitButtonLabels(scene);

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        return count;
    }

    /// <summary>
    /// Lets a button caption shrink rather than wrap.
    ///
    /// Cinzel is a wider face than the Arial it replaced, and the order bar's buttons were sized to
    /// the old metrics - "Attack  [2]" broke onto a second line and sat half outside its button.
    /// Auto-sizing with a floor keeps every caption on one line: most stay at full size and only the
    /// long ones give up a point or two, which is far less visible than one button's text wrapping
    /// while its neighbours do not.
    ///
    /// Deliberately limited to button captions. Body copy is meant to wrap, and letting it pick its
    /// own size would leave the same information at three different sizes across one panel.
    ///
    /// Once a caption auto-sizes, its <c>fontSize</c> is the size it last shrank to, not the one it
    /// was given - so a caption already fitted keeps its max, and only a caption fitted for the
    /// first time reads its size. Reading it every time made each run a ratchet: the room button,
    /// fitted at 21 and shrunk to 17.5 for its text, came out of the next run capped at 17.5. It
    /// also means an auto-sized caption is resized through <c>fontSizeMax</c>; writing its
    /// <c>fontSize</c> does nothing that survives the next layout.
    /// </summary>
    static void FitButtonLabels(Scene scene)
    {
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            foreach (TMP_Text label in root.GetComponentsInChildren<TMP_Text>(true))
            {
                if (label.name != "Label") continue;
                // Inactive too: by default this only finds a Button on an active object, which left
                // whatever panel was shut at edit time - the whole guide - unfitted.
                if (label.GetComponentInParent<Button>(true) == null) continue;

                float size = label.enableAutoSizing ? label.fontSizeMax : label.fontSize;
                label.textWrappingMode = TextWrappingModes.NoWrap;
                label.enableAutoSizing = true;
                label.fontSizeMax = size;
                label.fontSizeMin = Mathf.Max(8f, size * 0.62f);
            }
        }
    }

    /// <summary>
    /// Swaps one legacy label for a TextMeshPro one, carrying across everything the old component
    /// was configured with so the scene keeps its intent even where the numbers change.
    /// </summary>
    static void Replace(Text legacy, TMP_FontAsset display, TMP_FontAsset body)
    {
        GameObject go = legacy.gameObject;

        string content = legacy.text;
        int size = legacy.fontSize;
        Color colour = legacy.color;
        TextAnchor anchor = legacy.alignment;
        bool rich = legacy.supportRichText;
        bool raycast = legacy.raycastTarget;
        bool wrap = legacy.horizontalOverflow == HorizontalWrapMode.Wrap;

        bool isDisplay = DisplayFaceObjects.Contains(go.name);

        Object.DestroyImmediate(legacy);

        var text = go.AddComponent<TextMeshProUGUI>();
        text.font = isDisplay ? display : body;
        text.fontSize = Mathf.Round(size * (isDisplay ? DisplayScale : BodyScale));
        text.color = colour;
        text.text = content;
        text.richText = rich;
        text.raycastTarget = raycast;
        text.alignment = Align(anchor);
        text.textWrappingMode = wrap ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
        if (!isDisplay) text.lineSpacing = BodyLineSpacing;

        // Overflow rather than truncate: a clipped readout hides information, and the two blocks
        // that can outgrow their box - the tile inspector and the battle log - are measured and
        // resized by BattleHUD at runtime anyway.
        text.overflowMode = TextOverflowModes.Overflow;
    }

    static TextAlignmentOptions Align(TextAnchor anchor)
    {
        switch (anchor)
        {
            case TextAnchor.UpperLeft: return TextAlignmentOptions.TopLeft;
            case TextAnchor.UpperCenter: return TextAlignmentOptions.Top;
            case TextAnchor.UpperRight: return TextAlignmentOptions.TopRight;
            case TextAnchor.MiddleLeft: return TextAlignmentOptions.Left;
            case TextAnchor.MiddleCenter: return TextAlignmentOptions.Center;
            case TextAnchor.MiddleRight: return TextAlignmentOptions.Right;
            case TextAnchor.LowerLeft: return TextAlignmentOptions.BottomLeft;
            case TextAnchor.LowerCenter: return TextAlignmentOptions.Bottom;
            default: return TextAlignmentOptions.BottomRight;
        }
    }

    /// <summary>
    /// Puts a TMP_InputField back on a host whose legacy InputField was removed, wired to the
    /// children that the conversion left behind.
    /// </summary>
    static void RestoreInputField(GameObject host)
    {
        var field = host.AddComponent<TMP_InputField>();

        var textArea = host.transform.Find("Text") as RectTransform;
        var placeholder = host.transform.Find("Placeholder");

        if (textArea != null)
        {
            field.textViewport = textArea;
            field.textComponent = textArea.GetComponent<TMP_Text>();
        }
        if (placeholder != null) field.placeholder = placeholder.GetComponent<Graphic>();

        field.targetGraphic = host.GetComponent<Image>();
        field.lineType = TMP_InputField.LineType.SingleLine;
        field.richText = false;   // a nickname is data, not markup - see CharacterChoice.Sanitise
    }
}
