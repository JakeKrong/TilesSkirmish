using System.Collections.Generic;
using UnityEngine;

namespace TilesSkirmish
{
    /// <summary>Draws the board, the fog, the zone and everyone standing on it.</summary>
    public class BattleView : MonoBehaviour
    {
        public Sprite[] terrainSprites;   // indexed by TerrainType
        public Sprite highlightSprite;
        public Sprite markerSprite;
        public Sprite hitSprite;
        public float tileSize = 1f;

        [Header("Effects")]
        public Sprite slashSprite;
        public Sprite arrowSprite;
        public Sprite burstSprite;
        public Sprite puffSprite;
        public Sprite wardSprite;

        [Tooltip("Wide blade arc for a cleaving attack. Swept through the tiles the blow lands on.")]
        public Sprite cleaveSprite;

        [Tooltip("Strokes of lightning, drawn top to bottom and stood on the tile they strike. "
                 + "Flashed in turn, so the channel changes shape between flashes.")]
        public Sprite[] lightningSprites;

        [Tooltip("Strokes of a beam's discharge, authored top to bottom like the lightning above "
                 + "and rotated onto the line it is drawn along. Painted in colour rather than "
                 + "tinted at draw time: this one needs a near-black rim and a bright core at once, "
                 + "and a multiply gives you one or the other.")]
        public Sprite[] eldritchSprites;

        [Tooltip("Colour of what a beam leaves on each tile it crossed. Only the afterglow reads "
                 + "this - the strokes carry their own colour.")]
        public Color eldritchTint = new Color(0.35f, 0.85f, 0.32f, 1f);

        [Tooltip("The blade swung by a beam whose Look is Sweep. Drawn grip-at-centre pointing "
                 + "right, so the view can anchor it on the caster and rotate it about the hand.")]
        public Sprite sweepSprite;

        [Tooltip("The crackle a Bolt is gathered as on the caster's staff. Not the class's "
                 + "projectile: what is wound up is the stroke that falls, not something thrown.")]
        public Sprite sparkSprite;

        [Tooltip("Scouting bird, one frame per wingbeat position. Cycled 0-1-2-1.")]
        public Sprite[] birdSprites;

        [Tooltip("Wingbeats per second. One beat is the whole 0-1-2-1 cycle, not one frame of it.")]
        public float birdFlapRate = 2.2f;

        [Tooltip("How far above its tile the bird is drawn, as a fraction of a tile.")]
        [Range(0f, 0.8f)] public float birdAltitude = 0.34f;

        /// <summary>Playback beat over which a newly cast bird crosses to its tile.</summary>
        const float BirdLaunchAt = 0.08f;
        const float BirdLandsAt = 0.68f;

        [Header("Field")]
        [Tooltip("A soft disc of light with no edge. Laid under the relic, behind a flame, over the " +
                 "mist as haze - anything that is lit rather than outlined.")]
        public Sprite glowSprite;

        [Tooltip("One tongue of flame, white. Burning ground lays it down twice per tongue: wide " +
                 "in the outer colour, narrow in the inner.")]
        public Sprite flameSprite;

        [Tooltip("The relic. Painted in its own gold rather than tinted - it is nobody's.")]
        public Sprite relicSprite;

        [Tooltip("The light a relic stands in, and the colour of the number counting it down.")]
        public Color relicLight = new Color(1f, 0.93f, 0.70f, 1f);

        [Tooltip("How solid the cup is drawn while ending the turn on its tile would not yet lift " +
                 "it. Low enough to read as not there yet beside the solid one it becomes.")]
        [Range(0f, 1f)] public float relicUnripeAlpha = 0.24f;

        [Tooltip("How much of its light a relic stands in until then, as a fraction of the full pool.")]
        [Range(0f, 1f)] public float relicUnripeLight = 0.3f;

        [Tooltip("The most a bank of haze over the mist is ever drawn at. It is weather on dead " +
                 "ground, and has to stay quieter than anything happening on live ground.")]
        [Range(0f, 0.3f)] public float mistHazeAlpha = 0.10f;

        public Color fireOuter = new Color(1f, 0.42f, 0.10f, 0.90f);
        public Color fireInner = new Color(1f, 0.86f, 0.38f, 0.95f);

        [Tooltip("A wash over every tile, by battlefield - indexed by MapTheme. Kept close to " +
                 "white: it is there so the Fens and the Deepwood do not open on the same " +
                 "picture, not to repaint the terrain.")]
        public Color[] themeTints =
        {
            Color.white,
            new Color(0.84f, 0.96f, 0.86f),
            new Color(0.86f, 0.95f, 1.00f),
            new Color(1.00f, 0.94f, 0.86f),
            new Color(0.92f, 0.93f, 1.00f),
        };

        [Tooltip("What a fighter is flushed with for the instant a blow lands on them.")]
        public Color struckTint = new Color(1f, 0.40f, 0.36f, 1f);

        [Header("Fog and zone")]
        public Color fogUnseen = new Color(0.05f, 0.06f, 0.09f);

        [Tooltip("The rim drawn round the world's edge. Unscouted ground is all but the colour of the " +
                 "void past the board, so without it the last row of fog ran into nothing and there " +
                 "was no telling where the world stopped.")]
        public Color worldRimColor = new Color(0.62f, 0.65f, 0.75f, 0.55f);
        public Color exploredTint = new Color(0.42f, 0.44f, 0.50f);
        public Color outsideZoneTint = new Color(0.85f, 0.35f, 0.38f);

        [Tooltip("How far ground the mist has taken is pulled towards the tint. 0 leaves the tile alone, " +
                 "1 replaces it outright.")]
        [Range(0f, 1f)] public float outsideZoneStrength = 0.85f;

        [Tooltip("How far dead ground is burned down on top of the tint. Lower is darker.")]
        public Vector2 outsideZoneBurn = new Vector2(0.42f, 0.62f);

        [Tooltip("Blinking outline on safe ground the next shrink will swallow. Only shown on the turn " +
                 "before it goes - the one warning the board gives.")]
        public Color zoneDoomedColor = new Color(1f, 0.32f, 0.28f, 0.9f);

        [Header("Targeting")]
        public Color moveHighlight = new Color(0.42f, 0.82f, 0.95f, 0.50f);
        public Color attackHighlight = new Color(0.95f, 0.42f, 0.38f, 0.50f);
        public Color skillHighlight = new Color(0.78f, 0.52f, 0.95f, 0.50f);
        public Color confirmedHighlight = new Color(1f, 0.88f, 0.40f, 0.85f);
        public Color cursorColor = new Color(1f, 1f, 1f, 0.95f);

        [Tooltip("Reach of a skill being hovered over in the unit panel. Dimmer than a live aim.")]
        public Color previewHighlight = new Color(0.78f, 0.52f, 0.95f, 0.22f);
        public Color hoverColor = new Color(1f, 1f, 1f, 0.28f);

        [Tooltip("The line round the ground your own scouting bird is watching. Faint, and the gold " +
                 "of the bird's own ring - it says where the sight comes from, not where to aim.")]
        public Color birdWatchColor = new Color(1f, 0.85f, 0.30f, 0.30f);

        [Tooltip("The line round the ground a Wayward Bolt lit, while its light lasts. The bolt's " +
                 "purple, and fainter than the bird's: it is there for a turn.")]
        public Color boltLightColor = new Color(0.74f, 0.56f, 1f, 0.24f);

        // The three below are ui_highlight's own measurements - its stroke, how far that sits in
        // from the tile's edge, and the turn of its corner - so the line round the patch is the
        // tile highlight with the sides between watched tiles left out, not a second kind of line.
        [Tooltip("How thick that line is, as a fraction of a tile. The tile highlight's stroke.")]
        [Range(0.02f, 0.12f)] public float birdWatchWidth = 0.075f;

        [Tooltip("How far inside the watched tiles the line runs, as a fraction of a tile.")]
        [Range(0f, 0.2f)] public float birdWatchInset = 0.0625f;

        [Tooltip("How far each corner of that line is rounded off, as a fraction of a tile.")]
        [Range(0f, 0.4f)] public float birdWatchRound = 0.14f;

        [Tooltip("How far the blast footprint's colour is lifted toward white. It sits on tiles the " +
                 "range highlight has already outlined, so it has to read as brighter, not fainter - " +
                 "and no further than this, or it is the white of the aimed tile in its middle.")]
        [Range(0f, 1f)] public float blastPreviewLift = 0.25f;

        [Tooltip("Multiplier on the range highlight's opacity for the blast footprint.")]
        [Range(1f, 2f)] public float blastPreviewBoost = 1.7f;

        [Header("Aim line")]
        [Tooltip("One dash of the line from your fighter to the tile being aimed at. Soft-edged and " +
                 "slightly rounded, stretched into the dash's shape by aimDashLength and aimLineWidth.")]
        public Sprite aimLineSprite;

        [Tooltip("Reticle on the tile being aimed at. An open cross, so a fighter standing there " +
                 "still reads through it.")]
        public Sprite aimCrossSprite;

        [Tooltip("Fallback glyphs for the badge in the aimed tile's bottom-right, indexed by " +
                 "OrderType - slot 0 (Wait) is left empty. A skill with its own Icon uses that " +
                 "instead, so the two skill slots here only matter for one that has none.")]
        public Sprite[] orderIcons;

        [Tooltip("Thickness of the aim line, as a fraction of a tile.")]
        [Range(0.02f, 0.3f)] public float aimLineWidth = 0.07f;

        [Tooltip("Length of one dash, as a fraction of a tile.")]
        [Range(0.05f, 0.6f)] public float aimDashLength = 0.16f;

        [Tooltip("Gap between dashes, as a fraction of a tile.")]
        [Range(0.05f, 0.6f)] public float aimDashGap = 0.13f;

        [Tooltip("Opacity of the dashes. They are white, so this is the only thing keeping them " +
                 "from shouting over the board.")]
        [Range(0.1f, 1f)] public float aimLineAlpha = 0.4f;

        [Tooltip("Size of the reticle on the aimed tile, as a fraction of a tile.")]
        [Range(0.2f, 1.2f)] public float aimCrossScale = 0.56f;

        [Tooltip("Length of each stroke of the cross marking where a blocked shot stops, as a " +
                 "fraction of a tile. Built from the same dash sprite, so it reads as the line " +
                 "ending rather than as a new kind of mark.")]
        [Range(0.05f, 0.6f)] public float aimBlockScale = 0.24f;

        [Tooltip("Size of the order or skill glyph badged into the aimed tile's corner, as a fraction " +
                 "of a tile. Big enough to tell two of a class's skills apart at a glance.")]
        [Range(0.1f, 1f)] public float aimIconScale = 0.64f;

        [Tooltip("How far out from the middle of the aimed tile the two badges sit, as a fraction " +
                 "of a tile. One diagonal offset drives both, so they stay a matched pair.")]
        [Range(0f, 1f)] public float aimBadgeOffset = 0.42f;

        [Tooltip("Font for the cover figure badged into the aimed tile's top-right corner.")]
        public TMPro.TMP_FontAsset aimFont;

        [Tooltip("Size of the cover figure. World-space text, so this is a transform scale rather " +
                 "than a point size - raise it until the number reads at a glance.")]
        [Range(0.05f, 0.6f)] public float aimLabelScale = 0.31f;

        /// <summary>Made on demand by EnsureAimCover and kept, the way the overlay pool is.</summary>
        TMPro.TextMeshPro aimLabel;

        [Header("Health pop-ups")]
        [Tooltip("How long a damage or healing figure stays up, in seconds. Real time rather than a slice of " +
                 "the playback beat, so it outlives the turn's animation and is still readable " +
                 "once the next planning window opens.")]
        [Range(0.3f, 3f)] public float popupSeconds = 1.4f;

        [Tooltip("Size of the figure. World-space text, like the cover badge, so a transform scale.")]
        [Range(0.1f, 0.8f)] public float popupScale = 0.5f;

        [Tooltip("How far it drifts up while fading, in tiles.")]
        [Range(0f, 1.5f)] public float popupRise = 0.55f;

        /// <summary>A figure's layer: over the units at 10 and the aim marks at 12.</summary>
        const int PopupOrder = 13;

        /// <summary>One label per figure on screen, made on demand and kept, like the overlay pool.</summary>
        readonly List<TMPro.TextMeshPro> popupLabels = new List<TMPro.TextMeshPro>();

        struct Popup
        {
            public Vector3 At;
            public int Amount;
        }

        readonly List<Popup> popups = new List<Popup>();

        /// <summary>The turn's damage array the current figures came from, so each turn pops once.</summary>
        int[] poppedFrom;
        float poppedAt = -1f;

        /// <summary>
        /// Sorting layer for the reticle and its two badges. Above the units, which sit at 10:
        /// a fighter standing on the tile you are aiming at is the normal case, not the exception,
        /// and an aiming mark it can hide is no mark at all.
        /// </summary>
        const int AimOrder = 12;

        [Header("Playback")]
        public float lungeDistance = 0.42f;
        public float hitFlashStart = 0.42f;

        [Tooltip("How far a guard punches its shield out at whoever struck it, in tiles. Short, " +
                 "because the parry pose already holds the shield a third of a tile out and the " +
                 "striker is leaning in by lungeDistance from the next tile over: at a quarter of " +
                 "a tile the shield was drawn over the striker's whole body instead of against it.")]
        [Range(0f, 0.5f)] public float parryReach = 0.14f;

        [Tooltip("How far past their own tile a striker is thrown when a guard turns the blow " +
                 "back, as a fraction of lungeDistance. The answer to the lunge that provoked it: " +
                 "they came in by their own choice and go back by the shield's.")]
        [Range(0f, 1f)] public float rebuffRecoil = 0.35f;

        [Tooltip("How far a fighter who loses a contested tile gets before being thrown off it, as " +
                 "a fraction of the way there. Just over half, which puts him a foot onto the tile " +
                 "and shoulder to shoulder with the winner: a loser who stops short never looks like " +
                 "he was touched, and one who goes further is drawn on top of the winner rather " +
                 "than against him.")]
        [Range(0.2f, 0.9f)] public float shoveReach = 0.52f;

        [Tooltip("How far past his own tile the loser is thrown, in tiles, before stepping back onto " +
                 "it. This is the whole difference between being shoved off and thinking better of it.")]
        [Range(0f, 0.5f)] public float shoveRecoil = 0.2f;

        [Tooltip("Share of the beat after the collision spent being thrown back, the rest recovering. " +
                 "The throw is the fast half, so most of it wants to be over early.")]
        [Range(0.3f, 0.95f)] public float shoveThrow = 0.72f;

        [Tooltip("How far a fighter turned back at an occupied tile leans towards it before " +
                 "returning, as a fraction of the way there. Deliberately far short of shoveReach: " +
                 "nobody put a foot on this tile and nobody was touched, so it reads as a step " +
                 "checked rather than a collision.")]
        [Range(0.05f, 0.45f)] public float balkReach = 0.22f;

        [Header("Concealment")]
        [Tooltip("Opacity of a unit standing in the woods. Cover is worth 30% there and the tile " +
                 "blocks line of sight, but nothing on the board said so until you opened the " +
                 "inspector. 1 turns the effect off.")]
        [Range(0.2f, 1f)] public float concealedAlpha = 0.55f;

        [Tooltip("Opacity of your own unit while it is hidden. Only you ever see it - to everyone " +
                 "else it is not drawn at all - so this is the cue that you are unseen.")]
        [Range(0.1f, 1f)] public float vanishedAlpha = 0.42f;

        int width, height;
        SpriteRenderer[] tiles;
        readonly List<SpriteRenderer> overlays = new List<SpriteRenderer>();
        readonly List<SpriteRenderer> units = new List<SpriteRenderer>();
        readonly List<SpriteRenderer> rings = new List<SpriteRenderer>();

        /// <summary>
        /// The stored facing, or right for a unit the view has not drawn yet. Effects are rendered
        /// before the figures within a frame, so on the first frame of a match there is nothing
        /// stored to read - and for one frame after a turn arrives, what is stored is last turn's.
        /// A sixtieth of a second on the wrong side is not worth a second pass over the units.
        /// </summary>
        float FacingOf(int index)
        {
            return index >= 0 && index < facings.Count ? facings[index] : 1f;
        }

        /// <summary>
        /// Which way each figure is turned, -1 or +1, held between turns.
        ///
        /// The only thing the view remembers about a unit rather than reading off the match. It has
        /// to be remembered: the turn payload carries the turn being played and nothing before it,
        /// so a unit that struck west three turns ago and has waited since has no direction left in
        /// the state to derive one from. Purely cosmetic, and it starts every figure facing right,
        /// so a client that joins late simply agrees a little later.
        /// </summary>
        readonly List<float> facings = new List<float>();
        Transform overlayRoot, unitRoot;

        /// <summary>
        /// Lays the board out, reusing the renderers already on it.
        ///
        /// This used to destroy every tile and build a fresh set. Destroy is deferred to the end of
        /// the frame, so the discarded board stayed alive and visible alongside its replacement -
        /// two full sets of sprites at identical positions and the same sorting order, with no
        /// stable tie-break between them. A client that received match state mid-session, which is
        /// what happens when you join a room someone is already hosting, drew both boards for that
        /// frame and the screen jittered. Reusing the renderers means there is only ever one board.
        /// </summary>
        public void BuildMap(BattleMap map)
        {
            width = map.Width;
            height = map.Height;

            // A new match, so nobody has been turned by anything yet.
            for (int i = 0; i < facings.Count; i++) facings[i] = 1f;

            var tileRoot = EnsureChild("Tiles");

            if (tiles == null || tiles.Length != map.CellCount)
            {
                var replacement = new SpriteRenderer[map.CellCount];
                int carried = tiles == null ? 0 : Mathf.Min(tiles.Length, map.CellCount);

                for (int i = 0; i < carried; i++) replacement[i] = tiles[i];
                for (int i = carried; i < map.CellCount; i++) replacement[i] = NewTile(tileRoot, i);

                // Destroy is deferred, so a surplus tile would keep drawing at its old position for
                // the rest of the frame. Switch it off first and it leaves immediately.
                if (tiles != null)
                {
                    for (int i = map.CellCount; i < tiles.Length; i++)
                    {
                        if (tiles[i] == null) continue;
                        tiles[i].enabled = false;
                        Destroy(tiles[i].gameObject);
                    }
                }

                tiles = replacement;
            }

            for (int cell = 0; cell < map.CellCount; cell++)
            {
                SpriteRenderer sr = tiles[cell];
                sr.transform.position = CellToWorld(cell);
                sr.transform.localScale = Vector3.one * tileSize;
                sr.sprite = SpriteFor(map.At(cell));
                sr.color = Color.white;
                sr.enabled = true;
            }

            overlayRoot = EnsureChild("Overlays");
            unitRoot = EnsureChild("Units");
            DrawWorldRim();
        }

        // In tiles: the rim's thickness, and the gap it keeps from the outermost tiles - about the
        // gap the tiles keep from each other, so it reads as the board's edge, not one more tile.
        const float RimThickness = 0.06f;
        const float RimGap = 0.06f;

        static Sprite rimSprite;

        /// <summary>A plain white square one unit across, so a bar's scale is its size.</summary>
        static Sprite BarSprite
        {
            get
            {
                if (rimSprite == null)
                    rimSprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0f, 0f, 4f, 4f), new Vector2(0.5f, 0.5f), 4f);
                return rimSprite;
            }
        }

        Transform worldRim;

        /// <summary>
        /// A thin line round the whole board. The board's size is no secret, so unlike almost
        /// everything else drawn here it does not ask the fog.
        /// </summary>
        void DrawWorldRim()
        {
            Transform rim = worldRim = EnsureChild("WorldRim");
            float thick = RimThickness * tileSize;
            float halfW = width * tileSize * 0.5f + RimGap * tileSize + thick * 0.5f;
            float halfH = height * tileSize * 0.5f + RimGap * tileSize + thick * 0.5f;

            RimBar(rim, "Top", new Vector3(0f, halfH), new Vector2(halfW * 2f + thick, thick));
            RimBar(rim, "Bottom", new Vector3(0f, -halfH), new Vector2(halfW * 2f + thick, thick));
            RimBar(rim, "Left", new Vector3(-halfW, 0f), new Vector2(thick, halfH * 2f - thick));
            RimBar(rim, "Right", new Vector3(halfW, 0f), new Vector2(thick, halfH * 2f - thick));
        }

        void RimBar(Transform rim, string name, Vector3 at, Vector2 size)
        {
            Transform bar = rim.Find(name);
            if (bar == null)
            {
                bar = new GameObject(name).transform;
                bar.SetParent(rim, false);
                bar.gameObject.AddComponent<SpriteRenderer>();
            }

            var sr = bar.GetComponent<SpriteRenderer>();
            sr.sprite = BarSprite;
            sr.color = worldRimColor;
            sr.sortingOrder = 1;
            bar.localPosition = at;
            bar.localScale = new Vector3(size.x, size.y, 1f);
        }

        SpriteRenderer NewTile(Transform tileRoot, int cell)
        {
            var go = new GameObject("Tile " + cell);
            go.transform.SetParent(tileRoot, false);

            var sr = go.AddComponent<SpriteRenderer>();
            sr.sortingOrder = 0;
            return sr;
        }

        Transform EnsureChild(string name)
        {
            Transform existing = transform.Find(name);
            if (existing != null) return existing;

            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            return go.transform;
        }

        Sprite SpriteFor(TerrainType type)
        {
            if (terrainSprites == null || terrainSprites.Length == 0) return null;
            return terrainSprites[Mathf.Clamp((int)type, 0, terrainSprites.Length - 1)];
        }

        public Vector3 CellToWorld(int cell)
        {
            int x = cell % width, y = cell / width;
            return transform.TransformPoint(new Vector3(
                (x - (width - 1) * 0.5f) * tileSize,
                (y - (height - 1) * 0.5f) * tileSize, 0f));
        }

        public bool WorldToCell(Vector3 world, out int cell)
        {
            cell = -1;
            if (width <= 0) return false;

            Vector3 local = transform.InverseTransformPoint(world);
            int x = Mathf.FloorToInt(local.x / tileSize + width * 0.5f);
            int y = Mathf.FloorToInt(local.y / tileSize + height * 0.5f);
            if (x < 0 || y < 0 || x >= width || y >= height) return false;

            cell = y * width + x;
            return true;
        }

        public void Render(MatchController match, FogOfWar fog)
        {
            if (tiles == null || match.Map == null) return;

            // The rim says where the world stops for someone still finding their way round it.
            // Under the result screen it is a box drawn round a board nobody is playing on.
            bool inBattle = InBattle(match);
            if (worldRim != null && worldRim.gameObject.activeSelf != inBattle)
                worldRim.gameObject.SetActive(inBattle);

            RenderTiles(match, fog);
            RenderOverlays(match, fog);
            RenderUnits(match, fog);
            RenderHealthPopups(match, fog);
        }

        static bool InBattle(MatchController match)
        {
            return match.Phase == MatchPhase.Planning || match.Phase == MatchPhase.Resolving;
        }

        /// <summary>
        /// A figure over everyone whose health moved this turn, rising and fading: red for damage
        /// taken, green for health recovered by holding.
        ///
        /// Taken once, on the beat the blows land, and then left to play out in real time - so the
        /// figure holds its place and value even though the turn it came from has finished and the
        /// next planning window is open underneath it.
        ///
        /// Who gets a figure is the same question as who gets drawn: <see cref="Drawn"/>, asked at
        /// that instant. A number over a tile the viewer cannot see says someone is standing there
        /// as plainly as drawing them would, so a blow landing in the fog - or on a unit still
        /// hidden - pops nothing on this screen, though the log may still name it.
        /// </summary>
        void RenderHealthPopups(MatchController match, FogOfWar fog)
        {
            if (!InBattle(match) || aimFont == null)
            {
                popups.Clear();
                HidePopups(0);
                return;
            }

            int[] change = match.TurnHealthChange;
            if (match.Phase == MatchPhase.Resolving && change != null && !ReferenceEquals(change, poppedFrom)
                && match.BlowT >= hitFlashStart)
            {
                poppedFrom = change;
                poppedAt = Time.time;
                popups.Clear();

                for (int i = 0; i < match.Units.Count && i < change.Length; i++)
                {
                    if (change[i] == 0 || !Drawn(match, fog, i, true)) continue;
                    popups.Add(new Popup { At = CellToWorld(match.Units[i].Cell), Amount = change[i] });
                }

                // A relic lifted, as a second figure a little above the first rather than added
                // to it: a fighter hit for seven while lifting a
                // relic read "+1", which is true and says neither thing.
                int[] boons = match.TurnBoons;
                for (int i = 0; boons != null && i < match.Units.Count && i < boons.Length; i++)
                {
                    if (boons[i] <= 0 || !Drawn(match, fog, i, true)) continue;
                    popups.Add(new Popup
                    {
                        At = CellToWorld(match.Units[i].Cell) + new Vector3(0f, tileSize * 0.34f, 0f),
                        Amount = boons[i],
                    });
                }
            }

            float k = popupSeconds <= 0f ? 1f : (Time.time - poppedAt) / popupSeconds;
            if (poppedAt < 0f || k >= 1f)
            {
                HidePopups(0);
                return;
            }

            // Out fast and easing to a stop, then held solid for the first half before it fades, so
            // the number is still whole when the eye gets to it.
            float rise = 1f - Mathf.Pow(1f - k, 3f);
            float alpha = k < 0.5f ? 1f : 1f - (k - 0.5f) / 0.5f;
            float pop = k < 0.12f ? Mathf.Lerp(1.35f, 1f, k / 0.12f) : 1f;

            // Ink's colours, applied as the label's own rather than as markup: the fade has to reach
            // them, and a colour tag's alpha is not something the label's alpha reliably overrides.
            Color hurt = InkColour(Ink.Bad, alpha);
            Color mend = InkColour(Ink.Good, alpha);

            for (int i = 0; i < popups.Count; i++)
            {
                int amount = popups[i].Amount;
                TMPro.TextMeshPro label = EnsurePopup(i);
                label.gameObject.SetActive(true);
                label.text = amount < 0 ? amount.ToString() : "+" + amount;
                label.color = amount < 0 ? hurt : mend;
                label.transform.position = popups[i].At
                                           + new Vector3(0f, tileSize * (0.42f + popupRise * rise), 0f);
                label.transform.localScale = Vector3.one * popupScale * pop;
            }

            HidePopups(popups.Count);
        }

        static Color InkColour(string hex, float alpha)
        {
            Color colour;
            if (!ColorUtility.TryParseHtmlString(hex, out colour)) colour = Color.white;
            colour.a = alpha;
            return colour;
        }

        void HidePopups(int from)
        {
            for (int i = from; i < popupLabels.Count; i++)
                if (popupLabels[i] != null && popupLabels[i].gameObject.activeSelf)
                    popupLabels[i].gameObject.SetActive(false);
        }

        /// <summary>Styled like the cover badge - dilated face, dark rim - since it sits on the same busy ground.</summary>
        TMPro.TextMeshPro EnsurePopup(int index)
        {
            while (popupLabels.Count <= index)
            {
                var go = new GameObject("Damage " + popupLabels.Count, typeof(RectTransform));
                go.transform.SetParent(overlayRoot, false);

                var label = go.AddComponent<TMPro.TextMeshPro>();
                label.font = aimFont;
                label.fontSize = 12f;
                label.alignment = TMPro.TextAlignmentOptions.Center;
                label.textWrappingMode = TMPro.TextWrappingModes.NoWrap;
                label.raycastTarget = false;
                label.richText = false;
                label.fontStyle = TMPro.FontStyles.Bold;
                label.outlineWidth = 0.3f;
                label.outlineColor = new Color32(20, 12, 6, 255);
                label.fontMaterial.SetFloat(TMPro.ShaderUtilities.ID_FaceDilate, 0.3f);

                ((RectTransform)go.transform).sizeDelta = new Vector2(4f, 1.4f);

                var mesh = go.GetComponent<MeshRenderer>();
                if (mesh != null) mesh.sortingOrder = PopupOrder;

                popupLabels.Add(label);
            }
            return popupLabels[index];
        }

        void RenderTiles(MatchController match, FogOfWar fog)
        {
            // One breath shared by every dead tile, so the mist reads as a single moving field
            // rather than a per-tile shimmer.
            float breathe = 0.5f + 0.5f * Mathf.Sin(Time.time * 2.1f);
            float burn = Mathf.Lerp(outsideZoneBurn.x, outsideZoneBurn.y, breathe);

            // The battlefield's own wash. One colour for the whole board, so it reads as the light
            // the field is in rather than as a property of any tile.
            int theme = (int)match.Map.Theme;
            Color wash = themeTints != null && theme < themeTints.Length ? themeTints[theme] : Color.white;

            for (int cell = 0; cell < tiles.Length; cell++)
            {
                SpriteRenderer sr = tiles[cell];

                if (!fog.IsExplored(cell))
                {
                    sr.color = fogUnseen;
                    continue;
                }

                Color color = wash;
                if (!fog.IsVisible(cell)) color = exploredTint * wash;

                if (!match.IsInZone(cell))
                {
                    // Ground the mist has taken is not a tint any more. It is stained hard and then
                    // burned down, because standing there costs health every single turn and the
                    // board should never leave that in doubt.
                    color = Color.Lerp(color, outsideZoneTint, outsideZoneStrength);
                    color = new Color(color.r * burn, color.g * burn, color.b * burn, color.a);
                }

                sr.color = color;
            }
        }

        void RenderOverlays(MatchController match, FogOfWar fog)
        {
            int used = 0;

            RenderMist(match, fog, ref used);
            RenderFires(match, fog, ref used);
            RenderRelic(match, ref used);

            // Everything that is there to help give an order - the doomed band, the bird's patch,
            // ranges, the hover outline, the cursor, the aim line. Once the match is over there is
            // no order to give, and the mouse went on outlining tiles under the result screen.
            if (InBattle(match)) RenderAiming(match, fog, ref used);

            if (match.Phase == MatchPhase.Resolving && match.BlowT >= hitFlashStart)
            {
                float t = Mathf.InverseLerp(hitFlashStart, 1f, match.BlowT);
                float scale = 0.75f + 0.55f * Mathf.Sin(t * Mathf.PI);
                var flash = new Color(1f, 0.78f, 0.32f, 1f - t * 0.7f);

                for (int i = 0; i < match.HitCells.Count; i++)
                {
                    int cell = match.HitCells[i];
                    if (!fog.IsVisible(cell)) continue;
                    Paint(overlayRoot, hitSprite, ref used, cell, flash, 6, scale);
                }
            }

            RenderBirds(match, fog, ref used);
            RenderBirdFalls(match, fog, ref used);
            RenderEffects(match, fog, ref used);
            RenderUnveils(match, fog, ref used);
            RenderAftermath(match, fog, ref used);

            for (int i = used; i < overlays.Count; i++) overlays[i].enabled = false;
        }

        void RenderAiming(MatchController match, FogOfWar fog, ref int used)
        {
            aimedTileShown = false;

            RenderZone(match, fog, ref used);
            RenderBirdWatch(match, ref used);

            Color tint = HighlightColorFor(match.PendingType);

            // A global skill lights the whole board, and the ordinary wash at that size is a solid
            // sheet of colour rather than a range. Faded right down it still says "anywhere".
            SkillDef aiming = match.PendingSkill;
            if (aiming != null && aiming.Kind == SkillKind.Bolt) tint.a *= 0.22f;

            for (int i = 0; i < match.HighlightCells.Count; i++)
                Paint(overlayRoot, highlightSprite, ref used, match.HighlightCells[i], tint, 2, 1f);

            // The reach of a skill being hovered in the unit panel. Dimmer than a live aim, because
            // this is showing you what an ability could do, not what you are about to do.
            for (int i = 0; i < match.PreviewCells.Count; i++)
                Paint(overlayRoot, highlightSprite, ref used, match.PreviewCells[i],
                    previewHighlight, 2, 1f);

            RenderCleavePreview(match, ref used);
            RenderBlastPreview(match, fog, ref used);

            // A faint outline under the mouse, so hovering to inspect gives feedback even when
            // no order is being aimed.
            if (match.HoverCell >= 0 && match.HoverCell != match.CursorCell)
                Paint(overlayRoot, highlightSprite, ref used, match.HoverCell, hoverColor, 1, 1f);

            // The keyboard aiming cursor, pulsing so it reads apart from the range highlight. Only
            // once the keyboard has actually been used to aim - see MatchController.CursorShown.
            if (match.CursorShown && match.CursorCell >= 0 && match.Phase == MatchPhase.Planning)
            {
                float pulse = 1.02f + 0.07f * Mathf.Sin(Time.time * 6f);
                Paint(overlayRoot, highlightSprite, ref used, match.CursorCell, cursorColor, 4, pulse);
            }

            // The tile you actually committed to, so you can see your order while the clock runs.
            if (match.OrderLocked && match.Phase == MatchPhase.Planning && match.PendingType != OrderType.Wait)
                Paint(overlayRoot, highlightSprite, ref used, match.PendingTarget, confirmedHighlight, 3, 1f);

            RenderAim(match, fog, ref used);
        }

        /// <summary>
        /// The line from your fighter to the tile it is aimed at, the reticle on that tile, and the
        /// two badges in its corners.
        ///
        /// A wash of highlighted tiles says where you *could* aim; none of this says anything a
        /// careful player could not work out, and that is the point - at a five-second turn there is
        /// no time to work anything out. The line answers "which of these am I pointing at" without
        /// having to find a one-tile-brighter square in a field of them, and the badges answer "with
        /// what" and "for how much", which until now lived on a button and in a corner panel
        /// respectively - both of them a look away from the thing being looked at.
        ///
        /// The middle of the tile is left to the reticle alone. The glyph used to sit there at
        /// nearly half a tile across, on top of whoever was standing on it; corner badges keep the
        /// square itself readable, and reading the square is the whole reason you aimed at it.
        ///
        /// All of it is drawn from <see cref="MatchController.AimedCell"/>, which is empty unless
        /// the tile is a legal target - a line reaching ground you cannot actually hit would be a
        /// promise the rules do not keep.
        /// </summary>
        void RenderAim(MatchController match, FogOfWar fog, ref int used)
        {
            // The cover figure is a kept GameObject rather than a pooled overlay, so it is not
            // swept by the disable loop at the end of RenderOverlays - it has to be put away by
            // hand on every path that draws nothing. It was not, and so the last figure you aimed
            // at stayed on the board through the whole resolution and into the next turn.
            int cell = match.AimedCell;
            if (cell < 0) { HideAimCover(); return; }

            UnitState me = match.LocalUnit();
            if (me == null) { HideAimCover(); return; }

            Vector3 from = CellToWorld(me.Cell);
            Vector3 to = CellToWorld(cell);

            SkillDef pending = match.PendingSkill;

            // Nothing arrives along the ground for a blow that comes down from overhead, so there
            // is no line to draw. Drawing one would say the crag halfway there had something to do
            // with it, which is exactly what CoverRule.FromAbove says it did not.
            bool travels = pending == null || pending.Cover != CoverRule.FromAbove;

            // One walk answers both badges: what cover takes off the shot, and the tile it never
            // gets past. Two would eventually disagree, and then the line would stop on a tile the
            // figure beside it had not admitted was there.
            int stoppedAt;
            bool atLeast;
            int cover = AimCover(match, fog, me, cell, out stoppedAt, out atLeast);

            // A shot that dies halfway is drawn dying halfway. The line used to run the whole way
            // to the reticle whatever was in between, which promised the blow arrives - and the
            // figure saying "blocked" was the only thing contradicting it, in the corner of the
            // tile the shot never reaches. Aiming at the tile stays legal; the rules let you fire
            // into a crag, and this says what firing gets you.
            //
            // Nothing to cut when the blocker *is* the target: the line already ends there and the
            // reticle already marks it, so a cross on top of it would be the third mark on one tile.
            bool cutShort = stoppedAt >= 0 && stoppedAt != cell;
            Vector3 end = cutShort ? CellToWorld(stoppedAt) : to;

            if (aimLineSprite != null && travels)
            {
                Vector3 delta = end - from;
                float length = delta.magnitude;

                // Aiming your own tile is legal - Shadowstep and Hold both do it - and a zero-length
                // line has no direction to lay dashes along.
                if (length > 0.001f)
                {
                    // Dashes rather than one stretched quad. A solid bar between two tiles reads as
                    // a wall or a beam - something the board contains - where a dotted one reads as
                    // an annotation drawn over it. It also stays legible across the range wash,
                    // which a solid line of the same colour sinks into.
                    //
                    // White, and not the order's colour: the tint is already carrying "which order"
                    // across every highlighted tile and the badge on the target, and a third copy of
                    // it competes with the one cue that has to win, which is where the line ends.
                    Vector2 span = aimLineSprite.bounds.size;
                    Vector3 step = delta / length;
                    float angle = Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg;

                    float dash = tileSize * aimDashLength;
                    float pitch = dash + tileSize * aimDashGap;

                    var scale = new Vector2(
                        span.x > 0f ? dash / span.x : 1f,
                        span.y > 0f ? tileSize * aimLineWidth / span.y : 1f);

                    // Start half a gap in so the line leaves the fighter's own tile cleanly, and
                    // stop short of the target so the dashes point at the glyph rather than sitting
                    // under it.
                    var line = new Color(1f, 1f, 1f, Mathf.Clamp01(aimLineAlpha));
                    float travelled = tileSize * 0.42f;
                    float last = length - tileSize * 0.34f;

                    // Under the cursor pulse and the committed-order marker, over the range wash: it
                    // is a pointer at the highlights, not another one of them.
                    while (travelled < last)
                    {
                        PaintAt(overlayRoot, aimLineSprite, ref used,
                            from + step * (travelled + dash * 0.5f), line, 3, scale, angle);
                        travelled += pitch;
                    }
                }
            }

            // The cross on the tile that stops it, built from two dashes of the same sprite at right
            // angles - the line's own vocabulary, so it reads as the line ending rather than as a
            // new mark to learn. Brighter than the dashes because it is the one part of the line
            // that carries a verdict.
            //
            // At AimOrder, with the reticle, rather than down at 3 with the dashes: the tile that
            // stops a shot is often one somebody is standing in - ruins and a fighter come to a
            // hundred together - and a mark hidden behind them would be no mark at all.
            if (cutShort && aimLineSprite != null && travels)
            {
                Vector2 span = aimLineSprite.bounds.size;
                var stroke = new Vector2(
                    span.x > 0f ? tileSize * aimBlockScale / span.x : 1f,
                    span.y > 0f ? tileSize * aimLineWidth / span.y : 1f);

                var mark = new Color(1f, 1f, 1f, Mathf.Clamp01(aimLineAlpha * 1.8f));
                PaintAt(overlayRoot, aimLineSprite, ref used, end, mark, AimOrder, stroke, 45f);
                PaintAt(overlayRoot, aimLineSprite, ref used, end, mark, AimOrder, stroke, -45f);
            }

            // The reticle. White like the dashes, because the two are one mark: the line points and
            // the cross is where it stops.
            //
            // AimOrder is above the units, which the old centred glyph was not - it sat at 5 and
            // vanished behind anyone standing on the tile, which is most tiles worth aiming at.
            // The open middle is what makes that safe: the cross is over the fighter, but you can
            // still see the fighter through it.
            if (aimCrossSprite != null)
                PaintAt(overlayRoot, aimCrossSprite, ref used, to, new Color(1f, 1f, 1f, 0.95f),
                    AimOrder, tileSize * aimCrossScale, 0f);

            float badge = tileSize * aimBadgeOffset;

            Sprite icon = OrderIcon(match);
            if (icon != null)
            {
                // A skill's art is a picture and brings its own ground. An order's glyph is bare
                // white strokes, and on a tile outlined in the aim's white they run into it: the
                // Attack sword's blade lies along that tile's edge and was simply gone. There
                // the glyph takes the order's colour instead, which the outline no longer has.
                var ink = new Color(1f, 1f, 1f, 0.92f);
                if (aimedTileShown && (pending == null || pending.Icon == null))
                {
                    ink = HighlightColorFor(match.PendingType);
                    ink.a = 1f;
                }

                PaintAt(overlayRoot, icon, ref used, to + new Vector3(badge, -badge, 0f),
                    ink, AimOrder, FitBox(icon, tileSize * aimIconScale), 0f);
            }

            RenderAimCover(cover, atLeast, to + new Vector3(badge, badge, 0f));
        }

        /// <summary>
        /// What cover will take off this shot, badged into the aimed tile's top-right corner.
        ///
        /// This used to be a line in the tile inspector, which is a panel in the bottom-left corner -
        /// so reading what a shot would cost meant looking away from the shot to find out. Cover is a
        /// property of the *line* between two tiles rather than of either end, and the number belongs
        /// where that line lands.
        ///
        /// Red, through <see cref="Ink.Bad"/>: this is damage coming off your own blow, which is the
        /// same thing the log paints red when it comes off your health. The cover *trait* in the tile
        /// inspector stays amber, because there the same terrain is equally a thing to stand behind -
        /// it is only once you are pointing through it that it is unambiguously against you.
        ///
        /// **It only ever says what you lose, and it only appears when there is something to say.**
        /// A clear shot is left unannotated on purpose: a "-0%" over every tile you point at is noise
        /// that teaches you to stop reading the thing. A cover-piercing skill is unannotated for the
        /// same reason - "ignores cover" is a fact about the skill, true of every tile you could
        /// point it at, and repeating it on each one is a label that never varies. The skill's own
        /// entry in the unit panel says it once, where there is room to say it properly.
        ///
        /// A fully covered tile reads *"blocked"* rather than "-100%", and it is reachable now that
        /// targeting offers every tile in range - but only ever on ground you have already scouted.
        /// A crag you have never seen says nothing here and stops the shot when you fire it.
        /// </summary>
        /// <summary>
        /// What this aim meets on the way: the cover figure the player has earned the right to be
        /// told (-1 for "say nothing"), and in <paramref name="stoppedAt"/> the tile the shot dies
        /// on, or -1 if it gets there.
        ///
        /// Both come off the one walk, so the cross and the figure are the same claim drawn twice:
        /// the cross appears exactly when the badge reads *blocked*, on the tile that made it so.
        /// A blow that pierces cover is stopped by nothing, and one that falls from above crossed
        /// no ground to be stopped on.
        /// </summary>
        int AimCover(MatchController match, FogOfWar fog, UnitState me, int cell, out int stoppedAt,
            out bool atLeast)
        {
            stoppedAt = -1;
            atLeast = false;

            SkillDef skill = match.PendingSkill;
            bool damaging = match.PendingType == OrderType.Attack || (skill != null && skill.Damage > 0);
            if (!damaging || match.Map == null) return -1;

            bool fromAbove = skill != null && skill.Cover == CoverRule.FromAbove;
            int cover = KnownCover(match, fog, me.Cell, cell, fromAbove, out stoppedAt, out atLeast);

            // A cover-piercing blow used to report nothing at all, on the reasoning that nothing
            // stops it. That is only half true, and the half it got wrong is the half the player
            // needs: ignoring cover means piercing what shelters the *target*, not lobbing a
            // fireball through a mountain, and the resolver has always refused the throw outright
            // when the line to the centre reaches a hundred. So the badge said nothing, the cross
            // never appeared, and the Mage spent a four-turn cooldown on a crag he could see.
            //
            // It still owes no percentage - ruins take nothing off it - so everything below a
            // hundred is suppressed, and only the stop is reported.
            if (skill != null && skill.Cover == CoverRule.Ignored && cover < 100)
            {
                stoppedAt = -1;
                return -1;
            }

            return cover;
        }

        void RenderAimCover(int cover, bool atLeast, Vector3 at)
        {
            if (aimFont == null) { HideAimCover(); return; }
            if (cover <= 0) { HideAimCover(); return; }

            // Targeting offers tiles with a crag in the way, so this end of the scale is reachable.
            // "-100%" is arithmetic; "blocked" is what it means, and the difference matters at a
            // five-second turn. "+" when part of the line is unexplored: this much at least, and
            // whatever the unseen tiles add.
            string text = cover >= 100
                ? Ink.Loud(Ink.Cover, "blocked")
                : Ink.Loud(Ink.Cover, "-" + cover + "%" + (atLeast ? "+" : "") + " DMG");

            TMPro.TextMeshPro label = EnsureAimCover();
            label.gameObject.SetActive(true);
            // A dark plate behind the figure, because heavier strokes still share their colour
            // family with the range tint below them. The plate is contrast, not meaning, so it sits
            // outside Ink - the figure's colour is still what says "cover".
            label.text = "<mark=#140C06F0 padding=\"6,6,2,2\">" + text + "</mark>";
            label.transform.position = at;
            label.transform.localScale = Vector3.one * aimLabelScale;
        }

        /// <summary>
        /// The cover figure the player has actually earned the right to be told, or -1 for "say
        /// nothing". 100 means the shot is stopped.
        ///
        /// The figure is derived from terrain, so printing it over ground nobody has been to hands
        /// out the terrain for free - *"-50%"* on an unexplored tile says "ruins" as plainly as
        /// drawing them would. Wayward Bolt makes that unmissable, since it can be aimed at any tile
        /// on the map including ground the caster has never seen, but an ordinary shot has the same
        /// leak: its range reaches past its sight, and cover accumulates over tiles on the way that
        /// may be unexplored too. This is the fog rule, not a nicety - what the fog hides, hiding
        /// hides too, and a readout worked out from hidden tiles is a readout of hidden tiles.
        ///
        /// But it never needs the whole line to be known, because **what the seen tiles add up to
        /// is yours**. Cover only ever accumulates, so an unexplored tile can add to the total and
        /// never take from it: the explored tiles' sum is a floor the real figure cannot fall
        /// below, wherever along the line the gaps are. That floor is drawn with a "+"
        /// (<paramref name="atLeast"/>), and saying it owes the unexplored tiles nothing - the
        /// answer must not *depend* on hidden ground, not pretend hidden ground is absent. It used
        /// to give up at the first unexplored tile, which left an Archer looking at two woods on
        /// the way to the fog with no figure at all, as if the woods were not there.
        ///
        /// A floor of a hundred is a verdict: the shot is stopped whatever lies in the gaps.
        ///
        /// The walk is <see cref="BattleMap.LineBetween"/>, which is the same one
        /// <see cref="BattleMap.CoverBetween"/> sums, so the figure and the fog check cannot
        /// disagree about which tiles were involved. A blow from above sums one tile, so it asks
        /// about one.
        /// </summary>
        /// <paramref name="stoppedAt"/> takes the tile the total reached a hundred on, or -1. Over
        /// explored ground that is the one the shot dies against, the tile
        /// <see cref="BattleMap.BlockedAt"/> would pick when it is fired. Past a gap it is the
        /// furthest the shot can get - it may die sooner, on something the player has not seen,
        /// and they find that out by firing.
        int KnownCover(MatchController match, FogOfWar fog, int from, int to, bool fromAbove,
            out int stoppedAt, out bool atLeast)
        {
            stoppedAt = -1;
            atLeast = false;

            if (fromAbove)
            {
                if (fog != null && !fog.IsExplored(to)) return -1;
                return match.Map.CoverAt(to);
            }

            match.Map.LineBetween(from, to, coverLine);

            int total = 0;
            for (int i = 0; i < coverLine.Count; i++)
            {
                if (fog != null && !fog.IsExplored(coverLine[i])) { atLeast = true; continue; }

                total += match.Map.CoverAt(coverLine[i]);
                if (total >= 100) { stoppedAt = coverLine[i]; atLeast = false; return 100; }
            }

            return total;
        }

        /// <summary>The view's own list, so it never shares BattleMap's scratch mid-walk.</summary>
        readonly List<int> coverLine = new List<int>();

        void HideAimCover()
        {
            if (aimLabel != null && aimLabel.gameObject.activeSelf) aimLabel.gameObject.SetActive(false);
        }

        /// <summary>
        /// Made on demand and kept, the way the overlay pool is. World-space rather than a canvas
        /// element because it has to sit on a tile, and the camera is a fixed orthographic size, so
        /// it never needs to fight a projection to stay legible.
        /// </summary>
        TMPro.TextMeshPro EnsureAimCover()
        {
            if (aimLabel != null) return aimLabel;

            // RectTransform up front rather than trusting RequireComponent to upgrade the plain
            // Transform a bare GameObject starts with - the cast below is the kind of thing that
            // throws once, in a build, on somebody else's machine.
            var go = new GameObject("Aim cover", typeof(RectTransform));
            go.transform.SetParent(overlayRoot, false);

            aimLabel = go.AddComponent<TMPro.TextMeshPro>();
            aimLabel.font = aimFont;
            aimLabel.fontSize = 12f;
            aimLabel.alignment = TMPro.TextAlignmentOptions.Left;
            aimLabel.textWrappingMode = TMPro.TextWrappingModes.NoWrap;
            aimLabel.raycastTarget = false;

            // White base, so the Ink colour in the markup is what comes out - TMP multiplies the two.
            aimLabel.color = Color.white;

            // Markup bold alone was lost against busy terrain, and a thin rim was still lost against
            // the range tint, which is bright and sits on exactly the tiles this label annotates.
            // Dilating the face fattens the strokes themselves; the rim then separates them from
            // whatever is underneath. Setting either through the component makes TMP instance the
            // material, so neither spreads to every caption in that font.
            aimLabel.fontStyle = TMPro.FontStyles.Bold;
            aimLabel.outlineWidth = 0.3f;
            aimLabel.outlineColor = new Color32(20, 12, 6, 255);
            aimLabel.fontMaterial.SetFloat(TMPro.ShaderUtilities.ID_FaceDilate, 0.3f);

            // Pivot on the left edge so the transform position *is* the corner the text grows out
            // of. Centred, "ignores cover" would spread back across the reticle it is annotating.
            var rt = (RectTransform)go.transform;
            rt.sizeDelta = new Vector2(6f, 1.4f);
            rt.pivot = new Vector2(0f, 0.5f);
            rt.localScale = Vector3.one * aimLabelScale;

            var mesh = go.GetComponent<MeshRenderer>();
            if (mesh != null) mesh.sortingOrder = AimOrder;

            return aimLabel;
        }

        /// <summary>
        /// The uniform scale that fits a sprite's longest side into a box of <paramref name="box"/>
        /// world units, whatever its own size.
        ///
        /// PaintAt takes a localScale, and a localScale only means "this fraction of a tile" for a
        /// sprite whose bounds happen to be exactly one unit. Every generated sprite is - they are
        /// painted at a pixels-per-unit equal to their pixel size - so passing tileSize * scale
        /// straight through worked for as long as the badge only ever showed one of those. The
        /// hand-drawn skill art in Assets/Art/Skills is authored at whatever size it was drawn at,
        /// and the first one that reached this badge rendered about three tiles wide.
        /// </summary>
        static Vector2 FitBox(Sprite sprite, float box)
        {
            Vector2 span = sprite.bounds.size;
            float longest = Mathf.Max(span.x, span.y);
            if (longest <= 0.0001f) return new Vector2(box, box);

            float k = box / longest;
            return new Vector2(k, k);
        }

        /// <summary>
        /// The glyph for the order being aimed.
        ///
        /// A skill's own art wins where it has any. `icon_skill` is a sparkle - it says "a skill",
        /// which the lit button already said; the skill's own illustration says *which* skill, and
        /// that is the one thing the badge is there for. Both slots share the generic glyph, so
        /// without this a Mage aiming Fireball and a Mage aiming Wayward Bolt drew the same badge.
        ///
        /// An attack is the same argument with a shorter list: the sword says "attack" and a
        /// class's own weapon says whose, which is the picture already on its Attack button.
        ///
        /// Falls back to the per-order array, which is also all Move ever has.
        /// </summary>
        Sprite OrderIcon(MatchController match)
        {
            SkillDef skill = match.PendingSkill;
            if (skill != null && skill.Icon != null) return skill.Icon;

            UnitState me = match.LocalUnit();
            if (match.PendingType == OrderType.Attack && me != null)
            {
                Sprite weapon = ClassLibrary.Get(me.Class).AttackIcon;
                if (weapon != null) return weapon;
            }

            int index = (int)match.PendingType;
            if (orderIcons == null || index < 0 || index >= orderIcons.Length) return null;
            return orderIcons[index];
        }

        /// <summary>
        /// The band of safe ground the mist is about to take, blinking red - and only on the turn it
        /// is about to move. Drawn under the targeting highlights so aiming still reads on top of it.
        ///
        /// There used to be a second, permanent outline on the innermost safe ring, the "wall". With
        /// both on the board it read as a ring about to close every turn, and the one warning that
        /// meant *this* turn had to compete with a marking that meant nothing new. The burnt ground
        /// already shows where the mist is; this is only for where it is going next.
        /// </summary>
        void RenderZone(MatchController match, FogOfWar fog, ref int used)
        {
            if (match.Map == null || highlightSprite == null) return;
            if (!match.ZoneShrinksNextResolve) return;

            int doomedRadius = match.ZoneRadius - 1;

            // Faster than the mist's own breath: this band has one turn left, and it should feel it.
            Color doomed = zoneDoomedColor;
            doomed.a *= 0.55f + 0.45f * Mathf.Sin(Time.time * 5.5f);

            for (int cell = 0; cell < tiles.Length; cell++)
            {
                // Dead ground is already unmistakable from the tile burn, and unexplored ground is
                // not ours to annotate.
                if (!fog.IsExplored(cell) || !match.IsInZone(cell)) continue;

                if (!match.IsWithinZone(cell, doomedRadius))
                    Paint(overlayRoot, highlightSprite, ref used, cell, doomed, 1, 1f);
            }
        }

        /// <summary>
        /// The two tiles either side of the one a cleaving attack is aimed at, so the area is
        /// visible while you are choosing rather than only once the blow has landed.
        ///
        /// In the footprint's colour, as a blast's tiles are, with the tile aimed at in white among
        /// them. They were a paler wash of the attack tint for a long time, so as not to read as
        /// three separate choices - and paler, over a ring of eight tiles the range highlight had
        /// already outlined in that tint, was nothing anyone could see: the preview was there
        /// and the three tiles looked like the other five.
        /// </summary>
        void RenderCleavePreview(MatchController match, ref int used)
        {
            if (match.PendingType != OrderType.Attack || match.Map == null) return;

            UnitState me = match.LocalUnit();
            if (me == null || !me.Alive) return;
            if (ClassLibrary.Get(me.Class).Passive != PassiveKind.Cleave) return;

            // While aiming, whatever the cursor is on; once committed, the tile actually chosen.
            int at = match.OrderLocked ? match.PendingTarget : match.InspectCell;
            if (at < 0) return;
            if (!match.OrderLocked && !match.HighlightCells.Contains(at)) return;

            int direction = match.Map.RingDirection(me.Cell, at);
            if (direction < 0) return;

            Color lit = FootprintColor(OrderType.Attack);

            for (int side = -1; side <= 1; side += 2)
            {
                int cell = match.Map.RingStep(me.Cell, direction + side);
                if (cell >= 0) Paint(overlayRoot, highlightSprite, ref used, cell, lit, 3, 1f);
            }

            PaintAimedTile(match, at, ref used);
        }

        /// <summary>
        /// What the tiles of a footprint are outlined in, round the aimed one: the order's tint
        /// lifted toward white and drawn at full strength. Lighter, not fainter - every tile of
        /// a footprint already wears the range highlight's outline in that tint, and a dimmer
        /// ring drawn over a brighter one is invisible.
        /// </summary>
        Color FootprintColor(OrderType type)
        {
            Color tint = HighlightColorFor(type);
            Color lit = Color.Lerp(tint, Color.white, blastPreviewLift);
            lit.a = Mathf.Clamp01(tint.a * blastPreviewBoost);
            return lit;
        }

        /// <summary>
        /// The reticle's white, as a tile's outline: the one tile of a footprint the order is
        /// actually given on. <see cref="Ink.Aim"/> is the same white in a shape's picture.
        /// </summary>
        static readonly Color AimedTile = new Color(1f, 1f, 1f, 0.95f);

        /// <summary>
        /// Picks the aimed tile out of a blow that strikes more than it - a blast's middle, the
        /// tile a cleave is swung at, the tile a beam is pointed down the line to.
        ///
        /// The footprint was one colour throughout, on the reasoning that every tile of it takes
        /// the same damage and the reticle says which one was placed. That is true of a blast
        /// and no help in moving one: the question while aiming is "which tile do I move to
        /// shift this", and a thin cross over a fighter in a field of identical outlines did not
        /// answer it at a glance. White here and the order's own colour round it reads as one
        /// tile chosen and the rest brought along, which is what happened.
        ///
        /// Only while aiming. Once the order is in, that tile wears the committed gold, which is
        /// already a colour of its own and says the more useful thing.
        /// </summary>
        void PaintAimedTile(MatchController match, int cell, ref int used)
        {
            if (match.OrderLocked) return;
            Paint(overlayRoot, highlightSprite, ref used, cell, AimedTile, 3, 1f);
            aimedTileShown = true;
        }

        /// <summary>
        /// Whether this frame outlined the aimed tile in white. The order's badge sits on that
        /// tile's corner and has to know - see where RenderAim tints it.
        /// </summary>
        bool aimedTileShown;

        /// <summary>
        /// The square a blast will land on, washed in while you are still choosing where to put it.
        ///
        /// The range highlight answers "where may I place this", which for Fireball is 80 tiles; it
        /// says nothing at all about the eight neighbours that come with whichever one you pick. A
        /// 3x3 is easy enough to count off in your head and impossible to count off in five seconds
        /// while also reading the board, and the difference between catching two enemies and one is
        /// usually a single tile of placement.
        ///
        /// **Lighter, not fainter.** The obvious move is the one the cleave preview makes - take the
        /// order's tint and drop its alpha - and here it produces nothing you can see. The range
        /// highlight is an *outline* rather than a fill, and every tile of the footprint already has
        /// one, so a dimmer ring drawn on top of a brighter ring is invisible. The footprint is a
        /// subset of the range that matters more than the rest of it, so it has to read as more:
        /// the tint lifted toward white and drawn at full strength.
        ///
        /// All of the square, the middle included. Nine tiles will not be mistaken for nine choices
        /// the way the cleave's two flanks were, a ring of eight with a hole in it reads as a donut
        /// rather than as a 3x3, and every one of them takes the same damage - which is what the
        /// preview is for. The middle is outlined in the reticle's white rather than the
        /// footprint's colour, so which tile was placed can be read without finding the reticle.
        ///
        /// The footprint comes from <see cref="MatchController.BlastCells"/>, the same call the
        /// resolver strikes through - a preview that worked the square out for itself would drift
        /// from what actually lands, and drift in *this* is the one thing it must not do.
        ///
        /// A scouting bird is not previewed here. Its patch is shown once it is up instead - see
        /// <see cref="RenderBirdWatch"/>.
        /// </summary>
        void RenderBlastPreview(MatchController match, FogOfWar fog, ref int used)
        {
            SkillDef skill = match.PendingSkill;
            if (skill == null || match.Map == null) return;
            if (skill.Kind != SkillKind.AreaBlast && skill.Kind != SkillKind.Beam) return;

            UnitState me = match.LocalUnit();
            if (me == null || !me.Alive) return;

            // While aiming, whatever the cursor is on; once committed, the tile actually chosen.
            // The same two cases the cleave preview takes, and for the same reason: the footprint
            // should stay up while the clock runs on an order you have already given.
            int at = match.OrderLocked ? match.PendingTarget : match.InspectCell;
            if (at < 0) return;
            if (!match.OrderLocked && !match.HighlightCells.Contains(at)) return;

            Color lit = FootprintColor(match.PendingType);

            if (skill.Kind == SkillKind.Beam)
                KnownBeam(match, fog, skill, me.Cell, at, blastPreview);
            else
                match.BlastCells(skill, at, blastPreview);

            // The tile the order is on is drawn apart from the rest of what it strikes - see
            // PaintAimedTile - so it is left out here rather than painted twice on one layer.
            bool aimedStruck = false;
            for (int i = 0; i < blastPreview.Count; i++)
            {
                if (blastPreview[i] == at) { aimedStruck = true; continue; }
                Paint(overlayRoot, highlightSprite, ref used, blastPreview[i], lit, 3, 1f);
            }

            // A beam known to stop short never reaches the tile it was pointed at, and that tile
            // is then no part of the footprint to pick out.
            if (aimedStruck) PaintAimedTile(match, at, ref used);
        }

        /// <summary>The view's own list, so it never shares the resolver's mid-walk.</summary>
        readonly List<int> blastPreview = new List<int>();

        /// <summary>
        /// The beam as the player is entitled to see it: the tiles <see cref="MatchController.BeamCells"/>
        /// says it covers, but truncated at a crag only where the player already knows the crag is
        /// there.
        ///
        /// This is the aim overlay's cover figure again in a different shape. BeamCells stops the
        /// line dead at a hundred percent of cover, and it is right to - a mountain is in the line.
        /// Drawn straight onto the board, though, that stop *is* a readout of the tile that caused
        /// it: a preview that ends one tile short over ground nobody has scouted says "crag" as
        /// plainly as painting one. So the wash runs the full length over unexplored ground and
        /// gets it wrong there, which is the honest answer - you find out what was in the way by
        /// firing at it.
        ///
        /// Over explored ground the two agree exactly, because both stop on the same predicate.
        /// </summary>
        void KnownBeam(MatchController match, FogOfWar fog, SkillDef skill, int from, int at, List<int> into)
        {
            match.BeamCells(skill, from, at, into);
            if (fog == null || into.Count == 0) return;

            // BeamCells has already stopped somewhere. If the tile it stopped on is one the player
            // has never seen, the stop itself is the leak - so the line is re-walked to its full
            // geometric length and the truncation given back only where it was earned.
            int last = into[into.Count - 1];
            if (match.Map.CoverAt(last) < 100 || fog.IsExplored(last)) return;

            match.BeamFullLine(skill, from, at, into);
            for (int i = 0; i < into.Count; i++)
            {
                if (match.Map.CoverAt(into[i]) < 100 || !fog.IsExplored(into[i])) continue;
                into.RemoveRange(i + 1, into.Count - i - 1);
                return;
            }
        }

        /// <summary>
        /// The ground your own bird is watching, with one faint line round the whole of it for as
        /// long as it is up. Sight you have by standing somewhere explains itself; sight a bird
        /// lends does not, and without this there is no telling which of the lit tiles go dark
        /// when it is shot down.
        ///
        /// Round the patch, not round each tile of it. Twenty-one outlined tiles was a second
        /// range wash on a board that already has one while you aim; the edge alone says the same
        /// thing and stays out of the way. A side is drawn wherever the tile past it is not
        /// watched, the board's own edge included.
        ///
        /// Only your own. The patch is <see cref="FogOfWar.CellsAround"/>, the call that opens it,
        /// so the line cannot claim a tile the bird does not see - and it waits for the bird to
        /// land, like the bird itself does.
        /// </summary>
        void RenderBirdWatch(MatchController match, ref int used)
        {
            if (match.Map == null) return;

            int localActor = match.LocalActorNumber;

            for (int i = 0; i < match.Birds.Count; i++)
            {
                BirdState bird = match.Birds[i];
                if (bird.OwnerActor != localActor || StillInFlight(match, bird)) continue;

                OutlinePatch(match, bird.Cell, match.BirdVisionFor(localActor), birdWatchColor, ref used);
            }

            // The ground your Wayward Bolt lit, for as long as its light lasts: the same line in
            // the bolt's own colour, and fainter, because it is gone in a turn where a bird stays.
            // It is the same question - which of these tiles am I only seeing for now - and it
            // waits for the stroke to land, as the bird's waits for the bird.
            UnitState me = match.LocalUnit();
            if (me == null || me.RevealTurns <= 0 || me.RevealCell < 0) return;
            if (match.Phase == MatchPhase.Resolving && match.BlowT < BlastAt && CastBoltThisTurn(match, me)) return;

            OutlinePatch(match, me.RevealCell, match.BoltLightFor(localActor), boltLightColor, ref used);
        }

        /// <summary>Whether the local fighter's bolt is the one being played, and so has not struck yet.</summary>
        bool CastBoltThisTurn(MatchController match, UnitState me)
        {
            int index = match.Units.IndexOf(me);
            if (match.TurnActions == null || index < 0 || index >= match.TurnActions.Length) return false;

            SkillDef cast = ClassLibrary.Get(me.Class).SkillAt(ClassLibrary.SkillSlot((OrderType)match.TurnActions[index]));
            return cast != null && cast.Kind == SkillKind.Bolt;
        }

        /// <summary>One line round everything within <paramref name="reach"/> of a tile - see <see cref="RenderBirdWatch"/>.</summary>
        void OutlinePatch(MatchController match, int cell, int reach, Color colour, ref int used)
        {
            float thick = tileSize * birdWatchWidth;
            float round = tileSize * birdWatchRound;
            float inset = tileSize * birdWatchInset;
            watchStroke = colour;

            // The line's own colour, spilling off it and breathing: see WatchStroke.
            watchGlow = colour;
            watchGlow.a = Mathf.Clamp01(colour.a * WatchGlowStrength)
                          * (1f - WatchGlowBreath * (0.5f + 0.5f * Mathf.Sin(Time.time * WatchGlowRate)));

            FogOfWar.CellsAround(match.Map, cell, reach, birdWatch);

            // Walked by the corners between tiles rather than by the tiles: corner (x, y) is the
            // bottom-left of tile (x, y), and a side of the patch runs from one corner to the
            // next, drawn a little inside the watched tile it belongs to - where that tile's own
            // highlight would be. Each side is cut short wherever the line turns, and the turn is
            // filled with a quarter circle.
            int ox = cell % width, oy = cell / width;
            for (int y = oy - reach; y <= oy + reach + 1; y++)
            {
                for (int x = ox - reach; x <= ox + reach + 1; x++)
                {
                    Vector3 here = CornerToWorld(x, y);
                    int turn = TurnAt(x, y);

                    if (Watched(x, y - 1) != Watched(x, y))
                        WatchSide(ref used, here, CornerToWorld(x + 1, y),
                            new Vector3(0f, Watched(x, y) ? inset : -inset),
                            round + inset * turn, round + inset * TurnAt(x + 1, y), turn, TurnAt(x + 1, y), thick);
                    if (Watched(x - 1, y) != Watched(x, y))
                        WatchSide(ref used, here, CornerToWorld(x, y + 1),
                            new Vector3(Watched(x, y) ? inset : -inset, 0f),
                            round + inset * turn, round + inset * TurnAt(x, y + 1), turn, TurnAt(x, y + 1), thick);

                    if (turn != 0) WatchTurn(ref used, x, y, here, turn, inset, round, thick);
                }
            }
        }

        /// <summary>
        /// One side of the patch, moved <paramref name="inward"/> off the tiles' shared edge and
        /// stopping short of either end the line turns at.
        /// </summary>
        void WatchSide(ref int used, Vector3 from, Vector3 to, Vector3 inward,
            float trimFrom, float trimTo, int turnFrom, int turnTo, float thick)
        {
            Vector3 along = (to - from).normalized;
            if (turnFrom != 0) from += along * trimFrom;
            if (turnTo != 0) to -= along * trimTo;

            WatchStroke(ref used, from + inward, to + inward, thick);
        }

        const int WatchTurnSteps = 5;

        /// <summary>
        /// The quarter circle at a corner where the line turns. It bends inside the one tile of
        /// the four round the corner that differs from the other three - the watched one where the
        /// patch juts out, the unwatched one where it is notched - which is the same curve either way.
        /// </summary>
        void WatchTurn(ref int used, int x, int y, Vector3 corner, int turn, float inset, float round, float thick)
        {
            bool alone = turn > 0;
            int sx = 0, sy = 0;
            for (int dy = -1; dy <= 0; dy++)
            {
                for (int dx = -1; dx <= 0; dx++)
                {
                    if (Watched(x + dx, y + dy) != alone) continue;
                    sx = dx < 0 ? -1 : 1;
                    sy = dy < 0 ? -1 : 1;
                }
            }

            // The line runs inside the patch, so its own corner sits in from the tiles' corner:
            // into the lone watched tile, or away from the lone unwatched one.
            corner += new Vector3(sx * inset * turn, sy * inset * turn);

            if (round <= 0f) return;

            Vector3 centre = corner + new Vector3(sx * round, sy * round);
            Vector3 last = corner + new Vector3(sx * round, 0f);
            for (int step = 1; step <= WatchTurnSteps; step++)
            {
                float a = step / (float)WatchTurnSteps * Mathf.PI * 0.5f;
                Vector3 next = centre + new Vector3(-sx * round * Mathf.Sin(a), -sy * round * Mathf.Cos(a));
                WatchStroke(ref used, last, next, thick);
                last = next;
            }
        }

        /// <summary>
        /// One stroke of the line round a patch, and the glow it stands in.
        ///
        /// The line alone was a border, and a border reads as a fact about the ground: this is
        /// where the patch is. What it marks is sight on loan - a bird that can be shot down, a
        /// bolt's light that is gone in a turn - and a line that is lit and slowly breathing says
        /// the ground inside is being held open by something, which a still one does not. Slight
        /// on purpose: it lies under every aim made across it and must not compete with one.
        ///
        /// **The glow is a run of soft discs, not a soft-edged bar.** A bar the width of the glow
        /// was drawn first, and along a side it was right. But the line turns, each turn is five
        /// short strokes, and a bar far wider than it is long is a sliver: five of them fanned
        /// round a corner drew a small starburst at every turn of the patch. A disc has no
        /// direction to fan. Each one carries the light of the length it stands for, so a
        /// tile's side and a corner's short strokes come out equally bright, close enough
        /// together to merge into one band.
        /// </summary>
        void WatchStroke(ref int used, Vector3 from, Vector3 to, float thick)
        {
            Vector3 span = to - from;
            float length = span.magnitude;
            if (length <= 0.0001f) return;

            if (glowSprite != null)
            {
                float pitch = tileSize * WatchGlowPitch;
                int count = Mathf.Max(1, Mathf.CeilToInt(length / pitch));

                Color light = watchGlow;
                light.a *= length / count / pitch;

                for (int i = 0; i < count; i++)
                    PaintAt(overlayRoot, glowSprite, ref used, Vector3.Lerp(from, to, (i + 0.5f) / count),
                        light, 1, thick * WatchGlowSpread, 0f);
            }

            PaintAt(overlayRoot, BarSprite, ref used, (from + to) * 0.5f, watchStroke, 1,
                new Vector2(length, thick), Mathf.Atan2(span.y, span.x) * Mathf.Rad2Deg);
        }

        /// <summary>How many times the line's own width its glow spreads to.</summary>
        const float WatchGlowSpread = 5.5f;

        /// <summary>How far apart the glow's discs stand along the line, in tiles: about a third of their own width.</summary>
        const float WatchGlowPitch = 0.125f;

        /// <summary>One disc's opacity at the glow's brightest, as a multiple of the line's.</summary>
        const float WatchGlowStrength = 0.5f;

        /// <summary>How much of that it gives up at the bottom of each breath, and how fast it breathes.</summary>
        const float WatchGlowBreath = 0.45f;
        const float WatchGlowRate = 2.2f;

        /// <summary>The bottom-left corner of tile (x, y), which need not be a tile on the board.</summary>
        Vector3 CornerToWorld(int x, int y)
        {
            return transform.TransformPoint(new Vector3(
                (x - width * 0.5f) * tileSize, (y - height * 0.5f) * tileSize, 0f));
        }

        /// <summary>
        /// Whether the patch's edge turns at this corner, and which way: 1 where one of the four
        /// tiles round it is watched and the patch juts out, -1 where three are and it is notched,
        /// 0 where the line runs straight through or does not pass at all.
        /// </summary>
        int TurnAt(int x, int y)
        {
            int watched = (Watched(x - 1, y - 1) ? 1 : 0) + (Watched(x, y - 1) ? 1 : 0)
                        + (Watched(x - 1, y) ? 1 : 0) + (Watched(x, y) ? 1 : 0);
            return watched == 1 ? 1 : watched == 3 ? -1 : 0;
        }

        bool Watched(int x, int y)
        {
            return x >= 0 && y >= 0 && x < width && y < height && birdWatch.Contains(y * width + x);
        }

        readonly List<int> birdWatch = new List<int>();

        /// <summary>The colour of the patch being outlined, and of its glow this frame. Set by <see cref="OutlinePatch"/>.</summary>
        Color watchStroke, watchGlow;

        /// <summary>
        /// Scouting birds, drawn under the units and over the ring markers.
        ///
        /// A bird obeys the same fog as everything else, which is what makes it killable: an enemy
        /// has to be able to see the thing that is watching them. Your own is always visible,
        /// because it lights its own tile.
        /// </summary>
        void RenderBirds(MatchController match, FogOfWar fog, ref int used)
        {
            if (birdSprites == null || birdSprites.Length == 0 || match.Birds.Count == 0) return;

            int localActor = match.LocalActorNumber;

            float beats = Time.time * birdFlapRate;
            Sprite frame = birdSprites[FlapFrame(beats)];

            // One rise and fall per wingbeat, so the bob is the wings doing something rather than a
            // second animation running at its own speed.
            float ride = Mathf.Sin(beats * Mathf.PI * 2f) * 0.05f;

            for (int i = 0; i < match.Birds.Count; i++)
            {
                BirdState bird = match.Birds[i];
                if (!fog.IsVisible(bird.Cell)) continue;

                // A bird cast this turn exists in the state the moment the turn resolves. Drawing
                // it here straight away put a copy on the tile while DrawBirdLaunch was still
                // carrying another one across the board.
                if (StillInFlight(match, bird)) continue;

                Vector3 ground = CellToWorld(bird.Cell);

                // The marker is the bird's shadow and its owner's colour at once. Without something
                // on the ground a bird drawn this far up its tile looks like it belongs to the tile
                // above - the ring is what pins it down.
                Color ring = bird.OwnerActor == localActor
                    ? new Color(1f, 0.85f, 0.30f, 0.75f)
                    : Ink.PlayerColor(bird.OwnerActor) * new Color(1f, 1f, 1f, 0.75f);

                PaintAt(overlayRoot, markerSprite, ref used, ground + new Vector3(0f, -tileSize * 0.10f, 0f),
                    ring, 8, new Vector2(tileSize * 0.40f, tileSize * 0.17f), 0f);

                PaintAt(overlayRoot, frame, ref used,
                    ground + new Vector3(0f, tileSize * (birdAltitude + ride), 0f),
                    Color.white, 9,
                    new Vector2(tileSize * 0.60f * BirdFacing(match, bird), tileSize * 0.60f), 0f);
            }
        }

        /// <summary>The beat by which a bird that was brought down has reached the ground and gone.</summary>
        const float BirdDownBy = 0.94f;

        /// <summary>
        /// A bird lost this turn, going down: it hovers as it did until the blows land, is flushed
        /// the way a struck fighter is, then tumbles to its own shadow and fades there.
        ///
        /// It is already out of <see cref="MatchController.Birds"/> when the playback starts, so
        /// <see cref="RenderBirds"/> no longer draws it and this has to draw the hovering part too
        /// - otherwise it vanished at the start of the beat and reappeared to die.
        ///
        /// Seen by whoever can see the tile, and by its owner regardless. The owner's sight of that
        /// tile was the bird's own, and it is gone from their fog with the bird - but they were
        /// watching through it when it was hit, and are told it fell in any case.
        /// </summary>
        void RenderBirdFalls(MatchController match, FogOfWar fog, ref int used)
        {
            if (birdSprites == null || birdSprites.Length == 0) return;
            if (match.Phase != MatchPhase.Resolving || match.BirdsLost.Count == 0) return;

            int localActor = match.LocalActorNumber;
            float k = Mathf.InverseLerp(hitFlashStart, BirdDownBy, match.BlowT);
            if (k >= 1f) return;

            float beats = Time.time * birdFlapRate;
            bool struck = k > 0f;

            // Wings beating until it is hit, and still once it is.
            Sprite frame = birdSprites[struck ? 0 : FlapFrame(beats)];
            float ride = struck ? 0f : Mathf.Sin(beats * Mathf.PI * 2f) * 0.05f;

            // Falling, so slow off the top and fast into the ground; gone over the last third.
            float height = birdAltitude * (1f - k * k) + ride;
            float fade = 1f - Mathf.InverseLerp(0.65f, 1f, k);
            Color body = Color.Lerp(struckTint, Color.white, Mathf.Clamp01(k * 4f));
            if (!struck) body = Color.white;
            body.a = fade;

            for (int i = 0; i < match.BirdsLost.Count; i++)
            {
                BirdState bird = match.BirdsLost[i];
                if (bird.OwnerActor != localActor && !fog.IsVisible(bird.Cell)) continue;

                Vector3 ground = CellToWorld(bird.Cell);
                float facing = BirdFacing(match, bird);

                Color ring = bird.OwnerActor == localActor
                    ? new Color(1f, 0.85f, 0.30f, 0.75f)
                    : Ink.PlayerColor(bird.OwnerActor) * new Color(1f, 1f, 1f, 0.75f);
                ring.a *= 1f - k;

                PaintAt(overlayRoot, markerSprite, ref used, ground + new Vector3(0f, -tileSize * 0.10f, 0f),
                    ring, 8, new Vector2(tileSize * 0.40f, tileSize * 0.17f), 0f);

                // Turning over forwards, the way it was facing.
                PaintAt(overlayRoot, frame, ref used,
                    ground + new Vector3(0f, tileSize * height, 0f),
                    body, 9,
                    new Vector2(tileSize * 0.60f * facing, tileSize * 0.60f), -facing * k * 200f);
            }
        }

        /// <summary>
        /// Single-frame effect sprites keyed off the playback clock: a projectile crosses before
        /// the blow lands, a slash sweeps on impact, a blast ring expands after it.
        /// </summary>
        void RenderEffects(MatchController match, FogOfWar fog, ref int used)
        {
            if (match.Phase != MatchPhase.Resolving) return;
            if (match.TurnActions == null || match.PrevCells == null || match.TurnTargets == null) return;

            // The blow clock, except for the effects that travel with a figure: those stay on the
            // walk's clock so they leave and arrive when it does.
            float t = match.BlowT;

            for (int i = 0; i < match.Units.Count; i++)
            {
                if (i >= match.TurnActions.Length || i >= match.PrevCells.Length
                    || i >= match.TurnTargets.Length) continue;

                var action = (OrderType)match.TurnActions[i];
                if (action == OrderType.Wait || action == OrderType.Move) continue;

                int from = match.PrevCells[i];
                int target = match.TurnTargets[i];
                if (!fog.IsVisible(from) && !fog.IsVisible(target)) continue;

                ClassDef def = ClassLibrary.Get(match.Units[i].Class);
                Vector3 origin = CellToWorld(from);
                Vector3 destination = CellToWorld(target);

                Sprite bolt = def.Projectile != null ? def.Projectile : arrowSprite;
                Color boltTint = def.Projectile != null ? def.ProjectileTint : Color.white;

                if (action == OrderType.Attack)
                {
                    if (def.Passive == PassiveKind.Cleave)
                        DrawCleave(ref used, origin, destination, t);
                    else if (def.AttackRange <= 1)
                        DrawSlash(ref used, origin, destination, t);
                    else
                        DrawProjectile(ref used, fog, origin, destination, t, bolt, boltTint,
                            BasicBoltScale, FlightCutoff(match, from, target, false));
                    continue;
                }

                SkillDef skill = def.SkillAt(ClassLibrary.SkillSlot(action));
                if (skill == null) continue;

                if (skill.Kind == SkillKind.SelfGuard)
                {
                    DrawWard(ref used, CellToWorld(match.Units[i].Cell), t);
                }
                else if (skill.Kind == SkillKind.AreaBlast)
                {
                    // A blow that arrives from above never crossed the ground, so it is not drawn
                    // crossing it. The same field the aim overlay reads to withhold its line.
                    if (skill.Cover == CoverRule.FromAbove)
                    {
                        DrawVolley(ref used, match, fog, from, target, skill, t);
                        continue;
                    }

                    // What the class throws, whatever it is throwing. This used to be a
                    // Class == Mage test right here, which meant a second spellcaster needed
                    // another branch in the renderer rather than a sprite in the Inspector.
                    float cutoff = FlightCutoff(match, from, target, false);

                    DrawProjectile(ref used, fog, origin, destination, t, bolt, boltTint,
                        SkillBoltScale, cutoff);

                    // Nothing goes off where it never arrived. A blast that flew into a crag and
                    // then detonated on the far side would be the animation contradicting the log.
                    // The cutoff answers both questions, so the two cannot end up disagreeing.
                    if (cutoff >= 1f)
                        DrawBlast(ref used, match, fog, target, skill, destination, t, bolt, boltTint);
                }
                else if (skill.Kind == SkillKind.Teleport)
                {
                    DrawBlink(ref used, origin, CellToWorld(match.Units[i].Cell), match.ResolveT);
                }
                else if (skill.Kind == SkillKind.Scout)
                {
                    // The bird itself is drawn every frame it is alive; this is just the throw.
                    DrawBirdLaunch(ref used, origin, destination, t);
                }
                else if (skill.Kind == SkillKind.Vanish)
                {
                    // Only the Rogue sees where the Rogue went. The shroud closing over the tile
                    // they left is public - an onlooker is meant to see someone disappear - but the
                    // puff at the far end is a signpost to the tile they are now standing on, and
                    // the whole point of the ability is that nobody has that.
                    DrawVanish(ref used, origin, CellToWorld(match.Units[i].Cell), match.ResolveT,
                        match.Units[i].ActorNumber == match.LocalActorNumber);
                }
                else if (skill.Kind == SkillKind.Bolt)
                {
                    // Two halves that are seen separately, because the point of the skill is that
                    // the caster is somewhere you cannot look. The wind-up needs their tile; the
                    // strike needs the tile it lands on; neither stands in for the other.
                    DrawBolt(ref used, origin, destination, t, fog.IsVisible(from),
                        fog.IsVisible(target), FacingOf(i));
                }
                else if (skill.Kind == SkillKind.Beam)
                {
                    DrawBeam(ref used, match, fog, from, target, skill, t);
                }
            }
        }

        void DrawSlash(ref int used, Vector3 from, Vector3 to, float t)
        {
            if (t < 0.32f || t > 0.72f) return;

            float k = Mathf.InverseLerp(0.32f, 0.72f, t);
            Vector3 direction = to - from;
            float angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;

            PaintAt(overlayRoot, slashSprite, ref used, Vector3.Lerp(from, to, 0.6f),
                new Color(1f, 1f, 1f, 1f - k), 7, tileSize * (0.75f + k * 0.45f), angle - 32f + k * 64f);
        }

        /// <summary>The beat the blade is visible for. Short, and late enough that the lunge reads first.</summary>
        const float CleaveFrom = 0.32f;
        const float CleaveTo = 0.62f;

        /// <summary>
        /// Half the swing, in degrees. Ring steps are 45 degrees apart, so this is *exactly* the
        /// three tiles the blow lands on and is not a look-and-feel number. Widen the blade, never
        /// this: an arc that sweeps past the tiles it damages teaches the wrong shape, and teaching
        /// the shape is the only reason the effect exists.
        /// </summary>
        const float CleaveArc = 45f;

        /// <summary>
        /// A sword sweeping through the three tiles a cleave strikes.
        ///
        /// The blade arc is drawn one tile out from the attacker and rotated from 45 degrees behind
        /// the target to 45 degrees past it, so the ground it wipes is exactly the arc the rules
        /// damage. That is the point of the effect: the AoE is invisible in the numbers, and a
        /// player who only ever sees the tile they clicked will not learn the shape of it.
        ///
        /// The *motion* used to be a SmoothStep across a beat and a half, which eases in as well as
        /// out - the one shape a sword swing is not, because a blade does not creep into the strike.
        /// It now snaps: a quartic ease-out puts the blade through the whole arc in the first fifth
        /// of a window half as long, and everything after that is follow-through and trail. The
        /// crossing lands just before the impact flash at 0.42 rather than wandering past it.
        /// </summary>
        void DrawCleave(ref int used, Vector3 from, Vector3 to, float t)
        {
            DrawWeaponArc(ref used, from, to, t, cleaveSprite, 3f, CleaveArc, false);
        }

        /// <summary>
        /// A weapon swung from <paramref name="from"/> through <paramref name="to"/>, the shared
        /// body of the Knight's cleave and the Warlock's Pact Weapon.
        ///
        /// Shared because they are the same event - a blade put through a span of ground - and what
        /// differs is passed in. <paramref name="reachTiles"/> is how wide the sprite is drawn, and
        /// <paramref name="downward"/> reverses the swing: a cleave comes up across the body where
        /// a two-handed chop comes down.
        ///
        /// The <paramref name="sprite"/> is a parameter too, because the two weapons are not the
        /// same shape. The Knight's is a wide crescent, which is what his cleave covers - three
        /// tiles of the ring at once. A beam strikes a straight line, and the crescent scaled to
        /// reach the far end of one swept a quarter of the board: an effect claiming ground the
        /// rules never touch, which is the same class of lie as an aim line drawn through a crag.
        ///
        /// What stays shared is the *motion*, which is the part worth having one of. Tuning it
        /// tunes both, and that is the intended cost.
        /// </summary>
        void DrawWeaponArc(ref int used, Vector3 from, Vector3 to, float t, Sprite sprite,
            float reachTiles, float arcDegrees, bool downward)
        {
            if (sprite == null) { DrawSlash(ref used, from, to, t); return; }
            if (t < CleaveFrom || t > CleaveTo) return;

            float k = Mathf.InverseLerp(CleaveFrom, CleaveTo, t);
            Vector3 direction = to - from;
            if (direction.sqrMagnitude < 0.0001f) return;

            float facing = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;

            float from0 = downward ? arcDegrees : -arcDegrees;
            float to0 = downward ? -arcDegrees : arcDegrees;
            float swing = Mathf.Lerp(from0, to0, 1f - Mathf.Pow(1f - k, 4f));

            // On in a couple of frames, then a decaying trail rather than a linear dissolve - a
            // straight fade reads as the blade dimming where a curve reads as it having gone.
            float alpha = k < 0.07f
                ? k / 0.07f
                : Mathf.Pow(1f - Mathf.InverseLerp(0.07f, 1f, k), 1.7f);

            PaintAt(overlayRoot, sprite, ref used, from,
                new Color(1f, 0.97f, 0.88f, alpha), 7, tileSize * reachTiles, facing + swing);
        }

        /// <summary>
        /// How far along its flight a thrown thing gets before something stops it, as a fraction of
        /// the whole trip. 1 when nothing does.
        ///
        /// **The flight is never re-aimed.** Handing DrawProjectile the blocking tile as its
        /// endpoint instead of the target was wrong twice over. Cover is found by a Bresenham walk,
        /// and its cells do not all sit on the straight line between the two tiles - so a shot
        /// blocked on a stepped diagonal visibly *bent* toward the blocker rather than flying its
        /// own line. And shortening the trip while leaving the 0.10-0.46 window alone slowed it
        /// down: a shot stopped one tile out crawled there over the same beat a five-tile shot took.
        ///
        /// It flies its own line at its own speed, and stops existing at the point where it draws
        /// level with the thing that stops it - which is what being stopped looks like.
        ///
        /// A blow that arcs over the ground is never stopped on the way, so it is never cut short.
        /// </summary>
        float FlightCutoff(MatchController match, int from, int target, bool fromAbove)
        {
            if (fromAbove || match.Map == null) return 1f;

            int blocked = match.Map.BlockedAt(from, target);
            if (blocked < 0) return 1f;

            Vector3 origin = CellToWorld(from);
            Vector3 span = CellToWorld(target) - origin;
            if (span.sqrMagnitude < 0.0001f) return 1f;

            // Projected onto the flight rather than measured as a distance, because the blocking
            // cell can sit off to one side of it.
            return Mathf.Clamp01(Vector3.Dot(CellToWorld(blocked) - origin, span) / span.sqrMagnitude);
        }

        /// <summary>
        /// Sizes for the two things a class throws. A skill is drawn bigger than the basic attack
        /// on purpose: a Mage's firebolt and their Fireball are now the same mote, and an incoming
        /// one you cannot size up is one you cannot decide whether to run from. Same for the
        /// Archer's arrow against their Volley.
        /// </summary>
        const float BasicBoltScale = 0.48f;
        const float SkillBoltScale = 0.62f;

        void DrawProjectile(ref int used, FogOfWar fog, Vector3 from, Vector3 to, float t, Sprite sprite,
            Color color, float scale, float cutoff)
        {
            if (t < 0.10f || t > 0.46f) return;

            float k = Mathf.InverseLerp(0.10f, 0.46f, t);

            // Past the thing that stopped it, so there is nothing left to draw. Not held at the
            // blocker and not slowed on the way to it - it simply is not there any more.
            if (k > cutoff) return;

            Vector3 direction = to - from;
            if (direction.sqrMagnitude < 0.0001f) return;

            // Only over ground the viewer can see. Drawn the whole way, a shot from someone standing
            // in the fog set off from their tile - a marker on the thrower as plain as drawing them,
            // while the log took care not to even name them. Clipped, it comes out of the fog and
            // goes back into it, which says which way it came from and nothing about how far.
            Vector3 at = Vector3.Lerp(from, to, k);
            int cell;
            if (fog != null && WorldToCell(at, out cell) && !fog.IsVisible(cell)) return;

            float angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;
            PaintAt(overlayRoot, sprite, ref used, at, color, 7, tileSize * scale, angle);
        }

        /// <summary>The Volley's two halves: the shot leaving, and what comes down.</summary>
        const float LooseFrom = 0.04f;
        const float LooseTo = 0.20f;

        /// <summary>
        /// When the first arrow starts down, how much later the last one starts, and how long each
        /// takes. The landings straddle <c>MatchController.ImpactAt</c> - the first arrives just
        /// before the hit flash and the last just after - so the rain arrives with the damage
        /// rather than announcing it or explaining it afterwards.
        /// </summary>
        const float FallFrom = 0.14f;
        const float FallSpread = 0.14f;
        const float FallTime = 0.18f;

        /// <summary>How long a landed arrow stands in the ground before it is gone.</summary>
        const float FallRest = 0.22f;

        /// <summary>Tiles up the arrow falls from, and the lift that puts its point on the ground.</summary>
        const float FallHeight = 1.15f;
        const float ArrowTipLift = 0.22f;

        /// <summary>
        /// Bigger than the thing the Archer shoots, which looks backwards until you see one land:
        /// the hit flash goes off on every tile a volley strikes, and an arrow drawn at the size of
        /// a bolt in flight simply disappears into it. This one is read against that, not against
        /// bare ground.
        /// </summary>
        const float VolleyArrowScale = 0.82f;

        /// <summary>
        /// The Archer's Volley: the shot going away, then what comes down.
        ///
        /// Drawn for any blast that arrives from above - the field, not the class, the same way
        /// every other question about how a blow meets the ground is asked. It used to be drawn as
        /// an ordinary throw: one arrow crossing the board into the target tile followed by a burst
        /// ring, which is the picture of a fireball, and left the one thing that distinguishes a
        /// volley - that it goes *up* and comes down over an area - shown nowhere.
        ///
        /// So the arrow that leaves climbs out of the shot and is gone in a fifth of a beat. It is
        /// not travelling to the target and is not drawn arriving anywhere. What arrives is one
        /// arrow per tile the rules strike, taken from <see cref="MatchController.BlastCells"/>
        /// rather than from a square worked out here, so the rain teaches the real footprint the
        /// way the cleave's arc teaches its three tiles. Each is staggered and scattered by a hash
        /// of its own cell, so every client sees the same patter with nothing sent to arrange it.
        /// </summary>
        void DrawVolley(ref int used, MatchController match, FogOfWar fog, int from, int target,
            SkillDef skill, float t)
        {
            if (arrowSprite == null) return;

            Vector3 centre = CellToWorld(target);

            // The loose is withheld unless the archer's own tile is visible. A projectile crossing
            // the board is a thing you are meant to see coming; an arrow springing out of nothing
            // and vanishing is just a marker on the tile it sprang from.
            if (t >= LooseFrom && t <= LooseTo && fog.IsVisible(from))
            {
                float k = Mathf.InverseLerp(LooseFrom, LooseTo, t);
                Vector3 origin = CellToWorld(from);
                Vector3 direction = centre - origin;

                if (direction.sqrMagnitude > 0.0001f)
                {
                    float angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;

                    // Away and upward, shrinking. Climbing out of the frame rather than fading on
                    // the spot, so what the eye follows is a shot leaving, not one going out. It
                    // starts a third of a tile out, off the bow rather than out of the Archer's
                    // middle.
                    Vector3 at = origin + direction.normalized * tileSize * (0.35f + k * 1.1f)
                                 + new Vector3(0f, tileSize * k * 0.55f, 0f);

                    PaintAt(overlayRoot, arrowSprite, ref used, at,
                        new Color(1f, 1f, 1f, 1f - k * k), 7,
                        tileSize * VolleyArrowScale * (1f - k * 0.4f), angle);
                }
            }

            match.BlastCells(skill, target, volleyCells);

            for (int i = 0; i < volleyCells.Count; i++)
            {
                int cell = volleyCells[i];

                // A tile you cannot see gets no arrow. One landing on unexplored ground would say
                // "the shot reached here" as plainly as drawing what is standing on it.
                if (!fog.IsVisible(cell)) continue;

                float start = FallFrom + Scatter(cell, 1) * FallSpread;
                float k = Mathf.InverseLerp(start, start + FallTime, t);
                if (k <= 0f) continue;

                // Off-centre, so nine arrows read as a volley landing rather than as nine markers
                // placed on nine tiles.
                Vector3 rest = CellToWorld(cell) + new Vector3(
                    (Scatter(cell, 2) - 0.5f) * tileSize * 0.36f,
                    (Scatter(cell, 3) - 0.5f) * tileSize * 0.30f + tileSize * ArrowTipLift, 0f);

                if (k < 1f)
                {
                    Vector3 at = rest + new Vector3(0f, tileSize * FallHeight * (1f - k), 0f);
                    PaintAt(overlayRoot, arrowSprite, ref used, at, Color.white, 7,
                        tileSize * VolleyArrowScale, -90f);
                    continue;
                }

                // Standing in the ground where it landed, then gone before the beat ends.
                float spent = Mathf.InverseLerp(0f, FallRest, t - start - FallTime);
                if (spent >= 1f) continue;

                PaintAt(overlayRoot, arrowSprite, ref used, rest,
                    new Color(1f, 1f, 1f, 1f - spent), 7, tileSize * VolleyArrowScale, -90f);
            }
        }

        /// <summary>The view's own list, so a volley never shares the resolver's mid-walk.</summary>
        readonly List<int> volleyCells = new List<int>();

        /// <summary>
        /// A settled 0..1 from a cell and a salt. Integer arithmetic on purpose, for the reason the
        /// terrain has its own xorshift rather than System.Random: every client has to scatter the
        /// same volley the same way, and System.Random's sequence is not guaranteed across runtimes.
        /// </summary>
        static float Scatter(int cell, int salt)
        {
            uint h = (uint)cell * 73856093u ^ (uint)salt * 19349663u;
            h ^= h >> 13;
            h *= 2246822519u;
            h ^= h >> 16;
            return (h & 0xFFFFu) / 65535f;
        }

        /// <summary>
        /// The bird crossing to the tile it will watch: straight from the archer to the target,
        /// then it settles. It is mirrored to face its flight but never rotated the way an arrow is
        /// - a bird sent west would fly upside down.
        ///
        /// The flight ends at exactly the height and position RenderBirds draws it at, so the
        /// hand-off at <see cref="BirdLandsAt"/> is invisible.
        /// </summary>
        void DrawBirdLaunch(ref int used, Vector3 from, Vector3 to, float t)
        {
            if (birdSprites == null || birdSprites.Length == 0) return;
            if (t < BirdLaunchAt || t > BirdLandsAt) return;

            float k = Mathf.InverseLerp(BirdLaunchAt, BirdLandsAt, t);

            Vector3 at = Vector3.Lerp(from, to, k);

            // Climbs to cruising height over the first third and holds it, so the straight line
            // still reads as flight rather than as a token sliding across the ground.
            at.y += tileSize * birdAltitude * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(k * 3f));

            // Wall-clock, like the hovering bird - a bird crossing the board should not visibly
            // change gear the instant it arrives.
            PaintAt(overlayRoot, birdSprites[FlapFrame(Time.time * birdFlapRate)], ref used, at,
                Color.white, 9,
                new Vector2(tileSize * 0.60f * (to.x < from.x ? -1f : 1f), tileSize * 0.60f), 0f);
        }

        /// <summary>
        /// Which way a settled bird is turned, on the same rule as its flight: away from the archer
        /// who sent it, because that is the direction it came in on.
        ///
        /// This one needs no memory, where a unit's does: a bird never moves once placed, so the
        /// vector from its owner is the flight it made however many turns ago it was cast. An archer
        /// who later walks past his own bird turns it around, which is the one case where the rule
        /// bends; the exact answer would have to be packed into the state sync to survive a late
        /// join, and a bird looking the wrong way for one player is a cheaper mistake than a wider
        /// payload.
        /// </summary>
        static float BirdFacing(MatchController match, BirdState bird)
        {
            int owner = match.UnitIndexOfActor(bird.OwnerActor);
            if (owner < 0) return 1f;

            int from = match.Units[owner].Cell;
            if (from < 0 || bird.Cell < 0 || match.Map == null) return 1f;

            return match.Map.X(bird.Cell) < match.Map.X(from) ? -1f : 1f;
        }

        /// <summary>
        /// Whether a bird is still on its way to its tile, and so should not also be sitting on it.
        /// </summary>
        bool StillInFlight(MatchController match, BirdState bird)
        {
            if (match.Phase != MatchPhase.Resolving || match.BlowT >= BirdLandsAt) return false;
            if (match.TurnActions == null || match.TurnTargets == null) return false;

            for (int i = 0; i < match.Units.Count; i++)
            {
                if (i >= match.TurnActions.Length || i >= match.TurnTargets.Length) continue;
                if (match.Units[i].ActorNumber != bird.OwnerActor) continue;
                if (match.TurnTargets[i] != bird.Cell) continue;

                SkillDef cast = ClassLibrary.Get(match.Units[i].Class)
                    .SkillAt(ClassLibrary.SkillSlot((OrderType)match.TurnActions[i]));

                if (cast != null && cast.Kind == SkillKind.Scout) return true;
            }
            return false;
        }

        /// <summary>
        /// Which frame a given number of elapsed wingbeats lands on. The cycle is 0-1-2-1, so the
        /// loop never jumps from the bottom of the stroke straight back to the top.
        /// </summary>
        int FlapFrame(float beats)
        {
            int[] cycle = { 0, 1, 2, 1 };
            int step = Mathf.Abs(Mathf.FloorToInt(beats * cycle.Length)) % cycle.Length;
            return Mathf.Min(cycle[step], birdSprites.Length - 1);
        }

        /// <summary>The blast goes off on the beat the damage does, and is done before it ends.</summary>
        const float BlastAt = 0.42f;
        const float BlastFlashTo = 0.60f;
        const float BlastWaveTo = 0.86f;
        const float BlastFireTo = 0.94f;

        /// <summary>How many embers are thrown out. Fixed, so every client throws the same ones.</summary>
        const int Embers = 7;

        /// <summary>
        /// A blast going off: a white core, a shockwave, fire on every tile it covers, and embers
        /// thrown clear.
        ///
        /// This was one ring expanding and fading, which is a fine shape for a shockwave and no
        /// shape at all for an explosion - the whole thing read as a bubble being blown rather than
        /// as something detonating. The core is what carries it: it snaps to full in a couple of
        /// frames and decays, where the ring it replaced eased open over half the beat.
        ///
        /// The fire lands on <see cref="MatchController.BlastCells"/>, the tiles the resolver
        /// strikes, so what burns is what took damage - the same argument as the volley's arrows
        /// and the cleave's arc - and each tile is withheld from a viewer who cannot see it.
        ///
        /// Everything is tinted from what the class throws, so a second thrower with a different
        /// mote gets a blast in its own colour without another branch here.
        /// </summary>
        void DrawBlast(ref int used, MatchController match, FogOfWar fog, int target, SkillDef skill,
            Vector3 at, float t, Sprite spark, Color tint)
        {
            if (t < BlastAt || t > BlastFireTo) return;

            Color hot = Color.Lerp(tint, Color.white, 0.75f);
            Color smoke = Color.Lerp(tint, new Color(0.20f, 0.17f, 0.17f), 0.72f);
            float footprint = tileSize * (skill.Radius * 2f + 1f);

            bool targetSeen = fog.IsVisible(target);

            // The core. Open in two frames, then decay - a fireball is at its brightest the instant
            // it arrives, and everything after that is it going out.
            if (targetSeen && t <= BlastFlashTo)
            {
                float k = Mathf.InverseLerp(BlastAt, BlastFlashTo, t);
                float open = 1f - Mathf.Pow(1f - Mathf.Clamp01(k * 5f), 3f);

                PaintAt(overlayRoot, puffSprite, ref used, at,
                    new Color(hot.r, hot.g, hot.b, Mathf.Pow(1f - k, 1.8f)), 7,
                    footprint * (0.50f + open * 0.55f), 0f);
            }

            // Two shockwaves out of the same centre, the second a beat behind and fainter. One ring
            // reads as a drawn circle; a pair reads as air being pushed.
            if (targetSeen && t <= BlastWaveTo)
            {
                float k = Mathf.InverseLerp(BlastAt, BlastWaveTo, t);
                float lead = 1f - Mathf.Pow(1f - k, 2.2f);

                PaintAt(overlayRoot, burstSprite, ref used, at,
                    new Color(hot.r, hot.g, hot.b, Mathf.Pow(1f - k, 1.6f)), 7,
                    footprint * (0.45f + lead * 0.95f), 0f);

                float trail = Mathf.InverseLerp(0.16f, 1f, k);
                if (trail > 0f)
                    PaintAt(overlayRoot, burstSprite, ref used, at,
                        new Color(tint.r, tint.g, tint.b, Mathf.Pow(1f - trail, 1.4f) * 0.55f), 7,
                        footprint * (0.35f + (1f - Mathf.Pow(1f - trail, 2.2f)) * 0.75f), 40f);
            }

            // Fire on the ground it covers, staggered and scattered by each tile's own hash so the
            // nine of them read as one blast rolling out rather than nine copies of an effect.
            match.BlastCells(skill, target, blastCells);

            for (int i = 0; i < blastCells.Count; i++)
            {
                int cell = blastCells[i];
                if (!fog.IsVisible(cell)) continue;

                float start = BlastAt + Scatter(cell, 4) * 0.09f;
                float k = Mathf.InverseLerp(start, BlastFireTo, t);
                if (k <= 0f) continue;

                Vector3 seat = CellToWorld(cell) + new Vector3(
                    (Scatter(cell, 5) - 0.5f) * tileSize * 0.30f,
                    (Scatter(cell, 6) - 0.5f) * tileSize * 0.30f, 0f);

                // Bright and small, then wide and dark: fire turning into the smoke it leaves.
                Color ember = Color.Lerp(Color.Lerp(hot, tint, Mathf.Clamp01(k * 2.2f)), smoke, k * k);
                float bloom = 1f - Mathf.Pow(1f - k, 2.4f);

                PaintAt(overlayRoot, puffSprite, ref used, seat,
                    new Color(ember.r, ember.g, ember.b, Mathf.Pow(1f - k, 1.6f) * 0.95f), 7,
                    tileSize * (0.35f + bloom * 0.75f), Scatter(cell, 7) * 360f);
            }

            // Embers thrown clear of it. Placed off the struck tile's own hash, so every client
            // throws them the same way, and drawn beyond the footprint where nothing else is.
            if (!targetSeen || spark == null || t > BlastWaveTo) return;

            float e = Mathf.InverseLerp(BlastAt, BlastWaveTo, t);
            float flung = 1f - Mathf.Pow(1f - e, 2.6f);

            for (int i = 0; i < Embers; i++)
            {
                float angle = (Scatter(target, 8 + i) + i) / Embers * Mathf.PI * 2f;
                var away = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f);

                PaintAt(overlayRoot, spark, ref used,
                    at + away * footprint * 0.62f * flung * (0.7f + Scatter(target, 20 + i) * 0.6f),
                    new Color(tint.r, tint.g, tint.b, Mathf.Pow(1f - e, 1.3f)), 7,
                    tileSize * 0.32f * (1f - e * 0.45f), angle * Mathf.Rad2Deg);
            }
        }

        /// <summary>The view's own list, so a blast never shares the resolver's mid-walk.</summary>
        readonly List<int> blastCells = new List<int>();

        void DrawWard(ref int used, Vector3 at, float t)
        {
            float pulse = 1f + 0.10f * Mathf.Sin(t * Mathf.PI * 4f);
            PaintAt(overlayRoot, wardSprite, ref used, at,
                new Color(0.55f, 0.85f, 0.95f, 0.85f * (1f - t * 0.4f)), 7, tileSize * 1.3f * pulse, 0f);
        }

        /// <summary>
        /// Vanishing, then stepping. The order matters and is the whole read of the ability: the
        /// shadow closes over the caster first, and only then do they move - so what an onlooker
        /// sees is someone disappearing, not someone appearing somewhere else.
        ///
        /// The step may be to the tile they are already on, in which case only the shroud plays.
        ///
        /// <paramref name="ownedByViewer"/> gates the *arrival* puff and nothing else. The shroud
        /// closing over the tile they left is public, and should be - it is what makes the ability
        /// read. The puff at the far end is a different thing entirely: a marker on the tile they
        /// are now standing on, which is precisely what vanishing is supposed to deny everyone.
        /// It leaked the position as plainly as drawing the Rogue would have.
        /// </summary>
        void DrawVanish(ref int used, Vector3 from, Vector3 to, float t, bool ownedByViewer)
        {
            const float shroudUntil = ShroudUntil;
            Color shade = ShadowShade;

            if (t < shroudUntil)
            {
                // Drawing in on the caster rather than bursting out, so it reads as being covered.
                // Two turns of the same cloud rather than one: the puff is a cluster of lobes, and
                // laid over itself at a different size and angle it has volume instead of an
                // outline. One pass of it was easy to miss entirely at the far end of the board.
                float k = Mathf.InverseLerp(0f, shroudUntil, t);

                PaintAt(overlayRoot, puffSprite, ref used, from,
                    new Color(shade.r, shade.g, shade.b, 0.35f + k * 0.45f), 7,
                    tileSize * (2.00f - k * 0.85f), -38f);

                PaintAt(overlayRoot, puffSprite, ref used, from,
                    new Color(shade.r, shade.g, shade.b, 0.45f + k * 0.55f), 7,
                    tileSize * (1.55f - k * 0.70f), 0f);

                // A ring closing with it, for the reason the bolt has one: a cloud alone says
                // something is there, and the ring is what says it is being drawn shut.
                PaintAt(overlayRoot, burstSprite, ref used, from,
                    new Color(shade.r, shade.g, shade.b, (1f - k) * 0.55f), 7,
                    tileSize * (1.9f - k * 1.1f), k * 70f);
                return;
            }

            if (!ownedByViewer) return;
            if ((to - from).sqrMagnitude < 0.0001f) return;

            float j = Mathf.InverseLerp(shroudUntil, 1f, t);

            PaintAt(overlayRoot, puffSprite, ref used, to,
                new Color(shade.r, shade.g, shade.b, 0.75f * (1f - j)), 7,
                tileSize * (0.60f + j * 0.85f), 0f);

            PaintAt(overlayRoot, puffSprite, ref used, to,
                new Color(shade.r, shade.g, shade.b, 0.50f * (1f - j)), 7,
                tileSize * (0.45f + j * 1.20f), 41f);
        }

        /// <summary>The beat by which the shroud has closed over a fighter going into hiding.</summary>
        const float ShroudUntil = 0.45f;

        /// <summary>How long the shadow takes to come off one leaving it, on the same clock.</summary>
        const float UnveilFor = 0.50f;

        /// <summary>
        /// The shadow a hiding is drawn in, going on and coming off. Lighter than the Rogue's own
        /// cloth on purpose: these are the two moments the ability is legible to anyone else, and
        /// in the figure's own near-black it was a dark cloud over a dark unit standing on woods.
        /// </summary>
        static readonly Color ShadowShade = new Color(0.55f, 0.46f, 0.72f);

        /// <summary>
        /// How far the shadow has come off a fighter who left hiding in the turn now playing: 0
        /// with it still on them, 1 once it is gone - and 1 for everyone who did not, so a caller
        /// can use it without asking first.
        ///
        /// It starts with the playback and not with the blow that broke the hiding, because the
        /// playback is when the figure is first drawn: the state a turn arrives with is the state
        /// after it, so someone who struck out of the shadows is on the board from the first
        /// frame. The one exception is a fighter who went in and was knocked straight back out
        /// in a single turn, whose shroud has to close before it can lift.
        /// </summary>
        static float UnveilProgress(MatchController match, int index, bool playing)
        {
            if (!playing || !match.Marked(index, MatchController.MarkUnveiled)) return 1f;

            SkillDef cast = ClassLibrary.Get(match.Units[index].Class)
                .SkillAt(ClassLibrary.SkillSlot(ActionFor(match, index)));
            float from = cast != null && cast.Kind == SkillKind.Vanish ? ShroudUntil : 0f;

            if (match.ResolveT < from) return 1f;
            return Mathf.InverseLerp(from, from + UnveilFor, match.ResolveT);
        }

        /// <summary>
        /// The shadow coming off a fighter who has left hiding: the shroud that closed over them,
        /// run backwards - the cloud opening out and thinning, the ring thrown wide.
        ///
        /// There was nothing here. A Rogue whose three turns ran out was simply standing there
        /// again, and their own player's only cue was a figure a little more solid than it had
        /// been - easy to miss, on the turn it matters most to know you can be seen.
        ///
        /// **Drawn on the figure, and only where the figure is drawn.** It asks <see cref="Drawn"/>
        /// and follows the unit's own position, so it shows exactly to those the fighter has just
        /// become visible to and marks no tile they could not already see them on. It is laid
        /// over the figure rather than under it, and the figure comes up through it - see
        /// RenderUnits - so what is seen is someone emerging and not a puff beside a unit.
        /// </summary>
        void RenderUnveils(MatchController match, FogOfWar fog, ref int used)
        {
            if (match.Phase != MatchPhase.Resolving || puffSprite == null) return;

            float t = Mathf.Clamp01(match.ResolveT);

            for (int i = 0; i < match.Units.Count; i++)
            {
                float k = UnveilProgress(match, i, true);
                if (k >= 1f || !Drawn(match, fog, i, true)) continue;

                Vector3 at = PositionFor(match, fog, i, ActionFor(match, i), t, true);
                Color shade = ShadowShade;
                float thin = 1f - k;

                PaintAt(overlayRoot, puffSprite, ref used, at,
                    new Color(shade.r, shade.g, shade.b, 0.80f * Mathf.Pow(thin, 1.3f)), 11,
                    tileSize * (1.15f + k * 0.95f), -38f - k * 30f);

                PaintAt(overlayRoot, puffSprite, ref used, at,
                    new Color(shade.r, shade.g, shade.b, 0.95f * Mathf.Pow(thin, 1.7f)), 11,
                    tileSize * (0.85f + k * 0.75f), k * 24f);

                PaintAt(overlayRoot, burstSprite, ref used, at,
                    new Color(shade.r, shade.g, shade.b, 0.60f * thin), 11,
                    tileSize * (0.80f + (1f - thin * thin) * 1.15f), -k * 70f);
            }
        }

        /// <summary>The wind-up on the staff, and the stroke that answers it.</summary>
        const float GatherFrom = 0.02f;
        const float GatherTo = 0.24f;
        const float ReleaseTo = 0.36f;
        const float StrikeAt = 0.38f;
        const float StrikeTo = 0.56f;
        const float AfterglowTo = 0.82f;

        /// <summary>
        /// How far in front of a figure and how far above it a raised implement's head sits, in
        /// tiles. Taken off the Mage's staff, where the orb is drawn, but written as a place on a
        /// body rather than as that class's measurement - anything that raises something to cast
        /// raises it to about here, and a per-class table of hand positions is a table that would
        /// have to be kept in step with four painters.
        /// </summary>
        static readonly Vector2 CastPoint = new Vector2(0.22f, 0.40f);

        /// <summary>
        /// A bolt out of nothing: the caster gathers it on their staff, lets it go, and it comes
        /// down somewhere else entirely.
        ///
        /// There is no travel to draw between the two. The caster may be on the far side of the map
        /// and is very often not visible at all - that is the whole skill - so the two halves are
        /// gated separately and either can play without the other. Seen from the target's end it is
        /// a strike out of a clear sky, which is exactly what being hit by this is.
        ///
        /// <paramref name="facing"/> puts the gather on the right side of the body, because the
        /// figure holding the staff may be mirrored.
        ///
        /// The wind-up is drawn in <c>sparkSprite</c> and the arc colour rather than in whatever
        /// the class throws. It used to take the caster's projectile, which for the Mage is an
        /// ember with a tail: the caster lobbed a small fading firebolt into the air and lightning
        /// came down a board away. What is gathered here is the stroke that lands, so it is lit as
        /// that stroke and not as the class's fire.
        /// </summary>
        void DrawBolt(ref int used, Vector3 caster, Vector3 at, float t, bool casterSeen,
            bool targetSeen, float facing)
        {
            var arc = new Color(0.72f, 0.86f, 1f);

            if (casterSeen && sparkSprite != null && t <= ReleaseTo)
            {
                Vector3 head = caster + new Vector3(CastPoint.x * facing, CastPoint.y, 0f) * tileSize;

                if (t < GatherTo)
                {
                    // Winding up: a mote swelling on the staff head, with a soft glow behind it so
                    // the gather reads at a glance rather than as one small dot getting larger.
                    float k = Mathf.InverseLerp(GatherFrom, GatherTo, t);

                    PaintAt(overlayRoot, puffSprite, ref used, head,
                        new Color(arc.r, arc.g, arc.b, k * 0.5f), 7,
                        tileSize * (0.20f + k * 0.45f), 0f);

                    PaintAt(overlayRoot, sparkSprite, ref used, head, arc, 7,
                        tileSize * (0.14f + k * 0.34f), k * 220f);
                }
                else
                {
                    // Released: straight up off the staff and gone. It is not travelling to the
                    // target - nothing crosses the ground between here and there - so it leaves
                    // the frame rather than heading anywhere.
                    float k = Mathf.InverseLerp(GatherTo, ReleaseTo, t);

                    PaintAt(overlayRoot, sparkSprite, ref used,
                        head + new Vector3(0f, tileSize * k * 0.9f, 0f),
                        new Color(arc.r, arc.g, arc.b, 1f - k), 7,
                        tileSize * 0.48f * (1f - k * 0.5f), k * 220f);
                }
            }

            if (!targetSeen) return;

            // Collapsing inwards, not expanding: what gathers over the tile before the stroke is
            // the strike arriving, not the damage radiating.
            if (t >= 0.20f && t < StrikeAt)
            {
                float k = Mathf.InverseLerp(0.20f, StrikeAt, t);
                PaintAt(overlayRoot, burstSprite, ref used, at,
                    new Color(arc.r, arc.g, arc.b, k * 0.75f), 7,
                    tileSize * (2.4f - k * 1.5f), k * 90f);
            }

            if (t < StrikeAt || t > AfterglowTo) return;

            if (t <= StrikeTo && lightningSprites != null && lightningSprites.Length > 0)
            {
                float k = Mathf.InverseLerp(StrikeAt, StrikeTo, t);

                // Three flashes down the same channel: hard, dim, hard again, then out. That is
                // what lightning does, and it is what stops a single even fade from reading as a
                // line somebody drew.
                int flash = k < 0.18f ? 0 : k < 0.30f ? 1 : k < 0.46f ? 2 : 3;

                float bright = flash == 0 ? 1f
                             : flash == 1 ? 0.30f
                             : flash == 2 ? 0.95f
                             : 1f - Mathf.InverseLerp(0.46f, 1f, k);

                // A different stroke per flash, so the channel is redrawn rather than re-lit. The
                // dim flash and the one after it share a stroke: that pair is one bolt guttering,
                // where the first and the last are separate strikes.
                int[] order = { 0, 1, 1, 2 };
                Sprite stroke = lightningSprites[order[flash] % lightningSprites.Length];

                PaintAt(overlayRoot, stroke, ref used,
                    at + new Vector3(0f, tileSize * LightningHeight * 0.5f, 0f),
                    new Color(1f, 1f, 1f, bright), 7,
                    new Vector2(tileSize * 0.85f, tileSize * LightningHeight), 0f);
            }

            // What is left on the tile once the stroke has gone.
            float g = Mathf.InverseLerp(StrikeAt, AfterglowTo, t);
            PaintAt(overlayRoot, puffSprite, ref used, at,
                new Color(1f, 1f, 1f, (1f - g) * 0.9f), 7, tileSize * (0.35f + g * 0.6f), 0f);
        }

        /// <summary>Tiles of sky the stroke comes out of.</summary>
        const float LightningHeight = 2.8f;

        /// <summary>
        /// A beam discharging down its own line: the same three strokes the Mage's bolt flashes,
        /// laid on their side and stretched from the caster to the far end of what was actually
        /// struck.
        ///
        /// The strokes are painted top-to-bottom like the Mage's, so they are rotated onto the
        /// line rather than redrawn along it. That is deliberate reuse - a zigzag authored for a
        /// vertical fall has its kinks in the right places for any straight run, and a second set
        /// drawn horizontally would be two shapes to keep in step.
        ///
        /// **Its length comes from <see cref="MatchController.BeamCells"/>, not from the tile that
        /// was aimed at.** A beam stopped by a crag has to be drawn stopping at the crag: drawn to
        /// the target regardless, the animation would show it sweeping through ground the log says
        /// it never reached, which is the animation contradicting the log - the same trap the
        /// blast's flight cutoff exists to avoid.
        ///
        /// Unlike the preview there is no fog softening at the far end. This plays only over tiles
        /// the turn has already resolved on, and where it stopped is public: everyone watching saw it
        /// stop. Where it *started* is not. A discharge drawn from the caster's tile to a viewer who
        /// cannot see that tile points straight at someone the log is careful not to name, so for
        /// them it comes out of the fog half a tile before the first struck tile they can see.
        /// </summary>
        void DrawBeam(ref int used, MatchController match, FogOfWar fog, int from, int target,
            SkillDef skill, float t)
        {
            match.BeamCells(skill, from, target, beamDrawn);
            if (beamDrawn.Count == 0) return;

            Vector3 origin = CellToWorld(from);
            Vector3 end = CellToWorld(beamDrawn[beamDrawn.Count - 1]);
            Vector3 along = end - origin;
            float length = along.magnitude;
            if (length <= 0.0001f) return;

            // A conjured blade rather than a discharge, swung over the span the beam actually
            // reached - no further. The sprite is drawn grip-at-centre with its point at 0.93 of
            // the way to the edge, so a sprite n tiles across reaches 0.465n from the pivot; the
            // sum below inverts that for a point landing half a tile past the last square struck.
            //
            // Half a tile, not more. A blade that stops dead on a tile centre reads as parried,
            // and one that carries a whole tile past the last thing it hit is swinging at ground
            // the skill does not touch.
            //
            // The swing is narrow as well as short. Both numbers used to be the Knight's, and his
            // are right for what his blow covers: forty-five degrees either side of the aim is
            // ninety in total, which is exactly the three tiles of the ring a cleave strikes. A
            // beam strikes a straight line, so the same arc fanned the blade across ground the
            // skill never touches - the size was only half of why it looked too big.
            if (skill.Look == BeamLook.Sweep)
            {
                const float tipFraction = 0.465f;
                const float sweepArc = 17f;
                float tiles = length / Mathf.Max(tileSize, 0.0001f) + 0.5f;
                DrawWeaponArc(ref used, origin, end, t, sweepSprite, tiles / tipFraction, sweepArc, true);
                return;
            }

            if (t < StrikeAt || t > AfterglowTo) return;
            if (eldritchSprites == null || eldritchSprites.Length == 0) return;

            Vector3 start = origin;
            if (fog != null && !fog.IsVisible(from))
            {
                int first = -1;
                for (int i = 0; i < beamDrawn.Count && first < 0; i++)
                    if (fog.IsVisible(beamDrawn[i])) first = i;
                if (first < 0) return;

                start = CellToWorld(beamDrawn[first]) - along.normalized * (tileSize * 0.5f);
            }

            // Half a tile past the last struck square, so the discharge covers the tile it ends on
            // rather than stopping dead at its centre.
            float span = Vector3.Distance(start, end) + tileSize * 0.5f;
            float angle = Mathf.Atan2(along.y, along.x) * Mathf.Rad2Deg - 90f;
            Vector3 middle = start + along.normalized * (span * 0.5f);

            if (t <= StrikeTo)
            {
                float k = Mathf.InverseLerp(StrikeAt, StrikeTo, t);

                // Hard, dim, hard again, then out - the Mage's own cadence, for the same reason:
                // one even fade reads as a line somebody drew rather than as something discharging.
                int flash = k < 0.18f ? 0 : k < 0.30f ? 1 : k < 0.46f ? 2 : 3;
                float bright = flash == 0 ? 1f
                             : flash == 1 ? 0.30f
                             : flash == 2 ? 0.95f
                             : 1f - Mathf.InverseLerp(0.46f, 1f, k);

                int[] order = { 0, 1, 1, 2 };
                Sprite stroke = eldritchSprites[order[flash] % eldritchSprites.Length];

                PaintAt(overlayRoot, stroke, ref used, middle,
                    new Color(1f, 1f, 1f, bright), 7,
                    new Vector2(tileSize * 0.8f, span), angle);
            }

            // What is left on each tile it crossed once the discharge has gone.
            float g = Mathf.InverseLerp(StrikeAt, AfterglowTo, t);
            for (int i = 0; i < beamDrawn.Count; i++)
            {
                if (fog != null && !fog.IsVisible(beamDrawn[i])) continue;
                PaintAt(overlayRoot, puffSprite, ref used, CellToWorld(beamDrawn[i]),
                    new Color(eldritchTint.r, eldritchTint.g, eldritchTint.b, (1f - g) * 0.55f), 7,
                    tileSize * (0.3f + g * 0.45f), 0f);
            }
        }

        /// <summary>The view's own list, so it never shares the resolver's mid-walk.</summary>
        readonly List<int> beamDrawn = new List<int>();

        void DrawBlink(ref int used, Vector3 from, Vector3 to, float t)
        {
            // The puff changes tiles as the figure does, so it is never left marking an empty one.
            const float gone = MatchController.ArriveAt;
            if (t < gone)
            {
                float k = Mathf.InverseLerp(0f, gone, t);
                PaintAt(overlayRoot, puffSprite, ref used, from,
                    new Color(0.55f, 0.45f, 0.70f, 1f - k), 7, tileSize * (0.6f + k * 0.6f), 0f);
                return;
            }

            float j = Mathf.InverseLerp(gone, 1f, t);
            PaintAt(overlayRoot, puffSprite, ref used, to,
                new Color(0.55f, 0.45f, 0.70f, 1f - j), 7, tileSize * (0.6f + j * 0.6f), 0f);
        }

        // ------------------------------------------------------------ the field

        /// <summary>
        /// Mist drifting over the ground it has taken.
        ///
        /// The dead ground was already unmistakable - stained and burned down, breathing - but it
        /// was a colour, and a colour reads as a marking on the board. This is the same ground
        /// with something moving over it: long low banks of haze, one for roughly every third dead
        /// tile, each drifting on its own hash so the field rolls instead of pulsing in step.
        ///
        /// Drawn in the glow, stretched wide - not the puff. The puff is a cluster of hard-edged
        /// lobes, right for smoke thrown up by something, and laid over the mist it read as pink
        /// cotton set down on the corners of the board. Haze has no edge to draw.
        ///
        /// Only over explored ground, as the stain is. Fog wins over the mist.
        /// </summary>
        void RenderMist(MatchController match, FogOfWar fog, ref int used)
        {
            if (glowSprite == null) return;

            // Greyed off the stain's own colour, so it sits over the burnt ground as vapour
            // rather than as a brighter patch of the same red.
            Color haze = Color.Lerp(outsideZoneTint, new Color(0.78f, 0.78f, 0.86f), 0.55f);
            float time = Time.time;

            // Kept a little inside the board, so a bank on the last column does not hang out
            // past the rim by half its own length.
            float reachX = (width * 0.5f - 0.9f) * tileSize, reachY = (height * 0.5f - 0.35f) * tileSize;
            Vector3 middle = transform.position;

            // Thinner as the ring closes. Early on the mist is a border and the haze over it is a
            // long way from anything; in the last rings it is most of the board, and a field of
            // slow lights round the two or three tiles a fight is happening on was the loudest
            // thing on screen.
            float closing = Mathf.Lerp(0.55f, 1f, Mathf.InverseLerp(1f, 4f, match.ZoneRadius));

            int centreX = match.ZoneCenter % width, centreY = match.ZoneCenter / width;

            for (int cell = 0; cell < tiles.Length; cell++)
            {
                if (!fog.IsExplored(cell) || match.IsInZone(cell)) continue;
                if (Scatter(cell, 31) > 0.30f) continue;

                // Not near the ring's own edge. A bank lying across the boundary softens the one
                // line on the board that must stay hard - which ground costs health and which does
                // not - and one drifting just outside it moves in the corner of the eye of whoever
                // is fighting inside. So the haze comes in gradually, from nothing a tile and a
                // half out to its full strength three tiles further, and the stain alone marks
                // the edge.
                float dx = cell % width - centreX, dy = cell / width - centreY;
                float beyond = Mathf.Sqrt(dx * dx + dy * dy) - match.ZoneRadius;
                float depth = Mathf.InverseLerp(1.5f, 4.5f, beyond);
                if (depth <= 0f || BordersSafeGround(match, cell)) continue;

                // Slow, and not far: it is the movement more than the brightness that pulls at
                // the eye, so a bank shifts by a fifth of a tile over twenty seconds or so.
                float phase = Scatter(cell, 32) * Mathf.PI * 2f;
                Vector3 at = CellToWorld(cell) + new Vector3(
                    Mathf.Sin(time * 0.17f + phase) * 0.22f,
                    Mathf.Cos(time * 0.12f + phase * 1.7f) * 0.12f, 0f) * tileSize;

                at.x = Mathf.Clamp(at.x, middle.x - reachX, middle.x + reachX);
                at.y = Mathf.Clamp(at.y, middle.y - reachY, middle.y + reachY);

                float swell = 0.5f + 0.5f * Mathf.Sin(time * 0.32f + phase * 2.3f);
                haze.a = mistHazeAlpha * (0.6f + 0.4f * swell) * depth * closing;

                PaintAt(overlayRoot, glowSprite, ref used, at, haze, 1,
                    new Vector2(tileSize * (1.7f + Scatter(cell, 33) * 0.6f), tileSize * (0.85f + swell * 0.12f)), 0f);
            }
        }

        /// <summary>Whether any of the eight tiles round <paramref name="cell"/> is still safe ground.</summary>
        bool BordersSafeGround(MatchController match, int cell)
        {
            int cx = cell % width, cy = cell / width;
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int x = cx + dx, y = cy + dy;
                    if ((dx == 0 && dy == 0) || x < 0 || y < 0 || x >= width || y >= height) continue;
                    if (match.IsInZone(y * width + x)) return true;
                }
            return false;
        }

        /// <summary>
        /// Ground a blast left burning: a glow on the tile and two trails of flame on it, each
        /// tongue flickering on its own hash. What a tile of it looks like is
        /// <see cref="PaintFire"/>'s.
        ///
        /// The trails sit behind and before where a fighter stands and are drawn under them - a
        /// flame over a unit hides the unit, which is the one thing on a burning tile worth
        /// seeing. **Only on tiles the viewer can see**: a fire on ground the fog is holding
        /// reports that ground, the same as the blast that lit it.
        ///
        /// A fire lit this turn is in the state from the moment the turn resolves, a beat before
        /// the blast that lights it is drawn landing. <see cref="LitThisTurn"/> holds it back
        /// until then, for the reason a bird cast this turn is not drawn perched while it flies.
        /// And one that went out this turn left the state at that same moment, a beat before its
        /// last bite is drawn: <see cref="MatchController.FiresOut"/> keeps it burning until the
        /// turn has been played, and it dies down over the end of it.
        /// </summary>
        void RenderFires(MatchController match, FogOfWar fog, ref int used)
        {
            if (flameSprite == null) return;

            bool playing = match.Phase == MatchPhase.Resolving;

            for (int f = 0; f < match.Fires.Count; f++)
            {
                int cell = match.Fires[f].Cell;
                if (!fog.IsVisible(cell)) continue;
                if (playing && match.BlowT < BlastAt && LitThisTurn(match, cell)) continue;

                // Guttering on its last turn, so "this goes out" can be read off the board.
                PaintFire(cell, match.Fires[f].Turns <= 1 ? 0.72f : 1f, ref used);
            }

            if (!playing) return;

            for (int f = 0; f < match.FiresOut.Count; f++)
            {
                int cell = match.FiresOut[f];
                if (!fog.IsVisible(cell)) continue;

                // Lit again by this turn's blast: the old fire stands until the new one lands.
                if (match.FireAt(cell) != null)
                {
                    if (match.BlowT < BlastAt) PaintFire(cell, 0.72f, ref used);
                    continue;
                }

                PaintFire(cell, 0.72f * (1f - Mathf.InverseLerp(0.80f, 1f, match.BlowT)), ref used);
            }
        }

        /// <summary>How many tongues each of a trail's three layers carries.</summary>
        const int FireRow = 4;

        /// <summary>Scatter keys one trail may use, so two trails on a tile never flicker in step.</summary>
        const int FireKeys = 200;

        /// <summary>
        /// One tile of fire: two short trails of it, one behind where a fighter stands and one
        /// before, set off to opposite sides, under a glow that stays on the tile.
        ///
        /// It was one body of fire from edge to edge along the bottom of the tile, built so that
        /// tiles side by side read as a single line - and they did, as a bar across the foot of
        /// each tile with the rest of the tile unlit, which is a burning skirting board and not
        /// burning ground. Two trails at two heights put fire on the tile's area rather than
        /// along its edge, and each stops well short of the sides, so a burning tile is plainly
        /// that tile and a row of them is a row of fires.
        ///
        /// Each trail keeps what the single body had right - see <see cref="PaintFireTrail"/> -
        /// and which side each leans to is the tile's own hash, so five tiles of one Fireball do
        /// not repeat one arrangement.
        /// </summary>
        void PaintFire(int cell, float strength, ref int used)
        {
            if (strength <= 0.02f) return;

            float time = Time.time;
            Vector3 centre = CellToWorld(cell);

            // Lit ground under both. Wider than the fire and no wider than the tile is long:
            // at 1.6 tiles it washed half of each neighbour, which read as them burning too.
            if (glowSprite != null)
                PaintAt(overlayRoot, glowSprite, ref used, centre,
                    new Color(fireOuter.r, fireOuter.g, fireOuter.b,
                        (0.40f + 0.08f * Mathf.Sin(time * 9f + cell)) * strength), 1, tileSize * 1.18f, 0f);

            float side = Scatter(cell, 30) < 0.5f ? -1f : 1f;
            float drift = (Scatter(cell, 31) - 0.5f) * 0.05f;

            // The far one first and smaller: it is further off, and the near one overlaps it.
            // Offset and length together keep the outermost tongue inside the tile's own edge.
            PaintFireTrail(cell, 0, centre + new Vector3(-side * 0.10f + drift, 0.07f, 0f) * tileSize,
                0.42f, 0.74f, strength, ref used);
            PaintFireTrail(cell, FireKeys, centre + new Vector3(side * 0.10f - drift, -0.30f, 0f) * tileSize,
                0.46f, 0.88f, strength, ref used);

            // Sparks going up off it. Each climbs on its own clock and is gone at the top.
            if (glowSprite == null) return;
            for (int spark = 0; spark < 3; spark++)
            {
                float life = Mathf.Repeat(time * (0.55f + Scatter(cell, 90 + spark) * 0.35f) + Scatter(cell, 93 + spark), 1f);
                Vector3 at = centre + new Vector3((Scatter(cell, 96 + spark) - 0.5f) * 0.6f
                    + Mathf.Sin(time * 3f + spark) * 0.04f, -0.15f + life * 0.62f, 0f) * tileSize;

                PaintAt(overlayRoot, glowSprite, ref used, at,
                    new Color(fireInner.r, fireInner.g, fireInner.b, (1f - life) * 0.9f * strength), 9,
                    tileSize * 0.09f, 0f);
            }
        }

        /// <summary>
        /// One trail of fire, <paramref name="span"/> tiles long with its foot at
        /// <paramref name="foot"/>: a white-hot bed along the ground and three banks of flame
        /// standing on it, each lower and paler than the one behind - dark red tips at the back,
        /// orange through the middle, yellow licking up off the bed.
        ///
        /// A body of fire rather than flames. It began as three tongues round the tile, and that
        /// was a count of candles: what makes fire read as fire is that it is brightest and
        /// unbroken at the bottom and only comes apart at the top. So the tongues are wide
        /// enough to overlap into one mass and share a base. <paramref name="size"/> scales the
        /// whole of it, and <paramref name="keys"/> is this trail's own run of scatter keys.
        /// </summary>
        void PaintFireTrail(int cell, int keys, Vector3 foot, float span, float size, float strength, ref int used)
        {
            float time = Time.time;

            // The bed: flat and nearly white, under everything standing on it.
            if (glowSprite != null)
                PaintAt(overlayRoot, glowSprite, ref used, foot + new Vector3(0f, 0.07f * size, 0f) * tileSize,
                    new Color(1f, 0.93f, 0.66f, 0.85f * strength), 8,
                    new Vector2(tileSize * span * 1.30f, tileSize * 0.34f * size), 0f);

            for (int layer = 0; layer < 3; layer++)
            {
                // Back to front: tall and red, then orange, then short and yellow.
                Color tint = layer == 0 ? new Color(0.86f, 0.17f, 0.05f, 0.92f) : layer == 1 ? fireOuter : fireInner;
                float tall = (layer == 0 ? 0.62f : layer == 1 ? 0.48f : 0.31f) * size;

                for (int tongue = 0; tongue < FireRow; tongue++)
                {
                    int key = keys + layer * FireRow + tongue;
                    float phase = Scatter(cell, 40 + key) * Mathf.PI * 2f;
                    float flick = 0.5f + 0.5f * Mathf.Sin(time * (7f + Scatter(cell, 60 + key) * 7f) + phase);
                    float lean = Mathf.Sin(time * 3.7f + phase) * 12f + (Scatter(cell, 100 + key) - 0.5f) * 14f;

                    // Evenly along the trail and then shaken off the spot. Each layer is shifted
                    // half a step against the one behind it, so a gap in one is a peak in the next.
                    float along = (tongue + 0.5f + (layer % 2) * 0.5f - 0.25f
                                   + (Scatter(cell, 50 + key) - 0.5f) * 0.7f) / FireRow - 0.5f;

                    // Lower towards the ends, so a trail tapers out rather than stopping square.
                    float taper = 1f - 0.45f * Mathf.Abs(along) * 2f;

                    float height = tileSize * tall * taper * (0.62f + Scatter(cell, 80 + key) * 0.38f)
                                   * (0.78f + flick * 0.32f) * strength;
                    float wide = tileSize * (0.24f + Scatter(cell, 120 + key) * 0.08f) * size;

                    PaintAt(overlayRoot, flameSprite, ref used,
                        foot + new Vector3(along * tileSize * span, height * 0.42f, 0f), tint, 8 + (layer > 0 ? 1 : 0),
                        new Vector2(wide, height), lean);
                }
            }
        }

        /// <summary>Whether a blast cast in the turn now playing is what set <paramref name="cell"/> alight.</summary>
        bool LitThisTurn(MatchController match, int cell)
        {
            if (match.TurnActions == null || match.TurnTargets == null) return false;

            for (int i = 0; i < match.Units.Count; i++)
            {
                if (i >= match.TurnActions.Length || i >= match.TurnTargets.Length) continue;

                SkillDef cast = ClassLibrary.Get(match.Units[i].Class)
                    .SkillAt(ClassLibrary.SkillSlot((OrderType)match.TurnActions[i]));
                if (cast == null || !cast.Burns) continue;

                match.BlastCells(cast, match.TurnTargets[i], blastCells);
                if (blastCells.Contains(cell)) return true;
            }
            return false;
        }

        /// <summary>How high over its tile the relic hangs, in tiles - clear of a fighter standing under it.</summary>
        const float RelicHeight = 0.46f;

        /// <summary>Made on demand and kept, like the cover figure. The turns left before the relic can be taken.</summary>
        TMPro.TextMeshPro relicLabel;

        Camera boardCamera;

        /// <summary>
        /// The relic: light on its tile, the cup hanging over it, and the turns left before it can
        /// be taken.
        ///
        /// **Drawn for everyone, through the fog.** Nearly everything else here asks the fog first,
        /// and this must not: a relic is a place and a time the whole room is told, and one that
        /// only showed to whoever could already see the tile would be an objective for the nearest
        /// fighter and a rumour for the rest. The one thing it gives away is that its tile can be
        /// stood on, which the announcement gave away first.
        ///
        /// It hangs above the tile rather than sitting on it, so a fighter standing there does not
        /// cover it - and it does not ask whether anyone is: drawn the same over an empty tile and
        /// over a hidden Rogue, it cannot say which it is over.
        ///
        /// While the turn that took it is still playing it is drawn where it lay, and then leaving:
        /// by the time the result arrives the relic is already gone from the state.
        /// </summary>
        void RenderRelic(MatchController match, ref int used)
        {
            bool playing = match.Phase == MatchPhase.Resolving;
            int left = match.RelicTurnsLeft;
            int cell = match.Relic != null && match.Relic.Present ? match.Relic.Cell : -1;

            // Leaving this turn: still lying until the blows have landed, then lifted or lost.
            float leaving = 0f;
            bool taken = false;
            if (playing && match.RelicGoneFrom >= 0)
            {
                cell = match.RelicGoneFrom;
                left = 0;
                taken = match.RelicTakenBy >= 0;
                leaving = Mathf.InverseLerp(0.50f, 0.98f, match.BlowT);
            }

            if (cell < 0 || relicSprite == null || glowSprite == null)
            {
                HideRelicLabel();
                return;
            }

            Vector3 ground = CellToWorld(cell);
            float time = Time.time;

            // Quicker as it nears, and steady once it can be taken: the pulse is the countdown
            // for anyone not reading the number.
            // Whether it is lying there to be taken. Until then it is a place being pointed out
            // rather than a thing to take, and it is drawn as one: the cup a ghost of itself and
            // its light held down. That lasts through the turn its count reads 1, too. Ending
            // that turn on its tile does lift it, and it came up solid for that turn once - which
            // read as a relic you could already have, a turn before anyone could.
            bool ready = left <= 0;
            float ripe = ready ? 1f : relicUnripeLight;

            // Held dead steady until then. It used to pulse the whole time, quicker as the turn
            // neared, and a ghost that brightens and dims reads as one that is coming and going -
            // the number over it is the countdown, and the one change is the one that matters.
            const float rate = 2.2f;
            float beat = ready ? 0.5f + 0.5f * Mathf.Sin(time * rate) : 0.5f;
            float alive = 1f - leaving;

            Color light = relicLight;

            // The pool it stands in, and a shaft up through it. The shaft is the glow stretched
            // tall: what makes it read from across the board, where a cup alone is four pixels.
            light.a = (0.42f + 0.25f * beat) * ripe * alive;
            PaintAt(overlayRoot, glowSprite, ref used, ground, light, 1, tileSize * (2.1f + 0.25f * beat), 0f);

            light.a = (0.22f + 0.16f * beat) * ripe * alive;
            PaintAt(overlayRoot, glowSprite, ref used, ground + new Vector3(0f, tileSize * 1.05f, 0f), light, 11,
                new Vector2(tileSize * 0.95f, tileSize * 3.2f), 0f);

            // Lifted: the light bursts and the cup goes up with it. Lost: it only fades.
            if (taken && leaving > 0f)
            {
                light.a = Mathf.Pow(1f - leaving, 1.4f) * 0.85f;
                PaintAt(overlayRoot, glowSprite, ref used, ground, light, 11, tileSize * (1.2f + leaving * 2.6f), 0f);
                PaintAt(overlayRoot, burstSprite, ref used, ground, light, 11, tileSize * (0.8f + leaving * 2.2f), leaving * 50f);
            }

            float bob = Mathf.Sin(time * 2.1f) * 0.045f;
            float rise = taken ? leaving * 0.9f : 0f;
            // The cup fills about half its sprite, so a tile's worth of sprite is half a tile of
            // cup - which is the size a fighter's head is, and about the least that reads.
            float cupSize = tileSize * (ready ? 1.0f : 0.86f) * (1f + (ready ? beat * 0.04f : 0f));

            PaintAt(overlayRoot, relicSprite, ref used,
                ground + new Vector3(0f, tileSize * (RelicHeight + bob + rise), 0f),
                new Color(1f, 1f, 1f, (ready ? 1f : relicUnripeAlpha) * alive), 11, cupSize, 0f);

            ShowRelicCount(left, ground, leaving > 0f);
            PointAtRelic(ground, ready, ref used);
        }

        /// <summary>
        /// The number over a relic that cannot be taken yet: turns left, this one counted, so 1
        /// reads "when this turn ends". Nothing once it is lying there - a relic with no number on
        /// it is one to go and stand on.
        /// </summary>
        void ShowRelicCount(int left, Vector3 ground, bool leaving)
        {
            if (left <= 0 || leaving || aimFont == null)
            {
                HideRelicLabel();
                return;
            }

            if (relicLabel == null)
            {
                var go = new GameObject("Relic count", typeof(RectTransform));
                go.transform.SetParent(overlayRoot, false);

                relicLabel = go.AddComponent<TMPro.TextMeshPro>();
                relicLabel.font = aimFont;
                relicLabel.fontSize = 12f;
                relicLabel.alignment = TMPro.TextAlignmentOptions.Center;
                relicLabel.textWrappingMode = TMPro.TextWrappingModes.NoWrap;
                relicLabel.raycastTarget = false;
                relicLabel.richText = false;
                relicLabel.fontStyle = TMPro.FontStyles.Bold;
                relicLabel.outlineWidth = 0.3f;
                relicLabel.outlineColor = new Color32(20, 12, 6, 255);
                relicLabel.fontMaterial.SetFloat(TMPro.ShaderUtilities.ID_FaceDilate, 0.3f);

                ((RectTransform)go.transform).sizeDelta = new Vector2(3f, 1.4f);

                var mesh = go.GetComponent<MeshRenderer>();
                if (mesh != null) mesh.sortingOrder = AimOrder;
            }

            relicLabel.gameObject.SetActive(true);
            relicLabel.text = left.ToString();
            relicLabel.color = relicLight;
            relicLabel.transform.position = ground + new Vector3(tileSize * 0.40f, tileSize * (RelicHeight + 0.30f), 0f);
            relicLabel.transform.localScale = Vector3.one * popupScale;
        }

        void HideRelicLabel()
        {
            if (relicLabel != null && relicLabel.gameObject.activeSelf) relicLabel.gameObject.SetActive(false);
        }

        /// <summary>
        /// A marker on the edge of the view, towards a relic that is off it.
        ///
        /// On a wide screen the whole board is in view and this never draws. On a phone the camera
        /// follows the fighter eleven tiles across, so a relic on the far side of the map was
        /// announced in a log drawer and drawn nowhere - an objective whose whole point is that
        /// everybody knows where it is, shown to half the room. The cup at the edge says there is
        /// one, and the two dashes say which way.
        /// </summary>
        void PointAtRelic(Vector3 relic, bool ready, ref int used)
        {
            if (boardCamera == null) boardCamera = Camera.main;
            if (boardCamera == null || !boardCamera.orthographic || aimLineSprite == null) return;

            Vector3 eye = boardCamera.transform.position;
            float halfH = boardCamera.orthographicSize, halfW = halfH * boardCamera.aspect;
            float inset = tileSize * 0.55f;

            Vector3 offset = relic - eye;
            if (Mathf.Abs(offset.x) <= halfW - inset * 0.4f && Mathf.Abs(offset.y) <= halfH - inset * 0.4f) return;

            var at = new Vector3(
                eye.x + Mathf.Clamp(offset.x, -halfW + inset, halfW - inset),
                eye.y + Mathf.Clamp(offset.y, -halfH + inset, halfH - inset), relic.z);

            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 4f);
            Color light = relicLight;
            light.a = (0.45f + 0.25f * pulse) * (ready ? 1f : relicUnripeLight);
            PaintAt(overlayRoot, glowSprite, ref used, at, light, AimOrder, tileSize * 1.2f, 0f);

            // A ghost here too, while it is one on its tile: the marker stands in for the relic,
            // and should not say "ready" from the edge of the screen about one that is not.
            PaintAt(overlayRoot, relicSprite, ref used, at,
                new Color(1f, 1f, 1f, ready ? 1f : Mathf.Max(relicUnripeAlpha, 0.55f)), AimOrder, tileSize * 0.74f, 0f);

            // A chevron past the cup, built from the aim line's own dash.
            Vector3 way = (relic - at).normalized;
            float angle = Mathf.Atan2(way.y, way.x) * Mathf.Rad2Deg;
            Vector2 span = aimLineSprite.bounds.size;
            var stroke = new Vector2(
                span.x > 0f ? tileSize * 0.22f / span.x : 1f,
                span.y > 0f ? tileSize * 0.07f / span.y : 1f);
            Vector3 tip = at + way * tileSize * (0.40f + 0.05f * pulse);
            Vector3 across = new Vector3(-way.y, way.x, 0f) * tileSize * 0.065f;

            light.a = 0.95f;
            PaintAt(overlayRoot, aimLineSprite, ref used, tip + across - way * tileSize * 0.07f, light, AimOrder, stroke, angle - 38f);
            PaintAt(overlayRoot, aimLineSprite, ref used, tip - across - way * tileSize * 0.07f, light, AimOrder, stroke, angle + 38f);
        }

        /// <summary>
        /// What the turn left on the fighters it touched, once the blows have landed: a guard that
        /// turned a blow back, and whatever goes up off someone who fell.
        ///
        /// Each asks <see cref="Drawn"/> first, like the health figures do. A light over a tile is
        /// a marker on that tile, and an effect is not exempt from the fog for being decoration.
        /// </summary>
        void RenderAftermath(MatchController match, FogOfWar fog, ref int used)
        {
            if (match.Phase != MatchPhase.Resolving || glowSprite == null) return;

            float t = match.BlowT;
            if (t < hitFlashStart) return;

            for (int i = 0; i < match.Units.Count; i++)
            {
                if (!Drawn(match, fog, i, true)) continue;

                Vector3 at = CellToWorld(match.Units[i].Cell);

                // Riposte: the ward, struck gold, for as long as a parry takes.
                if (match.Marked(i, MatchController.MarkRiposte) && t <= 0.74f)
                {
                    float k = Mathf.InverseLerp(hitFlashStart, 0.74f, t);
                    PaintAt(overlayRoot, wardSprite, ref used, at,
                        new Color(1f, 0.86f, 0.42f, 1f - k), 11, tileSize * (1.05f + k * 0.55f), k * 40f);
                }

                // Fallen this turn: a pale wisp going up off the tile as the figure goes down.
                if (!match.Units[i].Alive && match.AliveAtTurnStart(i) && t >= 0.5f)
                {
                    float k = Mathf.InverseLerp(0.5f, 1f, t);
                    PaintAt(overlayRoot, glowSprite, ref used, at + new Vector3(0f, tileSize * (0.1f + k * 0.9f), 0f),
                        new Color(0.86f, 0.90f, 1f, Mathf.Sin(k * Mathf.PI) * 0.55f), 11,
                        new Vector2(tileSize * (0.55f - k * 0.2f), tileSize * (0.8f + k * 0.8f)), 0f);
                }
            }
        }

        /// <summary>
        /// How far a fighter who fell this turn has gone down: 0 until the blows land, 1 by the
        /// end of the beat. Nothing for anyone who did not fall.
        ///
        /// It used to be drawn faded for the whole playback, from the first frame - which told
        /// everyone watching who was about to die before the blow that did it had been swung.
        /// Now it stands until it is struck and goes down afterwards.
        /// </summary>
        static float FallProgress(MatchController match, int index, bool playing, float from)
        {
            if (!playing || match.Units[index].Alive || !match.AliveAtTurnStart(index)) return 0f;
            return Mathf.InverseLerp(from, 0.96f, match.BlowT);
        }

        /// <summary>1 on the instant a blow lands on this fighter, gone a fifth of a beat later.</summary>
        static float StruckPulse(MatchController match, int index, bool playing, float from)
        {
            int[] change = match.TurnHealthChange;
            if (!playing || change == null || index >= change.Length || change[index] >= 0) return 0f;
            if (match.BlowT < from) return 0f;
            return 1f - Mathf.InverseLerp(from, from + 0.20f, match.BlowT);
        }

        Color HighlightColorFor(OrderType type)
        {
            if (type == OrderType.Move) return moveHighlight;
            if (type == OrderType.Attack) return attackHighlight;
            return skillHighlight;
        }

        void Paint(Transform root, Sprite sprite, ref int used, int cell, Color color, int sortingOrder, float scale)
        {
            PaintAt(root, sprite, ref used, CellToWorld(cell), color, sortingOrder, tileSize * scale, 0f);
        }

        void PaintAt(Transform root, Sprite sprite, ref int used, Vector3 position, Color color,
            int sortingOrder, float size, float rotation)
        {
            PaintAt(root, sprite, ref used, position, color, sortingOrder,
                new Vector2(size, size), rotation);
        }

        /// <summary>Non-square overload - a bird's ground marker is an ellipse, not a circle.</summary>
        void PaintAt(Transform root, Sprite sprite, ref int used, Vector3 position, Color color,
            int sortingOrder, Vector2 size, float rotation)
        {
            if (sprite == null) return;

            while (overlays.Count <= used)
            {
                var go = new GameObject("Overlay " + overlays.Count);
                go.transform.SetParent(root, false);
                overlays.Add(go.AddComponent<SpriteRenderer>());
            }

            SpriteRenderer sr = overlays[used++];
            sr.enabled = true;
            sr.sprite = sprite;
            sr.color = color;
            sr.sortingOrder = sortingOrder;
            sr.transform.position = position;
            sr.transform.localScale = new Vector3(size.x, size.y, 1f);
            sr.transform.localRotation = Quaternion.Euler(0f, 0f, rotation);
        }

        void RenderUnits(MatchController match, FogOfWar fog)
        {
            while (units.Count < match.Units.Count)
            {
                var go = new GameObject("Unit " + units.Count);
                go.transform.SetParent(unitRoot, false);
                var sr = go.AddComponent<SpriteRenderer>();
                sr.sortingOrder = 10;
                units.Add(sr);

                var ringGo = new GameObject("Ring " + rings.Count);
                ringGo.transform.SetParent(unitRoot, false);
                var ring = ringGo.AddComponent<SpriteRenderer>();
                ring.sprite = markerSprite;
                ring.sortingOrder = 8;
                rings.Add(ring);

                facings.Add(1f);
            }

            int localIndex = match.LocalUnitIndex();
            bool playing = match.Phase == MatchPhase.Resolving;
            float t = playing ? Mathf.Clamp01(match.ResolveT) : 1f;

            for (int i = 0; i < units.Count; i++)
            {
                if (i >= match.Units.Count)
                {
                    units[i].enabled = false;
                    rings[i].enabled = false;
                    continue;
                }

                UnitState unit = match.Units[i];
                bool isLocal = i == localIndex;
                bool show = Drawn(match, fog, i, playing);

                OrderType action = ActionFor(match, i);

                // Turned by the last thing that had a side to it, and left there. Kept up to date
                // even for a figure that is not drawn, so one that struck west behind the fog is
                // already facing west the turn it walks back into sight.
                float turned = FacingFor(match, fog, i, action, playing);
                if (turned != 0f) facings[i] = turned;

                // A guard answering a blow turns on whoever struck it - on the beat it answers,
                // not at the top of the playback, where it would say a blow was coming.
                float parry = ParryProgress(match, i, playing);
                int struckFrom = parry >= 0f ? ParryTarget(match, fog, i, playing) : -1;
                if (struckFrom >= 0)
                {
                    int side = match.Map.X(struckFrom) - match.Map.X(unit.Cell);
                    if (side != 0) facings[i] = Mathf.Sign(side);
                }

                units[i].enabled = show;
                rings[i].enabled = show;
                if (!show) continue;

                UnitPose pose = playing ? ClassLibrary.PoseFor(unit.Class, action) : UnitPose.Idle;
                if (parry >= 0f) pose = UnitPose.Parry;

                units[i].sprite = SpriteForUnit(unit.Class, pose);

                // Your own piece only fades halfway. Losing track of it in the woods is a bug, not
                // concealment - and the dark classes at full fade are very close to invisible on
                // that tile.
                float cover = ConcealmentFor(match, i, t, playing);
                float floor = isLocal ? Mathf.Lerp(1f, concealedAlpha, 0.5f) : concealedAlpha;
                float hidden = Mathf.Lerp(1f, floor, cover);

                float vanished = unit.Hidden ? vanishedAlpha : 1f;

                // Out of hiding this turn: the figure comes up through the shadow as it lifts -
                // from nothing for an onlooker, and from the faded piece its own player has been
                // steering - rather than standing there whole with a cloud going off it.
                float unveiled = UnveilProgress(match, i, playing);
                if (unveiled < 1f) vanished = Mathf.Lerp(isLocal ? vanishedAlpha : 0f, 1f, unveiled);

                // Struck, and - if this is the turn it fell - going down. Both wait for the beat
                // the blows land on: nothing about a figure should say what is about to hit it.
                float struck = StruckPulse(match, i, playing, hitFlashStart);
                float fallen = FallProgress(match, i, playing, hitFlashStart);
                float down = fallen * fallen * (3f - 2f * fallen);

                Color body = Color.Lerp(Color.white, struckTint, struck);
                body.a = hidden * vanished * (1f - fallen * fallen);
                units[i].color = body;

                Vector3 position = PositionFor(match, fog, i, action, t, playing);

                // The shield goes out at the striker and comes home. The guard itself never
                // leaves its tile - this is the reach of an arm, drawn on the whole figure
                // because the figure is one sprite.
                if (struckFrom >= 0)
                {
                    Vector3 toward = CellToWorld(struckFrom) - CellToWorld(unit.Cell);
                    if (toward.sqrMagnitude > 0.0001f)
                        position += toward.normalized * ParryCurve(parry) * parryReach * tileSize;
                }

                // A jolt, not a movement: a few hundredths of a tile, gone with the flush.
                Vector3 jolt = new Vector3(Mathf.Sin(Time.time * 85f) * tileSize * 0.045f * struck,
                    -tileSize * 0.16f * down, 0f);
                units[i].transform.position = position + jolt;

                // Over backwards, away from whatever it was facing.
                units[i].transform.localRotation = Quaternion.Euler(0f, 0f, facings[i] * 78f * down);

                // The facing is held between turns, not just while the blow plays. A unit that
                // spun back to face right the moment its swing finished read as the animation
                // being over rather than as the unit standing where it left off.
                float span = tileSize * 1.02f;
                units[i].transform.localScale = new Vector3(span * facings[i], span, 1f);

                rings[i].transform.position = position + new Vector3(0f, -tileSize * 0.34f, 0f);
                rings[i].transform.localScale = new Vector3(tileSize * 0.62f, tileSize * 0.26f, 1f) * (1f - down);
                // The ring fades with the figure. Leaving it solid would keep pointing at exactly the
                // unit the woods are meant to be hiding.
                Color ring = isLocal ? new Color(1f, 0.85f, 0.30f, 0.95f) : Ink.PlayerColor(unit.ActorNumber);

                // Your own ring beats red once you are down to your last third: the health figure
                // is in a panel, and the piece you are steering is where you are looking.
                if (isLocal && unit.Alive && unit.Hp * 3 <= ClassLibrary.Get(unit.Class).MaxHp)
                    ring = Color.Lerp(ring, new Color(1f, 0.30f, 0.26f, 0.95f), 0.5f + 0.5f * Mathf.Sin(Time.time * 5f));

                ring.a *= hidden * vanished * (1f - down);
                rings[i].color = ring;
            }
        }

        /// <summary>The beat a parry is over by, on the blow clock. The ward's gold flash is gone a moment before.</summary>
        const float ParryUntil = 0.80f;

        /// <summary>
        /// How far through its parry a guard is, 0 to 1, or -1 when it is not parrying: it turned
        /// no blow back this turn, the blow has not landed yet, or the parry is over.
        ///
        /// It starts on <see cref="hitFlashStart"/>, the beat the blow that provoked it lands on,
        /// for the reason nothing else about a figure moves before then - a shield that came up
        /// early would say a blow was on its way. And not for a guard that fell this turn: going
        /// down is the last thing a figure does, and it does it from the pose it was struck in.
        /// </summary>
        float ParryProgress(MatchController match, int index, bool playing)
        {
            if (!playing || !match.Marked(index, MatchController.MarkRiposte)) return -1f;
            if (!match.Units[index].Alive) return -1f;

            float t = match.BlowT;
            if (t < hitFlashStart || t > ParryUntil) return -1f;
            return Mathf.InverseLerp(hitFlashStart, ParryUntil, t);
        }

        /// <summary>
        /// The tile of whoever this guard turned a blow back on, or -1 - and -1 as well when the
        /// player sitting here cannot see them.
        ///
        /// The same fog rule as <see cref="ShoveTarget"/>, and it has no exception for your own
        /// Knight. A shield thrown out to the north-east says somebody is standing to the
        /// north-east, as plainly as drawing them would, and the log already keeps a striker it
        /// cannot see anonymous even to the fighter it struck. So an unseen striker gets the
        /// parry with no direction to it: the pose, on the spot, facing the way it already was.
        ///
        /// Where the striker stood when the blow landed, which is not always where the turn left
        /// them: a beam from a third fighter can have driven them off that tile since.
        /// </summary>
        static int ParryTarget(MatchController match, FogOfWar fog, int index, bool playing)
        {
            int[] onto = match.TurnedBackOn;
            if (!playing || onto == null || index >= onto.Length) return -1;

            int striker = onto[index];
            if (striker < 0 || striker >= match.Units.Count) return -1;
            if (!Drawn(match, fog, striker, playing)) return -1;

            int thrownFrom = KnockedFrom(match, striker, playing);
            return thrownFrom >= 0 ? thrownFrom : match.Units[striker].Cell;
        }

        /// <summary>
        /// How far out the shield is, as a fraction of <see cref="parryReach"/>: out in the first
        /// fifth, held, and home by the end.
        ///
        /// Out fast and back slowly, which is the opposite of a lunge and the point of the
        /// difference. A lunge is a sine - the striker chooses to go and chooses to come back. A
        /// parry is a reaction: it has to be all the way out on the frame the blow arrives or it
        /// reads as the Knight flinching after being hit, and the hold is what lets the eye
        /// catch the two figures against each other before either moves again.
        /// </summary>
        static float ParryCurve(float k)
        {
            const float outBy = 0.22f, heldTo = 0.45f;

            if (k < outBy)
            {
                float a = 1f - k / outBy;
                return 1f - a * a * a;
            }
            if (k < heldTo) return 1f;

            float b = (k - heldTo) / (1f - heldTo);
            return 1f - b * b * (3f - 2f * b);
        }

        /// <summary>
        /// Whether a guard turned this unit's blow back on it this turn.
        ///
        /// No fog test, unlike <see cref="ParryTarget"/>, and the difference is which way the
        /// motion points. A striker is thrown back along its own lunge - the line it was already
        /// drawn leaning down, at the tile it named itself - and the figure over its head and
        /// the log line both already say a guard answered. Nothing here is news to anyone who
        /// could see the striker at all.
        /// </summary>
        static bool Rebuffed(MatchController match, int index)
        {
            int[] onto = match.TurnedBackOn;
            if (onto == null) return false;

            for (int i = 0; i < onto.Length; i++)
                if (onto[i] == index) return true;
            return false;
        }

        /// <summary>
        /// Where a striker who met a Riposte is along its lunge, in place of the sine: thrown
        /// from as far in as it had got to <see cref="rebuffRecoil"/> behind its own tile, and
        /// then stepping back onto it.
        ///
        /// It leaves a moment after the blow lands rather than on it, which is the moment the
        /// shield is all the way out (<see cref="ParryCurve"/>) - cause, then effect, on two
        /// figures a tile apart. Out hard and home slowly, for the reason every other throw on
        /// this board is: an ease both ways is a fighter changing its mind.
        /// </summary>
        float RebuffCurve(float blowT)
        {
            const float leavesAt = 0.14f, thrownBy = 0.45f;

            float met = Mathf.Sin(hitFlashStart * Mathf.PI);
            float k = Mathf.InverseLerp(hitFlashStart, ParryUntil, blowT);

            if (k < leavesAt) return met;
            if (k < thrownBy)
            {
                float a = 1f - (k - leavesAt) / (thrownBy - leavesAt);
                return Mathf.Lerp(-rebuffRecoil, met, a * a * a);
            }

            float b = (k - thrownBy) / (1f - thrownBy);
            return Mathf.Lerp(-rebuffRecoil, 0f, b * b * (3f - 2f * b));
        }

        /// <summary>
        /// Whether this figure is on screen at all for the player sitting here.
        ///
        /// Pulled out of the draw loop because the contest animation has to ask it about a unit
        /// other than the one being drawn - see <see cref="ContestSeen"/> - and two copies of this
        /// test drifting apart is how the fog gets leaked.
        /// </summary>
        static bool Drawn(MatchController match, FogOfWar fog, int index, bool playing)
        {
            UnitState unit = match.Units[index];

            // A unit that dies this turn stays on screen until the playback finishes.
            //
            // "Existed" means alive when the turn began, not merely present in the snapshot. Every
            // unit is in PrevCells, the long dead included, so this used to raise each fallen
            // fighter back onto its death tile for the length of every playback - and a spectator,
            // whose fog is lifted, watched every corpse on the map blink in and out all match.
            bool existed = playing && match.PrevCells != null && index < match.PrevCells.Length
                           && match.AliveAtTurnStart(index);
            if (!unit.Alive && !existed) return false;

            // Hiding beats line of sight: a vanished enemy is not drawn even standing in the open
            // next to you. Your own is always drawn - you need to see the piece you are giving
            // orders to - just faded, so you can tell you are hidden.
            if (match.IsHiddenFrom(unit, match.LocalActorNumber)) return false;
            if (index == match.LocalUnitIndex()) return true;

            return fog.IsVisible(unit.Cell)
                   || (existed && fog.IsVisible(match.PrevCells[index]));
        }

        /// <summary>
        /// The tile this unit was shouldered off this turn, or -1 - and -1 as well when this player
        /// is not entitled to know a tile was fought over.
        ///
        /// A figure bouncing off a tile says somebody was there to bounce it, which is a readout of
        /// that somebody's position exactly the way drawing them would be. So the collision is only
        /// played when the *other* side of it is on screen: if the winner is behind the mist or
        /// vanished, the loser goes on standing still, which is what the board showed before any of
        /// this and gives nothing away.
        ///
        /// Your own fighter is the exception, and only looks like one. The log already names you as
        /// having been shouldered off, and the tile is the one you aimed at yourself, so watching
        /// your own move be refused tells you nothing you did not submit.
        /// </summary>
        static int ShoveTarget(MatchController match, FogOfWar fog, int index, bool playing)
        {
            if (!playing || match.ShovedOff == null || index >= match.ShovedOff.Length) return -1;

            int cell = match.ShovedOff[index];
            if (cell < 0) return -1;
            if (index == match.LocalUnitIndex()) return cell;

            return ContestSeen(match, fog, index, cell, playing) ? cell : -1;
        }

        /// <summary>
        /// Whether anyone else in the fight for <paramref name="cell"/> is on screen: the unit that
        /// took it, or another unit shouldered off it in a deadlock. Without one of them drawn the
        /// collision has nothing to collide with, and playing it anyway would put a marker on a tile
        /// the fog is holding.
        /// </summary>
        static bool ContestSeen(MatchController match, FogOfWar fog, int index, int cell, bool playing)
        {
            for (int j = 0; j < match.Units.Count; j++)
            {
                if (j == index) continue;

                bool took = Walked(match, j) && match.Units[j].Cell == cell;
                bool alsoShoved = j < match.ShovedOff.Length && match.ShovedOff[j] == cell;
                if (!took && !alsoShoved) continue;

                if (Drawn(match, fog, j, playing)) return true;
            }
            return false;
        }

        /// <summary>
        /// The tile this unit walked at and was turned back from, or -1 when it was not or the
        /// board is not entitled to show it.
        ///
        /// The fog rule is the one <see cref="ShoveTarget"/> answers to, and it bites harder here.
        /// A figure that leans at a tile and comes back says somebody is standing on that tile -
        /// and the somebody who most often stops a step without contesting it is a Rogue who has
        /// vanished onto it. So the lean is only drawn when whoever is standing there is drawn too.
        ///
        /// Your own fighter is the exception, as it is for the shove, and for the same reason: you
        /// named that tile yourself and watched your own unit not reach it. The lean tells you the
        /// step was refused, which the board was already telling you by leaving you where you were.
        /// </summary>
        static int BalkTarget(MatchController match, FogOfWar fog, int index, bool playing)
        {
            if (!playing || match.Balked == null || index >= match.Balked.Length) return -1;

            int cell = match.Balked[index];
            if (cell < 0) return -1;
            if (index == match.LocalUnitIndex()) return cell;

            return OccupantSeen(match, fog, cell, playing) ? cell : -1;
        }

        /// <summary>
        /// Whether whoever is standing on <paramref name="cell"/> is on screen. A unit that did not
        /// move is where the turn left it, so the end-of-turn cell is the tile it held all along.
        /// </summary>
        static bool OccupantSeen(MatchController match, FogOfWar fog, int cell, bool playing)
        {
            for (int j = 0; j < match.Units.Count; j++)
            {
                if (!match.Units[j].Alive || match.Units[j].Cell != cell) continue;
                if (Drawn(match, fog, j, playing)) return true;
            }
            return false;
        }

        /// <summary>Whether this unit ended the turn somewhere other than where it began.</summary>
        static bool Walked(MatchController match, int index)
        {
            return match.PrevCells != null && index < match.PrevCells.Length
                   && match.PrevCells[index] != match.Units[index].Cell;
        }

        /// <summary>
        /// How far along its walk a mover is, 0 to 1, at this point in the beat. One curve for the
        /// figure and everything that follows it, so the fade into the woods cannot finish a
        /// third of a second after the unit it is fading.
        /// </summary>
        static float WalkProgress(float t)
        {
            float m = Mathf.Clamp01(t / MatchController.ArriveAt);
            return m * m * (3f - 2f * m);
        }

        /// <summary>
        /// How deep in cover the unit is right now: 0 in the open, 1 in the woods.
        ///
        /// Interpolated along the walk rather than switched at the end of it. The sprite slides
        /// between its old and new cell during playback, so snapping the opacity on arrival would
        /// read as a flicker halfway through a move.
        /// </summary>
        static float ConcealmentFor(MatchController match, int index, float t, bool playing)
        {
            if (match.Map == null) return 0f;

            float arriving = InCover(match.Map, match.Units[index].Cell);
            if (!playing || match.PrevCells == null || index >= match.PrevCells.Length) return arriving;

            return Mathf.Lerp(InCover(match.Map, match.PrevCells[index]), arriving, WalkProgress(t));
        }

        static float InCover(BattleMap map, int cell)
        {
            return map.InBounds(cell) && map.At(cell) == TerrainType.Forest ? 1f : 0f;
        }

        static OrderType ActionFor(MatchController match, int index)
        {
            if (match.TurnActions == null || index >= match.TurnActions.Length) return OrderType.Wait;
            return (OrderType)match.TurnActions[index];
        }

        Vector3 PositionFor(MatchController match, FogOfWar fog, int index, OrderType action,
            float t, bool playing)
        {
            Vector3 target = CellToWorld(match.Units[index].Cell);
            if (!playing || match.PrevCells == null || index >= match.PrevCells.Length) return target;

            Vector3 from = CellToWorld(match.PrevCells[index]);

            // Driven back by a blow. Checked before the two below because it is the only one of the
            // three that actually moves somebody: the others end where they began and their curves
            // assume it, so either of them running on a unit that was thrown would haul it home to
            // a tile it is no longer standing on.
            //
            // The walk still happens first and in full. A unit gives one order, and if that order
            // was a step then the step is what it did - the blow catches it wherever it got to, and
            // a knockback that started before the unit finished moving would be a blow landing
            // early. So it is drawn walking to the tile it was struck on, and thrown from there.
            int thrownFrom = KnockedFrom(match, index, playing);
            if (thrownFrom >= 0)
            {
                Vector3 stood = CellToWorld(thrownFrom);
                return Vector3.Lerp(Vector3.Lerp(from, stood, WalkProgress(t)), target, KnockCurve(t));
            }

            // Shouldered off: it walks onto the tile like anyone else and is thrown back off it.
            // The unit ends where it began, so this is drawn from its own tile out and back rather
            // than between two of them - which is why it has to come before the walk below, whose
            // whole span would be a cell to itself.
            int contested = ShoveTarget(match, fog, index, playing);
            if (contested >= 0)
                return from + (CellToWorld(contested) - from) * ShoveCurve(t);

            // Turned back at a tile somebody was holding. Drawn the same way - out along the line
            // and home again - because the unit ends where it began either way, but a fraction of
            // the distance and with no throw on the end. Nobody hit it; the ground was simply not
            // free, and the step stops the way a step stops when you walk into a shut door.
            int barred = BalkTarget(match, fog, index, playing);
            if (barred >= 0)
                return from + (CellToWorld(barred) - from) * BalkCurve(t);

            // Everything except an attack that stays put walks to where it ended: an ordinary move,
            // a dash, a blink. A skill that does not move at all lerps from a cell to itself.
            if (action == OrderType.Move || ClassLibrary.SkillSlot(action) >= 0)
            {
                // Over by ArriveAt, before any blow lands, because that is the order the resolver
                // settles them in: a step out of an arrow's path is a dodge, and has to be drawn
                // clear of the tile before the arrow gets there.
                return Vector3.Lerp(from, target, WalkProgress(t));
            }

            if (action == OrderType.Attack && match.TurnTargets != null && index < match.TurnTargets.Length)
            {
                Vector3 toward = CellToWorld(match.TurnTargets[index]) - from;
                if (toward.sqrMagnitude > 0.0001f)
                {
                    // Out on the first half of the blow, back on the second - unless a guard
                    // turned it back, and then back is not theirs to choose.
                    float lunge = Rebuffed(match, index) && match.BlowT >= hitFlashStart
                        ? RebuffCurve(match.BlowT)
                        : Mathf.Sin(match.BlowT * Mathf.PI);
                    return from + toward.normalized * lunge * lungeDistance * tileSize;
                }
            }

            return target;
        }

        /// <summary>
        /// Where a shouldered-off fighter is along the line to the tile it lost, as a fraction of
        /// the way there: it walks on, is thrown back past its own ground, and steps onto it.
        ///
        /// Three beats rather than one curve, because the middle one is the whole point. A single
        /// ease back to zero reads as a fighter changing its mind; being hurled past the tile it
        /// started on and having to walk back reads as having been hit. The recovery is the short
        /// tail on the end so the figure is standing still, on its own tile, before the beat ends
        /// and the board snaps to the resolved state.
        /// </summary>
        /// <summary>
        /// The tile a unit was thrown off this turn, or -1 when it was not or the board is not
        /// entitled to show it.
        ///
        /// Same fog rule as the contest shove, and it is your own blow or your own body that earns
        /// the right to watch it: a figure hurled backwards out of nowhere is a marker on the tile
        /// the caster fired from as much as on its own. So it is drawn only when the unit itself is
        /// already on screen, which <see cref="Drawn"/> settles - a unit the fog is holding is not
        /// drawn walking either, and this changes nothing about that.
        /// </summary>
        static int KnockedFrom(MatchController match, int index, bool playing)
        {
            if (!playing || match.KnockedFrom == null || index >= match.KnockedFrom.Length) return -1;
            return match.KnockedFrom[index];
        }

        /// <summary>
        /// How far along the throw a driven-back fighter is, as a fraction of the way to the tile
        /// it lands on. Flat until the blow lands, so the walk before it plays out untouched.
        ///
        /// It overshoots and settles rather than easing in. Being shoved is not a movement the
        /// victim chose, so it cannot start gently: the leaving is near-instant, it carries past
        /// the tile, and the fighter picks itself up onto it. An ease to 1 and no further reads as
        /// a second walk, which is exactly what this exists not to look like.
        ///
        /// It begins at the moment the blow is drawn landing, not at the moment the turn resolves
        /// them - <see cref="StrikeAt"/> rather than <c>ShoveAt</c> - because what the player has
        /// to read is cause and effect: the discharge reaches them and they go.
        /// </summary>
        float KnockCurve(float t)
        {
            if (t <= StrikeAt) return 0f;

            const float overshoot = 1.18f;
            const float span = 0.30f;
            float k = Mathf.InverseLerp(StrikeAt, Mathf.Min(StrikeAt + span, 1f), t);

            // Out hard, in the first half of an already short window.
            if (k < 0.55f)
            {
                float a = k / 0.55f;
                return overshoot * (1f - Mathf.Pow(1f - a, 3f));
            }

            float b = (k - 0.55f) / 0.45f;
            return Mathf.Lerp(overshoot, 1f, b * b * (3f - 2f * b));
        }

        float ShoveCurve(float t)
        {
            const float clash = MatchController.ShoveAt;

            if (t <= clash)
            {
                float k = Mathf.Clamp01(t / clash);
                return shoveReach * k * k * (3f - 2f * k);
            }

            float after = Mathf.Clamp01((t - clash) / (1f - clash));

            if (after < shoveThrow)
            {
                // Hurled, and decelerating the whole way: nearly all of the ground is given up in
                // the first instant, which is what separates a shove from a retreat.
                float a = after / shoveThrow;
                float thrown = 1f - (1f - a) * (1f - a) * (1f - a);
                return Mathf.Lerp(shoveReach, -shoveRecoil, thrown);
            }

            float b = (after - shoveThrow) / (1f - shoveThrow);
            return Mathf.Lerp(-shoveRecoil, 0f, b * b * (3f - 2f * b));
        }

        /// <summary>
        /// Where a fighter turned back at an occupied tile is along the line to it: it leans out to
        /// <see cref="balkReach"/> by the beat everyone else arrives on, then eases home.
        ///
        /// One curve out and one back, and no overshoot, which is exactly what ShoveCurve goes to
        /// three beats to avoid. There it would be wrong - a fighter thrown off a tile that merely
        /// eased back would read as having changed its mind. Here changing its mind is very nearly
        /// what happened, and the recoil would claim a blow that nobody struck.
        ///
        /// It meets the tile on <see cref="MatchController.ShoveAt"/> like the shove and like every
        /// walker, so a turn in which one step lands and another is refused shows both on one beat.
        /// </summary>
        float BalkCurve(float t)
        {
            const float meet = MatchController.ShoveAt;

            if (t <= meet)
            {
                float k = Mathf.Clamp01(t / meet);
                return balkReach * k * k * (3f - 2f * k);
            }

            float back = Mathf.Clamp01((t - meet) / (1f - meet));
            return balkReach * (1f - back * back * (3f - 2f * back));
        }

        /// <summary>
        /// Which way this turn asks a figure to face: -1 for left, +1 for right, and **0 for no
        /// opinion**.
        ///
        /// Every unit is painted facing right, so a blow aimed west used to land with the Knight
        /// swinging away from the thing he was hitting and the Archer loosing over his shoulder.
        /// The direction is read out of the turn rather than kept on the unit, so every client
        /// turns the same figure the same way and nothing new goes on the wire.
        ///
        /// Only the horizontal part counts, and the third answer is the point of the three: a Wait,
        /// or a blow struck straight up the board, does not turn anyone. It is <see cref="facings"/>
        /// that remembers, so a unit that turned west and then waited goes on facing west instead of
        /// snapping back to the side the art happens to be drawn on.
        /// </summary>
        static float FacingFor(MatchController match, FogOfWar fog, int index, OrderType action,
            bool playing)
        {
            if (match.Map == null || match.PrevCells == null || index >= match.PrevCells.Length) return 0f;

            int from = match.PrevCells[index];
            int to = match.Units[index].Cell;

            // Anything but a walk is aimed, and where it is aimed is not where it ends up: a Rogue
            // blinking clear still faces the tile it named.
            if (action != OrderType.Move && match.TurnTargets != null && index < match.TurnTargets.Length)
                to = match.TurnTargets[index];

            // A fighter being shoved off a tile is turned towards it, not towards wherever it is
            // standing - which, having lost, is where it started, and so no direction at all.
            int contested = ShoveTarget(match, fog, index, playing);
            if (contested >= 0) to = contested;

            // Same for a step that was turned back: it is leaning at that tile, so it faces it.
            int barred = BalkTarget(match, fog, index, playing);
            if (barred >= 0) to = barred;

            if (from < 0 || to < 0) return 0f;

            int side = match.Map.X(to) - match.Map.X(from);
            return side == 0 ? 0f : Mathf.Sign(side);
        }

        static Sprite SpriteForUnit(UnitClass unitClass, UnitPose pose)
        {
            return ClassLibrary.Get(unitClass).SpriteFor(pose);
        }
    }
}
