using System.Collections.Generic;
using System.IO;
using TilesSkirmish;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// The pictures in the How to Play guide, photographed from the game's own board.
///
/// Pictures of the board rather than painted illustrations, so the guide looks like the thing it
/// explains and changes when the art does. Each one is a small field laid out by hand - terrain as
/// rows of letters, fighters, and the effects the board draws - staged in a scratch scene that is
/// thrown away afterwards. Sprites, colours and sizes are read off the Board object in Game.unity,
/// so a highlight here is the highlight a player sees.
///
/// **No numbers are drawn into them.** A cover figure baked into a PNG would be a rules readout that
/// nobody re-renders when a balance pass moves it. The text beside each picture carries the figures,
/// from the numbers the simulation reads.
///
/// Every file is overwritten in place, so its .meta and GUID survive and the lobby's references
/// hold. Re-run after regenerating the art, or after changing anything a picture shows.
/// </summary>
public static class GuidePictures
{
    public const string Folder = "Assets/Art/Guide";
    const string GameScene = "Assets/Scenes/Game.unity";

    /// <summary>Twice the 432x243 the guide shows them at, so a 1080p screen is never upscaling one.</summary>
    const int Width = 864, Height = 486;

    /// <summary>Far from anything an open scene might hold, since a camera sees every loaded scene.</summary>
    static readonly Vector3 Origin = new Vector3(0f, 2000f, 0f);

    static readonly Color Gold = new Color(1f, 0.85f, 0.30f, 0.95f);

    [MenuItem("TilesSkirmish/Render Guide Pictures")]
    public static void RenderAll()
    {
        Scene opened;
        BattleView view = FindBoard(out opened);
        if (view == null)
        {
            Debug.LogError("No Board in " + GameScene + " to borrow the board's sprites from.");
            return;
        }
        Color background = BoardBackground(view);

        if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/Art", "Guide");

        Scene active = SceneManager.GetActiveScene();
        Scene scratch = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
        SceneManager.SetActiveScene(scratch);

        try
        {
            // Thrown away. The first photograph after a domain reload came out different from every
            // one after it - sprites the editor had not yet loaded at full resolution - so one
            // picture is taken to warm them before any are kept, and a second run is a zero diff.
            Shoot(null, view, background, Battle);

            Shoot("guide_battle", view, background, Battle);
            Shoot("guide_turn", view, background, Turn);
            Shoot("guide_cover", view, background, Cover);
            Shoot("guide_fog", view, background, Fog);
            Shoot("guide_mist", view, background, Mist);
        }
        finally
        {
            if (active.IsValid()) SceneManager.SetActiveScene(active);
            EditorSceneManager.CloseScene(scratch, true);
            if (opened.IsValid()) EditorSceneManager.CloseScene(opened, true);
        }

        Debug.Log("Guide pictures rendered into " + Folder + ".");
    }

    /// <summary>The Board in whatever is open, or in Game.unity opened alongside for the purpose.</summary>
    static BattleView FindBoard(out Scene opened)
    {
        opened = default(Scene);
        BattleView found = Object.FindAnyObjectByType<BattleView>();
        if (found != null) return found;

        opened = EditorSceneManager.OpenScene(GameScene, OpenSceneMode.Additive);
        return Object.FindAnyObjectByType<BattleView>();
    }

    /// <summary>The colour the game camera clears to, so the gaps between tiles match the game's.</summary>
    static Color BoardBackground(BattleView view)
    {
        foreach (GameObject root in view.gameObject.scene.GetRootGameObjects())
        {
            Camera cam = root.GetComponentInChildren<Camera>(true);
            if (cam != null && cam.CompareTag("MainCamera")) return cam.backgroundColor;
        }
        return new Color(0.07f, 0.08f, 0.11f);
    }

    /// <summary>Stages one picture, photographs it, and clears the stage for the next. A null name keeps nothing.</summary>
    static void Shoot(string name, BattleView view, Color background, System.Func<Stage, Shot> compose)
    {
        var stage = new Stage(view);
        Shot shot = compose(stage);

        var cam = new GameObject("GuideCamera").AddComponent<Camera>();
        cam.orthographic = true;
        cam.orthographicSize = shot.Size;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = background;
        cam.transform.position = Origin + (Vector3)shot.Centre + new Vector3(0f, 0f, -10f);
        cam.aspect = (float)Width / Height;

        // Rotated effect sprites need the antialiasing; the resolve is a separate target because
        // ReadPixels wants a plain one.
        var msaa = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        msaa.antiAliasing = 8;
        var flat = new RenderTexture(Width, Height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        RenderTexture previous = RenderTexture.active;

        cam.targetTexture = msaa;
        cam.Render();
        Graphics.Blit(msaa, flat);

        RenderTexture.active = flat;
        var texture = new Texture2D(Width, Height, TextureFormat.RGB24, false);
        texture.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
        texture.Apply();
        RenderTexture.active = previous;
        cam.targetTexture = null;

        string path = name != null ? Folder + "/" + name + ".png" : null;
        if (path != null) File.WriteAllBytes(path, texture.EncodeToPNG());

        Object.DestroyImmediate(texture);
        msaa.Release();
        flat.Release();
        Object.DestroyImmediate(cam.gameObject);
        stage.Clear();

        if (path == null) return;
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        Import(path);
    }

    /// <summary>Same settings the backdrops get, and for the same reason: flat UI art shown near 1:1.</summary>
    static void Import(string path)
    {
        var importer = AssetImporter.GetAtPath(path) as TextureImporter;
        if (importer == null) return;

        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.maxTextureSize = 1024;
        importer.mipmapEnabled = false;
        importer.filterMode = FilterMode.Bilinear;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.alphaIsTransparency = false;
        importer.textureCompression = TextureImporterCompression.CompressedHQ;
        importer.SaveAndReimport();
    }

    struct Shot
    {
        public Vector2 Centre;
        public float Size;

        public Shot(float x, float y, float size)
        {
            Centre = new Vector2(x, y);
            Size = size;
        }
    }

    // ================================================================ the pictures

    /// <summary>
    /// The Goal: every class mid-blow at once. The public classes only - the fifth is found by
    /// typing his name, and a picture of him on the rules page would be the secret on the menu.
    /// </summary>
    static Shot Battle(Stage s)
    {
        s.Field(new[]
        {
            "FFFFRRR..FFWWRRF",
            "FFF.RR..FF.WWWRF",
            "FF.W...FF...WWFF",
            "F.FWU.....FFRWFF",
            "FWW.....U.U.RR.F",
            "WW.FF.F....RF...",
            "WW..F.....UW.FFF",
            ".WWF.RR..UU.FFW.",
            "..WFF.R...U..WW.",
            "...........WW...",
        }, (x, y) => Vignette(x, y, 6, 4, 6, s));

        s.Ward(6, 3);
        s.Unit(UnitClass.Knight, UnitPose.Guard, 6, 3, 1f, Gold, 1f);
        s.Slash(7, 3, 6, 3, 0.35f);
        s.Unit(UnitClass.Rogue, UnitPose.Attack, 7, 3, -1f, Ink.PlayerColor(7), 1f, new Vector3(-0.14f, 0f, 0f));

        s.Fireball(4, 5);
        s.Unit(UnitClass.Archer, UnitPose.Attack, 4, 6, 1f, Ink.PlayerColor(1), 1f);
        s.Volley(4, 6, 8, 5);
        s.Unit(UnitClass.Mage, UnitPose.Attack, 8, 6, -1f, Ink.PlayerColor(2), 1f);

        s.Lightning(10, 5);
        s.Bird(3, 3, 1f, Ink.PlayerColor(1));

        return new Shot(6.6f, 4.45f, 2.45f);
    }

    /// <summary>A Turn: planning a step, with the reach lit up and the aim drawn to one tile of it.</summary>
    static Shot Turn(Stage s)
    {
        TerrainType[] layout = s.Field(new[]
        {
            "FFRR..FFWWRF",
            "F...U....WWF",
            "FF.F....U...",
            "W.F...F....R",
            "WW.F......FR",
            "W...R.W...F.",
            "..FF...RR...",
            "...FF.......",
        }, (x, y) => Color.white);

        // The move wash is every neighbour a step can take, so the crag and the water beside the
        // knight stay dark - the same passability the board's own highlight asks.
        for (int dy = -1; dy <= 1; dy++)
            for (int dx = -1; dx <= 1; dx++)
            {
                if (dx == 0 && dy == 0) continue;
                if (TerrainLibrary.IsPassable(s.At(layout, 5 + dx, 3 + dy)))
                    s.Highlight(5 + dx, 3 + dy, s.View.moveHighlight);
            }

        s.Unit(UnitClass.Knight, UnitPose.Idle, 5, 3, 1f, Gold, 1f);
        s.Aim(5, 3, 6, 4, OrderType.Move);

        s.Unit(UnitClass.Archer, UnitPose.Idle, 8, 5, -1f, Ink.PlayerColor(1), 1f);
        s.Unit(UnitClass.Rogue, UnitPose.Idle, 3, 5, 1f, Ink.PlayerColor(7), s.View.concealedAlpha);
        s.Unit(UnitClass.Mage, UnitPose.Idle, 9, 3, -1f, Ink.PlayerColor(2), 1f);

        return new Shot(5.8f, 3.7f, 2.1f);
    }

    /// <summary>Cover: a shot through woods at a fighter in ruins, and a crag between the archer and another.</summary>
    static Shot Cover(Stage s)
    {
        TerrainType[] layout = s.Field(new[]
        {
            "FFRR..FWWF",
            "F....U..WF",
            "..F....U..",
            "....F.....",
            "W....R....",
            "WW..F...FF",
            "...FF.....",
        }, (x, y) => Color.white);

        s.Unit(UnitClass.Archer, UnitPose.Attack, 2, 3, 1f, Gold, 1f);
        s.Aim(2, 3, 7, 4, OrderType.Attack);
        s.Unit(UnitClass.Mage, UnitPose.Idle, 7, 4, -1f, Ink.PlayerColor(2), 1f);
        s.Unit(UnitClass.Knight, UnitPose.Idle, 7, 2, -1f, Ink.PlayerColor(4), 1f);

        // The caption promises both, so check both against the rules rather than against the eye.
        var map = new BattleMap(10, 7, layout);
        int archer = map.Index(2, 3);
        if (map.CoverBetween(archer, map.Index(7, 4)) <= TerrainLibrary.CoverPercent(TerrainType.Ruins))
            Debug.LogWarning("guide_cover: the shot at the Mage no longer crosses any woods.");
        if (map.BlockedAt(archer, map.Index(7, 2)) < 0)
            Debug.LogWarning("guide_cover: the crag no longer stands between the archer and the Knight.");

        return new Shot(4.6f, 3.3f, 2.0f);
    }

    /// <summary>
    /// Sight and Fog: a stand of woods throws a blind spot behind it, and the archer's bird, perched
    /// beyond it, finds the Rogue the woods were hiding. The sight lines are the game's - FogOfWar over a real
    /// BattleMap - so the shadow is the one a player would actually have. Ground seen from where the
    /// archer stood a moment ago stays drawn, dimmed, as the board keeps it.
    /// </summary>
    static Shot Fog(Stage s)
    {
        string[] rows =
        {
            "FF.....RR....",
            "F.......F....",
            "..U.....F.FF.",
            "....F....U...",
            "W...FF.......",
            "W...FF...R...",
            "W...F.....F..",
            "..R......R...",
            "..FF..W......",
        };
        TerrainType[] layout = Stage.Parse(rows);
        var map = new BattleMap(rows[0].Length, rows.Length, layout);

        ClassDef archer = ClassLibrary.Get(UnitClass.Archer);
        SkillDef bird = null;
        for (int slot = 0; slot < archer.SkillCount; slot++)
            if (archer.SkillAt(slot).Kind == SkillKind.Scout) bird = archer.SkillAt(slot);

        var fog = new FogOfWar(map.CellCount);
        fog.Recompute(map, map.Index(2, 1), archer.Vision);    // where the archer came from
        fog.Recompute(map, map.Index(2, 4), archer.Vision);    // where the archer stands
        bool[] seen = fog.CopyVisible();

        var patch = new List<int>();
        if (bird != null) FogOfWar.CellsAround(map, map.Index(9, 2), bird.Radius, patch);
        foreach (int cell in patch) seen[cell] = true;

        s.Field(rows, (x, y) =>
        {
            int cell = map.Index(x, y);
            if (seen[cell]) return Color.white;
            return fog.IsExplored(cell) ? s.View.exploredTint : s.View.fogUnseen;
        });

        s.Unit(UnitClass.Archer, UnitPose.Idle, 2, 4, 1f, Gold, 1f);
        if (seen[map.Index(3, 2)]) s.Unit(UnitClass.Knight, UnitPose.Idle, 3, 2, -1f, Ink.PlayerColor(4), 1f);
        if (seen[map.Index(8, 3)]) s.Unit(UnitClass.Rogue, UnitPose.Idle, 8, 3, -1f, Ink.PlayerColor(7), 1f);
        s.Bird(9, 2, 1f, new Color(1f, 0.85f, 0.30f, 0.75f));

        return new Shot(6.0f, 4.0f, 2.75f);
    }

    /// <summary>
    /// The Mist: dead ground burnt round the edge, and the band the next shrink takes outlined. Both
    /// by the zone's own test - a circle on squared distance - at the radius now and one less.
    /// </summary>
    static Shot Mist(Stage s)
    {
        const int cx = 6, cy = 4, radius = 3;
        BattleView v = s.View;

        float burn = Mathf.Lerp(v.outsideZoneBurn.x, v.outsideZoneBurn.y, 0.5f);
        Color dead = Color.Lerp(Color.white, v.outsideZoneTint, v.outsideZoneStrength);
        dead = new Color(dead.r * burn, dead.g * burn, dead.b * burn, 1f);

        s.Field(new[]
        {
            "FFRR....FFWWF",
            "F...U...F..WF",
            "..F.....FF...",
            "W.F..R......U",
            "WW......U....",
            "W...F.....F..",
            "..U..W.....R.",
            "F.....WW..FF.",
            "FF.......F...",
        }, (x, y) => InCircle(x - cx, y - cy, radius) ? Color.white : dead);

        Color doomed = v.zoneDoomedColor;
        doomed.a *= 0.85f;
        for (int y = 0; y < 9; y++)
            for (int x = 0; x < 13; x++)
                if (InCircle(x - cx, y - cy, radius) && !InCircle(x - cx, y - cy, radius - 1))
                    s.Highlight(x, y, doomed, 1);

        s.Unit(UnitClass.Knight, UnitPose.Idle, 6, 4, 1f, Gold, 1f);
        s.Unit(UnitClass.Archer, UnitPose.Idle, 4, 5, 1f, Ink.PlayerColor(1), 1f);
        s.Unit(UnitClass.Mage, UnitPose.Idle, 7, 2, -1f, Ink.PlayerColor(2), 1f);
        s.Unit(UnitClass.Rogue, UnitPose.Idle, 9, 5, -1f, Ink.PlayerColor(7), 1f);

        return new Shot(6.0f, 3.85f, 2.35f);
    }

    static bool InCircle(int dx, int dy, int radius)
    {
        return dx * dx + dy * dy <= radius * radius;
    }

    /// <summary>Full colour near the middle of the action, the fog's explored tint past it - a vignette the game already owns.</summary>
    static Color Vignette(int x, int y, int ox, int oy, int reach, Stage s)
    {
        int dx = Mathf.Abs(x - ox), dy = Mathf.Abs(y - oy);
        int distance = Mathf.Max(dx, dy) + Mathf.Min(dx, dy) / 2;
        return distance <= reach ? Color.white : s.View.exploredTint;
    }

    // ================================================================ the stage

    /// <summary>
    /// A board drawn by hand with the Board's own sprites, at the Board's own sizes and sorting
    /// orders. The effects are single frames of what BattleView animates, each chosen at the moment
    /// that reads best as a still.
    /// </summary>
    class Stage
    {
        public readonly BattleView View;
        readonly Transform root;
        int width;

        public Stage(BattleView view)
        {
            View = view;
            root = new GameObject("GuideStage").transform;
        }

        public void Clear()
        {
            Object.DestroyImmediate(root.gameObject);
        }

        static Vector3 Cell(float x, float y)
        {
            return Origin + new Vector3(x, y, 0f);
        }

        /// <summary>Rows top first, as they read on the page; the result is bottom row first, as BattleMap indexes.</summary>
        public static TerrainType[] Parse(string[] rows)
        {
            int w = rows[0].Length, h = rows.Length;
            var layout = new TerrainType[w * h];
            for (int row = 0; row < h; row++)
                for (int x = 0; x < w; x++)
                {
                    char c = rows[row][x];
                    layout[(h - 1 - row) * w + x] =
                        c == 'F' ? TerrainType.Forest :
                        c == 'R' ? TerrainType.Rock :
                        c == 'W' ? TerrainType.Water :
                        c == 'U' ? TerrainType.Ruins : TerrainType.Plain;
                }
            return layout;
        }

        public TerrainType At(TerrainType[] layout, int x, int y)
        {
            int cell = y * width + x;
            return cell >= 0 && cell < layout.Length ? layout[cell] : TerrainType.Rock;
        }

        public TerrainType[] Field(string[] rows, System.Func<int, int, Color> tint)
        {
            TerrainType[] layout = Parse(rows);
            width = rows[0].Length;
            for (int y = 0; y < rows.Length; y++)
                for (int x = 0; x < width; x++)
                    Paint(View.terrainSprites[(int)layout[y * width + x]], Cell(x, y), tint(x, y), 0, Vector2.one, 0f);
            return layout;
        }

        public SpriteRenderer Paint(Sprite sprite, Vector3 at, Color colour, int order, Vector2 size, float rotation)
        {
            var go = new GameObject(sprite != null ? sprite.name : "empty");
            go.transform.SetParent(root, false);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.color = colour;
            sr.sortingOrder = order;
            go.transform.position = at;
            go.transform.localScale = new Vector3(size.x, size.y, 1f);
            go.transform.rotation = Quaternion.Euler(0f, 0f, rotation);
            return sr;
        }

        void Paint(Sprite sprite, Vector3 at, Color colour, int order, float size, float rotation)
        {
            Paint(sprite, at, colour, order, new Vector2(size, size), rotation);
        }

        static Color Alpha(Color c, float a)
        {
            c.a = a;
            return c;
        }

        /// <summary>A fighter and the ring at its feet, as BattleView.RenderUnits sizes them.</summary>
        public void Unit(UnitClass unitClass, UnitPose pose, int x, int y, float facing, Color ring, float alpha)
        {
            Unit(unitClass, pose, x, y, facing, ring, alpha, Vector3.zero);
        }

        public void Unit(UnitClass unitClass, UnitPose pose, int x, int y, float facing, Color ring, float alpha, Vector3 offset)
        {
            Vector3 at = Cell(x, y) + offset;
            Paint(ClassLibrary.Get(unitClass).SpriteFor(pose), at, new Color(1f, 1f, 1f, alpha), 10,
                new Vector2(1.02f * facing, 1.02f), 0f);
            ring.a *= alpha;
            Paint(View.markerSprite, at + new Vector3(0f, -0.34f, 0f), ring, 8, new Vector2(0.62f, 0.26f), 0f);
        }

        public void Highlight(int x, int y, Color colour, int order = 2)
        {
            Paint(View.highlightSprite, Cell(x, y), colour, order, 1f, 0f);
        }

        /// <summary>The dotted line, reticle and order badge, laid out as BattleView.RenderAim lays them.</summary>
        public void Aim(int fx, int fy, int tx, int ty, OrderType order)
        {
            Vector3 from = Cell(fx, fy), to = Cell(tx, ty);
            Vector3 delta = to - from;
            float length = delta.magnitude;

            Sprite dot = View.aimLineSprite;
            if (dot != null && length > 0.001f)
            {
                Vector2 span = dot.bounds.size;
                Vector3 step = delta / length;
                float angle = Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg;
                float dash = View.aimDashLength;
                float pitch = dash + View.aimDashGap;
                var scale = new Vector2(dash / span.x, View.aimLineWidth / span.y);
                var line = new Color(1f, 1f, 1f, View.aimLineAlpha);

                for (float travelled = 0.42f; travelled < length - 0.34f; travelled += pitch)
                    Paint(dot, from + step * (travelled + dash * 0.5f), line, 3, scale, angle);
            }

            Paint(View.aimCrossSprite, to, new Color(1f, 1f, 1f, 0.95f), 12, View.aimCrossScale, 0f);

            Sprite icon = View.orderIcons != null && (int)order < View.orderIcons.Length ? View.orderIcons[(int)order] : null;
            if (icon != null)
            {
                float badge = View.aimBadgeOffset;
                Paint(icon, to + new Vector3(badge, -badge, 0f), new Color(1f, 1f, 1f, 0.92f), 12, View.aimIconScale, 0f);
            }
        }

        public void Ward(int x, int y)
        {
            Paint(View.wardSprite, Cell(x, y), new Color(0.55f, 0.85f, 0.95f, 0.82f), 7, 1.33f, 0f);
        }

        /// <summary>BattleView.DrawSlash at <paramref name="k"/> of the way through its sweep.</summary>
        public void Slash(int fx, int fy, int tx, int ty, float k)
        {
            Vector3 from = Cell(fx, fy), to = Cell(tx, ty);
            Vector3 direction = to - from;
            float angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;
            Paint(View.slashSprite, Vector3.Lerp(from, to, 0.6f), new Color(1f, 1f, 1f, 1f - k * 0.6f), 7,
                0.75f + k * 0.45f, angle - 32f + k * 64f);
        }

        /// <summary>
        /// A beat after the Fireball lands: the flash has gone, the ground is burning, embers are
        /// out. Deeper than the in-game frame, whose flash reads as a pale disc once it is still.
        /// </summary>
        public void Fireball(int tx, int ty)
        {
            ClassDef mage = ClassLibrary.Get(UnitClass.Mage);
            Vector3 at = Cell(tx, ty);

            Paint(View.burstSprite, at, new Color(1f, 0.55f, 0.18f, 0.40f), 7, 2.6f, 0f);
            Paint(View.burstSprite, at, new Color(1f, 0.80f, 0.45f, 0.28f), 7, 2.0f, 40f);

            int[,] arms = { { 1, 0 }, { -1, 0 }, { 0, 1 }, { 0, -1 } };
            for (int i = 0; i < 4; i++)
            {
                int cell = (ty + arms[i, 1]) * 100 + tx + arms[i, 0];
                Vector3 seat = Cell(tx + arms[i, 0], ty + arms[i, 1])
                               + new Vector3((Scatter(cell, 5) - 0.5f) * 0.3f, (Scatter(cell, 6) - 0.5f) * 0.3f, 0f);
                Flame(seat, 0.9f, Scatter(cell, 7) * 360f, true);
            }
            Flame(at, 1.35f, 20f, false);
            Paint(View.puffSprite, at, new Color(1f, 1f, 1f, 0.9f), 7, 0.36f, 70f);

            int target = ty * 100 + tx;
            for (int i = 0; i < 7; i++)
            {
                float angle = (Scatter(target, 8 + i) + i) / 7f * Mathf.PI * 2f;
                var away = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f);
                Paint(mage.Projectile, at + away * 1.1f * (0.75f + Scatter(target, 20 + i) * 0.5f),
                    Alpha(mage.ProjectileTint, 1f), 7, 0.30f, angle * Mathf.Rad2Deg);
            }
        }

        void Flame(Vector3 seat, float scale, float rotation, bool smoke)
        {
            if (smoke)
                Paint(View.puffSprite, seat + new Vector3(0.10f, 0.22f, 0f) * scale, new Color(0.28f, 0.22f, 0.20f, 0.55f),
                    7, 1.00f * scale, rotation + 90f);
            Paint(View.puffSprite, seat, new Color(0.92f, 0.30f, 0.06f, 1f), 7, 0.95f * scale, rotation);
            Paint(View.puffSprite, seat, new Color(0.92f, 0.30f, 0.06f, 0.8f), 7, 0.85f * scale, rotation + 60f);
            Paint(View.puffSprite, seat, new Color(1f, 0.58f, 0.16f, 1f), 7, 0.68f * scale, rotation + 25f);
            Paint(View.puffSprite, seat, new Color(1f, 0.88f, 0.50f, 0.95f), 7, 0.42f * scale, rotation + 80f);
        }

        /// <summary>The Volley as its arrows come down: most landed, a few still falling, the shot leaving the bow.</summary>
        public void Volley(int fx, int fy, int tx, int ty)
        {
            Vector3 origin = Cell(fx, fy), centre = Cell(tx, ty);
            Vector3 dir = centre - origin;
            float angle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
            const float loose = 0.3f;
            Paint(View.arrowSprite, origin + dir.normalized * (0.35f + loose * 1.1f) + new Vector3(0f, loose * 0.55f, 0f),
                new Color(1f, 1f, 1f, 1f - loose * loose), 7, 0.82f * (1f - loose * 0.4f), angle + 18f);

            for (int x = tx - 1; x <= tx + 1; x++)
                for (int y = ty - 1; y <= ty + 1; y++)
                {
                    int cell = y * 100 + x;
                    Vector3 rest = Cell(x, y) + new Vector3((Scatter(cell, 2) - 0.5f) * 0.36f,
                        (Scatter(cell, 3) - 0.5f) * 0.30f + 0.22f, 0f);

                    // Falling only below the top row, so the rain does not climb out of the frame.
                    bool falling = y < ty + 1 && Scatter(cell, 1) > 0.5f;
                    Paint(View.arrowSprite, rest + new Vector3(0f, falling ? 0.75f : 0f, 0f), Color.white, 7, 0.82f, -90f);
                }
        }

        public void Lightning(int x, int y)
        {
            Vector3 at = Cell(x, y);
            var arc = new Color(0.72f, 0.86f, 1f);
            Paint(View.burstSprite, at, Alpha(arc, 0.45f), 7, 1.15f, 60f);
            Paint(View.puffSprite, at + new Vector3(0f, 0.6f, 0f), Alpha(arc, 0.18f), 6, 1.4f, 0f);
            if (View.lightningSprites != null && View.lightningSprites.Length > 0)
                Paint(View.lightningSprites[0], at + new Vector3(0f, 1.4f, 0f), Color.white, 7, new Vector2(0.85f, 2.8f), 0f);
            Paint(View.puffSprite, at, new Color(1f, 1f, 1f, 0.85f), 7, 0.45f, 0f);
        }

        /// <summary>A scouting bird hovering over its tile, its ring doubling as its shadow.</summary>
        public void Bird(int x, int y, float facing, Color ring)
        {
            if (View.birdSprites == null || View.birdSprites.Length == 0) return;
            Vector3 ground = Cell(x, y);
            Paint(View.markerSprite, ground + new Vector3(0f, -0.10f, 0f), ring, 8, new Vector2(0.40f, 0.17f), 0f);
            Paint(View.birdSprites[Mathf.Min(1, View.birdSprites.Length - 1)], ground + new Vector3(0f, View.birdAltitude, 0f),
                Color.white, 9, new Vector2(0.60f * facing, 0.60f), 0f);
        }

        /// <summary>BattleView's own hash, so a picture's patter matches the game's.</summary>
        static float Scatter(int cell, int salt)
        {
            uint h = (uint)cell * 73856093u ^ (uint)salt * 19349663u;
            h ^= h >> 13;
            h *= 2246822519u;
            h ^= h >> 16;
            return (h & 0xFFFFu) / 65535f;
        }
    }
}
