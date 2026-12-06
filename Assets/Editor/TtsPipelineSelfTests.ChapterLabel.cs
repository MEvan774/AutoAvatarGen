using System;
using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The standing chapter label (the evidence-editing brief's step 4): the main
/// menu's third choice and what its stored values mean, where the label stands
/// and how large, what takes the frame from it, its seconds over a take — and
/// the real title block settling into it, with the title's own time (the only
/// thing captions and the camera see) unchanged.
/// </summary>
public static partial class TtsPipelineSelfTests
{
    [MenuItem("MugsTech/Chapters/Run Chapter Label Self-Tests")]
    public static void RunChapterLabel()
    {
        var log = new Log();
        RunChapterLabelGroup(log);
        log.Report();
    }

    static void RunChapterLabelGroup(Log log)
    {
        Label_PrefKeepsItsOldMeaning(log);
        Label_Geometry(log);
        Label_HiddenUnderWhatTakesTheFrame(log);
        Label_SecondsOverATake(log);
        Label_ComesBackOnlyToStay(log);
        Label_ReportStartsOff(log);

        TMP_FontAsset savedFont = MugsTech.Style.VisualsRuntimeApplier.CardFontOverride;
        MugsTech.Style.VisualsRuntimeApplier.CardFontOverride = null;
        try
        {
            Label_SettlesFromTheLeft_Engine(log);
            Label_ComesUpAfterATitleElsewhere_Engine(log);
            Label_TitleModeIsUnchanged_Engine(log);
            Label_IsNotAnEvent_Engine(log);
        }
        catch (Exception e)
        {
            log.IsTrue(false, $"chapter label block checks threw {e.GetType().Name}: {e.Message}");
        }
        finally
        {
            MugsTech.Style.VisualsRuntimeApplier.CardFontOverride = savedFont;
        }
    }

    // -----------------------------------------------------------------------
    // Pure rules
    // -----------------------------------------------------------------------

    static void Label_PrefKeepsItsOldMeaning(Log log)
    {
        const ChapterTitles.Mode Off = ChapterTitles.Mode.Off, Title = ChapterTitles.Mode.Title, Both = ChapterTitles.Mode.TitleAndLabel;

        log.AreEqual(Title, ChapterTitles.ModeOf(1, 0), "label pref: a saved \"on\" with nothing else saved is Title — what it always meant");
        log.AreEqual(Off, ChapterTitles.ModeOf(0, 0), "label pref: a saved \"off\" is Off");
        log.AreEqual(Both, ChapterTitles.ModeOf(1, 1), "label pref: on, with the label's own value, is Title + label");
        log.AreEqual(Off, ChapterTitles.ModeOf(0, 1), "label pref: no label without titles");
        log.AreEqual(Off, ChapterTitles.ModeOf(2, 1), "label pref: a value nothing writes reads as Off, as \"== 1\" always read it");
        log.AreEqual(Title, ChapterTitles.ModeOf(1, 7), "label pref: …and an unknown label value is no label");

        foreach (ChapterTitles.Mode mode in new[] { Off, Title, Both })
        {
            ChapterTitles.PrefsFor(mode, out int show, out int label);
            log.IsTrue((show == 0 || show == 1) && (label == 0 || label == 1), $"label pref: {mode} is stored as two plain switches ({show}, {label})");
            log.AreEqual(mode != Off, show == 1, $"label pref: {mode} — a build that only knows the old key shows titles exactly when this one does");
            log.AreEqual(mode, ChapterTitles.ModeOf(show, label), $"label pref: {mode} reads back as itself");
        }

        log.IsTrue(ChapterTitles.Step(Off, +1) == Title && ChapterTitles.Step(Title, +1) == Both && ChapterTitles.Step(Both, +1) == Off,
            "label pref: the row goes Off → Title → Title + label → Off");
        log.IsTrue(ChapterTitles.Step(Off, -1) == Both && ChapterTitles.Step(Both, -1) == Title && ChapterTitles.Step(Title, -1) == Off,
            "label pref: …and back the other way");
        log.IsTrue(ChapterTitles.ModeName(Off) == "Off" && ChapterTitles.ModeName(Title) == "Title" && ChapterTitles.ModeName(Both) == "Title + label",
            "label pref: the row says Off / Title / Title + label");
    }

    static void Label_Geometry(Log log)
    {
        // The title: 44 px type, capitals 32 px, the block 58 px tall (capitals + 14 + a 12 px pip).
        const float titleCap = 32f, blockH = 58f;
        float s = ChapterTitles.LabelScale(1080f, titleCap);
        log.Near(0.022f * 1080f, titleCap * s, 0.01f, "label: its capitals are 2.2 % of the frame's height (23.8 px at 1080p)");
        log.IsTrue(s < 1f, $"label: smaller than the title it was ({s:F3} of it)");
        log.Near(s * 2f, ChapterTitles.LabelScale(2160f, titleCap), 1e-4f, "label: the same share of a larger frame");
        log.Near(ChapterTitles.LabelCapShare * 1080f / 26f, ChapterTitles.LabelScale(1080f, 26f), 1e-4f,
            "label: a long title that was shrunk to fit gets the same capitals as any other label");

        Rect widest = ChapterTitles.LabelRect(ChapterTitles.MaxLabelWidth, blockH / 1080f, s);
        log.Near(ChapterTitles.LabelInset, widest.xMin, 1e-5f, "label: 4 % in from the left edge");
        log.Near(ChapterTitles.LabelInset, widest.yMin, 1e-5f, "label: 4 % in from the top edge");
        log.IsTrue(widest.yMax < ChapterTitles.BandBottom, $"label: it ends above the cards' line ({widest.yMax:P1} of the height, the band ends at 11 %)");
        log.IsTrue(widest.xMax < 0.5f, $"label: the widest title there is stays left of the middle as a label ({widest.xMax:P0})");

        log.Near(0f, ChapterTitles.SettleAt(0f), 1e-5f, "label settle: starts where the title is");
        log.Near(1f, ChapterTitles.SettleAt(ChapterTitles.SettleSeconds), 1e-5f, "label settle: ends on the label");
        log.Near(1f, ChapterTitles.SettleAt(99f), 1e-5f, "label settle: and stays there");
        float last = 0f; bool rises = true;
        for (float t = 0f; t <= ChapterTitles.SettleSeconds; t += 0.01f)
        {
            float x = ChapterTitles.SettleAt(t);
            if (x < last - 1e-5f) rises = false;
            last = x;
        }
        log.IsTrue(rises, "label settle: it never goes back on its way");

        log.IsTrue(ChapterTitles.SettlesInPlace(ChapterTitles.Side.Left) &&
                   !ChapterTitles.SettlesInPlace(ChapterTitles.Side.Center) && !ChapterTitles.SettlesInPlace(ChapterTitles.Side.Right),
            "label settle: only a title at the left shrinks into the corner — from the centre or the right it would sweep across the frame");
        log.Near(ChapterTitles.TotalSeconds, ChapterTitles.TitlePhaseSeconds + ChapterTitles.FadeOutSeconds, 1e-5f,
            "label settle: it starts when the title's fade-out would have");
    }

    static void Label_HiddenUnderWhatTakesTheFrame(Log log)
    {
        log.IsTrue(ChapterTitles.LabelHiddenBy(new ChapterTitles.LabelBlockers()) == null, "label blockers: a frame with nothing on it shows the label");
        var cases = new (string what, ChapterTitles.LabelBlockers b)[]
        {
            ("a {Black}", new ChapterTitles.LabelBlockers { Black = true }),
            ("a transition's cover", new ChapterTitles.LabelBlockers { Transition = true }),
            ("a full-screen card", new ChapterTitles.LabelBlockers { FullScreenCard = true }),
            ("a full-frame picture or clip", new ChapterTitles.LabelBlockers { FullFrameMedia = true }),
            ("a close-up", new ChapterTitles.LabelBlockers { CloseUp = true }),
            ("a close stance", new ChapterTitles.LabelBlockers { CloseStance = true }),
            ("the Echo line", new ChapterTitles.LabelBlockers { Echo = true }),
            ("a Pop", new ChapterTitles.LabelBlockers { Pop = true }),
            ("a handover's dim", new ChapterTitles.LabelBlockers { Handover = true }),
            ("something standing in its corner", new ChapterTitles.LabelBlockers { Obstacle = "Mugs" }),
        };
        foreach (var c in cases)
            log.IsTrue(ChapterTitles.LabelHiddenBy(c.b) != null, $"label blockers: off the frame under {c.what} ({ChapterTitles.LabelHiddenBy(c.b)})");
        log.IsTrue(ChapterTitles.LabelHiddenBy(new ChapterTitles.LabelBlockers { Obstacle = "Mugs" }).Contains("Mugs"), "label blockers: …and it says what stands there");
    }

    // A take with a {Black}, a full-screen card and a full-frame picture in it.
    static void Label_SecondsOverATake(Log log)
    {
        const float dt = 1f / 30f, start = 3f, end = 60f;
        bool Blocked(float t) => (t >= 10f && t < 13f) || (t >= 20f && t < 25f) || (t >= 30f && t < 40f);

        var clock = new ChapterTitles.LabelClock();
        clock.StartHidden();
        bool leavesAtOnce = true, neverUnder = true, comesBack = true;
        bool wasBlocked = false;
        float freeFor = 0f;
        for (float t = start; t < end; t += dt)
        {
            bool blocked = Blocked(t);
            clock.Step(dt, !blocked);
            if (blocked && clock.Visibility > 0f) neverUnder = false;
            if (blocked && !wasBlocked && clock.Visibility != 0f) leavesAtOnce = false;
            freeFor = blocked ? 0f : freeFor + dt;
            if (!blocked && freeFor >= ChapterTitles.LabelReturnSeconds + dt && clock.Visibility < 1f) comesBack = false;
            wasBlocked = blocked;
        }
        log.IsTrue(leavesAtOnce, "label seconds: it is gone on the first frame something takes the frame");
        log.IsTrue(neverUnder, "label seconds: …and never there while it has it");
        log.IsTrue(comesBack, $"label seconds: it is back at full strength {ChapterTitles.LabelReturnSeconds:F1} s after the frame is free");

        // 57 s of chapter, 18 s taken from it, and four fades of which the first half doesn't count.
        float expected = (end - start) - 18f - 4f * ChapterTitles.LabelReturnSeconds * 0.5f;
        log.Near(expected, clock.ShownSeconds, 0.2f,
            $"label seconds: {clock.ShownSeconds:F1} s on the frame over a take with a 3 s Black, a 5 s full-screen card and a 10 s full-frame picture");
    }

    // Between two things that take the frame a second apart the label would blink in and out.
    static void Label_ComesBackOnlyToStay(Log log)
    {
        float stay = ChapterTitles.LabelMinStaySeconds;
        log.IsTrue(!ChapterTitles.LabelMayShow(false, 0f, 99f) && !ChapterTitles.LabelMayShow(false, 1f, 99f), "label return: never while something has the frame");
        log.IsTrue(ChapterTitles.LabelMayShow(true, 0f, stay), $"label return: onto a frame that stays free for {stay:0.#} s");
        log.IsTrue(ChapterTitles.LabelMayShow(true, 0f, float.PositiveInfinity), "label return: …or for the rest of the take");
        log.IsTrue(!ChapterTitles.LabelMayShow(true, 0f, stay - 0.1f), "label return: not onto a frame that is taken again sooner than that");
        log.IsTrue(!ChapterTitles.LabelMayShow(true, 0f, -0.2f), "label return: not while something that was due a moment ago is still on its way to the frame");
        log.IsTrue(ChapterTitles.LabelLookBackSeconds >= 1.25f + 0.2f,
            $"label return: \"a moment ago\" covers the longest a card or picture waits for Mugs to land (1.25 s; {ChapterTitles.LabelLookBackSeconds} s)");
        log.IsTrue(ChapterTitles.LabelMayShow(true, 0.2f, 0.1f) && ChapterTitles.LabelMayShow(true, 1f, 0f),
            "label return: once it is up it stays until the frame is taken (no look-ahead takes it away early)");

        // The first take's case: a clipping run ends at 35.97 s, a full-frame clip starts at 36.84 s.
        const float dt = 1f / 30f;
        var clock = new ChapterTitles.LabelClock();
        clock.StartHidden();
        float seen = 0f;
        for (float t = 30f; t < 45f; t += dt)
        {
            bool blocked = t < 35.97f || (t >= 36.84f && t < 42f);
            float nextTaker = t < 36.84f ? 36.84f : float.PositiveInfinity;
            clock.Step(dt, ChapterTitles.LabelMayShow(!blocked, clock.Visibility, nextTaker - t));
            if (t >= 35.97f && t < 36.84f && clock.Visibility > 0f) seen += dt;
        }
        log.Near(0f, seen, 1e-4f, "label return: it does not blink up in the 0.9 s between a clipping run and a clip");
        log.Near(1f, clock.Visibility, 1e-4f, "label return: …and is back once the clip has gone and nothing else is due");
    }

    static void Label_ReportStartsOff(Log log)
    {
        bool wasOn = ChapterTitles.LabelReport.Enabled;
        float was = ChapterTitles.LabelReport.ShownSeconds;
        try
        {
            ChapterTitles.LabelReport.Reset();
            log.IsTrue(!ChapterTitles.LabelReport.Enabled && ChapterTitles.LabelReport.ShownSeconds == 0f, "label report: a take starts with no label (enabled false, 0 s)");
            ChapterTitles.LabelReport.Begin();
            ChapterTitles.LabelReport.Set(181.25f);
            log.IsTrue(ChapterTitles.LabelReport.Enabled && Mathf.Approximately(ChapterTitles.LabelReport.ShownSeconds, 181.25f), "label report: Title + label reports itself and its seconds");
            ChapterTitles.LabelReport.Reset();
            log.IsTrue(!ChapterTitles.LabelReport.Enabled && ChapterTitles.LabelReport.ShownSeconds == 0f, "label report: the next take starts clean");
        }
        finally
        {
            ChapterTitles.LabelReport.Reset();
            if (wasOn) { ChapterTitles.LabelReport.Begin(); ChapterTitles.LabelReport.Set(was); }
        }
    }

    // -----------------------------------------------------------------------
    // The real block
    // -----------------------------------------------------------------------

    const float LabelDt = 1f / 30f;

    // Steps the block to (about) `seconds` after its title went up; returns the seconds IsShowing was true on the way.
    static float AdvanceTitle(ChapterTitleController c, ref float age, float seconds)
    {
        float showing = 0f;
        while (age < seconds - 1e-4f)
        {
            c.AdvanceForTest(LabelDt);
            age += LabelDt;
            if (c.IsShowing) showing += LabelDt;
        }
        return showing;
    }

    static void CheckStandingLabel(Log log, ChapterTitleController c, RectTransform frame, string what)
    {
        Rect label = NormInFrame(CardTypography.InkInCard(c.LabelText, frame));
        Rect pips = NormInFrame(PipsInk(c, frame));
        log.Near(ChapterTitles.LabelStrength, c.GroupAlpha, 1e-3f, $"{what}: at 60 % strength");
        log.Near(c.LabelScaleNow, Mathf.Abs(c.TitleRect.localScale.x), 1e-4f, $"{what}: at the label's scale ({c.LabelScaleNow:F3})");
        log.Near(c.LabelScaleNow, c.TitleRect.localScale.y, 1e-4f, $"{what}: …in both directions");
        log.Near(ChapterTitles.LabelInset, label.xMin, 0.003f, $"{what}: 4 % in from the left ({label.xMin:P1})");
        log.Near(ChapterTitles.LabelInset, label.yMin, 0.002f, $"{what}: its capitals' top 4 % down ({label.yMin:P1})");
        log.Near(ChapterTitles.LabelCapShare, label.height, 0.0025f, $"{what}: capitals 2.2 % of the frame's height ({label.height:P1})");
        log.Near(ChapterTitles.LabelInset, pips.xMin, 0.002f, $"{what}: the pips start under its first letter ({pips.xMin:P1})");
        log.IsTrue(pips.yMin > label.yMax && pips.yMax < ChapterTitles.BandBottom, $"{what}: the pips sit under it, above the cards' line ({pips.yMax:P1})");
        log.IsTrue(c.IsLabelShowing && !c.IsShowing, $"{what}: it is the label, and no title is showing");
    }

    static void Label_SettlesFromTheLeft_Engine(Log log)
    {
        var c = BuildTitleBlock(out GameObject root, out RectTransform frame);
        try
        {
            Vector2 block = c.Compose(2, 6, "Four in Ten", 1f, out _, out _, out _);
            c.StartTitleForTest(ChapterTitles.Side.Left, block, withLabel: true);
            float age = 0f;
            float showing = AdvanceTitle(c, ref age, 2.70f);

            Rect titleInk = NormInFrame(CardTypography.InkInCard(c.LabelText, frame));
            log.IsTrue(Mathf.Approximately(c.GroupAlpha, 1f) && Mathf.Approximately(c.TitleRect.localScale.y, 1f) && c.IsShowing && !c.IsLabelShowing,
                "label settle (left): through its own 2.5 s the title is the title — full size, full strength");
            log.Near(ChapterTitles.SafeMargin, titleInk.yMin, 0.004f, "label settle (left): …where a title stands (5 % down)");

            showing += AdvanceTitle(c, ref age, ChapterTitles.TitlePhaseSeconds + ChapterTitles.SettleSeconds * 0.5f);
            float midScale = c.TitleRect.localScale.y, midAlpha = c.GroupAlpha;
            log.IsTrue(midScale < 1f - 0.01f && midScale > c.LabelScaleNow + 0.01f, $"label settle (left): halfway it is between the two sizes ({midScale:F3})");
            log.IsTrue(midAlpha < 1f - 0.01f && midAlpha > ChapterTitles.LabelStrength + 0.01f, $"label settle (left): …and between the two strengths ({midAlpha:F2})");
            log.IsTrue(c.TitleRect.gameObject.activeSelf, "label settle (left): it never leaves the frame on the way");

            showing += AdvanceTitle(c, ref age, ChapterTitles.TitlePhaseSeconds + ChapterTitles.SettleSeconds + 0.1f);
            CheckStandingLabel(log, c, frame, "label (settled from the left)");
            log.Near(ChapterTitles.TotalSeconds, showing, 2.5f * LabelDt,
                $"label settle (left): the title counted as showing for {showing:F2} s — the 3.05 s it always did");

            // It stays, for as long as the chapter runs.
            for (int i = 0; i < 240; i++) c.AdvanceForTest(0.5f);
            CheckStandingLabel(log, c, frame, "label (two minutes later)");

            // The next chapter's title takes its place.
            Vector2 next = c.Compose(3, 6, "The Quiet Fix", 1f, out _, out _, out _);
            c.StartTitleForTest(ChapterTitles.Side.Center, next, withLabel: true);
            c.AdvanceForTest(LabelDt);
            log.IsTrue(!c.IsLabelShowing && c.IsShowing && Mathf.Approximately(c.TitleRect.localScale.y, 1f),
                "label: the next chapter's title takes its place — full size again, no label beside it");
        }
        finally { UnityEngine.Object.DestroyImmediate(root); }
    }

    static void Label_ComesUpAfterATitleElsewhere_Engine(Log log)
    {
        foreach (ChapterTitles.Side side in new[] { ChapterTitles.Side.Center, ChapterTitles.Side.Right })
        {
            var c = BuildTitleBlock(out GameObject root, out RectTransform frame);
            try
            {
                Vector2 block = c.Compose(4, 6, "Their Own Rule", 1f, out _, out _, out _);
                c.StartTitleForTest(side, block, withLabel: true);
                float age = 0f;
                float showing = AdvanceTitle(c, ref age, ChapterTitles.TitlePhaseSeconds + ChapterTitles.FadeOutSeconds * 0.5f);
                Rect ink = NormInFrame(CardTypography.InkInCard(c.LabelText, frame));
                log.IsTrue(c.IsShowing && !c.IsLabelShowing && Mathf.Approximately(c.TitleRect.localScale.y, 1f) &&
                           c.GroupAlpha < 0.9f && c.GroupAlpha > 0.1f,
                    $"label ({side}): the title fades out where it stood, at its own size ({c.GroupAlpha:F2})");
                if (side == ChapterTitles.Side.Right)
                    log.Near(1f - ChapterTitles.SafeMargin, ink.xMax, 0.006f, "label (Right): …at the right margin, not on its way across the frame");
                else
                    log.Near(0.5f, (ink.xMin + ink.xMax) * 0.5f, 0.006f, "label (Center): …in the middle, not on its way across the frame");

                showing += AdvanceTitle(c, ref age, ChapterTitles.TotalSeconds + 2f * LabelDt);
                log.Near(ChapterTitles.TotalSeconds, showing, 2.5f * LabelDt, $"label ({side}): the title counted as showing for {showing:F2} s, as without a label");
                log.IsTrue(c.IsLabelShowing && !c.IsShowing && c.GroupAlpha < ChapterTitles.LabelStrength * 0.5f,
                    $"label ({side}): then the label starts to come up in the corner ({c.GroupAlpha:F2})");

                AdvanceTitle(c, ref age, ChapterTitles.TotalSeconds + ChapterTitles.LabelReturnSeconds + 0.1f);
                CheckStandingLabel(log, c, frame, $"label (after a title at the {side})");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }
    }

    // Title (the default): the block does what it always did, and there is no label after it.
    static void Label_TitleModeIsUnchanged_Engine(Log log)
    {
        foreach (ChapterTitles.Side side in new[] { ChapterTitles.Side.Left, ChapterTitles.Side.Center, ChapterTitles.Side.Right })
        {
            var c = BuildTitleBlock(out GameObject root, out RectTransform frame);
            try
            {
                Vector2 block = c.Compose(2, 6, "Four in Ten", 1f, out _, out _, out _);
                c.StartTitleForTest(side, block, withLabel: false);
                float age = 0f;
                bool asAlways = true;
                while (age < ChapterTitles.TotalSeconds - 2f * LabelDt)
                {
                    c.AdvanceForTest(LabelDt);
                    age += LabelDt;
                    if (Mathf.Abs(c.GroupAlpha - ChapterTitles.AlphaAt(age)) > 1e-3f || !Mathf.Approximately(c.TitleRect.localScale.y, 1f) || !c.IsShowing)
                        asAlways = false;
                }
                log.IsTrue(asAlways, $"title only ({side}): fade in, 2.5 s, fade out — at full size, frame for frame what it was");
                AdvanceTitle(c, ref age, ChapterTitles.TotalSeconds + 0.5f);
                log.IsTrue(!c.TitleRect.gameObject.activeSelf && !c.IsShowing && !c.IsLabelShowing, $"title only ({side}): then it is gone, and no label follows");
                for (int i = 0; i < 20; i++) c.AdvanceForTest(0.5f);
                log.IsTrue(!c.TitleRect.gameObject.activeSelf && !c.IsLabelShowing, $"title only ({side}): …ever");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        // With the label on, a title at the centre or the right is the same title, frame for frame, until it has gone.
        foreach (ChapterTitles.Side side in new[] { ChapterTitles.Side.Center, ChapterTitles.Side.Right })
        {
            var c = BuildTitleBlock(out GameObject root, out RectTransform frame);
            try
            {
                Vector2 block = c.Compose(2, 6, "Four in Ten", 1f, out _, out _, out _);
                c.StartTitleForTest(side, block, withLabel: true);
                float age = 0f;
                bool same = true;
                while (age < ChapterTitles.TotalSeconds - 2f * LabelDt)
                {
                    c.AdvanceForTest(LabelDt);
                    age += LabelDt;
                    if (Mathf.Abs(c.GroupAlpha - ChapterTitles.AlphaAt(age)) > 1e-3f || !Mathf.Approximately(c.TitleRect.localScale.y, 1f)) same = false;
                }
                log.IsTrue(same, $"title + label ({side}): the title itself is frame for frame the title of Title mode");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }
    }

    // "It is not an event": what the captions ask (IsShowing) is the title's time and nothing more.
    static void Label_IsNotAnEvent_Engine(Log log)
    {
        foreach (ChapterTitles.Side side in new[] { ChapterTitles.Side.Left, ChapterTitles.Side.Center, ChapterTitles.Side.Right })
        {
            var seconds = new Dictionary<bool, float>();
            foreach (bool withLabel in new[] { false, true })
            {
                var c = BuildTitleBlock(out GameObject root, out RectTransform frame);
                try
                {
                    Vector2 block = c.Compose(2, 6, "Four in Ten", 1f, out _, out _, out _);
                    c.StartTitleForTest(side, block, withLabel);
                    float age = 0f;
                    float showing = AdvanceTitle(c, ref age, 30f);   // half a minute of chapter
                    seconds[withLabel] = showing;
                    if (withLabel)
                        log.IsTrue(c.IsLabelShowing && !c.IsShowing, $"label is no event ({side}): half a minute in, the label is up and nothing counts as showing");
                }
                finally { UnityEngine.Object.DestroyImmediate(root); }
            }
            log.Near(seconds[false], seconds[true], 1.5f * LabelDt,
                $"label is no event ({side}): captions are kept off for {seconds[true]:F2} s with the label, {seconds[false]:F2} s without");
            log.Near(ChapterTitles.TotalSeconds, seconds[true], 2.5f * LabelDt, $"label is no event ({side}): …the title's own 3.05 s");
        }
    }
}
