using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using MugsTech.Style;

namespace MugsTech.Stage
{
    /// <summary>
    /// Draws the end screen's layout (rules and numbers: <see cref="EndScreenMath"/>):
    /// a short line over two EMPTY framed slots — one 16:9, one round — that the
    /// creator lays YouTube's own end-screen elements over. Built hidden when
    /// the script has an {EndScreen}; MediaPresentationSystem shows it on the
    /// frame the voice has ended, and it stays to the take's last frame.
    ///
    /// Nothing here moves: the slots must sit where the result JSON says they
    /// are for as long as YouTube's elements lie on them. So this is not a
    /// content card (no entry slide, no tilt, no idle float), and the layout is
    /// measured against the frame once, when it shows.
    ///
    /// The look goes through <see cref="CardLook"/>: Classic — the cards' paper
    /// as a 6 px frame round a shaded window, with the cards' shadow; the paint
    /// look — a white box with the style's ink outline, no shadow. The round
    /// slot is round in both. Sort order 30100: over the card zones (which are
    /// empty by then), under everything that could still cover the frame.
    /// </summary>
    public class EndScreenOverlay : MonoBehaviour
    {
        public const int SortOrder = 30100;

        MediaPresentationSystem mps;
        RectTransform overlay, layout;
        TextMeshProUGUI line;
        readonly List<RectTransform> slotRects = new List<RectTransform>();

        public static EndScreenOverlay Create(MediaPresentationSystem mps)
        {
            if (mps == null || mps.mediaCanvas == null)
            {
                Debug.LogWarning("[EndScreen] no media canvas — the end screen can't be drawn.");
                return null;
            }
            var go = new GameObject("EndScreenOverlay");
            go.transform.SetParent(mps.transform, false);
            var o = go.AddComponent<EndScreenOverlay>();
            o.mps = mps;
            o.Build((RectTransform)mps.mediaCanvas.transform);
            return o;
        }

        /// <summary>Builds the layout under <paramref name="host"/>, hidden. Public for the self-tests, which have no take.</summary>
        public void Build(RectTransform host)
        {
            var container = new GameObject("EndScreen_Container", typeof(RectTransform), typeof(Canvas));
            container.transform.SetParent(host, false);
            overlay = container.GetComponent<RectTransform>();
            overlay.anchorMin = Vector2.zero;
            overlay.anchorMax = Vector2.one;
            overlay.offsetMin = overlay.offsetMax = Vector2.zero;
            Canvas sub = container.GetComponent<Canvas>();
            sub.overrideSorting = true;
            sub.sortingOrder = SortOrder;

            // Everything is laid out in FRAME px (1920 x 1080, y down from the
            // top-left) under this one rect; Show() fits it to the frame.
            layout = ContentCardUIBuilder.CreateChild(overlay, "Layout");
            layout.anchorMin = layout.anchorMax = new Vector2(0.5f, 0.5f);
            layout.pivot = new Vector2(0f, 1f);
            layout.sizeDelta = new Vector2(FrameW, FrameH);

            foreach (EndScreenMath.Slot slot in EndScreenMath.Slots())
                slotRects.Add(BuildSlot(slot));
            BuildLine();

            container.SetActive(false);
        }

        const float FrameW = 1920f, FrameH = 1080f;

        RectTransform Place(string name, Rect px)
        {
            RectTransform rt = ContentCardUIBuilder.CreateChild(layout, name);
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.sizeDelta = px.size;
            rt.anchoredPosition = new Vector2(px.x, -px.y);
            return rt;
        }

        RectTransform BuildSlot(EndScreenMath.Slot slot)
        {
            Rect px = EndScreenMath.SlotRectPx(slot.Element, FrameW, FrameH);
            RectTransform box = Place(slot.Round ? "Slot_Round" : "Slot_Video", px);

            // The round slot is round in every style; the 16:9 one has the style's corner.
            int radius = slot.Round ? Mathf.RoundToInt(px.width * 0.5f) : CardLook.Corner(Mathf.RoundToInt(EndScreenMath.CornerPx));
            int outline = Mathf.Max(1, Mathf.RoundToInt(CardLook.Line(EndScreenMath.OutlinePx)));

            if (CardLook.CastsShadows)
            {
                // The cards' own shadow (ContentCardUIBuilder's numbers), in this slot's shape.
                int blur = ContentCardUIBuilder.ShadowBlurPx;
                Image shadow = Layer(box, "Shadow", EndScreenSprites.Shadow(radius, blur), ContentCardUIBuilder.ShadowColor);
                float grow = ContentCardUIBuilder.ShadowGrowPx, down = ContentCardUIBuilder.ShadowOffsetYPx;
                shadow.rectTransform.offsetMin = new Vector2(-grow, -grow - down);
                shadow.rectTransform.offsetMax = new Vector2(grow, grow - down);
            }

            Layer(box, "Shade", EndScreenSprites.Fill(radius), CardLook.Paper(new Color(0f, 0f, 0f, EndScreenMath.ShadeAlpha)));
            Layer(box, "Frame", EndScreenSprites.Ring(radius, outline), CardLook.Ink(CardPaper()));
            return box;
        }

        static Image Layer(RectTransform box, string name, Sprite sprite, Color colour)
        {
            RectTransform rt = ContentCardUIBuilder.CreateChild(box, name);
            Image img = rt.gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.type = Image.Type.Sliced;
            img.color = colour;
            img.raycastTarget = false;
            return img;
        }

        // The cards' paper as ContentCardUIBuilder.CreateBackground finds it (opaque: it is a line here).
        static Color CardPaper()
        {
            ChannelStylePreset preset = StyleManager.Instance != null ? StyleManager.Instance.ActivePreset : null;
            Color c = preset != null ? BackdropPalette.CardPaper(preset.cardBackgroundColor) : new Color(0.93f, 0.925f, 0.96f, 1f);
            c.a = 1f;
            return c;
        }

        void BuildLine()
        {
            line = ContentCardUIBuilder.CreateText(layout, "Line", Color.white, EndScreenMath.LinePx, TextAlignmentOptions.TopLeft);
            CardTypography.ApplyWeight(line, CardTypography.Weight.Bold);
            line.enableAutoSizing = false;
            line.textWrappingMode = TextWrappingModes.NoWrap;
            line.overflowMode = TextOverflowModes.Overflow;
            line.characterSpacing = ChapterTitles.LabelLetterSpacing;
            line.fontSize = EndScreenMath.LinePx;
            line.color = CardLook.OnLayer(Color.white);
            line.text = EndScreenMath.Line;

            if (CardLook.CastsShadows)
            {
                // The chapter title's soft dark shadow, so white reads on any backdrop.
                Material m = line.fontMaterial;
                m.EnableKeyword("UNDERLAY_ON");
                m.SetColor("_UnderlayColor", new Color(0f, 0f, 0f, 0.55f));
                m.SetFloat("_UnderlayOffsetX", 0f);
                m.SetFloat("_UnderlayOffsetY", -0.6f);
                m.SetFloat("_UnderlayDilate", 0.15f);
                m.SetFloat("_UnderlaySoftness", 0.6f);
                line.UpdateMeshPadding();
            }

            // Its capitals' top on LineCapTop, starting at the video element's left edge.
            var fi = line.font.faceInfo;
            float scale = line.fontSize / Mathf.Max(1f, fi.pointSize) * Mathf.Max(0.0001f, fi.scale);
            float capTopInBox = (fi.ascentLine - fi.capLine) * scale;
            Vector2 size = line.GetPreferredValues(100000f, 100000f);
            RectTransform rt = line.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.sizeDelta = new Vector2(size.x + 8f, size.y);
            rt.anchoredPosition = new Vector2(EndScreenMath.VideoElement.x * FrameW, -(EndScreenMath.LineCapTop * FrameH - capTopInBox));
        }

        /// <summary>The layout is on the frame from this frame on.</summary>
        public void Show()
        {
            if (overlay == null) return;
            overlay.gameObject.SetActive(true);
            FitToFrame();
        }

        public bool IsShowing => overlay != null && overlay.gameObject.activeInHierarchy;

        // The frame's top-left corner and size in the overlay's own space, as the
        // recording camera sees it — the canvas can be mirrored (see ContentCard),
        // and then the layout flips its own X so it still reads left to right.
        void FitToFrame()
        {
            Rect r = overlay.rect;
            Vector2 topLeft = new Vector2(r.xMin, r.yMax), bottomRight = new Vector2(r.xMax, r.yMin);
            Camera cam = Cam();
            if (cam != null)
            {
                Rect pr = cam.pixelRect;
                if (RectTransformUtility.ScreenPointToLocalPointInRectangle(overlay, new Vector2(pr.xMin, pr.yMax), cam, out Vector2 a) &&
                    RectTransformUtility.ScreenPointToLocalPointInRectangle(overlay, new Vector2(pr.xMax, pr.yMin), cam, out Vector2 b))
                {
                    topLeft = a;
                    bottomRight = b;
                }
            }
            float kx = (bottomRight.x - topLeft.x) / FrameW, ky = (topLeft.y - bottomRight.y) / FrameH;
            layout.anchoredPosition = topLeft - r.center;
            layout.localScale = new Vector3(kx, Mathf.Abs(ky) > 1e-6f ? ky : 1f, 1f);
        }

        Camera Cam()
        {
            if (mps == null) return null;
            if (mps.mediaCanvas != null && mps.mediaCanvas.worldCamera != null) return mps.mediaCanvas.worldCamera;
            return mps.mainCamera != null ? mps.mainCamera : Camera.main;
        }

        // ---- Self-test access ----------------------------------------------------
        public RectTransform Layout => layout;
        public TMP_Text LineText => line;
        public IReadOnlyList<RectTransform> SlotRects => slotRects;
    }

    /// <summary>
    /// The slots' three shapes — a filled box, its frame and its shadow — as
    /// 9-sliced sprites drawn from one distance function, so a round slot is
    /// the same code as a square one (corner radius = half its size). Edges are
    /// one pixel soft; a radius of 0 gives hard square corners.
    /// </summary>
    public static class EndScreenSprites
    {
        static readonly Dictionary<long, Sprite> s_Cache = new Dictionary<long, Sprite>();

        public static Sprite Fill(int radius) => Get(0, radius, 0);
        public static Sprite Ring(int radius, int thickness) => Get(1, radius, Mathf.Max(1, thickness));
        public static Sprite Shadow(int radius, int blur) => Get(2, radius, Mathf.Max(1, blur));

        static Sprite Get(int kind, int radius, int amount)
        {
            radius = Mathf.Clamp(radius, 0, 400);
            long key = ((long)kind << 40) | ((long)radius << 20) | (uint)amount;
            if (s_Cache.TryGetValue(key, out Sprite cached) && cached != null) return cached;

            // The shape is inset `pad` px in the texture (a shadow's blur lies outside it).
            int pad = kind == 2 ? amount : 0;
            int border = Mathf.Max(radius, kind == 1 ? amount : 0) + pad + 2;
            int size = border * 2 + 2;
            float half = size * 0.5f - pad;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var px = new Color[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = Distance(x + 0.5f - size * 0.5f, y + 0.5f - size * 0.5f, half, radius);
                px[y * size + x] = new Color(1f, 1f, 1f, Alpha(kind, d, amount));
            }
            tex.SetPixels(px);
            tex.Apply();
            Sprite spr = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0,
                SpriteMeshType.FullRect, new Vector4(border, border, border, border));
            spr.name = $"EndScreen_{(kind == 0 ? "Fill" : kind == 1 ? "Ring" : "Shadow")}_{radius}_{amount}";
            s_Cache[key] = spr;
            return spr;
        }

        /// <summary>Signed distance (px, negative inside) from a point to a box of half-size <paramref name="half"/> with rounded corners.</summary>
        public static float Distance(float x, float y, float half, float radius)
        {
            float qx = Mathf.Abs(x) - (half - radius), qy = Mathf.Abs(y) - (half - radius);
            float outside = Mathf.Sqrt(Mathf.Max(qx, 0f) * Mathf.Max(qx, 0f) + Mathf.Max(qy, 0f) * Mathf.Max(qy, 0f));
            return outside + Mathf.Min(Mathf.Max(qx, qy), 0f) - radius;
        }

        /// <summary>How much of a pixel at distance <paramref name="d"/> a shape covers: the box, its frame of <paramref name="amount"/> px, or its shadow blurred over <paramref name="amount"/> px.</summary>
        public static float Alpha(int kind, float d, int amount)
        {
            float inside = Mathf.Clamp01(0.5f - d);
            if (kind == 0) return inside;
            if (kind == 1) return Mathf.Clamp01(inside - Mathf.Clamp01(0.5f - (d + amount)));
            float t = Mathf.Clamp01(0.5f - d / (2f * amount));   // 1 well inside, 0 a blur's width outside
            return t * t * (3f - 2f * t);
        }
    }
}
