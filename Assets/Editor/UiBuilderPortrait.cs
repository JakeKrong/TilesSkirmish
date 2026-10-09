using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Visibility = TilesSkirmish.LayoutVariants.Visibility;

/// <summary>
/// The portrait layout: what each screen looks like on a phone held upright.
///
/// The scenes stay authored as the landscape layout. This routine places the portrait version with
/// the same <c>Place</c> calls everything else here uses, reads back what that produced into the
/// canvas's <see cref="TilesSkirmish.LayoutVariants"/>, and then puts every rect it touched back
/// exactly as it found it before saving. So the scene file still describes the desktop game, and
/// the portrait arrangement is data the canvas swaps in at runtime when the screen is tall.
///
/// Numbers here are in the portrait canvas's units: 450 across, matched on width, and anything from
/// about 800 to 1000 tall depending on the phone. That is why everything hangs off the top or the
/// bottom edge and only the board's gap stretches - a fixed position in the middle would land
/// somewhere different on every phone.
///
/// Re-run it after any landscape routine that adds an element to a screen it covers: the new
/// element has no portrait placement until this gives it one.
/// </summary>
public static partial class UiBuilder
{
    /// <summary>The portrait canvas, as LayoutVariants scales it.</summary>
    static readonly Vector2 PortraitReference = new Vector2(450f, 975f);

    const float Gutter = 12f;

    [MenuItem("TilesSkirmish/Rebuild Portrait Layout")]
    public static void RebuildPortraitLayout()
    {
        PortraitGame();
        PortraitLobby();
    }

    // ================================================================ the battle screen

    // Heights down the screen from the top edge, and up it from the bottom one. The board takes
    // whatever is left between the inspector and the order bar.
    //
    // What you are looking at is above the board and what you are is below it: the match's own
    // strip, then the inspector - a tile, whoever stands on it, a skill - then the board, the
    // orders, and your fighter along the bottom edge. Your fighter used to sit between the timer
    // and the inspector, which put the one panel that never changes in the middle of the two
    // that are read every turn, and the inspector 84 units further from the top than it needed
    // to be.
    const float TopBarHeight = 64f;
    const float TimerHeight = 6f;
    const float InspectTop = TopBarHeight + TimerHeight + 6f;

    /// <summary>
    /// The inspector's fixed height on a phone. It used to rest at 132 and grow past it, and since
    /// the board's gap starts under it, it covered the board's top rows on every tile but open
    /// ground. Now it never grows: its text boxes are sized to it and BattleHUD shrinks text that
    /// would not fit. The board's gap is not moved either way - a viewport that jumped with every
    /// tile inspected would be worse than either.
    /// </summary>
    const float InspectRest = TilesSkirmish.BattleHUD.PortraitInspectRest;

    /// <summary>
    /// Where the inspector's second column starts. On a wide screen the occupant sits under the
    /// terrain; a phone has width to spare and no height, so in portrait they sit side by side.
    /// Far enough across that "In the mists - takes damage" fits the tile's column on one line:
    /// at 200 it wrapped, and that one line was the difference between fitting and not.
    /// </summary>
    const float InspectRightX = 222f;

    /// <summary>
    /// Where the inspector's two text columns stop: clear of the frame's border, which is drawn
    /// inside the panel's rect. At 10 the text that just fitted its box sat on the border.
    /// </summary>
    const float InspectTextFoot = 16f;
    const float BoardTop = InspectTop + InspectRest + 8f;

    // Up from the bottom edge: your fighter's strip, then the order bar on top of it. The bar is
    // a band and the strip a framed panel drawn before it, so the two must not overlap - the
    // band would be drawn over the strip.
    const float SelfFoot = 4f;
    const float SelfHeight = 76f;
    const float OrderBarFoot = SelfFoot + SelfHeight + 4f;
    const float OrderBarHeight = 128f;
    const float BoardFoot = OrderBarFoot + OrderBarHeight;

    /// <summary>
    /// Order bar slots: Move, Attack, Hold, the skills, the passive. Placed from the middle of
    /// the bar, as a row of <see cref="RestingSlots"/>, and BattleHUD.CentreOrderRow moves them
    /// along for whatever the class in play really shows.
    /// </summary>
    const float SlotSize = 66f;
    const float SlotPitch = 72f;

    /// <summary>
    /// How many slots the row is centred on at rest: three orders and two more, which is every
    /// class today - two skills, or a skill and a passive. It was laid out from the left edge for
    /// the six a class with both would show, so with five the row stopped a slot short of the
    /// right edge and read as leaning left.
    /// </summary>
    const int RestingSlots = 5;

    /// <summary>Where slot <paramref name="index"/> of the resting row sits, from the middle of the bar.</summary>
    static float SlotX(int index)
    {
        return (index - (RestingSlots - 1) * 0.5f) * SlotPitch;
    }

    static void PortraitGame()
    {
        Scene scene = EditorSceneManager.OpenScene(GameScene, OpenSceneMode.Single);
        Transform canvas = FindCanvas(scene);
        var hud = FindBehaviour<TilesSkirmish.BattleHUD>(scene);
        var match = FindBehaviour<TilesSkirmish.MatchController>(scene);
        var view = FindBehaviour<TilesSkirmish.BattleView>(scene);
        Transform battle = canvas != null ? canvas.Find("BattlePanel") : null;
        Camera camera = FindBehaviour<Camera>(scene);
        if (battle == null || hud == null || match == null || view == null || camera == null)
        {
            Debug.LogError("Game scene is not as expected.");
            return;
        }

        Transform bar = battle.Find("OrderBar");
        Transform log = battle.Find("LogPanel");
        Transform template = bar != null ? bar.Find("WaitButton") : null;
        if (bar == null || log == null || template == null) { Debug.LogError("No OrderBar, LogPanel or WaitButton."); return; }

        // ---- what only the portrait layout has, built in its landscape state: out of sight
        PortraitOnlyButton(bar, template, "LogButton", "Log", HelpTint);
        PortraitOnlyButton(log, template, "CloseButton", "Close", LeaveTint);

        // Empty: it draws nothing and catches nothing. BoardCamera fits the board into it.
        if (battle.Find("BoardArea") == null)
        {
            RectTransform area = Place(battle, "BoardArea", 0f, 0f, 0f, 0f, Vector2.zero, Vector2.one);
            area.SetAsFirstSibling();
        }

        var rec = new PortraitRecorder();
        var top = new Vector2(0f, 1f);
        var topRight = new Vector2(1f, 1f);
        var bottomLeft = new Vector2(0f, 0f);
        var bottomCentre = new Vector2(0.5f, 0f);
        var bottomRight = new Vector2(1f, 0f);

        // ---- top bar: two rows, because four readouts and a button do not fit across 450
        Transform topBar = battle.Find("TopBar");
        rec.Put(battle, "TopBar", 0f, 0f, 0f, TopBarHeight, top, topRight);
        rec.Put(topBar, "ClockIcon", 14f, -10f, 20f, 20f, top, top);
        rec.Put(topBar, "Turn", 40f, -7f, 260f, 26f, top, top);
        rec.Put(topBar, "ForfeitButton", -10f, -6f, 96f, 28f, topRight, topRight);
        rec.Put(topBar, "PlayersIcon", 14f, -38f, 20f, 20f, top, top);
        rec.Put(topBar, "Alive", 40f, -35f, 120f, 26f, top, top);
        rec.Put(topBar, "ZoneIcon", 170f, -38f, 20f, 20f, top, top);
        rec.Put(topBar, "Zone", 196f, -35f, 240f, 26f, top, top);
        rec.Hide(topBar, "Sep286");
        rec.Hide(topBar, "Sep470");

        rec.Put(battle, "TimerTrack", 0f, -TopBarHeight, 0f, TimerHeight, top, topRight);

        // ---- your fighter, as one strip along the bottom edge: art, name, then the four numbers
        // on a single row. The header and rules go - a strip this short is plainly one thing and
        // needs no title.
        Transform self = battle.Find("SelfPanel");
        rec.Put(battle, "SelfPanel", 0f, SelfFoot, -Gutter * 2f, SelfHeight, bottomLeft, bottomRight);
        rec.Hide(self, "Header");
        rec.Hide(self, "HeaderRule");
        rec.Hide(self, "StatRule");
        rec.Put(self, "ClassIcon", 12f, -12f, 52f, 52f, top, top);
        rec.Put(self, "Name", 74f, -8f, 300f, 28f, top, top);
        rec.Put(self, "HpIcon", 74f, -44f, 20f, 20f, top, top);
        // Wide, so "You fight again next round" has room once the other numbers are blanked.
        rec.Put(self, "HpValue", 98f, -43f, 320f, 24f, top, top);
        rec.Put(self, "StrengthIcon", 190f, -44f, 20f, 20f, top, top);
        rec.Put(self, "StrengthValue", 214f, -43f, 34f, 24f, top, top);
        rec.Put(self, "DamageIcon", 254f, -44f, 20f, 20f, top, top);
        rec.Put(self, "DamageValue", 278f, -43f, 40f, 24f, top, top);
        rec.Put(self, "SightIcon", 324f, -44f, 20f, 20f, top, top);
        rec.Put(self, "SightValue", 348f, -43f, 60f, 24f, top, top);

        // ---- the inspector, full width under the timer. BattleHUD keeps its top edge and sets
        // its height, and works that out from a centred pivot - so the pivot is put back to the
        // centre after Place has matched it to the top anchor, and the position moved to keep the
        // same top.
        Transform inspect = battle.Find("InspectPanel");
        RectTransform inspectRt = rec.Put(battle, "InspectPanel", 0f, -InspectTop, -Gutter * 2f, InspectRest, top, topRight);
        if (inspectRt != null)
        {
            inspectRt.pivot = new Vector2(0.5f, 0.5f);
            inspectRt.anchoredPosition = new Vector2(0f, -InspectTop - InspectRest * 0.5f);
            rec.Record(inspectRt, null, Visibility.Keep);
        }

        // Two columns: the tile on the left, whoever is on it - or a skill's description - on the
        // right, each box running down to the panel's foot. BattleHUD keeps the panel at
        // InspectRest and shrinks whatever text would not fit its box.
        float leftWidth = InspectRightX - 16f - 10f;
        float rightWidth = PortraitReference.x - Gutter * 2f - InspectRightX - 34f - 14f;
        rec.Put(inspect, "TerrainIcon", 16f, -42f, 32f, 32f, top, top);
        rec.Put(inspect, "Terrain", 56f, -44f, leftWidth - 40f, 24f, top, top);
        rec.Put(inspect, "Traits", 16f, -80f, leftWidth, InspectRest - 80f - InspectTextFoot, top, top);
        rec.Hide(inspect, "UnitRule");
        rec.Put(inspect, "UnitIcon", InspectRightX, -42f, 32f, 32f, top, top);
        rec.Put(inspect, "Unit", InspectRightX + 34f, -40f, rightWidth, InspectRest - 40f - InspectTextFoot, top, top);

        // The occupant's four numbers, pulled closer so the row fits the right column. Health has
        // room to spare: at 38 it held every class's full health but a Mage's - "20/20" measures
        // 39.8, a nought being wider than the digits the others have - which broke at the stroke
        // and read as 20 over /20 on two lines.
        Transform stats = inspect.Find("UnitStats");
        rec.Put(inspect, "UnitStats", InspectRightX, -110f, 196f, 22f, top, top);
        string[] statNames = { "Hp", "Strength", "Damage", "Range" };
        float[] iconX = { 0f, 68f, 110f, 152f };
        float[] valueX = { 20f, 88f, 130f, 172f };
        float[] valueW = { 46f, 20f, 20f, 22f };
        for (int i = 0; i < statNames.Length; i++)
        {
            rec.Put(stats, statNames[i] + "Icon", iconX[i], 0f, 20f, 20f, top, top);
            rec.Put(stats, statNames[i] + "Value", valueX[i], -1f, valueW[i], 22f, top, top);
        }

        // ---- the board's gap: everything between the inspector and the order bar
        rec.Put(battle, "BoardArea", 0f, (BoardFoot - BoardTop) * 0.5f, 0f, -(BoardTop + BoardFoot),
            Vector2.zero, Vector2.one);
        rec.Put(battle, "BotsNotice", 0f, -BoardTop - 6f, 400f, 26f, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f));

        // ---- the order bar under the board, in thumb reach: Move, Attack, Hold, the skills and
        // the passive in one row, the hint and the log's button above it
        rec.Put(battle, "OrderBar", 0f, OrderBarFoot, 0f, OrderBarHeight, bottomLeft, bottomRight);
        rec.Put(bar, "OrderHint", Gutter, -8f, 330f, 34f, top, top);
        rec.Put(bar, "LogButton", -Gutter, -8f, 84f, 32f, topRight, topRight, Visibility.Shown);
        rec.Put(bar.Find("LogButton"), "Label", 0f, 0f, -12f, -6f, Vector2.zero, Vector2.one);

        // Square in portrait: the order's glyph on top and its name under it, where landscape lays
        // the two side by side. BattleHUD centres the caption and drops the key from it.
        //
        // The whole row hangs from the middle of the bar, so each x is a distance from the
        // centre line. That is what lets BattleHUD.CentreOrderRow centre it on a different
        // number of slots without knowing how wide the bar is.
        string[] orders = { "MoveButton", "AttackButton", "WaitButton" };
        for (int i = 0; i < orders.Length; i++)
        {
            rec.Put(bar, orders[i], SlotX(i), 14f, SlotSize, SlotSize, bottomCentre, bottomCentre);
            Transform button = bar.Find(orders[i]);
            if (button == null) continue;

            rec.Put(button, "Icon", 0f, -9f, 30f, 30f, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f));
            rec.Put(button, "Label", 0f, 7f, -10f, 20f, bottomLeft, bottomRight);
        }

        // The skill tiles and the passive leave the unit panel for the bar: on a phone the thumb is
        // at the bottom, and these are buttons. They move together, because BattleHUD slides the
        // passive along from the first skill tile's position, which only means anything when the
        // two share a parent.
        for (int slot = 0; slot < TilesSkirmish.ClassLibrary.MaxSkills; slot++)
            rec.Put(self, "SkillTile" + slot, SlotX(orders.Length + slot), 14f, SlotSize, SlotSize,
                bottomCentre, bottomCentre, Visibility.Keep, bar);
        rec.Put(self, "PassiveTile", SlotX(orders.Length + TilesSkirmish.ClassLibrary.MaxSkills), 14f,
            SlotSize, SlotSize, bottomCentre, bottomCentre, Visibility.Keep, bar);

        // ---- the log, as a drawer over the board above the bar. BattleHUD opens and shuts it.
        const float drawerHeight = 470f;
        rec.Put(battle, "LogPanel", 0f, BoardFoot + 8f, -Gutter * 2f, drawerHeight, bottomLeft, bottomRight);
        rec.Put(log, "LogText", 16f, -41f, PortraitReference.x - Gutter * 2f - 32f, drawerHeight - 55f, top, top);
        rec.Put(log, "CloseButton", -8f, -4f, 76f, 26f, topRight, topRight, Visibility.Shown);
        rec.Put(log.Find("CloseButton"), "Label", 0f, 0f, -12f, -4f, Vector2.zero, Vector2.one);

        PortraitHall(rec, canvas);
        PortraitResult(rec, canvas);

        // ---- write it down, then put the scene back as the desktop layout
        var variants = Ensure<TilesSkirmish.LayoutVariants>(canvas.gameObject);
        variants.portraitReference = PortraitReference;
        variants.portraitMatch = 0f;
        rec.Finish(variants);
        EditorUtility.SetDirty(variants);

        WirePortraitHud(hud, canvas);

        var follow = Ensure<TilesSkirmish.BoardCamera>(camera.gameObject);
        var followSo = new SerializedObject(follow);
        followSo.FindProperty("match").objectReferenceValue = match;
        followSo.FindProperty("view").objectReferenceValue = view;
        followSo.FindProperty("boardArea").objectReferenceValue = battle.Find("BoardArea");
        followSo.ApplyModifiedPropertiesWithoutUndo();
        FitButtonLabels(scene);

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("Rebuilt the portrait layout: " + variants.portrait.Count + " placements in " + GameScene + ".");
    }

    // ================================================================ the hall and the result

    /// <summary>
    /// The Great Hall in one column: the roster under the heading, the bot buttons side by side
    /// under the roster instead of beside it, and the muster at the bottom in thumb reach. The top
    /// half hangs from the top edge and the buttons from the bottom one, so a taller phone opens a
    /// gap in the middle rather than pushing the muster off the screen.
    /// </summary>
    static void PortraitHall(PortraitRecorder rec, Transform canvas)
    {
        Transform hall = canvas.Find("WaitingPanel");
        if (hall == null) { Debug.LogError("No WaitingPanel."); return; }

        var top = new Vector2(0f, 1f);
        var topCentre = new Vector2(0.5f, 1f);
        var topRight = new Vector2(1f, 1f);
        var bottomCentre = new Vector2(0.5f, 0f);
        const float rosterTop = 106f;
        const float rosterHeight = 330f;

        rec.Put(hall, "Heading", 0f, -32f, PortraitReference.x - Gutter * 2f, 56f, topCentre, topCentre);

        Transform roster = hall.Find("RosterPanel");
        rec.Put(hall, "RosterPanel", 0f, -rosterTop, -Gutter * 2f, rosterHeight, top, topRight);
        rec.Put(roster, "Roster", 22f, -43f, PortraitReference.x - Gutter * 2f - 44f, rosterHeight - 56f, top, top);

        float half = (PortraitReference.x - Gutter * 3f) * 0.5f;
        // The checkbox on a row of its own under the roster, then the two buttons it governs.
        float fillY = -(rosterTop + rosterHeight + 10f);
        rec.Put(hall, "FillBotsToggle", Gutter, fillY, PortraitReference.x - Gutter * 2f, 46f, top, top);
        float botsY = fillY - 52f;
        rec.Put(hall, "AddBotButton", Gutter, botsY, half, 46f, top, top);
        rec.Put(hall, "RemoveBotButton", -Gutter, botsY, half, 46f, topRight, topRight);
        rec.Put(hall.Find("AddBotButton"), "Label", 0f, 0f, -16f, -6f, Vector2.zero, Vector2.one);
        rec.Put(hall.Find("RemoveBotButton"), "Label", 0f, 0f, -16f, -6f, Vector2.zero, Vector2.one);

        rec.Put(hall, "StartButton", 0f, 150f, 340f, 60f, bottomCentre, bottomCentre);
        rec.Put(hall, "LeaveHallButton", 0f, 88f, 260f, 46f, bottomCentre, bottomCentre);
        rec.Put(hall, "StartHint", 0f, 24f, PortraitReference.x - Gutter * 2f, 50f, bottomCentre, bottomCentre);
    }

    /// <summary>
    /// The result screen in one column: the card and its two buttons a little above the middle,
    /// as on a wide screen, and the match record and your own numbers keeping their bottom
    /// corners. Both corners are bottom-aligned text, so they still line up along their last rows
    /// however many lines the record wraps to across the narrower width. Hung from the top
    /// instead, the card left the lower half of a tall phone empty above two lines of small print.
    /// </summary>
    static void PortraitResult(PortraitRecorder rec, Transform canvas)
    {
        Transform result = canvas.Find("ResultPanel");
        if (result == null) { Debug.LogError("No ResultPanel."); return; }

        var middleLeft = new Vector2(0f, 0.5f);
        var middleRight = new Vector2(1f, 0.5f);
        var centre = new Vector2(0.5f, 0.5f);
        var bottomLeft = new Vector2(0f, 0f);
        var bottomRight = new Vector2(1f, 0f);
        const float cardHeight = 260f;
        const float cardMiddle = 120f;

        Transform card = result.Find("ResultCard");
        rec.Put(result, "ResultCard", 0f, cardMiddle, -Gutter * 2f, cardHeight, middleLeft, middleRight);
        rec.Put(card, "ResultText", 0f, -14f, PortraitReference.x - Gutter * 2f - 52f, 190f, centre, centre);

        float below = cardMiddle - cardHeight * 0.5f;
        rec.Put(result, "RematchButton", 0f, below - 50f, 300f, 58f, centre, centre);
        rec.Put(result, "LeaveButton", 0f, below - 120f, 300f, 50f, centre, centre);

        rec.Put(result, "MatchSummary", 24f, 28f, 240f, 170f, bottomLeft, bottomLeft);
        rec.Put(result, "MatchStats", -24f, 28f, 150f, 170f, bottomRight, bottomRight);
    }

    // ================================================================ the lobby

    /// <summary>
    /// The pinned block along the bottom: the name, the public join, the private-room row and the
    /// status line. They are all the one act of getting into a match, they are what the thumb is
    /// there for, and the status line has to be in sight of the button whose progress it reports.
    /// </summary>
    const float DockHeight = 224f;

    // Down the screen from its top edge.
    const float PicksTop = 146f;
    const float PickSize = 92f;
    const float PickPitch = 104f;
    const float SheetTop = PicksTop + PickSize + 6f + 24f + 14f;

    // Down the sheet's scrolling body from its top edge, which is the header's bottom.
    const float AbilityTop = 194f;
    const float AbilityPitch = 104f;

    /// <summary>
    /// The lobby over a pinned dock. The screen reads the way the landscape one does left to
    /// right: the title, the four portraits, then the sheet for whichever is picked, stretched
    /// down to the dock and scrolling inside its own frame. The picker stays put above it, so
    /// trying class after class never scrolls the portraits away, and whatever the sheet grows to
    /// hold only makes its body longer. How to Play (and Quit, where there is one - not on a phone)
    /// sits small above the title: the guide is the first thing a new player looks for.
    ///
    /// One row of four portraits rather than a grid, so the sheet starts straight under them and
    /// a tap on one changes something already on screen.
    /// </summary>
    static void PortraitLobby()
    {
        Scene scene = EditorSceneManager.OpenScene(LobbyScene, OpenSceneMode.Single);
        Transform canvas = FindCanvas(scene);
        var lobby = FindBehaviour<TilesSkirmish.LobbyUI>(scene);
        Transform sheet = canvas != null ? canvas.Find("SheetPanel") : null;
        Transform body = canvas != null ? canvas.Find(SheetBodyPath.TrimEnd('/')) : null;
        if (sheet == null || lobby == null) { Debug.LogError("Lobby scene is not as expected."); return; }
        if (body == null) { Debug.LogError("The sheet has no scrolling body - run Rebuild Lobby Layout first."); return; }

        Transform quit = canvas.Find("QuitButton");
        Transform help = canvas.Find("HelpButton");
        if (quit == null || help == null) { Debug.LogError("No QuitButton / HelpButton - run Rebuild How To Play first."); return; }

        // The whole-page scroll the sheet's own scroll replaced. Empty in the scene - the page's
        // parts were only ever moved into it at runtime - so nothing goes with it.
        Remove(canvas, "PortraitPage");
        PortraitDock(canvas);

        var rec = new PortraitRecorder();
        var top = new Vector2(0f, 1f);
        var topCentre = new Vector2(0.5f, 1f);
        var topRight = new Vector2(1f, 1f);
        var centre = new Vector2(0.5f, 0.5f);
        var bottomLeft = new Vector2(0f, 0f);
        var bottomCentre = new Vector2(0.5f, 0f);
        var bottomRight = new Vector2(1f, 0f);
        float column = PortraitReference.x - Gutter * 2f;

        // ---- the top, in reading order. Captions are inset past the frame's border, which a
        // tighter label let them run onto.
        rec.Put(canvas, "QuitButton", Gutter, -Gutter, 100f, 38f, top, top);
        rec.Put(quit, "Label", 0f, 0f, -28f, -6f, Vector2.zero, Vector2.one);
        rec.Put(canvas, "HelpButton", -Gutter, -Gutter, 176f, 38f, topRight, topRight);
        rec.Put(help, "Label", 0f, 0f, -28f, -6f, Vector2.zero, Vector2.one);

        rec.Put(canvas, "Title", 0f, -54f, column, 58f, topCentre, topCentre);
        rec.Put(canvas, "Subtitle", 0f, -112f, column, 24f, topCentre, topCentre);

        for (int i = 0; i < 4; i++)
        {
            float x = (i - 1.5f) * PickPitch;
            RectTransform pick = rec.Put(canvas, "Class" + i, x, -PicksTop, PickSize, PickSize, topCentre, topCentre);

            // LobbyUI lifts the chosen portrait by scaling it, which grows a rect about its pivot.
            // Centred, as on the wide screen; hung from its top edge, the lift slid it down onto
            // its own name.
            if (pick != null)
            {
                pick.pivot = new Vector2(0.5f, 0.5f);
                pick.anchoredPosition = new Vector2(x, -PicksTop - PickSize * 0.5f);
                rec.Record(pick, null, Visibility.Keep);
                rec.Put(pick, "Icon", 0f, 0f, PickSize - 14f, PickSize - 14f, centre, centre);
            }

            rec.Put(canvas, "ClassLabel" + i, x, -(PicksTop + PickSize + 6f), PickPitch, 24f, topCentre, topCentre);
        }

        // ---- the sheet, from under the portraits to just over the dock, whatever the phone's height
        float sheetFoot = DockHeight + 8f;
        rec.Put(canvas, "SheetPanel", 0f, (sheetFoot - SheetTop) * 0.5f, -Gutter * 2f, -(SheetTop + sheetFoot),
            Vector2.zero, Vector2.one);
        PortraitSheet(rec, body, column);

        // ---- the dock
        rec.Put(canvas, "Dock", 0f, 0f, 0f, DockHeight, bottomLeft, bottomRight, Visibility.Shown);
        rec.Put(canvas, "NameField", 0f, 172f, column, 44f, bottomCentre, bottomCentre);
        rec.Put(canvas, "JoinButton", 0f, 112f, column, 52f, bottomCentre, bottomCentre);
        rec.Put(canvas, "CodeField", Gutter, 60f, 150f, 44f, bottomLeft, bottomLeft);
        rec.Put(canvas, "RoomButton", -Gutter, 60f, column - 158f, 44f, bottomRight, bottomRight);
        rec.Put(canvas.Find("RoomButton"), "Label", 0f, 0f, -36f, -8f, Vector2.zero, Vector2.one);
        rec.Put(canvas, "Status", 0f, 8f, column, 46f, bottomCentre, bottomCentre);

        PortraitGuide(rec, canvas);

        var variants = Ensure<TilesSkirmish.LayoutVariants>(canvas.gameObject);
        variants.portraitReference = PortraitReference;
        variants.portraitMatch = 0f;
        rec.Finish(variants);
        EditorUtility.SetDirty(variants);

        WireSheet(lobby, canvas);
        WireHelp(lobby, canvas);
        KeepOverlayOnTop(canvas);

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("Rebuilt the portrait layout: " + variants.portrait.Count + " placements in " + LobbyScene + ".");
    }

    /// <summary>
    /// The character sheet across a phone: the three stats closer together, and the ability rows
    /// with a smaller icon so their text keeps 340 of the 426. Every y is from the top of the
    /// sheet's scrolling body. These are the resting places; LobbyUI.FitSheet moves everything
    /// under the blurb down by however many lines the blurb takes, stacks the rows by their own
    /// text and sizes the body to match, which is why every part - the body too - is placed here:
    /// LayoutVariants putting them back is what undoes that on a wide screen.
    /// </summary>
    static void PortraitSheet(PortraitRecorder rec, Transform body, float column)
    {
        var top = new Vector2(0f, 1f);
        var topRight = new Vector2(1f, 1f);
        float inner = column - 40f;

        rec.Put(body.parent, "Content", 0f, 0f, 0f, AbilityTop + AbilityRows * AbilityPitch, top, topRight);

        rec.Put(body, "SheetName", 20f, -4f, inner, 38f, top, top);
        rec.Put(body, "SheetBlurb", 20f, -44f, inner, 26f, top, top);
        rec.Put(body, "StatRule", 0f, -80f, -36f, 1f, top, topRight);

        for (int i = 0; i < 3; i++)
        {
            float x = 22f + i * 128f;
            rec.Put(body, "StatIcon" + i, x, -94f, 24f, 24f, top, top);
            rec.Put(body, "StatName" + i, x + 30f, -92f, 92f, 20f, top, top);
            rec.Put(body, "StatValue" + i, x + 30f, -112f, 92f, 30f, top, top);
            rec.Put(body, "StatHover" + i, x - 4f, -88f, 124f, 58f, top, top);
        }

        rec.Put(body, "AbilityRule", 0f, -156f, -36f, 1f, top, topRight);
        rec.Put(body, "AbilityHeading", 20f, -168f, 300f, 20f, top, top);

        float text = column - 28f - 58f;
        for (int i = 0; i < AbilityRows; i++)
        {
            Transform row = body.Find("Ability" + i);
            rec.Put(body, "Ability" + i, 0f, -(AbilityTop + i * AbilityPitch), -28f, AbilityPitch - 4f, top, topRight);
            rec.Put(row, "Icon", 6f, -4f, 38f, 38f, top, top);
            rec.Put(row, "Name", 52f, -2f, text, 26f, top, top);
            rec.Put(row, "Detail", 52f, -26f, text, 78f, top, top);
        }
    }

    // ================================================================ How to Play

    // Down the guide's frame, from its top edge, and up from its bottom one.
    const float GuideHeaderHeight = 46f;
    const float GuideBodyTop = 106f;
    const float GuideFooterHeight = 120f;

    /// <summary>
    /// The rules guide down a phone: the frame fills the screen, the page scrolls between its
    /// title and a footer of Previous, the page count and Next over Back, and the contents - a
    /// column beside the page on a wide screen - open over it from a button in the header.
    ///
    /// A picture page runs picture, caption, the In Short box, then its text, all the width of
    /// the page. A card page stacks its cards as rows with the art at the left, since five across
    /// 450 left each card a column of one word a line, and then its two columns one under the
    /// other. These are resting places: LobbyUI.FitGuidePage sizes each part to its text and stacks
    /// them, and the page scrolls by the total.
    /// </summary>
    static void PortraitGuide(PortraitRecorder rec, Transform canvas)
    {
        Transform panel = canvas.Find("HelpPanel");
        Transform frame = panel != null ? panel.Find("Frame") : null;
        Transform header = frame != null ? frame.Find("Header") : null;
        Transform close = frame != null ? frame.Find("CloseButton") : null;
        if (header == null || close == null) { Debug.LogError("No HelpPanel/Frame - run Rebuild How To Play first."); return; }

        var top = new Vector2(0f, 1f);
        var topRight = new Vector2(1f, 1f);
        var middleLeft = new Vector2(0f, 0.5f);
        var middleRight = new Vector2(1f, 0.5f);
        var bottomLeft = new Vector2(0f, 0f);
        var bottomCentre = new Vector2(0.5f, 0f);
        var bottomRight = new Vector2(1f, 0f);
        const float frameInset = 8f;
        const float margin = 16f;
        float width = PortraitReference.x - frameInset * 2f - margin * 2f;

        // ---- what only portrait has, built in its landscape state: out of sight
        PortraitOnlyButton(header, close, "ContentsButton", "Contents", HelpTint);

        bool fresh = frame.Find("GuideScroll") == null;
        RectTransform scroll = Place(frame, "GuideScroll", 0f, (GuideFooterHeight - GuideBodyTop) * 0.5f,
            -margin * 2f, -(GuideBodyTop + GuideFooterHeight), Vector2.zero, Vector2.one);
        if (fresh) scroll.gameObject.SetActive(false);
        RectTransform content = VerticalScroll(scroll, 900f);

        // Where the scrolling page stops above the footer. Without it the last line showing was
        // simply sliced through, and read as a rendering fault rather than more below.
        if (frame.Find("FooterRule") == null)
        {
            RectTransform made = Place(frame, "FooterRule", 0f, 0f, 1f, 1f);
            Ensure<Image>(made.gameObject).sprite = AssetDatabase.LoadAssetAtPath<UnityEngine.Sprite>("Assets/Art/ui_solid.png");
            made.gameObject.SetActive(false);
        }
        var footerRule = frame.Find("FooterRule").GetComponent<Image>();
        footerRule.color = new Color(0.34f, 0.36f, 0.44f, 0.7f);
        footerRule.raycastTarget = false;

        // ---- the frame, the header and the page title. Button captions are inset past the
        // frame's border, which the landscape inset let them run onto at these widths.
        rec.Put(panel, "Frame", 0f, 0f, -frameInset * 2f, -frameInset * 2f, Vector2.zero, Vector2.one);
        rec.Put(frame, "Header", 0f, -3f, -6f, GuideHeaderHeight, top, topRight);
        rec.Put(header, "ContentsButton", -8f, 0f, 124f, 34f, middleRight, middleRight, Visibility.Shown);
        rec.Put(header.Find("ContentsButton"), "Label", 0f, 0f, -36f, -6f, Vector2.zero, Vector2.one);

        rec.Put(frame, "PageTitle", 0f, -58f, -margin * 2f, 36f, top, topRight);
        rec.Put(frame, "PageRule", 0f, -98f, -margin * 2f, 1f, top, topRight);
        rec.Put(frame, "GuideScroll", 0f, (GuideFooterHeight - GuideBodyTop) * 0.5f,
            -margin * 2f, -(GuideBodyTop + GuideFooterHeight), Vector2.zero, Vector2.one, Visibility.Shown);

        // ---- the contents, over the page while open; LobbyUI decides when that is
        Transform contents = frame.Find("Contents");
        rec.Put(frame, "Contents", 0f, -GuideBodyTop, -margin * 2f, 10f * 50f, top, topRight);
        for (int i = 0; i < TilesSkirmish.LobbyUI.GuidePageCount; i++)
        {
            Transform chapter = contents.Find("Chapter" + i);
            rec.Put(contents, "Chapter" + i, 0f, -i * 50f, 0f, 44f, top, topRight);
            rec.Put(chapter, "Label", 2f, 0f, -24f, 44f, middleLeft, middleRight);
        }
        rec.Hide(frame, "ContentsRule");

        // ---- a picture page, moved into the scroll
        Transform pictures = frame.Find("PictureLayout");
        float pictureHeight = Mathf.Round((width - 4f) * PictureHeight / PictureWidth);
        rec.Put(frame, "PictureLayout", 0f, 0f, 0f, 600f, top, topRight, Visibility.Keep, content);
        rec.Put(pictures, "PictureRim", 0f, 0f, 0f, pictureHeight + 4f, top, topRight);
        rec.Put(pictures, "Picture", 0f, -2f, -4f, pictureHeight, top, topRight);
        rec.Put(pictures, "Caption", 0f, -(pictureHeight + 14f), 0f, 40f, top, topRight);
        rec.Put(pictures, "Tip", 0f, -(pictureHeight + 66f), 0f, 104f, top, topRight);
        rec.Put(pictures.Find("Tip"), "TipText", 3f, -36f, -34f, 62f, top, topRight);
        rec.Put(pictures, "Beside", 0f, -(pictureHeight + 190f), 0f, 400f, top, topRight);

        // ---- a card page, moved into the scroll: one row a card, the art at its left
        Transform cards = frame.Find("CardLayout");
        Transform row = cards.Find("Row");
        rec.Put(frame, "CardLayout", 0f, 0f, 0f, 600f, top, topRight, Visibility.Keep, content);
        rec.Put(cards, "Row", 0f, 0f, 0f, 430f, top, topRight);
        rec.SwitchOff(row.GetComponent<HorizontalLayoutGroup>());
        for (int i = 0; i < TilesSkirmish.LobbyUI.GuideCardSlots; i++)
        {
            Transform card = row.Find("Card" + i);
            rec.Put(row, "Card" + i, 0f, -i * 86f, 0f, 80f, top, topRight);
            rec.Put(card, "Icon", 12f, -12f, 52f, 52f, top, top);
            rec.Put(card, "Title", 32f, -10f, -88f, 24f, top, topRight);
            rec.Put(card, "Caption", 32f, -36f, -88f, 40f, top, topRight);
        }
        rec.Put(cards, "LeftColumn", 0f, -442f, 0f, 150f, top, topRight);
        rec.Put(cards, "RightColumn", 0f, -610f, 0f, 150f, top, topRight);

        // ---- the footer: the page buttons either side of the count, Back under them in thumb reach
        rec.Put(frame, "FooterRule", 0f, GuideFooterHeight - 6f, -margin * 2f, 1f, bottomLeft, bottomRight, Visibility.Shown);
        rec.Put(frame, "PrevButton", margin, 66f, 130f, 44f, bottomLeft, bottomLeft);
        rec.Put(frame.Find("PrevButton"), "Label", 0f, 0f, -36f, -8f, Vector2.zero, Vector2.one);
        rec.Put(frame, "PageCounter", 0f, 66f, 120f, 44f, bottomCentre, bottomCentre);
        rec.Put(frame, "NextButton", -margin, 66f, 130f, 44f, bottomRight, bottomRight);
        rec.Put(frame.Find("NextButton"), "Label", 0f, 0f, -36f, -8f, Vector2.zero, Vector2.one);
        rec.Put(frame, "CloseButton", 0f, 14f, 200f, 44f, bottomCentre, bottomCentre);
    }

    /// <summary>
    /// A dark band under the dock's controls, with a hairline along its top. Without it the page
    /// simply stopped above the name field, mid-frame, and read as cut off; over a band it reads
    /// as passing under something that stays put. Behind the controls, so straight after the
    /// scrim; built switched off, like the page.
    /// </summary>
    static void PortraitDock(Transform canvas)
    {
        bool fresh = canvas.Find("Dock") == null;
        RectTransform dock = Place(canvas, "Dock", 0f, 0f, 0f, DockHeight, Vector2.zero, new Vector2(1f, 0f));
        if (fresh) dock.gameObject.SetActive(false);

        Transform scrim = canvas.Find("Scrim");
        if (scrim != null) dock.SetSiblingIndex(scrim.GetSiblingIndex() + 1);

        var band = Ensure<Image>(dock.gameObject);
        band.sprite = AssetDatabase.LoadAssetAtPath<UnityEngine.Sprite>("Assets/Art/ui_solid.png");
        band.color = new Color(0.07f, 0.07f, 0.09f, 0.82f);
        band.raycastTarget = false;

        Rule(dock, canvas, "Rule", 0f);
    }

    /// <summary>
    /// Makes a placed rect a vertical scroll: a clipping viewport filling it and a content rect
    /// hung from the viewport's top, which is returned for whatever scrolls to be moved into.
    /// LobbyUI sets the content's height at runtime from what it holds.
    /// </summary>
    static RectTransform VerticalScroll(RectTransform page, float contentHeight)
    {
        RectTransform viewport = Place(page, "Viewport", 0f, 0f, 0f, 0f, Vector2.zero, Vector2.one);
        Ensure<RectMask2D>(viewport.gameObject);

        // Clear, but there: a drag that starts in a gap between the page's items has to land on
        // something for the page to scroll at all.
        Ensure<Image>(viewport.gameObject).color = Color.clear;

        RectTransform content = Place(viewport, "Content", 0f, 0f, 0f, contentHeight,
            new Vector2(0f, 1f), new Vector2(1f, 1f));

        var scroll = Ensure<ScrollRect>(page.gameObject);
        scroll.viewport = viewport;
        scroll.content = content;
        scroll.horizontal = false;
        scroll.vertical = true;
        scroll.movementType = ScrollRect.MovementType.Elastic;

        // In canvas units per wheel notch. The default of one is a pixel a notch.
        scroll.scrollSensitivity = 40f;
        return content;
    }

    /// <summary>
    /// A button that only the portrait layout shows. Cloned from an existing one for its styling,
    /// and left switched off: it is the portrait placement that turns it on.
    /// </summary>
    static void PortraitOnlyButton(Transform parent, Transform template, string name, string caption, Color tint)
    {
        if (parent.Find(name) == null)
        {
            CloneButton(template.gameObject, parent, name).SetActive(false);
            Place(parent, name, 0f, 0f, 84f, 32f);
        }

        // The template is an order button, which brings its order's glyph along. A word is all
        // these say, so the glyph goes and the caption has the button to itself, centred.
        Transform button = parent.Find(name);
        Remove(button, "Icon");
        var label = button.Find("Label") != null ? button.Find("Label").GetComponent<TMP_Text>() : null;
        if (label != null) label.alignment = TextAlignmentOptions.Center;

        SeedButtonCaption(parent, name, caption);
        Tint(parent, name, tint);
    }

    /// <summary>The drawer's references. Rewire UI References repeats this, so the two agree.</summary>
    static void WirePortraitHud(TilesSkirmish.BattleHUD hud, Transform canvas)
    {
        var so = new SerializedObject(hud);
        so.FindProperty("logPanel").objectReferenceValue = FindObject(canvas, "BattlePanel/LogPanel");
        so.FindProperty("logButton").objectReferenceValue = Find<Button>(canvas, "BattlePanel/OrderBar/LogButton");
        so.FindProperty("logCloseButton").objectReferenceValue = Find<Button>(canvas, "BattlePanel/LogPanel/CloseButton");
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    /// <summary>
    /// Places the portrait layout on the live scene, remembering how each rect it touches started,
    /// then writes the portrait placements out and puts every original back.
    ///
    /// Recording what Place actually produced, rather than restating its arguments, is the point:
    /// the pivot rule and the anchors are Place's, and a second copy of them here would be the
    /// second description of a layout that this file exists to avoid.
    /// </summary>
    sealed class PortraitRecorder
    {
        struct Original
        {
            public Transform parent;
            public Vector2 anchorMin, anchorMax, pivot, position, size;
            public bool active;
        }

        readonly Dictionary<RectTransform, Original> originals = new Dictionary<RectTransform, Original>();

        /// <summary>
        /// Each parent's children in their original order, taken the first time anything under it
        /// is touched. Per element it was wrong: an index read after a sibling had already left for
        /// the order bar was one short, and the scene came back with tiles swapped.
        /// </summary>
        readonly Dictionary<Transform, List<Transform>> childOrder = new Dictionary<Transform, List<Transform>>();
        readonly List<TilesSkirmish.LayoutVariants.Placement> placements = new List<TilesSkirmish.LayoutVariants.Placement>();
        readonly List<Behaviour> switchedOff = new List<Behaviour>();

        /// <summary>A component the portrait layout needs off - see LayoutVariants.portraitOff.</summary>
        public void SwitchOff(Behaviour behaviour)
        {
            if (behaviour == null) { Debug.LogError("Portrait layout: nothing to switch off."); return; }
            if (!switchedOff.Contains(behaviour)) switchedOff.Add(behaviour);
        }

        public RectTransform Put(Transform parent, string name, float x, float y, float w, float h,
            Vector2 anchorMin, Vector2 anchorMax, Visibility visibility = Visibility.Keep, Transform into = null)
        {
            Transform found = parent != null ? parent.Find(name) : null;
            if (found == null) { Debug.LogError("Portrait layout: nothing called '" + name + "' under " + (parent != null ? parent.name : "null") + "."); return null; }

            var rt = (RectTransform)found;
            Remember(rt);
            if (into != null && rt.parent != into) rt.SetParent(into, false);

            Place(rt.parent, name, x, y, w, h, anchorMin, anchorMax);
            Record(rt, into, visibility);
            return rt;
        }

        /// <summary>Hidden in portrait, wherever it is.</summary>
        public void Hide(Transform parent, string name)
        {
            Transform found = parent != null ? parent.Find(name) : null;
            if (found == null) { Debug.LogError("Portrait layout: nothing called '" + name + "' to hide."); return; }

            var rt = (RectTransform)found;
            Remember(rt);
            Record(rt, null, Visibility.Hidden);
        }

        /// <summary>Takes the rect as it now stands as its portrait placement, replacing any earlier one.</summary>
        public void Record(RectTransform rt, Transform into, Visibility visibility)
        {
            var placement = new TilesSkirmish.LayoutVariants.Placement
            {
                target = rt,
                parent = into as RectTransform,
                anchorMin = rt.anchorMin,
                anchorMax = rt.anchorMax,
                pivot = rt.pivot,
                anchoredPosition = rt.anchoredPosition,
                sizeDelta = rt.sizeDelta,
                visibility = visibility,
            };

            for (int i = 0; i < placements.Count; i++)
                if (placements[i].target == rt)
                {
                    // A later call for the same rect keeps the earlier reparenting unless it says otherwise.
                    if (placement.parent == null) placement.parent = placements[i].parent;
                    placements[i] = placement;
                    return;
                }

            placements.Add(placement);
        }

        void Remember(RectTransform rt)
        {
            if (originals.ContainsKey(rt)) return;

            if (rt.parent != null && !childOrder.ContainsKey(rt.parent))
            {
                var children = new List<Transform>();
                foreach (Transform child in rt.parent) children.Add(child);
                childOrder[rt.parent] = children;
            }

            originals[rt] = new Original
            {
                parent = rt.parent,
                anchorMin = rt.anchorMin,
                anchorMax = rt.anchorMax,
                pivot = rt.pivot,
                position = rt.anchoredPosition,
                size = rt.sizeDelta,
                active = rt.gameObject.activeSelf,
            };
        }

        public void Finish(TilesSkirmish.LayoutVariants variants)
        {
            variants.portrait = new List<TilesSkirmish.LayoutVariants.Placement>(placements);
            variants.portraitOff = new List<Behaviour>(switchedOff);

            // Every element home first, then each parent's children back in their recorded order.
            foreach (KeyValuePair<RectTransform, Original> pair in originals)
                if (pair.Key.parent != pair.Value.parent) pair.Key.SetParent(pair.Value.parent, false);

            foreach (KeyValuePair<Transform, List<Transform>> pair in childOrder)
                for (int i = 0; i < pair.Value.Count; i++)
                    if (pair.Value[i] != null && pair.Value[i].parent == pair.Key) pair.Value[i].SetSiblingIndex(i);

            foreach (KeyValuePair<RectTransform, Original> pair in originals)
            {
                RectTransform rt = pair.Key;
                Original o = pair.Value;

                rt.anchorMin = o.anchorMin;
                rt.anchorMax = o.anchorMax;
                rt.pivot = o.pivot;
                rt.anchoredPosition = o.position;
                rt.sizeDelta = o.size;
                rt.gameObject.SetActive(o.active);
            }
        }
    }
}
