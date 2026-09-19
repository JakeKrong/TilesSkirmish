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
public static class UiBuilder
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

        // Every y below is the distance from the panel's top edge down to that item's own top edge,
        // and every x the distance in from its left edge. That only reads correctly because Place
        // matches pivot to anchor.
        Transform sheetT = sheet.transform;
        var topLeft = new Vector2(0f, 1f);
        var topStretch = new Vector2(1f, 1f);

        RectTransform header = Place(sheetT, "Header", 0f, -3f, -6f, 34f, topLeft, topStretch);
        HeaderStrip(header, sheetT);
        RectTransform headerTitle = Place(header.transform, "Title", 14f, 0f, 300f, 22f,
            new Vector2(0f, 0.5f), new Vector2(0f, 0.5f));
        Label(headerTitle, display, 14, "CHARACTER", TextAlignmentOptions.Left, new Color(0.74f, 0.71f, 0.66f));

        RectTransform name = Place(sheetT, "SheetName", 22f, -46f, 420f, 40f, topLeft, topLeft);
        Label(name, display, 30, "Knight", TextAlignmentOptions.TopLeft, new Color(0.94f, 0.91f, 0.85f));

        RectTransform blurb = Place(sheetT, "SheetBlurb", 22f, -88f, 544f, 46f, topLeft, topLeft);
        Label(blurb, body, 18, "", TextAlignmentOptions.TopLeft, new Color(0.63f, 0.62f, 0.59f));

        Rule(sheetT, canvas, "StatRule", -144f);

        string[] statNames = { "Health", "Strength", "Sight" };
        string[] statIcons = { "icon_hp", "icon_strength", "icon_sight" };
        for (int i = 0; i < 3; i++)
        {
            float x = 26f + i * 186f;
            RectTransform icon = Place(sheetT, "StatIcon" + i, x, -160f, 26f, 26f, topLeft, topLeft);
            Sprite(icon, canvas, statIcons[i]);

            RectTransform label = Place(sheetT, "StatName" + i, x + 34f, -158f, 130f, 20f, topLeft, topLeft);
            Label(label, body, 15, statNames[i], TextAlignmentOptions.TopLeft, new Color(0.58f, 0.57f, 0.54f));

            // Label only seeds an empty caption, so it will not repaint one that already reads
            // "Damage". These three are the builder's to own, so they are set outright.
            label.GetComponent<TMP_Text>().text = statNames[i];

            RectTransform value = Place(sheetT, "StatValue" + i, x + 34f, -180f, 130f, 32f, topLeft, topLeft);
            Label(value, body, 25, "", TextAlignmentOptions.TopLeft, Color.white);

            // One rectangle covering the icon, the name and the number, so pointing anywhere near
            // a stat explains it. Nothing is drawn - it exists only to be hit-tested.
            Place(sheetT, "StatHover" + i, x - 4f, -152f, 176f, 62f, topLeft, topLeft);
        }

        StatTip(sheetT, canvas, body);

        Rule(sheetT, canvas, "AbilityRule", -222f);

        RectTransform abilityHeading = Place(sheetT, "AbilityHeading", 22f, -234f, 300f, 20f, topLeft, topLeft);
        Label(abilityHeading, display, 13, "ABILITIES", TextAlignmentOptions.TopLeft, new Color(0.60f, 0.58f, 0.55f));

        for (int i = 0; i < AbilityRows; i++)
        {
            RectTransform row = Place(sheetT, "Ability" + i, 0f, -262f - i * 84f, -28f, 80f,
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
        BotButton(hall, template, "AddBotButton", "Add a Bot", HelpTint, 130f);
        BotButton(hall, template, "RemoveBotButton", "Remove a Bot", LeaveTint, 70f);

        var so = new SerializedObject(hud);
        so.FindProperty("addBotButton").objectReferenceValue = Find<Button>(hall, "AddBotButton");
        so.FindProperty("removeBotButton").objectReferenceValue = Find<Button>(hall, "RemoveBotButton");
        so.ApplyModifiedPropertiesWithoutUndo();

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("Hall bot buttons rebuilt.");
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
    /// Built here rather than dragged because it is two columns of text inside a framed panel on
    /// top of a full-screen scrim, and every one of those numbers wants to be readable next to the
    /// numbers around it. The copy itself is not here - LobbyUI writes it at runtime so the cover
    /// figures can come from TerrainLibrary rather than from a designer's memory.
    /// </summary>
    [MenuItem("TilesSkirmish/Rebuild How To Play")]
    public static void RebuildHowToPlay()
    {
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

        RectTransform frame = Place(panel.transform, "Frame", 0f, 0f, 1140f, 616f);
        Panel(frame, canvas);

        Transform frameT = frame.transform;
        var topLeft = new Vector2(0f, 1f);
        var topStretch = new Vector2(1f, 1f);

        RectTransform header = Place(frameT, "Header", 0f, -3f, -6f, 34f, topLeft, topStretch);
        HeaderStrip(header, frameT);
        RectTransform headerTitle = Place(header.transform, "Title", 16f, 0f, 400f, 22f,
            new Vector2(0f, 0.5f), new Vector2(0f, 0.5f));
        Label(headerTitle, display, 14, "HOW TO PLAY", TextAlignmentOptions.Left,
            new Color(0.74f, 0.71f, 0.66f));

        // Two columns of 520 on a 1140 frame: 26 outside margins, 48 down the middle. The gutter is
        // wider than the margins on purpose - it is the only thing telling the eye these are two
        // columns rather than one very wide ragged one.
        RectTransform left = Place(frameT, "LeftColumn", 26f, -50f, 520f, 548f, topLeft, topLeft);
        Label(left, body, 16, "", TextAlignmentOptions.TopLeft, new Color(0.82f, 0.80f, 0.76f));

        RectTransform right = Place(frameT, "RightColumn", 594f, -50f, 520f, 548f, topLeft, topLeft);
        Label(right, body, 16, "", TextAlignmentOptions.TopLeft, new Color(0.82f, 0.80f, 0.76f));

        if (frameT.Find("CloseButton") == null) CloneButton(quit.gameObject, frameT, "CloseButton");
        Place(frameT, "CloseButton", 0f, 22f, 220f, 44f, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f));
        SeedButtonCaption(frameT, "CloseButton", "Back");
        Tint(canvas, "HelpButton", HelpTint);

        WireHelp(lobby, canvas);
        KeepOverlayOnTop(canvas);

        // Left on in the scene it would cover the lobby in the editor and confuse the next person
        // to open it. LobbyUI.Start switches it off at runtime regardless.
        panel.gameObject.SetActive(false);

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("How to Play rebuilt.");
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

        so.FindProperty("helpButton").objectReferenceValue = Find<Button>(canvas, "HelpButton");
        so.FindProperty("helpPanel").objectReferenceValue = FindObject(canvas, "HelpPanel");
        so.FindProperty("helpCloseButton").objectReferenceValue = Find<Button>(canvas, "HelpPanel/Frame/CloseButton");
        so.FindProperty("helpLeftText").objectReferenceValue = Label(canvas, "HelpPanel/Frame/LeftColumn");
        so.FindProperty("helpRightText").objectReferenceValue = Label(canvas, "HelpPanel/Frame/RightColumn");

        so.ApplyModifiedPropertiesWithoutUndo();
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
        Sprite(damageIcon, canvas, "icon_attack");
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
                180f + slot * 54f, -122f, 48f, 48f, topLeft, topLeft);

            var art = Ensure<Image>(tile.gameObject);
            art.preserveAspect = true;

            // The tile is how a mouse casts a skill now that the order bar has no button for one,
            // so unlike every other image in these panels it has to be hit-testable. Board clicks
            // are already gated on IsPointerOverGameObject, so this takes nothing from the map.
            art.raycastTarget = true;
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
            RectTransform key = Place(tile, "KeyBadge", -2f, 2f, 20f, 18f, corner, corner);

            var chip = Ensure<Image>(key.gameObject);
            chip.sprite = AssetDatabase.LoadAssetAtPath<UnityEngine.Sprite>("Assets/Art/ui_frame_fill.png");
            chip.type = Image.Type.Sliced;
            chip.color = new Color(0.08f, 0.08f, 0.11f, 0.85f);
            chip.raycastTarget = false;

            RectTransform keyText = Place(key, "KeyLabel", 0f, 0f, 0f, 0f, Vector2.zero, Vector2.one);
            Label(keyText, body, 13, "", TextAlignmentOptions.Center, KeyInk);
        }

        Resize(panel, 204f);
        ClearTimer(canvas);
        RaiseInspector(canvas);

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("Rebuilt the unit panel and the inspector's stat row.");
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
        string[] art = { "icon_hp", "icon_strength", "icon_attack", "icon_range" };
        string[] names = { "Hp", "Strength", "Damage", "Range" };

        for (int i = 0; i < names.Length; i++)
        {
            RectTransform icon = Place(row, names[i] + "Icon", iconX[i], 0f, 20f, 20f, topLeft, topLeft);
            Sprite(icon, canvas, art[i]);

            RectTransform value = Place(row, names[i] + "Value", valueX[i], -1f, valueW[i], 22f,
                topLeft, topLeft);
            Label(value, body, 16, "", TextAlignmentOptions.Left, StatInk);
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

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        FitButtonLabels(scene);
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

        so.FindProperty("sheetTitleText").objectReferenceValue = Label(canvas, "SheetPanel/SheetName");
        so.FindProperty("blurbText").objectReferenceValue = Label(canvas, "SheetPanel/SheetBlurb");

        SerializedProperty stats = so.FindProperty("statValues");
        stats.arraySize = 3;
        for (int i = 0; i < 3; i++)
            stats.GetArrayElementAtIndex(i).objectReferenceValue =
                Label(canvas, "SheetPanel/StatValue" + i);

        SerializedProperty boxes = so.FindProperty("statHitboxes");
        boxes.arraySize = 3;
        for (int i = 0; i < 3; i++)
            boxes.GetArrayElementAtIndex(i).objectReferenceValue =
                canvas.Find("SheetPanel/StatHover" + i);

        Transform tip = canvas.Find("SheetPanel/StatTip");
        so.FindProperty("statTip").objectReferenceValue = tip != null ? tip.gameObject : null;
        so.FindProperty("statTipText").objectReferenceValue = Label(canvas, "SheetPanel/StatTip/TipText");

        // Not the sheet, but wired here for the same reason the sheet is: this is the one routine
        // both Rebuild Lobby Layout and Rewire UI References call, so neither can forget it.
        so.FindProperty("codeInput").objectReferenceValue = Find<TMP_InputField>(canvas, "CodeField");
        so.FindProperty("roomButton").objectReferenceValue = Find<Button>(canvas, "RoomButton");
        so.FindProperty("roomButtonLabel").objectReferenceValue = Label(canvas, "RoomButton/Label");

        SerializedProperty rows = so.FindProperty("abilityRows");
        rows.arraySize = AbilityRows;
        for (int i = 0; i < AbilityRows; i++)
        {
            Transform row = canvas.Find("SheetPanel/Ability" + i);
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

        SetText(so, canvas, "turnText", "BattlePanel/TopBar/Turn");
        SetText(so, canvas, "aliveText", "BattlePanel/TopBar/Alive");
        SetText(so, canvas, "zoneText", "BattlePanel/TopBar/Zone");

        SetText(so, canvas, "selfNameText", "BattlePanel/SelfPanel/Name");
        SetText(so, canvas, "selfHpText", "BattlePanel/SelfPanel/HpValue");
        SetText(so, canvas, "selfStrengthText", "BattlePanel/SelfPanel/StrengthValue");
        SetText(so, canvas, "selfDamageText", "BattlePanel/SelfPanel/DamageValue");
        SetText(so, canvas, "selfSightText", "BattlePanel/SelfPanel/SightValue");

        SerializedProperty tiles = so.FindProperty("skillTiles");
        tiles.arraySize = TilesSkirmish.ClassLibrary.MaxSkills;
        for (int slot = 0; slot < TilesSkirmish.ClassLibrary.MaxSkills; slot++)
        {
            Transform tile = canvas.Find("BattlePanel/SelfPanel/SkillTile" + slot);
            if (tile == null) { Debug.LogError("No SkillTile" + slot + " - run Rebuild Unit Panel."); continue; }

            SerializedProperty element = tiles.GetArrayElementAtIndex(slot);
            Transform badge = tile.Find("CooldownBadge");

            element.FindPropertyRelative("root").objectReferenceValue = tile.gameObject;
            element.FindPropertyRelative("icon").objectReferenceValue = tile.GetComponent<Image>();
            element.FindPropertyRelative("button").objectReferenceValue = tile.GetComponent<Button>();
            element.FindPropertyRelative("badge").objectReferenceValue = badge.gameObject;

            Transform key = tile.Find("KeyBadge/KeyLabel");
            element.FindPropertyRelative("keyLabel").objectReferenceValue =
                key != null ? key.GetComponent<TMP_Text>() : null;
            element.FindPropertyRelative("cooldown").objectReferenceValue =
                badge.Find("Cooldown").GetComponent<TMP_Text>();
        }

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
        SetText(so, canvas, "resultText", "ResultPanel/ResultCard/ResultText");



        so.ApplyModifiedProperties();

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
    /// </summary>
    static void FitButtonLabels(Scene scene)
    {
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            foreach (TMP_Text label in root.GetComponentsInChildren<TMP_Text>(true))
            {
                if (label.name != "Label") continue;
                if (label.GetComponentInParent<Button>() == null) continue;

                label.textWrappingMode = TextWrappingModes.NoWrap;
                label.enableAutoSizing = true;
                label.fontSizeMax = label.fontSize;
                label.fontSizeMin = Mathf.Max(8f, label.fontSize * 0.62f);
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
