using UnityEngine;

namespace TilesSkirmish
{
    /// <summary>
    /// Frames the board. On a wide screen it leaves the camera exactly as the scene has it - the
    /// fixed framing the desktop layout was measured against. On a tall one it follows your fighter.
    ///
    /// **Why follow at all.** Fourteen tiles across a phone held upright are about 27 canvas units
    /// each, well under what a finger hits reliably. Eleven across (<see cref="tilesAcross"/>) make
    /// them about 41, and still reach five tiles either side of the fighter, which is the longest
    /// attack range any class has. Sight runs one further and Wayward Bolt reaches the whole map;
    /// both wait on scrolling, which is its own piece of work.
    ///
    /// **Only between the panels.** The portrait HUD stacks its panels at the top and the order
    /// bar at the bottom, and <see cref="boardArea"/> is the gap left between them. The camera's
    /// viewport is set to that gap rather than drawing under the panels, so a tile is never hidden
    /// behind one, and the tap tests in MatchController can refuse anything outside it - a tile
    /// under a panel is a tile nobody can see to aim at.
    ///
    /// **The fallen and spectators see everything**, as the fog already lets them, so with no
    /// living fighter of your own to follow the whole board is fitted into the gap instead.
    ///
    /// The view is clamped to just past the board's edges, so nearing a corner moves your fighter
    /// off centre and shows the world's rim, rather than a wide band of nothing past the last row.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class BoardCamera : MonoBehaviour
    {
        public MatchController match;
        public BattleView view;

        [Tooltip("The empty rect between the portrait HUD's top panels and its order bar. Placed by " +
                 "Rebuild Portrait Layout; the board is drawn inside it and nowhere else.")]
        public RectTransform boardArea;

        [Tooltip("Tiles shown across the gap while following. 11 reaches range 5 either side.")]
        [Range(5, 20)] public int tilesAcross = 11;

        [Tooltip("Seconds the follow takes to catch up. The fighter walks a tile in under half a " +
                 "beat, so this trails the walk slightly rather than snapping to its end.")]
        public float followTime = 0.3f;

        [Tooltip("Board units of margin around the whole board when there is no fighter to follow.")]
        public float wholeBoardMargin = 0.3f;

        [Tooltip("Board units the follow may show past the board's edge, so the rim BattleView draws " +
                 "round the world is in view when you stand by it.")]
        public float edgeMargin = 0.35f;

        Camera cam;
        Rect landscapeRect;
        float landscapeSize;
        Vector3 landscapePosition;
        Vector3 velocity;

        /// <summary>Where the follow has settled, before any knock is added - so the knock never feeds the follow.</summary>
        Vector3 rest;

        static float knock;

        /// <summary>
        /// Knocks the board: a blow landing in sight, harder for a fall. In tiles, and the larger
        /// of what is asked and what is still decaying, so a busy beat is one knock rather than
        /// several stacked.
        ///
        /// Small on purpose - a twentieth of a tile for a blow, a tenth for a fall, gone in a
        /// fifth of a second. It is there so an impact is felt at the instant it lands, which a
        /// hit flash on one tile of a hundred and ninety-six does not do on its own.
        /// </summary>
        public static void Shake(float tiles)
        {
            knock = Mathf.Max(knock, tiles);
        }

        Vector3 Knock()
        {
            if (knock <= 0.001f) { knock = 0f; return Vector3.zero; }

            Vector2 kick = Random.insideUnitCircle * knock * (view != null ? view.tileSize : 1f);
            knock = Mathf.MoveTowards(knock, 0f, Time.deltaTime * 0.55f);
            return kick;
        }
        bool following;
        bool wasFollowing;
        readonly Vector3[] corners = new Vector3[4];

        void Awake()
        {
            cam = GetComponent<Camera>();
            landscapeRect = cam.rect;
            landscapeSize = cam.orthographicSize;
            landscapePosition = transform.position;
        }

        /// <summary>
        /// Clears the whole screen behind the board camera on a tall one. A camera clears only its
        /// own viewport, so with the board's narrowed to the gap between the panels nothing cleared
        /// the strips between and around them, and they went on showing the last full-screen frame
        /// drawn there - the Great Hall's heading and backdrop, ghosting behind the battle HUD.
        /// </summary>
        Camera backdrop;

        void ShowBackdrop(bool on)
        {
            if (backdrop == null)
            {
                if (!on) return;

                var go = new GameObject("Backdrop Camera");
                go.transform.SetParent(transform, false);
                backdrop = go.AddComponent<Camera>();
                backdrop.clearFlags = CameraClearFlags.SolidColor;
                backdrop.backgroundColor = cam.backgroundColor;
                backdrop.cullingMask = 0;
                backdrop.orthographic = true;
                backdrop.rect = new Rect(0f, 0f, 1f, 1f);

                // Before the board camera, which then draws its viewport over the cleared screen.
                backdrop.depth = cam.depth - 1f;
            }

            backdrop.enabled = on;
        }

        void LateUpdate()
        {
            if (!LayoutVariants.IsPortrait || boardArea == null || match == null || view == null || match.Map == null)
            {
                cam.rect = landscapeRect;
                cam.orthographicSize = landscapeSize;
                transform.position = landscapePosition + Knock();
                following = false;
                ShowBackdrop(false);
                return;
            }

            ShowBackdrop(true);

            // The overlay canvas puts its world corners in screen pixels.
            boardArea.GetWorldCorners(corners);
            float w = Mathf.Max(1f, Screen.width), h = Mathf.Max(1f, Screen.height);
            var rect = Rect.MinMaxRect(corners[0].x / w, corners[0].y / h, corners[2].x / w, corners[2].y / h);
            cam.rect = rect;

            float aspect = Mathf.Max(0.01f, rect.width * w / Mathf.Max(1f, rect.height * h));
            float tile = view.tileSize;
            float boardHalfW = match.Map.Width * tile * 0.5f;
            float boardHalfH = match.Map.Height * tile * 0.5f;
            Vector3 centre = view.transform.position;

            UnitState me = match.LocalUnit();
            bool follow = me != null && me.Alive;
            Vector3 target;

            if (follow)
            {
                cam.orthographicSize = tilesAcross * tile / aspect * 0.5f;
                target = view.CellToWorld(me.Cell);
            }
            else
            {
                cam.orthographicSize = Mathf.Max(boardHalfW / aspect, boardHalfH) + wholeBoardMargin;
                target = centre;
            }

            // Clamped a little past the board's edge rather than at it: at the edge itself, the last
            // row of unscouted ground ran into the viewport's border and there was no telling the
            // end of the world from fog. The margin brings the world's rim into view.
            float halfW = cam.orthographicSize * aspect, halfH = cam.orthographicSize;
            float reachW = boardHalfW + edgeMargin, reachH = boardHalfH + edgeMargin;
            target.x = halfW >= reachW ? centre.x : Mathf.Clamp(target.x, centre.x - reachW + halfW, centre.x + reachW - halfW);
            target.y = halfH >= reachH ? centre.y : Mathf.Clamp(target.y, centre.y - reachH + halfH, centre.y + reachH - halfH);
            target.z = landscapePosition.z;

            // Snap on the first frame and whenever following starts or stops, so a new match or a
            // death does not open with the camera gliding in from wherever it last was.
            if (!following || follow != wasFollowing) rest = target;
            else rest = Vector3.SmoothDamp(rest, target, ref velocity, followTime);
            transform.position = rest + Knock();

            following = true;
            wasFollowing = follow;
        }
    }
}
