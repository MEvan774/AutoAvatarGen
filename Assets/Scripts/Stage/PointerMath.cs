using System.Collections.Generic;
using UnityEngine;

namespace MugsTech.Stage
{
    /// <summary>
    /// The pointer — {Point:…}: an arrow or a ring at one spot of the picture
    /// or clip that is up. Its sizes, where its tip goes and which side it
    /// comes from, and its outline. Pure.
    ///
    /// Everything is in the DISPLAY's own units (px of a 1080-px-tall frame
    /// when the picture has the frame), x from the display's left edge and
    /// y DOWN from its top edge — where
    /// <see cref="MediaMotionMath.PictureToDisplay"/> puts things.
    ///
    /// The look is the creator's pick from the sheet of 2026-12-05: the large
    /// arrow (260 px) and the small ring (100 px radius), with a white edge
    /// and a soft shadow so they read on any picture. Show a sheet before
    /// changing a number.
    /// </summary>
    public static class PointerMath
    {
        // ---- The arrow ------------------------------------------------------------------
        public const float ArrowLength = 260f;
        public const float ArrowShaft = 18f;
        public const float ArrowHeadLength = 78f;
        public const float ArrowHeadWidth = 68f;
        /// <summary>The head's barbs are swept back this much past its base.</summary>
        public const float ArrowBarbSweep = 1.14f;
        /// <summary>The tip stops this far from what it points at: it never covers it.</summary>
        public const float TipGap = 10f;

        // ---- The ring -------------------------------------------------------------------
        public const float RingRadius = 100f;
        public const float RingStroke = 10f;
        /// <summary>A ring given a phrase goes round the phrase's lines, this far outside them…</summary>
        public const float LassoPad = 14f;
        /// <summary>…with corners no rounder than this.</summary>
        public const float LassoMaxCorner = 46f;

        // ---- Both -----------------------------------------------------------------------
        /// <summary>The white edge round the shape.</summary>
        public const float EdgePx = 3f;
        /// <summary>The soft shadow: how far it falls, and how dark it is at its darkest.</summary>
        public const float ShadowDrop = 5f, ShadowAlpha = 0.35f;
        /// <summary>It is drawn on in this long, on its word…</summary>
        public const float DrawOnSeconds = 0.25f;
        /// <summary>…and {Point:End} takes it away in this long.</summary>
        public const float AwaySeconds = 0.15f;
        /// <summary>On a display narrower than this (the side slot) it is drawn smaller…</summary>
        public const float FullSizeAtWidth = 1300f;
        /// <summary>…down to this.</summary>
        public const float SmallestScale = 0.6f;

        /// <summary>How large the pointer is drawn on a display of this width (1 at full frame).</summary>
        public static float ScaleFor(float displayWidth) => Mathf.Clamp(displayWidth / FullSizeAtWidth, SmallestScale, 1f);

        /// <summary>How much of it is drawn <paramref name="age"/> s after it landed, 0 → 1.</summary>
        public static float DrawOn(float age)
        {
            float x = Mathf.Clamp01(age / DrawOnSeconds);
            return x * x * (3f - 2f * x);
        }

        /// <summary>How much of it is left <paramref name="since"/> s after {Point:End}, 1 → 0.</summary>
        public static float Leaving(float since) => 1f - Mathf.Clamp01(since / AwaySeconds);

        // ---- Where the arrow goes -------------------------------------------------------

        public enum From { UpperRight, UpperLeft, LowerRight, LowerLeft }

        public struct Arrow
        {
            /// <summary>What it points at (on the display).</summary>
            public Vector2 Target;
            /// <summary>Where its tip is: <see cref="TipGap"/> short of the target.</summary>
            public Vector2 Tip;
            public From Side;
            public float Scale;
        }

        /// <summary>The way an arrow from <paramref name="side"/> points, tail → tip (y down): 45°.</summary>
        public static Vector2 Direction(From side)
        {
            const float h = 0.70710678f;
            switch (side)
            {
                case From.UpperRight: return new Vector2(-h, h);
                case From.UpperLeft: return new Vector2(h, h);
                case From.LowerRight: return new Vector2(-h, -h);
                default: return new Vector2(h, -h);
            }
        }

        /// <summary>How far an arrow reaches from its target, across and up (the room it needs on its side).</summary>
        public static float Reach(float scale) => (ArrowLength * scale + TipGap) * 0.70710678f;

        static From Pick(bool right, bool above) =>
            above ? (right ? From.UpperRight : From.UpperLeft) : (right ? From.LowerRight : From.LowerLeft);

        // From above, unless it would leave the display there and there is more room below.
        static bool FromAbove(float y, float displayHeight, float reach) => y >= reach || y >= displayHeight - y;

        /// <summary>
        /// An arrow at a POINT of the picture: it comes down from the side with
        /// more room (from below only when it would leave the display above).
        /// </summary>
        public static Arrow ArrowAtPoint(Vector2 point, Vector2 displaySize, float scale)
        {
            bool right = displaySize.x - point.x >= point.x;
            return At(point, Pick(right, FromAbove(point.y, displaySize.y, Reach(scale))), scale);
        }

        /// <summary>
        /// An arrow at a PHRASE: at the END of its first line, from the upper
        /// right — a line of running text ends at the column's margin, so
        /// nothing is covered; from the left it would lie on the words before
        /// the phrase. Only when the display has no room on the right does it
        /// come to the line's START from the left.
        /// </summary>
        public static Arrow ArrowAtLine(Rect firstLine, Vector2 displaySize, float scale)
        {
            float reach = Reach(scale), y = firstLine.center.y;
            bool right = displaySize.x - firstLine.xMax >= reach || firstLine.xMin < reach;
            var target = new Vector2(right ? firstLine.xMax : firstLine.xMin, y);
            return At(target, Pick(right, FromAbove(y, displaySize.y, reach)), scale);
        }

        static Arrow At(Vector2 target, From side, float scale) =>
            new Arrow { Target = target, Tip = target - Direction(side) * TipGap, Side = side, Scale = scale };

        // ---- Outlines (relative to the TARGET, y down) ----------------------------------

        /// <summary>
        /// The arrow's outline, <paramref name="drawn"/> (0 → 1) of the way
        /// from its tail to its tip — it is drawn on from the tail. Points
        /// relative to the target, in order round the shape; the tail is round.
        /// </summary>
        public static List<Vector2> ArrowOutline(From side, float scale, float drawn)
        {
            var pts = new List<Vector2>();
            drawn = Mathf.Clamp01(drawn);
            float full = ArrowLength * scale, length = full * drawn;
            if (length < 1f) return pts;

            Vector2 d = Direction(side), n = new Vector2(-d.y, d.x);
            Vector2 tail = -d * (TipGap + full);                 // fixed: the arrow grows away from it
            Vector2 tip = tail + d * length;
            float headLength = Mathf.Min(ArrowHeadLength * scale, length * 0.62f);
            float k = headLength / (ArrowHeadLength * scale);    // (a head still growing is a smaller head)
            float headHalf = ArrowHeadWidth * scale * k * 0.5f;
            float shaftHalf = Mathf.Min(ArrowShaft * scale * 0.5f, headHalf * 0.6f);
            Vector2 neck = tip - d * headLength, barbs = tip - d * headLength * ArrowBarbSweep;

            pts.Add(tip);
            pts.Add(barbs + n * headHalf);
            pts.Add(neck + n * shaftHalf);
            pts.Add(tail + n * shaftHalf);
            const int cap = 6;                                    // the round tail: half a circle, from +n round the back to −n
            for (int i = 1; i < cap; i++)
            {
                float a = Mathf.PI * i / cap;
                pts.Add(tail + (n * Mathf.Cos(a) - d * Mathf.Sin(a)) * shaftHalf);
            }
            pts.Add(tail - n * shaftHalf);
            pts.Add(neck - n * shaftHalf);
            pts.Add(barbs - n * headHalf);
            return pts;
        }

        /// <summary>The ring's middle line: a circle about the target, from its top, clockwise as seen (y down).</summary>
        public static List<Vector2> RingPath(float scale, int segments = 72)
        {
            var pts = new List<Vector2>(segments);
            float r = RingRadius * scale;
            for (int i = 0; i < segments; i++)
            {
                float a = 2f * Mathf.PI * i / segments;
                pts.Add(new Vector2(Mathf.Sin(a) * r, -Mathf.Cos(a) * r));
            }
            return pts;
        }

        /// <summary>
        /// The ring round a phrase: a rounded outline <see cref="LassoPad"/>
        /// outside the box of its lines (<paramref name="size"/>), relative to
        /// the box's CENTRE; from the middle of its top edge, clockwise.
        /// </summary>
        public static List<Vector2> LassoPath(Vector2 size, float scale)
        {
            float hw = size.x * 0.5f + LassoPad * scale, hh = size.y * 0.5f + LassoPad * scale;
            float r = Mathf.Min(Mathf.Min(hh, hw), LassoMaxCorner * scale);
            var pts = new List<Vector2> { new Vector2(0f, -hh) };
            const int arc = 8;
            void Corner(Vector2 c, float from)
            {
                for (int i = 0; i <= arc; i++)
                {
                    float a = from + 0.5f * Mathf.PI * i / arc;
                    pts.Add(c + new Vector2(Mathf.Sin(a), -Mathf.Cos(a)) * r);
                }
            }
            Corner(new Vector2(hw - r, -hh + r), 0f);                    // top right
            Corner(new Vector2(hw - r, hh - r), 0.5f * Mathf.PI);        // bottom right
            Corner(new Vector2(-hw + r, hh - r), Mathf.PI);              // bottom left
            Corner(new Vector2(-hw + r, -hh + r), 1.5f * Mathf.PI);      // top left
            return pts;
        }

        // ---- Polygons -------------------------------------------------------------------

        /// <summary>Twice the polygon's area; its sign says which way round it goes.</summary>
        public static float SignedArea2(IList<Vector2> p)
        {
            float a = 0f;
            for (int i = 0, n = p.Count; i < n; i++)
            {
                Vector2 u = p[i], v = p[(i + 1) % n];
                a += u.x * v.y - v.x * u.y;
            }
            return a;
        }

        /// <summary>
        /// The polygon grown outwards by <paramref name="by"/> on every side
        /// (the white edge, the shadow). Corners are mitred, a sharp one no
        /// further than three times the distance.
        /// </summary>
        public static List<Vector2> Grow(IList<Vector2> p, float by)
        {
            int n = p.Count;
            var grown = new List<Vector2>(n);
            if (n < 3) { grown.AddRange(p); return grown; }
            float sign = SignedArea2(p) >= 0f ? 1f : -1f;
            for (int i = 0; i < n; i++)
            {
                Vector2 before = p[(i + n - 1) % n], here = p[i], after = p[(i + 1) % n];
                Vector2 e0 = (here - before).normalized, e1 = (after - here).normalized;
                // The outward normal of an edge (to the right of its direction when the polygon goes round positively, y down).
                Vector2 n0 = new Vector2(e0.y, -e0.x) * sign, n1 = new Vector2(e1.y, -e1.x) * sign;
                Vector2 m = n0 + n1;
                float len = m.magnitude;
                if (len < 1e-4f) { grown.Add(here + n0 * by); continue; }
                m /= len;
                float along = Mathf.Max(Vector2.Dot(m, n0), 1f / 3f);
                grown.Add(here + m * (by / along));
            }
            return grown;
        }

        /// <summary>
        /// The polygon as triangles (ear clipping): three indices each, into
        /// <paramref name="p"/>. For a simple polygon, convex or not.
        /// </summary>
        public static List<int> Triangulate(IList<Vector2> p)
        {
            var tris = new List<int>();
            int n = p.Count;
            if (n < 3) return tris;
            var idx = new List<int>(n);
            bool positive = SignedArea2(p) >= 0f;
            for (int i = 0; i < n; i++) idx.Add(positive ? i : n - 1 - i);

            int guard = n * n;
            while (idx.Count > 3 && guard-- > 0)
            {
                bool clipped = false;
                for (int i = 0; i < idx.Count; i++)
                {
                    int ia = idx[(i + idx.Count - 1) % idx.Count], ib = idx[i], ic = idx[(i + 1) % idx.Count];
                    Vector2 a = p[ia], b = p[ib], c = p[ic];
                    if (Cross(b - a, c - b) <= 1e-7f) continue;                 // a reflex corner is no ear
                    bool holds = false;
                    for (int k = 0; k < idx.Count && !holds; k++)
                    {
                        int q = idx[k];
                        if (q == ia || q == ib || q == ic) continue;
                        holds = Inside(p[q], a, b, c);
                    }
                    if (holds) continue;
                    tris.Add(ia); tris.Add(ib); tris.Add(ic);
                    idx.RemoveAt(i);
                    clipped = true;
                    break;
                }
                if (!clipped) break;                                            // (a degenerate outline: what is left is dropped)
            }
            if (idx.Count == 3) { tris.Add(idx[0]); tris.Add(idx[1]); tris.Add(idx[2]); }
            return tris;
        }

        static float Cross(Vector2 u, Vector2 v) => u.x * v.y - u.y * v.x;

        static bool Inside(Vector2 q, Vector2 a, Vector2 b, Vector2 c) =>
            Cross(b - a, q - a) >= 0f && Cross(c - b, q - b) >= 0f && Cross(a - c, q - c) >= 0f;

        /// <summary>The area the triangles cover (to check a triangulation against its polygon).</summary>
        public static float Area(IList<Vector2> p, IList<int> tris)
        {
            float a = 0f;
            for (int i = 0; i + 2 < tris.Count; i += 3)
                a += Mathf.Abs(Cross(p[tris[i + 1]] - p[tris[i]], p[tris[i + 2]] - p[tris[i]])) * 0.5f;
            return a;
        }
    }
}
