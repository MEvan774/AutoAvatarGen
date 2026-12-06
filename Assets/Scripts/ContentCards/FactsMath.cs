using System.Collections.Generic;

/// <summary>
/// The fact sheet's rules without the engine: how its middle field is read
/// and how large its rows are for their number. Pure — no engine calls, no
/// logging — so the self-tests read it offline.
///
/// <c>{Facts:"Title","Label=Value;Label=Value;…","source",duration|Start[,Left|,Right]}</c>
///
/// The middle field is written like <c>{Graph}</c>'s: rows joined with
/// <c>;</c>, each split at its FIRST <c>=</c>. Unlike a Graph's, a value is
/// never read as a number — it is shown exactly as written ("$21.95 a month",
/// "until you cancel").
/// </summary>
public static class FactsMath
{
    /// <summary>A sheet is made for two to five rows. One still shows (a Stat says it better); a sixth is left out.</summary>
    public const int MinRows = 2, MaxRows = 5;

    // ---- Sizes (px of the 1000-px-wide reference card) --------------------------
    // The creator's pick from the 2026-12-05 sheet ("A, ruled"). Type grows as
    // rows drop, so two rows don't leave the card half empty. With five rows
    // the whole group is 593 px: it has to stay under ~607, the most the WIDE
    // slot can hold at the smallest scale its fit may use.
    public const float TitlePx = 56f, TitleFloorPx = 44f;
    public const float SourcePx = 34f, SourceFloorPx = 32f;
    /// <summary>Below this the value doesn't shrink further (a warning instead).</summary>
    public const float ValueFloorPx = 40f, LabelFloorPx = 36f;
    /// <summary>A label is never larger than this share of its value's size.</summary>
    public const float LabelToValue = 0.84f;
    public const float TitleRuleGapPx = 20f, TitleRulePx = 4f;
    public const float SourceGapPx = 30f;
    /// <summary>At least this much between a label and its value.</summary>
    public const float ColumnGapPx = 36f;
    /// <summary>A value too long for its line wraps inside this share of the inner width; the label gets the rest.</summary>
    public const float ValueShare = 0.66f;
    /// <summary>The hairline between two rows: screen px (not scaled with the card), and how much ink is in it.</summary>
    public const float HairlinePx = 2f, HairlineInk = 0.16f;
    /// <summary>A label or a value takes at most this many lines before the type shrinks.</summary>
    public const int MaxLines = 2;

    /// <summary>The value's size for a sheet of <paramref name="rows"/> rows — the largest it gets.</summary>
    public static float ValuePx(int rows) => rows <= 2 ? 84f : rows == 3 ? 68f : rows == 4 ? 56f : 48f;
    /// <summary>The label's size for that sheet.</summary>
    public static float LabelPx(int rows) => rows <= 2 ? 48f : rows == 3 ? 44f : rows == 4 ? 42f : 40f;
    /// <summary>The air above and below a row's text (each).</summary>
    public static float RowAirPx(int rows) => rows <= 2 ? 30f : rows == 3 ? 24f : rows == 4 ? 18f : 14f;

    /// <summary>
    /// One value size for the whole sheet comes down to this (the five-row
    /// size) so that every label and value share a line; only a pair that
    /// still doesn't fit wraps.
    /// </summary>
    public static float OneLineFloorPx => ValuePx(MaxRows);

    /// <summary>The label's size beside a value of <paramref name="valuePx"/> on a sheet of <paramref name="rows"/> rows.</summary>
    public static float LabelFor(int rows, float valuePx)
    {
        float l = LabelPx(rows);
        if (l > LabelToValue * valuePx) l = LabelToValue * valuePx;
        return l < LabelFloorPx ? LabelFloorPx : l;
    }

    public struct Row
    {
        public string Label, Value;
    }

    /// <summary>What <see cref="Parse"/> read.</summary>
    public sealed class Data
    {
        /// <summary>The rows the card shows, in the order written (at most <see cref="MaxRows"/>).</summary>
        public readonly List<Row> Rows = new List<Row>();
        /// <summary>The valid rows as written, before the limit.</summary>
        public int Written;
        /// <summary>One line per thing left out or advised — the parser logs each as a warning.</summary>
        public readonly List<string> Notes = new List<string>();
        /// <summary>False when there is no row to show: the tag is skipped.</summary>
        public bool Ok => Rows.Count > 0;
    }

    /// <summary>
    /// Reads "Label=Value;Label=Value;…": each piece split at its FIRST '='
    /// (a value may hold one), empty pieces between two ';' skipped, as
    /// <c>GraphMath.Parse</c> reads a Graph's points. A piece that isn't a
    /// row is left out and named. Never throws.
    /// </summary>
    public static Data Parse(string rowsField)
    {
        var d = new Data();
        string field = rowsField ?? string.Empty;
        foreach (string raw in field.Split(';'))
        {
            string part = raw.Trim();
            if (part.Length == 0) continue;   // "a=1;;b=2", or a ';' at the end
            int eq = part.IndexOf('=');
            if (eq < 0)
            {
                d.Notes.Add($"\"{part}\" has no \"=\" (each row is Label=Value) — left out");
                continue;
            }
            string label = part.Substring(0, eq).Trim();
            string value = part.Substring(eq + 1).Trim();
            if (label.Length == 0)
            {
                d.Notes.Add($"\"{part}\" has no label before its \"=\" — left out");
                continue;
            }
            if (value.Length == 0)
            {
                d.Notes.Add($"\"{label}\" has no value after its \"=\" — left out");
                continue;
            }
            d.Written++;
            if (d.Rows.Count < MaxRows) d.Rows.Add(new Row { Label = label, Value = value });
        }

        if (d.Written > MaxRows)
            d.Notes.Add($"it has {d.Written} rows — a fact sheet shows {MaxRows}; " +
                        (d.Written - MaxRows == 1 ? "the last one is left out" : $"the last {d.Written - MaxRows} are left out"));
        else if (d.Written == 1)
            d.Notes.Add("it has one row — a {Stat} says one fact better (shown anyway)");
        else if (d.Written == 0)
            d.Notes.Add("it has no Label=Value row — nothing to show");
        return d;
    }
}
