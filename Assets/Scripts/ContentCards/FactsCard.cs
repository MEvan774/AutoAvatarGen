using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// The fact sheet: a title over two to five label-and-value rows — a product's
/// price, date and maker, or a company's three numbers, on one card.
/// Tag: {Facts:"Title","Label=Value;Label=Value;…","source",duration|Start[,Left|,Right]}
///      {Facts:End}
///
/// A side content card by every rule the others follow (opposite Mugs, wide
/// and centred while he is off, the wide fit). The title (bold) sits over an
/// accent rule; each row has its label (regular, quiet) on the left and its
/// value (bold) on the right, on one baseline, with a hairline between rows;
/// the source beneath, where the Compare has its. The whole group is centred
/// in the card. Sizes and the row rules are <see cref="FactsMath"/>'s.
///
/// The rows are simply there: the card's own entrance is its only motion (no
/// count-up, no stagger), so there is nothing here for a cut to shorten.
/// Every word shown is one of the tag's fields as written.
/// </summary>
public class FactsCard : ContentCard
{
    protected override ContentCardType CardType => ContentCardType.Facts;

    private TextMeshProUGUI title;
    private TextMeshProUGUI source;
    private Image titleRule;
    private readonly TextMeshProUGUI[] labels = new TextMeshProUGUI[FactsMath.MaxRows];
    private readonly TextMeshProUGUI[] values = new TextMeshProUGUI[FactsMath.MaxRows];
    private readonly Image[] hairlines = new Image[FactsMath.MaxRows - 1];

    private FactsMath.Data data;
    private Vector2 laidOutSize = new Vector2(-1f, -1f);

    /// <summary>The last layout (sizes, warnings) — read by the self-tests.</summary>
    public CardTypography.Report Layout { get; private set; }
    public int RowCount => data != null ? data.Rows.Count : 0;
    public TextMeshProUGUI TitleText => title;
    public TextMeshProUGUI SourceText => source;
    public TextMeshProUGUI LabelText(int i) => labels[i];
    public TextMeshProUGUI ValueText(int i) => values[i];
    public Image TitleRule => titleRule;
    public Image Hairline(int i) => hairlines[i];
    /// <summary>The one value size of this sheet, and its label size, in reference px.</summary>
    public float ValueSizePx { get; private set; }
    public float LabelSizePx { get; private set; }

    protected override void BuildUI()
    {
        Image background = ContentCardUIBuilder.CreateBackground(rectTransform);

        title = ContentCardUIBuilder.CreateText(rectTransform, "Title", ContentCardUIBuilder.TextPrimary,
            FactsMath.TitlePx, TextAlignmentOptions.TopLeft);
        CardTypography.PrepareText(title, CardTypography.Weight.Bold, TextAlignmentOptions.TopLeft);

        titleRule = ContentCardUIBuilder.CreateImage(rectTransform, "TitleRule", ContentCardUIBuilder.AccentColor);
        PinTopLeft(titleRule.rectTransform);

        // The hairline and the labels are the paper with ink mixed in, opaque:
        // the take blends in linear space, where a see-through dark line or
        // word comes out paler than on the sheet the look was picked from (on
        // the first take the labels measured 97 where the sheet has 74).
        Color paper = background.color;
        Color ink = ContentCardUIBuilder.TextPrimary;
        Color hair = OnPaper(paper, new Color(ink.r, ink.g, ink.b, FactsMath.HairlineInk));
        Color quiet = OnPaper(paper, ContentCardUIBuilder.TextSecondary);
        for (int i = 0; i < hairlines.Length; i++)
        {
            hairlines[i] = ContentCardUIBuilder.CreateImage(rectTransform, "Hairline" + (i + 1), CardLook.Ink(hair));
            PinTopLeft(hairlines[i].rectTransform);
            hairlines[i].gameObject.SetActive(false);
        }

        for (int i = 0; i < FactsMath.MaxRows; i++)
        {
            labels[i] = ContentCardUIBuilder.CreateText(rectTransform, "Label" + (i + 1), quiet,
                FactsMath.LabelPx(FactsMath.MaxRows), TextAlignmentOptions.TopLeft);
            CardTypography.PrepareText(labels[i], CardTypography.Weight.Regular, TextAlignmentOptions.TopLeft);

            values[i] = ContentCardUIBuilder.CreateText(rectTransform, "Value" + (i + 1), ContentCardUIBuilder.TextPrimary,
                FactsMath.ValuePx(FactsMath.MaxRows), TextAlignmentOptions.TopRight);
            CardTypography.PrepareText(values[i], CardTypography.Weight.Bold, TextAlignmentOptions.TopRight);

            labels[i].gameObject.SetActive(false);
            values[i].gameObject.SetActive(false);
        }

        source = ContentCardUIBuilder.CreateText(rectTransform, "Source", ContentCardUIBuilder.TextTertiary,
            FactsMath.SourcePx, TextAlignmentOptions.TopLeft);
        CardTypography.PrepareText(source, CardTypography.Weight.Regular, TextAlignmentOptions.TopLeft);
    }

    /// <summary>
    /// <paramref name="colour"/> laid over <paramref name="paper"/> at its own
    /// strength, as one opaque colour — mixed the way a still is (in gamma
    /// space), so it looks the same whatever space the take blends in.
    /// </summary>
    public static Color OnPaper(Color paper, Color colour)
    {
        Color c = Color.Lerp(paper, colour, colour.a);
        c.a = 1f;
        return c;
    }

    static void PinTopLeft(RectTransform rt)
    {
        rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
        rt.pivot = new Vector2(0f, 1f);
    }

    public override void Initialize(ContentCardEvent evt, ContentCardAssets assets)
    {
        string[] f = evt.fields != null && evt.fields.Length == 3
            ? evt.fields
            : new[] { evt.primaryText ?? "", evt.secondaryText ?? "", evt.tertiaryText ?? "" };
        data = FactsMath.Parse(f[1]);   // the parser has already said what was left out

        title.text = f[0] ?? string.Empty;
        source.text = f[2] ?? string.Empty;
        int n = data.Rows.Count;
        for (int i = 0; i < FactsMath.MaxRows; i++)
        {
            bool on = i < n;
            labels[i].gameObject.SetActive(on);
            values[i].gameObject.SetActive(on);
            labels[i].text = on ? data.Rows[i].Label : string.Empty;
            values[i].text = on ? data.Rows[i].Value : string.Empty;
        }
        for (int i = 0; i < hairlines.Length; i++) hairlines[i].gameObject.SetActive(i < n - 1);

        LayoutCard(log: true);
    }

    void LateUpdate()
    {
        // Only when the card's size changed after Initialize — the slide moves
        // the card, it never resizes it.
        if (data != null && CardTypography.CardSize(rectTransform) != laidOutSize) LayoutCard(log: false);
    }

    // The stage changed under the open card: lay out again even on the frame
    // the rect hasn't resized yet.
    protected override void OnStageLayoutChanged() => laidOutSize = new Vector2(-1f, -1f);

    // =====================================================================
    // Layout
    // =====================================================================

    // The side card lays out at its width's scale. In the wide slot the scale
    // is stepped down until the card's own report says it fits (FitWide).
    private void LayoutCard(bool log)
    {
        if (!IsWideLayout) { LayoutCardOnce(log); return; }
        FitWide(() => LayoutCardOnce(false), () => Layout);
        if (log) LayoutCardOnce(true);
    }

    // One row as it will be placed (card px).
    private struct RowBox
    {
        public float ValueBox, ValueInk, ValueH, LabelBox, LabelH, Height;
        public int ValueLines, LabelLines;
    }
    private readonly RowBox[] rowBoxes = new RowBox[FactsMath.MaxRows];

    private void LayoutCardOnce(bool log)
    {
        Vector2 size = CardTypography.CardSize(rectTransform);
        laidOutSize = size;
        float k = LayoutScale(size);
        float pad = CardTypography.PaddingFor(size);
        float innerW = size.x - 2f * pad, innerH = size.y - 2f * pad;
        int n = RowCount;
        var report = new CardTypography.Report { Card = CardTypography.CardLabel("Facts", title.text) };
        // Kept in the report either way; said in the log once, not on every pass of the wide fit.
        void Warn(string message) { if (log) report.Warn(message); else report.Warnings.Add(message); }

        // ---- Title: two lines at most at its size, else smaller ----
        float titleSize = FactsMath.TitlePx * k;
        while (titleSize > FactsMath.TitleFloorPx * k + 0.01f && Lines(title, titleSize, innerW) > FactsMath.MaxLines)
            titleSize = Mathf.Max(FactsMath.TitleFloorPx * k, titleSize - 2f * k);
        float hTitle = title.text.Length > 0 ? CardTypography.MeasureHeight(title, titleSize, innerW) : 0f;
        if (Lines(title, titleSize, innerW) > FactsMath.MaxLines)
            Warn($"{report.Card}: the title takes more than {FactsMath.MaxLines} lines even at {FactsMath.TitleFloorPx:F0} px — shorten it.");
        float ruleGap = FactsMath.TitleRuleGapPx * k, rule = FactsMath.TitleRulePx * k;

        float sourceSize = FactsMath.SourcePx * k;
        float hSrc = source.text.Length > 0 ? CardTypography.MeasureHeight(source, sourceSize, innerW) : 0f;
        float gSrc = hSrc > 0f ? FactsMath.SourceGapPx * k : 0f;
        float fixedH = hTitle + ruleGap + rule + gSrc + hSrc;

        // ---- Rows: one value size for the sheet ----
        float gap = FactsMath.ColumnGapPx * k;
        float air = FactsMath.RowAirPx(n) * k;
        float v = FactsMath.ValuePx(n) * k;
        float oneLineFloor = Mathf.Min(v, FactsMath.OneLineFloorPx * k), floor = FactsMath.ValueFloorPx * k;
        // 1. As large as the row count allows while every label and value share a line.
        while (v > oneLineFloor + 0.01f && !PairsShareALine(n, v, k, innerW, gap))
            v = Mathf.Max(oneLineFloor, v - 2f * k);
        // 2. What still doesn't fit wraps to two lines; 3. more than that — or,
        //    where no smaller scale will come (the side card, the wide fit at
        //    its floor), a group taller than the card — and the type shrinks.
        bool heightIsMine = !IsWideLayout || WideFit <= WideFitFloor(size) + 1e-3f;
        float rowsH, group;
        bool tooManyLines, tooTall;
        for (;;)
        {
            rowsH = MeasureRows(n, v, k, innerW, gap, air, out tooManyLines);
            group = fixedH + rowsH;
            tooTall = group > innerH + 0.5f;
            if ((!tooManyLines && !(tooTall && heightIsMine)) || v <= floor + 0.01f) break;
            v = Mathf.Max(floor, v - 2f * k);
        }
        float l = FactsMath.LabelFor(n, v / k) * k;
        ValueSizePx = v / k;
        LabelSizePx = l / k;
        if (tooManyLines)
            Warn($"{report.Card}: a label or value takes more than {FactsMath.MaxLines} lines even at {FactsMath.ValueFloorPx:F0} px — shorten it.");
        if (tooTall && heightIsMine)
            Warn($"{report.Card}: the rows are too long for the card's height — the text overflows the padding.");

        // ---- Stack the group, centred vertically ----
        float y = pad + Mathf.Max(0f, (innerH - group) * 0.5f);
        report.GroupHeight = group;
        report.InnerHeight = innerH;

        if (hTitle > 0f)
        {
            title.fontSize = titleSize;
            CardTypography.PlaceRow(title, pad, y, hTitle);
            report.Add("title", title, titleSize / k, FactsMath.TitleFloorPx);
            y += hTitle;
        }
        y += ruleGap;
        titleRule.rectTransform.anchoredPosition = new Vector2(pad, -y);
        titleRule.rectTransform.sizeDelta = new Vector2(innerW, rule);
        y += rule;

        for (int i = 0; i < n; i++)
        {
            RowBox b = rowBoxes[i];
            TextMeshProUGUI value = values[i], label = labels[i];

            value.fontSize = v;
            value.textWrappingMode = b.ValueLines > 1 ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
            float vTop = y + (b.Height - b.ValueH) * 0.5f;
            CardTypography.PlaceBox(value, pad + innerW - b.ValueBox, vTop, b.ValueBox, b.ValueH);

            label.fontSize = l;
            label.textWrappingMode = b.LabelLines > 1 ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
            // One line: on the value's first baseline. More: its block centred in the row.
            float lTop = b.LabelLines == 1
                ? vTop + AscentPx(value, v) - AscentPx(label, l)
                : y + (b.Height - b.LabelH) * 0.5f;
            CardTypography.PlaceBox(label, pad, lTop, b.LabelBox, b.LabelH);

            y += b.Height;
            if (i < n - 1)
            {
                RectTransform h = hairlines[i].rectTransform;
                h.anchoredPosition = new Vector2(pad, -(y - FactsMath.HairlinePx * 0.5f));
                h.sizeDelta = new Vector2(innerW, FactsMath.HairlinePx);
            }
        }
        if (n > 0)
        {
            report.Add("value", values[0], v / k, FactsMath.ValueFloorPx);
            report.Add("label", labels[0], l / k, FactsMath.LabelFloorPx);
        }

        if (hSrc > 0f)
        {
            y += gSrc;
            source.fontSize = sourceSize;
            CardTypography.PlaceRow(source, pad, y, hSrc);
            report.Add("source", source, FactsMath.SourcePx, FactsMath.SourceFloorPx);
        }

        Layout = report;
        if (log) report.LogSummary();
    }

    // True when, at value size v, every row's label and value fit one line together.
    private bool PairsShareALine(int n, float v, float k, float innerW, float gap)
    {
        float l = FactsMath.LabelFor(n, v / k) * k;
        for (int i = 0; i < n; i++)
            if (CardTypography.MeasureLineWidth(labels[i], l) + gap + CardTypography.MeasureLineWidth(values[i], v) > innerW)
                return false;
        return true;
    }

    // Fills rowBoxes for value size v and returns the rows' total height.
    private float MeasureRows(int n, float v, float k, float innerW, float gap, float air, out bool tooManyLines)
    {
        float l = FactsMath.LabelFor(n, v / k) * k;
        float slack = 4f * k;   // a one-line box a hair wider than its text, so rounding never wraps it
        float total = 0f;
        tooManyLines = false;
        for (int i = 0; i < n; i++)
        {
            var b = new RowBox();
            float wv = CardTypography.MeasureLineWidth(values[i], v);
            float wl = CardTypography.MeasureLineWidth(labels[i], l);
            float lineV = LineHeight(values[i], v), lineL = LineHeight(labels[i], l);

            if (wl + gap + wv <= innerW)
            {
                b.ValueBox = wv + slack; b.ValueInk = wv; b.ValueH = lineV; b.ValueLines = 1;
                b.LabelBox = innerW - gap - wv; b.LabelH = lineL; b.LabelLines = 1;
            }
            else
            {
                // The value wraps inside its share of the width; the label gets what is left.
                float share = innerW * FactsMath.ValueShare;
                if (wv <= share)
                {
                    b.ValueBox = wv + slack; b.ValueInk = wv; b.ValueH = lineV; b.ValueLines = 1;
                }
                else
                {
                    values[i].fontSize = v;
                    values[i].textWrappingMode = TextWrappingModes.Normal;
                    Vector2 pref = values[i].GetPreferredValues(share, 0f);
                    b.ValueBox = share; b.ValueInk = Mathf.Min(share, pref.x); b.ValueH = pref.y;
                    b.ValueLines = Mathf.Max(1, Mathf.RoundToInt(pref.y / Mathf.Max(1f, lineV)));
                }
                b.LabelBox = Mathf.Max(1f, innerW - gap - b.ValueInk);
                if (wl <= b.LabelBox)
                {
                    b.LabelH = lineL; b.LabelLines = 1;
                }
                else
                {
                    labels[i].textWrappingMode = TextWrappingModes.Normal;
                    b.LabelH = CardTypography.MeasureHeight(labels[i], l, b.LabelBox);
                    b.LabelLines = Mathf.Max(1, Mathf.RoundToInt(b.LabelH / Mathf.Max(1f, lineL)));
                }
            }
            if (b.ValueLines > FactsMath.MaxLines || b.LabelLines > FactsMath.MaxLines) tooManyLines = true;
            b.Height = Mathf.Max(b.ValueH, b.LabelH) + 2f * air;
            rowBoxes[i] = b;
            total += b.Height;
        }
        return total;
    }

    // The smallest scale the wide fit may use (ContentCard.FitWide's own floor).
    private static float WideFitFloor(Vector2 size)
    {
        float full = CardTypography.ScaleFor(size);
        return full > 0f ? Mathf.Min(1f, size.y / CardTypography.ReferenceCardHeight / full) : 1f;
    }

    private static int Lines(TMP_Text t, float size, float width)
    {
        if (string.IsNullOrEmpty(t.text)) return 0;
        float line = LineHeight(t, size);
        TextWrappingModes wrap = t.textWrappingMode;
        t.textWrappingMode = TextWrappingModes.Normal;
        float h = CardTypography.MeasureHeight(t, size, width);
        t.textWrappingMode = wrap;
        return Mathf.Max(1, Mathf.RoundToInt(h / Mathf.Max(1f, line)));
    }

    // One line's height at a size (the text's own, so a fallback glyph counts).
    private static float LineHeight(TMP_Text t, float size)
    {
        TextWrappingModes wrap = t.textWrappingMode;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.fontSize = size;
        float h = t.GetPreferredValues(100000f, 100000f).y;
        t.textWrappingMode = wrap;
        return h;
    }

    // Distance from the top of a text's box down to its first baseline.
    private static float AscentPx(TMP_Text t, float size)
    {
        if (t.font == null) return size * 0.97f;
        var fi = t.font.faceInfo;
        return fi.ascentLine * (size / Mathf.Max(1f, fi.pointSize) * Mathf.Max(0.0001f, fi.scale));
    }
}
