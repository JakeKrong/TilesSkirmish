using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>
/// Renders the generated art in Assets/Art into a few review sheets under Temp/ArtPreview.
///
/// Judging a regeneration by clicking through the Project window is slow and, worse, shows every
/// sprite in isolation on a white background - which is exactly the context the art is never seen in.
/// These sheets instead show the units composited onto a real terrain tile at the same relative scale
/// BattleView uses, so a change can be judged the way it will actually look on the board.
///
/// Output goes to Temp/ because Unity already ignores it: preview sheets are a reviewing aid, not a
/// project asset, and must never pick up a .meta or land in version control.
/// </summary>
public static class ArtPreview
{
    const string ArtDir = "Assets/Art";
    const string OutDir = "Temp/ArtPreview";

    /// <summary>Output pixels per world unit. Big enough to judge detail, small enough to eyeball whole.</summary>
    const int Cell = 160;

    /// <summary>
    /// Roughly how many screen pixels one world unit covers in play: the Game camera is orthographic
    /// at size 10.2, so 20.4 world units fill the screen height - about 53px per unit at 1080p and 35
    /// at 720p. The 96px source sprites are therefore shown at well under half size, which is the only
    /// scale at which readability actually matters.
    /// </summary>
    const int TrueCell = 48;

    /// <summary>Nearest-neighbour magnification applied *after* compositing at true size.</summary>
    const int TrueZoom = 3;

    /// <summary>Matches BattleView's unit scale, so relative sizing here is not a lie.</summary>
    const float UnitScale = 1.02f;

    static readonly Color Backdrop = new Color(0.17f, 0.17f, 0.20f, 1f);

    static readonly string[] Classes = { "knight", "archer", "mage", "rogue", "warlock" };
    static readonly string[] Poses = { "idle", "attack", "guard" };

    /// <summary>
    /// Only the Warlock has a cast sprite, so it is a column of its own rather than a fourth entry
    /// in <see cref="Poses"/> - crossed with every class that grid would be four fifths missing
    /// files, and Load would warn once per terrain row for each of them.
    /// </summary>
    static readonly string[] CastClasses = { "warlock" };

    /// <summary>The same for the parry, which only the Knight's guard can strike.</summary>
    static readonly string[] ParryClasses = { "knight" };
    static readonly string[] Terrain = { "plain", "forest", "rock", "water", "ruins" };

    static readonly string[] Effects =
    {
        "fx_slash", "fx_arrow", "fx_burst", "fx_puff", "fx_ward",
        "ui_highlight", "ui_marker", "ui_hit", "marker_ring",
        "ui_aim_dot", "ui_aim_cross", "fx_bolt", "fx_spark",
        "fx_eldritch_0", "fx_eldritch_1", "fx_eldritch_2", "fx_pact"
    };

    static readonly string[] Icons =
    {
        "icon_move", "icon_attack", "icon_skill", "icon_hold", "icon_hp",
        "icon_range", "icon_sight", "icon_clock", "icon_players", "icon_zone",
        "icon_damage", "icon_area", "icon_duration", "icon_cover", "icon_strength",
        "icon_attack_bow", "icon_attack_staff", "icon_attack_dagger"
    };

    [MenuItem("TilesSkirmish/Preview Art Sheet")]
    public static void BuildSheets()
    {
        Directory.CreateDirectory(OutDir);

        BuildUnitSheet();
        BuildTrueSizeSheet();
        BuildTerrainSheet();
        BuildUiSheet();

        Debug.Log("Art preview sheets written to " + Path.GetFullPath(OutDir));
    }

    /// <summary>
    /// The sheet that matters: every class and pose standing on each terrain type, at true relative
    /// scale. Rows are terrain, columns are class x pose.
    /// </summary>
    static void BuildUnitSheet()
    {
        var tiles = new List<Layer>();
        foreach (string t in Terrain) tiles.Add(Load(ArtDir + "/terrain_" + t + ".png"));

        var units = new List<Layer>();
        var labels = new List<string>();
        foreach (string cls in Classes)
        {
            foreach (string pose in Poses)
            {
                units.Add(Load(ArtDir + "/unit_" + cls + "_" + pose + ".png"));
                labels.Add(cls + "/" + pose);
            }
        }
        foreach (string cls in CastClasses)
        {
            units.Add(Load(ArtDir + "/unit_" + cls + "_cast.png"));
            labels.Add(cls + "/cast");
        }
        foreach (string cls in ParryClasses)
        {
            units.Add(Load(ArtDir + "/unit_" + cls + "_parry.png"));
            labels.Add(cls + "/parry");
        }

        int cols = units.Count;
        int rows = tiles.Count;
        var sheet = new Sheet(cols * Cell, rows * Cell, Backdrop);

        for (int r = 0; r < rows; r++)
        {
            for (int c = 0; c < cols; c++)
            {
                // Top row of the image is the first terrain, so invert: row 0 draws at the top.
                int y = (rows - 1 - r) * Cell;
                sheet.Draw(tiles[r], c * Cell, y, Cell, Cell);

                int unitSize = Mathf.RoundToInt(Cell * UnitScale);
                int inset = (Cell - unitSize) / 2;
                sheet.Draw(units[c], c * Cell + inset, y + inset, unitSize, unitSize);
            }
        }

        sheet.Save(OutDir + "/art_units.png");
        Debug.Log("art_units.png columns: " + string.Join(", ", labels.ToArray())
                  + "  |  rows top-to-bottom: " + string.Join(", ", Terrain));
    }

    /// <summary>
    /// The same grid composited at true on-screen size and only then magnified, so the downscaling
    /// the GPU does in play is baked in. Detail that survives here is detail a player will actually
    /// see; anything that only reads on the big sheet is being drawn for nobody.
    /// </summary>
    static void BuildTrueSizeSheet()
    {
        var tiles = new List<Layer>();
        foreach (string t in Terrain) tiles.Add(Load(ArtDir + "/terrain_" + t + ".png"));

        var units = new List<Layer>();
        foreach (string cls in Classes)
            foreach (string pose in Poses)
                units.Add(Load(ArtDir + "/unit_" + cls + "_" + pose + ".png"));
        foreach (string cls in CastClasses)
            units.Add(Load(ArtDir + "/unit_" + cls + "_cast.png"));
        foreach (string cls in ParryClasses)
            units.Add(Load(ArtDir + "/unit_" + cls + "_parry.png"));

        var sheet = new Sheet(units.Count * TrueCell, tiles.Count * TrueCell, Backdrop);

        for (int r = 0; r < tiles.Count; r++)
        {
            for (int c = 0; c < units.Count; c++)
            {
                int y = (tiles.Count - 1 - r) * TrueCell;
                sheet.Draw(tiles[r], c * TrueCell, y, TrueCell, TrueCell);

                int unitSize = Mathf.RoundToInt(TrueCell * UnitScale);
                int inset = (TrueCell - unitSize) / 2;
                sheet.Draw(units[c], c * TrueCell + inset, y + inset, unitSize, unitSize);
            }
        }

        sheet.SaveMagnified(OutDir + "/art_truesize.png", TrueZoom);
    }

    /// <summary>Tiles alone at generous scale, for judging surface texture rather than readability.</summary>
    static void BuildTerrainSheet()
    {
        const int detail = 224;
        var sheet = new Sheet(Terrain.Length * detail, detail, Backdrop);

        for (int i = 0; i < Terrain.Length; i++)
            sheet.Draw(Load(ArtDir + "/terrain_" + Terrain[i] + ".png"), i * detail, 0, detail, detail);

        sheet.Save(OutDir + "/art_terrain.png");
        Debug.Log("art_terrain.png order: " + string.Join(", ", Terrain));
    }

    /// <summary>Effects and HUD icons, which are judged against the dark UI they sit on.</summary>
    static void BuildUiSheet()
    {
        const int cell = 112;
        int cols = Mathf.Max(Effects.Length, Icons.Length);
        var sheet = new Sheet(cols * cell, cell * 2, Backdrop);

        for (int i = 0; i < Effects.Length; i++)
            sheet.Draw(Load(ArtDir + "/" + Effects[i] + ".png"), i * cell, cell, cell, cell);

        for (int i = 0; i < Icons.Length; i++)
            sheet.Draw(Load(ArtDir + "/" + Icons[i] + ".png"), i * cell, 0, cell, cell);

        sheet.Save(OutDir + "/art_ui.png");
        Debug.Log("art_ui.png top row: " + string.Join(", ", Effects)
                  + "  |  bottom row: " + string.Join(", ", Icons));
    }

    // ================================================================ plumbing

    /// <summary>A source image decoded from disk, kept as straight-alpha pixels.</summary>
    class Layer
    {
        public Color[] Pixels;
        public int Width;
        public int Height;
    }

    /// <summary>
    /// Loaded from the PNG bytes rather than through AssetDatabase, because the generated sprites are
    /// imported without Read/Write enabled and GetPixels would throw on them.
    /// </summary>
    static Layer Load(string path)
    {
        if (!File.Exists(path))
        {
            Debug.LogWarning("Art preview: missing " + path);
            return new Layer { Pixels = new Color[1], Width = 1, Height = 1 };
        }

        var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        ImageConversion.LoadImage(tex, File.ReadAllBytes(path));
        var layer = new Layer { Pixels = tex.GetPixels(), Width = tex.width, Height = tex.height };
        Object.DestroyImmediate(tex);
        return layer;
    }

    class Sheet
    {
        readonly Color[] pixels;
        readonly int width;
        readonly int height;

        public Sheet(int width, int height, Color fill)
        {
            this.width = width;
            this.height = height;
            pixels = new Color[width * height];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = fill;
        }

        /// <summary>
        /// Scales <paramref name="layer"/> into the given rect and composites it over what is already
        /// there. Bilinear, because the game renders these sprites with bilinear filtering too - a
        /// nearest-neighbour preview would flatter art that will look softer in play.
        /// </summary>
        public void Draw(Layer layer, int x, int y, int w, int h)
        {
            for (int dy = 0; dy < h; dy++)
            {
                int ty = y + dy;
                if (ty < 0 || ty >= height) continue;

                for (int dx = 0; dx < w; dx++)
                {
                    int tx = x + dx;
                    if (tx < 0 || tx >= width) continue;

                    Color src = Sample(layer, (dx + 0.5f) / w, (dy + 0.5f) / h);
                    int i = ty * width + tx;
                    pixels[i] = OverOpaque(src, pixels[i]);
                }
            }
        }

        static Color Sample(Layer layer, float u, float v)
        {
            float fx = u * layer.Width - 0.5f;
            float fy = v * layer.Height - 0.5f;

            int x0 = Mathf.FloorToInt(fx);
            int y0 = Mathf.FloorToInt(fy);
            float tx = fx - x0;
            float ty = fy - y0;

            Color c00 = Texel(layer, x0, y0);
            Color c10 = Texel(layer, x0 + 1, y0);
            Color c01 = Texel(layer, x0, y0 + 1);
            Color c11 = Texel(layer, x0 + 1, y0 + 1);

            return Color.Lerp(Color.Lerp(c00, c10, tx), Color.Lerp(c01, c11, tx), ty);
        }

        static Color Texel(Layer layer, int x, int y)
        {
            x = Mathf.Clamp(x, 0, layer.Width - 1);
            y = Mathf.Clamp(y, 0, layer.Height - 1);
            return layer.Pixels[y * layer.Width + x];
        }

        /// <summary>The sheet backdrop is always opaque, so the result stays opaque.</summary>
        static Color OverOpaque(Color src, Color dst)
        {
            return new Color(
                src.r * src.a + dst.r * (1f - src.a),
                src.g * src.a + dst.g * (1f - src.a),
                src.b * src.a + dst.b * (1f - src.a),
                1f);
        }

        public void Save(string path)
        {
            Write(path, pixels, width, height);
        }

        /// <summary>
        /// Blows the sheet up by a whole-number factor with no interpolation, so what you inspect is
        /// exactly the pixels that were composited - just bigger.
        /// </summary>
        public void SaveMagnified(string path, int factor)
        {
            int w = width * factor;
            int h = height * factor;
            var big = new Color[w * h];

            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    big[y * w + x] = pixels[(y / factor) * width + (x / factor)];

            Write(path, big, w, h);
        }

        static void Write(string path, Color[] data, int w, int h)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.SetPixels(data);
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
        }
    }
}
