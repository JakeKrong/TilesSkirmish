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
    /// The view is clamped to the board's edges, so nearing a corner moves your fighter off centre
    /// rather than showing a band of nothing past the last row.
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

        Camera cam;
        Rect landscapeRect;
        float landscapeSize;
        Vector3 landscapePosition;
        Vector3 velocity;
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

        void LateUpdate()
        {
            if (!LayoutVariants.IsPortrait || boardArea == null || match == null || view == null || match.Map == null)
            {
                cam.rect = landscapeRect;
                cam.orthographicSize = landscapeSize;
                transform.position = landscapePosition;
                following = false;
                return;
            }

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

            float halfW = cam.orthographicSize * aspect, halfH = cam.orthographicSize;
            target.x = halfW >= boardHalfW ? centre.x : Mathf.Clamp(target.x, centre.x - boardHalfW + halfW, centre.x + boardHalfW - halfW);
            target.y = halfH >= boardHalfH ? centre.y : Mathf.Clamp(target.y, centre.y - boardHalfH + halfH, centre.y + boardHalfH - halfH);
            target.z = landscapePosition.z;

            // Snap on the first frame and whenever following starts or stops, so a new match or a
            // death does not open with the camera gliding in from wherever it last was.
            if (!following || follow != wasFollowing) transform.position = target;
            else transform.position = Vector3.SmoothDamp(transform.position, target, ref velocity, followTime);

            following = true;
            wasFollowing = follow;
        }
    }
}
