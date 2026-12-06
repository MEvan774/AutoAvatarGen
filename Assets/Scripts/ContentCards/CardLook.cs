using MugsTech.Style;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// What a card asks the take's Video style (<see cref="VideoStyle.Active"/>)
/// about how it LOOKS. Every question takes Classic's own value and gets it
/// back unchanged in Classic, so the card code reads the way it always did —
/// <c>CardLook.Paper(DocumentTypography.Paper)</c> — and a style with its own
/// look answers with its own value. No card tests which style is on.
///
/// The paint look (Hand-drawn): white fill, a solid black outline, square
/// corners, no shadow, no texture, one accent; full-screen cards sit on the
/// opaque page instead of dimming the scene.
/// </summary>
public static class CardLook
{
    static VideoStyleProfile Style => VideoStyle.Active;

    /// <summary>A card's fill.</summary>
    public static Color Paper(Color classic) => Style.PaperOr(classic);
    /// <summary>Text, a rule, a second bar or segment — anything that isn't the accent.</summary>
    public static Color Ink(Color classic) => Style.InkOr(classic);
    /// <summary>The accent.</summary>
    public static Color Accent(Color classic) => Style.AccentOr(classic);
    /// <summary>Text drawn ON a filled bar or block, e.g. a value inside its bar.</summary>
    public static Color OnFill(Color classic) => Style.OnFillOr(classic);
    /// <summary>A highlighter's colour.</summary>
    public static Color Highlight(Color classic) => Style.Highlight(classic);
    /// <summary>A shadow's or a shade's colour (no alpha where nothing casts one).</summary>
    public static Color Shadow(Color classic) => Style.Shadow(classic);
    /// <summary>True when cards cast shadows and shade what lies under them.</summary>
    public static bool CastsShadows => Style.CastsShadows;
    /// <summary>True when a card may carry texture: paper grain, stamp wear, a scrolling pattern, a vignette.</summary>
    public static bool Textured => !Style.PaintLook;

    /// <summary>A box, bar or pill with corner <paramref name="radius"/> — square in the paint look.</summary>
    public static Sprite Shape(int radius) => StyleSpriteFactory.GetRoundedRect(Style.CornerRadius(radius));

    /// <summary>A box's corner radius in px — 0 where shapes are square.</summary>
    public static int Corner(int classic) => Style.CornerRadius(classic);
    /// <summary>The width of a frame drawn round something — the style's own outline where it has one.</summary>
    public static float Line(float classic) => Style.OutlineOr(classic);

    // ---- The layer under a full-screen card ---------------------------------------------

    /// <summary>The layer's colour before it is up (alpha 0): Classic's black dim, or the page.</summary>
    public static Color LayerClear => Style.Layer(new Color(0f, 0f, 0f, 0f));
    /// <summary>How opaque the layer gets: Classic's dim, or fully.</summary>
    public static float LayerAlpha(float classic) => Style.LayerAlpha(classic);
    /// <summary>True when that layer hides the scene (and Mugs) completely: an opaque page, not a dim.</summary>
    public static bool LayerCovers => Style.LayerAlpha(0.5f) >= 1f;
    /// <summary>Text and lines that sit straight on that layer: white on Classic's dim, ink on the page.</summary>
    public static Color OnLayer(Color classic) => Style.InkOr(classic);

    /// <summary>
    /// A full-screen card that never dimmed the scene (BigMedia, BigImage)
    /// gets the page behind it in a style that puts full-screen cards on a
    /// page: a first child, so everything else draws over it. Null in Classic.
    /// </summary>
    public static Image Page(RectTransform card)
    {
        if (!Style.PaintLook) return null;
        Image page = ContentCardUIBuilder.CreateImage(card, "Page", Style.Layer(new Color(0f, 0f, 0f, 1f)));
        ContentCardUIBuilder.SetStretch(page.rectTransform, 0f, 0f, 0f, 0f);
        page.transform.SetAsFirstSibling();
        return page;
    }

    // ---- Outlines -----------------------------------------------------------------------

    /// <summary>
    /// The card outline of the take's style, drawn just inside
    /// <paramref name="box"/>'s edge and over its fill (a child of it). Null
    /// when the style has none (Classic).
    /// </summary>
    public static Image Outline(RectTransform box) => Frame(box, Style.OutlinePx, Style.Ink);

    /// <summary>A frame of <paramref name="px"/> (1080p pixels) just inside <paramref name="box"/>'s edge; null when px is 0.</summary>
    public static Image Frame(RectTransform box, float px, Color color)
    {
        int thickness = Mathf.RoundToInt(px);
        if (thickness <= 0 || box == null) return null;
        var go = new GameObject("Outline", typeof(RectTransform));
        go.transform.SetParent(box, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
        Image img = go.AddComponent<Image>();
        img.sprite = StyleSpriteFactory.GetOutline(thickness);
        img.type = Image.Type.Sliced;
        img.fillCenter = false;
        img.color = color;
        img.raycastTarget = false;
        return img;
    }
}
