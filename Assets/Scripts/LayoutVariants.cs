using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace TilesSkirmish
{
    /// <summary>
    /// A canvas's second arrangement, for a screen taller than it is wide - a phone held upright.
    ///
    /// The scenes stay authored as the landscape layout the desktop game has always had, because
    /// that is what <c>UiBuilder</c> writes and what every rebuild routine measures against. This
    /// holds the portrait placement of each element that moves, recorded by
    /// <c>TilesSkirmish/Rebuild Portrait Layout</c> through the same <c>Place</c> calls, and swaps
    /// the two at runtime whenever the screen's shape crosses over: a phone rotated, a browser
    /// window dragged narrow.
    ///
    /// **Only the portrait side is stored.** The landscape side is read off the scene as it loads,
    /// before anything else moves it, so a landscape rebuild can never leave a stale copy here to
    /// be restored over its work. The cost is the rule that comes with it: an element a landscape
    /// routine adds has no portrait placement until Rebuild Portrait Layout gives it one, and keeps
    /// its landscape rect on a tall screen until then.
    ///
    /// Every element stays the same object in both shapes, reparented at most, so BattleHUD's and
    /// LobbyUI's references and their wiring checks do not know there are two layouts.
    /// </summary>
    [DisallowMultipleComponent]
    public class LayoutVariants : MonoBehaviour
    {
        /// <summary>
        /// Whether a placement decides the element's visibility. Most leave it alone, because the
        /// HUD switches plenty of things on and off for its own reasons and a layout that fought it
        /// would be a second owner. Shown/Hidden is for what exists in one shape only.
        /// </summary>
        public enum Visibility : byte { Keep, Shown, Hidden }

        [Serializable]
        public class Placement
        {
            public RectTransform target;

            [Tooltip("Where it lives in this shape, or empty to leave it with its scene parent.")]
            public RectTransform parent;

            public Vector2 anchorMin;
            public Vector2 anchorMax;
            public Vector2 pivot;
            public Vector2 anchoredPosition;
            public Vector2 sizeDelta;
            public Visibility visibility;
        }

        [Tooltip("Written by TilesSkirmish/Rebuild Portrait Layout. Edit the builder, not this list.")]
        public List<Placement> portrait = new List<Placement>();

        /// <summary>
        /// Components on in landscape and off in portrait: the guide's card row lays its cards
        /// across a wide screen, and on a tall one LobbyUI stacks them, which a live layout group
        /// would undo. Switched here rather than by whoever stacks, because it has to be off
        /// before anything can run a layout pass over the portrait rects - this script runs one
        /// itself on a switch, before telling anyone.
        /// </summary>
        [Tooltip("Written by TilesSkirmish/Rebuild Portrait Layout. Edit the builder, not this list.")]
        public List<Behaviour> portraitOff = new List<Behaviour>();

        [Tooltip("The canvas scaler in portrait. Matched on width, because a phone's height varies " +
                 "from 16:9 to 20:9 and it is the width every row has to fit across.")]
        public Vector2 portraitReference = new Vector2(450f, 975f);

        [Range(0f, 1f)] public float portraitMatch = 0f;

        /// <summary>The one test for which layout a screen gets. Square counts as landscape.</summary>
        public static bool IsPortrait { get { return Screen.height > Screen.width; } }

        /// <summary>
        /// Raised after a canvas has switched shape, so whatever lays things out at runtime on top of
        /// the builder's rects - the inspector's height, the passive tile's slot - can do it again.
        /// </summary>
        public static event Action ShapeChanged;

        Placement[] landscape;

        /// <summary>
        /// Each target's place among its landscape siblings. uGUI draws siblings in order, and
        /// SetParent appends, so an element coming home from a portrait parent would otherwise
        /// land last - over the How to Play overlay, in the lobby's case.
        /// </summary>
        int[] landscapeSibling;
        CanvasScaler scaler;
        Vector2 landscapeReference;
        float landscapeMatch;
        int applied = -1;

        void Awake()
        {
            scaler = GetComponent<CanvasScaler>();
            if (scaler != null)
            {
                landscapeReference = scaler.referenceResolution;
                landscapeMatch = scaler.matchWidthOrHeight;
            }

            landscape = new Placement[portrait.Count];
            landscapeSibling = new int[portrait.Count];
            for (int i = 0; i < portrait.Count; i++)
            {
                RectTransform t = portrait[i].target;
                if (t == null) continue;

                landscapeSibling[i] = t.GetSiblingIndex();

                landscape[i] = new Placement
                {
                    target = t,
                    parent = t.parent as RectTransform,
                    anchorMin = t.anchorMin,
                    anchorMax = t.anchorMax,
                    pivot = t.pivot,
                    anchoredPosition = t.anchoredPosition,
                    sizeDelta = t.sizeDelta,
                    visibility = portrait[i].visibility == Visibility.Keep
                        ? Visibility.Keep
                        : t.gameObject.activeSelf ? Visibility.Shown : Visibility.Hidden,
                };
            }

            // Before anyone's Start, so nothing lays itself out against the wrong shape first.
            Apply(IsPortrait);
        }

        void LateUpdate()
        {
            bool tall = IsPortrait;
            if ((tall ? 1 : 0) == applied) return;

            Apply(tall);

            // The scaler works out the canvas's new scale only just before the next render. Until
            // then the canvas is still as wide as the old shape made it, so a listener measuring
            // text in a stretched rect measured it across the wrong width - the guide's cards came
            // back from a switch a line too short for their captions. This runs that step now,
            // along with the layout pass the render would have run anyway.
            Canvas.ForceUpdateCanvases();
            if (ShapeChanged != null) ShapeChanged();
        }

        void Apply(bool tall)
        {
            applied = tall ? 1 : 0;
            bool cameHome = false;

            for (int i = 0; i < portraitOff.Count; i++)
                if (portraitOff[i] != null) portraitOff[i].enabled = !tall;

            for (int i = 0; i < portrait.Count; i++)
            {
                Placement p = tall ? portrait[i] : landscape[i];
                RectTransform t = portrait[i].target;
                if (p == null || t == null) continue;

                if (p.parent != null && t.parent != p.parent)
                {
                    t.SetParent(p.parent, false);
                    cameHome |= !tall;
                }

                t.anchorMin = p.anchorMin;
                t.anchorMax = p.anchorMax;
                t.pivot = p.pivot;
                t.anchoredPosition = p.anchoredPosition;
                t.sizeDelta = p.sizeDelta;

                if (p.visibility != Visibility.Keep) t.gameObject.SetActive(p.visibility == Visibility.Shown);
            }

            if (cameHome) RestoreSiblingOrder();

            if (scaler != null)
            {
                scaler.referenceResolution = tall ? portraitReference : landscapeReference;
                scaler.matchWidthOrHeight = tall ? portraitMatch : landscapeMatch;
            }
        }

        /// <summary>
        /// Puts every element that was reparented in portrait back at its landscape index. Lowest
        /// first: each is then inserted among siblings that already stand where they did, so the
        /// index it was taken at means the same thing again.
        /// </summary>
        void RestoreSiblingOrder()
        {
            var order = new List<int>();
            for (int i = 0; i < portrait.Count; i++)
                if (portrait[i].parent != null && portrait[i].target != null) order.Add(i);

            order.Sort(delegate(int a, int b) { return landscapeSibling[a].CompareTo(landscapeSibling[b]); });
            for (int k = 0; k < order.Count; k++)
                portrait[order[k]].target.SetSiblingIndex(landscapeSibling[order[k]]);
        }
    }
}
