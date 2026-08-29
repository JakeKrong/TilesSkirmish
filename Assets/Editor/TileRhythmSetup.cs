using System.IO;
using TileRhythm;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

/// <summary>
/// One-shot generator: paints every sprite, then authors the Lobby and Game scenes with all
/// references wired. Re-runnable - it overwrites what it made last time.
/// </summary>
public static class TileRhythmSetup
{
    const string ArtDir = "Assets/Art";
    const string SkillDir = "Assets/Art/Skills";
    const string AudioDir = "Assets/Audio";
    const string ScenesDir = "Assets/Scenes";
    const string LobbyPath = ScenesDir + "/Lobby.unity";
    const string GamePath = ScenesDir + "/Game.unity";

    const int TileSize = 64;
    const int CharacterSize = 96;

    static readonly Vector2 Center = new Vector2(0.5f, 0.5f);

    // Interface palette. Panels sit dark, edges and headers do the separating.
    static readonly Color Parchment = new Color(0.91f, 0.89f, 0.83f);
    static readonly Color Muted = new Color(0.60f, 0.63f, 0.70f);
    static readonly Color Accent = new Color(0.85f, 0.68f, 0.32f);
    static readonly Color PanelDark = new Color(0.070f, 0.078f, 0.100f, 0.97f);
    static readonly Color PanelEdge = new Color(0.26f, 0.29f, 0.36f, 1f);
    static readonly Color HeaderFill = new Color(0.125f, 0.140f, 0.180f, 1f);
    static readonly Color BarDark = new Color(0.088f, 0.098f, 0.126f, 0.98f);
    static readonly Color Divider = new Color(0.26f, 0.29f, 0.36f, 0.55f);
    static readonly Color ButtonIdle = new Color(0.16f, 0.18f, 0.23f);

    // Character palette
    static readonly Color Skin = new Color(0.85f, 0.69f, 0.53f);
    static readonly Color Steel = new Color(0.74f, 0.78f, 0.84f);
    static readonly Color SteelDark = new Color(0.42f, 0.46f, 0.54f);
    static readonly Color Leather = new Color(0.46f, 0.32f, 0.20f);
    static readonly Color LeatherDark = new Color(0.26f, 0.18f, 0.12f);
    static readonly Color Wood = new Color(0.50f, 0.36f, 0.22f);
    static readonly Color Gold = new Color(0.86f, 0.70f, 0.30f);
    static readonly Color Shade = new Color(0f, 0f, 0f, 0.28f);
    static readonly Color KnightBlue = new Color(0.26f, 0.38f, 0.62f);
    static readonly Color ArcherGreen = new Color(0.28f, 0.46f, 0.28f);
    static readonly Color MagePurple = new Color(0.42f, 0.30f, 0.58f);
    static readonly Color RogueDark = new Color(0.30f, 0.30f, 0.39f);
    static readonly Color Arcane = new Color(0.55f, 0.85f, 0.95f);
    static readonly Color Crimson = new Color(0.70f, 0.22f, 0.22f);

    static Sprite solid;
    static Sprite panelFill;
    static Sprite panelEdge;
    static AudioClip[] sounds;

    [MenuItem("TileRhythm/Set Up Game")]
    public static void SetUpGame()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        EnsureFolder(ArtDir);
        EnsureFolder(SkillDir);
        EnsureFolder(AudioDir);
        EnsureFolder(ScenesDir);

        solid = PaintSolid("ui_solid");
        PaintFrames();
        sounds = SynthesiseSounds();

        Sprite[] terrain =
        {
            PaintTerrain("terrain_plain", new Color(0.42f, 0.50f, 0.33f), PlainMotif),
            PaintTerrain("terrain_forest", new Color(0.26f, 0.36f, 0.24f), ForestMotif),
            PaintTerrain("terrain_rock", new Color(0.34f, 0.34f, 0.38f), RockMotif),
            PaintTerrain("terrain_water", new Color(0.18f, 0.34f, 0.47f), WaterMotif),
            PaintTerrain("terrain_ruins", new Color(0.45f, 0.41f, 0.34f), RuinsMotif),
        };

        Sprite[] characters = PaintCharacters();
        Sprite highlight = PaintOutline("ui_highlight");
        Sprite marker = PaintRing("ui_marker");
        Sprite hit = PaintBurst("ui_hit");
        Sprite[] effects = PaintEffects();
        Sprite[] icons = PaintIcons();

        var classIcons = new Sprite[ClassLibrary.Count];
        for (int i = 0; i < ClassLibrary.Count; i++)
            classIcons[i] = characters[ClassLibrary.SpriteIndex((UnitClass)i, UnitPose.Idle)];

        Sprite[] skillArt = LoadSkillArt();

        BuildLobbyScene(classIcons, icons, skillArt);
        BuildGameScene(terrain, characters, classIcons, highlight, marker, hit, effects, icons, skillArt);

        EditorBuildSettings.scenes = new[]
        {
            new EditorBuildSettingsScene(LobbyPath, true),
            new EditorBuildSettingsScene(GamePath, true),
        };

        AssetDatabase.SaveAssets();
        EditorSceneManager.OpenScene(LobbyPath);
        Debug.Log("TileRhythm set up. Lobby and Game scenes rebuilt. Press Play on the Lobby scene.");
    }

    // ================================================================ drawing surface

    /// <summary>
    /// Signed-distance canvas. Each primitive is evaluated per pixel and blended with coverage
    /// antialiasing, which is what makes the generated characters read as drawn rather than blocky.
    /// </summary>
    class Canvas2D
    {
        public readonly int Size;
        public readonly Color[] Pixels;
        readonly float pixel;

        public Canvas2D(int size)
        {
            Size = size;
            Pixels = new Color[size * size];
            pixel = 2f / size;
        }

        public void Draw(System.Func<Vector2, float> distance, Color color)
        {
            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    var p = new Vector2((x + 0.5f) * pixel - 1f, (y + 0.5f) * pixel - 1f);
                    float coverage = Mathf.Clamp01(0.5f - distance(p) / pixel);
                    if (coverage <= 0f) continue;
                    Blend(y * Size + x, color, coverage * color.a);
                }
            }
        }

        void Blend(int index, Color src, float alpha)
        {
            Color dst = Pixels[index];
            float outAlpha = alpha + dst.a * (1f - alpha);
            if (outAlpha <= 0.0001f)
            {
                Pixels[index] = new Color(0f, 0f, 0f, 0f);
                return;
            }

            float inv = dst.a * (1f - alpha);
            Pixels[index] = new Color(
                (src.r * alpha + dst.r * inv) / outAlpha,
                (src.g * alpha + dst.g * inv) / outAlpha,
                (src.b * alpha + dst.b * inv) / outAlpha,
                outAlpha);
        }

        public void Ellipse(float cx, float cy, float rx, float ry, Color color)
        {
            Draw(p =>
            {
                var q = new Vector2((p.x - cx) / rx, (p.y - cy) / ry);
                return (q.magnitude - 1f) * Mathf.Min(rx, ry);
            }, color);
        }

        public void Box(float cx, float cy, float hw, float hh, float round, Color color)
        {
            Draw(p =>
            {
                var q = new Vector2(Mathf.Abs(p.x - cx) - (hw - round), Mathf.Abs(p.y - cy) - (hh - round));
                return new Vector2(Mathf.Max(q.x, 0f), Mathf.Max(q.y, 0f)).magnitude
                       + Mathf.Min(Mathf.Max(q.x, q.y), 0f) - round;
            }, color);
        }

        public void Capsule(float x0, float y0, float x1, float y1, float radius, Color color)
        {
            var a = new Vector2(x0, y0);
            var ba = new Vector2(x1 - x0, y1 - y0);
            float baLen = Vector2.Dot(ba, ba);

            Draw(p =>
            {
                Vector2 pa = p - a;
                float h = baLen <= 0.0001f ? 0f : Mathf.Clamp01(Vector2.Dot(pa, ba) / baLen);
                return (pa - ba * h).magnitude - radius;
            }, color);
        }

        public void Tri(Vector2 a, Vector2 b, Vector2 c, Color color)
        {
            Draw(p => TriangleDistance(p, a, b, c), color);
        }

        /// <summary>Rounded-rect outline, drawn as the annulus of the box distance field.</summary>
        public void BoxOutline(float cx, float cy, float hw, float hh, float round, float thickness, Color color)
        {
            Draw(p =>
            {
                var q = new Vector2(Mathf.Abs(p.x - cx) - (hw - round), Mathf.Abs(p.y - cy) - (hh - round));
                float d = new Vector2(Mathf.Max(q.x, 0f), Mathf.Max(q.y, 0f)).magnitude
                          + Mathf.Min(Mathf.Max(q.x, q.y), 0f) - round;
                return Mathf.Abs(d) - thickness * 0.5f;
            }, color);
        }

        static float TriangleDistance(Vector2 p, Vector2 p0, Vector2 p1, Vector2 p2)
        {
            Vector2 e0 = p1 - p0, e1 = p2 - p1, e2 = p0 - p2;
            Vector2 v0 = p - p0, v1 = p - p1, v2 = p - p2;

            Vector2 q0 = v0 - e0 * Mathf.Clamp01(Vector2.Dot(v0, e0) / Vector2.Dot(e0, e0));
            Vector2 q1 = v1 - e1 * Mathf.Clamp01(Vector2.Dot(v1, e1) / Vector2.Dot(e1, e1));
            Vector2 q2 = v2 - e2 * Mathf.Clamp01(Vector2.Dot(v2, e2) / Vector2.Dot(e2, e2));

            float s = Mathf.Sign(e0.x * e2.y - e0.y * e2.x);
            float dist = Mathf.Min(Mathf.Min(Vector2.Dot(q0, q0), Vector2.Dot(q1, q1)), Vector2.Dot(q2, q2));
            float sign = Mathf.Min(Mathf.Min(
                    s * (v0.x * e0.y - v0.y * e0.x),
                    s * (v1.x * e1.y - v1.y * e1.x)),
                s * (v2.x * e2.y - v2.y * e2.x));

            return -Mathf.Sqrt(dist) * Mathf.Sign(sign);
        }
    }

    static void Arc(Canvas2D c, float cx, float cy, float radius, float fromDegrees, float toDegrees,
        float thickness, Color color, int segments)
    {
        float prevX = 0f, prevY = 0f;
        for (int i = 0; i <= segments; i++)
        {
            float angle = Mathf.Deg2Rad * Mathf.Lerp(fromDegrees, toDegrees, i / (float)segments);
            float x = cx + Mathf.Cos(angle) * radius;
            float y = cy + Mathf.Sin(angle) * radius;
            if (i > 0) c.Capsule(prevX, prevY, x, y, thickness, color);
            prevX = x;
            prevY = y;
        }
    }

    // ================================================================ characters

    static Sprite[] PaintCharacters()
    {
        var result = new Sprite[ClassLibrary.Count * ClassLibrary.PoseCount];
        string[] classNames = { "knight", "archer", "mage", "rogue" };
        string[] poseNames = { "idle", "attack", "guard" };

        for (int cls = 0; cls < ClassLibrary.Count; cls++)
        {
            for (int p = 0; p < ClassLibrary.PoseCount; p++)
            {
                var canvas = new Canvas2D(CharacterSize);
                var pose = (UnitPose)p;

                switch ((UnitClass)cls)
                {
                    case UnitClass.Knight: DrawKnight(canvas, pose); break;
                    case UnitClass.Archer: DrawArcher(canvas, pose); break;
                    case UnitClass.Mage: DrawMage(canvas, pose); break;
                    default: DrawRogue(canvas, pose); break;
                }

                result[ClassLibrary.SpriteIndex((UnitClass)cls, pose)] = Encode(
                    "unit_" + classNames[cls] + "_" + poseNames[p],
                    CharacterSize, canvas.Pixels, CharacterSize);
            }
        }
        return result;
    }

    static void DrawKnight(Canvas2D c, UnitPose pose)
    {
        float lean = pose == UnitPose.Attack ? 0.08f : 0f;
        float drop = pose == UnitPose.Guard ? -0.07f : 0f;

        c.Ellipse(0f, -0.86f, 0.38f, 0.09f, Shade);
        c.Capsule(lean - 0.14f, -0.76f + drop, lean - 0.12f, -0.34f + drop, 0.085f, SteelDark);
        c.Capsule(lean + 0.14f, -0.76f + drop, lean + 0.12f, -0.34f + drop, 0.085f, SteelDark);

        c.Box(lean, -0.08f + drop, 0.25f, 0.29f, 0.09f, Steel);
        c.Box(lean, -0.12f + drop, 0.11f, 0.25f, 0.03f, KnightBlue);
        c.Ellipse(lean - 0.27f, 0.13f + drop, 0.13f, 0.10f, Steel);
        c.Ellipse(lean + 0.27f, 0.13f + drop, 0.13f, 0.10f, Steel);

        c.Ellipse(lean, 0.38f + drop, 0.19f, 0.20f, Steel);
        c.Box(lean, 0.36f + drop, 0.17f, 0.045f, 0.02f, new Color(0.13f, 0.14f, 0.18f));
        c.Box(lean, 0.61f + drop, 0.035f, 0.11f, 0.02f, Crimson);

        if (pose == UnitPose.Guard)
        {
            c.Capsule(lean + 0.30f, -0.42f + drop, lean + 0.44f, 0.05f + drop, 0.04f, Steel);
            c.Box(lean, -0.06f + drop, 0.30f, 0.34f, 0.09f, SteelDark);
            c.Box(lean, -0.06f + drop, 0.24f, 0.28f, 0.07f, KnightBlue);
            c.Box(lean, -0.06f + drop, 0.045f, 0.24f, 0.02f, Gold);
            c.Box(lean, 0.02f + drop, 0.20f, 0.045f, 0.02f, Gold);
            return;
        }

        float shieldX = pose == UnitPose.Attack ? -0.34f : -0.40f;
        c.Box(lean + shieldX, -0.05f + drop, 0.15f, 0.27f, 0.07f, SteelDark);
        c.Box(lean + shieldX, -0.05f + drop, 0.10f, 0.22f, 0.05f, KnightBlue);

        if (pose == UnitPose.Attack)
        {
            c.Capsule(lean + 0.26f, 0.14f, lean + 0.76f, 0.72f, 0.05f, Steel);
            c.Capsule(lean + 0.18f, 0.28f, lean + 0.38f, 0.06f, 0.038f, Gold);
        }
        else
        {
            c.Capsule(lean + 0.40f, -0.30f, lean + 0.40f, 0.56f, 0.045f, Steel);
            c.Capsule(lean + 0.28f, 0.16f, lean + 0.52f, 0.16f, 0.038f, Gold);
            c.Ellipse(lean + 0.40f, -0.36f, 0.06f, 0.06f, Gold);
        }
    }

    static void DrawArcher(Canvas2D c, UnitPose pose)
    {
        float lean = pose == UnitPose.Attack ? 0.05f : 0f;
        float drop = pose == UnitPose.Guard ? -0.09f : 0f;

        c.Ellipse(0f, -0.86f, 0.36f, 0.09f, Shade);
        c.Capsule(lean - 0.13f, -0.76f + drop, lean - 0.11f, -0.34f + drop, 0.08f, LeatherDark);
        c.Capsule(lean + 0.13f, -0.76f + drop, lean + 0.11f, -0.34f + drop, 0.08f, LeatherDark);

        c.Box(lean - 0.27f, 0.02f + drop, 0.07f, 0.20f, 0.03f, Leather);
        for (int i = -1; i <= 1; i++)
            c.Capsule(lean - 0.27f + i * 0.05f, 0.18f + drop, lean - 0.30f + i * 0.06f, 0.40f + drop, 0.016f, Wood);

        c.Box(lean, -0.10f + drop, 0.22f, 0.28f, 0.08f, ArcherGreen);
        c.Box(lean, -0.26f + drop, 0.235f, 0.05f, 0.02f, Leather);

        c.Ellipse(lean, 0.36f + drop, 0.20f, 0.20f, ArcherGreen);
        c.Ellipse(lean + 0.04f, 0.33f + drop, 0.135f, 0.135f, Skin);

        if (pose == UnitPose.Attack)
        {
            Arc(c, lean + 0.28f, 0.02f + drop, 0.40f, -72f, 72f, 0.034f, Wood, 7);
            c.Capsule(lean + 0.18f, 0.40f + drop, lean + 0.18f, -0.36f + drop, 0.012f, Parchment);
            c.Capsule(lean + 0.14f, 0.02f + drop, lean + 0.82f, 0.02f + drop, 0.020f, Wood);
            c.Tri(new Vector2(lean + 0.78f, -0.05f + drop), new Vector2(lean + 0.78f, 0.09f + drop),
                new Vector2(lean + 0.92f, 0.02f + drop), Steel);
            return;
        }

        if (pose == UnitPose.Guard)
        {
            Arc(c, lean - 0.06f, 0.00f + drop, 0.36f, 108f, 252f, 0.033f, Wood, 7);
            c.Capsule(lean + 0.04f, 0.34f + drop, lean + 0.04f, -0.34f + drop, 0.012f, Parchment);
            return;
        }

        Arc(c, lean - 0.32f, 0.02f, 0.38f, 108f, 252f, 0.033f, Wood, 7);
        c.Capsule(lean - 0.22f, 0.38f, lean - 0.22f, -0.34f, 0.012f, Parchment);
    }

    static void DrawMage(Canvas2D c, UnitPose pose)
    {
        float lean = pose == UnitPose.Attack ? 0.05f : 0f;
        float drop = pose == UnitPose.Guard ? -0.05f : 0f;

        c.Ellipse(0f, -0.86f, 0.38f, 0.09f, Shade);

        c.Tri(new Vector2(lean - 0.38f, -0.78f + drop), new Vector2(lean + 0.38f, -0.78f + drop),
            new Vector2(lean, 0.26f + drop), MagePurple);
        c.Box(lean, -0.74f + drop, 0.36f, 0.06f, 0.03f, MagePurple);
        c.Box(lean, -0.22f + drop, 0.28f, 0.045f, 0.02f, Gold);

        c.Ellipse(lean, 0.34f + drop, 0.16f, 0.16f, Skin);
        c.Ellipse(lean, 0.19f + drop, 0.12f, 0.10f, new Color(0.88f, 0.88f, 0.86f));

        c.Capsule(lean - 0.29f, 0.46f + drop, lean + 0.29f, 0.46f + drop, 0.05f, MagePurple);
        c.Tri(new Vector2(lean - 0.25f, 0.44f + drop), new Vector2(lean + 0.25f, 0.44f + drop),
            new Vector2(lean + 0.07f, 0.95f + drop), MagePurple);

        if (pose == UnitPose.Guard)
        {
            Arc(c, lean, -0.02f + drop, 0.46f, -78f, 78f, 0.045f,
                new Color(Arcane.r, Arcane.g, Arcane.b, 0.72f), 9);
            c.Capsule(lean + 0.34f, -0.70f, lean + 0.34f, 0.30f, 0.035f, Wood);
            return;
        }

        float staffTop = pose == UnitPose.Attack ? 0.76f : 0.56f;
        c.Capsule(lean + 0.38f, -0.72f, lean + 0.38f, staffTop, 0.038f, Wood);

        float orb = pose == UnitPose.Attack ? 0.155f : 0.10f;
        c.Ellipse(lean + 0.38f, staffTop + 0.08f, orb, orb, Arcane);
        if (pose == UnitPose.Attack)
            c.Ellipse(lean + 0.38f, staffTop + 0.08f, orb * 0.52f, orb * 0.52f, Color.white);
    }

    static void DrawRogue(Canvas2D c, UnitPose pose)
    {
        float lean = pose == UnitPose.Attack ? 0.10f : 0f;
        float drop = pose == UnitPose.Guard ? -0.12f : 0f;

        c.Ellipse(0f, -0.86f, 0.34f, 0.08f, Shade);
        c.Tri(new Vector2(lean - 0.36f, -0.78f + drop), new Vector2(lean + 0.08f, -0.78f + drop),
            new Vector2(lean - 0.06f, 0.34f + drop), new Color(0.22f, 0.22f, 0.30f));

        c.Capsule(lean - 0.12f, -0.76f + drop, lean - 0.10f, -0.34f + drop, 0.075f, RogueDark);
        c.Capsule(lean + 0.12f, -0.76f + drop, lean + 0.10f, -0.34f + drop, 0.075f, RogueDark);

        c.Box(lean, -0.10f + drop, 0.20f, 0.27f, 0.08f, RogueDark);
        c.Box(lean, -0.24f + drop, 0.215f, 0.045f, 0.02f, Leather);
        c.Capsule(lean - 0.16f, 0.10f + drop, lean + 0.16f, -0.17f + drop, 0.033f, Leather);

        c.Ellipse(lean, 0.36f + drop, 0.20f, 0.20f, RogueDark);
        c.Ellipse(lean + 0.05f, 0.33f + drop, 0.13f, 0.12f, new Color(0.11f, 0.11f, 0.15f));
        c.Box(lean + 0.07f, 0.35f + drop, 0.05f, 0.017f, 0.008f, new Color(0.95f, 0.75f, 0.35f));

        if (pose == UnitPose.Attack)
        {
            c.Capsule(lean + 0.14f, 0.02f + drop, lean + 0.72f, 0.10f + drop, 0.034f, Steel);
            c.Capsule(lean + 0.08f, 0.00f + drop, lean + 0.20f, 0.04f + drop, 0.05f, Leather);
            return;
        }

        if (pose == UnitPose.Guard)
        {
            c.Tri(new Vector2(lean - 0.34f, -0.70f + drop), new Vector2(lean + 0.34f, -0.70f + drop),
                new Vector2(lean, 0.28f + drop), new Color(0.25f, 0.25f, 0.33f));
            return;
        }

        c.Capsule(lean + 0.30f, -0.30f, lean + 0.32f, 0.10f, 0.032f, Steel);
        c.Capsule(lean + 0.30f, -0.34f, lean + 0.30f, -0.22f, 0.045f, Leather);
    }

    // ================================================================ effect sprites

    /// <summary>Order: slash, arrow, burst, puff, ward.</summary>
    static Sprite[] PaintEffects()
    {
        var slash = new Canvas2D(CharacterSize);
        Arc(slash, -0.30f, 0f, 0.72f, -52f, 52f, 0.10f, new Color(1f, 1f, 1f, 0.85f), 9);
        Arc(slash, -0.30f, 0f, 0.72f, -38f, 38f, 0.045f, Color.white, 9);

        var arrow = new Canvas2D(CharacterSize);
        arrow.Capsule(-0.58f, 0f, 0.30f, 0f, 0.045f, Wood);
        arrow.Tri(new Vector2(0.24f, -0.17f), new Vector2(0.24f, 0.17f), new Vector2(0.72f, 0f), Steel);
        arrow.Tri(new Vector2(-0.62f, -0.20f), new Vector2(-0.62f, 0.20f), new Vector2(-0.30f, 0f), Parchment);

        var burst = new Canvas2D(CharacterSize);
        Arc(burst, 0f, 0f, 0.66f, 0f, 360f, 0.11f, new Color(1f, 1f, 1f, 0.95f), 26);
        Arc(burst, 0f, 0f, 0.42f, 0f, 360f, 0.05f, new Color(1f, 1f, 1f, 0.55f), 20);

        var puff = new Canvas2D(CharacterSize);
        puff.Ellipse(-0.26f, -0.10f, 0.34f, 0.30f, new Color(1f, 1f, 1f, 0.55f));
        puff.Ellipse(0.22f, 0.06f, 0.30f, 0.27f, new Color(1f, 1f, 1f, 0.55f));
        puff.Ellipse(0.02f, 0.30f, 0.26f, 0.23f, new Color(1f, 1f, 1f, 0.50f));
        puff.Ellipse(0.04f, -0.28f, 0.28f, 0.22f, new Color(1f, 1f, 1f, 0.45f));

        var ward = new Canvas2D(CharacterSize);
        Arc(ward, 0f, 0f, 0.74f, 0f, 360f, 0.06f, new Color(1f, 1f, 1f, 0.9f), 28);
        for (int i = 0; i < 6; i++)
        {
            float a = Mathf.Deg2Rad * (i * 60f);
            float cx = Mathf.Cos(a), cy = Mathf.Sin(a);
            ward.Capsule(cx * 0.62f, cy * 0.62f, cx * 0.86f, cy * 0.86f, 0.035f, new Color(1f, 1f, 1f, 0.75f));
        }

        return new[]
        {
            Encode("fx_slash", CharacterSize, slash.Pixels, CharacterSize),
            Encode("fx_arrow", CharacterSize, arrow.Pixels, CharacterSize),
            Encode("fx_burst", CharacterSize, burst.Pixels, CharacterSize),
            Encode("fx_puff", CharacterSize, puff.Pixels, CharacterSize),
            Encode("fx_ward", CharacterSize, ward.Pixels, CharacterSize),
        };
    }

    // ================================================================ interface icons

    // Index into the array returned by PaintIcons.
    const int IconMove = 0, IconAttack = 1, IconSkill = 2, IconHold = 3, IconHp = 4;
    const int IconRange = 5, IconSight = 6, IconClock = 7, IconPlayers = 8, IconZone = 9;

    /// <summary>Flat white glyphs so the UI can tint them. Placeholders - swap the PNGs to restyle.</summary>
    static Sprite[] PaintIcons()
    {
        Color w = Color.white;

        var move = new Canvas2D(TileSize);
        move.Capsule(-0.40f, 0f, 0.40f, 0f, 0.09f, w);
        move.Capsule(0f, -0.40f, 0f, 0.40f, 0.09f, w);
        move.Tri(new Vector2(0.38f, -0.26f), new Vector2(0.38f, 0.26f), new Vector2(0.88f, 0f), w);
        move.Tri(new Vector2(-0.38f, -0.26f), new Vector2(-0.38f, 0.26f), new Vector2(-0.88f, 0f), w);
        move.Tri(new Vector2(-0.26f, 0.38f), new Vector2(0.26f, 0.38f), new Vector2(0f, 0.88f), w);
        move.Tri(new Vector2(-0.26f, -0.38f), new Vector2(0.26f, -0.38f), new Vector2(0f, -0.88f), w);

        var attack = new Canvas2D(TileSize);
        attack.Capsule(0f, -0.12f, 0f, 0.70f, 0.10f, w);
        attack.Tri(new Vector2(-0.11f, 0.66f), new Vector2(0.11f, 0.66f), new Vector2(0f, 0.93f), w);
        attack.Capsule(-0.34f, -0.20f, 0.34f, -0.20f, 0.085f, w);
        attack.Capsule(0f, -0.60f, 0f, -0.26f, 0.065f, w);
        attack.Ellipse(0f, -0.70f, 0.12f, 0.12f, w);

        var skill = new Canvas2D(TileSize);
        skill.Capsule(0f, -0.84f, 0f, 0.84f, 0.07f, w);
        skill.Capsule(-0.84f, 0f, 0.84f, 0f, 0.07f, w);
        skill.Capsule(-0.50f, -0.50f, 0.50f, 0.50f, 0.05f, w);
        skill.Capsule(-0.50f, 0.50f, 0.50f, -0.50f, 0.05f, w);
        skill.Ellipse(0f, 0f, 0.21f, 0.21f, w);

        var hold = new Canvas2D(TileSize);
        hold.Tri(new Vector2(-0.44f, 0.60f), new Vector2(0.44f, 0.60f), new Vector2(0f, 0.02f), w);
        hold.Tri(new Vector2(-0.44f, -0.60f), new Vector2(0.44f, -0.60f), new Vector2(0f, -0.02f), w);
        hold.Capsule(-0.56f, 0.70f, 0.56f, 0.70f, 0.09f, w);
        hold.Capsule(-0.56f, -0.70f, 0.56f, -0.70f, 0.09f, w);

        var hp = new Canvas2D(TileSize);
        hp.Ellipse(-0.30f, 0.26f, 0.36f, 0.34f, w);
        hp.Ellipse(0.30f, 0.26f, 0.36f, 0.34f, w);
        hp.Tri(new Vector2(-0.64f, 0.22f), new Vector2(0.64f, 0.22f), new Vector2(0f, -0.80f), w);

        var range = new Canvas2D(TileSize);
        Arc(range, 0f, 0f, 0.78f, 0f, 360f, 0.09f, w, 26);
        Arc(range, 0f, 0f, 0.44f, 0f, 360f, 0.08f, w, 20);
        range.Ellipse(0f, 0f, 0.14f, 0.14f, w);

        var sight = new Canvas2D(TileSize);
        Arc(sight, 0f, -0.52f, 0.95f, 33f, 147f, 0.085f, w, 14);
        Arc(sight, 0f, 0.52f, 0.95f, -147f, -33f, 0.085f, w, 14);
        sight.Ellipse(0f, 0f, 0.26f, 0.26f, w);

        var clock = new Canvas2D(TileSize);
        Arc(clock, 0f, 0f, 0.76f, 0f, 360f, 0.10f, w, 26);
        clock.Capsule(0f, 0f, 0f, 0.44f, 0.075f, w);
        clock.Capsule(0f, 0f, 0.32f, 0f, 0.065f, w);

        var players = new Canvas2D(TileSize);
        players.Ellipse(-0.40f, 0.56f, 0.21f, 0.21f, w);
        players.Capsule(-0.40f, -0.66f, -0.40f, -0.08f, 0.25f, w);
        players.Ellipse(0.40f, 0.56f, 0.21f, 0.21f, w);
        players.Capsule(0.40f, -0.66f, 0.40f, -0.08f, 0.25f, w);

        var zone = new Canvas2D(TileSize);
        Arc(zone, 0f, 0f, 0.72f, 0f, 360f, 0.075f, w, 26);
        zone.Tri(new Vector2(-0.18f, 0.98f), new Vector2(0.18f, 0.98f), new Vector2(0f, 0.50f), w);
        zone.Tri(new Vector2(-0.18f, -0.98f), new Vector2(0.18f, -0.98f), new Vector2(0f, -0.50f), w);
        zone.Tri(new Vector2(0.98f, -0.18f), new Vector2(0.98f, 0.18f), new Vector2(0.50f, 0f), w);
        zone.Tri(new Vector2(-0.98f, -0.18f), new Vector2(-0.98f, 0.18f), new Vector2(-0.50f, 0f), w);

        return new[]
        {
            Encode("icon_move", TileSize, move.Pixels, TileSize),
            Encode("icon_attack", TileSize, attack.Pixels, TileSize),
            Encode("icon_skill", TileSize, skill.Pixels, TileSize),
            Encode("icon_hold", TileSize, hold.Pixels, TileSize),
            Encode("icon_hp", TileSize, hp.Pixels, TileSize),
            Encode("icon_range", TileSize, range.Pixels, TileSize),
            Encode("icon_sight", TileSize, sight.Pixels, TileSize),
            Encode("icon_clock", TileSize, clock.Pixels, TileSize),
            Encode("icon_players", TileSize, players.Pixels, TileSize),
            Encode("icon_zone", TileSize, zone.Pixels, TileSize),
        };
    }

    // ================================================================ sound

    /// <summary>Tiny software synth: additive tones plus filtered noise, written straight to WAV.</summary>
    class Synth
    {
        public const int Rate = 44100;
        public readonly float[] Data;

        public Synth(float seconds)
        {
            Data = new float[Mathf.Max(1, (int)(Rate * seconds))];
        }

        public void Tone(float start, float duration, float from, float to, float amp, float decay, int wave)
        {
            int offset = (int)(start * Rate), count = (int)(duration * Rate);
            float phase = 0f;

            for (int i = 0; i < count; i++)
            {
                int index = offset + i;
                if (index < 0 || index >= Data.Length) continue;

                float u = i / (float)count;
                phase += Mathf.Lerp(from, to, u) / Rate;
                Data[index] += Shape(phase, wave) * amp * Mathf.Exp(-decay * u);
            }
        }

        static float Shape(float phase, int wave)
        {
            float p = phase - Mathf.Floor(phase);
            if (wave == 1) return p < 0.5f ? 1f : -1f;
            if (wave == 2) return 4f * Mathf.Abs(p - 0.5f) - 1f;
            if (wave == 3) return 2f * p - 1f;
            return Mathf.Sin(p * Mathf.PI * 2f);
        }

        public void Noise(float start, float duration, float amp, float decay, float smoothing)
        {
            int offset = (int)(start * Rate), count = (int)(duration * Rate);
            float previous = 0f;

            for (int i = 0; i < count; i++)
            {
                int index = offset + i;
                if (index < 0 || index >= Data.Length) continue;

                float u = i / (float)count;
                previous = Mathf.Lerp(previous, Random.value * 2f - 1f, smoothing);
                Data[index] += previous * amp * Mathf.Exp(-decay * u);
            }
        }

        /// <summary>Normalise and taper both ends so nothing clicks.</summary>
        public void Finish(float peak)
        {
            float loudest = 0f;
            for (int i = 0; i < Data.Length; i++) loudest = Mathf.Max(loudest, Mathf.Abs(Data[i]));
            if (loudest <= 0.0001f) return;

            float gain = peak / loudest;
            int fade = Mathf.Max(1, Mathf.Min(Data.Length / 2, (int)(Rate * 0.006f)));

            for (int i = 0; i < Data.Length; i++)
            {
                float v = Data[i] * gain;
                if (i < fade) v *= i / (float)fade;

                int tail = Data.Length - i;
                if (tail < fade) v *= tail / (float)fade;

                Data[i] = v;
            }
        }
    }

    static AudioClip[] SynthesiseSounds()
    {
        return new[]
        {
            SaveWav("sfx_ui_move", UiMove()),
            SaveWav("sfx_ui_confirm", UiConfirm()),
            SaveWav("sfx_ui_cancel", UiCancel()),
            SaveWav("sfx_step", Step()),
            SaveWav("sfx_sword", Sword()),
            SaveWav("sfx_bow", Bow()),
            SaveWav("sfx_impact", Impact()),
            SaveWav("sfx_fire", Fire()),
            SaveWav("sfx_shield", Shield()),
            SaveWav("sfx_teleport", Teleport()),
            SaveWav("sfx_death", Death()),
            SaveWav("sfx_tick", TickWarning()),
            SaveWav("sfx_start", MatchStart()),
            SaveWav("sfx_victory", Victory()),
            SaveWav("sfx_defeat", Defeat()),
        };
    }

    static Synth UiMove()
    {
        var s = new Synth(0.07f);
        s.Tone(0f, 0.06f, 720f, 760f, 0.6f, 7f, 0);
        s.Finish(0.5f);
        return s;
    }

    static Synth UiConfirm()
    {
        var s = new Synth(0.18f);
        s.Tone(0f, 0.07f, 520f, 540f, 0.6f, 4f, 0);
        s.Tone(0.06f, 0.11f, 780f, 800f, 0.6f, 4f, 0);
        s.Finish(0.6f);
        return s;
    }

    static Synth UiCancel()
    {
        var s = new Synth(0.14f);
        s.Tone(0f, 0.12f, 420f, 250f, 0.6f, 5f, 2);
        s.Finish(0.55f);
        return s;
    }

    static Synth Step()
    {
        var s = new Synth(0.14f);
        s.Tone(0f, 0.10f, 150f, 95f, 0.7f, 7f, 0);
        s.Noise(0f, 0.09f, 0.35f, 12f, 0.25f);
        s.Finish(0.55f);
        return s;
    }

    static Synth Sword()
    {
        var s = new Synth(0.26f);
        s.Noise(0f, 0.13f, 0.8f, 9f, 0.75f);           // the swing
        s.Tone(0.09f, 0.16f, 1400f, 900f, 0.35f, 9f, 0); // steel ring
        s.Tone(0.09f, 0.10f, 320f, 210f, 0.4f, 12f, 2);
        s.Finish(0.8f);
        return s;
    }

    static Synth Bow()
    {
        var s = new Synth(0.24f);
        s.Tone(0f, 0.09f, 330f, 150f, 0.7f, 14f, 3);   // string pluck
        s.Noise(0.03f, 0.16f, 0.4f, 8f, 0.55f);        // shaft whistle
        s.Finish(0.7f);
        return s;
    }

    static Synth Impact()
    {
        var s = new Synth(0.22f);
        s.Noise(0f, 0.14f, 0.85f, 14f, 0.35f);
        s.Tone(0f, 0.14f, 210f, 90f, 0.7f, 11f, 2);
        s.Finish(0.85f);
        return s;
    }

    static Synth Fire()
    {
        var s = new Synth(0.5f);
        s.Noise(0f, 0.42f, 0.8f, 5f, 0.5f);
        s.Tone(0f, 0.34f, 320f, 70f, 0.6f, 5f, 3);
        s.Tone(0.02f, 0.20f, 140f, 60f, 0.5f, 7f, 1);
        s.Finish(0.9f);
        return s;
    }

    static Synth Shield()
    {
        var s = new Synth(0.3f);
        s.Tone(0f, 0.22f, 540f, 500f, 0.5f, 8f, 1);
        s.Tone(0f, 0.26f, 810f, 760f, 0.35f, 7f, 1);
        s.Noise(0f, 0.07f, 0.5f, 16f, 0.8f);
        s.Finish(0.7f);
        return s;
    }

    static Synth Teleport()
    {
        var s = new Synth(0.32f);
        s.Tone(0f, 0.26f, 240f, 1250f, 0.6f, 3f, 0);
        s.Noise(0.10f, 0.18f, 0.3f, 7f, 0.6f);
        s.Finish(0.7f);
        return s;
    }

    static Synth Death()
    {
        var s = new Synth(0.6f);
        s.Tone(0f, 0.52f, 420f, 85f, 0.7f, 3.5f, 3);
        s.Tone(0f, 0.40f, 210f, 60f, 0.5f, 4f, 0);
        s.Finish(0.85f);
        return s;
    }

    static Synth TickWarning()
    {
        var s = new Synth(0.10f);
        s.Tone(0f, 0.08f, 900f, 900f, 0.6f, 6f, 0);
        s.Finish(0.45f);
        return s;
    }

    static Synth MatchStart()
    {
        var s = new Synth(0.75f);
        s.Tone(0.00f, 0.22f, 392f, 392f, 0.55f, 3f, 2);
        s.Tone(0.18f, 0.22f, 523f, 523f, 0.55f, 3f, 2);
        s.Tone(0.36f, 0.36f, 659f, 659f, 0.6f, 2.5f, 2);
        s.Finish(0.8f);
        return s;
    }

    static Synth Victory()
    {
        var s = new Synth(0.95f);
        s.Tone(0.00f, 0.20f, 523f, 523f, 0.5f, 3f, 2);
        s.Tone(0.16f, 0.20f, 659f, 659f, 0.5f, 3f, 2);
        s.Tone(0.32f, 0.20f, 784f, 784f, 0.5f, 3f, 2);
        s.Tone(0.48f, 0.42f, 1047f, 1047f, 0.6f, 2f, 2);
        s.Finish(0.85f);
        return s;
    }

    static Synth Defeat()
    {
        var s = new Synth(0.9f);
        s.Tone(0.00f, 0.26f, 392f, 392f, 0.5f, 3f, 2);
        s.Tone(0.22f, 0.26f, 330f, 330f, 0.5f, 3f, 2);
        s.Tone(0.44f, 0.44f, 247f, 247f, 0.55f, 2.5f, 2);
        s.Finish(0.8f);
        return s;
    }

    static AudioClip SaveWav(string name, Synth synth)
    {
        string path = AudioDir + "/" + name + ".wav";
        int samples = synth.Data.Length;

        using (var stream = new FileStream(path, FileMode.Create))
        using (var w = new BinaryWriter(stream))
        {
            w.Write(System.Text.Encoding.ASCII.GetBytes("RIFF"));
            w.Write(36 + samples * 2);
            w.Write(System.Text.Encoding.ASCII.GetBytes("WAVE"));
            w.Write(System.Text.Encoding.ASCII.GetBytes("fmt "));
            w.Write(16);
            w.Write((short)1);              // PCM
            w.Write((short)1);              // mono
            w.Write(Synth.Rate);
            w.Write(Synth.Rate * 2);        // byte rate
            w.Write((short)2);              // block align
            w.Write((short)16);             // bits
            w.Write(System.Text.Encoding.ASCII.GetBytes("data"));
            w.Write(samples * 2);

            for (int i = 0; i < samples; i++)
                w.Write((short)(Mathf.Clamp(synth.Data[i], -1f, 1f) * 32000f));
        }

        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);

        var importer = (AudioImporter)AssetImporter.GetAtPath(path);
        AudioImporterSampleSettings settings = importer.defaultSampleSettings;
        settings.loadType = AudioClipLoadType.DecompressOnLoad;
        settings.compressionFormat = AudioCompressionFormat.PCM;
        importer.defaultSampleSettings = settings;
        importer.forceToMono = true;
        importer.SaveAndReimport();

        return AssetDatabase.LoadAssetAtPath<AudioClip>(path);
    }

    static void CreateAudioBank()
    {
        var bank = new GameObject("Audio").AddComponent<AudioBank>();
        bank.uiMove = sounds[0];
        bank.uiConfirm = sounds[1];
        bank.uiCancel = sounds[2];
        bank.step = sounds[3];
        bank.sword = sounds[4];
        bank.bow = sounds[5];
        bank.impact = sounds[6];
        bank.fire = sounds[7];
        bank.shield = sounds[8];
        bank.teleport = sounds[9];
        bank.death = sounds[10];
        bank.tickWarning = sounds[11];
        bank.matchStart = sounds[12];
        bank.victory = sounds[13];
        bank.defeat = sounds[14];
    }

    // ================================================================ terrain and UI art

    delegate bool Shape(float u, float v, float r);

    static readonly Shape Circle = (u, v, r) => u * u + v * v <= r * r;

    static readonly Shape RoundedSquare = (u, v, r) =>
        Mathf.Pow(Mathf.Abs(u), 5f) + Mathf.Pow(Mathf.Abs(v), 5f) <= Mathf.Pow(r, 5f);

    static readonly Shape Burst = (u, v, r) =>
    {
        float a = (u + v) * 0.7071f, b = (u - v) * 0.7071f;
        return (Mathf.Abs(a) <= r * 0.20f && Mathf.Abs(b) <= r)
               || (Mathf.Abs(b) <= r * 0.20f && Mathf.Abs(a) <= r);
    };

    static float Coverage(Shape shape, float u, float v, float step, float r)
    {
        int hits = 0;
        for (int sy = -1; sy <= 1; sy++)
            for (int sx = -1; sx <= 1; sx++)
                if (shape(u + sx * step / 3f, v + sy * step / 3f, r)) hits++;
        return hits / 9f;
    }

    delegate Color Motif(Color baseColor, float u, float v);

    static float Hash(float u, float v)
    {
        float n = Mathf.Sin(u * 91.7f + v * 47.3f) * 43758.5453f;
        return n - Mathf.Floor(n);
    }

    static Color Shift(Color c, float amount)
    {
        return new Color(Mathf.Clamp01(c.r + amount), Mathf.Clamp01(c.g + amount), Mathf.Clamp01(c.b + amount), c.a);
    }

    static bool Blob(float u, float v, float cx, float cy, float r)
    {
        float du = u - cx, dv = v - cy;
        return du * du + dv * dv <= r * r;
    }

    static bool BoxTest(float u, float v, float cx, float cy, float hw, float hh)
    {
        return Mathf.Abs(u - cx) <= hw && Mathf.Abs(v - cy) <= hh;
    }

    static bool TreeTest(float u, float v, float cx, float cy, float h)
    {
        float dv = v - cy;
        if (dv < -h * 0.55f || dv > h) return false;
        return Mathf.Abs(u - cx) <= h * 0.60f * ((h - dv) / (h * 1.55f));
    }

    static readonly Motif PlainMotif = (c, u, v) => Hash(u, v) > 0.88f ? Shift(c, 0.07f) : c;

    static readonly Motif ForestMotif = (c, u, v) =>
    {
        if (TreeTest(u, v, -0.38f, -0.12f, 0.46f) || TreeTest(u, v, 0.32f, 0.14f, 0.50f)
            || TreeTest(u, v, 0.04f, -0.52f, 0.34f))
            return new Color(0.14f, 0.26f, 0.15f);
        return c;
    };

    static readonly Motif RockMotif = (c, u, v) =>
    {
        if (Blob(u, v, -0.24f, -0.14f, 0.44f) || Blob(u, v, 0.30f, 0.22f, 0.34f))
            return new Color(0.49f, 0.49f, 0.54f);
        return c;
    };

    static readonly Motif WaterMotif = (c, u, v) =>
    {
        float band = Mathf.Sin(v * 7.5f) * 0.5f + 0.5f;
        return band > 0.78f && Mathf.Abs(u) < 0.62f ? Shift(c, 0.16f) : c;
    };

    static readonly Motif RuinsMotif = (c, u, v) =>
    {
        if (BoxTest(u, v, -0.52f, -0.08f, 0.24f, 0.52f) || BoxTest(u, v, 0.18f, 0.30f, 0.40f, 0.22f)
            || BoxTest(u, v, 0.28f, -0.46f, 0.26f, 0.26f))
            return new Color(0.66f, 0.61f, 0.50f);
        return c;
    };

    delegate Color Painter(float u, float v, float step);

    static Sprite PaintTerrain(string name, Color baseColor, Motif motif)
    {
        return Paint(name, TileSize, TileSize, (u, v, step) =>
        {
            float cov = Coverage(RoundedSquare, u, v, step, 0.94f);
            if (cov <= 0f) return new Color(0f, 0f, 0f, 0f);

            Color c = motif(baseColor, u, v);
            c.a = cov;
            return c;
        });
    }

    static Sprite PaintOutline(string name)
    {
        return Paint(name, TileSize, TileSize, (u, v, step) =>
        {
            Color c = Color.white;
            c.a = Mathf.Clamp01(Coverage(RoundedSquare, u, v, step, 0.95f)
                                - Coverage(RoundedSquare, u, v, step, 0.80f));
            return c;
        });
    }

    static Sprite PaintRing(string name)
    {
        return Paint(name, TileSize, TileSize, (u, v, step) =>
        {
            Color c = Color.white;
            c.a = Mathf.Clamp01(Coverage(Circle, u, v, step, 0.95f) - Coverage(Circle, u, v, step, 0.72f));
            return c;
        });
    }

    static Sprite PaintBurst(string name)
    {
        return Paint(name, TileSize, TileSize, (u, v, step) =>
        {
            Color c = Color.white;
            c.a = Coverage(Burst, u, v, step, 0.85f);
            return c;
        });
    }

    static Sprite PaintSolid(string name)
    {
        return Paint(name, 8, 8, (u, v, step) => Color.white);
    }

    /// <summary>
    /// The 9-sliced frame pair every panel and button is built from: a rounded fill and a matching
    /// outline, kept separate so each can be tinted independently.
    /// </summary>
    static void PaintFrames()
    {
        const int size = 48;
        const float slice = 14f;

        var fill = new Canvas2D(size);
        fill.Box(0f, 0f, 0.94f, 0.94f, 0.40f, Color.white);
        panelFill = Encode("ui_frame_fill", size, fill.Pixels, size, slice);

        var edge = new Canvas2D(size);
        edge.BoxOutline(0f, 0f, 0.94f, 0.94f, 0.40f, 0.075f, Color.white);
        panelEdge = Encode("ui_frame_edge", size, edge.Pixels, size, slice);
    }

    static Sprite Paint(string name, int size, int pixelsPerUnit, Painter painter)
    {
        var pixels = new Color[size * size];
        float step = 2f / size;

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float u = (x + 0.5f) * step - 1f;
                float v = (y + 0.5f) * step - 1f;
                pixels[y * size + x] = painter(u, v, step);
            }
        }

        return Encode(name, size, pixels, pixelsPerUnit);
    }

    static Sprite Encode(string name, int size, Color[] pixels, int pixelsPerUnit)
    {
        return Encode(name, size, pixels, pixelsPerUnit, 0f);
    }

    static Sprite Encode(string name, int size, Color[] pixels, int pixelsPerUnit, float slice)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.SetPixels(pixels);
        tex.Apply();

        string path = ArtDir + "/" + name + ".png";
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);

        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.spritePixelsPerUnit = pixelsPerUnit;
        importer.alphaIsTransparency = true;
        importer.mipmapEnabled = false;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.filterMode = FilterMode.Bilinear;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        // A non-zero slice makes this a 9-sliced sprite, so panels keep crisp corners at any size.
        if (slice > 0f) importer.spriteBorder = new Vector4(slice, slice, slice, slice);
        importer.SaveAndReimport();

        return AssetDatabase.LoadAssetAtPath<Sprite>(path);
    }

    /// <summary>Imports the hand-authored skill art dropped into Assets/Art/Skills.</summary>
    static Sprite[] LoadSkillArt()
    {
        string[] files = { "Shield_Wall", "Volley", "Fireball", "Shadow_Step" };
        var result = new Sprite[files.Length];

        for (int i = 0; i < files.Length; i++)
        {
            string path = SkillDir + "/" + files[i] + ".png";
            if (!File.Exists(path))
            {
                Debug.LogWarning("Skill art missing: " + path + " - that skill will show no icon.");
                continue;
            }

            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            if (importer != null)
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.maxTextureSize = 256;   // shown at ~50px; 512 is wasted download
                importer.mipmapEnabled = false;
                importer.alphaIsTransparency = true;
                importer.SaveAndReimport();
            }

            result[i] = AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }
        return result;
    }

    // ================================================================ lobby scene

    static void BuildLobbyScene(Sprite[] classIcons, Sprite[] icons, Sprite[] skillArt)
    {
        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        MakeCamera(6f, 0f);
        Canvas canvas = MakeCanvas();
        CreateAudioBank();

        MakeText(canvas.transform, "Title", "TileRhythm", 52, TextAnchor.MiddleCenter, Center,
            new Vector2(0f, 300f), new Vector2(900f, 70f), Parchment);
        MakeText(canvas.transform, "Subtitle", "a medieval skirmish of tiles", 18, TextAnchor.MiddleCenter, Center,
            new Vector2(0f, 246f), new Vector2(900f, 26f), Muted);

        // ---- class picker
        var buttons = new Button[ClassLibrary.Count];
        var labels = new Text[ClassLibrary.Count];
        const float spacing = 150f;
        float startX = -(ClassLibrary.Count - 1) * spacing * 0.5f;

        for (int i = 0; i < ClassLibrary.Count; i++)
        {
            float x = startX + i * spacing;

            Button button = MakeButton(canvas.transform, "Class" + i, null, Center,
                new Vector2(x, 156f), new Vector2(124f, 124f), ButtonIdle, false);
            MakeIcon(button.transform, "Icon", classIcons[i], Center, Vector2.zero, 96f, Color.white);

            labels[i] = MakeText(canvas.transform, "ClassLabel" + i, ClassLibrary.All[i].Name, 19,
                TextAnchor.MiddleCenter, Center, new Vector2(x, 66f), new Vector2(146f, 26f), Parchment);
            buttons[i] = button;
        }

        // ---- character description: belongs to the class, so it sits above both cards
        Text blurb = MakeText(canvas.transform, "Blurb", string.Empty, 18, TextAnchor.MiddleCenter, Center,
            new Vector2(0f, 28f), new Vector2(760f, 28f), new Color(0.82f, 0.80f, 0.74f));

        // ---- stat card
        RectTransform stats = MakeFramedPanel(canvas.transform, "StatPanel", Center,
            new Vector2(-232f, -92f), new Vector2(316f, 200f));
        float statTop = MakePanelHeader(stats, "Attributes");

        int[] statIcons = { IconHp, IconAttack, IconRange, IconSight };
        string[] statNames = { "Health", "Damage", "Range", "Sight" };
        var statValues = new Text[statIcons.Length];
        var topLeft = new Vector2(0f, 1f);

        for (int i = 0; i < statIcons.Length; i++)
        {
            float y = statTop - 6f - i * 32f;
            MakeIcon(stats, "StatIcon" + i, icons[statIcons[i]], topLeft, new Vector2(18f, y), 22f, Accent);
            MakeText(stats, "StatName" + i, statNames[i], 15, TextAnchor.MiddleLeft, topLeft,
                new Vector2(50f, y - 1f), new Vector2(110f, 24f), Muted);
            statValues[i] = MakeText(stats, "StatValue" + i, string.Empty, 17, TextAnchor.MiddleRight, topLeft,
                new Vector2(150f, y - 1f), new Vector2(148f, 24f), Parchment);
        }

        // ---- skill card: art, name and what the skill does. Nothing about the character.
        RectTransform skill = MakeFramedPanel(canvas.transform, "SkillPanel", Center,
            new Vector2(232f, -92f), new Vector2(316f, 200f));
        float skillTop = MakePanelHeader(skill, "Signature Skill");

        Image skillArtImage = MakeIcon(skill, "SkillArt", null, topLeft,
            new Vector2(16f, skillTop - 4f), 72f, Color.white);
        Text skillName = MakeText(skill, "SkillName", string.Empty, 17, TextAnchor.UpperLeft, topLeft,
            new Vector2(98f, skillTop - 6f), new Vector2(202f, 44f), Accent);
        Text skillDetail = MakeText(skill, "SkillDetail", string.Empty, 14, TextAnchor.UpperLeft, topLeft,
            new Vector2(16f, skillTop - 86f), new Vector2(284f, 62f), new Color(0.78f, 0.76f, 0.70f));

        Button join = MakeButton(canvas.transform, "JoinButton", "Enter the Hall  [Enter]", Center,
            new Vector2(0f, -238f), new Vector2(320f, 58f), new Color(0.24f, 0.40f, 0.28f));
        Text status = MakeText(canvas.transform, "Status", string.Empty, 17, TextAnchor.MiddleCenter, Center,
            new Vector2(0f, -298f), new Vector2(880f, 30f), Muted);

        // Tucked into the corner, anchored to it rather than to the centre, so it stays out of the
        // way of the layout at any aspect ratio. LobbyUI hides it where quitting means nothing.
        Button quit = MakeButton(canvas.transform, "QuitButton", "Quit  [Esc]", new Vector2(0f, 0f),
            new Vector2(24f, 24f), new Vector2(150f, 42f), new Color(0.34f, 0.20f, 0.22f));

        var lobby = new GameObject("Lobby").AddComponent<LobbyUI>();
        lobby.classButtons = buttons;
        lobby.classLabels = labels;
        lobby.statValues = statValues;
        lobby.blurbText = blurb;
        lobby.skillIcons = skillArt;
        lobby.skillArtImage = skillArtImage;
        lobby.skillNameText = skillName;
        lobby.skillDetailText = skillDetail;
        lobby.joinButton = join;
        lobby.statusText = status;
        lobby.quitButton = quit;

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene, LobbyPath);
    }

    // ================================================================ game scene

    static void BuildGameScene(Sprite[] terrain, Sprite[] characters, Sprite[] classIcons,
        Sprite highlight, Sprite marker, Sprite hit, Sprite[] effects, Sprite[] icons, Sprite[] skillArt)
    {
        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        MakeCamera(10.2f, -0.37f);
        Canvas canvas = MakeCanvas();
        CreateAudioBank();

        var view = new GameObject("Board").AddComponent<BattleView>();
        view.terrainSprites = terrain;
        view.classSprites = characters;
        view.highlightSprite = highlight;
        view.markerSprite = marker;
        view.hitSprite = hit;
        view.slashSprite = effects[0];
        view.arrowSprite = effects[1];
        view.burstSprite = effects[2];
        view.puffSprite = effects[3];
        view.wardSprite = effects[4];
        view.tileSize = 1f;

        var match = new GameObject("Match").AddComponent<MatchController>();
        var hud = new GameObject("HUD").AddComponent<BattleHUD>();

        match.view = view;
        match.hud = hud;
        hud.match = match;
        hud.terrainIcons = terrain;
        hud.classIcons = classIcons;
        hud.skillIcons = skillArt;

        BuildBattlePanel(canvas, hud, icons);
        BuildWaitingPanel(canvas, hud);
        BuildResultPanel(canvas, hud);

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene, GamePath);
    }

    static void BuildBattlePanel(Canvas canvas, BattleHUD hud, Sprite[] icons)
    {
        RectTransform panel = NewStretch(canvas.transform, "BattlePanel", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        hud.battlePanel = panel.gameObject;

        var left = new Vector2(0f, 0.5f);
        var topLeft = new Vector2(0f, 1f);

        // ---- top bar
        RectTransform top = NewStretch(panel, "TopBar", new Vector2(0f, 1f), new Vector2(1f, 1f),
            new Vector2(0f, -68f), Vector2.zero);
        AddBackground(top, BarDark);

        MakeIcon(top, "ClockIcon", icons[IconClock], left, new Vector2(24f, 0f), 22f, Accent);
        hud.tickText = MakeText(top, "Tick", "Tick 0", 19, TextAnchor.MiddleLeft, left,
            new Vector2(54f, 0f), new Vector2(220f, 26f), Parchment);

        MakeTopSeparator(top, 286f);

        MakeIcon(top, "PlayersIcon", icons[IconPlayers], left, new Vector2(308f, 0f), 22f, Accent);
        hud.aliveText = MakeText(top, "Alive", string.Empty, 19, TextAnchor.MiddleLeft, left,
            new Vector2(338f, 0f), new Vector2(130f, 26f), Parchment);

        MakeTopSeparator(top, 470f);

        MakeIcon(top, "ZoneIcon", icons[IconZone], left, new Vector2(492f, 0f), 22f, Accent);
        hud.zoneText = MakeText(top, "Zone", string.Empty, 19, TextAnchor.MiddleLeft, left,
            new Vector2(522f, 0f), new Vector2(240f, 26f), Parchment);

        hud.forfeitButton = MakeButton(top, "ForfeitButton", "Leave", new Vector2(1f, 0.5f),
            new Vector2(-20f, 0f), new Vector2(130f, 36f), new Color(0.34f, 0.20f, 0.22f));

        // timer rail sits directly under the bar and doubles as its bottom border
        RectTransform track = NewStretch(panel, "TimerTrack", new Vector2(0f, 1f), new Vector2(1f, 1f),
            new Vector2(0f, -78f), new Vector2(0f, -68f));
        AddBackground(track, new Color(0.15f, 0.16f, 0.21f, 1f));

        RectTransform fill = NewStretch(track, "TimerFill", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        var fillImage = fill.gameObject.AddComponent<Image>();
        fillImage.sprite = solid;
        fillImage.color = Accent;
        fillImage.type = Image.Type.Filled;
        fillImage.fillMethod = Image.FillMethod.Horizontal;
        fillImage.fillOrigin = (int)Image.OriginHorizontal.Left;
        fillImage.fillAmount = 1f;
        fillImage.raycastTarget = false;
        hud.timerFill = fillImage;

        // ---- your unit
        RectTransform self = MakeFramedPanel(panel, "SelfPanel", left, new Vector2(20f, 136f), new Vector2(300f, 292f));
        float selfTop = MakePanelHeader(self, "Your Unit");

        hud.selfClassIcon = MakeIcon(self, "ClassIcon", null, topLeft, new Vector2(16f, selfTop - 2f), 46f, Color.white);
        hud.selfNameText = MakeText(self, "Name", string.Empty, 21, TextAnchor.MiddleLeft, topLeft,
            new Vector2(72f, selfTop - 8f), new Vector2(212f, 30f), Parchment);

        MakeDivider(self, "StatRule", selfTop - 54f);

        hud.selfHpText = MakeStatRow(self, "Hp", icons[IconHp], selfTop - 66f);
        hud.selfDamageText = MakeStatRow(self, "Damage", icons[IconAttack], selfTop - 96f);
        hud.selfRangeText = MakeStatRow(self, "Range", icons[IconRange], selfTop - 126f);
        hud.selfSightText = MakeStatRow(self, "Sight", icons[IconSight], selfTop - 156f);

        MakeDivider(self, "SkillRule", selfTop - 186f);

        hud.selfSkillIcon = MakeIcon(self, "SkillArt", null, topLeft,
            new Vector2(16f, selfTop - 196f), 44f, Color.white);
        hud.selfSkillText = MakeText(self, "Skill", string.Empty, 14, TextAnchor.UpperLeft, topLeft,
            new Vector2(70f, selfTop - 196f), new Vector2(214f, 46f), new Color(0.80f, 0.78f, 0.72f));

        // ---- tile inspector
        RectTransform inspect = MakeFramedPanel(panel, "InspectPanel", left, new Vector2(20f, -136f), new Vector2(300f, 228f));
        float inspectTop = MakePanelHeader(inspect, "Tile");
        hud.inspectTitleText = MakeText(inspect, "Coords", string.Empty, 13, TextAnchor.MiddleRight,
            new Vector2(1f, 1f), new Vector2(-14f, -9f), new Vector2(120f, 20f), Muted);

        hud.inspectTerrainIcon = MakeIcon(inspect, "TerrainIcon", null, topLeft,
            new Vector2(16f, inspectTop - 2f), 40f, Color.white);
        hud.inspectTerrainText = MakeText(inspect, "Terrain", string.Empty, 18, TextAnchor.MiddleLeft, topLeft,
            new Vector2(66f, inspectTop - 6f), new Vector2(218f, 24f), Parchment);
        hud.inspectTraitsText = MakeText(inspect, "Traits", string.Empty, 13, TextAnchor.UpperLeft, topLeft,
            new Vector2(66f, inspectTop - 30f), new Vector2(218f, 62f), new Color(0.74f, 0.72f, 0.66f));

        MakeDivider(inspect, "UnitRule", inspectTop - 96f);

        hud.inspectUnitIcon = MakeIcon(inspect, "UnitIcon", null, topLeft,
            new Vector2(16f, inspectTop - 108f), 40f, Color.white);
        hud.inspectUnitText = MakeText(inspect, "Unit", string.Empty, 14, TextAnchor.UpperLeft, topLeft,
            new Vector2(66f, inspectTop - 106f), new Vector2(218f, 72f), new Color(0.80f, 0.78f, 0.72f));

        // ---- log
        RectTransform right = MakeFramedPanel(panel, "LogPanel", new Vector2(1f, 0.5f), new Vector2(-20f, 16f),
            new Vector2(300f, 532f));
        float logTop = MakePanelHeader(right, "Battle Log");
        hud.logText = MakeText(right, "LogText", string.Empty, 15, TextAnchor.UpperLeft, topLeft,
            new Vector2(16f, logTop - 2f), new Vector2(268f, 470f), new Color(0.80f, 0.78f, 0.72f));

        // ---- orders
        RectTransform bottom = NewStretch(panel, "OrderBar", Vector2.zero, new Vector2(1f, 0f),
            Vector2.zero, new Vector2(0f, 104f));
        AddBackground(bottom, BarDark);

        RectTransform orderRule = NewStretch(bottom, "TopRule", new Vector2(0f, 1f), new Vector2(1f, 1f),
            new Vector2(0f, -2f), Vector2.zero);
        var ruleImage = orderRule.gameObject.AddComponent<Image>();
        ruleImage.sprite = solid;
        ruleImage.color = PanelEdge;
        ruleImage.raycastTarget = false;

        hud.moveButton = MakeIconButton(bottom, "MoveButton", "Move  [1]", icons[IconMove], Center,
            new Vector2(-258f, 14f), new Vector2(160f, 52f), new Color(0.17f, 0.31f, 0.40f));
        hud.attackButton = MakeIconButton(bottom, "AttackButton", "Attack  [2]", icons[IconAttack], Center,
            new Vector2(-86f, 14f), new Vector2(160f, 52f), new Color(0.40f, 0.20f, 0.21f));
        hud.skillButton = MakeIconButton(bottom, "SkillButton", "Skill  [3]", icons[IconSkill], Center,
            new Vector2(86f, 14f), new Vector2(160f, 52f), new Color(0.31f, 0.21f, 0.40f));
        hud.waitButton = MakeIconButton(bottom, "WaitButton", "Hold  [4]", icons[IconHold], Center,
            new Vector2(258f, 14f), new Vector2(160f, 52f), new Color(0.21f, 0.23f, 0.29f));

        // The skill button shows the class's own art on top of the generic glyph.
        hud.skillButtonIcon = MakeIcon(hud.skillButton.transform, "SkillArt", null,
            new Vector2(0f, 0.5f), new Vector2(12f, 0f), 30f, Color.white);

        hud.orderHintText = MakeText(bottom, "OrderHint", string.Empty, 16, TextAnchor.MiddleCenter, Center,
            new Vector2(0f, -30f), new Vector2(1000f, 24f), Muted);
    }

    static void MakeTopSeparator(Transform bar, float x)
    {
        RectTransform rule = NewRect(bar, "Sep" + x, new Vector2(0f, 0.5f), new Vector2(x, 0f), new Vector2(1f, 26f));
        var image = rule.gameObject.AddComponent<Image>();
        image.sprite = solid;
        image.color = Divider;
        image.raycastTarget = false;
    }

    static void BuildWaitingPanel(Canvas canvas, BattleHUD hud)
    {
        RectTransform panel = NewStretch(canvas.transform, "WaitingPanel", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        AddBackground(panel, new Color(0.045f, 0.052f, 0.070f, 0.98f));
        hud.waitingPanel = panel.gameObject;

        MakeText(panel, "Heading", "The Great Hall", 42, TextAnchor.MiddleCenter, Center,
            new Vector2(0f, 236f), new Vector2(900f, 56f), Parchment);

        RectTransform card = MakeFramedPanel(panel, "RosterPanel", Center,
            new Vector2(0f, 30f), new Vector2(560f, 300f));
        float rosterTop = MakePanelHeader(card, "Combatants");
        hud.rosterText = MakeText(card, "Roster", string.Empty, 18, TextAnchor.UpperLeft, new Vector2(0f, 1f),
            new Vector2(22f, rosterTop - 4f), new Vector2(516f, 244f), new Color(0.82f, 0.80f, 0.74f));

        hud.startButton = MakeButton(panel, "StartButton", "Call the Muster  [Enter]", Center,
            new Vector2(0f, -186f), new Vector2(340f, 60f), new Color(0.24f, 0.40f, 0.28f));

        hud.leaveHallButton = MakeButton(panel, "LeaveHallButton", "Leave the Hall  [Esc]", Center,
            new Vector2(0f, -256f), new Vector2(260f, 46f), new Color(0.34f, 0.20f, 0.22f));

        hud.startHintText = MakeText(panel, "StartHint", string.Empty, 16, TextAnchor.MiddleCenter, Center,
            new Vector2(0f, -306f), new Vector2(900f, 28f), Muted);
    }

    static void BuildResultPanel(Canvas canvas, BattleHUD hud)
    {
        RectTransform panel = NewStretch(canvas.transform, "ResultPanel", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        AddBackground(panel, new Color(0.045f, 0.052f, 0.070f, 0.96f));
        hud.resultPanel = panel.gameObject;

        RectTransform card = MakeFramedPanel(panel, "ResultCard", Center,
            new Vector2(0f, 70f), new Vector2(680f, 260f));
        MakePanelHeader(card, "The Field is Held");

        hud.resultText = MakeText(card, "ResultText", string.Empty, 30, TextAnchor.MiddleCenter, Center,
            new Vector2(0f, -14f), new Vector2(628f, 190f), Parchment);

        hud.rematchButton = MakeButton(panel, "RematchButton", "Again  [Enter]", Center,
            new Vector2(0f, -110f), new Vector2(300f, 58f), new Color(0.24f, 0.40f, 0.28f));
        hud.leaveButton = MakeButton(panel, "LeaveButton", "Leave  [Esc]", Center,
            new Vector2(0f, -182f), new Vector2(300f, 50f), new Color(0.34f, 0.20f, 0.22f));
    }

    // ================================================================ scene parts

    static void MakeCamera(float orthographicSize, float y)
    {
        var go = new GameObject("Main Camera");
        go.tag = "MainCamera";
        go.transform.position = new Vector3(0f, y, -10f);

        var camera = go.AddComponent<Camera>();
        camera.orthographic = true;
        camera.orthographicSize = orthographicSize;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(0.07f, 0.08f, 0.11f);

        go.AddComponent<AudioListener>();
    }

    static Canvas MakeCanvas()
    {
        var go = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        var canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;

        var scaler = go.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1280f, 720f);
        scaler.matchWidthOrHeight = 0.5f;

        new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
        return canvas;
    }

    static Image MakeIcon(Transform parent, string name, Sprite sprite, Vector2 anchor,
        Vector2 position, float size, Color color)
    {
        RectTransform rect = NewRect(parent, name, anchor, position, new Vector2(size, size));
        var image = rect.gameObject.AddComponent<Image>();
        image.sprite = sprite;
        image.color = color;
        image.preserveAspect = true;
        image.raycastTarget = false;
        return image;
    }

    /// <summary>An icon with a value beside it, laid out from a panel's top-left corner.</summary>
    static Text MakeStatRow(Transform parent, string name, Sprite icon, float y)
    {
        var topLeft = new Vector2(0f, 1f);
        MakeIcon(parent, name + "Icon", icon, topLeft, new Vector2(18f, y), 22f, Parchment);
        return MakeText(parent, name + "Value", string.Empty, 17, TextAnchor.MiddleLeft,
            topLeft, new Vector2(48f, y - 1f), new Vector2(234f, 24f), Parchment);
    }

    static Button MakeIconButton(Transform parent, string name, string label, Sprite icon,
        Vector2 anchor, Vector2 position, Vector2 size, Color color)
    {
        Button button = MakeButton(parent, name, null, anchor, position, size, color);
        var left = new Vector2(0f, 0.5f);
        MakeIcon(button.transform, "Icon", icon, left, new Vector2(14f, 0f), 26f, Parchment);
        MakeText(button.transform, "Label", label, 19, TextAnchor.MiddleLeft, left,
            new Vector2(48f, 0f), new Vector2(size.x - 58f, 26f), Parchment);
        return button;
    }

    static void AddBackground(RectTransform rect, Color color)
    {
        var image = rect.gameObject.AddComponent<Image>();
        image.sprite = solid;
        image.color = color;
    }

    /// <summary>A framed panel: rounded fill plus a visible rim, so it reads as a distinct surface.</summary>
    static RectTransform MakeFramedPanel(Transform parent, string name, Vector2 anchor,
        Vector2 position, Vector2 size)
    {
        RectTransform rect = NewRect(parent, name, anchor, position, size);

        var fill = rect.gameObject.AddComponent<Image>();
        fill.sprite = panelFill;
        fill.type = Image.Type.Sliced;
        fill.color = PanelDark;

        RectTransform edge = NewStretch(rect, "Edge", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        var edgeImage = edge.gameObject.AddComponent<Image>();
        edgeImage.sprite = panelEdge;
        edgeImage.type = Image.Type.Sliced;
        edgeImage.color = PanelEdge;
        edgeImage.raycastTarget = false;

        return rect;
    }

    /// <summary>Titled strip across the top of a panel, with a rule under it. Returns the content top edge.</summary>
    static float MakePanelHeader(Transform panel, string title)
    {
        const float height = 30f;

        RectTransform strip = NewStretch(panel, "Header", new Vector2(0f, 1f), new Vector2(1f, 1f),
            new Vector2(3f, -height - 3f), new Vector2(-3f, -3f));
        var image = strip.gameObject.AddComponent<Image>();
        image.sprite = solid;
        image.color = HeaderFill;
        image.raycastTarget = false;

        MakeText(strip, "Title", title.ToUpperInvariant(), 13, TextAnchor.MiddleLeft,
            new Vector2(0f, 0.5f), new Vector2(13f, 0f), new Vector2(240f, 20f), Muted);

        MakeDivider(panel, "HeaderRule", -height - 3f);
        return -height - 9f;
    }

    static void MakeDivider(Transform panel, string name, float y)
    {
        RectTransform rule = NewStretch(panel, name, new Vector2(0f, 1f), new Vector2(1f, 1f),
            new Vector2(12f, y - 1f), new Vector2(-12f, y));
        var image = rule.gameObject.AddComponent<Image>();
        image.sprite = solid;
        image.color = Divider;
        image.raycastTarget = false;
    }

    static RectTransform NewRect(Transform parent, string name, Vector2 anchor, Vector2 position, Vector2 size)
    {
        var go = new GameObject(name, typeof(RectTransform));
        var rect = go.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = anchor;
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
        return rect;
    }

    static RectTransform NewStretch(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax,
        Vector2 offsetMin, Vector2 offsetMax)
    {
        var go = new GameObject(name, typeof(RectTransform));
        var rect = go.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = anchorMin;
        rect.anchorMax = anchorMax;
        rect.offsetMin = offsetMin;
        rect.offsetMax = offsetMax;
        return rect;
    }

    static Text MakeText(Transform parent, string name, string content, int fontSize, TextAnchor alignment,
        Vector2 anchor, Vector2 position, Vector2 size, Color color)
    {
        RectTransform rect = NewRect(parent, name, anchor, position, size);
        var text = rect.gameObject.AddComponent<Text>();
        text.font = UIFont();
        text.text = content;
        text.fontSize = fontSize;
        text.alignment = alignment;
        text.color = color;
        text.raycastTarget = false;
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        text.lineSpacing = 1.1f;
        return text;
    }

    static Button MakeButton(Transform parent, string name, string label, Vector2 anchor,
        Vector2 position, Vector2 size, Color color)
    {
        return MakeButton(parent, name, label, anchor, position, size, color, true);
    }

    /// <param name="tinted">
    /// Leave true for hover/press/disabled feedback. False where a script drives the colour itself -
    /// the lobby's class buttons - because ColorTint would overwrite it every frame.
    /// </param>
    static Button MakeButton(Transform parent, string name, string label, Vector2 anchor,
        Vector2 position, Vector2 size, Color color, bool tinted)
    {
        RectTransform rect = NewRect(parent, name, anchor, position, size);

        var image = rect.gameObject.AddComponent<Image>();
        image.sprite = panelFill;
        image.type = Image.Type.Sliced;
        image.color = color;

        RectTransform edge = NewStretch(rect, "Edge", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        var edgeImage = edge.gameObject.AddComponent<Image>();
        edgeImage.sprite = panelEdge;
        edgeImage.type = Image.Type.Sliced;
        edgeImage.color = new Color(1f, 1f, 1f, 0.22f);
        edgeImage.raycastTarget = false;

        var button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = image;

        if (tinted)
        {
            button.transition = Selectable.Transition.ColorTint;
            var colors = button.colors;
            colors.normalColor = new Color(0.92f, 0.92f, 0.92f, 1f);
            colors.highlightedColor = Color.white;
            colors.pressedColor = new Color(0.74f, 0.74f, 0.74f, 1f);
            colors.selectedColor = new Color(0.92f, 0.92f, 0.92f, 1f);
            // Clearly readable when an order is unavailable, e.g. a skill still on cooldown.
            colors.disabledColor = new Color(0.55f, 0.55f, 0.55f, 0.45f);
            colors.fadeDuration = 0.08f;
            button.colors = colors;
        }
        else
        {
            button.transition = Selectable.Transition.None;
        }

        if (!string.IsNullOrEmpty(label))
            MakeText(rect, "Label", label, 21, TextAnchor.MiddleCenter, Center, Vector2.zero, size, Parchment);

        return button;
    }

    static Font UIFont()
    {
        Font font = null;
        try { font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); }
        catch { /* older editors ship Arial instead */ }
        if (font == null) font = Resources.GetBuiltinResource<Font>("Arial.ttf");
        return font;
    }

    static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        int split = path.LastIndexOf('/');
        AssetDatabase.CreateFolder(path.Substring(0, split), path.Substring(split + 1));
    }
}
