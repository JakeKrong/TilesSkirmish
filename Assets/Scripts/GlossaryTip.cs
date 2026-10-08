using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using TMPro;

namespace TilesSkirmish
{
    /// <summary>
    /// The pop-up that answers an icon or an underlined word in a description: its name, the
    /// sentence it stands for, and for a shape a small picture of the tiles it covers.
    ///
    /// Every such thing is a TextMeshPro link (see <see cref="Glossary"/>), so one pop-up serves
    /// any text that carries them and a new description needs no wiring - only to be in the list
    /// its screen hands to <see cref="Follow"/> each frame. The screen chooses the list because
    /// it knows what is on top: the character sheet is still there, links and all, under the
    /// guide when the guide is open.
    ///
    /// **A mouse asks by resting on a link and a finger by pressing one**, which is the same split
    /// the stat tip beside it makes and for the same reason: a touch screen's pointer is wherever
    /// the last finger lifted. A press raises the tip at once, so holding reads it, and it stays
    /// up after the finger lifts until the next touch lands somewhere else or drags the page.
    /// </summary>
    public class GlossaryTip : MonoBehaviour
    {
        const float Width = 300f, Pad = 14f, Cell = 15f, CellGap = 2f;

        RectTransform panel, shapeRoot;
        TMP_Text label;
        readonly List<Image> cells = new List<Image>();
        readonly Dictionary<TMP_Text, ScrollRect> scrolls = new Dictionary<TMP_Text, ScrollRect>();

        string showing;
        bool touched;
        string heldLink;
        Vector2 heldAt, touchFrom;

        /// <summary>
        /// Made from the stat tip rather than built: that is a framed panel with a body text in
        /// it, already in this screen's frame and font, and a second tip that looked different
        /// from the first would be a second kind of thing to learn.
        /// </summary>
        public static GlossaryTip From(GameObject template)
        {
            if (template == null) return null;

            Canvas canvas = template.GetComponentInParent<Canvas>(true);
            if (canvas == null) return null;

            GameObject copy = Instantiate(template, canvas.rootCanvas.transform);
            copy.name = "GlossaryTip";

            var tip = copy.AddComponent<GlossaryTip>();
            tip.panel = (RectTransform)copy.transform;
            tip.panel.anchorMin = tip.panel.anchorMax = Vector2.zero;
            tip.panel.pivot = Vector2.zero;
            tip.label = copy.GetComponentInChildren<TMP_Text>(true);

            // Nothing in it may take the pointer, or the tip would hide the link from the very
            // hover that raised it and flicker.
            foreach (Graphic graphic in copy.GetComponentsInChildren<Graphic>(true)) graphic.raycastTarget = false;

            // The frame's own fill lets a little through, which is nothing over the sheet's dark
            // body and a muddle over a page of the guide: a solid backing, inside the rim.
            var backing = new GameObject("Backing", typeof(RectTransform));
            var back = (RectTransform)backing.transform;
            back.SetParent(tip.panel, false);
            back.SetAsFirstSibling();
            back.anchorMin = Vector2.zero;
            back.anchorMax = Vector2.one;
            back.offsetMin = new Vector2(4f, 4f);
            back.offsetMax = new Vector2(-4f, -4f);
            var fill = backing.AddComponent<Image>();
            fill.color = new Color(0.09f, 0.09f, 0.13f, 1f);
            fill.raycastTarget = false;

            var shape = new GameObject("Shape", typeof(RectTransform));
            tip.shapeRoot = (RectTransform)shape.transform;
            tip.shapeRoot.SetParent(tip.panel, false);
            tip.shapeRoot.anchorMin = tip.shapeRoot.anchorMax = tip.shapeRoot.pivot = new Vector2(0f, 1f);

            copy.SetActive(false);
            return tip;
        }

        /// <summary>Shows the tip for whichever link in <paramref name="texts"/> is being asked about, or puts it away.</summary>
        public void Follow(IList<TMP_Text> texts)
        {
            if (Input.touchCount > 0) touched = true;

            Vector2 at;
            string link;

            if (!touched)
            {
                at = Input.mousePosition;
                link = LinkAt(texts, at);
            }
            else
            {
                if (Input.touchCount > 0)
                {
                    Touch touch = Input.GetTouch(0);
                    float slop = EventSystem.current != null ? EventSystem.current.pixelDragThreshold : 10f;

                    if (touch.phase == TouchPhase.Began)
                    {
                        touchFrom = touch.position;
                        heldLink = LinkAt(texts, touch.position);
                        heldAt = touch.position;
                    }
                    else if ((touch.position - touchFrom).sqrMagnitude > slop * slop) heldLink = null;
                }

                at = heldAt;
                link = heldLink;
            }

            Show(link, at);
        }

        /// <summary>Raises the tip for one link beside a point on the screen, or puts it away for a link that says nothing.</summary>
        public void Show(string link, Vector2 at)
        {
            string title, body, shape;
            int size;
            if (link == null || !Glossary.Lookup(link, out title, out body, out shape, out size))
            {
                showing = null;
                if (gameObject.activeSelf) gameObject.SetActive(false);
                return;
            }

            if (link != showing)
            {
                showing = link;
                Fill(title, body, shape, size);
            }

            if (!gameObject.activeSelf) gameObject.SetActive(true);
            panel.SetAsLastSibling();
            Place(at);
        }

        string LinkAt(IList<TMP_Text> texts, Vector2 screen)
        {
            for (int i = 0; texts != null && i < texts.Count; i++)
            {
                TMP_Text text = texts[i];
                if (text == null || !text.isActiveAndEnabled) continue;

                // A row scrolled out of its frame is still there to hit, under the header or past
                // the foot. Only what can be seen can be asked about.
                ScrollRect scroll;
                if (!scrolls.TryGetValue(text, out scroll))
                    scrolls[text] = scroll = text.GetComponentInParent<ScrollRect>();
                if (scroll != null && scroll.viewport != null
                    && !RectTransformUtility.RectangleContainsScreenPoint(scroll.viewport, screen, null))
                    continue;

                int found = TMP_TextUtilities.FindIntersectingLink(text, screen, null);
                if (found >= 0) return text.textInfo.linkInfo[found].GetLinkID();
            }
            return null;
        }

        void Fill(string title, string body, string shape, int size)
        {
            label.text = Ink.Bold(title) + (string.IsNullOrEmpty(body) ? string.Empty : "\n" + Ink.Tint(Ink.Mute, body));

            float inner = Width - Pad * 2f;
            float textHeight = label.GetPreferredValues(label.text, inner, 0f).y;

            RectTransform text = label.rectTransform;
            text.anchorMin = text.anchorMax = text.pivot = new Vector2(0f, 1f);
            text.anchoredPosition = new Vector2(Pad, -Pad + 2f);
            text.sizeDelta = new Vector2(inner, textHeight);

            float height = Pad + textHeight + Pad - 2f;
            float shapeHeight = DrawShape(shape, size);
            if (shapeHeight > 0f)
            {
                shapeRoot.anchoredPosition = new Vector2(Pad, -(Pad + textHeight + 8f));
                height += 8f + shapeHeight;
            }

            panel.sizeDelta = new Vector2(Width, height);
        }

        /// <summary>
        /// Draws the shape's pictures side by side and returns how tall they stand. One picture
        /// for nearly every shape; <see cref="Glossary.Pictures"/> says which have more.
        /// </summary>
        float DrawShape(string shape, int size)
        {
            int used = 0;
            float across = 0f, tall = 0f;

            if (!string.IsNullOrEmpty(shape))
            {
                string[] pictures = Glossary.Pictures(shape);
                for (int i = 0; i < pictures.Length; i++)
                {
                    if (i > 0) across += PictureGap;

                    Vector2 drawn = DrawPicture(pictures[i], size, across, ref used);
                    across += drawn.x;
                    tall = Mathf.Max(tall, drawn.y);
                }
            }

            HideCells(used);
            return tall;
        }

        /// <summary>How far apart two pictures of one shape stand - wide enough to be two boards, not one.</summary>
        const float PictureGap = 16f;

        /// <summary>
        /// Lays one picture out as a little board, <paramref name="from"/> in from the left: the
        /// tiles it covers lit, the one the order is given on picked out among them, the ground
        /// round them dim, and the caster's own tile marked where the shape is measured from
        /// them. What is covered is asked of <see cref="Glossary.Covers"/>, which measures as the
        /// board does. Returns the picture's size.
        /// </summary>
        Vector2 DrawPicture(string shape, int size, float from, ref int used)
        {
            bool fromCaster = Glossary.FromCaster(shape);

            // A sweep is three of the eight tiles round the fighter, so its picture is those
            // eight with the fighter in the middle: the one frame a swing straight ahead and a
            // swing at a corner both sit in, and can be told apart in.
            bool swung = shape == Glossary.Sweep || shape == Glossary.SweepCorner;
            int reach = swung ? 1 : size;
            int left = swung ? -1 : fromCaster ? 0 : -reach - 1;
            int right = swung ? 1 : reach + 1;
            int up = fromCaster ? 1 : reach + 1;

            Color lit, you, aimed;
            ColorUtility.TryParseHtmlString(Ink.Cool, out lit);
            ColorUtility.TryParseHtmlString(Ink.You, out you);
            ColorUtility.TryParseHtmlString(Ink.Aim, out aimed);
            var dim = new Color(1f, 1f, 1f, 0.09f);

            for (int dy = up; dy >= -up; dy--)
            {
                for (int dx = left; dx <= right; dx++)
                {
                    if (used == cells.Count)
                    {
                        var go = new GameObject("Tile", typeof(RectTransform));
                        go.transform.SetParent(shapeRoot, false);
                        var image = go.AddComponent<Image>();
                        image.raycastTarget = false;
                        cells.Add(image);
                    }

                    Image cell = cells[used++];
                    cell.gameObject.SetActive(true);
                    cell.color = fromCaster && dx == 0 && dy == 0 ? you
                        : Glossary.AimedAt(shape, dx, dy) ? aimed
                        : Glossary.Covers(shape, size, dx, dy) ? lit : dim;

                    RectTransform rect = cell.rectTransform;
                    rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
                    rect.sizeDelta = new Vector2(Cell, Cell);
                    rect.anchoredPosition = new Vector2(from + (dx - left) * (Cell + CellGap),
                        -(up - dy) * (Cell + CellGap));
                }
            }

            return new Vector2((right - left + 1) * (Cell + CellGap) - CellGap,
                (up * 2 + 1) * (Cell + CellGap) - CellGap);
        }

        void HideCells(int from)
        {
            for (int i = from; i < cells.Count; i++) cells[i].gameObject.SetActive(false);
        }

        /// <summary>
        /// Up and to the right of what was asked about, so neither the pointer nor a finger covers
        /// it, and slid back inside the screen where that would run off an edge.
        /// </summary>
        void Place(Vector2 screen)
        {
            float scale = panel.lossyScale.x;
            Vector2 size = panel.rect.size * scale;
            Vector2 at = screen + new Vector2(14f, 18f) * scale;

            float edge = 8f * scale;
            if (at.x + size.x > Screen.width - edge) at.x = Screen.width - edge - size.x;
            if (at.y + size.y > Screen.height) at.y = screen.y - 18f * scale - size.y;

            panel.position = new Vector3(Mathf.Max(edge, at.x), Mathf.Max(edge, at.y), 0f);
        }
    }
}
