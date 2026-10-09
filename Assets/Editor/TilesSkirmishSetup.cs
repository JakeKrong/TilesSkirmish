using System.IO;
using TilesSkirmish;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>
/// Regenerates the procedural sprites under Assets/Art and the synthesised sound effects under
/// Assets/Audio.
///
/// This tool owns assets only. The Lobby and Game scenes are hand-authored source kept under
/// version control, and are never rewritten from here. Re-running it repaints each PNG and WAV
/// in place, which leaves the file's .meta - and therefore its GUID - untouched, so every scene
/// and prefab reference to that sprite survives the regeneration.
/// </summary>
public static class TilesSkirmishSetup
{
    const string ArtDir = "Assets/Art";
    const string SkillDir = "Assets/Art/Skills";
    const string BackgroundDir = "Assets/Art/Backgrounds";
    const string AudioDir = "Assets/Audio";

    const int TileSize = 64;
    const int CharacterSize = 96;

    static readonly Color Parchment = new Color(0.91f, 0.89f, 0.83f);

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

    // The Warlock. A near-black coat that has to stay distinguishable from its own contour, lined
    // and sashed in the one crimson, and a blast that is dark at the rim and hot in the middle.
    static readonly Color WarlockSkin = new Color(0.47f, 0.30f, 0.21f);
    static readonly Color WarlockCoat = new Color(0.19f, 0.16f, 0.22f);
    static readonly Color WarlockCoatDark = new Color(0.11f, 0.10f, 0.15f);
    static readonly Color WarlockLining = new Color(0.34f, 0.11f, 0.13f);
    static readonly Color WarlockSash = new Color(0.62f, 0.16f, 0.19f);
    static readonly Color WarlockHorn = new Color(0.37f, 0.32f, 0.28f);
    static readonly Color WarlockHair = new Color(0.12f, 0.10f, 0.10f);
    static readonly Color Ember = new Color(0.95f, 0.38f, 0.26f);
    static readonly Color VoidDark = new Color(0.03f, 0.09f, 0.04f);
    static readonly Color VoidGreen = new Color(0.10f, 0.32f, 0.12f);
    static readonly Color VoidCore = new Color(0.50f, 0.92f, 0.36f);
    static readonly Color Arcane = new Color(0.55f, 0.85f, 0.95f);
    static readonly Color Crimson = new Color(0.70f, 0.22f, 0.22f);

    // Character finishing. Flat fills of similar value to the tile beneath them - steel on rock,
    // green on forest - lose their silhouette entirely without a contour, so every unit gets one.
    // Near-black rather than black: pure black crushes against the darker tiles.
    static readonly Color Contour = new Color(0.09f, 0.08f, 0.12f, 1f);
    const float ContourWidth = 2f;

    /// <summary>
    /// How far the figure is shrunk before outlining, to leave the contour somewhere to go. The
    /// contour then grows it back, so the unit's apparent size on the board barely changes.
    /// </summary>
    const float FigureInset = 0.94f;

    [MenuItem("TilesSkirmish/Regenerate Art and Audio")]
    public static void RegenerateArtAndAudio()
    {
        EnsureFolder(ArtDir);
        EnsureFolder(SkillDir);
        EnsureFolder(BackgroundDir);
        EnsureFolder(AudioDir);

        PaintSolid("ui_solid");
        PaintScrim("ui_scrim");
        PaintFrames();
        SoundDesign.SynthesiseAll();

        PaintTerrain("terrain_plain", new Color(0.42f, 0.50f, 0.33f), PlainDetail);
        PaintTerrain("terrain_forest", new Color(0.19f, 0.25f, 0.17f), ForestDetail);
        PaintTerrain("terrain_rock", new Color(0.34f, 0.34f, 0.38f), RockDetail);
        PaintTerrain("terrain_water", new Color(0.18f, 0.34f, 0.47f), WaterDetail);
        PaintTerrain("terrain_ruins", new Color(0.45f, 0.41f, 0.34f), RuinsDetail);

        PaintCharacters();
        PaintOutline("ui_highlight");
        PaintRing("ui_marker");
        PaintBurst("ui_hit");
        PaintAimDot("ui_aim_dot");
        PaintBolt("fx_bolt");
        PaintAimCross("ui_aim_cross");
        PaintEffects();
        PaintField();
        PaintBird();
        PaintIcons();
        GlyphSheet.Build();

        // Not painted - hand-authored art that only needs its import settings enforced.
        ImportSkillArt();
        ImportBackgrounds();

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("TilesSkirmish art and audio regenerated in place. "
                  + "Sprite GUIDs are unchanged, so scene and prefab references still resolve.");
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

        /// <summary>
        /// Any simple polygon, as one distance field. A silhouette built from separate triangles
        /// antialiases every shared edge twice and leaves a faint seam of background down each one;
        /// a single field has no interior edges to leave.
        /// </summary>
        public void Polygon(Vector2[] points, Color color)
        {
            Draw(p => PolygonDistance(p, points), color);
        }

        static float PolygonDistance(Vector2 p, Vector2[] v)
        {
            float d = Vector2.Dot(p - v[0], p - v[0]);
            float sign = 1f;

            for (int i = 0, j = v.Length - 1; i < v.Length; j = i, i++)
            {
                Vector2 e = v[j] - v[i];
                Vector2 w = p - v[i];
                Vector2 b = w - e * Mathf.Clamp01(Vector2.Dot(w, e) / Vector2.Dot(e, e));
                d = Mathf.Min(d, Vector2.Dot(b, b));

                // Winding by crossings: each edge the horizontal ray from p passes flips inside/outside.
                bool above = p.y >= v[i].y, below = p.y < v[j].y, left = e.x * w.y > e.y * w.x;
                if ((above && below && left) || (!above && !below && !left)) sign = -sign;
            }

            return sign * Mathf.Sqrt(d);
        }

        /// <summary>
        /// A band just inside a polygon's edge: everything within <paramref name="thickness"/> of
        /// the boundary, on the inside only. Measured from the one field rather than drawn as a
        /// second, smaller polygon, so the band is the same width along a cut corner as along a
        /// side - a scaled-down twin is thinner on the diagonals.
        /// </summary>
        public void PolygonRim(Vector2[] points, float thickness, Color color)
        {
            Draw(p => Mathf.Abs(PolygonDistance(p, points) + thickness * 0.5f) - thickness * 0.5f, color);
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

    /// <summary>
    /// Where <see cref="Arc"/> leaves off at one end of its sweep.
    ///
    /// Anything that has to meet the end of an arc asks for it rather than being typed a second
    /// time. The Archer's bowstring was typed a second time, and it drifted a fifth of the sprite
    /// inboard of the limbs - three poses of a bow with the string hanging across the archer's
    /// chest, touching no wood at either end.
    /// </summary>
    static Vector2 ArcEnd(float cx, float cy, float radius, float degrees)
    {
        float a = Mathf.Deg2Rad * degrees;
        return new Vector2(cx + Mathf.Cos(a) * radius, cy + Mathf.Sin(a) * radius);
    }

    // ================================================================ pixel post-processing

    /// <summary>
    /// Straight-alpha "src over dst", matching <see cref="Canvas2D.Blend"/>. Kept as a free function
    /// because the post-process passes below composite whole buffers rather than single primitives.
    /// </summary>
    static Color OverOne(Color src, Color dst)
    {
        float outAlpha = src.a + dst.a * (1f - src.a);
        if (outAlpha <= 0.0001f) return new Color(0f, 0f, 0f, 0f);

        float inv = dst.a * (1f - src.a);
        return new Color(
            (src.r * src.a + dst.r * inv) / outAlpha,
            (src.g * src.a + dst.g * inv) / outAlpha,
            (src.b * src.a + dst.b * inv) / outAlpha,
            outAlpha);
    }

    /// <summary>Lays <paramref name="top"/> over <paramref name="bottom"/> into a fresh buffer.</summary>
    static Color[] Over(Color[] top, Color[] bottom)
    {
        var result = new Color[top.Length];
        for (int i = 0; i < top.Length; i++) result[i] = OverOne(top[i], bottom[i]);
        return result;
    }

    /// <summary>
    /// Grows the source silhouette by <paramref name="thickness"/> pixels and returns the grown shape
    /// in <paramref name="color"/>, ready to sit *behind* the original. Flat-colour figures read as
    /// mush against a busy tile without this contour.
    ///
    /// The grow is distance-weighted rather than a plain neighbourhood max, so the outer edge stays
    /// antialiased instead of turning into a staircase.
    /// </summary>
    static Color[] OutlineLayer(Color[] pixels, int size, Color color, float thickness)
    {
        var layer = new Color[pixels.Length];
        int reach = Mathf.CeilToInt(thickness) + 1;

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float grown = 0f;

                for (int dy = -reach; dy <= reach && grown < 1f; dy++)
                {
                    int sy = y + dy;
                    if (sy < 0 || sy >= size) continue;

                    for (int dx = -reach; dx <= reach; dx++)
                    {
                        int sx = x + dx;
                        if (sx < 0 || sx >= size) continue;

                        float alpha = pixels[sy * size + sx].a;
                        if (alpha <= 0f) continue;

                        float falloff = Mathf.Clamp01(thickness + 0.5f - Mathf.Sqrt(dx * dx + dy * dy));
                        if (falloff <= 0f) continue;

                        grown = Mathf.Max(grown, alpha * falloff);
                        if (grown >= 1f) break;
                    }
                }

                layer[y * size + x] = new Color(color.r, color.g, color.b, color.a * grown);
            }
        }

        return layer;
    }

    /// <summary>
    /// Convenience wrapper: contour <paramref name="pixels"/> in place by compositing it over its own
    /// outline layer.
    /// </summary>
    static Color[] Outline(Color[] pixels, int size, Color color, float thickness)
    {
        return Over(pixels, OutlineLayer(pixels, size, color, thickness));
    }

    /// <summary>
    /// Shrinks the image about its centre, leaving transparent margin at the edges.
    ///
    /// Outlining grows a silhouette outwards, and several poses already run right up to the canvas
    /// edge - the mage's raised orb reaches within a quarter-pixel of the top - so the contour would
    /// be sliced off without this. Resampling the finished buffer avoids having to re-derive every
    /// coordinate inside the four drawing routines.
    /// </summary>
    static Color[] Inset(Color[] pixels, int size, float scale)
    {
        var result = new Color[pixels.Length];
        float centre = (size - 1) * 0.5f;

        for (int y = 0; y < size; y++)
        {
            float sy = centre + (y - centre) / scale;

            for (int x = 0; x < size; x++)
            {
                float sx = centre + (x - centre) / scale;
                result[y * size + x] = SampleClear(pixels, size, sx, sy);
            }
        }

        return result;
    }

    /// <summary>Bilinear sample that reads as fully transparent outside the buffer.</summary>
    static Color SampleClear(Color[] pixels, int size, float x, float y)
    {
        int x0 = Mathf.FloorToInt(x);
        int y0 = Mathf.FloorToInt(y);
        float tx = x - x0;
        float ty = y - y0;

        Color c00 = TexelClear(pixels, size, x0, y0);
        Color c10 = TexelClear(pixels, size, x0 + 1, y0);
        Color c01 = TexelClear(pixels, size, x0, y0 + 1);
        Color c11 = TexelClear(pixels, size, x0 + 1, y0 + 1);

        return Color.Lerp(Color.Lerp(c00, c10, tx), Color.Lerp(c01, c11, tx), ty);
    }

    static Color TexelClear(Color[] pixels, int size, int x, int y)
    {
        if (x < 0 || x >= size || y < 0 || y >= size) return new Color(0f, 0f, 0f, 0f);
        return pixels[y * size + x];
    }

    /// <summary>
    /// Multiplies a top-lit vertical ramp through the buffer, so flat fills gain a sense of a light
    /// source. Row 0 is the bottom of the image, matching <see cref="Canvas2D"/> and Texture2D.
    /// Alpha is left alone - only the shading changes.
    /// </summary>
    static Color[] ShadeVertical(Color[] pixels, int size, float topLift, float bottomDrop)
    {
        var result = new Color[pixels.Length];

        for (int y = 0; y < size; y++)
        {
            float height = size <= 1 ? 1f : y / (float)(size - 1);
            float factor = Mathf.Lerp(1f - bottomDrop, 1f + topLift, height);

            for (int x = 0; x < size; x++)
            {
                int i = y * size + x;
                Color c = pixels[i];
                result[i] = new Color(
                    Mathf.Clamp01(c.r * factor),
                    Mathf.Clamp01(c.g * factor),
                    Mathf.Clamp01(c.b * factor),
                    c.a);
            }
        }

        return result;
    }

    // ================================================================ characters

    static Sprite[] PaintCharacters()
    {
        var result = new Sprite[ClassLibrary.Count * ClassLibrary.PoseCount];
        string[] classNames = { "knight", "archer", "mage", "rogue", "warlock" };
        string[] poseNames = { "idle", "attack", "guard", "cast", "parry" };

        for (int cls = 0; cls < ClassLibrary.Count; cls++)
        {
            for (int p = 0; p < ClassLibrary.PoseCount; p++)
            {
                var pose = (UnitPose)p;

                // Only the class that throws something gets a cast sprite. ClassDef.SpriteFor
                // falls back from Cast to Attack, so the other four need no fourth drawing - and
                // painting one anyway would put four duplicate PNGs under version control, each
                // with its own .meta, for a pose those classes can never strike.
                if (pose == UnitPose.Cast && (UnitClass)cls != UnitClass.Warlock) continue;

                // The same for the parry, which only a guard that turns a blow back can strike:
                // the Knight's. Everyone else falls back to their guard.
                if (pose == UnitPose.Parry && (UnitClass)cls != UnitClass.Knight) continue;

                var canvas = new Canvas2D(CharacterSize);
                float shadow;

                switch ((UnitClass)cls)
                {
                    case UnitClass.Knight: DrawKnight(canvas, pose); shadow = 0.38f; break;
                    case UnitClass.Archer: DrawArcher(canvas, pose); shadow = 0.36f; break;
                    case UnitClass.Mage: DrawMage(canvas, pose); shadow = 0.38f; break;
                    case UnitClass.Warlock: DrawWarlock(canvas, pose); shadow = 0.30f; break;
                    default: DrawRogue(canvas, pose); shadow = 0.34f; break;
                }

                result[ClassLibrary.SpriteIndex((UnitClass)cls, pose)] = Encode(
                    "unit_" + classNames[cls] + "_" + poseNames[p],
                    CharacterSize, FinishCharacter(canvas.Pixels, shadow), CharacterSize);
            }
        }
        return result;
    }

    /// <summary>
    /// Turns a raw figure into a finished unit sprite: shrink to make room for the contour, shade,
    /// outline, then slide the ground shadow in underneath.
    ///
    /// The shadow is composited last, and deliberately not outlined - a contoured ellipse under every
    /// unit stops reading as a shadow and starts reading as a second object lying on the tile.
    /// </summary>
    static Color[] FinishCharacter(Color[] figure, float shadowRadius)
    {
        Color[] body = Inset(figure, CharacterSize, FigureInset);
        body = ShadeVertical(body, CharacterSize, 0.10f, 0.14f);
        body = Outline(body, CharacterSize, Contour, ContourWidth);

        var ground = new Canvas2D(CharacterSize);
        ground.Ellipse(0f, -0.86f, shadowRadius, shadowRadius * 0.24f, Shade);

        return Over(body, ground.Pixels);
    }

    /// <summary>
    /// One blade, shared by the Knight's sword and the Rogue's knife: a capsule for the flat of it,
    /// and a triangle for the last of its length so the tip comes to a point. A capsule alone ends
    /// in a half-circle, which at 48 pixels to the unit reads as a rod with a rounded end rather
    /// than as something that stabs - the Rogue's knife was exactly that until this was pulled out
    /// of <see cref="Sword"/>, where the same capsule-and-triangle was written inline.
    ///
    /// The taper is a few pixels and the point stays exactly where the caller put it, so a blade
    /// keeps the length of its silhouette and only the end of it narrows.
    ///
    /// The capsule stops short by the taper and its round cap becomes the base the triangle springs
    /// from, which is why that base is a diameter wide: any narrower leaves a shoulder where the two
    /// meet, and a shoulder is precisely what this is meant to remove.
    /// </summary>
    static void Blade(Canvas2D c, float x0, float y0, float x1, float y1,
        float radius, float taper, Color color)
    {
        var back = new Vector2(x0, y0);
        var tip = new Vector2(x1, y1);
        Vector2 along = tip - back;
        float length = along.magnitude;
        if (length <= 0.0001f) return;

        along /= length;
        var across = new Vector2(-along.y, along.x);
        Vector2 shoulder = tip - along * Mathf.Min(taper, length);

        c.Capsule(x0, y0, shoulder.x, shoulder.y, radius, color);
        c.Tri(shoulder + across * radius, shoulder - across * radius, tip, color);
    }

    /// <summary>
    /// Lays a sword out along an axis: pommel, dark grip, crossguard, then a blade that comes to a
    /// point. One routine because the three poses kept disagreeing about where the hilt ended - the
    /// idle sword was a single steel capsule with the guard crossing its middle, which read as a
    /// blade pointing both ways. The grip is leather rather than steel for the same reason: at 96px
    /// a same-coloured grip is just more blade.
    /// </summary>
    static void Sword(Canvas2D c, float handX, float handY, float degrees, float length,
        float width, float guardHalf, bool fist)
    {
        const float grip = 0.17f;

        float radians = degrees * Mathf.Deg2Rad;
        float dx = Mathf.Cos(radians), dy = Mathf.Sin(radians);
        float px = -dy, py = dx;

        // Distance measured along the blade from the hand, offset sideways for the crossguard.
        Vector2 At(float along, float across)
        {
            return new Vector2(handX + dx * along + px * across, handY + dy * along + py * across);
        }

        Vector2 pommel = At(-grip * 0.62f, 0f);
        Vector2 gripBase = At(-grip * 0.5f, 0f);
        Vector2 gripTop = At(grip * 0.5f, 0f);
        Vector2 guardA = At(grip * 0.55f, guardHalf);
        Vector2 guardB = At(grip * 0.55f, -guardHalf);
        Vector2 bladeBase = At(grip * 0.55f + 0.05f, 0f);
        Vector2 tip = At(grip * 0.55f + length, 0f);

        c.Ellipse(pommel.x, pommel.y, 0.045f, 0.045f, Gold);
        c.Capsule(gripBase.x, gripBase.y, gripTop.x, gripTop.y, 0.035f, LeatherDark);
        c.Capsule(guardA.x, guardA.y, guardB.x, guardB.y, 0.030f, Gold);
        Blade(c, bladeBase.x, bladeBase.y, tip.x, tip.y, width, 0.16f, Steel);

        // The fist last, over the grip, so the sword is held rather than merely adjacent to the arm.
        if (fist) c.Ellipse(handX, handY, 0.058f, 0.058f, SteelDark);
    }

    /// <summary>
    /// The Knight's shield: steel rim, blue field, gold cross. The cross is not scaled straight down
    /// from the guard pose's - a bar that thin stops reading at 96px - so it keeps a legible weight
    /// and gives up length instead.
    /// </summary>
    static void KnightShield(Canvas2D c, float cx, float cy)
    {
        c.Box(cx, cy, 0.15f, 0.27f, 0.07f, SteelDark);
        c.Box(cx, cy, 0.10f, 0.22f, 0.05f, KnightBlue);
        c.Box(cx, cy, 0.032f, 0.15f, 0.02f, Gold);
        c.Box(cx, cy + 0.063f, 0.080f, 0.032f, 0.02f, Gold);
    }

    static void DrawKnight(Canvas2D c, UnitPose pose)
    {
        if (pose == UnitPose.Attack)
        {
            DrawKnightAttack(c);
            return;
        }

        if (pose == UnitPose.Guard)
        {
            DrawKnightGuard(c);
            return;
        }

        if (pose == UnitPose.Parry)
        {
            DrawKnightParry(c);
            return;
        }

        c.Capsule(-0.14f, -0.76f, -0.12f, -0.34f, 0.085f, SteelDark);
        c.Capsule(0.14f, -0.76f, 0.12f, -0.34f, 0.085f, SteelDark);

        c.Box(0f, -0.08f, 0.25f, 0.29f, 0.09f, Steel);
        c.Box(0f, -0.12f, 0.11f, 0.25f, 0.03f, KnightBlue);
        c.Ellipse(-0.27f, 0.13f, 0.13f, 0.10f, Steel);
        c.Ellipse(0.27f, 0.13f, 0.13f, 0.10f, Steel);

        c.Ellipse(0f, 0.38f, 0.19f, 0.20f, Steel);
        c.Box(0f, 0.36f, 0.17f, 0.045f, 0.02f, new Color(0.13f, 0.14f, 0.18f));
        c.Box(0f, 0.61f, 0.035f, 0.11f, 0.02f, Crimson);

        KnightShield(c, -0.40f, -0.05f);

        c.Capsule(0.30f, 0.09f, 0.42f, -0.02f, 0.05f, Steel);
        Sword(c, 0.42f, -0.02f, 90f, 0.62f, 0.045f, 0.125f, true);
    }

    /// <summary>
    /// The guard pose. Both hands are on the shield, so the sword hangs point-down behind it and
    /// only the crossguard and blade show below the rim - which means the feet have to make room:
    /// the stance is wider than the idle's, and the gap between the boots is what the blade is
    /// read against. Squeezed between idle-width legs it read as a third leg instead.
    /// </summary>
    static void DrawKnightGuard(Canvas2D c)
    {
        const float drop = -0.07f;

        c.Capsule(-0.18f, -0.41f + drop, -0.20f, -0.76f, 0.085f, SteelDark);
        c.Capsule(0.18f, -0.41f + drop, 0.20f, -0.76f, 0.085f, SteelDark);

        c.Box(0f, -0.08f + drop, 0.25f, 0.29f, 0.09f, Steel);
        c.Box(0f, -0.12f + drop, 0.11f, 0.25f, 0.03f, KnightBlue);
        c.Ellipse(-0.27f, 0.13f + drop, 0.13f, 0.10f, Steel);
        c.Ellipse(0.27f, 0.13f + drop, 0.13f, 0.10f, Steel);

        c.Ellipse(0f, 0.38f + drop, 0.19f, 0.20f, Steel);
        c.Box(0f, 0.36f + drop, 0.17f, 0.045f, 0.02f, new Color(0.13f, 0.14f, 0.18f));
        c.Box(0f, 0.61f + drop, 0.035f, 0.11f, 0.02f, Crimson);

        // Before the shield, and hung high enough that the crossguard clears its rim: the whole
        // hilt is behind the shield, and only blade and point show below.
        Sword(c, 0f, -0.30f, -90f, 0.43f, 0.050f, 0.130f, false);

        c.Box(0f, -0.04f + drop, 0.30f, 0.33f, 0.09f, SteelDark);
        c.Box(0f, -0.04f + drop, 0.24f, 0.27f, 0.07f, KnightBlue);
        c.Box(0f, -0.04f + drop, 0.045f, 0.23f, 0.02f, Gold);
        c.Box(0f, 0.04f + drop, 0.20f, 0.045f, 0.02f, Gold);
    }

    /// <summary>
    /// The parry: Riposte, on the beat the blow it answers lands. The shield is punched out in
    /// front at the reach of the arm with the weight coming in behind it, and the sword is drawn
    /// back over the rear shoulder for the answer.
    ///
    /// The guard pose is front-on and square because it is a man standing behind a wall. This
    /// one has a direction, so it is built on the attack's stride and faces right like it, for
    /// BattleView to mirror at whoever struck. The shield is larger than the one he carries at
    /// his side and drawn last, over the arm that holds it: it is the one thing in the picture
    /// that has to be read, in the third of a second the pose is up for. And the sword goes
    /// behind the torso rather than out in front, because out in front is the attack pose -
    /// the two have to be told apart at a glance, and which hand is forward is how.
    /// </summary>
    static void DrawKnightParry(Canvas2D c)
    {
        const float lean = 0.06f;
        const float drop = -0.05f;

        // The attack's legs, a little wider: braced to take a blow rather than striding into one.
        c.Capsule(-0.10f, -0.32f + drop, -0.25f, -0.76f, 0.10f, SteelDark);
        c.Capsule(0.12f, -0.32f + drop, 0.27f, -0.54f, 0.10f, SteelDark);
        c.Capsule(0.27f, -0.54f, 0.28f, -0.76f, 0.095f, SteelDark);

        // Sword arm first, so the torso lands over the shoulder it hangs from.
        c.Capsule(lean - 0.26f, 0.12f + drop, lean - 0.43f, 0.25f + drop, 0.05f, Steel);
        Sword(c, lean - 0.43f, 0.25f + drop, 116f, 0.54f, 0.045f, 0.115f, true);

        c.Box(lean, -0.08f + drop, 0.25f, 0.27f, 0.09f, Steel);
        c.Box(lean, -0.12f + drop, 0.11f, 0.23f, 0.03f, KnightBlue);
        c.Ellipse(lean - 0.26f, 0.12f + drop, 0.13f, 0.10f, Steel);
        c.Ellipse(lean + 0.26f, 0.12f + drop, 0.13f, 0.10f, Steel);

        float headX = lean + 0.05f;
        c.Ellipse(headX, 0.38f + drop, 0.19f, 0.20f, Steel);
        c.Box(headX, 0.36f + drop, 0.17f, 0.045f, 0.02f, new Color(0.13f, 0.14f, 0.18f));
        c.Capsule(headX, 0.52f + drop, headX - 0.10f, 0.70f + drop, 0.035f, Crimson);

        const float shieldX = 0.60f;
        float shieldY = 0.02f + drop;

        c.Capsule(lean + 0.28f, 0.10f + drop, shieldX - 0.06f, shieldY + 0.04f, 0.05f, Steel);

        c.Box(shieldX, shieldY, 0.20f, 0.32f, 0.08f, SteelDark);
        c.Box(shieldX, shieldY, 0.145f, 0.265f, 0.06f, KnightBlue);
        c.Box(shieldX, shieldY, 0.036f, 0.20f, 0.02f, Gold);
        c.Box(shieldX, shieldY + 0.075f, 0.115f, 0.036f, 0.02f, Gold);
    }

    /// <summary>
    /// The attack pose, which is a whole body rather than the idle with the sword moved. BattleView
    /// mirrors the sprite to face left or right but never rotates it, so a blow struck up or down
    /// the board still cannot point at anything and has to read as a swing on its own terms: a
    /// stride, the weight forward, the plume trailing behind the helm, and the blade swept out into
    /// empty canvas where nothing else in the figure competes with it. Everything here faces right,
    /// which is the direction the mirror is measured from.
    /// </summary>
    static void DrawKnightAttack(Canvas2D c)
    {
        const float lean = 0.10f;
        const float drop = -0.03f;

        // Rear leg braced under the hip, front leg bent at the knee onto a planted foot. Two thin
        // capsules thrown out at opposite angles read as flailing under a torso this wide - the
        // weight has to land somewhere, and the bend is where it lands.
        c.Capsule(-0.08f, -0.32f + drop, -0.19f, -0.75f, 0.10f, SteelDark);
        c.Capsule(0.13f, -0.32f + drop, 0.29f, -0.53f, 0.10f, SteelDark);
        c.Capsule(0.29f, -0.53f, 0.30f, -0.76f, 0.095f, SteelDark);

        c.Box(lean, -0.08f + drop, 0.25f, 0.27f, 0.09f, Steel);
        c.Box(lean, -0.12f + drop, 0.11f, 0.23f, 0.03f, KnightBlue);
        c.Ellipse(lean - 0.26f, 0.12f + drop, 0.13f, 0.10f, Steel);
        c.Ellipse(lean + 0.26f, 0.12f + drop, 0.13f, 0.10f, Steel);

        float headX = lean + 0.05f;
        c.Ellipse(headX, 0.38f + drop, 0.19f, 0.20f, Steel);
        c.Box(headX, 0.36f + drop, 0.17f, 0.045f, 0.02f, new Color(0.13f, 0.14f, 0.18f));
        c.Capsule(headX, 0.52f + drop, headX - 0.10f, 0.70f + drop, 0.035f, Crimson);

        KnightShield(c, lean - 0.44f, -0.02f + drop);

        c.Capsule(lean + 0.28f, 0.12f + drop, 0.46f, 0.06f + drop, 0.05f, Steel);
        Sword(c, 0.46f, 0.06f + drop, 56f, 0.68f, 0.045f, 0.115f, true);
    }

    static void DrawArcher(Canvas2D c, UnitPose pose)
    {
        float lean = pose == UnitPose.Attack ? 0.05f : 0f;
        float drop = pose == UnitPose.Guard ? -0.09f : 0f;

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
            // Bow arm first, so the riser and the hand closed on it land over the wrist rather
            // than under it. Bare rather than sleeved: an arm in the tunic's own green against the
            // tunic only widens the torso, and the contour traces the silhouette, so it draws no
            // line between them either.
            //
            // It runs low and comes up to the grip, leaving a gap of open canvas under the shaft.
            // Arm and arrow along one line is anatomically right and unreadable - the shaft is a
            // couple of pixels and the arm is twice that, so the arrow became a stripe painted
            // down the arm. The gap is what makes two things of it.
            c.Capsule(lean + 0.24f, -0.12f + drop, lean + 0.62f, -0.02f + drop, 0.038f, Skin);

            Bow(c, lean + 0.30f, 0.02f + drop, 0.40f, -72f, 72f,
                new Vector2(lean + 0.16f, 0.07f + drop));

            c.Ellipse(lean + 0.71f, 0.01f + drop, 0.058f, 0.058f, Skin);

            // Nocked, so the shaft leaves from the string rather than from somewhere in the
            // archer's chest, and resting over the bow hand, which is where an arrow sits. The
            // drawing hand closes on the tail of it.
            c.Capsule(lean + 0.16f, 0.07f + drop, lean + 0.82f, 0.07f + drop, 0.024f, Wood);
            c.Tri(new Vector2(lean + 0.78f, 0f + drop), new Vector2(lean + 0.78f, 0.14f + drop),
                new Vector2(lean + 0.93f, 0.07f + drop), Steel);
            c.Ellipse(lean + 0.15f, 0.07f + drop, 0.05f, 0.05f, Skin);
            return;
        }

        if (pose == UnitPose.Guard)
        {
            Bow(c, lean - 0.14f, 0.00f + drop, 0.36f, 108f, 252f, null);
            return;
        }

        Bow(c, lean - 0.32f, 0.02f, 0.38f, 108f, 252f, null);
    }

    /// <summary>
    /// A bow: the limbs as an arc, and the string strung between the two tips.
    ///
    /// The string's ends come out of <see cref="ArcEnd"/> rather than being typed alongside the
    /// arc, because that is how they came apart - all three poses had the string a fifth of the
    /// sprite inboard of the wood, hanging down the archer's chest and touching nothing.
    ///
    /// <paramref name="nock"/> is where the string is being held back to. Given one, the string is
    /// two straight runs to that point instead of one down the tips: full draw is the one moment a
    /// bowstring is not a straight line, and it is the moment the attack pose is drawn at.
    /// </summary>
    static void Bow(Canvas2D c, float cx, float cy, float radius, float fromDegrees, float toDegrees,
        Vector2? nock)
    {
        Vector2 a = ArcEnd(cx, cy, radius, fromDegrees);
        Vector2 b = ArcEnd(cx, cy, radius, toDegrees);

        Arc(c, cx, cy, radius, fromDegrees, toDegrees, 0.034f, Wood, 7);

        if (nock == null)
        {
            c.Capsule(a.x, a.y, b.x, b.y, 0.013f, Parchment);
            return;
        }

        c.Capsule(a.x, a.y, nock.Value.x, nock.Value.y, 0.013f, Parchment);
        c.Capsule(b.x, b.y, nock.Value.x, nock.Value.y, 0.013f, Parchment);
    }

    static void DrawMage(Canvas2D c, UnitPose pose)
    {
        float lean = pose == UnitPose.Attack ? 0.05f : 0f;
        float drop = pose == UnitPose.Guard ? -0.05f : 0f;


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
            Blade(c, lean + 0.14f, 0.02f + drop, lean + 0.72f, 0.10f + drop, 0.034f, 0.15f, Steel);
            c.Capsule(lean + 0.08f, 0.00f + drop, lean + 0.20f, 0.04f + drop, 0.05f, Leather);
            return;
        }

        if (pose == UnitPose.Guard)
        {
            c.Tri(new Vector2(lean - 0.34f, -0.70f + drop), new Vector2(lean + 0.34f, -0.70f + drop),
                new Vector2(lean, 0.28f + drop), new Color(0.25f, 0.25f, 0.33f));
            return;
        }

        Blade(c, lean + 0.30f, -0.30f, lean + 0.32f, 0.10f, 0.032f, 0.08f, Steel);
        c.Capsule(lean + 0.30f, -0.34f, lean + 0.30f, -0.22f, 0.045f, Leather);
    }

    /// <summary>
    /// The Warlock. Four poses rather than three: what he throws leaves his hand, and the swing
    /// that suits Pact Weapon says nothing about Eldritch Blast.
    /// </summary>
    static void DrawWarlock(Canvas2D c, UnitPose pose)
    {
        switch (pose)
        {
            case UnitPose.Attack: DrawWarlockSlash(c); return;
            case UnitPose.Guard: DrawWarlockParry(c); return;
            case UnitPose.Cast: DrawWarlockBlast(c); return;
            default: DrawWarlockIdle(c); return;
        }
    }

    /// <summary>
    /// Stood square, rapier down at his side on a straight arm carried thirty degrees out from
    /// vertical. The point-down blade is most of what tells this class apart at a glance: the
    /// Knight carries his sword up across the body and the Rogue's knife is short, so a long line
    /// dropped past the hem is a silhouette nobody else has.
    /// </summary>
    static void DrawWarlockIdle(Canvas2D c)
    {
        WarlockLegs(c, 0f, 0f);
        WarlockCoatSkirt(c, 0f, 0f, true, 0f);
        WarlockTorso(c, 0f, 0f);
        WarlockHead(c, 0f, 0.38f);

        // Carried well clear of the body. At the shoulder's own width the whole arm lay inside the
        // coat's silhouette, and since sleeve and coat are both dark and the contour only traces
        // the outside, there was no edge anywhere along it - two invisible arms and a sword that
        // hung off nothing.
        WarlockArm(c, -0.175f, 0.11f, -30f, 0.42f);
        c.Ellipse(-0.385f, -0.254f, 0.040f, 0.040f, WarlockSkin);

        // The blade leaves the hand twelve degrees steeper than the arm arrives at it. Run dead in
        // line with the arm it splays out like a compass leg; hung plumb it is a single vertical
        // stick. The small wrist break is the whole rest position.
        WarlockArm(c, 0.175f, 0.11f, 30f, 0.42f);
        Rapier(c, 0.385f, -0.254f, -72f, 0.52f);
        c.Ellipse(0.385f, -0.254f, 0.040f, 0.040f, WarlockSkin);
    }

    /// <summary>
    /// Pact Weapon: the cut, caught on the upswing - hand low and forward, the point already
    /// climbing. Rising rather than falling because the frame BattleView holds longest should be
    /// the one with the blow still ahead of it, and because a downswing finishes across his own
    /// legs and hem where the steel has nothing clean to travel through.
    /// </summary>
    static void DrawWarlockSlash(Canvas2D c)
    {
        const float lean = 0.06f;
        const float drop = -0.02f;

        // Wide enough that both feet clear the hem, and booted, or the stride is one dark mass
        // with the skirt: legs and coat are both near-black and the contour traces only the
        // outside, so a shin below the hem simply joins it.
        c.Capsule(-0.02f, -0.30f + drop, -0.38f, -0.72f, 0.058f, WarlockCoatDark);
        c.Capsule(0.12f, -0.30f + drop, 0.30f, -0.50f, 0.060f, WarlockCoatDark);
        c.Capsule(0.30f, -0.50f, 0.44f, -0.72f, 0.056f, WarlockCoatDark);
        c.Box(-0.40f, -0.72f, 0.066f, 0.042f, 0.02f, Leather);
        c.Box(0.46f, -0.72f, 0.066f, 0.042f, 0.02f, Leather);

        // The idle's coat with its hem lifted a hand's width, not a silhouette of its own. Two
        // bespoke attack coats were tried and both read as the outfit having gone wrong rather
        // than as the man having moved; the lift is what a coat does when its wearer does.
        WarlockCoatSkirt(c, lean, drop, true, 0.10f);
        WarlockTorso(c, lean, drop);
        WarlockHead(c, lean + 0.05f, 0.38f + drop);

        c.Capsule(lean - 0.10f, 0.10f + drop, -0.30f, -0.06f + drop, 0.038f, WarlockCoatDark);
        c.Ellipse(-0.33f, -0.09f + drop, 0.038f, 0.038f, WarlockSkin);

        // The cutting arm runs its full length out from the shoulder. Held in close the hilt sat
        // against the horns and the blade appeared to sprout from the side of his head.
        c.Capsule(lean + 0.13f, 0.08f + drop, lean + 0.34f, -0.06f + drop, 0.040f, WarlockCoatDark);
        c.Ellipse(lean + 0.31f, -0.045f + drop, 0.034f, 0.040f, Gold);
        Rapier(c, lean + 0.38f, -0.07f + drop, 62f, 0.66f);
        c.Ellipse(lean + 0.36f, -0.065f + drop, 0.038f, 0.038f, WarlockSkin);
    }

    /// <summary>
    /// The guard. The coat pulls shut into one closed trapezoid and the blade comes up en garde -
    /// a parry reads as the figure getting narrower and taller, where the Knight's guard reads as
    /// him getting wider behind a shield.
    /// </summary>
    static void DrawWarlockParry(Canvas2D c)
    {
        const float drop = -0.14f;

        WarlockLegs(c, 0f, drop);
        WarlockCoatSkirt(c, 0f, drop, false, 0f);
        WarlockTorso(c, 0f, drop);
        WarlockHead(c, 0f, 0.36f + drop);

        // Point up and forward, off hand tucked in behind it. A vertical blade beside a standing
        // figure is the idle pose again - the diagonal is the whole tell.
        c.Capsule(0.15f, 0.08f + drop, 0.24f, 0.00f + drop, 0.040f, WarlockCoatDark);
        c.Ellipse(0.225f, 0.025f + drop, 0.036f, 0.030f, Gold);
        Rapier(c, 0.26f, 0.02f + drop, 52f, 0.72f);
        c.Ellipse(0.25f, 0.01f + drop, 0.040f, 0.040f, WarlockSkin);

        c.Capsule(-0.15f, 0.08f + drop, -0.085f, -0.08f + drop, 0.040f, WarlockCoatDark);
        c.Ellipse(-0.075f, -0.11f + drop, 0.038f, 0.038f, WarlockSkin);
    }

    /// <summary>
    /// Eldritch Blast: the rapier drops back and down out of the way and the off hand comes up and
    /// forward, because the one thing this pose has to say is which hand the power leaves from. A
    /// figure holding a sword and throwing something is otherwise just a figure holding a sword.
    /// </summary>
    static void DrawWarlockBlast(Canvas2D c)
    {
        const float lean = 0.02f;
        const float drop = -0.02f;

        c.Capsule(-0.06f, -0.28f + drop, -0.24f, -0.76f, 0.058f, WarlockCoatDark);
        c.Capsule(0.10f, -0.28f + drop, 0.24f, -0.76f, 0.058f, WarlockCoatDark);

        WarlockCoatSkirt(c, lean, drop, true, 0f);
        WarlockTorso(c, lean, drop);
        WarlockHead(c, lean + 0.04f, 0.38f + drop);

        c.Capsule(lean - 0.15f, 0.10f + drop, -0.30f, -0.16f + drop, 0.038f, WarlockCoatDark);
        Rapier(c, -0.33f, -0.20f + drop, -104f, 0.52f);
        c.Ellipse(-0.32f, -0.19f + drop, 0.038f, 0.038f, WarlockSkin);

        c.Capsule(lean - 0.02f, 0.08f + drop, lean + 0.34f, 0.06f + drop, 0.040f, WarlockCoatDark);
        c.Ellipse(lean + 0.30f, 0.065f + drop, 0.034f, 0.042f, Gold);
        c.Ellipse(lean + 0.38f, 0.055f + drop, 0.040f, 0.040f, WarlockSkin);

        EldritchBurst(c, lean + 0.50f, 0.055f + drop);
    }

    static void WarlockLegs(Canvas2D c, float lean, float drop)
    {
        c.Capsule(lean - 0.095f, -0.76f, lean - 0.082f, -0.28f + drop, 0.058f, WarlockCoatDark);
        c.Capsule(lean + 0.095f, -0.76f, lean + 0.082f, -0.28f + drop, 0.058f, WarlockCoatDark);
        c.Box(lean - 0.104f, -0.75f, 0.068f, 0.043f, 0.02f, Leather);
        c.Box(lean + 0.104f, -0.75f, 0.068f, 0.043f, 0.02f, Leather);
    }

    /// <summary>
    /// A straight arm from the shoulder, at <paramref name="degrees"/> out from hanging vertically -
    /// so 0 is straight down and positive swings it away from the body on the right. Stated that
    /// way because that is the way the pose was specified, and converting it at each call site is
    /// how two arms end up disagreeing by a few degrees nobody can find later. The gold cuff is not
    /// decoration: sleeve and coat are near enough the same dark that the arm has no edge where it
    /// crosses the body, and the cuff is what settles where the sleeve ends.
    /// </summary>
    static void WarlockArm(Canvas2D c, float shoulderX, float shoulderY, float degrees, float length)
    {
        float a = Mathf.Deg2Rad * (degrees - 90f);
        float hx = shoulderX + Mathf.Cos(a) * length;
        float hy = shoulderY + Mathf.Sin(a) * length;

        c.Capsule(shoulderX, shoulderY, hx, hy, 0.040f, WarlockCoatDark);
        c.Ellipse(shoulderX + (hx - shoulderX) * 0.88f, shoulderY + (hy - shoulderY) * 0.88f,
            0.036f, 0.036f, Gold);
    }

    /// <summary>
    /// The skirt of the coat. Split, it opens on the crimson it is lined with, which is where most
    /// of the red in this figure lives - the sash alone is one stripe, and a coat this dark is all
    /// silhouette without something inside it. A silhouette has no front.
    /// </summary>
    static void WarlockCoatSkirt(Canvas2D c, float lean, float drop, bool split, float hemLift)
    {
        float hem = -0.62f + hemLift;
        float notch = -0.60f + hemLift;

        if (!split)
        {
            c.Polygon(new[]
            {
                new Vector2(lean - 0.192f, 0.20f + drop),
                new Vector2(lean + 0.192f, 0.20f + drop),
                new Vector2(lean + 0.295f, hem - 0.02f),
                new Vector2(lean - 0.295f, hem - 0.02f)
            }, WarlockCoat);
            c.Capsule(lean, 0.18f + drop, lean, hem, 0.016f, Gold);
            return;
        }

        c.Box(lean, -0.34f + drop + hemLift, 0.122f, 0.25f, 0.04f, WarlockLining);

        c.Polygon(new[]
        {
            new Vector2(lean - 0.185f, 0.20f + drop),
            new Vector2(lean + 0.185f, 0.20f + drop),
            new Vector2(lean + 0.285f, hem),
            new Vector2(lean + 0.147f, notch),
            new Vector2(lean, -0.18f + drop),
            new Vector2(lean - 0.147f, notch),
            new Vector2(lean - 0.285f, hem)
        }, WarlockCoat);

        c.Capsule(lean + 0.147f, notch, lean, -0.18f + drop, 0.015f, Gold);
        c.Capsule(lean - 0.147f, notch, lean, -0.18f + drop, 0.015f, Gold);
    }

    static void WarlockTorso(Canvas2D c, float lean, float drop)
    {
        c.Box(lean, 0.02f + drop, 0.160f, 0.23f, 0.07f, WarlockCoat);
        c.Ellipse(lean - 0.160f, 0.13f + drop, 0.074f, 0.066f, WarlockCoat);
        c.Ellipse(lean + 0.160f, 0.13f + drop, 0.074f, 0.066f, WarlockCoat);

        c.Capsule(lean - 0.128f, 0.20f + drop, lean + 0.10f, -0.09f + drop, 0.044f, WarlockSash);
        c.Box(lean, -0.14f + drop, 0.184f, 0.041f, 0.02f, WarlockSash);
        c.Ellipse(lean, -0.14f + drop, 0.031f, 0.041f, Gold);

        c.Box(lean, 0.22f + drop, 0.090f, 0.068f, 0.03f, WarlockCoatDark);
    }

    static void WarlockHead(Canvas2D c, float x, float y)
    {
        c.Ellipse(x, y, 0.150f, 0.175f, WarlockSkin);
        c.Ellipse(x, y + 0.082f, 0.147f, 0.104f, WarlockHair);

        // Two dots is all a face gets at this size - the Rogue's whole expression is one gold
        // glint - but they are what turns the head from a brown ellipse under horns into something
        // facing you, and they are the only warm colour above the sash.
        c.Ellipse(x - 0.055f, y - 0.005f, 0.025f, 0.025f, Ember);
        c.Ellipse(x + 0.055f, y - 0.005f, 0.025f, 0.025f, Ember);

        RamHorn(c, x + 0.25f, y + 0.06f, 0.150f, 140f, -70f);
        RamHorn(c, x - 0.25f, y + 0.06f, 0.150f, 40f, 250f);
    }

    /// <summary>
    /// One ram horn, as an arc of capsules whose radius and thickness both fall off along the
    /// sweep. A constant arc gives a rod bent into a hoop; the horn only reads as horn once the
    /// curl tightens and tapers together.
    ///
    /// Just over half a turn, not the full coil a real ram carries. Coiled right round, the two of
    /// them closed over the head and the figure read as a curly wig with a face in it - at 96px the
    /// horns are this class's whole signature, and they have to sit beside the skull, not around it.
    /// </summary>
    static void RamHorn(Canvas2D c, float cx, float cy, float radius, float fromDegrees, float toDegrees)
    {
        const int segments = 16;
        float px = 0f, py = 0f, pt = 0f;

        for (int i = 0; i <= segments; i++)
        {
            float t = i / (float)segments;
            float a = Mathf.Deg2Rad * Mathf.Lerp(fromDegrees, toDegrees, t);
            float r = radius * Mathf.Lerp(1f, 0.60f, t);
            float x = cx + Mathf.Cos(a) * r;
            float y = cy + Mathf.Sin(a) * r;
            float thick = Mathf.Lerp(0.062f, 0.020f, t);

            if (i > 0) c.Capsule(px, py, x, y, (pt + thick) * 0.5f, WarlockHorn);
            px = x;
            py = y;
            pt = thick;
        }
    }

    /// <summary>
    /// A rapier: pommel, grip, a swept cup, then a blade far thinner and longer than the Knight's.
    /// Laid along an axis from the hand outward, so the four poses cannot disagree about where the
    /// hilt ends - the same reason <see cref="Sword"/> exists.
    ///
    /// The cup is the one piece of a rapier a 96px silhouette can carry, and it is what stops the
    /// weapon reading as the Rogue's knife with a longer blade.
    /// </summary>
    static void Rapier(Canvas2D c, float handX, float handY, float degrees, float length)
    {
        float a = Mathf.Deg2Rad * degrees;
        var along = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
        var across = new Vector2(-along.y, along.x);

        var hand = new Vector2(handX, handY);
        Vector2 pommel = hand - along * 0.13f;
        Vector2 cup = hand + along * 0.055f;
        Vector2 back = hand + along * 0.10f;
        Vector2 tip = hand + along * length;

        c.Ellipse(pommel.x, pommel.y, 0.036f, 0.036f, Gold);
        c.Capsule(pommel.x, pommel.y, hand.x, hand.y, 0.028f, Leather);

        c.Ellipse(cup.x, cup.y, 0.058f, 0.058f, Steel);
        c.Ellipse(cup.x - along.x * 0.016f, cup.y - along.y * 0.016f, 0.034f, 0.034f, WarlockCoatDark);
        c.Capsule(cup.x + across.x * 0.078f, cup.y + across.y * 0.078f,
                  cup.x - across.x * 0.078f, cup.y - across.y * 0.078f, 0.015f, Steel);

        Vector2 shoulder = tip - along * 0.16f;
        c.Capsule(back.x, back.y, shoulder.x, shoulder.y, 0.021f, Steel);
        c.Tri(shoulder + across * 0.021f, shoulder - across * 0.021f, tip, Steel);
    }

    /// <summary>
    /// What leaves the hand: a black-green halo, a deep green body, one hot core, and three lances
    /// thrown forward off it. Painted dark outward-in so the rim is the darkest part - the figure's
    /// contour then lands on an edge that is already near black, which keeps the thing reading as a
    /// hole in the air rather than as a lamp.
    /// </summary>
    static void EldritchBurst(Canvas2D c, float x, float y)
    {
        c.Ellipse(x, y, 0.135f, 0.125f, VoidDark);

        Lance(c, x, y, 20f, 0.30f, 0.055f);
        Lance(c, x, y, 0f, 0.42f, 0.065f);
        Lance(c, x, y, -22f, 0.26f, 0.050f);

        c.Ellipse(x, y, 0.085f, 0.080f, VoidGreen);
        c.Ellipse(x, y, 0.038f, 0.036f, VoidCore);
    }

    /// <summary>One lance of the burst: a dark tapered spear with a brighter streak inside it.</summary>
    static void Lance(Canvas2D c, float x, float y, float degrees, float length, float width)
    {
        float a = Mathf.Deg2Rad * degrees;
        var along = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
        var across = new Vector2(-along.y, along.x);
        var root = new Vector2(x, y);
        Vector2 tip = root + along * length;

        for (int pass = 0; pass < 3; pass++)
        {
            float w = width * (pass == 0 ? 1f : pass == 1 ? 0.62f : 0.26f);
            Color ink = pass == 0 ? VoidDark : pass == 1 ? VoidGreen : VoidCore;
            Vector2 end = pass == 0 ? tip : root + along * (length * (pass == 1 ? 0.88f : 0.70f));
            Vector2 shoulder = end - along * (length * 0.30f);

            c.Capsule(root.x, root.y, shoulder.x, shoulder.y, w, ink);
            c.Tri(shoulder + across * w, shoulder - across * w, end, ink);
        }
    }

    // ================================================================ effect sprites

    /// <summary>How many strokes of lightning are painted. Must match UiBuilder's own count.</summary>
    public const int LightningFrames = 3;

    /// <summary>Order: slash, arrow, burst, puff, ward, cleave, spark, then the lightning frames.</summary>
    static Sprite[] PaintEffects()
    {
        var slash = new Canvas2D(CharacterSize);
        Arc(slash, -0.30f, 0f, 0.72f, -52f, 52f, 0.10f, new Color(1f, 1f, 1f, 0.85f), 9);
        Arc(slash, -0.30f, 0f, 0.72f, -38f, 38f, 0.045f, Color.white, 9);

        var arrow = new Canvas2D(CharacterSize);
        arrow.Capsule(-0.58f, 0f, 0.30f, 0f, 0.045f, Wood);
        arrow.Tri(new Vector2(0.24f, -0.17f), new Vector2(0.24f, 0.17f), new Vector2(0.72f, 0f), Steel);
        arrow.Tri(new Vector2(-0.62f, -0.20f), new Vector2(-0.62f, 0.20f), new Vector2(-0.30f, 0f), Parchment);

        // Lightning, drawn top to bottom so BattleView can stand it on the tile it hits and
        // stretch it as tall as that tile is far below the sky. White with a soft flank rather than
        // a coloured core, for the same reason the mote is: the colour belongs to whatever called
        // it down, and is put on at draw time.
        //
        // Three strokes, not one. BattleView flashes them in turn, so the channel changes shape
        // between flashes the way lightning does - one frame brightening and dimming reads as a
        // light being switched rather than as a strike. Every path ends near x = 0 so the point of
        // contact does not wander off the tile from one frame to the next.
        //
        // The zigzags are drawn far wider than they look here, because they are not shown at this
        // aspect: BattleView stands them up about three times taller than they are wide, which
        // flattens every kink towards vertical. Authored at the shape they are displayed at, the
        // same argument as the 9-sliced frames being drawn at the size they are shown.
        Vector2[][] strokes =
        {
            new[]
            {
                new Vector2(0.30f, 0.96f), new Vector2(-0.42f, 0.46f), new Vector2(0.44f, 0.14f),
                new Vector2(-0.30f, -0.30f), new Vector2(0.34f, -0.58f), new Vector2(-0.06f, -0.96f),
            },
            new[]
            {
                new Vector2(-0.22f, 0.96f), new Vector2(0.46f, 0.52f), new Vector2(-0.38f, 0.10f),
                new Vector2(0.34f, -0.26f), new Vector2(-0.28f, -0.60f), new Vector2(0.08f, -0.96f),
            },
            new[]
            {
                new Vector2(0.10f, 0.96f), new Vector2(-0.50f, 0.54f), new Vector2(0.32f, 0.06f),
                new Vector2(-0.22f, -0.34f), new Vector2(0.40f, -0.62f), new Vector2(-0.02f, -0.96f),
            },
        };

        // Where each frame branches, and where the branch goes. A single stroke reads as a line
        // someone drew; the fork is what says lightning.
        Vector2[][] forks =
        {
            new[] { new Vector2(0.44f, 0.14f), new Vector2(0.86f, -0.16f), new Vector2(0.66f, -0.46f) },
            new[] { new Vector2(-0.38f, 0.10f), new Vector2(-0.84f, -0.20f), new Vector2(-0.62f, -0.52f) },
            new[] { new Vector2(0.32f, 0.06f), new Vector2(0.78f, -0.24f), new Vector2(0.58f, -0.54f) },
        };

        var lightning = new Canvas2D[LightningFrames];
        var fork = new Color(1f, 1f, 1f, 0.72f);

        for (int f = 0; f < LightningFrames; f++)
        {
            lightning[f] = new Canvas2D(CharacterSize);
            Vector2[] stroke = strokes[f];

            // Two passes down one path - a wide soft flank, then a hard core inside it - narrowing
            // as it goes, so the stroke reads as arriving somewhere rather than as a bent stick.
            for (int pass = 0; pass < 2; pass++)
            {
                float width = pass == 0 ? 0.075f : 0.034f;
                Color ink = pass == 0 ? new Color(1f, 1f, 1f, 0.40f) : Color.white;

                for (int i = 1; i < stroke.Length; i++)
                {
                    float taper = Mathf.Lerp(1f, 0.45f, (i - 1) / (float)(stroke.Length - 2));
                    lightning[f].Capsule(stroke[i - 1].x, stroke[i - 1].y, stroke[i].x, stroke[i].y,
                        width * taper, ink);
                }
            }

            lightning[f].Capsule(forks[f][0].x, forks[f][0].y, forks[f][1].x, forks[f][1].y, 0.026f, fork);
            lightning[f].Capsule(forks[f][1].x, forks[f][1].y, forks[f][2].x, forks[f][2].y, 0.016f, fork);
        }

        var burst = new Canvas2D(CharacterSize);
        Arc(burst, 0f, 0f, 0.66f, 0f, 360f, 0.11f, new Color(1f, 1f, 1f, 0.95f), 26);
        Arc(burst, 0f, 0f, 0.42f, 0f, 360f, 0.05f, new Color(1f, 1f, 1f, 0.55f), 20);

        var puff = new Canvas2D(CharacterSize);
        puff.Ellipse(-0.26f, -0.10f, 0.34f, 0.30f, new Color(1f, 1f, 1f, 0.55f));
        puff.Ellipse(0.22f, 0.06f, 0.30f, 0.27f, new Color(1f, 1f, 1f, 0.55f));
        puff.Ellipse(0.02f, 0.30f, 0.26f, 0.23f, new Color(1f, 1f, 1f, 0.50f));
        puff.Ellipse(0.04f, -0.28f, 0.28f, 0.22f, new Color(1f, 1f, 1f, 0.45f));

        // The Knight's cleave. A blade arc drawn at the radius of the neighbouring tiles, so when
        // BattleView sweeps it through ninety degrees it wipes exactly the three tiles the attack
        // strikes. Tapered from the leading edge back, which is what makes it read as a swing
        // rather than as a ring segment: Arc's thickness is uniform, so the taper is four passes
        // of decreasing span.
        var cleave = new Canvas2D(CharacterSize);
        {
            // Beads along the arc rather than a stroke of even width: Arc draws one thickness the
            // whole way round, and a crescent of constant width read as a lozenge rather than as
            // anything moving. Thickness and opacity both climb towards the leading edge, which is
            // what turns it into a swipe with a trail behind it.
            //
            // The leading edge sits at 0 degrees so BattleView can point it straight at the target
            // and rotate plus or minus 45 to cover the three tiles the blow lands on.
            // Longer and fatter than it was. The blade is the widest thing the Knight does and it
            // was reading as a thin scratch; the extra span is trail rather than reach, so it
            // makes the swing look bigger without the effect claiming ground the rules do not
            // strike. The radius is what must not move - at 0.66 of the sprite, drawn three tiles
            // across, the leading edge sits exactly on the ring of tiles the blow lands on.
            const int beads = 40;
            for (int i = 0; i < beads; i++)
            {
                float k = i / (beads - 1f);
                float angle = Mathf.Deg2Rad * Mathf.Lerp(-98f, 0f, k);
                float width = Mathf.Lerp(0.012f, 0.112f, k * k);
                float alpha = Mathf.Lerp(0.05f, 0.95f, k * k);

                cleave.Ellipse(Mathf.Cos(angle) * 0.66f, Mathf.Sin(angle) * 0.66f,
                    width, width, new Color(1f, 1f, 1f, alpha));
            }
        }

        // The spark a Wayward Bolt is gathered as, before it is let go. Small, and the same
        // substance as the strokes that fall on the far end - the caster is winding up the thing
        // that lands, not throwing a separate one. It used to borrow the Mage's fire mote, which
        // made the wind-up an ember going up over a board where lightning then came down.
        //
        // Four arms, each kinked twice and thrown out from the core thick to thin. Five even legs
        // of one width was the first try and it read as a spider: what says electricity is the
        // taper and the sharpness of the turns, not the count.
        //
        // It is shown between a seventh and half a tile across and spun as it swells, so nothing
        // here can rely on detail surviving. The read at that size is a hard bright core with a
        // few spikes off it, and the zigzag is what those spikes are made of rather than something
        // to be counted.
        var spark = new Canvas2D(CharacterSize);
        {
            Vector2[][] arms =
            {
                new[] { new Vector2(0.06f, 0.10f), new Vector2(0.34f, 0.32f), new Vector2(0.18f, 0.50f), new Vector2(0.46f, 0.84f) },
                new[] { new Vector2(-0.10f, 0.04f), new Vector2(-0.38f, 0.24f), new Vector2(-0.22f, 0.40f), new Vector2(-0.54f, 0.58f) },
                new[] { new Vector2(-0.06f, -0.10f), new Vector2(-0.30f, -0.34f), new Vector2(-0.14f, -0.50f), new Vector2(-0.38f, -0.78f) },
                new[] { new Vector2(0.10f, -0.05f), new Vector2(0.42f, -0.20f), new Vector2(0.26f, -0.36f), new Vector2(0.62f, -0.50f) },
            };

            // A soft flank then a hard core, the same two passes the falling strokes are drawn
            // with, so the two halves of the skill are lit the same way.
            float[] taper = { 1f, 0.62f, 0.34f };

            for (int pass = 0; pass < 2; pass++)
            {
                float width = pass == 0 ? 0.085f : 0.042f;
                Color ink = pass == 0 ? new Color(1f, 1f, 1f, 0.30f) : Color.white;

                for (int a = 0; a < arms.Length; a++)
                    for (int i = 1; i < arms[a].Length; i++)
                        spark.Capsule(arms[a][i - 1].x, arms[a][i - 1].y, arms[a][i].x, arms[a][i].y,
                            width * taper[i - 1], ink);
            }

            spark.Ellipse(0f, 0f, 0.26f, 0.26f, new Color(1f, 1f, 1f, 0.28f));
            spark.Ellipse(0f, 0f, 0.15f, 0.15f, Color.white);
        }

        // Eldritch Blast's beam. Built the way the strokes above are and then pulled two ways:
        // thinner, and sharper. Same construction on purpose - those strokes are the house style
        // for arriving magic, and a second effect that argues with them reads as a different game
        // rather than as a different school of it.
        //
        // Painted in colour rather than neutral white. Every other effect here is white and tinted
        // by whoever throws it, and this one cannot be: a multiply gives you either a near-black
        // rim or a bright centre, never both, and this blast is defined by having both. The halo
        // is nearly five times the core's width and fully opaque, which is where the dark comes
        // from - a hot filament inside a black-green sheath.
        //
        // Sharper is seven points to the Mage's six with wider lateral throws, so the turns are
        // more acute and there are more of them. Thinner is the whole stroke, not just the core:
        // at 96px a core under half a pixel wide renders as partial coverage and then magnifies
        // back out to the width of its flank, so "thinner" has to be spent where it shows.
        Vector2[][] voidStrokes =
        {
            new[]
            {
                new Vector2(0.34f, 0.96f), new Vector2(-0.46f, 0.62f), new Vector2(0.40f, 0.30f),
                new Vector2(-0.38f, -0.04f), new Vector2(0.36f, -0.38f), new Vector2(-0.26f, -0.68f),
                new Vector2(0.04f, -0.96f),
            },
            new[]
            {
                new Vector2(-0.28f, 0.96f), new Vector2(0.52f, 0.58f), new Vector2(-0.42f, 0.24f),
                new Vector2(0.34f, -0.10f), new Vector2(-0.34f, -0.44f), new Vector2(0.22f, -0.70f),
                new Vector2(-0.06f, -0.96f),
            },
            new[]
            {
                new Vector2(0.12f, 0.96f), new Vector2(-0.54f, 0.60f), new Vector2(0.44f, 0.22f),
                new Vector2(-0.30f, -0.12f), new Vector2(0.40f, -0.42f), new Vector2(-0.20f, -0.72f),
                new Vector2(0.02f, -0.96f),
            },
        };

        // Each fork leaves from a kink the stroke already has, so the branch grows out of the bolt
        // instead of crossing it.
        Vector2[][] voidForks =
        {
            new[] { new Vector2(0.40f, 0.30f), new Vector2(0.88f, 0.02f), new Vector2(0.66f, -0.32f) },
            new[] { new Vector2(-0.42f, 0.24f), new Vector2(-0.90f, -0.04f), new Vector2(-0.68f, -0.38f) },
            new[] { new Vector2(0.44f, 0.22f), new Vector2(0.92f, -0.06f), new Vector2(0.70f, -0.40f) },
        };

        float[] voidWidths = { 0.034f, 0.017f, 0.008f };
        Color[] voidInks = { VoidDark, VoidGreen, new Color(0.40f, 0.75f, 0.30f) };
        float[] voidForkWidths = { 0.014f, 0.008f, 0.004f };

        var eldritch = new Canvas2D[LightningFrames];
        for (int f = 0; f < LightningFrames; f++)
        {
            eldritch[f] = new Canvas2D(CharacterSize);
            Vector2[] stroke = voidStrokes[f];

            for (int pass = 0; pass < voidWidths.Length; pass++)
            {
                for (int i = 1; i < stroke.Length; i++)
                {
                    float taper = Mathf.Lerp(1f, 0.42f, (i - 1) / (float)(stroke.Length - 2));
                    eldritch[f].Capsule(stroke[i - 1].x, stroke[i - 1].y, stroke[i].x, stroke[i].y,
                        voidWidths[pass] * taper, voidInks[pass]);
                }

                eldritch[f].Capsule(voidForks[f][0].x, voidForks[f][0].y,
                    voidForks[f][1].x, voidForks[f][1].y, voidForkWidths[pass], voidInks[pass]);
                eldritch[f].Capsule(voidForks[f][1].x, voidForks[f][1].y,
                    voidForks[f][2].x, voidForks[f][2].y, voidForkWidths[pass] * 0.62f, voidInks[pass]);
            }
        }

        // Pact Weapon: a conjured blade, drawn pointing right with its grip at the middle of the
        // sprite rather than at the edge. The view anchors it on the caster and rotates it, so the
        // grip has to sit on the pivot - drawn edge to edge it would swing about its own midpoint,
        // which is a blade thrown end over end rather than one swung.
        //
        // Only the right half of the canvas is used, and that is the cost of the pivot being where
        // the hand is. It is a 96px texture; the empty half is worth a swing that reads.
        //
        // A blade rather than the Knight's crescent because the two cover different ground. His
        // cleave is a wide arc across three tiles of the ring and the sprite is that arc; this
        // strikes two tiles in a straight line, and scaled up to reach them the crescent swept a
        // quarter of the board - an effect claiming ground the rules do not touch.
        var pact = new Canvas2D(CharacterSize);
        {
            pact.Ellipse(0.03f, 0f, 0.055f, 0.055f, VoidDark);
            pact.Capsule(0.03f, 0f, 0.15f, 0f, 0.038f, VoidGreen);
            pact.Box(0.17f, 0f, 0.022f, 0.14f, 0.01f, VoidCore);

            // Three passes down one blade, widest and darkest first, so the edge carries a black
            // rim and a hot centre at once - the same three-pass build as the beam's strokes, for
            // the same reason: a multiply could not give both.
            Blade(pact, 0.21f, 0f, 0.97f, 0f, 0.072f, 0.24f, VoidDark);
            Blade(pact, 0.21f, 0f, 0.95f, 0f, 0.046f, 0.22f, VoidGreen);
            Blade(pact, 0.21f, 0f, 0.93f, 0f, 0.017f, 0.20f, VoidCore);
        }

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
            Encode("fx_cleave", CharacterSize, cleave.Pixels, CharacterSize),
            Encode("fx_spark", CharacterSize, spark.Pixels, CharacterSize),
            Encode("fx_lightning_0", CharacterSize, lightning[0].Pixels, CharacterSize),
            Encode("fx_lightning_1", CharacterSize, lightning[1].Pixels, CharacterSize),
            Encode("fx_lightning_2", CharacterSize, lightning[2].Pixels, CharacterSize),
            Encode("fx_eldritch_0", CharacterSize, eldritch[0].Pixels, CharacterSize),
            Encode("fx_eldritch_1", CharacterSize, eldritch[1].Pixels, CharacterSize),
            Encode("fx_eldritch_2", CharacterSize, eldritch[2].Pixels, CharacterSize),
            Encode("fx_pact", CharacterSize, pact.Pixels, CharacterSize),
        };
    }

    /// <summary>
    /// Things that lie on the field rather than being thrown across it: the relic, the light it
    /// stands in, and the flame that burning ground is drawn in. Order: glow, flame, relic.
    /// </summary>
    static Sprite[] PaintField()
    {
        // A soft disc with no edge at all. Everything else here is a shape; this is the light a
        // shape gives off, and the first sprite in the set that can be laid under something to say
        // "lit" without drawing a ring round it. Squared falloff, so it has a core and no rim.
        Sprite glow = Paint("fx_glow", CharacterSize, CharacterSize, (u, v, step) =>
        {
            float falloff = Mathf.Clamp01(1f - Mathf.Sqrt(u * u + v * v));
            return new Color(1f, 1f, 1f, falloff * falloff);
        });

        // One tongue of flame, white so the view can lay it down twice - wide and orange, then
        // narrow and pale inside it - and get a fire with a hot middle out of a single shape. The
        // tip leans, because a symmetrical flame reads as a leaf or a spade on a playing card.
        var flame = new Canvas2D(CharacterSize);
        flame.Polygon(new[]
        {
            new Vector2(0.00f, -0.70f), new Vector2(-0.30f, -0.56f), new Vector2(-0.44f, -0.22f),
            new Vector2(-0.34f, 0.10f), new Vector2(-0.14f, 0.30f), new Vector2(-0.20f, 0.58f),
            new Vector2(0.02f, 0.90f), new Vector2(0.08f, 0.52f), new Vector2(0.28f, 0.26f),
            new Vector2(0.44f, -0.12f), new Vector2(0.36f, -0.50f),
        }, new Color(1f, 1f, 1f, 0.92f));

        // The relic: a gold cup with a red stone in it. Painted in its own colours like the bird,
        // because it is the one thing on the board that belongs to nobody - a tint would make it
        // somebody's. Outlined like the fighters, for the reason they are: it has to hold its
        // shape on woods and on ruins alike, and gold on dry grass does not.
        var relic = new Canvas2D(CharacterSize);
        Color goldDark = new Color(0.62f, 0.45f, 0.16f);
        Color goldLit = new Color(1f, 0.90f, 0.55f);

        for (int pass = 0; pass < 2; pass++)
        {
            // The same cup twice: once fat in the contour colour, then true to size in gold.
            float grow = pass == 0 ? 0.045f : 0f;
            Color body = pass == 0 ? Contour : Gold;

            relic.Ellipse(0f, -0.56f, 0.30f + grow, 0.10f + grow, pass == 0 ? Contour : goldDark);
            relic.Capsule(0f, -0.52f, 0f, -0.08f, 0.055f + grow, body);
            relic.Ellipse(0f, -0.26f, 0.12f + grow, 0.08f + grow, body);
            relic.Polygon(new[]
            {
                new Vector2(-0.42f - grow, 0.44f + grow), new Vector2(0.42f + grow, 0.44f + grow),
                new Vector2(0.28f + grow, 0.04f), new Vector2(0f, -0.10f - grow), new Vector2(-0.28f - grow, 0.04f),
            }, body);
        }

        relic.Ellipse(0f, 0.44f, 0.40f, 0.085f, goldLit);
        relic.Ellipse(0f, 0.44f, 0.30f, 0.050f, goldDark);
        relic.Capsule(-0.26f, 0.32f, -0.16f, 0.06f, 0.035f, new Color(1f, 0.96f, 0.78f, 0.75f));
        relic.Ellipse(0.06f, 0.20f, 0.085f, 0.10f, Contour);
        relic.Ellipse(0.06f, 0.20f, 0.060f, 0.075f, Crimson);
        relic.Ellipse(0.04f, 0.23f, 0.020f, 0.025f, new Color(1f, 0.80f, 0.78f));

        return new[]
        {
            glow,
            Encode("fx_flame", CharacterSize, flame.Pixels, CharacterSize),
            Encode("fx_relic", CharacterSize, relic.Pixels, CharacterSize),
        };
    }

    // The Archer's scout, in flight. Three frames of one wingbeat - BattleView cycles 0,1,2,1 so a
    // perched-looking bird is never on screen; a scout that sat still read as a token on the tile
    // rather than as something in the air above it.
    static readonly Color BirdPlume = new Color(0.78f, 0.51f, 0.27f);
    static readonly Color BirdWing = new Color(0.58f, 0.35f, 0.18f);
    static readonly Color BirdBelly = new Color(0.91f, 0.80f, 0.60f);
    static readonly Color BirdBeak = new Color(0.97f, 0.74f, 0.22f);
    static readonly Color BirdEye = new Color(0.11f, 0.09f, 0.10f);

    /// <summary>
    /// One frame of the wingbeat. <paramref name="beat"/> runs -1 (wings swept down) through
    /// 0 (spread level) to +1 (raised in a V).
    ///
    /// Unlike every other board sprite this one keeps its own colours rather than being tinted by
    /// the view: a russet bird multiplied by a player colour goes to mud. Ownership is marked the
    /// same way a unit's is - a coloured ring on the ground - which doubles as the bird's shadow
    /// and is what sells it as flying *over* the tile rather than standing on it.
    /// </summary>
    static Sprite PaintBirdFrame(string name, float beat)
    {
        var c = new Canvas2D(CharacterSize);

        // The wings carry the whole read at this size, so they are drawn large and the body small.
        // A bird with a body to scale just looks like a dart.
        float lift = beat * 0.52f;
        float reach = 1f - Mathf.Abs(beat) * 0.20f;   // foreshortened at the ends of the beat

        // Far wing, body, near wing: the overlap is the only depth a flat canvas gets.
        Wing(c, 0.04f, 0.06f, 0.62f * reach, 0.30f + lift, BirdWing, false);

        // Tail, swept back off the rump and forked.
        c.Tri(new Vector2(-0.10f, -0.02f), new Vector2(-0.14f, -0.28f), new Vector2(-0.82f, -0.30f), BirdWing);
        c.Tri(new Vector2(-0.12f, -0.14f), new Vector2(-0.16f, -0.30f), new Vector2(-0.70f, -0.56f), BirdWing);

        c.Capsule(-0.16f, -0.16f, 0.20f, 0.02f, 0.175f, BirdPlume);
        c.Capsule(-0.10f, -0.22f, 0.18f, -0.06f, 0.105f, BirdBelly);

        Wing(c, -0.02f, 0.00f, -0.56f * reach, 0.26f + lift, BirdPlume, true);

        c.Ellipse(0.32f, 0.13f, 0.150f, 0.145f, BirdPlume);
        c.Tri(new Vector2(0.43f, 0.18f), new Vector2(0.43f, 0.06f), new Vector2(0.74f, 0.11f), BirdBeak);
        c.Ellipse(0.37f, 0.17f, 0.036f, 0.036f, BirdEye);

        Color[] body = Inset(c.Pixels, CharacterSize, FigureInset);
        body = Outline(body, CharacterSize, Contour, ContourWidth);
        return Encode(name, CharacterSize, body, CharacterSize);
    }

    /// <summary>
    /// A wing as a thick blade off the shoulder with a fan of feathers behind it. Built from a
    /// capsule rather than a polygon because the capsule's rounded ends give the leading edge its
    /// curve for free, and a hand-plotted quad at this size read as a shard of glass.
    ///
    /// <paramref name="edged"/> draws the whole shape once oversized in the contour colour first.
    /// The outline pass at the end only traces the silhouette, so on the downstroke - where the
    /// near wing lies across the body and the tail - it is the only thing keeping the wing from
    /// dissolving into the bird.
    /// </summary>
    static void Wing(Canvas2D c, float shoulderX, float shoulderY, float spanX, float spanY,
        Color colour, bool edged)
    {
        var root = new Vector2(shoulderX, shoulderY);
        var tip = new Vector2(shoulderX + spanX, shoulderY + spanY);
        var trail = new Vector2(shoulderX + spanX * 0.34f, shoulderY + spanY * 0.18f - 0.16f);

        if (edged)
        {
            Vector2 hub = (root + tip + trail) / 3f;
            const float grow = 0.05f;

            c.Capsule(root.x, root.y, tip.x, tip.y, 0.135f + grow, Contour);
            c.Tri(Push(root, hub, grow), Push(trail, hub, grow), Push(tip, hub, grow), Contour);
        }

        c.Capsule(root.x, root.y, tip.x, tip.y, 0.135f, colour);
        c.Tri(root, trail, tip, colour);
    }

    /// <summary>Nudges a point away from a hub, to fatten a polygon for its own outline pass.</summary>
    static Vector2 Push(Vector2 point, Vector2 hub, float by)
    {
        Vector2 away = point - hub;
        return away.sqrMagnitude < 0.0001f ? point : point + away.normalized * by;
    }

    static Sprite[] PaintBird()
    {
        return new[]
        {
            PaintBirdFrame("unit_bird_0", 1f),
            PaintBirdFrame("unit_bird_1", 0f),
            PaintBirdFrame("unit_bird_2", -1f),
        };
    }

    // ================================================================ interface icons

    // Index into the array returned by PaintIcons.
    const int IconMove = 0, IconAttack = 1, IconSkill = 2, IconHold = 3, IconHp = 4;
    const int IconRange = 5, IconSight = 6, IconClock = 7, IconPlayers = 8, IconZone = 9;
    const int IconStrength = 10;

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

        // The Attack order again, once for each weapon that is not a sword. The sword above is
        // the Knight's and what a class with no glyph of its own falls back to; these are
        // ClassDef.AttackIcon for the other three. They still mean one thing - "your basic
        // attack" - and only say whose, so each is drawn to be told from the sword at the 26px
        // the order bar shows it: the sword is the one upright, parallel-sided shape, and none
        // of these is either.

        // Bow: at full draw and loosing to the right. The string is two runs back to the nock,
        // as it is on the Archer's own attack pose, and the ends come out of ArcEnd for the
        // reason they do there.
        var bow = new Canvas2D(TileSize);
        const float bowX = -0.48f, bowRadius = 0.84f, bowSweep = 64f, nockX = -0.78f;
        Arc(bow, bowX, 0f, bowRadius, -bowSweep, bowSweep, 0.085f, w, 16);
        Vector2 upperTip = ArcEnd(bowX, 0f, bowRadius, bowSweep);
        Vector2 lowerTip = ArcEnd(bowX, 0f, bowRadius, -bowSweep);
        bow.Capsule(upperTip.x, upperTip.y, nockX, 0f, 0.042f, w);
        bow.Capsule(lowerTip.x, lowerTip.y, nockX, 0f, 0.042f, w);
        bow.Capsule(nockX, 0f, 0.58f, 0f, 0.060f, w);
        bow.Tri(new Vector2(0.50f, -0.21f), new Vector2(0.50f, 0.21f), new Vector2(0.90f, 0f), w);

        // Staff: leant over, with an orb held in a crook at its head. The crook is an arc
        // round the orb and open on the far side, with clear space between the two - closed,
        // or touching, the head is a blob and the whole thing is a club.
        var staff = new Canvas2D(TileSize);
        Vector2 foot = new Vector2(-0.62f, -0.82f), neck = new Vector2(0.18f, 0.22f);
        Vector2 up = (neck - foot).normalized;
        Vector2 orb = neck + up * 0.38f;
        float back = Mathf.Atan2(-up.y, -up.x) * Mathf.Rad2Deg;
        staff.Capsule(foot.x, foot.y, neck.x, neck.y, 0.085f, w);
        Arc(staff, orb.x, orb.y, 0.42f, back - 78f, back + 78f, 0.07f, w, 12);
        staff.Ellipse(orb.x, orb.y, 0.23f, 0.23f, w);

        // Dagger: short, and a blade that narrows the whole way from the guard to the point -
        // one triangle, where the sword's is a bar with a tip on it. Laid on the diagonal.
        //
        // The blade springs from the middle of the guard, not from its edge. Two shapes that
        // only meet are each half-covered along the line they meet on, and the pair of halves
        // drew a grey hair across the blade just above the hilt.
        var dagger = new Canvas2D(TileSize);
        Vector2 along = new Vector2(0.7071f, 0.7071f), side = new Vector2(-0.7071f, 0.7071f);
        Vector2 hilt = along * -0.30f, grip = along * -0.72f, pommel = along * -0.84f;
        dagger.Polygon(new[] { hilt + side * 0.225f, along * 0.98f, hilt - side * 0.225f }, w);
        dagger.Capsule(hilt.x + side.x * 0.36f, hilt.y + side.y * 0.36f,
            hilt.x - side.x * 0.36f, hilt.y - side.y * 0.36f, 0.085f, w);
        dagger.Capsule(hilt.x, hilt.y, grip.x, grip.y, 0.080f, w);
        dagger.Ellipse(pommel.x, pommel.y, 0.13f, 0.13f, w);

        var skill = new Canvas2D(TileSize);
        skill.Capsule(0f, -0.84f, 0f, 0.84f, 0.07f, w);
        skill.Capsule(-0.84f, 0f, 0.84f, 0f, 0.07f, w);
        skill.Capsule(-0.50f, -0.50f, 0.50f, 0.50f, 0.05f, w);
        skill.Capsule(-0.50f, 0.50f, 0.50f, -0.50f, 0.05f, w);
        skill.Ellipse(0f, 0f, 0.21f, 0.21f, w);

        // Hold: a raised palm - "hold!". It was the hourglass, which is a length of time and now
        // says so in the descriptions (the duration glyph below); on the order that spends no
        // time at all it was the same picture meaning two things, the way the sword was.
        //
        // The fingers are four lengths, as a hand's are, and stand clear of each other by a
        // pixel and a half: at one height or touching, it is a mitten.
        var hold = new Canvas2D(TileSize);
        hold.Box(0.04f, -0.36f, 0.42f, 0.34f, 0.20f, w);                     // palm
        hold.Box(0.04f, -0.80f, 0.28f, 0.14f, 0.06f, w);                     // wrist
        hold.Capsule(-0.27f, -0.20f, -0.27f, 0.58f, 0.094f, w);              // index
        hold.Capsule(-0.035f, -0.20f, -0.035f, 0.78f, 0.094f, w);            // middle
        hold.Capsule(0.20f, -0.20f, 0.20f, 0.68f, 0.094f, w);                // ring
        hold.Capsule(0.43f, -0.24f, 0.43f, 0.42f, 0.088f, w);                // little
        hold.Capsule(-0.36f, -0.50f, -0.70f, -0.08f, 0.105f, w);             // thumb, held out

        // Duration: the hourglass. How long a thing lasts, beside the clock that is how long
        // until it is ready again.
        var duration = new Canvas2D(TileSize);
        duration.Tri(new Vector2(-0.44f, 0.60f), new Vector2(0.44f, 0.60f), new Vector2(0f, 0.02f), w);
        duration.Tri(new Vector2(-0.44f, -0.60f), new Vector2(0.44f, -0.60f), new Vector2(0f, -0.02f), w);
        duration.Capsule(-0.56f, 0.70f, 0.56f, 0.70f, 0.09f, w);
        duration.Capsule(-0.56f, -0.70f, 0.56f, -0.70f, 0.09f, w);

        // Damage: three cuts, raked down across the tile. It was the Attack button's sword, and
        // then a skill's damage figure read as "its basic attack" - the sword is an order, this
        // is what any blow takes off. Each cut is one tapered polygon, fat a third of the way
        // down and drawn to a point at both ends, the middle one longest.
        var damage = new Canvas2D(TileSize);
        Vector2 rake = new Vector2(-0.50f, -0.866f), across = new Vector2(0.866f, -0.50f);
        for (int cut = -1; cut <= 1; cut++)
        {
            Vector2 mid = across * (cut * 0.47f);
            float reach = cut == 0 ? 0.90f : 0.72f, fat = 0.155f;
            Vector2 belly = mid - rake * (reach * 0.30f);
            damage.Polygon(new[]
            {
                mid - rake * reach, belly + across * fat, mid + rake * reach, belly - across * fat,
            }, w);
        }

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

        // Strength: a flexed arm. It marks who wins a contested tile, so it wants to read as a
        // shove rather than as a weapon - the sword glyph is already the attack.
        //
        // The forearm folds back over the bicep rather than standing straight up: that overlap is
        // the shape people recognise, and it is what makes the bulge read as a bulge instead of as
        // a thick elbow. The upper arm is drawn deliberately thinner than the bicep for the same
        // reason - both at one width and the silhouette is just a bent pipe.
        //
        // Only a little thinner, though. The bicep was once a ball as wide as the whole arm is
        // long, and at 22px the icon was a balloon with a fist on it: the bulge is a rise along
        // the top of the upper arm now, lower than the forearm is thick, with clear space
        // between it and the fist. Thinner again than this and it stops being an arm at all -
        // a bent pipe, which is what the note above warns of.
        var strength = new Canvas2D(TileSize);
        strength.Capsule(-0.80f, -0.50f, 0.42f, -0.54f, 0.150f, w);          // upper arm
        strength.Ellipse(-0.14f, -0.30f, 0.36f, 0.27f, w);                   // the bicep itself
        strength.Ellipse(0.42f, -0.54f, 0.170f, 0.170f, w);                  // elbow
        strength.Capsule(0.42f, -0.54f, 0.27f, 0.28f, 0.150f, w);            // forearm, folded back
        strength.Ellipse(0.21f, 0.50f, 0.25f, 0.23f, w);                     // fist
        strength.Ellipse(-0.03f, 0.44f, 0.10f, 0.12f, w);                    // thumb

        // Area: a blast - the jagged edge of one, round the point it went off at. It was nine
        // tiles in a grid, and beside "cross" or "line 4" the picture went on saying 3x3: the
        // icon has to mean "covers ground" and leave which ground to the word next to it. An
        // outline with the middle open, so it is not a second sparkle beside the skill glyph.
        //
        // The spikes are uneven lengths and the whole of it is turned off the vertical. Even,
        // upright and with a dot in the middle it was drawn first, and at the size text is read
        // at that was a cog.
        var area = new Canvas2D(TileSize);
        float[] spikes = { 0.99f, 0.72f, 0.93f, 0.68f, 0.99f, 0.76f, 0.90f, 0.70f };
        var burst = new Vector2[spikes.Length * 2];
        for (int i = 0; i < burst.Length; i++)
        {
            float radius = i % 2 == 1 ? 0.44f : spikes[i / 2];
            float angle = Mathf.Deg2Rad * (79f + i * 180f / spikes.Length);
            burst[i] = new Vector2(Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius);
        }
        area.PolygonRim(burst, 0.19f, w);

        // Cover: a shield, solid. What stands between you and a shot.
        var cover = new Canvas2D(TileSize);
        cover.Polygon(new[]
        {
            new Vector2(-0.64f, 0.78f), new Vector2(0.64f, 0.78f), new Vector2(0.64f, 0.02f),
            new Vector2(0.36f, -0.52f), new Vector2(0f, -0.86f), new Vector2(-0.36f, -0.52f),
            new Vector2(-0.64f, 0.02f),
        }, w);

        // Tick: the mark in a ticked box. Short stroke down, long stroke up.
        var tick = new Canvas2D(TileSize);
        tick.Capsule(-0.62f, -0.06f, -0.22f, -0.52f, 0.13f, w);
        tick.Capsule(-0.22f, -0.52f, 0.66f, 0.56f, 0.13f, w);

        Encode("icon_tick", TileSize, tick.Pixels, TileSize);
        Encode("icon_area", TileSize, area.Pixels, TileSize);
        Encode("icon_cover", TileSize, cover.Pixels, TileSize);
        Encode("icon_damage", TileSize, damage.Pixels, TileSize);
        Encode("icon_duration", TileSize, duration.Pixels, TileSize);
        Encode("icon_attack_bow", TileSize, bow.Pixels, TileSize);
        Encode("icon_attack_staff", TileSize, staff.Pixels, TileSize);
        Encode("icon_attack_dagger", TileSize, dagger.Pixels, TileSize);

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
            Encode("icon_strength", TileSize, strength.Pixels, TileSize),
        };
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

    static Color Shift(Color c, float amount)
    {
        return new Color(Mathf.Clamp01(c.r + amount), Mathf.Clamp01(c.g + amount), Mathf.Clamp01(c.b + amount), c.a);
    }

    /// <summary>Deterministic 0..1 value at an integer lattice point.</summary>
    static float LatticeHash(int x, int y)
    {
        float n = Mathf.Sin(x * 127.1f + y * 311.7f) * 43758.5453f;
        return n - Mathf.Floor(n);
    }

    /// <summary>
    /// Smoothly interpolated lattice noise. The old terrain hashed every pixel independently, which
    /// is white noise - it read as television static rather than as a surface. Interpolating between
    /// lattice points gives blobs at a controllable scale instead.
    /// </summary>
    static float ValueNoise(float x, float y)
    {
        int xi = Mathf.FloorToInt(x);
        int yi = Mathf.FloorToInt(y);
        float fx = x - xi;
        float fy = y - yi;

        float sx = fx * fx * (3f - 2f * fx);
        float sy = fy * fy * (3f - 2f * fy);

        float a = LatticeHash(xi, yi);
        float b = LatticeHash(xi + 1, yi);
        float c = LatticeHash(xi, yi + 1);
        float d = LatticeHash(xi + 1, yi + 1);

        return Mathf.Lerp(Mathf.Lerp(a, b, sx), Mathf.Lerp(c, d, sx), sy);
    }

    /// <summary>Three octaves of <see cref="ValueNoise"/>, centred on zero so it can be added as a tint shift.</summary>
    static float Grain(float x, float y)
    {
        float sum = 0f;
        float amplitude = 0.5f;
        float frequency = 1f;

        for (int i = 0; i < 3; i++)
        {
            sum += ValueNoise(x * frequency, y * frequency) * amplitude;
            amplitude *= 0.5f;
            frequency *= 2.13f;
        }

        return sum - 0.4375f;
    }

    delegate Color Painter(float u, float v, float step);

    /// <summary>Detail drawn on top of a tile's base surface, in the same SDF canvas the units use.</summary>
    delegate void TerrainDetail(Canvas2D c);

    /// <summary>
    /// A tile is a noise-tinted, edge-darkened base with antialiased detail drawn over it.
    ///
    /// The detail used to be boolean point tests returning a flat colour, which meant hard aliased
    /// edges - the "trees" were three jagged triangles. Drawing it on a <see cref="Canvas2D"/> instead
    /// gets the same coverage antialiasing the characters already use, and lets the shapes actually be
    /// shaped.
    /// </summary>
    static Sprite PaintTerrain(string name, Color baseColor, TerrainDetail detail)
    {
        var ground = new Color[TileSize * TileSize];
        float step = 2f / TileSize;

        for (int y = 0; y < TileSize; y++)
        {
            for (int x = 0; x < TileSize; x++)
            {
                float u = (x + 0.5f) * step - 1f;
                float v = (y + 0.5f) * step - 1f;

                float cov = Coverage(RoundedSquare, u, v, step, 0.94f);
                if (cov <= 0f) continue;

                // Toward the rim, not the corners: a radial falloff would round off a square tile.
                float edge = Mathf.Max(Mathf.Abs(u), Mathf.Abs(v));
                float vignette = Mathf.SmoothStep(0.45f, 1f, edge) * 0.09f;

                Color c = Shift(baseColor, Grain(u * 3.4f, v * 3.4f) * 0.11f - vignette);
                c.a = cov;
                ground[y * TileSize + x] = c;
            }
        }

        var motif = new Canvas2D(TileSize);
        detail(motif);

        return Encode(name, TileSize, Over(Mask(motif.Pixels, ground), ground), TileSize);
    }

    /// <summary>
    /// Clips <paramref name="pixels"/> to the silhouette of <paramref name="shape"/>, so tile detail
    /// cannot spill past the tile's own rounded corners.
    /// </summary>
    static Color[] Mask(Color[] pixels, Color[] shape)
    {
        var result = new Color[pixels.Length];
        for (int i = 0; i < pixels.Length; i++)
        {
            Color c = pixels[i];
            c.a *= shape[i].a;
            result[i] = c;
        }
        return result;
    }

    // ================================================================ terrain detail
    //
    // Detail is kept clear of the tile's middle where it can be: a unit stands there and covers it.
    // Everything stays inside about +/-0.78 so the rounded corners never clip a shape in half. Two
    // tiles break that on purpose: the crag, because nothing can stand on it (RockDetail), and the
    // woods, because a figure standing in them is meant to be half lost in the trees (ForestDetail).

    static readonly Color GrassLight = new Color(0.51f, 0.59f, 0.37f);
    static readonly Color GrassDark = new Color(0.33f, 0.41f, 0.26f);
    static readonly Color Canopy = new Color(0.09f, 0.25f, 0.19f);
    static readonly Color CanopyDark = new Color(0.04f, 0.14f, 0.11f);
    static readonly Color CanopyLit = new Color(0.22f, 0.46f, 0.33f);
    static readonly Color Trunk = new Color(0.30f, 0.22f, 0.14f);
    static readonly Color BackRock = new Color(0.33f, 0.33f, 0.38f);
    static readonly Color BackRockLit = new Color(0.47f, 0.47f, 0.52f);
    static readonly Color BackRockShade = new Color(0.21f, 0.21f, 0.25f);
    static readonly Color FrontRock = new Color(0.40f, 0.40f, 0.45f);
    static readonly Color FrontRockLit = new Color(0.55f, 0.55f, 0.60f);
    static readonly Color FrontRockShade = new Color(0.24f, 0.24f, 0.28f);
    static readonly Color Crevice = new Color(0.13f, 0.13f, 0.16f);
    static readonly Color Ripple = new Color(0.34f, 0.52f, 0.65f);
    static readonly Color Masonry = new Color(0.63f, 0.59f, 0.49f);
    static readonly Color MasonryLit = new Color(0.73f, 0.69f, 0.58f);
    static readonly Color Mortar = new Color(0.33f, 0.30f, 0.25f);
    static readonly Color Paving = new Color(0.49f, 0.45f, 0.37f);

    /// <summary>Scattered tufts. Short strokes rather than speckles, so it reads as growth.</summary>
    static void PlainDetail(Canvas2D c)
    {
        float[,] tufts =
        {
            { -0.58f, -0.34f, 1f }, { 0.47f, 0.36f, 1f }, { -0.22f, 0.57f, 0f },
            { 0.64f, -0.47f, 0f }, { -0.64f, 0.30f, 1f }, { 0.12f, -0.64f, 1f },
            { 0.30f, 0.04f, 0f }, { -0.06f, -0.16f, 1f }, { 0.58f, 0.62f, 0f },
            { -0.40f, -0.62f, 0f }
        };

        for (int i = 0; i < tufts.GetLength(0); i++)
        {
            float x = tufts[i, 0];
            float y = tufts[i, 1];
            Color tint = tufts[i, 2] > 0.5f ? GrassLight : GrassDark;

            c.Capsule(x, y, x - 0.035f, y + 0.10f, 0.017f, tint);
            c.Capsule(x + 0.05f, y, x + 0.075f, y + 0.075f, 0.015f, tint);
        }
    }

    /// <summary>
    /// A close stand of pines: thirteen spires and four shrubs, grown larger toward the front of
    /// the tile so the stand reads as having depth rather than as a row.
    ///
    /// The woods were round broadleaf crowns in the grass's own green - next to a plain tile the two
    /// barely separated, and with open floor between the trunks the tile read as a meadow with trees
    /// on it. Pines answer both: the notched spire is nothing else on the board, and a conifer's
    /// blue-green sits apart from yellow-green grass at a glance, which a rounder green did not.
    ///
    /// Pines all cut to one size read as a plantation - stencilled, and flat. The sizes run from
    /// 0.15 at the back to 0.24 at the front, with the ground line descending, and the shrubs go
    /// where the spires leave floor showing.
    ///
    /// A unit standing here is drawn faded (BattleView.concealedAlpha), so this was checked with
    /// figures on it. An enemy all but disappears, which is the point of woods; your own piece fades
    /// only halfway and stays trackable.
    ///
    /// Drawn back to front - descending ground line - so a nearer tree overlaps the one behind it
    /// instead of the draw order deciding depth at random.
    /// </summary>
    static void ForestDetail(Canvas2D c)
    {
        Pine(c, -0.70f, 0.34f, 0.16f, 0.02f);
        Pine(c, -0.34f, 0.40f, 0.15f, -0.01f);
        Pine(c, 0.02f, 0.34f, 0.17f, 0.01f);
        Pine(c, 0.38f, 0.40f, 0.15f, -0.02f);
        Pine(c, 0.72f, 0.32f, 0.16f, 0.01f);
        Shrub(c, -0.52f, 0.16f, 0.12f);
        Shrub(c, 0.20f, 0.12f, 0.11f);
        Pine(c, -0.56f, -0.04f, 0.21f, -0.02f);
        Pine(c, -0.16f, 0.02f, 0.19f, 0.02f);
        Pine(c, 0.24f, -0.04f, 0.22f, -0.01f);
        Pine(c, 0.64f, -0.10f, 0.20f, 0.02f);
        Shrub(c, -0.76f, -0.24f, 0.13f);
        Shrub(c, 0.02f, -0.26f, 0.12f);
        Pine(c, -0.70f, -0.50f, 0.22f, 0.01f);
        Pine(c, -0.26f, -0.56f, 0.24f, -0.02f);
        Pine(c, 0.22f, -0.52f, 0.21f, 0.02f);
        Pine(c, 0.66f, -0.60f, 0.23f, -0.01f);
    }

    /// <summary>
    /// Undergrowth: a canopy with no trunk under it, small enough to fill a gap rather than fight for
    /// it. Round, against the pines - a gap plugged with a small pine reads as a pine standing too
    /// far off, and the eye reads the stand's depth from how big the spires are.
    /// </summary>
    static void Shrub(Canvas2D c, float x, float y, float size)
    {
        c.Ellipse(x, y - size * 0.36f, size * 0.90f, size * 0.24f, Shade);
        c.Ellipse(x + size * 0.08f, y - size * 0.10f, size * 1.04f, size * 0.80f, CanopyDark);
        c.Ellipse(x, y, size, size * 0.80f, Canopy);
        c.Ellipse(x - size * 0.32f, y + size * 0.32f, size * 0.38f, size * 0.26f, CanopyLit);
    }

    /// <summary>
    /// One pine: a trunk, and three tiers of bough cut as a single stepped silhouette.
    ///
    /// The tiers are notches in one polygon rather than three stacked triangles, because stacked
    /// triangles antialias against each other and leave a seam across the tree at every join - and
    /// because the notches are what says pine at this size. A plain triangle is a fir in a diagram;
    /// the step is the read.
    ///
    /// Lit and shadow sides are the same silhouette drawn twice more, shifted a couple of pixels
    /// up-left and down-right, so the light is a rim along the boughs on one side and a dark edge on
    /// the other. A whole pale face would turn the tree into a tent, which is the failure the old
    /// rock shards on the crag were shaped around.
    /// </summary>
    static void Pine(Canvas2D c, float x, float groundY, float spread, float lean)
    {
        float height = spread * 2.7f;

        // Ground line, the shadow it casts, and the bit of trunk left showing under the boughs.
        c.Ellipse(x, groundY - spread * 0.18f, spread * 0.52f, spread * 0.14f, Shade);
        c.Capsule(x, groundY - spread * 0.16f, x, groundY + spread * 0.40f, spread * 0.09f, Trunk);

        Vector2[] Spire(float dx, float dy)
        {
            float[,] outline =
            {
                { -1.00f, 0.02f }, { -0.46f, 0.30f }, { -0.80f, 0.30f }, { -0.34f, 0.60f },
                { -0.62f, 0.60f }, { 0.00f, 1.00f }, { 0.62f, 0.60f }, { 0.34f, 0.60f },
                { 0.80f, 0.30f }, { 0.46f, 0.30f }, { 1.00f, 0.02f },
            };

            var points = new Vector2[outline.GetLength(0)];
            for (int i = 0; i < points.Length; i++)
            {
                float ny = outline[i, 1];
                points[i] = new Vector2(
                    x + outline[i, 0] * spread + lean * ny + dx,
                    groundY + ny * height + dy);
            }
            return points;
        }

        c.Polygon(Spire(spread * 0.10f, -height * 0.035f), CanopyDark);
        c.Polygon(Spire(-spread * 0.10f, height * 0.030f), CanopyLit);
        c.Polygon(Spire(0f, 0f), Canopy);
    }

    /// <summary>
    /// A crag, not a stony field: a ridge of leaning peaks filling the tile edge to edge, with a
    /// lower rank of rock in front of it.
    ///
    /// It used to be five small boulders and a couple of shards scattered over grey ground, and
    /// that read as ground with stones on it - somewhere you could pick your way across, which is
    /// the one thing a crag is not. The woods beside it were a dense stand and the crag looked the
    /// more walkable of the two. So the ground is gone: the skyline climbs nearly to the top edge
    /// and the rock runs off both sides and the bottom, which is also why a row of crags joins up
    /// into one range rather than repeating a motif. It ignores the keep-the-middle-clear rule
    /// above because that rule exists for a unit standing on the tile, and nothing stands here.
    ///
    /// Scattering more boulders was tried first and read as a pile of cut gems - six copies of one
    /// flat-bottomed shape in a grid - and the stone bed laid under them drew a panel inside the
    /// tile. A single silhouette with a few large planes holds up at the 48 pixels a tile is shown
    /// at; a dozen small facets turns to noise there.
    ///
    /// The value is kept down with the rest of the terrain. Drawn in the old boulder greys the
    /// front rank became the brightest thing on the board, over units and under the range wash
    /// that is laid on top of tiles.
    /// </summary>
    static void RockDetail(Canvas2D c)
    {
        Ridge(c, new[]
        {
            new Vector2(-1.10f, 0.10f), new Vector2(-0.70f, 0.46f), new Vector2(-0.48f, 0.28f),
            new Vector2(-0.12f, 0.86f), new Vector2(0.22f, 0.30f), new Vector2(0.62f, 0.62f),
            new Vector2(1.10f, 0.04f),
        }, -1.10f, BackRock, BackRockLit, BackRockShade, 0f);

        Ridge(c, new[]
        {
            new Vector2(-1.10f, -0.30f), new Vector2(-0.66f, 0.02f), new Vector2(-0.30f, -0.28f),
            new Vector2(0.10f, 0.14f), new Vector2(0.44f, -0.18f), new Vector2(0.76f, 0.00f),
            new Vector2(1.10f, -0.36f),
        }, -1.10f, FrontRock, FrontRockLit, FrontRockShade, 0.06f);

        // Fissures down the front rank, so the nearest face is split rock rather than a flat slab.
        c.Capsule(-0.62f, -0.18f, -0.70f, -0.46f, 0.016f, FrontRockShade);
        c.Capsule(-0.70f, -0.46f, -0.62f, -0.74f, 0.016f, FrontRockShade);
        c.Capsule(0.12f, -0.02f, 0.02f, -0.40f, 0.016f, FrontRockShade);
        c.Capsule(0.02f, -0.40f, 0.10f, -0.66f, 0.016f, FrontRockShade);
        c.Capsule(0.70f, -0.14f, 0.62f, -0.52f, 0.016f, FrontRockShade);
    }

    /// <summary>
    /// One rank of rock, given as its skyline from left to right and closed along the bottom.
    ///
    /// Every point higher than both neighbours is a peak: a broad mid-tone face, a narrow face in
    /// shadow down its right flank, and the light as a line along the left edge rather than a whole
    /// face. A pale face on a peak reads as a tent - a bright triangle always will - which is what
    /// the first standing shard on this tile looked like. <paramref name="crevice"/>, when set,
    /// draws the skyline raised by that much in near-black first, so the rank casts a dark seam
    /// onto whatever stands behind it and the two ranks do not merge into one slab.
    /// </summary>
    static void Ridge(Canvas2D c, Vector2[] skyline, float baseY, Color body, Color lit, Color shade,
        float crevice)
    {
        var outline = new Vector2[skyline.Length + 2];
        skyline.CopyTo(outline, 0);
        outline[skyline.Length] = new Vector2(skyline[skyline.Length - 1].x, baseY);
        outline[skyline.Length + 1] = new Vector2(skyline[0].x, baseY);

        if (crevice > 0f)
        {
            var raised = new Vector2[outline.Length];
            for (int i = 0; i < outline.Length; i++)
                raised[i] = outline[i] + new Vector2(0f, i < skyline.Length ? crevice : 0f);
            c.Polygon(raised, Crevice);
        }

        c.Polygon(outline, body);

        for (int i = 1; i < skyline.Length - 1; i++)
        {
            Vector2 left = skyline[i - 1], peak = skyline[i], right = skyline[i + 1];
            if (peak.y <= left.y || peak.y <= right.y) continue;

            var foot = new Vector2(peak.x + (right.x - peak.x) * 0.30f,
                                   peak.y - (peak.y - baseY) * 0.55f);
            c.Tri(peak, right, foot, shade);
            c.Capsule(left.x, left.y, peak.x, peak.y, 0.022f, lit);
        }
    }

    /// <summary>
    /// Near-flat ripples. A tightly curved arc reads as a smile; sampling a small angular slice off a
    /// large circle gives a line that is only just bowed, which is what a ripple actually looks like.
    /// </summary>
    static void WaterDetail(Canvas2D c)
    {
        Ripples(c, -0.10f, 0.34f, 0.46f, 0.032f);
        Ripples(c, 0.26f, -0.06f, 0.38f, 0.028f);
        Ripples(c, -0.34f, -0.44f, 0.34f, 0.026f);
        Ripples(c, 0.34f, 0.62f, 0.30f, 0.024f);
        Ripples(c, -0.02f, -0.68f, 0.26f, 0.022f);

        c.Ellipse(-0.56f, 0.56f, 0.030f, 0.022f, new Color(0.64f, 0.80f, 0.88f, 0.85f));
        c.Ellipse(0.60f, 0.10f, 0.026f, 0.019f, new Color(0.64f, 0.80f, 0.88f, 0.70f));
    }

    /// <summary>One shallow crest of the given half-width, centred on (x, y).</summary>
    static void Ripples(Canvas2D c, float x, float y, float halfWidth, float thickness)
    {
        // Radius chosen so the 70..110 degree slice spans 2*halfWidth and rises only a few percent.
        float radius = halfWidth / 0.342f;
        Arc(c, x, y - radius * 0.940f, radius, 70f, 110f, thickness, Ripple, 9);
    }

    /// <summary>
    /// Standing walls and columns around the edges, a worn path of flagstones up the middle.
    ///
    /// Ruins are passable cover, and the tile has to say both. With a single wall run and a column it
    /// read as open ground with a few stones on it; now there is stonework on every side - a broken
    /// corner, a snapped column, a stump, the column's fallen drum. What keeps it walkable is the
    /// path: flat stones barely lighter than the earth, with no lit top face, so they read as floor
    /// rather than as more rubble. Drawn in the paler masonry colour they looked like loose blocks and
    /// the tile read as choked. The middle is also where a unit stands, so the path is what it stands
    /// on.
    ///
    /// Everything here fights one failure: an axis-aligned rectangle lying on the ground reads as a
    /// UI panel, not as stone. So the wall is built from stones of falling height rather than one
    /// box - the silhouette steps down instead of ending in a clean straight edge - and the fallen
    /// blocks are tilted off square.
    /// </summary>
    static void RuinsDetail(Canvas2D c)
    {
        // The old floor, still showing up the middle: a worn path of flagstones.
        Flag(c, 0.06f, -0.62f, 0.17f, 0.11f, 4f);
        Flag(c, 0.10f, -0.30f, 0.16f, 0.11f, -5f);
        Flag(c, 0.02f, 0.02f, 0.18f, 0.11f, 3f);
        Flag(c, 0.10f, 0.33f, 0.16f, 0.10f, -4f);
        Flag(c, 0.02f, 0.63f, 0.16f, 0.10f, 6f);

        // A wall corner, back left, broken off low.
        Course(c, -0.60f, 0.24f, 0.16f, 0.26f);
        Course(c, -0.30f, 0.24f, 0.12f, 0.14f);

        // Column stump, back right.
        c.Box(0.56f, 0.44f, 0.09f, 0.12f, 0.02f, Masonry);
        c.Box(0.56f, 0.57f, 0.12f, 0.04f, 0.02f, MasonryLit);

        // Snapped column, right. The overhanging cap is what says "broken off" and not "fencepost".
        c.Box(0.54f, -0.10f, 0.10f, 0.28f, 0.02f, Masonry);
        c.Box(0.54f, 0.20f, 0.15f, 0.05f, 0.02f, MasonryLit);
        c.Capsule(0.44f, 0.02f, 0.64f, 0.02f, 0.010f, Mortar);
        c.Capsule(0.44f, -0.22f, 0.64f, -0.22f, 0.010f, Mortar);

        // Collapsed wall along the front left, left end still shoulder high.
        Course(c, -0.58f, -0.58f, 0.17f, 0.32f);
        Course(c, -0.28f, -0.58f, 0.13f, 0.20f);

        // The column's fallen drum, lying across the front right.
        c.Capsule(0.36f, -0.66f, 0.70f, -0.60f, 0.070f, Masonry);
        c.Capsule(0.38f, -0.62f, 0.68f, -0.56f, 0.028f, MasonryLit);
        c.Ellipse(0.72f, -0.60f, 0.045f, 0.070f, Mortar);

        // Blocks that came off the walls, lying at angles.
        Slab(c, -0.34f, 0.60f, 0.16f, 0.07f, -13f);
        Slab(c, -0.60f, -0.10f, 0.14f, 0.065f, 18f);
        Slab(c, 0.66f, -0.40f, 0.09f, 0.05f, -24f);

        // Rubble, kept off the path.
        c.Ellipse(-0.66f, 0.52f, 0.05f, 0.038f, Masonry);
        c.Ellipse(-0.30f, -0.72f, 0.045f, 0.034f, Masonry);
        c.Ellipse(0.72f, 0.08f, 0.045f, 0.034f, Masonry);
        c.Ellipse(0.38f, 0.66f, 0.04f, 0.030f, Masonry);
        c.Ellipse(-0.40f, 0.02f, 0.04f, 0.030f, Masonry);
    }

    /// <summary>A flagstone set into the ground: flat, barely lighter than the earth, edged in mortar.</summary>
    static void Flag(Canvas2D c, float x, float y, float hw, float hh, float degrees)
    {
        float radians = degrees * Mathf.Deg2Rad;
        float cos = Mathf.Cos(radians);
        float sin = Mathf.Sin(radians);

        Vector2 At(float nx, float ny)
        {
            float ox = nx * hw;
            float oy = ny * hh;
            return new Vector2(x + ox * cos - oy * sin, y + ox * sin + oy * cos);
        }

        c.Polygon(new[] { At(-1.08f, -1.14f), At(1.08f, -1.14f), At(1.08f, 1.14f), At(-1.08f, 1.14f) }, Mortar);
        c.Polygon(new[] { At(-1f, -1f), At(1f, -1f), At(1f, 1f), At(-1f, 1f) }, Paving);
    }

    /// <summary>One stone of a wall course: body, lit top face, and a mortar joint down its left side.</summary>
    static void Course(Canvas2D c, float x, float baseY, float hw, float height)
    {
        float capThickness = 0.026f;

        c.Box(x, baseY + height * 0.5f, hw, height * 0.5f, 0.025f, Masonry);
        c.Box(x, baseY + height - capThickness, hw, capThickness, 0.02f, MasonryLit);
        c.Capsule(x - hw, baseY, x - hw, baseY + height, 0.010f, Mortar);
    }

    /// <summary>A rectangular block rotated off square, drawn as two triangles with a lit upper face.</summary>
    static void Slab(Canvas2D c, float x, float y, float hw, float hh, float degrees)
    {
        float radians = degrees * Mathf.Deg2Rad;
        float cos = Mathf.Cos(radians);
        float sin = Mathf.Sin(radians);

        Vector2 At(float nx, float ny)
        {
            float ox = nx * hw;
            float oy = ny * hh;
            return new Vector2(x + ox * cos - oy * sin, y + ox * sin + oy * cos);
        }

        Quad(c, At(-1f, -1f), At(1f, -1f), At(1f, 1f), At(-1f, 1f), Masonry);
        Quad(c, At(-1f, 0.45f), At(1f, 0.45f), At(1f, 1f), At(-1f, 1f), MasonryLit);
    }

    static void Quad(Canvas2D c, Vector2 a, Vector2 b, Vector2 d, Vector2 e, Color color)
    {
        c.Tri(a, b, d, color);
        c.Tri(a, d, e, color);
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
    /// One dash of the aiming line.
    ///
    /// A hard-edged rectangle laid end to end reads as a dashed *rule* - a piece of diagram drawn
    /// on top of the board. Rounding the corners and letting the edge fall off over a couple of
    /// pixels turns each one back into a mark, which is what it should be: the line is annotation,
    /// and the tile it lands on is the thing being looked at.
    ///
    /// The rounding stops short of a capsule on purpose. At the full half-width the dash is a
    /// lozenge, and a row of lozenges reads as beads on a thread - a thing in the world again,
    /// just a friendlier one. Just under half keeps a flat side down the middle of each dash, so
    /// the row still reads as a line rather than as a string of objects.
    ///
    /// Painted square and stretched into the dash's aspect by the view, so the rounding and the
    /// feather come out wider along the line than across it. That works in the line's favour: the
    /// stretch is along the direction of travel, so the ends soften more than the sides and each
    /// dash tapers into the next.
    /// </summary>
    static Sprite PaintAimDot(string name)
    {
        const int size = 24;
        const float round = 0.42f;
        const float extent = 0.90f;

        // Two and a half pixels of ramp, in the -1..1 space the painter works in. The dash is only
        // a few pixels across before it is stretched, so this is most of its width - which is the
        // point. Nothing about the mark should have a hard edge.
        const float feather = 5f / size;

        return Paint(name, size, size, (u, v, step) =>
        {
            float qx = Mathf.Abs(u) - (extent - round);
            float qy = Mathf.Abs(v) - (extent - round);
            float d = new Vector2(Mathf.Max(qx, 0f), Mathf.Max(qy, 0f)).magnitude
                      + Mathf.Min(Mathf.Max(qx, qy), 0f) - round;

            return new Color(1f, 1f, 1f, Mathf.Clamp01(0.5f - d / feather));
        });
    }

    /// <summary>
    /// A bolt in flight: a bright head with a tapering tail behind it.
    ///
    /// Painted white with the tail carried at part alpha, so whatever tint the class puts on it
    /// gives the fire its colour rather than the sprite deciding. Drawn pointing along +X because
    /// DrawProjectile rotates it into its flight, the same as the arrow.
    ///
    /// It exists because the Mage was borrowing <c>fx_puff</c>, which is a puff of smoke - tinted
    /// orange it reads as a small orange cloud rather than as something thrown hard. A tail also
    /// gives the mote a direction, which a round puff never had.
    /// </summary>
    static Sprite PaintBolt(string name)
    {
        var c = new Canvas2D(TileSize);
        Color w = Color.white;

        // Tail first, so the head blends over it rather than the other way round.
        c.Tri(new Vector2(-0.92f, 0f), new Vector2(0.10f, 0.24f), new Vector2(0.10f, -0.24f),
            new Color(1f, 1f, 1f, 0.42f));
        c.Tri(new Vector2(-0.58f, 0f), new Vector2(0.20f, 0.20f), new Vector2(0.20f, -0.20f),
            new Color(1f, 1f, 1f, 0.62f));

        c.Ellipse(0.30f, 0f, 0.44f, 0.38f, new Color(1f, 1f, 1f, 0.85f));
        c.Ellipse(0.38f, 0f, 0.24f, 0.22f, w);

        return Encode(name, TileSize, c.Pixels, TileSize);
    }

    /// <summary>
    /// The reticle on the tile an order is aimed at.
    ///
    /// Four arms with the middle left open, rather than a solid X. You are usually aiming at a tile
    /// somebody is standing on, and a stroke across a fighter's face hides the one thing you were
    /// looking at the tile to check. The gap also stops it reading as a glyph - a filled cross is a
    /// symbol, an open one is a sight.
    ///
    /// Diagonal rather than upright on purpose: <c>icon_move</c> is a four-way arrow on the
    /// vertical and horizontal, and the two sit within a tile of each other while aiming a move.
    /// </summary>
    static Sprite PaintAimCross(string name)
    {
        var c = new Canvas2D(TileSize);
        Color w = Color.white;

        const float inner = 0.30f;
        const float outer = 0.86f;
        const float arm = 0.075f;

        c.Capsule(-outer, -outer, -inner, -inner, arm, w);
        c.Capsule(inner, inner, outer, outer, arm, w);
        c.Capsule(-outer, outer, -inner, inner, arm, w);
        c.Capsule(inner, -inner, outer, -outer, arm, w);

        return Encode(name, TileSize, c.Pixels, TileSize);
    }

    /// <summary>
    /// The veil that goes between a painted backdrop and the interface on top of it.
    ///
    /// The backdrops are painterly and the UI is flat vector - the same collision that sank an
    /// earlier art pass. What makes the two sit together is pushing the painting back until it reads
    /// as atmosphere rather than as artwork competing for attention, and that is all this does:
    /// darken everything, and darken the edges harder than the middle so the corners the panels sit
    /// in are guaranteed contrast while the centre of the image still shows through.
    ///
    /// White with baked alpha, so the scene can tint it toward whatever the backdrop needs.
    /// </summary>
    static Sprite PaintScrim(string name)
    {
        return Paint(name, 64, 64, (u, v, step) =>
        {
            // Distance from centre on the diagonal, 0 in the middle and 1 at the corners.
            float falloff = Mathf.Clamp01(new Vector2(u, v).magnitude / 1.414f);
            float alpha = Mathf.Lerp(0.58f, 0.92f, Mathf.SmoothStep(0f, 1f, falloff));
            return new Color(1f, 1f, 1f, alpha);
        });
    }

    /// <summary>
    /// The 9-sliced frame pair every panel and button is built from: a cut-corner plate and a
    /// matching rim, kept separate so each can be tinted independently.
    ///
    /// One rim and nothing else, on purpose. The frame this replaced had a second rule set in from
    /// the first and a stud in each corner, which read as riveted plate and cost 16px of every
    /// edge - on a 34px button that left 15px of clear height for a caption that wanted 21, and
    /// every label and icon in the game ended up sitting on the decoration. Its corner blocks were
    /// 29px too, taller than half of any button, so Unity squashed them to fit and no two buttons
    /// had quite the same corners. Whatever dresses a frame up from here goes outside its rect,
    /// never inside: what is inside belongs to the content.
    /// </summary>
    static void PaintFrames()
    {
        // 100, not 48, and the pixels-per-unit that Encode derives from it lands on 100 to match.
        //
        // A uGUI Image scales a sprite by canvas.referencePixelsPerUnit / sprite.pixelsPerUnit. The
        // canvas uses Unity's default 100, so the old 48px frames at 48ppu were blown up x2.083 and
        // filtered on the way - a 14px corner smeared across 29 screen pixels, which is exactly how
        // blurry they looked. Authoring at the size they are actually drawn makes that ratio 1, and
        // makes one canvas pixel a round 0.02 in the normalised -1..1 coordinates below.
        const int size = 100;
        const float px = 2f / size;

        // The plate stops 2px short of its rect, which is about where the old frame's edge fell on
        // a button, so nothing laid out against the old frames has moved. The rim is the next 2px:
        // content is clear of the frame 4px in from the rect, on every side, at every size.
        const float inset = 2f * px;
        const float rim = 2f * px;

        // Corners cut at 45 degrees, like plate with its points knocked off. A cut takes only the
        // corner triangle, which a caption or an icon never reaches - a round corner of the same
        // presence needs a radius that eats into the row beside it.
        const float cut = 7f * px;

        // Everything a corner holds ends 10px in, so 12 keeps the 9-slice stretching flat spans
        // only - and two of them fit in anything 24px or taller, which is every button there is.
        const float slice = 12f;

        Vector2[] plate = CutCornerBox(0f, 0f, 1f - inset, 1f - inset, cut, cut);

        // Lit from above, like everything else in the game. The panel reads as a carved slab rather
        // than a flat chip - but only within the border bands, see BevelBands.
        var fill = new Canvas2D(size);
        fill.Polygon(plate, Color.white);
        Encode("ui_frame_fill", size, BevelBands(fill.Pixels, size, (int)slice, 0.11f, 0.13f), size, slice);

        // The rim takes the same light, harder: a single rule of one flat colour reads as a
        // wireframe drawn round the panel, and a bright top over a dark foot reads as its edge.
        var edge = new Canvas2D(size);
        edge.PolygonRim(plate, rim, Color.white);
        Encode("ui_frame_edge", size, BevelBands(edge.Pixels, size, (int)slice, 0.10f, 0.24f), size, slice);

        // The title strip's rect sits 3px inside the panel's, and the strip has to meet the inside
        // of the rim exactly: 1px in from its own rect, with its top corners cut along the rim's
        // inner edge. That edge is the plate's cut moved the rim's width along the diagonal, which
        // measured from the strip's own corner is a shorter cut, by the rim's width times
        // (2 - sqrt 2). Its bottom edge stays square where the divider meets it, so the strip runs
        // off the foot of the canvas and is sliced with almost no bottom border.
        const float headerInset = inset + rim - 3f * px;
        float headerCut = cut - rim * (2f - Mathf.Sqrt(2f));

        var header = new Canvas2D(size);
        header.Polygon(CutCornerBox(0f, -1f, 1f - headerInset, 2f - headerInset, headerCut, 0f), Color.white);
        Encode("ui_frame_header", size, header.Pixels, size, new Vector4(slice, 4f, slice, slice));
    }

    /// <summary>
    /// A box with its corners cut at 45 degrees, as a polygon. The top pair and the bottom pair
    /// are cut separately, because the title strip is cut along its top and square along its foot.
    /// </summary>
    static Vector2[] CutCornerBox(float cx, float cy, float hw, float hh, float topCut, float bottomCut)
    {
        float left = cx - hw, right = cx + hw, top = cy + hh, bottom = cy - hh;

        // A square corner is one point, not two sharing a spot: the distance field divides by the
        // length of every edge, and an edge of no length turns the whole sprite into NaN.
        if (bottomCut <= 0f)
        {
            return new[]
            {
                new Vector2(left + topCut, top), new Vector2(right - topCut, top),
                new Vector2(right, top - topCut), new Vector2(right, bottom),
                new Vector2(left, bottom), new Vector2(left, top - topCut),
            };
        }

        return new[]
        {
            new Vector2(left + topCut, top), new Vector2(right - topCut, top),
            new Vector2(right, top - topCut), new Vector2(right, bottom + bottomCut),
            new Vector2(right - bottomCut, bottom), new Vector2(left + bottomCut, bottom),
            new Vector2(left, bottom + bottomCut), new Vector2(left, top - topCut),
        };
    }

    /// <summary>
    /// Lights the top edge and darkens the bottom one, confined to the 9-slice border bands.
    ///
    /// A gradient across the whole sprite would be wrong here: Unity stretches the middle rows to
    /// fill the panel, so any variation between the bands is smeared into a streak. Everything
    /// between them therefore has to stay flat, and the shading lives only in the top and bottom
    /// <paramref name="slice"/> rows, easing to the flat middle value where they meet it.
    ///
    /// RGB is scaled rather than alpha, so the bevel survives the per-panel tint the Image applies.
    /// </summary>
    static Color[] BevelBands(Color[] pixels, int size, int slice, float topLift, float bottomDrop)
    {
        var result = new Color[pixels.Length];
        float middle = 1f - topLift * 0.35f;   // the flat value the two bands ease into

        for (int y = 0; y < size; y++)
        {
            float factor;
            if (y >= size - slice)
            {
                // Top band: brightest at the very edge, easing down to the middle value.
                float t = (y - (size - slice)) / (float)(slice - 1);
                factor = Mathf.Lerp(middle, middle + topLift, Mathf.SmoothStep(0f, 1f, t));
            }
            else if (y < slice)
            {
                // Bottom band: darkest at the very edge, easing up to the middle value.
                float t = y / (float)(slice - 1);
                factor = Mathf.Lerp(middle - bottomDrop, middle, Mathf.SmoothStep(0f, 1f, t));
            }
            else
            {
                factor = middle;
            }

            for (int x = 0; x < size; x++)
            {
                int i = y * size + x;
                Color c = pixels[i];
                result[i] = new Color(c.r * factor, c.g * factor, c.b * factor, c.a);
            }
        }
        return result;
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
        return Encode(name, size, pixels, pixelsPerUnit,
            slice > 0f ? new Vector4(slice, slice, slice, slice) : Vector4.zero);
    }

    /// <summary>Border order is Unity's: left, bottom, right, top.</summary>
    static Sprite Encode(string name, int size, Color[] pixels, int pixelsPerUnit, Vector4 border)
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
        // A non-zero border makes this a 9-sliced sprite, so panels keep crisp corners at any size.
        if (border != Vector4.zero) importer.spriteBorder = border;
        importer.SaveAndReimport();

        return AssetDatabase.LoadAssetAtPath<Sprite>(path);
    }

    /// <summary>
    /// Enforces the import settings on the hand-authored skill art dropped into Assets/Art/Skills.
    /// These PNGs are never painted - they are source art - so this only corrects how they import.
    /// </summary>
    /// <summary>
    /// Enforces import settings on the hand-drawn skill art. The folder is scanned rather than
    /// listed: dropping a new illustration in and pointing a SkillDef at it should not also require
    /// editing this file, which is exactly what the old hardcoded list demanded.
    /// </summary>
    static void ImportSkillArt()
    {
        string[] files = Directory.GetFiles(SkillDir, "*.png");
        if (files.Length == 0) Debug.LogWarning("No skill art in " + SkillDir + ".");

        for (int i = 0; i < files.Length; i++)
        {
            string path = files[i].Replace('\\', '/');

            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            if (importer == null) continue;

            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.maxTextureSize = 256;   // shown at ~50px; 512 is wasted download
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            importer.SaveAndReimport();
        }
    }

    /// <summary>
    /// Same idea as <see cref="ImportSkillArt"/> for the menu backdrops in Assets/Art/Backgrounds.
    ///
    /// These are the only textures in the project that are not sprites-on-a-grid: they fill the
    /// screen, so they want the full 2048 rather than the 256 the skill icons get, and bilinear
    /// filtering because they are always drawn scaled up. Whatever is in the folder gets the
    /// treatment - the file list is not hard-coded, so dropping another backdrop in is enough.
    /// </summary>
    static void ImportBackgrounds()
    {
        if (!AssetDatabase.IsValidFolder(BackgroundDir)) return;

        string[] guids = AssetDatabase.FindAssets("t:Texture2D", new[] { BackgroundDir });
        if (guids.Length == 0)
        {
            Debug.LogWarning("No backdrops in " + BackgroundDir + " - the menus will fall back to flat colour.");
            return;
        }

        for (int i = 0; i < guids.Length; i++)
        {
            string path = AssetDatabase.GUIDToAssetPath(guids[i]);
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null) continue;

            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.maxTextureSize = 2048;
            importer.mipmapEnabled = false;
            importer.filterMode = FilterMode.Bilinear;
            importer.alphaIsTransparency = false;

            // High quality rather than the default. A dark painterly gradient is the worst case for
            // BC1, which quantises each 4x4 block to two endpoints, and these are the only textures
            // that get stretched across the whole display - the one place banding would show.
            //
            // It will not rescue a weak source. hall.png is 888x500 but already blocky at 1:1, so it
            // looks blocky on screen no matter what this is set to; the detail is not in the file.
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.SaveAndReimport();
        }
    }

    static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        int split = path.LastIndexOf('/');
        AssetDatabase.CreateFolder(path.Substring(0, split), path.Substring(split + 1));
    }
}
