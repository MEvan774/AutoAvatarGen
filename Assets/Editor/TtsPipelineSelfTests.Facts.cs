using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using TMPro;
using UnityEditor;
using UnityEngine;
using MugsTech.Tts;
using MugsTech.Style;

/// <summary>
/// {Facts:…} — the fact sheet (the evidence-editing brief's step 3): how its
/// rows field is read and its row limits (pure), the tag through every
/// registration site (runtime parser, TTS strip + stamp, tag-only unstamp,
/// the baked-stamp pattern), and the real card laid out with TMP at the side
/// and in the wide slot, on a cut and in the paint look.
/// </summary>
public static partial class TtsPipelineSelfTests
{
    [MenuItem("MugsTech/Cards/Run Facts Self-Tests")]
    public static void RunFacts()
    {
        var log = new Log();
        RunFactsGroup(log);
        log.Report();
    }

    static void RunFactsGroup(Log log)
    {
        Facts_RowsField(log);
        Facts_SizesByRowCount(log);
        Facts_TagParsing(log);
        Facts_RowLimits(log);
        Facts_NeverABakedStamp(log);
        Facts_StampUnstampRoundTrip(log);
        Facts_TagOnlyAcceptsIt(log);
        Facts_CardLayout_Engine(log);
        Facts_LongRows_Engine(log);
        Facts_WideFit_Engine(log);
        Facts_ThroughTheController_Engine(log);
        Facts_Cut_Engine(log);
        Facts_PaintLook_Engine(log);
    }

    // The brief's lab card, and its tag.
    const string FactsRows3 = "Price=$21.95 a month;After=the free trial;Renews=until you cancel";
    const string FactsTag = "{Facts:\"Apple One\",\"" + FactsRows3 + "\",\"apple.com\",Start,Right}";
    const string FactsRows2 = "Price=$21.95 a month;Renews=until you cancel";
    const string FactsRows5 = "Target=40%;One store's goal=60%;Counted=per employee;Where=some US stores;Now=no longer counted";

    // -----------------------------------------------------------------------
    // Pure
    // -----------------------------------------------------------------------

    static void Facts_RowsField(Log log)
    {
        FactsMath.Data d = FactsMath.Parse(FactsRows3);
        log.IsTrue(d.Ok && d.Rows.Count == 3 && d.Written == 3 && d.Notes.Count == 0, "facts rows: three rows, nothing to say about them");
        log.IsTrue(d.Rows[0].Label == "Price" && d.Rows[0].Value == "$21.95 a month" && d.Rows[2].Label == "Renews" && d.Rows[2].Value == "until you cancel",
            "facts rows: each is its label and its value as written, in order");

        d = FactsMath.Parse(" Rate = 1 = 2 ;; Maker=Apple ; ");
        log.IsTrue(d.Rows.Count == 2 && d.Rows[0].Label == "Rate" && d.Rows[0].Value == "1 = 2" && d.Rows[1].Value == "Apple" && d.Notes.Count == 0,
            "facts rows: split at the FIRST \"=\", trimmed; an empty piece and a \";\" at the end are skipped (Graph's grammar)");

        d = FactsMath.Parse("Price=$21.95;just words;=nothing;Empty=;Maker=Apple");
        log.IsTrue(d.Rows.Count == 2 && d.Rows[0].Label == "Price" && d.Rows[1].Label == "Maker", "facts rows: a piece that isn't Label=Value is left out, the rest stay");
        log.AreEqual(3, d.Notes.Count, "facts rows: …and each one left out is named once");
        log.IsTrue(d.Notes[0].Contains("just words") && d.Notes[1].Contains("no label") && d.Notes[2].Contains("Empty"), "facts rows: …by what it says");

        d = FactsMath.Parse(null);
        log.IsTrue(!d.Ok && d.Notes.Count == 1, "facts rows: no field — nothing to show, said once");
        d = FactsMath.Parse("no rows here");
        log.IsTrue(!d.Ok && d.Notes.Count == 2, "facts rows: no row in the field — nothing to show");
    }

    static void Facts_SizesByRowCount(Log log)
    {
        for (int n = FactsMath.MinRows; n < FactsMath.MaxRows; n++)
        {
            log.IsTrue(FactsMath.ValuePx(n) > FactsMath.ValuePx(n + 1) && FactsMath.LabelPx(n) > FactsMath.LabelPx(n + 1) &&
                       FactsMath.RowAirPx(n) > FactsMath.RowAirPx(n + 1),
                $"facts sizes: {n} rows are set larger than {n + 1} (type grows as rows drop)");
        }
        log.AreEqual(FactsMath.ValuePx(2), FactsMath.ValuePx(1), "facts sizes: one row is set as two are");
        for (int n = 1; n <= FactsMath.MaxRows; n++)
        {
            log.IsTrue(FactsMath.LabelPx(n) < FactsMath.ValuePx(n), $"facts sizes: {n} rows — the label is smaller than its value");
            log.IsTrue(FactsMath.ValuePx(n) >= FactsMath.OneLineFloorPx && FactsMath.OneLineFloorPx >= FactsMath.ValueFloorPx,
                $"facts sizes: {n} rows — the value starts at or above the five-row size, which is above the floor");
            for (float v = FactsMath.ValueFloorPx; v <= FactsMath.ValuePx(n); v += 2f)
            {
                float l = FactsMath.LabelFor(n, v);
                if (l > FactsMath.LabelPx(n) + 1e-3f || l < FactsMath.LabelFloorPx - 1e-3f || (l > FactsMath.LabelToValue * v + 1e-3f && l > FactsMath.LabelFloorPx + 1e-3f))
                    log.IsTrue(false, $"facts sizes: {n} rows, value {v:F0} px — label {l:F1} px is outside its limits");
            }
        }
        log.Near(FactsMath.LabelPx(5), FactsMath.LabelFor(5, FactsMath.ValuePx(5)), 0.5f, "facts sizes: at five rows the label has its own size beside the value's");
        log.IsTrue(FactsMath.LabelFloorPx >= CardTypography.HardFloorPx && FactsMath.SourceFloorPx >= CardTypography.HardFloorPx,
            "facts sizes: nothing on the sheet goes under the cards' 32 px");
    }

    // -----------------------------------------------------------------------
    // The tag
    // -----------------------------------------------------------------------

    static void Facts_TagParsing(Log log)
    {
        string script =
            FactsTag + " words\n" +
            "more words {Facts:End}\n" +
            "{Facts:\"Apple One\",\"" + FactsRows2 + "\",\"apple.com\",6,Left} later\n" +
            "{Facts:\"Stamped\",\"A=1;B=2\",\"\",T=12.500,D=0,Right}\n" +
            "{Facts:\"Two fields\",\"A=1;B=2\",Start}\n" +
            "{Facts:\"\",\"A=1;B=2\",\"src\",5}\n";
        string clean = null;
        List<ContentCardEvent> events = null;
        List<string> warnings = WarningsFrom(() => { var r = ContentZoneTagParser.ParseContentTags(script, 30f); clean = r.Item1; events = r.Item2; });
        var facts = events.FindAll(e => e.cardType == ContentCardType.Facts && !e.dismissesCard);
        var ends = events.FindAll(e => e.cardType == ContentCardType.Facts && e.dismissesCard);

        log.AreEqual(3, facts.Count, "facts tag: three valid tags become cards (the two malformed ones are skipped)");
        log.AreEqual(1, ends.Count, "facts tag: {Facts:End} closes a held sheet");
        log.IsTrue(!clean.Contains("{Facts"), "facts tag: every one — valid, End, malformed — is stripped from the text");
        log.AreEqual(2, warnings.FindAll(w => w.Contains("isn't valid")).Count, "facts tag: each malformed one is warned about once, quoted");

        ContentCardEvent held = facts.Find(e => e.fields[1] == FactsRows3);
        log.IsTrue(held != null && held.duration == 0f && held.entryDirectionOverride == EntryDirection.FromRight &&
                   held.fields.Length == 3 && held.fields[0] == "Apple One" && held.fields[2] == "apple.com" && held.primaryText == "Apple One",
            "facts tag: the held tag keeps its three fields, its side, and no timer");
        ContentCardEvent timed = facts.Find(e => e.fields[1] == FactsRows2);
        log.IsTrue(timed != null && Mathf.Approximately(timed.duration, 6f) && timed.entryDirectionOverride == EntryDirection.FromLeft,
            "facts tag: a timed tag keeps its duration and ,Left");
        ContentCardEvent stamped = facts.Find(e => e.fields[0] == "Stamped");
        log.IsTrue(stamped != null && Mathf.Approximately(stamped.triggerTime, 12.5f) && stamped.duration == 0f && stamped.fields[2] == "",
            "facts tag: a stamped tag (T=…, D=0) fires at its T=; the source may be empty");
        log.IsTrue(!ContentZoneController.IsFeatureCard(ContentCardType.Facts), "facts tag: it is a SIDE card (hidden at Center, wide while he is off)");

        log.IsTrue(TtsScriptProcessor.IsRecognisedMarker(FactsTag), "facts tag: the TTS processor recognises it");
        log.IsTrue(TtsScriptProcessor.IsRecognisedMarker("{Facts:End}"), "facts tag: …and its End");
        log.IsTrue(TtsScriptProcessor.IsRecognisedMarker("{Facts:\"Apple One\",\"" + FactsRows2 + "\",\"apple.com\",6,Left,Cut}"), "facts tag: …and with ,Cut as its last word");
        log.IsTrue(!TtsScriptProcessor.IsRecognisedMarker("{Facts:\"Two fields\",\"A=1;B=2\",Start}"),
            "facts tag: …but not a malformed one (the tag-only check warns about it)");
        log.IsTrue(!HybridAvatarSystem.EmotionTagRegex.IsMatch(FactsTag) && !HybridAvatarSystem.EmotionTagRegex.IsMatch("{Facts:End}"),
            "facts tag: the emotion parser can't mistake it for an emotion");

        // A two-line card is still stripped whole, never read aloud.
        string twoLines = "Before {Facts:\"Apple One\",\"Price=$21.95 a month;\nRenews=until you cancel\",\"apple.com\",6} after.";
        var (markers, spoken) = TtsScriptProcessor.ExtractMarkers(twoLines);
        log.IsTrue(markers.Count == 1 && spoken == "Before after.", $"facts tag: a tag whose rows run over two lines is one marker, nothing of it spoken (\"{spoken}\")");
    }

    static void Facts_RowLimits(Log log)
    {
        List<ContentCardEvent> Parse(string rows, out List<string> warnings)
        {
            List<ContentCardEvent> events = null;
            warnings = WarningsFrom(() => events = ContentZoneTagParser.ParseContentTags("{Facts:\"T\",\"" + rows + "\",\"s\",5}", 30f).Item2);
            return events.FindAll(e => e.cardType == ContentCardType.Facts);
        }

        var six = Parse("A=1;B=2;C=3;D=4;E=5;F=6", out List<string> w6);
        log.IsTrue(six.Count == 1 && FactsMath.Parse(six[0].fields[1]).Rows.Count == FactsMath.MaxRows, "facts limits: a sixth row is dropped, five show");
        log.IsTrue(w6.Count == 1 && w6[0].Contains("6 rows") && w6[0].Contains("the last one is left out") && w6[0].Contains("{Facts:"),
            $"facts limits: …with one warning that quotes the tag ({(w6.Count > 0 ? w6[0] : "none")})");

        var eight = Parse("A=1;B=2;C=3;D=4;E=5;F=6;G=7;H=8", out List<string> w8);
        log.IsTrue(eight.Count == 1 && w8.Count == 1 && w8[0].Contains("the last 3 are left out"), "facts limits: …and so is everything after it");

        var one = Parse("Price=$21.95 a month", out List<string> w1);
        log.IsTrue(one.Count == 1 && w1.Count == 1 && w1[0].Contains("{Stat}"), "facts limits: one row shows, with a warning that a Stat says it better");

        var none = Parse("no rows at all", out List<string> w0);
        log.IsTrue(none.Count == 0 && w0.Exists(w => w.Contains("Skipped")), "facts limits: no row at all — no card, and the log says it was skipped");

        var two = Parse("A=1;B=2", out List<string> w2);
        var five = Parse("A=1;B=2;C=3;D=4;E=5", out List<string> w5);
        log.IsTrue(two.Count == 1 && five.Count == 1 && w2.Count == 0 && w5.Count == 0, "facts limits: two rows and five rows show without a word");
    }

    // A value like Price=$21.95 — or a label that ends in "T" — is not a baked stamp.
    static void Facts_NeverABakedStamp(Log log)
    {
        var stampRx = new Regex(TagBeats.StampPattern);
        string tag = "{Facts:\"Apple One\",\"Price=$21.95 a month;T=5;COST=3;UNIT=0.5\",\"T=9\",Start,Right}";
        log.AreEqual(0, stampRx.Matches(tag).Count, "facts stamp: an unstamped sheet holds no stamp, whatever its rows say");

        var (markers, _) = TtsScriptProcessor.ExtractMarkers("Words " + tag + " more.");
        log.AreEqual(1, markers.Count, "facts stamp: it is one marker");
        if (markers.Count != 1) return;
        string timed = TtsScriptProcessor.RebuildTimedScript("Words " + tag + " more.",
            new List<TtsScriptProcessor.TimedMarker> { new TtsScriptProcessor.TimedMarker { Marker = markers[0], TriggerTime = 12.5f } });
        MatchCollection stamps = stampRx.Matches(timed);
        log.IsTrue(stamps.Count == 1 && stamps[0].Groups[1].Value == "12.500",
            $"facts stamp: stamped, it holds exactly one — its own T=12.500, after the last field ({timed})");
        log.IsTrue(timed.Contains("\"T=9\",T=12.500,D=0,Right}"), "facts stamp: …with the rows and the source untouched");

        var (_, events) = ContentZoneTagParser.ParseContentTags(timed, 30f);
        ContentCardEvent e = events.Find(x => x.cardType == ContentCardType.Facts);
        log.IsTrue(e != null && Mathf.Approximately(e.triggerTime, 12.5f) && FactsMath.Parse(e.fields[1]).Rows.Count == 4,
            "facts stamp: the runtime parser reads that time and all four rows");
        log.AreEqual("Words " + tag + " more.", TagOnlyRetimer.Unstamp(timed, null), "facts stamp: Unstamp gives the tag back as written (Start, not D=0)");
    }

    static void Facts_StampUnstampRoundTrip(Log log)
    {
        string script =
            "## FACTS\n" +
            "The plan has a price. " + FactsTag + " And it renews.\n" +
            "That is the plan. {Facts:End} Next.\n" +
            "{Facts:\"Apple One\",\"" + FactsRows2 + "\",\"apple.com\",6,Left} And timed.\n";
        foreach (var section in TagGeneration(script, keepCues: false))
        {
            log.IsTrue(section.TimedScript.Contains("T=") && section.TimedScript.Contains(",D=0,Right}") && section.TimedScript.Contains(",D=6,Left}"),
                "facts round trip: stamping gives the held sheet a T= and D=0, the timed one its D=6, sides kept");
            var times = new List<float>();
            string raw = TagOnlyRetimer.Unstamp(section.TimedScript, times);
            string original = null;
            foreach (var seg in TtsScriptProcessor.SplitIntoSegments(script))
                if (seg.Name == section.Name) original = seg.Raw;
            log.AreEqual(original, raw, "facts round trip: Unstamp(Stamp(x)) gives back the tags as written");

            var (_, events) = ContentZoneTagParser.ParseContentTags(section.TimedScript, 30f);
            log.AreEqual(2, events.FindAll(e => e.cardType == ContentCardType.Facts && !e.dismissesCard).Count,
                "facts round trip: the stamped tags parse at playback");
            log.AreEqual(1, events.FindAll(e => e.cardType == ContentCardType.Facts && e.dismissesCard).Count,
                "facts round trip: …and so does the stamped End");
        }
    }

    // The lab's own edit: a held Stat and its End become a held fact sheet and its End.
    static void Facts_TagOnlyAcceptsIt(Log log)
    {
        const string original =
            "## CHECK YOURS\n" +
            "{Position:Off}\n" +
            "{Stat:\"$21.95\",\"Apple One, per month\",\"after the free trial · apple.com\",Start,Right}\n" +
            "Open your subscriptions. Look for the one you never chose.\n" +
            "{Stat:End}\n" +
            "And cancel it.\n";
        var gen = TagGeneration(original, keepCues: false);
        string edited = original
            .Replace("{Stat:\"$21.95\",\"Apple One, per month\",\"after the free trial · apple.com\",Start,Right}", FactsTag)
            .Replace("{Stat:End}", "{Facts:End}");
        var r = TagOnlyRetimer.Retime(edited, gen);
        log.IsTrue(r.Success, $"facts tag-only: a script whose Stat became a fact sheet is accepted ({r.Error})");
        if (!r.Success) return;
        log.AreEqual(0, r.Warnings.FindAll(w => w.Contains("isn't a tag") || w.Contains("unrecognised") || w.Contains("not recognised")).Count,
            "facts tag-only: neither tag is reported as unrecognised");
        string timed = r.Sections[0].TimedScript;
        log.IsTrue(timed.Contains("{Facts:\"Apple One\",\"" + FactsRows3 + "\",\"apple.com\",T=") && timed.Contains(",D=0,Right}") && timed.Contains("{Facts:End,T="),
            "facts tag-only: the rebuilt _timed.txt carries the sheet and its End, stamped");
        log.AreEqual(TtsScriptProcessor.SplitIntoSegments(edited)[0].Raw, TagOnlyRetimer.Unstamp(timed, null),
            "facts tag-only: and un-stamps back to the edited script");
    }

    // -----------------------------------------------------------------------
    // The real card
    // -----------------------------------------------------------------------

    static ContentCardEvent FactsEvent(string title, string rows, string source, float t = 1f, EntryDirection? side = null) => new ContentCardEvent
    {
        cardType = ContentCardType.Facts, fields = new[] { title, rows, source }, primaryText = title, secondaryText = rows, tertiaryText = source,
        triggerTime = t, entryDirectionOverride = side,
    };

    static int FactsLines(TMP_Text t)
    {
        t.ForceMeshUpdate(true, true);
        return t.textInfo.lineCount;
    }

    static FactsCard BuildFacts(string title, string rows, string source, out GameObject root, bool wide = false)
    {
        var card = BuildCard<FactsCard>(out root);
        if (wide)
        {
            ((RectTransform)card.transform.parent).sizeDelta = new Vector2(1440f, 842.4f);
            card.SetStageLayout(true, 1080f);
        }
        card.Initialize(FactsEvent(title, rows, source), null);
        return card;
    }

    // Everything a laid-out sheet must be, whatever its rows.
    static void CheckFactsSheet(Log log, FactsCard card, string what)
    {
        var rt = (RectTransform)card.transform;
        Rect inner = InnerRect(card);
        int n = card.RowCount;
        CheckCard(log, card, card.Layout, what);
        log.IsTrue(card.Layout.GroupHeight <= card.Layout.InnerHeight + 1f,
            $"{what}: the group fits the card's height ({card.Layout.GroupHeight:F0} of {card.Layout.InnerHeight:F0} px)");

        Rect titleInk = CardTypography.InkInCard(card.TitleText, rt);
        Rect rule = RectInCard(card.TitleRule.rectTransform, rt);
        log.IsTrue(rule.yMin >= titleInk.yMax && Mathf.Abs(rule.xMin - inner.xMin) < 1f && Mathf.Abs(rule.xMax - inner.xMax) < 1f,
            $"{what}: the accent rule runs the inner width under the title ({Fmt(rule)})");

        float lastBottom = rule.yMax;
        float valueSize = card.ValueText(0).fontSize, labelSize = card.LabelText(0).fontSize;
        for (int i = 0; i < FactsMath.MaxRows; i++)
        {
            bool on = i < n;
            log.IsTrue(card.LabelText(i).gameObject.activeSelf == on && card.ValueText(i).gameObject.activeSelf == on,
                $"{what}: row {i + 1} is {(on ? "shown" : "not there")}");
            if (i < FactsMath.MaxRows - 1)
                log.IsTrue(card.Hairline(i).gameObject.activeSelf == (i < n - 1), $"{what}: hairline {i + 1} is {(i < n - 1 ? "between two rows" : "not there")}");
            if (!on) continue;

            Rect label = CardTypography.InkInCard(card.LabelText(i), rt), value = CardTypography.InkInCard(card.ValueText(i), rt);
            log.IsTrue(Mathf.Abs(label.xMin - inner.xMin) < 0.12f * labelSize, $"{what}: row {i + 1} — the label starts at the left ({label.xMin:F0} of {inner.xMin:F0})");
            log.IsTrue(Mathf.Abs(value.xMax - inner.xMax) < 0.12f * valueSize, $"{what}: row {i + 1} — the value ends at the right ({value.xMax:F0} of {inner.xMax:F0})");
            log.IsTrue(label.xMax < value.xMin, $"{what}: row {i + 1} — the label and its value don't touch ({label.xMax:F0} | {value.xMin:F0})");
            log.IsTrue(Mathf.Approximately(card.ValueText(i).fontSize, valueSize) && Mathf.Approximately(card.LabelText(i).fontSize, labelSize),
                $"{what}: row {i + 1} — one value size and one label size for the sheet");
            float top = Mathf.Min(label.yMin, value.yMin), bottom = Mathf.Max(label.yMax, value.yMax);
            log.IsTrue(top >= lastBottom - 0.5f, $"{what}: row {i + 1} sits under what is above it ({top:F0} ≥ {lastBottom:F0})");
            if (FactsLines(card.LabelText(i)) == 1)
                log.Near(CardTypography.BaselineInCard(card.ValueText(i), rt), CardTypography.BaselineInCard(card.LabelText(i), rt), 1f,
                    $"{what}: row {i + 1} — a one-line label stands on its value's first baseline");
            lastBottom = bottom;
            if (i < n - 1)
            {
                Rect hair = RectInCard(card.Hairline(i).rectTransform, rt);
                log.IsTrue(hair.yMin >= bottom - 0.5f && Mathf.Abs(hair.height - FactsMath.HairlinePx) < 0.01f &&
                           Mathf.Abs(hair.xMin - inner.xMin) < 1f && Mathf.Abs(hair.xMax - inner.xMax) < 1f,
                    $"{what}: the {FactsMath.HairlinePx:F0} px hairline under row {i + 1} runs the inner width, clear of its text ({Fmt(hair)})");
                lastBottom = hair.yMax;
            }
        }
        if (card.SourceText.text.Length > 0)
        {
            Rect src = CardTypography.InkInCard(card.SourceText, rt);
            log.IsTrue(src.yMin >= lastBottom && Mathf.Abs(src.xMin - inner.xMin) < 0.12f * card.SourceText.fontSize,
                $"{what}: the source is under the last row, at the left ({Fmt(src)})");
        }
    }

    static void Facts_CardLayout_Engine(Log log)
    {
        TMP_FontAsset savedFont = VisualsRuntimeApplier.CardFontOverride;
        VisualsRuntimeApplier.CardFontOverride = null;
        try
        {
            var cases = new[]
            {
                (title: "A", rows: "a=1;b=2", source: "", n: 2, what: "shortest, no source"),
                (title: "Apple One", rows: FactsRows2, source: "apple.com", n: 2, what: "the brief's two rows"),
                (title: "Apple One", rows: FactsRows3, source: "apple.com", n: 3, what: "the lab's three rows"),
                (title: "The plan", rows: "Price=$21.95;Trial=30 days;Renews=monthly;Maker=Apple", source: "apple.com", n: 4, what: "four rows"),
                (title: "The sign-up target", rows: FactsRows5, source: "MacRumors · Louis Rossmann", n: 5, what: "five rows"),
                (title: "Apple One", rows: "Price=$21.95 a month", source: "apple.com", n: 1, what: "one row"),
            };
            var valueSizes = new Dictionary<int, float>();
            foreach (var c in cases)
            {
                FactsCard card = BuildFacts(c.title, c.rows, c.source, out GameObject root);
                try
                {
                    string what = $"Facts ({c.what})";
                    log.AreEqual(c.n, card.RowCount, $"{what}: {c.n} row(s)");
                    CheckFactsSheet(log, card, what);
                    log.AreEqual(0, card.Layout.Warnings.Count, $"{what}: nothing to warn about");
                    // (The brief's two rows fill their line to within 10 px at 84 px: a step under it is still right.)
                    float slack = c.rows == FactsRows2 ? 4.01f : 0.01f;
                    log.Near(FactsMath.ValuePx(c.n), card.ValueSizePx, slack, $"{what}: short rows keep the value at its row-count size ({card.ValueSizePx:F0} px)");
                    log.Near(FactsMath.LabelPx(c.n), card.LabelSizePx, 0.01f, $"{what}: …and the label at its");
                    for (int i = 0; i < card.RowCount; i++)
                        log.IsTrue(FactsLines(card.ValueText(i)) == 1 && FactsLines(card.LabelText(i)) == 1, $"{what}: row {i + 1} is one line");
                    if (!valueSizes.ContainsKey(c.n)) valueSizes[c.n] = card.ValueText(0).fontSize;
                    log.IsTrue(card.SourceText.text.Length > 0 || card.Layout.Elements.Find(e => e.Name == "source") == null, $"{what}: no source, no source line");
                }
                finally { UnityEngine.Object.DestroyImmediate(root); }
            }
            log.IsTrue(valueSizes[2] > valueSizes[3] && valueSizes[3] > valueSizes[4] && valueSizes[4] > valueSizes[5],
                $"Facts: the value is set larger the fewer rows there are ({valueSizes[2]:F0} / {valueSizes[3]:F0} / {valueSizes[4]:F0} / {valueSizes[5]:F0} px)");
        }
        finally { VisualsRuntimeApplier.CardFontOverride = savedFont; }
    }

    static void Facts_LongRows_Engine(Log log)
    {
        TMP_FontAsset savedFont = VisualsRuntimeApplier.CardFontOverride;
        VisualsRuntimeApplier.CardFontOverride = null;
        try
        {
            // A pair that doesn't share a line at the two-row size: the sheet's one size comes down first.
            FactsCard card = BuildFacts("Apple One", "Price=$21.95 a month;Renews=until you cancel it", "apple.com", out GameObject r1);
            try
            {
                log.IsTrue(card.ValueSizePx < FactsMath.ValuePx(2) - 1f && card.ValueSizePx >= FactsMath.OneLineFloorPx - 0.01f,
                    $"Facts (a long value): the one value size comes down toward the five-row size ({card.ValueSizePx:F0} px)");
                log.IsTrue(FactsLines(card.ValueText(1)) == 1 && FactsLines(card.LabelText(1)) == 1,
                    "Facts (a long value): …and at that size the pair shares its line again");
                CheckFactsSheet(log, card, "Facts (a long value)");
                log.AreEqual(0, card.Layout.Warnings.Count, "Facts (a long value): nothing to warn about");
            }
            finally { UnityEngine.Object.DestroyImmediate(r1); }

            // Too long for a line even then: the value wraps to two lines, the label keeps the rest.
            card = BuildFacts("Apple One", "Price=$21.95 a month;Renews=every month until you cancel it", "apple.com", out GameObject r2);
            try
            {
                log.Near(FactsMath.OneLineFloorPx, card.ValueSizePx, 0.01f, "Facts (a wrapping value): the size stops at the five-row size, it wraps before it shrinks further");
                log.AreEqual(2, FactsLines(card.ValueText(1)), "Facts (a wrapping value): the value takes two lines");
                log.AreEqual(1, FactsLines(card.ValueText(0)), "Facts (a wrapping value): the short one beside it stays one");
                Rect value = CardTypography.InkInCard(card.ValueText(1), (RectTransform)card.transform);
                log.IsTrue(value.width <= InnerRect(card).width * FactsMath.ValueShare + 2f,
                    $"Facts (a wrapping value): …inside its share of the width ({value.width:F0} px)");
                CheckFactsSheet(log, card, "Facts (a wrapping value)");
                log.AreEqual(0, card.Layout.Warnings.Count, "Facts (a wrapping value): nothing to warn about");
            }
            finally { UnityEngine.Object.DestroyImmediate(r2); }

            // A long label beside a short value wraps on its side.
            card = BuildFacts("Shareholders", "The largest single shareholder of the whole company=Vanguard;Second=BlackRock", "SEC filings", out GameObject r3);
            try
            {
                log.AreEqual(2, FactsLines(card.LabelText(0)), "Facts (a long label): the label takes two lines");
                log.AreEqual(1, FactsLines(card.ValueText(0)), "Facts (a long label): its value stays one");
                CheckFactsSheet(log, card, "Facts (a long label)");
            }
            finally { UnityEngine.Object.DestroyImmediate(r3); }

            // More than two lines: the type shrinks (never under its floor).
            card = BuildFacts("Apple One",
                "Price=$21.95 a month;Renews=every single month, all by itself, until you cancel it",
                "apple.com", out GameObject r4);
            try
            {
                log.IsTrue(card.ValueSizePx < FactsMath.OneLineFloorPx - 1f && card.ValueSizePx >= FactsMath.ValueFloorPx - 0.01f,
                    $"Facts (three lines' worth): the type shrinks under the five-row size, not under its floor ({card.ValueSizePx:F0} px)");
                log.IsTrue(card.LabelSizePx >= FactsMath.LabelFloorPx - 0.01f, $"Facts (three lines' worth): …nor the label under its ({card.LabelSizePx:F0} px)");
                log.IsTrue(FactsLines(card.ValueText(1)) <= FactsMath.MaxLines, $"Facts (three lines' worth): …and at that size it is two lines ({FactsLines(card.ValueText(1))})");
                log.AreEqual(0, card.Layout.Warnings.Count, "Facts (three lines' worth): nothing to warn about");
                CheckFactsSheet(log, card, "Facts (three lines' worth)");
            }
            finally { UnityEngine.Object.DestroyImmediate(r4); }

            // Far too much text: it says so instead of going under the floor.
            string essay = "one two three four five six seven eight nine ten eleven twelve thirteen fourteen fifteen sixteen seventeen eighteen nineteen twenty " +
                           "twenty-one twenty-two twenty-three twenty-four twenty-five twenty-six twenty-seven twenty-eight twenty-nine thirty";
            card = BuildFacts("Apple One", "Price=" + essay + ";Renews=" + essay + ";After=" + essay, "apple.com", out GameObject r5);
            try
            {
                log.Near(FactsMath.ValueFloorPx, card.ValueSizePx, 0.01f, "Facts (far too much): the value stops at its floor");
                log.IsTrue(card.Layout.Warnings.Exists(w => w.Contains("more than 2 lines")) && card.Layout.Warnings.Exists(w => w.Contains("overflows")),
                    "Facts (far too much): …and the card's report says the rows are too long");
            }
            finally { UnityEngine.Object.DestroyImmediate(r5); }

            // A long title: two lines, then smaller.
            card = BuildFacts("Apple One, the six-service bundle that renews every month", FactsRows3, "apple.com", out GameObject r6);
            try
            {
                log.AreEqual(2, FactsLines(card.TitleText), "Facts (a long title): the title takes two lines");
                float titleRef = card.Layout.Elements.Find(e => e.Name == "title").Size;
                log.IsTrue(titleRef < FactsMath.TitlePx - 1f && titleRef >= FactsMath.TitleFloorPx - 0.01f,
                    $"Facts (a long title): …at a smaller size than a short one, not under its floor ({titleRef:F0} px)");
                CheckFactsSheet(log, card, "Facts (a long title)");
            }
            finally { UnityEngine.Object.DestroyImmediate(r6); }

            card = BuildFacts("Apple One, the bundle of six separate services that all renew by themselves every single month until someone cancels them",
                FactsRows2, "apple.com", out GameObject r7);
            try
            {
                log.IsTrue(card.Layout.Warnings.Exists(w => w.Contains("title")), "Facts (a far too long title): the card's report says so");
            }
            finally { UnityEngine.Object.DestroyImmediate(r7); }
        }
        finally { VisualsRuntimeApplier.CardFontOverride = savedFont; }
    }

    static void Facts_WideFit_Engine(Log log)
    {
        TMP_FontAsset savedFont = VisualsRuntimeApplier.CardFontOverride;
        VisualsRuntimeApplier.CardFontOverride = null;
        const float floor = 842.4f / 800f / 1.44f;   // the scale at which the side card itself fits
        try
        {
            var cases = new[]
            {
                (title: "Apple One", rows: FactsRows2, source: "apple.com", n: 2, what: "two rows"),
                (title: "Apple One", rows: FactsRows3, source: "apple.com", n: 3, what: "the lab's three rows"),
                (title: "The plan", rows: "Price=$21.95;Trial=30 days;Renews=monthly;Maker=Apple", source: "apple.com", n: 4, what: "four rows"),
                (title: "The sign-up target", rows: FactsRows5, source: "MacRumors · Louis Rossmann", n: 5, what: "five rows"),
            };
            foreach (var c in cases)
            {
                FactsCard card = BuildFacts(c.title, c.rows, c.source, out GameObject root, wide: true);
                try
                {
                    string what = $"wide Facts ({c.what})";
                    log.IsTrue(card.IsWideLayout, $"{what}: laid out wide");
                    log.IsTrue(card.WideFit >= floor - 1e-3f && card.WideFit <= 1f, $"{what}: at a scale between the side card's own and the full width's ({card.WideFit:F3})");
                    CheckFactsSheet(log, card, what);
                    log.AreEqual(0, card.Layout.Warnings.Count, $"{what}: nothing to warn about");
                    // The slot's height is answered by the scale, not by squeezing the type against the rest of the card.
                    log.Near(FactsMath.ValuePx(c.n), card.ValueSizePx, 0.01f, $"{what}: the value keeps its row-count size in reference px ({card.ValueSizePx:F0}) — the wide card is no narrower per px of type");
                    float onScreen = card.ValueText(0).fontSize;
                    log.IsTrue(onScreen >= FactsMath.ValuePx(c.n) - 0.5f, $"{what}: on screen the value is at least as large as at the side ({onScreen:F0} px)");
                }
                finally { UnityEngine.Object.DestroyImmediate(root); }
            }

            // Long rows in the wide slot at its smallest scale: the type may shrink there too.
            FactsCard tall = BuildFacts("The sign-up target",
                "Target=40% of the people who walk in, counted per employee;One store's goal=60%, said one employee;Counted=per employee, per shift;" +
                "Where=some US stores, not all of them;Now=no longer counted, since the holidays",
                "MacRumors · Louis Rossmann", out GameObject tallRoot, wide: true);
            try
            {
                log.IsTrue(tall.Layout.GroupHeight <= tall.Layout.InnerHeight + 1f || tall.Layout.Warnings.Exists(w => w.Contains("overflows")),
                    $"wide Facts (long rows): the group fits ({tall.Layout.GroupHeight:F0} of {tall.Layout.InnerHeight:F0} px) or the report says it doesn't");
                CheckCard(log, tall, tall.Layout, "wide Facts (long rows)");
            }
            finally { UnityEngine.Object.DestroyImmediate(tallRoot); }
        }
        finally { VisualsRuntimeApplier.CardFontOverride = savedFont; }
    }

    // Through the controller: opposite Mugs at the side, wide and centred while he is off, and the same card when he leaves.
    static void Facts_ThroughTheController_Engine(Log log)
    {
        TMP_FontAsset savedFont = VisualsRuntimeApplier.CardFontOverride;
        VisualsRuntimeApplier.CardFontOverride = null;
        ContentZoneController cz = BuildStageZone(out GameObject root, out RectTransform sideZone);
        try
        {
            ContentCardEvent evt = FactsEvent("Apple One", FactsRows3, "apple.com", 1f, EntryDirection.FromRight);
            cz.SetTimeline(new List<ContentCardEvent> { evt }, null);
            cz.ShowCard(evt);
            var card = cz.ActiveCard as FactsCard;
            log.IsTrue(card != null, "facts zone: the controller makes a fact sheet of the tag");
            if (card == null) return;
            var rt = (RectTransform)card.transform;
            log.AreEqual("ContentZone_Cards_Right", rt.parent.name, "facts zone: on its own side (,Right)");
            log.Near(1000f, rt.rect.width, 1f, "facts zone: 1000 px wide in the side slot");
            log.IsTrue(!card.IsWideLayout && !cz.ActiveCardIsFeature, "facts zone: a side card, laid out for the side");
            InvokeLateUpdate(card);
            float sideValue = card.ValueText(0).fontSize;
            CheckFactsSheet(log, card, "facts zone, side");

            // He leaves: the same card, now centred and wide.
            cz.SetStageWide(true, instant: true);
            InvokeLateUpdate(card);
            log.IsTrue(cz.ActiveCard == card, "facts zone: it is the SAME card after he leaves (not closed and reopened)");
            log.AreEqual("ContentZone_Cards_Wide", rt.parent.name, "facts zone: it moved to the wide slot");
            log.Near(1440f, rt.rect.width, 2f, "facts zone: and grew to it");
            log.IsTrue(card.IsWideLayout && card.ValueText(0).fontSize > sideValue + 2f,
                $"facts zone: laid out wide, the type grown with it ({sideValue:F0} → {card.ValueText(0).fontSize:F0} px)");
            CheckFactsSheet(log, card, "facts zone, wide");

            // He comes back: it returns to the side it was written on.
            cz.SetStageWide(false, instant: true);
            InvokeLateUpdate(card);
            log.IsTrue(cz.ActiveCard == card && rt.parent.name == "ContentZone_Cards_Right" && !card.IsWideLayout,
                "facts zone: back at its side when he returns");
            log.Near(sideValue, card.ValueText(0).fontSize, 0.01f, "facts zone: …at the size it had there");
            CheckFactsSheet(log, card, "facts zone, side again");
        }
        finally
        {
            VisualsRuntimeApplier.CardFontOverride = savedFont;
            UnityEngine.Object.DestroyImmediate(root);
        }
    }

    static void Facts_Cut_Engine(Log log)
    {
        // Parsed: ,Cut is taken off as the last word and remembered; the card is the same card.
        var (clean, events) = ContentZoneTagParser.ParseContentTags(
            "A {Facts:\"Apple One\",\"" + FactsRows2 + "\",\"apple.com\",6,Left,Cut} b {Facts:\"Apple One\",\"" + FactsRows2 + "\",\"apple.com\",6,Left} c", 30f);
        var facts = events.FindAll(e => e.cardType == ContentCardType.Facts);
        log.IsTrue(facts.Count == 2 && facts[0].cut && !facts[1].cut && !clean.Contains("{"), "facts cut: ,Cut as the last word marks that sheet and no other");
        log.IsTrue(facts.Count == 2 && facts[0].fields[1] == facts[1].fields[1] && Mathf.Approximately(facts[0].duration, facts[1].duration) &&
                   facts[0].entryDirectionOverride == facts[1].entryDirectionOverride,
            "facts cut: …and changes nothing else about it");

        using (VideoStyle.Scoped(VideoStyle.Classic))
        {
            var cut = BuildCard<FactsCard>(out GameObject cutRoot);
            try
            {
                cut.SetCut(true);
                cut.Initialize(FactsEvent("Apple One", FactsRows3, "apple.com"), null);
                cut.Show();
                log.IsTrue(cut.IsCut && cut.GetComponent<CanvasGroup>().alpha == 1f, "facts cut: a sheet written ,Cut is whole on the frame it shows");
                for (int i = 0; i < cut.RowCount; i++)
                    log.IsTrue(cut.LabelText(i).gameObject.activeInHierarchy && cut.ValueText(i).gameObject.activeInHierarchy &&
                               Mathf.Approximately(cut.LabelText(i).alpha, 1f) &&
                               Mathf.Approximately(cut.ValueText(i).alpha, ContentCardUIBuilder.TextPrimary.a),
                        $"facts cut: …row {i + 1} with it, at full strength");
                bool done = false;
                cut.OnHideComplete = () => done = true;
                cut.Hide(fast: false);
                log.IsTrue(done && cut.GetComponent<CanvasGroup>().alpha == 0f, "facts cut: …and gone on the frame it ends (its Hide is over before it returns)");
            }
            finally { UnityEngine.Object.DestroyImmediate(cutRoot); }

            var eased = BuildCard<FactsCard>(out GameObject easedRoot);
            try
            {
                eased.SetCut(false);
                eased.Initialize(FactsEvent("Apple One", FactsRows3, "apple.com"), null);
                eased.Show();
                for (int i = 0; i < eased.RowCount; i++)
                    log.IsTrue(Mathf.Approximately(eased.LabelText(i).alpha, 1f) &&
                               Mathf.Approximately(eased.ValueText(i).alpha, ContentCardUIBuilder.TextPrimary.a),
                        $"facts cut: without ,Cut row {i + 1} is still simply there — the card's own entrance is the only motion");
                bool done = false;
                eased.OnHideComplete = () => done = true;
                eased.Hide(fast: false);
                log.IsTrue(!eased.IsCut && !done, "facts cut: the same sheet without ,Cut fades out in Classic (its Hide is not over on the frame it starts)");
            }
            finally { UnityEngine.Object.DestroyImmediate(easedRoot); }
        }

        // Hand-drawn: every card cuts, this one too.
        using (VideoStyle.Scoped(VideoStyle.HandDrawn))
        {
            var card = BuildCard<FactsCard>(out GameObject root);
            try
            {
                card.Initialize(FactsEvent("Apple One", FactsRows3, "apple.com"), null);
                card.Show();
                bool done = false;
                card.OnHideComplete = () => done = true;
                log.IsTrue(card.GetComponent<CanvasGroup>().alpha == 1f, "facts cut: in Hand-drawn the sheet is whole on its frame without the keyword");
                card.Hide(fast: false);
                log.IsTrue(done, "facts cut: …and gone on the frame it ends");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }
    }

    // The paint look comes through CardLook: an ink hairline, the style's one accent, no second look in the card.
    static void Facts_PaintLook_Engine(Log log)
    {
        TMP_FontAsset savedFont = VisualsRuntimeApplier.CardFontOverride;
        VisualsRuntimeApplier.CardFontOverride = null;
        try
        {
            Color classicRule, classicHair;
            using (VideoStyle.Scoped(VideoStyle.Classic))
            {
                FactsCard card = BuildFacts("Apple One", FactsRows3, "apple.com", out GameObject root);
                try
                {
                    classicRule = card.TitleRule.color;
                    classicHair = card.Hairline(0).color;
                    log.IsTrue(classicRule == ContentCardUIBuilder.AccentColor, "facts look: Classic — the title's rule is the cards' accent");
                    log.IsTrue(Mathf.Approximately(classicHair.a, 1f), "facts look: Classic — the hairline is opaque (paper with a little ink in it)");
                    Color paper = card.transform.Find("Background").GetComponent<UnityEngine.UI.Image>().color;
                    Color wantLabel = FactsCard.OnPaper(paper, ContentCardUIBuilder.TextSecondary);
                    Color label = card.LabelText(0).color;
                    log.IsTrue(Mathf.Approximately(label.a, 1f) && Mathf.Abs(label.r - wantLabel.r) < 1e-3f && Mathf.Abs(label.b - wantLabel.b) < 1e-3f,
                        "facts look: Classic — a label is the quiet text colour mixed into the paper, opaque (the same in a linear take as on the sheet)");
                    Color wantHair = FactsCard.OnPaper(paper, new Color(ContentCardUIBuilder.TextPrimary.r, ContentCardUIBuilder.TextPrimary.g, ContentCardUIBuilder.TextPrimary.b, FactsMath.HairlineInk));
                    log.IsTrue(Mathf.Abs(classicHair.r - wantHair.r) < 1e-3f && Mathf.Abs(classicHair.b - wantHair.b) < 1e-3f,
                        "facts look: Classic — the hairline is 16 % ink in the paper");
                    log.IsTrue(card.ValueText(0).color == ContentCardUIBuilder.TextPrimary && card.TitleText.color == ContentCardUIBuilder.TextPrimary,
                        "facts look: Classic — the title and the values are the cards' own text colour");
                    log.IsTrue(card.transform.Find("Background/Outline") == null, "facts look: Classic — no outline");
                }
                finally { UnityEngine.Object.DestroyImmediate(root); }
            }
            using (VideoStyle.Scoped(VideoStyle.HandDrawn))
            {
                VideoStyleProfile style = VideoStyle.Active;
                FactsCard card = BuildFacts("Apple One", FactsRows3, "apple.com", out GameObject root);
                try
                {
                    log.IsTrue(card.TitleRule.color == style.Accent, "facts look: paint — the title's rule is the style's accent");
                    log.IsTrue(card.Hairline(0).color == style.Ink, "facts look: paint — the hairline is ink");
                    Color paintPaper = card.transform.Find("Background").GetComponent<UnityEngine.UI.Image>().color;
                    Color paintLabel = FactsCard.OnPaper(paintPaper, ContentCardUIBuilder.TextSecondary);
                    log.IsTrue(Mathf.Approximately(card.LabelText(0).color.a, 1f) && Mathf.Abs(card.LabelText(0).color.r - paintLabel.r) < 1e-3f,
                        "facts look: paint — a label is the quiet text colour mixed into the style's paper, opaque");
                    log.IsTrue(paintPaper.r == style.Paper.r && paintPaper.g == style.Paper.g && paintPaper.b == style.Paper.b,
                        "facts look: paint — on the style's paper");
                    log.IsTrue(card.transform.Find("Background/Outline") != null, "facts look: paint — the card has the style's outline");
                    CheckFactsSheet(log, card, "Facts (paint look)");
                    log.Near(FactsMath.ValuePx(3), card.ValueSizePx, 0.01f, "facts look: paint — the same sizes as Classic");
                }
                finally { UnityEngine.Object.DestroyImmediate(root); }
            }
        }
        finally { VisualsRuntimeApplier.CardFontOverride = savedFont; }
    }
}
