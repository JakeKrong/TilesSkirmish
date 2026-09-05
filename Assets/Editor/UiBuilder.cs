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
        Place(canvas, "JoinButton", leftX, -92f, 400f, 60f);
        Place(canvas, "Status", leftX, -164f, 620f, 48f);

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

            RectTransform detail = Place(row.transform, "Detail", 62f, -28f, 472f, 50f, topLeft, topLeft);
            Label(detail, body, 15, "", TextAlignmentOptions.TopLeft, new Color(0.60f, 0.59f, 0.56f));
        }

        WireSheet(lobby, canvas);

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("Rebuilt the lobby layout.");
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
        Place(canvas, "HelpButton", -318f, -222f, 400f, 44f);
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
        SeedButtonCaption(frameT, "CloseButton", "Back  [Esc]");

        WireHelp(lobby, canvas);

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
    /// The match record in the bottom-left corner of the result screen.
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

        var so = new SerializedObject(hud);
        so.FindProperty("matchSummaryText").objectReferenceValue = summary.GetComponent<TMP_Text>();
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

        // Sight closes the gap the range row left behind.
        Place(panel, "SightIcon", 18f, -165f, 22f, 22f, topLeft, topLeft);
        Place(panel, "SightValue", 48f, -166f, 234f, 24f, topLeft, topLeft);

        Rule(panel, canvas, "SkillRule", -195f);

        for (int slot = 0; slot < TilesSkirmish.ClassLibrary.MaxSkills; slot++)
        {
            RectTransform tile = Place(panel, "SkillTile" + slot,
                16f + slot * 56f, -207f, 48f, 48f, topLeft, topLeft);

            var art = Ensure<Image>(tile.gameObject);
            art.preserveAspect = true;
            art.raycastTarget = false;

            // Anchored to the tile's own bottom-right corner rather than stretched across it. On a
            // stretched axis sizeDelta is an inset from the parent's edges, not a width - a "48"
            // there made the box 96 wide and threw the number three quarters of a tile clear of the
            // art it was meant to be sitting on.
            var corner = new Vector2(1f, 0f);
            RectTransform badge = Place(tile, "CooldownBadge", -3f, 3f, 26f, 22f, corner, corner);

            // A chip behind it. The skill art is photographic, and a bare glyph over a lightning
            // bolt is not a number anyone can read at 26 pixels.
            var chip = Ensure<Image>(badge.gameObject);
            chip.sprite = AssetDatabase.LoadAssetAtPath<UnityEngine.Sprite>("Assets/Art/ui_frame_fill.png");
            chip.type = Image.Type.Sliced;
            chip.color = new Color(0.08f, 0.08f, 0.11f, 0.88f);
            chip.raycastTarget = false;

            RectTransform count = Place(badge, "Cooldown", 0f, 0f, 0f, 0f, Vector2.zero, Vector2.one);
            Label(count, body, 17, "", TextAlignmentOptions.Center, Color.white);

            badge.gameObject.SetActive(false);
        }

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("Rebuilt the unit panel.");
    }

    // ================================================================ order bar

    /// <summary>
    /// Five order buttons instead of four. A class can now fill two skill slots, and the bar was
    /// built for one - the second button is cloned from the first so it inherits the frame, the
    /// tint states and the icon slot without any of that being described twice.
    ///
    /// Hold stays on [5] whether or not the class in play has a second skill. The alternative is a
    /// key that moves depending on who you picked, which is worse than one gap in the row.
    /// </summary>
    [MenuItem("TilesSkirmish/Rebuild Order Bar")]
    public static void RebuildOrderBar()
    {
        Scene scene = EditorSceneManager.OpenScene(GameScene, OpenSceneMode.Single);
        Transform canvas = FindCanvas(scene);
        if (canvas == null) { Debug.LogError("No Canvas in " + GameScene); return; }

        Transform bar = canvas.Find("BattlePanel/OrderBar");
        if (bar == null) { Debug.LogError("No BattlePanel/OrderBar in " + GameScene); return; }

        Transform template = bar.Find("SkillButton");
        if (template == null) { Debug.LogError("No SkillButton to clone in the order bar."); return; }

        if (bar.Find("SkillTwoButton") == null)
        {
            var clone = Object.Instantiate(template.gameObject, bar);
            clone.name = "SkillTwoButton";

            // The scene wires no persistent click handlers - BattleHUD.Start adds them - but a
            // clone would carry any that were there, and two orders on one button is a bad bug.
            var button = clone.GetComponent<Button>();
            if (button != null)
                for (int i = button.onClick.GetPersistentEventCount() - 1; i >= 0; i--)
                    UnityEditor.Events.UnityEventTools.RemovePersistentListener(button.onClick, i);
        }

        // Hold sits third, beside Move and Attack, because those three are the orders every class
        // always has and they hold the number row: 1, 2, 3. The skills follow on Q and W. Reading
        // the bar left to right now matches reading the keyboard left to right.
        //
        // 160-wide buttons on a 172 pitch: the same 12px gap the four-button bar had, recentred.
        string[] order = { "MoveButton", "AttackButton", "WaitButton", "SkillButton", "SkillTwoButton" };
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

        SeedButtonCaption(bar, "MoveButton", "Move  [1]");
        SeedButtonCaption(bar, "AttackButton", "Attack  [2]");
        SeedButtonCaption(bar, "WaitButton", "Hold  [3]");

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

        SetText(so, canvas, "turnText", "BattlePanel/TopBar/Turn");
        SetText(so, canvas, "aliveText", "BattlePanel/TopBar/Alive");
        SetText(so, canvas, "zoneText", "BattlePanel/TopBar/Zone");

        SetText(so, canvas, "selfNameText", "BattlePanel/SelfPanel/Name");
        SetText(so, canvas, "selfHpText", "BattlePanel/SelfPanel/HpValue");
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
            element.FindPropertyRelative("badge").objectReferenceValue = badge.gameObject;
            element.FindPropertyRelative("cooldown").objectReferenceValue =
                badge.Find("Cooldown").GetComponent<TMP_Text>();
        }

        SetText(so, canvas, "inspectTitleText", "BattlePanel/InspectPanel/Coords");
        SetText(so, canvas, "inspectTerrainText", "BattlePanel/InspectPanel/Terrain");
        SetText(so, canvas, "inspectTraitsText", "BattlePanel/InspectPanel/Traits");
        SetText(so, canvas, "inspectUnitText", "BattlePanel/InspectPanel/Unit");

        SetText(so, canvas, "logText", "BattlePanel/LogPanel/LogText");
        SetText(so, canvas, "orderHintText", "BattlePanel/OrderBar/OrderHint");
        SetText(so, canvas, "resultText", "ResultPanel/ResultCard/ResultText");

        SetText(so, canvas, "skillButtonLabel", "BattlePanel/OrderBar/SkillButton/Label");
        SetText(so, canvas, "skillTwoButtonLabel", "BattlePanel/OrderBar/SkillTwoButton/Label");

        SetComponent<Button>(so, canvas, "skillTwoButton", "BattlePanel/OrderBar/SkillTwoButton");
        SetComponent<Image>(so, canvas, "skillButtonIcon", "BattlePanel/OrderBar/SkillButton/SkillArt");
        SetComponent<Image>(so, canvas, "skillTwoButtonIcon", "BattlePanel/OrderBar/SkillTwoButton/SkillArt");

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
