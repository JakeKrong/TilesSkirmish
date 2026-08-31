using System.Text;
using TMPro;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Empties the baked data out of the project's TextMeshPro font assets.
///
/// Both fonts use a dynamic atlas: TMP rasterises each character the first time something asks for
/// it, and writes the glyph, its atlas pixels and the OpenType records it needed into the .asset
/// file. That is the right runtime behaviour - a player nickname can contain anything - but it turns
/// the committed asset into a scratchpad for whatever text happened to render in the editor.
///
/// It got expensive. Alegreya reached 1.1MB for 66 glyphs, most of it a 4,559-record mark-to-base
/// table describing where to hang combining accents off base letters. Worse, TMP re-serialises that
/// table in a different order whenever it rasterises something new, so unrelated commits carried
/// tens of thousands of changed lines - one that only touched the panel frames read as +27,000.
///
/// None of it needs to be in version control, because none of it is authored. Everything here is
/// derived from the .ttf and rebuilds on demand: emptied and then asked to draw one line of text,
/// Alegreya rebuilt 36 glyphs and Cinzel rebuilt 39 glyphs with 98 kerning pairs, unprompted.
/// `Clear Dynamic Data on Build` is already on, so a build discards this and rebuilds it anyway.
///
/// Run this before committing and the diff shows the work rather than the font cache.
/// </summary>
public static class FontMaintenance
{
    const string FontDir = "Assets/Fonts";

    [MenuItem("TilesSkirmish/Clear Font Atlases")]
    public static void ClearFontAtlases()
    {
        string[] guids = AssetDatabase.FindAssets("t:TMP_FontAsset", new[] { FontDir });
        if (guids.Length == 0) { Debug.LogWarning("No TMP font assets under " + FontDir); return; }

        var report = new StringBuilder("Cleared font atlases:\n");

        foreach (string guid in guids)
        {
            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(AssetDatabase.GUIDToAssetPath(guid));
            if (font == null) continue;

            int glyphs = font.glyphTable.Count;

            // One call does the lot - glyph table, character table, kerning, mark positioning. The
            // argument is what matters: true also drops the atlas texture back to nothing. Left at
            // its full 1024x1024 the texture serialises into the .asset as two megabytes of hex,
            // which is a worse problem than the one being fixed.
            font.ClearFontAssetData(true);

            EditorUtility.SetDirty(font);
            report.AppendLine("  " + font.name + ": " + glyphs + " glyphs dropped");
        }

        AssetDatabase.SaveAssets();
        Debug.Log(report.ToString().TrimEnd());
    }
}
