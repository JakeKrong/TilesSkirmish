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
        Debug.Log("Built the hall backdrop.");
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
        SetText(so, canvas, "blurbText", "Blurb");
        SetText(so, canvas, "skillNameText", "SkillPanel/SkillName");
        SetText(so, canvas, "skillDetailText", "SkillPanel/SkillDetail");

        SetArray(so, canvas, "classLabels", new[] { "ClassLabel0", "ClassLabel1", "ClassLabel2", "ClassLabel3" });
        SetArray(so, canvas, "statValues", new[]
        {
            "StatPanel/StatValue0", "StatPanel/StatValue1",
            "StatPanel/StatValue2", "StatPanel/StatValue3",
        });

        Transform field = canvas.Find("NameField");
        so.FindProperty("nameInput").objectReferenceValue =
            field != null ? field.GetComponent<TMP_InputField>() : null;

        so.ApplyModifiedProperties();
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

        SetText(so, canvas, "tickText", "BattlePanel/TopBar/Tick");
        SetText(so, canvas, "aliveText", "BattlePanel/TopBar/Alive");
        SetText(so, canvas, "zoneText", "BattlePanel/TopBar/Zone");

        SetText(so, canvas, "selfNameText", "BattlePanel/SelfPanel/Name");
        SetText(so, canvas, "selfHpText", "BattlePanel/SelfPanel/HpValue");
        SetText(so, canvas, "selfDamageText", "BattlePanel/SelfPanel/DamageValue");
        SetText(so, canvas, "selfRangeText", "BattlePanel/SelfPanel/RangeValue");
        SetText(so, canvas, "selfSightText", "BattlePanel/SelfPanel/SightValue");
        SetText(so, canvas, "selfSkillText", "BattlePanel/SelfPanel/Skill");

        SetText(so, canvas, "inspectTitleText", "BattlePanel/InspectPanel/Coords");
        SetText(so, canvas, "inspectTerrainText", "BattlePanel/InspectPanel/Terrain");
        SetText(so, canvas, "inspectTraitsText", "BattlePanel/InspectPanel/Traits");
        SetText(so, canvas, "inspectUnitText", "BattlePanel/InspectPanel/Unit");

        SetText(so, canvas, "logText", "BattlePanel/LogPanel/LogText");
        SetText(so, canvas, "orderHintText", "BattlePanel/OrderBar/OrderHint");
        SetText(so, canvas, "resultText", "ResultPanel/ResultCard/ResultText");

        so.ApplyModifiedProperties();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("Rewired BattleHUD.");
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
