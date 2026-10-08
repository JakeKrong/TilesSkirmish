using System.IO;
using TMPro;
using TilesSkirmish;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore;

/// <summary>
/// Packs the interface icons a description uses into one sheet and the TextMeshPro sprite asset
/// that lets a text draw them inline: <c>&lt;sprite="Glyphs" name="range"&gt;</c>.
///
/// The icons are the ones the generator already paints - the heart beside a health figure in
/// the HUD is the heart in a sentence - read back from their PNGs, so there is one drawing of
/// each and a restyled icon restyles the text with it. Which icons, and in what order, is
/// <see cref="Glossary.Icons"/>.
///
/// The asset lives under <c>Resources/Sprite Assets</c>, which is where TMP looks a sprite asset
/// up by the name in the tag, so no text needs one assigned. Both files are written over in place
/// and the asset is refilled rather than recreated, for the reason every sprite here is: a GUID
/// that moves is a reference that breaks.
/// </summary>
public static class GlyphSheet
{
    const string ArtDir = "Assets/Art";
    const string SheetPath = ArtDir + "/glyph_sheet.png";
    const string AssetDir = "Assets/Resources/Sprite Assets";
    const string AssetPath = AssetDir + "/" + Glossary.Sheet + ".asset";

    const int Tile = 64, Columns = 4, SheetSize = 256;

    /// <summary>
    /// How big an icon is drawn against the text beside it, where 1 is as tall as the font's
    /// point size, and how far below the baseline it hangs so its middle sits level with a
    /// capital's rather than standing on the line like a letter.
    /// </summary>
    const float Scale = 1.25f, Drop = 0.22f;

    [MenuItem("TilesSkirmish/Build Glyph Sheet")]
    public static void Build()
    {
        string[] icons = Glossary.Icons;
        var sheet = new Texture2D(SheetSize, SheetSize, TextureFormat.RGBA32, false);
        sheet.SetPixels(new Color[SheetSize * SheetSize]);

        var read = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        for (int i = 0; i < icons.Length; i++)
        {
            string path = ArtDir + "/icon_" + File(icons[i]) + ".png";
            if (!System.IO.File.Exists(path) || !read.LoadImage(System.IO.File.ReadAllBytes(path))
                || read.width != Tile || read.height != Tile)
            {
                Debug.LogError("Glyph sheet: " + path + " is missing or is not " + Tile + "px. Regenerate the art first.");
                continue;
            }
            sheet.SetPixels(X(i), Y(i), Tile, Tile, read.GetPixels());
        }
        Object.DestroyImmediate(read);

        System.IO.File.WriteAllBytes(SheetPath, sheet.EncodeToPNG());
        Object.DestroyImmediate(sheet);

        AssetDatabase.ImportAsset(SheetPath, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
        var importer = (TextureImporter)AssetImporter.GetAtPath(SheetPath);
        importer.textureType = TextureImporterType.Default;
        importer.alphaIsTransparency = true;
        importer.mipmapEnabled = false;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.filterMode = FilterMode.Bilinear;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.SaveAndReimport();

        var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(SheetPath);

        if (!AssetDatabase.IsValidFolder("Assets/Resources")) AssetDatabase.CreateFolder("Assets", "Resources");
        if (!AssetDatabase.IsValidFolder(AssetDir)) AssetDatabase.CreateFolder("Assets/Resources", "Sprite Assets");

        var asset = AssetDatabase.LoadAssetAtPath<TMP_SpriteAsset>(AssetPath);
        if (asset == null)
        {
            asset = ScriptableObject.CreateInstance<TMP_SpriteAsset>();
            AssetDatabase.CreateAsset(asset, AssetPath);
        }

        // The version and the face are not settable from outside TMP. Left unset, the first
        // lookup takes the asset for one made before 1.1.0 and "upgrades" it from a legacy sprite
        // list it does not have, which throws - so this comes before the tables are touched - and a face with no point
        // size divides every icon's size by zero.
        var so = new SerializedObject(asset);
        so.FindProperty("m_Version").stringValue = "1.1.0";
        SerializedProperty face = so.FindProperty("m_FaceInfo");
        face.FindPropertyRelative("m_PointSize").floatValue = Tile;
        face.FindPropertyRelative("m_Scale").floatValue = 1f;
        face.FindPropertyRelative("m_LineHeight").floatValue = Tile;
        face.FindPropertyRelative("m_AscentLine").floatValue = Tile * (1f - Drop);
        face.FindPropertyRelative("m_DescentLine").floatValue = -Tile * Drop;
        so.ApplyModifiedPropertiesWithoutUndo();

        if (asset.material == null)
        {
            var material = new Material(Shader.Find("TextMeshPro/Sprite")) { name = Glossary.Sheet + " Material" };
            material.hideFlags = HideFlags.HideInHierarchy;
            AssetDatabase.AddObjectToAsset(material, asset);
            asset.material = material;
        }
        asset.material.SetTexture(ShaderUtilities.ID_MainTex, texture);
        asset.spriteSheet = texture;

        asset.spriteGlyphTable.Clear();
        asset.spriteCharacterTable.Clear();
        for (int i = 0; i < icons.Length; i++)
        {
            var glyph = new TMP_SpriteGlyph
            {
                index = (uint)i,
                metrics = new GlyphMetrics(Tile, Tile, 0f, Tile * (1f - Drop), Tile),
                glyphRect = new GlyphRect(X(i), Y(i), Tile, Tile),
                scale = Scale,
                atlasIndex = 0,
            };
            asset.spriteGlyphTable.Add(glyph);
            asset.spriteCharacterTable.Add(new TMP_SpriteCharacter(0xFFFE, glyph) { name = icons[i], scale = 1f });
        }

        asset.UpdateLookupTables();
        EditorUtility.SetDirty(asset);
        AssetDatabase.SaveAssetIfDirty(asset);
    }

    /// <summary>
    /// The PNG an icon is read from: its own name, except cooldown, which is the turn clock.
    /// Damage was the Attack button's sword until a skill's damage figure began to read as
    /// "its basic attack" - a figure and an order sharing a picture is two meanings for it.
    /// </summary>
    static string File(string icon)
    {
        if (icon == Glossary.Cooldown) return "clock";
        return icon;
    }

    static int X(int index) { return index % Columns * Tile; }

    /// <summary>Rows run down the sheet in reading order; a texture's rows are counted from the bottom.</summary>
    static int Y(int index) { return SheetSize - Tile - index / Columns * Tile; }
}
