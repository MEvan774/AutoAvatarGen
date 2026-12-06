using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace MugsTech.Stage
{
    /// <summary>
    /// The marks drawn on a picture: a child of the display that shows it
    /// (the media slot's RawImage, or a {BigImage}'s), so it rides everything
    /// the display itself does — the entry slide, the fade, an X post's
    /// push — and placed each frame through
    /// <see cref="MediaMotionMath.PictureToDisplay"/>, so it stays on its
    /// words while the picture's window moves (scroll, push-in). Clipped to
    /// the display in code: nothing is drawn past the picture's edge.
    ///
    /// The owner (MediaPresentationSystem for an {Image:}, BigImageCard) calls
    /// <see cref="Begin"/> when the picture goes up, <see cref="Add"/> when a
    /// {Mark} fires, and every frame <see cref="Advance"/> then
    /// <see cref="Step"/>. A mark whose lines are not wholly in view when
    /// its tag fires WAITS for the page to bring them in (while the page
    /// still has travelling to do) — it never lands off screen.
    /// </summary>
    public class PictureMarkLayer : MonoBehaviour
    {
        const float SettledAge = 1e6f;

        sealed class Shown
        {
            public int Mark;
            public string Text, Phrase;
            public Rect[] Rects;                 // the loaded picture's pixels, from its top-left
            public bool Dark;
            public bool Multiplies;              // a light page, and the build has the highlighter's blend
            public bool Waiting = true;
            public float AskedAt, StartedAt;
            public PictureMarkLog.Entry Entry;
            public readonly List<Image> Bands = new List<Image>();
            public readonly List<Image> Lines = new List<Image>();   // the underlines (a dark page)
        }

        RectTransform root;
        MarkSidecar side;
        string picture = "";
        float imageWidth, imageHeight;
        bool animated = true;
        float clock;
        Color ink;
        bool linearBlending;
        readonly List<Shown> shown = new List<Shown>();
        readonly List<Image> pool = new List<Image>();

        static Material s_Multiply;
        static bool s_MultiplyMissing;

        /// <summary>True while a picture with a marks file is up.</summary>
        public bool HasSidecar => side != null;
        /// <summary>How many marks this picture carries now (waiting ones included).</summary>
        public int Count => shown.Count;
        /// <summary>The marks file of the picture that is up.</summary>
        public MarkSidecar Sidecar => side;

        public bool AnyWaiting
        {
            get
            {
                foreach (Shown m in shown) if (m.Waiting) return true;
                return false;
            }
        }

        /// <summary>The layer for <paramref name="display"/> (made once; it stays with the display).</summary>
        public static PictureMarkLayer Create(RectTransform display)
        {
            var go = new GameObject("PictureMarks", typeof(RectTransform));
            go.transform.SetParent(display, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            rt.pivot = new Vector2(0.5f, 0.5f);
            go.transform.SetAsFirstSibling();           // under a Video style's outline
            var layer = go.AddComponent<PictureMarkLayer>();
            layer.root = rt;
            return layer;
        }

        /// <summary>
        /// A picture with a marks file goes up. <paramref name="lands"/>: its
        /// marks sweep in (false: the picture was cut in, or the Video style
        /// has no motion — a mark is then whole on its frame, as on a card).
        /// </summary>
        public void Begin(MarkSidecar sidecar, string pictureName, float loadedWidth, float loadedHeight, bool lands)
        {
            Clear();
            side = sidecar;
            picture = pictureName ?? "";
            imageWidth = loadedWidth;
            imageHeight = loadedHeight;
            animated = lands;
            clock = 0f;
            ink = DocumentTypography.Marker;            // CardLook.Highlight of the cards' highlighter (the take's Video style answers)
            linearBlending = QualitySettings.activeColorSpace == ColorSpace.Linear;
        }

        /// <summary>The picture has gone: its marks go with it.</summary>
        public void Clear()
        {
            foreach (Shown m in shown)
            {
                if (m.Waiting && m.Entry != null)
                {
                    m.Entry.Waiting = false;
                    Debug.LogWarning($"[Marks] {{Mark:\"{Shorten(m.Phrase)}\"}} on \"{picture}\": the picture went before its lines were in view — never shown.");
                }
                Release(m.Bands);
                Release(m.Lines);
            }
            shown.Clear();
            side = null;
        }

        void Release(List<Image> images)
        {
            foreach (Image img in images)
            {
                if (img == null) continue;
                img.enabled = false;
                pool.Add(img);
            }
            images.Clear();
        }

        /// <summary>
        /// A {Mark:"phrase"} fired on this picture at voice time
        /// <paramref name="voiceTime"/>. Ok: it is on the picture — showing
        /// from the next <see cref="Step"/> if its lines are in view, waiting
        /// for them otherwise.
        /// </summary>
        public MarkResult Add(string phrase, float voiceTime)
        {
            if (side == null) return MarkResult.NotFound;
            int index = side.Find(phrase);
            if (index < 0) return MarkResult.NotFound;
            foreach (Shown m in shown)
                if (m.Mark == index) return MarkResult.Repeated;
            if (shown.Count >= MarkSidecar.MaxMarksShown) return MarkResult.TooMany;

            var mark = new Shown
            {
                Mark = index,
                Text = side.Marks[index].Text,
                Phrase = phrase ?? "",
                Rects = side.RectsOn(index, imageWidth, imageHeight),
                Dark = side.Marks[index].Dark,
                AskedAt = clock,
                Entry = PictureMarkLog.Add(voiceTime, phrase ?? "", picture),
            };
            mark.Entry.Waiting = true;
            mark.Multiplies = !mark.Dark && Multiply() != null;
            foreach (Rect _ in mark.Rects)
            {
                mark.Bands.Add(NewImage(multiply: mark.Multiplies));
                if (mark.Dark) mark.Lines.Add(NewImage(multiply: false));
            }
            shown.Add(mark);
            return MarkResult.Ok;
        }

        Image NewImage(bool multiply)
        {
            Image img;
            if (pool.Count > 0)
            {
                img = pool[pool.Count - 1];
                pool.RemoveAt(pool.Count - 1);
            }
            else
            {
                var go = new GameObject("Mark", typeof(RectTransform));
                go.transform.SetParent(root, false);
                img = go.AddComponent<Image>();
                img.raycastTarget = false;
                img.type = Image.Type.Sliced;
                RectTransform rt = img.rectTransform;
                rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);      // placed from the display's top-left
                rt.pivot = new Vector2(0f, 1f);
            }
            img.sprite = CardLook.Shape(PictureMarkLook.CornerPx);
            img.material = multiply ? Multiply() : null;
            img.enabled = false;
            img.transform.SetAsLastSibling();
            return img;
        }

        // The highlighter's own blend (Shaders/UIMultiply); null when the build has lost it.
        static Material Multiply()
        {
            if (s_Multiply != null || s_MultiplyMissing) return s_Multiply;
            Shader shader = Resources.Load<Shader>("Shaders/UIMultiply");
            if (shader == null) shader = Shader.Find("MugsTech/UIMultiply");
            if (shader == null)
            {
                s_MultiplyMissing = true;
                Debug.LogWarning("[Marks] Shaders/UIMultiply isn't in this build — a mark on a light page is laid over the words instead of multiplying them.");
                return null;
            }
            s_Multiply = new Material(shader) { name = "PictureMark_Multiply", hideFlags = HideFlags.HideAndDontSave };
            return s_Multiply;
        }

        /// <summary>The layer's clock (the marks' sweeps and fades run on it).</summary>
        public void Advance(float dt) => clock += Mathf.Max(0f, dt);

        float Settled(float age) => animated || age < 0f ? age : SettledAge;

        /// <summary>
        /// One frame: lands the marks that were waiting and are now in view —
        /// or can't get any nearer (<paramref name="moreTravelComing"/> false:
        /// the page has no travelling left) — and places every mark for the
        /// window the display shows now.
        /// </summary>
        public void Step(Rect uv, Vector2 displaySize, bool moreTravelComing)
        {
            if (side == null) return;
            foreach (Shown m in shown)
            {
                if (!m.Waiting) continue;
                bool inView = InView(m, uv, displaySize);
                if (!inView && moreTravelComing) continue;
                m.Waiting = false;
                m.StartedAt = clock;
                float waited = clock - m.AskedAt;
                if (m.Entry != null)
                {
                    m.Entry.Waiting = false;
                    m.Entry.Shown = true;
                    m.Entry.WaitedSeconds = waited;
                }
                float at = m.Entry != null ? m.Entry.Time + waited : 0f;
                if (!inView)
                    Debug.LogWarning($"[Marks] t={at:F2}s {{Mark:\"{Shorten(m.Phrase)}\"}} on \"{picture}\": its lines are not wholly in the frame " +
                                     "(the picture is cropped there and goes no further) — marked as far as it shows.");
                else if (waited > 0.02f)
                    Debug.Log($"[Marks] t={at:F2}s Mark shown (\"{Shorten(m.Phrase)}\" on {picture}) — {waited:F2}s after its word: " +
                              "its lines were not in view yet.");
                else
                    Debug.Log($"[Marks] t={at:F2}s Mark shown (\"{Shorten(m.Phrase)}\" on {picture}{(m.Dark ? ", a dark part of the picture" : "")})");
            }
            Layout(uv, displaySize);
        }

        bool InView(Shown m, Rect uv, Vector2 size)
        {
            foreach (Rect r in m.Rects)
                if (!MediaMotionMath.FullyInView(MediaMotionMath.PictureToDisplay(r, imageWidth, imageHeight, uv, size.x, size.y), size.x, size.y))
                    return false;
            return true;
        }

        // The mark that landed next after this one (it fades this one to its pale tint), or null.
        Shown Newer(Shown m)
        {
            Shown next = null;
            int at = shown.IndexOf(m);
            for (int i = 0; i < shown.Count; i++)
            {
                Shown o = shown[i];
                if (o == m || o.Waiting) continue;
                bool later = o.StartedAt > m.StartedAt || (o.StartedAt == m.StartedAt && i > at);
                if (later && (next == null || o.StartedAt < next.StartedAt)) next = o;
            }
            return next;
        }

        void Layout(Rect uv, Vector2 size)
        {
            foreach (Shown m in shown)
            {
                float strength = 1f;
                if (!m.Waiting)
                {
                    Shown newer = Newer(m);
                    if (newer != null) strength = DocumentTypography.EarlierAlphaAt(Settled(clock - newer.StartedAt));
                }
                for (int k = 0; k < m.Rects.Length; k++)
                {
                    float swept = m.Waiting ? 0f : DocumentTypography.MarkSweepAt(Settled(clock - m.StartedAt), k);
                    Rect line = MediaMotionMath.PictureToDisplay(m.Rects[k], imageWidth, imageHeight, uv, size.x, size.y);
                    float from = Mathf.Min(line.width, line.height * 0.6f);
                    var drawn = new Rect(line.x, line.y, Mathf.Lerp(from, line.width, swept), line.height);

                    Color c = ink;
                    if (m.Dark) c.a = PictureMarkLook.DarkBandAlpha(ink.a, strength, linearBlending);
                    else c.a = Mathf.Clamp01(ink.a * strength) * (m.Multiplies ? 1f : 0.5f);   // (laid over, without its blend: fainter, so the words still read)
                    Place(m.Bands[k], MediaMotionMath.ClipToDisplay(drawn, size.x, size.y), swept > 0f, c);

                    if (!m.Dark) continue;
                    float thick = Mathf.Min(PictureMarkLook.UnderlinePx, line.height);
                    var under = new Rect(drawn.x, drawn.yMax - thick, drawn.width, thick);
                    Place(m.Lines[k], MediaMotionMath.ClipToDisplay(under, size.x, size.y), swept > 0f,
                          new Color(ink.r, ink.g, ink.b, PictureMarkLook.UnderlineAlpha * strength));
                }
            }
        }

        static void Place(Image img, Rect onDisplay, bool on, Color colour)
        {
            on = on && onDisplay.width > 0.5f && onDisplay.height > 0.5f;
            if (img.enabled != on) img.enabled = on;
            if (!on) return;
            img.rectTransform.anchoredPosition = new Vector2(onDisplay.xMin, -onDisplay.yMin);
            img.rectTransform.sizeDelta = new Vector2(onDisplay.width, onDisplay.height);
            img.color = colour;
        }

        // ---- What the self-tests read ---------------------------------------------------

        /// <summary>Where line <paramref name="line"/> of the <paramref name="mark"/>-th mark is drawn now (display units, y down), and whether it is.</summary>
        public bool TryGetBand(int mark, int line, out Rect onDisplay)
        {
            onDisplay = new Rect(0f, 0f, 0f, 0f);
            if (mark < 0 || mark >= shown.Count || line < 0 || line >= shown[mark].Bands.Count) return false;
            Image img = shown[mark].Bands[line];
            if (img == null || !img.enabled) return false;
            Vector2 p = img.rectTransform.anchoredPosition, s = img.rectTransform.sizeDelta;
            onDisplay = new Rect(p.x, -p.y, s.x, s.y);
            return true;
        }

        /// <summary>The colour the <paramref name="mark"/>-th mark's first band is drawn in now.</summary>
        public Color BandColour(int mark) =>
            mark >= 0 && mark < shown.Count && shown[mark].Bands.Count > 0 ? shown[mark].Bands[0].color : Color.clear;

        /// <summary>True while the <paramref name="mark"/>-th mark waits for its lines to come into view.</summary>
        public bool IsWaiting(int mark) => mark >= 0 && mark < shown.Count && shown[mark].Waiting;

        /// <summary>True when the <paramref name="mark"/>-th mark is drawn the dark page's way (half band + underline).</summary>
        public bool IsDark(int mark) => mark >= 0 && mark < shown.Count && shown[mark].Dark;

        // ---- One wording for both owners ------------------------------------------------

        /// <summary>The warning for a {Mark} this picture can't take (Ok says nothing: <see cref="Step"/> logs the landing).</summary>
        public static void Report(MarkResult result, string phrase, string pictureName, float t)
        {
            switch (result)
            {
                case MarkResult.NotFound:
                    Debug.LogWarning($"[Marks] t={t:F2}s {{Mark:\"{Shorten(phrase)}\"}}: the phrase isn't in {pictureName}{MarkSidecar.Suffix} " +
                                     "(no mark of that picture contains it) — ignored.");
                    break;
                case MarkResult.TooMany:
                    Debug.LogWarning($"[Marks] t={t:F2}s {{Mark:\"{Shorten(phrase)}\"}} ignored — a picture takes at most {MarkSidecar.MaxMarksShown} marks.");
                    break;
                case MarkResult.Repeated:
                    Debug.LogWarning($"[Marks] t={t:F2}s {{Mark:\"{Shorten(phrase)}\"}} ignored — that line of \"{pictureName}\" is already marked.");
                    break;
            }
        }

        static string Shorten(string text)
        {
            text = (text ?? "").Replace('\n', ' ');
            return text.Length <= 48 ? text : text.Substring(0, 45) + "…";
        }
    }
}
