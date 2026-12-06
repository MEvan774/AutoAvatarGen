using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace MugsTech.Stage
{
    /// <summary>
    /// The pointer on a picture — {Point:…}: one arrow, or one ring, at one
    /// spot of the picture or clip that is up. A child of the display that
    /// shows it (the media slot's RawImage, or a {BigImage}'s), in front of
    /// the picture and of its marks; its spot is found each frame through
    /// <see cref="MediaMotionMath.PictureToDisplay"/>, so it stays there
    /// through the scroll and the push-in. Geometry: <see cref="PointerMath"/>.
    ///
    /// The owner (MediaPresentationSystem, BigImageCard) calls
    /// <see cref="Show"/> when a {Point} fires — a new one replaces the one
    /// that is up — <see cref="End"/> for {Point:End}, <see cref="Clear"/>
    /// when the picture goes, and every frame <see cref="Advance"/> then
    /// <see cref="Step"/>. On a page that is still travelling to the spot, it
    /// waits until the spot is in view, like a mark.
    /// </summary>
    public class PicturePointer : MonoBehaviour
    {
        public enum Outcome { Shown, NoSuchPhrase, NeedsMarksFile }

        RectTransform root;
        PointerGraphic graphic;

        // The picture it is on.
        string picture = "";
        float imageWidth, imageHeight;
        bool lands = true;

        // The point that is up.
        bool up, waiting, leaving, ring, atPhrase, warnedOutOfView;
        string written = "";
        Rect[] lines;                     // a phrase's lines, in the loaded picture's pixels (first line first)
        Vector2 pixel;                    // a place, in the loaded picture's pixels
        float clock, askedAt, landedAt, leftAt, voiceAskedAt;
        PointerMath.From side;
        float scale = 1f;
        Vector2 target;                   // on the display now
        Vector2 lassoSize, builtLasso;
        float builtDrawn = -1f, builtAlpha = -1f;

        // ---- What the owner and the self-tests read -------------------------------------
        /// <summary>True while a pointer is on the picture (waiting for its spot included).</summary>
        public bool IsUp => up;
        public bool IsWaiting => up && waiting;
        public bool IsRing => ring;
        /// <summary>True while it is drawn (up, landed, and its spot in view).</summary>
        public bool IsDrawn => up && !waiting && graphic != null && graphic.enabled;
        public PointerMath.From Side => side;
        /// <summary>What it points at, on the display now (x from its left, y down from its top).</summary>
        public Vector2 TargetOnDisplay => target;
        /// <summary>Its tip (an arrow), on the display now.</summary>
        public Vector2 TipOnDisplay => target - PointerMath.Direction(side) * PointerMath.TipGap;
        public float Scale => scale;
        /// <summary>How much of it is drawn, 0 → 1.</summary>
        public float Drawn => !up || waiting ? 0f : lands ? PointerMath.DrawOn(clock - landedAt) : 1f;
        public string Written => written;

        public static PicturePointer Create(RectTransform display)
        {
            var go = new GameObject("PicturePointer", typeof(RectTransform));
            go.transform.SetParent(display, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);     // placed from the display's top-left
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = Vector2.zero;
            go.transform.SetAsLastSibling();                       // in front of the picture and of its marks
            var p = go.AddComponent<PicturePointer>();
            p.root = rt;
            p.graphic = go.AddComponent<PointerGraphic>();
            p.graphic.raycastTarget = false;
            p.graphic.enabled = false;
            return p;
        }

        /// <summary>
        /// A {Point} fired on this picture. <paramref name="sidecar"/>: the
        /// picture's marks file (null when it has none — a place in percent
        /// needs none). <paramref name="landsAnimated"/>: false on a picture
        /// that was cut in, or in a Video style without motion — it is then
        /// whole on its frame. It replaces the pointer that is up.
        /// </summary>
        public Outcome Show(StageTags.PointMarker point, float voiceTime, MarkSidecar sidecar, string pictureName,
                            float loadedWidth, float loadedHeight, bool landsAnimated)
        {
            if (point.AtPhrase)
            {
                if (sidecar == null) return Outcome.NeedsMarksFile;
                int mark = sidecar.Find(point.Phrase);
                if (mark < 0) return Outcome.NoSuchPhrase;
                lines = sidecar.RectsOn(mark, loadedWidth, loadedHeight);
                System.Array.Sort(lines, (a, b) => a.yMin.CompareTo(b.yMin));
            }
            else
            {
                lines = null;
                pixel = new Vector2(point.X / 100f * loadedWidth, point.Y / 100f * loadedHeight);
            }

            picture = pictureName ?? "";
            imageWidth = loadedWidth;
            imageHeight = loadedHeight;
            lands = landsAnimated;
            atPhrase = point.AtPhrase;
            ring = point.Circle;
            written = point.Written;
            up = true;
            waiting = true;
            leaving = false;
            warnedOutOfView = false;
            askedAt = clock;
            voiceAskedAt = voiceTime;
            builtDrawn = builtAlpha = -1f;
            if (graphic != null) graphic.enabled = false;
            root.SetAsLastSibling();
            return Outcome.Shown;
        }

        /// <summary>{Point:End}: it goes (at once on a picture that was cut in). False when none was up.</summary>
        public bool End()
        {
            if (!up) return false;
            if (waiting || !lands) { Clear(); return true; }
            if (!leaving) { leaving = true; leftAt = clock; }
            return true;
        }

        /// <summary>The picture has gone, or another has the frame: the pointer goes with it.</summary>
        public void Clear()
        {
            up = waiting = leaving = false;
            if (graphic != null) graphic.enabled = false;
        }

        public void Advance(float dt) => clock += Mathf.Max(0f, dt);

        /// <summary>
        /// One frame: finds its spot for the window the display shows now,
        /// lands it once the spot is in view — or the page has no travelling
        /// left (<paramref name="moreTravelComing"/> false) — and draws it.
        /// </summary>
        public void Step(Rect uv, Vector2 displaySize, bool moreTravelComing)
        {
            if (!up || graphic == null) return;

            Rect firstLine = default, box = default;
            if (atPhrase)
            {
                box = MediaMotionMath.PictureToDisplay(lines[0], imageWidth, imageHeight, uv, displaySize.x, displaySize.y);
                firstLine = box;
                for (int i = 1; i < lines.Length; i++)
                {
                    Rect r = MediaMotionMath.PictureToDisplay(lines[i], imageWidth, imageHeight, uv, displaySize.x, displaySize.y);
                    box = Rect.MinMaxRect(Mathf.Min(box.xMin, r.xMin), Mathf.Min(box.yMin, r.yMin), Mathf.Max(box.xMax, r.xMax), Mathf.Max(box.yMax, r.yMax));
                }
            }
            Vector2 place = atPhrase ? Vector2.zero
                : MediaMotionMath.PictureToDisplay(new Rect(pixel.x, pixel.y, 0f, 0f), imageWidth, imageHeight, uv, displaySize.x, displaySize.y).position;

            // What it points at, before a side is chosen: a ring's middle, a line's end, the place itself.
            Vector2 spot = ring ? (atPhrase ? box.center : place)
                                : (atPhrase ? new Vector2(firstLine.xMax, firstLine.center.y) : place);
            bool inView = spot.x >= 0f && spot.y >= 0f && spot.x <= displaySize.x && spot.y <= displaySize.y;

            if (waiting)
            {
                if (!inView && moreTravelComing) return;
                waiting = false;
                landedAt = clock;
                scale = PointerMath.ScaleFor(displaySize.x);
                if (!ring)
                    side = (atPhrase ? PointerMath.ArrowAtLine(firstLine, displaySize, scale)
                                     : PointerMath.ArrowAtPoint(place, displaySize, scale)).Side;
                float waited = clock - askedAt, at = voiceAskedAt + waited;
                string what = ring ? (atPhrase ? "a ring round the phrase" : "a ring") : "an arrow from the " + SideName(side);
                Debug.Log($"[Point] t={at:F2}s {written} on {picture}: {what}" +
                          (waited > 0.02f ? $" — {waited:F2}s after its word: its spot was not in view yet" : ""));
            }

            // (a phrase's arrow goes to the line's end from the right, to its start from the left)
            if (!ring && atPhrase)
                spot = new Vector2(side == PointerMath.From.UpperRight || side == PointerMath.From.LowerRight ? firstLine.xMax : firstLine.xMin,
                                   firstLine.center.y);
            inView = spot.x >= 0f && spot.y >= 0f && spot.x <= displaySize.x && spot.y <= displaySize.y;
            target = spot;
            lassoSize = ring && atPhrase ? box.size : Vector2.zero;

            if (!inView && !warnedOutOfView && !moreTravelComing)
            {
                warnedOutOfView = true;
                Debug.LogWarning($"[Point] {written} on \"{picture}\": its spot is outside the part of the picture that shows — not drawn while it is.");
            }

            float alpha = 1f;
            if (leaving)
            {
                alpha = PointerMath.Leaving(clock - leftAt);
                if (alpha <= 0f) { Clear(); return; }
            }
            if (graphic.enabled != inView) graphic.enabled = inView;
            if (!inView) return;

            root.anchoredPosition = new Vector2(target.x, -target.y);
            float drawn = Drawn;
            if (!Mathf.Approximately(drawn, builtDrawn) || !Mathf.Approximately(alpha, builtAlpha) || (lassoSize - builtLasso).sqrMagnitude > 0.25f)
            {
                Build(drawn, alpha);
                builtDrawn = drawn;
                builtAlpha = alpha;
                builtLasso = lassoSize;
            }
        }

        static string SideName(PointerMath.From from)
        {
            switch (from)
            {
                case PointerMath.From.UpperRight: return "upper right";
                case PointerMath.From.UpperLeft: return "upper left";
                case PointerMath.From.LowerRight: return "lower right";
                default: return "lower left";
            }
        }

        // ---- Drawing --------------------------------------------------------------------

        readonly List<UIVertex> verts = new List<UIVertex>();
        readonly List<int> tris = new List<int>();

        // The shadow is three soft layers under the white edge (how far past the edge, how dark).
        static readonly (float past, float share)[] ShadowLayers = { (7f, 0.30f), (4f, 0.36f), (1.5f, 0.42f) };

        void Build(float drawn, float alpha)
        {
            verts.Clear();
            tris.Clear();
            Color fill = ContentCardUIBuilder.AccentColor;                          // the cards' accent (the take's Video style answers)
            Color edge = CardLook.Ink(Color.white);                                 // a white edge — ink in a style that outlines in ink
            Color shadow = CardLook.Shadow(new Color(0f, 0f, 0f, PointerMath.ShadowAlpha));
            fill.a *= alpha;
            edge.a *= alpha;
            shadow.a *= alpha;
            var drop = new Vector2(0f, PointerMath.ShadowDrop * scale);
            float e = PointerMath.EdgePx;

            if (!ring)
            {
                List<Vector2> outline = PointerMath.ArrowOutline(side, scale, drawn);
                if (outline.Count >= 3)
                {
                    if (shadow.a > 0.001f)
                        foreach (var (past, share) in ShadowLayers)
                            AddPolygon(PointerMath.Grow(outline, e + past), new Color(0f, 0f, 0f, shadow.a * share), drop);
                    AddPolygon(PointerMath.Grow(outline, e), edge, Vector2.zero);
                    AddPolygon(outline, fill, Vector2.zero);
                }
            }
            else
            {
                List<Vector2> path = atPhrase ? PointerMath.LassoPath(lassoSize, scale) : PointerMath.RingPath(scale);
                float stroke = PointerMath.RingStroke * scale;
                if (shadow.a > 0.001f)
                    foreach (var (past, share) in ShadowLayers)
                        AddStroke(path, stroke + 2f * (e + past), drawn, new Color(0f, 0f, 0f, shadow.a * share), drop);
                AddStroke(path, stroke + 2f * e, drawn, edge, Vector2.zero);
                AddStroke(path, stroke, drawn, fill, Vector2.zero);
            }
            graphic.Set(verts, tris);
        }

        // A point given y-down, relative to the target → the graphic's own space (y up).
        int Vert(Vector2 p, Vector2 shift, Color32 colour)
        {
            var v = UIVertex.simpleVert;
            v.position = new Vector3(p.x + shift.x, -(p.y + shift.y), 0f);
            v.color = colour;
            verts.Add(v);
            return verts.Count - 1;
        }

        void AddPolygon(List<Vector2> polygon, Color colour, Vector2 shift)
        {
            List<int> t = PointerMath.Triangulate(polygon);
            int first = verts.Count;
            Color32 c = colour;
            foreach (Vector2 p in polygon) Vert(p, shift, c);
            foreach (int i in t) tris.Add(first + i);
        }

        // A closed path, stroked `width` wide, as far round as `drawn` (0 → 1) from its first point.
        void AddStroke(List<Vector2> path, float width, float drawn, Color colour, Vector2 shift)
        {
            int n = path.Count;
            if (n < 3 || drawn <= 0f) return;
            Color32 c = colour;
            float half = width * 0.5f, upTo = Mathf.Clamp01(drawn) * n;      // in segments
            int whole = Mathf.FloorToInt(upTo);
            float part = upTo - whole;

            Vector2 Normal(int i)
            {
                Vector2 a = path[(i + n - 1) % n], b = path[(i + 1) % n];
                Vector2 d = (b - a).normalized;
                return new Vector2(d.y, -d.x);
            }
            int prevOut = -1, prevIn = -1;
            void Rib(Vector2 p, Vector2 normal)
            {
                int o = Vert(p + normal * half, shift, c), i = Vert(p - normal * half, shift, c);
                if (prevOut >= 0)
                {
                    tris.Add(prevOut); tris.Add(o); tris.Add(i);
                    tris.Add(prevOut); tris.Add(i); tris.Add(prevIn);
                }
                prevOut = o;
                prevIn = i;
            }
            for (int s = 0; s <= whole && s <= n; s++) Rib(path[s % n], Normal(s % n));
            if (whole < n && part > 1e-3f)
            {
                int a = whole % n, b = (whole + 1) % n;
                Rib(Vector2.Lerp(path[a], path[b], part), Vector2.Lerp(Normal(a), Normal(b), part).normalized);
            }
        }

        // ---- One wording for both owners ------------------------------------------------

        /// <summary>The warning for a {Point} the picture can't take (Shown says nothing: <see cref="Step"/> logs the landing).</summary>
        public static void Report(Outcome outcome, StageTags.PointMarker point, string pictureName, float t)
        {
            switch (outcome)
            {
                case Outcome.NeedsMarksFile:
                    Debug.LogWarning($"[Point] t={t:F2}s {point.Written}: \"{pictureName}\" has no {pictureName}{MarkSidecar.Suffix} beside it, so a phrase can't be " +
                                     "found on it — ignored. (Give the place in percent instead: {Point:x,y}.)");
                    break;
                case Outcome.NoSuchPhrase:
                    Debug.LogWarning($"[Point] t={t:F2}s {point.Written}: the phrase isn't in {pictureName}{MarkSidecar.Suffix} (no mark of that picture contains it) — ignored.");
                    break;
            }
        }
    }

    /// <summary>The pointer's mesh: whatever <see cref="PicturePointer"/> built this frame, drawn with the UI's own material.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public class PointerGraphic : MaskableGraphic
    {
        readonly List<UIVertex> verts = new List<UIVertex>();
        readonly List<int> indices = new List<int>();

        public int VertexCount => verts.Count;

        public void Set(List<UIVertex> vertices, List<int> triangles)
        {
            verts.Clear();
            verts.AddRange(vertices);
            indices.Clear();
            indices.AddRange(triangles);
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (verts.Count > 0 && indices.Count > 0) vh.AddUIVertexStream(verts, indices);
        }
    }
}
