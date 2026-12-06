using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using MugsTech.Background;
using MugsTech.Stage;
using MugsTech.Style;
using MugsTech.Tts;

/// <summary>
/// {EndScreen:N} — the end screen (the evidence-editing brief's step 5): the
/// tag's parsing, its clamp and its place as the script's last tag (pure);
/// what it does to a take's length and to the music bed's fade — and that a
/// take without it is, to the bit, the take it was; the tag through the
/// stampers and back; the layout's numbers, and the real overlay built with
/// TMP in Classic and in the paint look.
/// </summary>
public static partial class TtsPipelineSelfTests
{
    [MenuItem("MugsTech/Stage/Run End Screen Self-Tests")]
    public static void RunEndScreen()
    {
        var log = new Log();
        RunEndScreenGroup(log);
        log.Report();
    }

    static void RunEndScreenGroup(Log log)
    {
        EndScreen_Parsing(log);
        EndScreen_Clamp(log);
        EndScreen_MustBeLast(log);
        EndScreen_TakeGrowsByItsSeconds(log);
        EndScreen_BedFadesAtItsEnd(log);
        EndScreen_TagIsKnownStampedAndUnstamped(log);
        EndScreen_TagOnlyAcceptsIt(log);
        EndScreen_Layout(log);
        EndScreen_SlotShapes(log);

        TMP_FontAsset savedFont = VisualsRuntimeApplier.CardFontOverride;
        VisualsRuntimeApplier.CardFontOverride = null;
        try
        {
            EndScreen_Overlay_Engine(log);
        }
        catch (Exception e)
        {
            log.IsTrue(false, $"end screen overlay checks threw {e.GetType().Name}: {e.Message}");
        }
        finally { VisualsRuntimeApplier.CardFontOverride = savedFont; }
    }

    const string EndScript = "## CHECK YOURS\n{Position:Center}\nAnd that is the whole trick. Mugs out.\n";

    // -----------------------------------------------------------------------
    // The tag (pure)
    // -----------------------------------------------------------------------

    static void EndScreen_Parsing(Log log)
    {
        var none = StageTags.ParseEndScreen(EndScript, 300f);
        log.IsTrue(none.Markers.Count == 0 && none.Warnings.Count == 0 && none.Script == EndScript,
            "end screen: a script without the tag comes back untouched — no end screen, nothing said");

        var one = StageTags.ParseEndScreen(EndScript + "{EndScreen:15}\n", 300f);
        log.IsTrue(one.Markers.Count == 1 && one.Warnings.Count == 0, "end screen: {EndScreen:15} on the last line is one end screen, nothing to warn about");
        if (one.Markers.Count == 1)
        {
            log.Near(15f, one.Markers[0].Seconds, 1e-4f, "end screen: …of 15 seconds");
            log.Near(300f, one.Markers[0].Time, 1e-4f, "end screen: …at the voice's end when it carries no stamp");
        }
        log.IsTrue(!one.Script.Contains("EndScreen") && one.Script.StartsWith(EndScript, StringComparison.Ordinal),
            "end screen: the tag is taken out, the script before it is as written");

        var stamped = StageTags.ParseEndScreen(EndScript + "{EndScreen:7.5,T=318.123}\n", 320f);
        log.IsTrue(stamped.Markers.Count == 1 && Mathf.Approximately(stamped.Markers[0].Seconds, 7.5f) && Mathf.Approximately(stamped.Markers[0].Time, 318.123f),
            "end screen: as the TTS pipeline stamps it — {EndScreen:7.5,T=318.123} — its seconds and its time are read");

        foreach (string bad in new[] { "{EndScreen:}", "{EndScreen:soon}", "{EndScreen}", "{EndScreen:15,Left}" })
        {
            var r = StageTags.ParseEndScreen(EndScript + bad + "\n", 300f);
            log.IsTrue(r.Markers.Count == 0 && r.Warnings.Count == 1 && r.Warnings[0].Contains(bad) && !r.Script.Contains("EndScreen"),
                $"end screen: {bad} isn't one — warned about once, quoted, and taken out");
        }

        var afterBad = StageTags.ParseEndScreen(EndScript + "{EndScreen:}\n{EndScreen:10}\n", 300f);
        log.IsTrue(afterBad.Markers.Count == 1 && Mathf.Approximately(afterBad.Markers[0].Seconds, 10f) && afterBad.Warnings.Count == 1,
            "end screen: the first VALID one counts (a malformed one before it is warned about and dropped)");

        log.IsTrue(!HybridAvatarSystem.EmotionTagRegex.IsMatch("{EndScreen:15}"), "end screen: the emotion parser can't mistake it for an emotion");
    }

    static void EndScreen_Clamp(Log log)
    {
        log.Near(5f, EndScreenMath.Clamp(3f, out bool low), 1e-5f, "end screen clamp: 3 s is 5");
        log.Near(20f, EndScreenMath.Clamp(45f, out bool high), 1e-5f, "end screen clamp: 45 s is 20");
        log.IsTrue(low && high, "end screen clamp: …and both are told");
        foreach (float ok in new[] { 5f, 7.5f, 15f, 20f })
        {
            log.Near(ok, EndScreenMath.Clamp(ok, out bool c), 1e-5f, $"end screen clamp: {ok} s stays {ok}");
            log.IsTrue(!c, $"end screen clamp: …without a word ({ok})");
        }

        var tooLong = StageTags.ParseEndScreen(EndScript + "{EndScreen:45}\n", 300f);
        log.IsTrue(tooLong.Markers.Count == 1 && Mathf.Approximately(tooLong.Markers[0].Seconds, 20f) && Mathf.Approximately(tooLong.Markers[0].Written, 45f) &&
                   tooLong.Warnings.Count == 1 && tooLong.Warnings[0].Contains("5 to 20") && tooLong.Warnings[0].Contains("20"),
            $"end screen clamp: {{EndScreen:45}} runs 20 s, with a warning ({(tooLong.Warnings.Count > 0 ? tooLong.Warnings[0] : "none")})");
        var tooShort = StageTags.ParseEndScreen(EndScript + "{EndScreen:2}\n", 300f);
        log.IsTrue(tooShort.Markers.Count == 1 && Mathf.Approximately(tooShort.Markers[0].Seconds, 5f) && tooShort.Warnings.Count == 1,
            "end screen clamp: {EndScreen:2} runs 5 s, with a warning");
    }

    static void EndScreen_MustBeLast(Log log)
    {
        // Tags after it are ignored.
        var tags = StageTags.ParseEndScreen(EndScript + "{EndScreen:15}\n{Position:Left}\n{Stat:\"1\",\"a\",\"b\",5}\n", 300f);
        log.IsTrue(tags.Markers.Count == 1 && tags.Warnings.Count == 1 && tags.Warnings[0].Contains("2 tags") && tags.Warnings[0].Contains("ignored"),
            $"end screen last: two tags after it are ignored, in one warning ({(tags.Warnings.Count > 0 ? tags.Warnings[0] : "none")})");
        log.IsTrue(!tags.Script.Contains("{Position:Left}") && !tags.Script.Contains("{Stat:") && tags.Script.Contains("{Position:Center}"),
            "end screen last: …they are gone from the script; what is written BEFORE it stays");

        // A second one is just a tag after the first.
        var two = StageTags.ParseEndScreen(EndScript + "{EndScreen:15}\n{EndScreen:8}\n", 300f);
        log.IsTrue(two.Markers.Count == 1 && Mathf.Approximately(two.Markers[0].Seconds, 15f) && two.Warnings.Count == 1 && two.Warnings[0].Contains("1 tag is"),
            "end screen last: one per script — a second {EndScreen} is ignored like anything else after the first");

        // Words after it can't be un-said: kept, and said so.
        var words = StageTags.ParseEndScreen(EndScript + "{EndScreen:15}\nOne more thing.\n", 300f);
        log.IsTrue(words.Markers.Count == 1 && words.Warnings.Count == 1 && words.Warnings[0].Contains("3 spoken words") && words.Warnings[0].Contains("still in the voice"),
            $"end screen last: words after it are warned about ({(words.Warnings.Count > 0 ? words.Warnings[0] : "none")})");
        log.IsTrue(words.Script.Contains("One more thing."), "end screen last: …and stay in the script (they are in the voice)");

        // A stage direction or a heading after it is neither a spoken word nor a tag.
        var quiet = StageTags.ParseEndScreen(EndScript + "{EndScreen:15}\n[music swells]\n", 300f);
        log.IsTrue(quiet.Markers.Count == 1 && quiet.Warnings.Count == 0, "end screen last: a [stage direction] after it is nothing to warn about");

        var both = StageTags.ParseEndScreen(EndScript + "{EndScreen:15}\n{Sip}\nBye.\n", 300f);
        log.AreEqual(2, both.Warnings.Count, "end screen last: a tag and a word after it are two warnings");
    }

    // -----------------------------------------------------------------------
    // The take's length, and the bed
    // -----------------------------------------------------------------------

    static void EndScreen_TakeGrowsByItsSeconds(Log log)
    {
        float tail = MediaPresentationSystem.EndTailSeconds;
        log.AreEqual(tail, EndScreenMath.HoldSeconds(0f, tail), "end screen length: without one the take is held for its tail, as it always was (to the bit)");
        foreach (float s in new[] { 5f, 7.5f, 15f, 20f })
            log.Near(s, EndScreenMath.HoldSeconds(s, tail) - EndScreenMath.HoldSeconds(0f, tail), 1e-5f,
                $"end screen length: {{EndScreen:{s}}} makes the take exactly {s} s longer");
        log.IsTrue(EndScreenMath.MaxSeconds + tail < 30f,
            $"end screen length: the longest one and the tail ({EndScreenMath.MaxSeconds + tail} s) fit under the recorder's 30 s cap on a take's trailing hold");

        float saved = EndScreenPlan.Seconds;
        try
        {
            EndScreenPlan.Reset();
            log.AreEqual(0f, EndScreenPlan.Seconds, "end screen plan: a take starts with none");
            EndScreenPlan.Set(15f);
            log.AreEqual(15f, EndScreenPlan.Seconds, "end screen plan: the tag's seconds, for the bed and the loudness measurement");
            EndScreenPlan.Set(-3f);
            log.AreEqual(0f, EndScreenPlan.Seconds, "end screen plan: never negative");
        }
        finally { EndScreenPlan.Set(saved); }

        bool wasShown = EndScreenReport.Shown;
        float wasStart = EndScreenReport.Start, wasSeconds = EndScreenReport.Seconds;
        try
        {
            EndScreenReport.Reset();
            log.IsTrue(!EndScreenReport.Shown && EndScreenReport.Slots.Count == 0, "end screen report: nothing to report without one");
            EndScreenReport.Begin(318.12f, 15f);
            log.IsTrue(EndScreenReport.Shown && Mathf.Approximately(EndScreenReport.Start, 318.12f) && Mathf.Approximately(EndScreenReport.Seconds, 15f) &&
                       EndScreenReport.Slots.Count == 2 && EndScreenReport.Slots[0].Kind == "video" && EndScreenReport.Slots[1].Kind == "subscribe",
                "end screen report: its start, its seconds and its two slots (video, subscribe)");
        }
        finally
        {
            EndScreenReport.Reset();
            if (wasShown) EndScreenReport.Begin(wasStart, wasSeconds);
        }
    }

    static void EndScreen_BedFadesAtItsEnd(Log log)
    {
        // Without one: the same number goes into the same function — to the bit.
        bool same = true;
        for (float since = -5f; since <= 5f; since += 0.037f)
        {
            if (EndScreenMath.SinceLastWordForFade(since, 0f) != since) same = false;
            if (TakeLoudnessMath.BedVolume(0.12f, 0.8f, 30f, 120f, EndScreenMath.SinceLastWordForFade(since, 0f)) !=
                TakeLoudnessMath.BedVolume(0.12f, 0.8f, 30f, 120f, since)) same = false;
        }
        log.IsTrue(same, "end screen bed: without one the bed's volume is, to the bit, what it was at every moment");

        // With one: the bed holds through it and makes its 1.5 s fade at its end.
        const float end = 15f;
        float duck = 0.12f, gain = 0.8f;
        float full = TakeLoudnessMath.BedVolume(duck, gain, 30f, 120f, -1f);
        bool holds = true;
        for (float since = 0f; since <= end; since += 0.25f)
            if (!Mathf.Approximately(TakeLoudnessMath.BedVolume(duck, gain, 30f, 120f, EndScreenMath.SinceLastWordForFade(since, end)), full)) holds = false;
        log.IsTrue(holds && full > 0f, $"end screen bed: it plays on at its level through all {end} s of the end screen");
        float half = TakeLoudnessMath.BedVolume(duck, gain, 30f, 120f, EndScreenMath.SinceLastWordForFade(end + TakeLoudnessMath.EndFadeSeconds * 0.5f, end));
        log.Near(full * 0.5f, half, 1e-4f, "end screen bed: halfway through its fade it is at half");
        log.AreEqual(0f, TakeLoudnessMath.BedVolume(duck, gain, 30f, 120f, EndScreenMath.SinceLastWordForFade(end + TakeLoudnessMath.EndFadeSeconds, end)),
            $"end screen bed: …and silent {TakeLoudnessMath.EndFadeSeconds} s after the end screen's end");
        log.IsTrue(TakeLoudnessMath.EndFadeSeconds < MediaPresentationSystem.EndTailSeconds, "end screen bed: that fade is inside the take's tail, which follows the end screen");

        // The mix the loudness is measured on is built with the same shift: a bed-only stretch after the voice.
        var noEnd = new LoudnessMeter.Accumulator(2, 48000);
        var withEnd = new LoudnessMeter.Accumulator(2, 48000);
        var peakA = new TruePeakMeter(2); var peakB = new TruePeakMeter(2);
        int rate = 48000, n = rate;   // one second, 16 s after the last word of a 60 s voice
        var tone = new float[n + 8];
        for (int i = 0; i < tone.Length; i++) tone[i] = 0.5f * Mathf.Sin(2f * Mathf.PI * 440f * i / rate);
        List<TakeLoudness.BedPiece> Bed() => new List<TakeLoudness.BedPiece>
        {
            new TakeLoudness.BedPiece { Start = 0f, Duration = 200f, GainLinear = 1f, Rate = rate, Channels = 1, FirstFrame = 70 * rate, Data = tone },
        };
        TakeLoudness.MixSlice(70 * rate, n, rate, null, 0, 1, 1f, Bed(), 1f, 60f, noEnd, null, peakA);
        TakeLoudness.MixSlice(70 * rate, n, rate, null, 0, 1, 1f, Bed(), 1f, 60f + end, withEnd, null, peakB);
        log.IsTrue(peakA.PeakDb < -100.0 || double.IsNegativeInfinity(peakA.PeakDb) || double.IsNaN(peakA.PeakDb),
            $"end screen bed: measured WITHOUT an end screen, the bed is silent 10 s after the last word ({peakA.PeakDb:F1} dBTP)");
        log.IsTrue(peakB.PeakDb > -12.0, $"end screen bed: measured WITH a 15 s one, it is still playing there ({peakB.PeakDb:F1} dBTP) — what is measured is what plays");
    }

    // -----------------------------------------------------------------------
    // The stampers
    // -----------------------------------------------------------------------

    static void EndScreen_TagIsKnownStampedAndUnstamped(Log log)
    {
        foreach (string tag in new[] { "{EndScreen:15}", "{EndScreen:7.5}", "{EndScreen:20}" })
        {
            log.IsTrue(TtsScriptProcessor.IsRecognisedMarker(tag), $"end screen tag: {tag} is a known marker");
            string raw = "Mugs out. " + tag;
            var (markers, clean) = TtsScriptProcessor.ExtractMarkers(raw);
            log.AreEqual(1, markers.Count, $"end screen tag: {tag} is one marker");
            log.IsTrue(!clean.Contains("EndScreen") && clean.Trim() == "Mugs out.", $"end screen tag: {tag} leaves nothing in the spoken text (\"{clean}\")");
            if (markers.Count != 1) continue;

            string rebuilt = TtsScriptProcessor.RebuildTimedScript(raw, new List<TtsScriptProcessor.TimedMarker>
            {
                new TtsScriptProcessor.TimedMarker { Marker = markers[0], TriggerTime = 318.123f },
            });
            string stamped = tag.Substring(0, tag.Length - 1) + ",T=318.123}";
            log.AreEqual("Mugs out. " + stamped, rebuilt, $"end screen tag: {tag} is stamped {stamped} — its seconds as written, the time last, no D=");
            log.AreEqual(1, new Regex(TagBeats.StampPattern).Matches(rebuilt).Count, $"end screen tag: {stamped} holds exactly one baked stamp");

            var times = new List<float>();
            log.AreEqual(raw, TagOnlyRetimer.Unstamp(rebuilt, times), $"end screen tag: Unstamp(Stamp({tag})) gives it back as written");
            log.IsTrue(times.Count == 1 && Mathf.Abs(times[0] - 318.123f) < 1e-3f, $"end screen tag: {tag} gives its T= back");

            var parsed = StageTags.ParseEndScreen(rebuilt, 320f);
            log.IsTrue(parsed.Markers.Count == 1 && Mathf.Abs(parsed.Markers[0].Time - 318.123f) < 1e-3f && parsed.Script.Trim() == "Mugs out.",
                $"end screen tag: the stamped {tag} parses at playback and is taken out of the script");
        }
    }

    // The lab's own edit: {EndScreen:15} as a new last line of a script whose voice exists.
    static void EndScreen_TagOnlyAcceptsIt(Log log)
    {
        const string original =
            "## CHECK YOURS\n" +
            "{Position:Center}\n" +
            "Open your subscriptions. Look for the one you never chose. And cancel it.\n" +
            "Mugs out.\n";
        var gen = TagGeneration(original, keepCues: false);
        string edited = original + "{EndScreen:15}\n";
        var r = TagOnlyRetimer.Retime(edited, gen);
        log.IsTrue(r.Success, $"end screen tag-only: a script with {{EndScreen:15}} added as its last line is accepted ({r.Error})");
        if (!r.Success) return;
        log.AreEqual(0, r.Warnings.FindAll(w => w.Contains("isn't a tag") || w.Contains("unrecognised") || w.Contains("not recognised")).Count,
            "end screen tag-only: it is not reported as unrecognised");
        string timed = r.Sections[r.Sections.Count - 1].TimedScript;
        log.IsTrue(Regex.IsMatch(timed, @"\{EndScreen:15,T=\d+\.\d+\}"), $"end screen tag-only: the rebuilt _timed.txt carries it, stamped");
        var segs = TtsScriptProcessor.SplitIntoSegments(edited);
        log.AreEqual(segs[segs.Count - 1].Raw, TagOnlyRetimer.Unstamp(timed, null), "end screen tag-only: and un-stamps back to the edited script");
        var parsed = StageTags.ParseEndScreen(timed, 10f);
        log.IsTrue(parsed.Markers.Count == 1 && parsed.Warnings.Count == 0 && Mathf.Approximately(parsed.Markers[0].Seconds, 15f),
            "end screen tag-only: playback reads one end screen of 15 s from it, with nothing to warn about");
    }

    // -----------------------------------------------------------------------
    // The layout
    // -----------------------------------------------------------------------

    static void EndScreen_Layout(Log log)
    {
        EndScreenMath.Slot[] slots = EndScreenMath.Slots();
        log.IsTrue(slots.Length == 2 && slots[0].Kind == EndScreenMath.KindVideo && !slots[0].Round && slots[1].Kind == EndScreenMath.KindSubscribe && slots[1].Round,
            "end screen layout: one 16:9 slot and one round slot");

        Rect v = slots[0].Element, s = slots[1].Element;
        float vw = v.width * 1920f, vh = v.height * 1080f, sw = s.width * 1920f, sh = s.height * 1080f;
        log.Near(16f / 9f, vw / vh, 0.01f, $"end screen layout: the video element is 16:9 ({vw:F0} x {vh:F0} px)");
        log.Near(sw, sh, 0.5f, $"end screen layout: the round element is as wide as it is tall ({sw:F0} px)");
        log.Near(806f, vw, 0.5f, "end screen layout: the video element is 806 px wide (42 % of the frame) — the creator's pick");
        log.Near(298f, sw, 0.5f, "end screen layout: the round element is 298 px across");

        foreach (EndScreenMath.Slot slot in slots)
        {
            Rect e = slot.Element;
            float edge = Mathf.Min(Mathf.Min(e.xMin, e.yMin), Mathf.Min(1f - e.xMax, 1f - e.yMax));
            log.IsTrue(edge >= 0.10f, $"end screen layout: the {slot.Kind} element is at least 10 % from every edge of the frame ({edge:P1})");
            Rect px = EndScreenMath.SlotRectPx(e, 1920f, 1080f);
            log.IsTrue(Mathf.Abs(px.xMin - (e.xMin * 1920f - EndScreenMath.FramePadPx)) < 0.01f && Mathf.Abs(px.width - (e.width * 1920f + 2f * EndScreenMath.FramePadPx)) < 0.01f &&
                       Mathf.Abs(px.yMin - (e.yMin * 1080f - EndScreenMath.FramePadPx)) < 0.01f && Mathf.Abs(px.height - (e.height * 1080f + 2f * EndScreenMath.FramePadPx)) < 0.01f,
                $"end screen layout: the {slot.Kind} slot is its element plus a {EndScreenMath.FramePadPx} px frame all round");
            // Mugs's close stance: his inner edge stops 3 % of the frame short of the side zone (37.5 %).
            log.IsTrue(px.xMin / 1920f > StageMath.DefaultCardZoneNear - StageMath.CloseGapOfFrame + 0.02f,
                $"end screen layout: the {slot.Kind} slot starts clear of Mugs at his close stance ({px.xMin / 1920f:P1} of the width)");
        }
        Rect pv = EndScreenMath.SlotRectPx(v, 1920f, 1080f), ps = EndScreenMath.SlotRectPx(s, 1920f, 1080f);
        log.IsTrue(!pv.Overlaps(ps) && ps.yMin > pv.yMax, "end screen layout: the round slot sits under the video slot, clear of it");
        log.Near(pv.center.x, ps.center.x, 0.6f, "end screen layout: …centred under it");
        float lineBottom = EndScreenMath.LineCapTop * 1080f + EndScreenMath.LinePx * 32f / 44f;
        log.IsTrue(lineBottom < pv.yMin - 8f && EndScreenMath.LineCapTop >= 0.10f, $"end screen layout: the line sits over the video slot, 10 % or more down ({EndScreenMath.LineCapTop:P1})");
        log.IsTrue(StageMath.IsClose(EndScreenMath.Stance) && EndScreenMath.Stance == CharacterPosition.CloseLeft, "end screen layout: Mugs stands at his close stance on the left");

        // A larger frame: the same shares, the frame pad scaled with it.
        Rect big = EndScreenMath.SlotRectPx(v, 3840f, 2160f);
        log.Near(pv.width * 2f, big.width, 0.01f, "end screen layout: at 4K the slot is the same share of the frame");
    }

    static void EndScreen_SlotShapes(Log log)
    {
        // A box of half-size 50 with corners of 14: its fill, its 6 px frame, its shadow.
        log.Near(1f, EndScreenSprites.Alpha(0, EndScreenSprites.Distance(0f, 0f, 50f, 14f), 0), 1e-4f, "slot shapes: the fill is solid in the middle");
        log.Near(0f, EndScreenSprites.Alpha(0, EndScreenSprites.Distance(60f, 0f, 50f, 14f), 0), 1e-4f, "slot shapes: …and absent outside");
        log.Near(0f, EndScreenSprites.Alpha(1, EndScreenSprites.Distance(0f, 0f, 50f, 14f), 6), 1e-4f, "slot shapes: the frame is empty in the middle");
        log.Near(1f, EndScreenSprites.Alpha(1, EndScreenSprites.Distance(47f, 0f, 50f, 14f), 6), 1e-4f, "slot shapes: …solid 3 px in from the edge");
        log.Near(0f, EndScreenSprites.Alpha(1, EndScreenSprites.Distance(42f, 0f, 50f, 14f), 6), 1e-4f, "slot shapes: …and gone 8 px in (it is 6 px wide)");
        log.Near(-50f, EndScreenSprites.Distance(0f, 0f, 50f, 50f), 1e-3f, "slot shapes: a corner of half the size makes a circle (its centre is 50 from the rim)");
        log.Near(0f, EndScreenSprites.Distance(50f * 0.70710678f, 50f * 0.70710678f, 50f, 50f), 1e-2f, "slot shapes: …whose rim is 50 from the centre on the diagonal too");
        log.IsTrue(EndScreenSprites.Alpha(2, 0f, 12) > 0.4f && EndScreenSprites.Alpha(2, 0f, 12) < 0.6f && EndScreenSprites.Alpha(2, 30f, 12) == 0f && EndScreenSprites.Alpha(2, -30f, 12) == 1f,
            "slot shapes: the shadow is half there at the edge, whole well inside, gone a blur's width outside");
    }

    // -----------------------------------------------------------------------
    // The real overlay
    // -----------------------------------------------------------------------

    static EndScreenOverlay BuildEndScreen(out GameObject root, out RectTransform frame)
    {
        root = new GameObject("EndScreenSelfTest", typeof(RectTransform), typeof(Canvas));
        frame = new GameObject("Frame", typeof(RectTransform)).GetComponent<RectTransform>();
        frame.SetParent(root.transform, false);
        frame.anchorMin = frame.anchorMax = new Vector2(0.5f, 0.5f);
        frame.sizeDelta = new Vector2(1920f, 1080f);
        var o = new GameObject("Overlay").AddComponent<EndScreenOverlay>();
        o.transform.SetParent(root.transform, false);
        o.Build(frame);
        return o;
    }

    static void EndScreen_Overlay_Engine(Log log)
    {
        foreach (bool paint in new[] { false, true })
        {
            using (VideoStyle.Scoped(paint ? VideoStyle.HandDrawn : VideoStyle.Classic))
            {
                string look = paint ? "paint look" : "Classic";
                EndScreenOverlay o = BuildEndScreen(out GameObject root, out RectTransform frame);
                try
                {
                    log.IsTrue(!o.IsShowing, $"end screen overlay ({look}): built hidden — nothing is on the frame before the voice has ended");
                    o.Show();
                    log.IsTrue(o.IsShowing, $"end screen overlay ({look}): shown, it is on the frame");
                    log.Near(1f, Mathf.Abs(o.Layout.localScale.x), 1e-3f, $"end screen overlay ({look}): laid out at the frame's own size");

                    EndScreenMath.Slot[] slots = EndScreenMath.Slots();
                    log.AreEqual(slots.Length, o.SlotRects.Count, $"end screen overlay ({look}): one box per slot");
                    for (int i = 0; i < slots.Length && i < o.SlotRects.Count; i++)
                    {
                        Rect want = EndScreenMath.SlotRectPx(slots[i].Element, 1920f, 1080f);
                        Rect got = RectInCard(o.SlotRects[i], frame);
                        log.IsTrue(Mathf.Abs(got.xMin - want.xMin) < 0.6f && Mathf.Abs(got.yMin - want.yMin) < 0.6f &&
                                   Mathf.Abs(got.width - want.width) < 0.6f && Mathf.Abs(got.height - want.height) < 0.6f,
                            $"end screen overlay ({look}): the {slots[i].Kind} slot is drawn where the layout says ({Fmt(got)}; wanted {Fmt(want)})");

                        Transform shadow = o.SlotRects[i].Find("Shadow"), shade = o.SlotRects[i].Find("Shade"), ring = o.SlotRects[i].Find("Frame");
                        log.IsTrue(shade != null && ring != null, $"end screen overlay ({look}): the {slots[i].Kind} slot has its inside and its frame");
                        if (shade == null || ring == null) continue;
                        Image shadeImg = shade.GetComponent<Image>(), ringImg = ring.GetComponent<Image>();
                        if (paint)
                        {
                            VideoStyleProfile style = VideoStyle.Active;
                            log.IsTrue(shadow == null, $"end screen overlay (paint look): the {slots[i].Kind} slot casts no shadow");
                            log.IsTrue(shadeImg.color == style.Paper, $"end screen overlay (paint look): the {slots[i].Kind} slot is a white box");
                            log.IsTrue(ringImg.color == style.Ink, $"end screen overlay (paint look): …with the style's ink outline");
                            log.IsTrue(ringImg.sprite.name.EndsWith("_" + Mathf.RoundToInt(style.OutlinePx)), $"end screen overlay (paint look): …of the style's width ({ringImg.sprite.name})");
                        }
                        else
                        {
                            log.IsTrue(shadow != null, $"end screen overlay (Classic): the {slots[i].Kind} slot has the cards' shadow");
                            log.IsTrue(shadeImg.color.r == 0f && Mathf.Approximately(shadeImg.color.a, EndScreenMath.ShadeAlpha), $"end screen overlay (Classic): the {slots[i].Kind} slot is shaded inside, not filled");
                            log.IsTrue(Mathf.Approximately(ringImg.color.a, 1f) && ringImg.color.r > 0.8f, $"end screen overlay (Classic): …inside a paper-coloured frame");
                            log.IsTrue(ringImg.sprite.name.EndsWith("_" + Mathf.RoundToInt(EndScreenMath.OutlinePx)), $"end screen overlay (Classic): …{EndScreenMath.OutlinePx} px wide ({ringImg.sprite.name})");
                        }
                        // The round slot is round in every style; the 16:9 one is square-cornered only in the paint look.
                        int wantRadius = slots[i].Round ? Mathf.RoundToInt(want.width * 0.5f) : paint ? 0 : Mathf.RoundToInt(EndScreenMath.CornerPx);
                        log.IsTrue(ringImg.sprite.name.Contains("_Ring_" + wantRadius + "_") && shadeImg.sprite.name.Contains("_Fill_" + wantRadius + "_"),
                            $"end screen overlay ({look}): the {slots[i].Kind} slot's corner is {wantRadius} px ({ringImg.sprite.name})");
                    }

                    log.AreEqual(EndScreenMath.Line, o.LineText.text, $"end screen overlay ({look}): the line says WATCH NEXT");
                    Rect ink = CardTypography.InkInCard(o.LineText, frame);
                    log.Near(EndScreenMath.LineCapTop * 1080f, ink.yMin, 2.5f, $"end screen overlay ({look}): its capitals' top is where the layout puts it ({ink.yMin:F0} px)");
                    log.Near(EndScreenMath.VideoElement.x * 1920f, ink.xMin, 6f, $"end screen overlay ({look}): it starts over the video element's left edge ({ink.xMin:F0} px)");
                    log.Near(32f, ink.height, 3f, $"end screen overlay ({look}): in the chapter title's size (capitals {ink.height:F0} px)");
                    log.IsTrue(paint ? o.LineText.color == VideoStyle.Active.Ink : o.LineText.color == Color.white,
                        $"end screen overlay ({look}): in {(paint ? "ink" : "white")}");
                }
                finally { UnityEngine.Object.DestroyImmediate(root); }
            }
        }
    }
}
