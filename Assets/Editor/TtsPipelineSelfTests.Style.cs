using System.Collections.Generic;
using MugsTech.Stage;
using MugsTech.Style;
using UnityEditor;
using UnityEngine;

/// <summary>
/// The Video style setting (main menu ▸ Video style: Classic / Hand-drawn).
///
/// The Style_* checks hold the two rules the setting stands on: Classic
/// answers every question with what the code did before the question existed
/// (so every existing video renders the same), and the choice is read from one
/// pref plus one run-only override. All pure — they run offline.
/// </summary>
public static partial class TtsPipelineSelfTests
{
    [MenuItem("MugsTech/Stage/Run Video Style Self-Tests")]
    public static void RunStyle()
    {
        var log = new Log();
        RunStyleGroup(log);
        log.Report();
    }

    static void RunStyleGroup(Log log)
    {
        Style_SettingIsOnePrefAndOneOverride(log);
        Style_WordsParse(log);
        Style_ClassicIsPassThrough(log);
        Style_HandDrawnCuts(log);
        Style_PageDownCuts(log);
        Style_LayersOpenAtOnce(log);
        Style_ClippingLiesOnThePileAtOnce(log);
        Style_Engine_CardsAreWholeOnTheirFrame(log);
    }

    // PlayerPref 0 or absent = Classic, 1 = Hand-drawn; --auto-style wins for
    // its run and is never written back.
    static void Style_SettingIsOnePrefAndOneOverride(Log log)
    {
        log.AreEqual("AutoAvatarGen.VideoStyle", VideoStyle.PrefKey, "the pref's key");
        log.AreEqual(VideoStyleId.Classic, VideoStyle.FromPref(0), "0 (or no pref) is Classic");
        log.AreEqual(VideoStyleId.HandDrawn, VideoStyle.FromPref(1), "1 is Hand-drawn");
        log.AreEqual(VideoStyleId.Classic, VideoStyle.FromPref(2), "a number that is no style is Classic");
        log.AreEqual(VideoStyleId.Classic, VideoStyle.FromPref(-1), "so is a negative one");
        log.AreEqual(0, (int)VideoStyleId.Classic, "Classic is saved as 0");
        log.AreEqual(1, (int)VideoStyleId.HandDrawn, "Hand-drawn is saved as 1");

        log.AreEqual(VideoStyleId.HandDrawn, VideoStyle.Pick(1, null), "no override: the saved choice");
        log.AreEqual(VideoStyleId.Classic, VideoStyle.Pick(0, null), "no override: the saved choice (Classic)");
        log.AreEqual(VideoStyleId.Classic, VideoStyle.Pick(1, VideoStyleId.Classic), "--auto-style classic beats a saved Hand-drawn");
        log.AreEqual(VideoStyleId.HandDrawn, VideoStyle.Pick(0, VideoStyleId.HandDrawn), "--auto-style handdrawn beats a saved Classic");

        log.AreEqual("classic", VideoStyle.Of(VideoStyleId.Classic).Name, "the result JSON's word for Classic");
        log.AreEqual("handdrawn", VideoStyle.Of(VideoStyleId.HandDrawn).Name, "the result JSON's word for Hand-drawn");
        log.AreEqual("Classic", VideoStyle.Classic.Label, "the menu's word for Classic");
        log.AreEqual("Hand-drawn", VideoStyle.HandDrawn.Label, "the menu's word for Hand-drawn");
        log.IsTrue(ReferenceEquals(VideoStyle.Classic, VideoStyle.Of(VideoStyle.FromPref(0))), "one Classic profile");
    }

    static void Style_WordsParse(Log log)
    {
        foreach (string word in new[] { "classic", "Classic", " CLASSIC " })
            log.IsTrue(VideoStyle.TryParse(word, out VideoStyleId id) && id == VideoStyleId.Classic, $"'{word}' is Classic");
        foreach (string word in new[] { "handdrawn", "HandDrawn", "hand-drawn", "hand_drawn", " Hand-Drawn " })
            log.IsTrue(VideoStyle.TryParse(word, out VideoStyleId id) && id == VideoStyleId.HandDrawn, $"'{word}' is Hand-drawn");
        foreach (string word in new[] { null, "", "  ", "paint", "1", "classic2", "hand drawn" })
            log.IsTrue(!VideoStyle.TryParse(word, out _), $"'{word ?? "null"}' is no style: the run fails at setup instead of guessing");
    }

    // Every question, asked of Classic, comes back as what was passed in.
    static void Style_ClassicIsPassThrough(Log log)
    {
        VideoStyleProfile c = VideoStyle.Classic;
        log.IsTrue(c.Animates, "Classic animates");
        foreach (float seconds in new[] { 0f, 0.05f, 0.15f, 0.3f, 0.55f, 0.7f, 1f, 3f })
            log.AreEqual(seconds, c.Motion(seconds), $"Classic keeps a {seconds} s move at {seconds} s");
        log.IsTrue(c.PositionCuts(true), "Classic: a ,Cut cuts");
        log.IsTrue(!c.PositionCuts(false), "Classic: a ,Smooth (or the scene's default) moves");

        // Every switch the systems ask about is where it was before there were styles.
        log.IsTrue(c.PresenterTravels, "Classic: the presenter travels");
        log.IsTrue(c.CameraEases, "Classic: the camera eases");
        log.IsTrue(c.IdleCameraDrift, "Classic: the idle drift may run (its menu switch decides)");
        log.IsTrue(c.IdleSway, "Classic: the idle sway may run");
        log.IsTrue(c.EmotionsAnimate, "Classic: emotion changes animate as the menu and the tag say");
        log.IsTrue(c.CardsAnimate, "Classic: cards animate");
        log.IsTrue(c.MediaAnimates, "Classic: images and clips slide in");
        log.IsTrue(c.MediaPushesIn, "Classic: the push-in may run (its menu switch decides)");
        log.IsTrue(!c.ScrollsInSteps, "Classic: a page scrolls smoothly");
        log.IsTrue(c.PlaysMotionSounds, "Classic: the sounds of a move play");

        // A layer built in Classic has Classic's fades: the default envelope and the
        // one given the constants are the same curve.
        var plain = new BigTextTypography.DimEnvelope(0.8f);
        var given = new BigTextTypography.DimEnvelope(0.8f, BigTextTypography.DimFadeInSeconds, BigTextTypography.DimFadeOutSeconds);
        plain.Open(1f); given.Open(1f);
        bool same = true;
        for (float t = 0.9f; t < 1.6f; t += 0.01f) same &= plain.AlphaAt(t) == given.AlphaAt(t);
        plain.Close(1.6f); given.Close(1.6f);
        for (float t = 1.6f; t < 2.1f; t += 0.01f) same &= plain.AlphaAt(t) == given.AlphaAt(t);
        log.IsTrue(same, "Classic: the dim's fade in and out are the curve they were");

        // A pile left alone is Classic's pile.
        log.IsTrue(new ClippingTypography.Pile().Animated, "Classic: a fresh clipping pile animates");
    }

    static void Style_HandDrawnCuts(Log log)
    {
        VideoStyleProfile h = VideoStyle.HandDrawn;
        log.IsTrue(!h.Animates, "Hand-drawn doesn't animate");
        foreach (float seconds in new[] { 0f, 0.15f, 0.3f, 0.55f, 0.7f, 1f, 3f })
            log.AreEqual(0f, h.Motion(seconds), $"Hand-drawn: a {seconds} s move takes no time");
        log.IsTrue(h.PositionCuts(true), "Hand-drawn: a ,Cut cuts");
        log.IsTrue(h.PositionCuts(false), "Hand-drawn: a ,Smooth cuts too");

        log.IsTrue(!h.PresenterTravels, "Hand-drawn: the presenter doesn't travel");
        log.IsTrue(!h.CameraEases, "Hand-drawn: the camera cuts to its framing");
        log.IsTrue(!h.IdleCameraDrift, "Hand-drawn: no idle camera drift");
        log.IsTrue(!h.IdleSway, "Hand-drawn: no idle sway");
        log.IsTrue(!h.EmotionsAnimate, "Hand-drawn: every emotion change is a cut");
        log.IsTrue(!h.CardsAnimate, "Hand-drawn: cards don't animate");
        log.IsTrue(!h.MediaAnimates, "Hand-drawn: images and clips cut in");
        log.IsTrue(!h.MediaPushesIn, "Hand-drawn: no push-in");
        log.IsTrue(h.ScrollsInSteps, "Hand-drawn: a page goes down in page-down cuts");
        log.IsTrue(!h.PlaysMotionSounds, "Hand-drawn: the sounds of a move are not heard");

        // A cut is never led and nothing waits for it: the arrival planner is
        // asked with Cut = true for every position, so no arrival starts early.
        var cues = new List<PositionCue>
        {
            new PositionCue { Time = 0f, Position = CharacterPosition.Center, Cut = h.PositionCuts(false) },
            new PositionCue { Time = 5f, Position = CharacterPosition.Off, Cut = h.PositionCuts(false) },
            new PositionCue { Time = 9f, Position = CharacterPosition.Left, Cut = h.PositionCuts(false) },
            new PositionCue { Time = 14f, Position = CharacterPosition.PeekRight, Cut = h.PositionCuts(false) },
        };
        ArrivalLead[] leads = ArrivalLeads.Plan(cues, new List<Vector2>());
        bool anyLed = false;
        foreach (ArrivalLead lead in leads) anyLed |= lead.Led;
        log.IsTrue(!anyLed, "Hand-drawn: no arrival starts early (a cut has no length to lead by)");
        var smooth = new List<PositionCue>(cues);
        for (int i = 0; i < smooth.Count; i++) { PositionCue q = smooth[i]; q.Cut = VideoStyle.Classic.PositionCuts(false); smooth[i] = q; }
        bool classicLed = false;
        foreach (ArrivalLead lead in ArrivalLeads.Plan(smooth, new List<Vector2>())) classicLed |= lead.Led;
        log.IsTrue(classicLed, "…while the same script in Classic still leads his return from off stage");
    }

    // A scroll as page-down cuts: same start, same end, jumps of at most 0.8 of a frame.
    static void Style_PageDownCuts(Log log)
    {
        log.AreEqual(0, MediaMotionMath.PageDownSteps(0f), "a page that fits has no jumps");
        log.AreEqual(1, MediaMotionMath.PageDownSteps(0.333f), "a 4:3 capture (a third of a frame below it) is one jump");
        log.AreEqual(1, MediaMotionMath.PageDownSteps(0.8f), "0.8 of a frame is still one jump");
        log.AreEqual(2, MediaMotionMath.PageDownSteps(0.81f), "a little more is two");
        log.AreEqual(4, MediaMotionMath.PageDownSteps(3f), "three frame heights are four jumps");

        foreach (float travel in new[] { 0.333f, 0.8f, 1.5f, 3f, 7.25f })
        {
            int steps = MediaMotionMath.PageDownSteps(travel);
            log.AreEqual(0f, MediaMotionMath.PageDownProgress(0f, travel), $"travel {travel}: it starts on its top");
            log.AreEqual(1f, MediaMotionMath.PageDownProgress(1f, travel), $"travel {travel}: it ends on exactly its bottom");

            float last = 0f, biggest = 0f;
            int jumps = 0;
            bool monotonic = true;
            for (int i = 0; i <= 2000; i++)
            {
                float p = MediaMotionMath.PageDownProgress(i / 2000f, travel);
                if (p < last - 1e-6f) monotonic = false;
                if (p > last + 1e-6f) { jumps++; biggest = Mathf.Max(biggest, (p - last) * travel); }
                last = p;
            }
            log.IsTrue(monotonic, $"travel {travel}: it never goes back up");
            log.AreEqual(steps, jumps, $"travel {travel}: {steps} jump(s)");
            log.IsTrue(biggest <= MediaMotionMath.PageDownStepFrames + 1e-3f,
                $"travel {travel}: no jump brings in more than {MediaMotionMath.PageDownStepFrames} of a frame ({biggest:F3})");
            // Each jump falls halfway through the stretch the smooth scroll spends on it.
            log.AreEqual(0f, MediaMotionMath.PageDownProgress(0.49f / steps, travel), $"travel {travel}: still on the top just before the first jump");
            log.Near(1f / steps, MediaMotionMath.PageDownProgress(0.51f / steps, travel), 1e-5f, $"travel {travel}: one stop down just after it");
        }
        log.AreEqual(0f, MediaMotionMath.PageDownProgress(0.7f, 0f), "a page with nowhere to go stays put");
    }

    // The layer under a full-screen card, with no fades: there on the frame it opens, gone on the frame it closes.
    static void Style_LayersOpenAtOnce(Log log)
    {
        var layer = new BigTextTypography.DimEnvelope(0.83f, 0f, 0f);
        log.AreEqual(0f, layer.AlphaAt(1f), "before it opens: nothing");
        layer.Open(2f);
        log.AreEqual(0.83f, layer.AlphaAt(2f), "open: at its full strength on that very frame");
        log.AreEqual(0.83f, layer.AlphaAt(9f), "…and it holds");
        layer.Close(10f);
        log.AreEqual(0f, layer.AlphaAt(10f), "closed: gone on that very frame");
        log.IsTrue(!float.IsNaN(layer.AlphaAt(2f)) && !float.IsNaN(layer.AlphaAt(10f)), "no division by a zero-length fade");
    }

    // A clipping pile without motion: a sheet lies there on the frame it is
    // added, its own highlight drawn, nothing pushes in — and it still counts
    // as arriving on its beat (the paper sound is the tag's own).
    static void Style_ClippingLiesOnThePileAtOnce(Log log)
    {
        var pile = new ClippingTypography.Pile { Animated = false };
        pile.Add(false, out bool beforeShow);
        log.IsTrue(!beforeShow, "a sheet added before the card shows waits, as always");
        log.IsTrue(pile.Show(), "the card shows: the waiting sheet arrives");
        log.Near(1f, pile.DropProgress(0), 1e-5f, "…and lies on the pile on that frame");
        log.IsTrue(pile.Landed(0), "…landed");
        log.IsTrue(pile.IsInstant(0), "…its own highlight drawn (no sweep)");
        log.AreEqual(1f, pile.BackdropAlpha, "the backdrop is there on that frame");
        pile.Advance(3f);
        log.AreEqual(1f, pile.Scale(0), "three seconds on, nothing has pushed in");

        pile.Add(false, out bool onItsBeat);
        log.IsTrue(onItsBeat, "a later sheet still arrives on its beat (its sound plays)");
        log.Near(1f, pile.DropProgress(1), 1e-5f, "…and lies on the pile on that frame");
        log.AreEqual(1f, pile.Scale(0), "the sheet under it keeps its size");
        log.AreEqual(1f, pile.Scale(1), "…and so does the new one");
    }

    // Cards built and shown in a style without card motion (edit mode, no
    // tweens): each is whole before a single frame has been stepped, and a
    // Hide is over before it returns.
    static void Style_Engine_CardsAreWholeOnTheirFrame(Log log)
    {
        using (VideoStyle.Scoped(VideoStyle.HandDrawn))
        {
            // ---- Compare: both bars full, both values in.
            var fields = new[] { "$6B+", "Binance, 2026", "$1.5B", "Bybit, 2025", "FBI; TRM Labs" };
            var compare = BuildCard<CompareCard>(out GameObject compareRoot);
            try
            {
                compare.Initialize(new ContentCardEvent { cardType = ContentCardType.Compare, fields = fields, primaryText = fields[0] }, null);
                compare.Show();
                log.AreEqual(1f, compare.GetComponent<CanvasGroup>().alpha, "Compare: opaque on the frame it shows");
                float a0 = compare.Bar(0).rectTransform.sizeDelta.x, b0 = compare.Bar(1).rectTransform.sizeDelta.x;
                log.IsTrue(compare.Bar(0).enabled && compare.Bar(1).enabled, "Compare: both bars drawn on the first frame");
                log.Near(1f, compare.ValueText(0).color.a, 1e-4f, "Compare: the first value is in");
                log.Near(1f, compare.ValueText(1).color.a, 1e-4f, "Compare: the second value is in (no 0.25 s wait)");
                for (int f = 0; f < 45; f++) compare.Advance(1f / 30f);
                log.Near(a0, compare.Bar(0).rectTransform.sizeDelta.x, 0.01f, "Compare: bar A had nothing left to grow");
                log.Near(b0, compare.Bar(1).rectTransform.sizeDelta.x, 0.01f, "Compare: bar B had nothing left to grow");
                log.IsTrue(a0 > b0 && b0 > 0f, $"Compare: the bars are in proportion ({a0:F0} px, {b0:F0} px)");

                bool done = false;
                compare.OnHideComplete = () => done = true;
                compare.Hide(fast: false);
                log.IsTrue(done, "Compare: a Hide is over before it returns");
                log.AreEqual(0f, compare.GetComponent<CanvasGroup>().alpha, "Compare: gone on that frame");
                log.IsTrue(compare.IsHiding, "Compare: marked as hiding");
            }
            finally { UnityEngine.Object.DestroyImmediate(compareRoot); }

            // ---- Versus: both panels at rest, the sign at its size, the layer up.
            var versus = BuildCard<VersusCard>(out GameObject versusRoot);
            try
            {
                ((RectTransform)versus.transform.parent).sizeDelta = new Vector2(1920f, 1080f);
                var vf = new[] { "What they said", "Free forever", "What they did", "Paywall in March" };
                versus.Initialize(new ContentCardEvent { cardType = ContentCardType.Versus, fields = vf, versusVs = false, primaryText = vf[1] }, null);
                versus.Show();
                Vector2 p0 = versus.Panel(0).anchoredPosition, p1 = versus.Panel(1).anchoredPosition;
                log.AreEqual(1f, versus.PanelAlpha(0), "Versus: the left panel is there on the first frame");
                log.AreEqual(1f, versus.PanelAlpha(1), "Versus: the right panel too (no 0.15 s wait)");
                log.AreEqual(1f, versus.BadgeAlpha, "Versus: the sign too");
                log.Near(1f, versus.Badge.localScale.x, 1e-4f, "Versus: the sign at its own size (no stamp)");
                versus.Advance(0f);
                log.Near(versus.Dim.Peak, versus.DimAlpha, 1e-4f, "Versus: the layer under it is up on that frame");
                for (int f = 0; f < 45; f++) versus.Advance(1f / 30f);
                log.IsTrue((versus.Panel(0).anchoredPosition - p0).magnitude < 0.01f, "Versus: the left panel never moved");
                log.IsTrue((versus.Panel(1).anchoredPosition - p1).magnitude < 0.01f, "Versus: the right panel never moved");

                bool done = false;
                versus.OnHideComplete = () => done = true;
                versus.Hide(fast: false);
                log.IsTrue(done, "Versus: a Hide is over before it returns");
            }
            finally { UnityEngine.Object.DestroyImmediate(versusRoot); }

            // ---- Graph: the chart drawn, the entrance over, on the first frame.
            var graph = BuildCard<GraphCard>(out GameObject graphRoot);
            try
            {
                ((RectTransform)graph.transform.parent).sizeDelta = new Vector2(1920f, 1080f);
                graph.Initialize(new ContentCardEvent
                {
                    cardType = ContentCardType.Graph, fields = new[] { "Weekly users", "ChatGPT=400M;Gemini=140M;Claude=30M", "Company reports" },
                    graphKind = GraphKind.Bars, primaryText = "Weekly users",
                }, null);
                graph.Show();
                log.AreEqual(1f, graph.ContentAlpha, "Graph: title and labels are in on the first frame");
                log.IsTrue(graph.EntranceDone, "Graph: nothing is left to draw");
                log.IsTrue(!graph.IsFallback, "Graph: the data is read");
                bool all = graph.PointCount > 0;
                var widths = new float[graph.PointCount];
                for (int i = 0; i < graph.PointCount; i++)
                {
                    all &= graph.Bar(i).enabled && graph.Bar(i).rectTransform.sizeDelta.x > 1f;
                    widths[i] = graph.Bar(i).rectTransform.sizeDelta.x;
                }
                log.IsTrue(all, "Graph: every bar is drawn on the first frame (no stagger)");
                for (int f = 0; f < 60; f++) graph.Advance(1f / 30f);
                bool still = true;
                for (int i = 0; i < graph.PointCount; i++) still &= Mathf.Abs(graph.Bar(i).rectTransform.sizeDelta.x - widths[i]) < 0.01f;
                log.IsTrue(still, "Graph: the bars had nothing left to grow");
            }
            finally { UnityEngine.Object.DestroyImmediate(graphRoot); }

            // ---- BigText: every line of one tag at its size on the first frame.
            var big = BuildCard<BigTextCard>(out GameObject bigRoot);
            try
            {
                ((RectTransform)big.transform.parent).sizeDelta = new Vector2(1920f, 1080f);
                big.Initialize(new ContentCardEvent { cardType = ContentCardType.BigText, primaryText = "ONE+TWO+THREE", duration = 4f }, null);
                big.Show();
                Transform lines = big.transform.Find("Lines");
                int active = 0;
                bool whole = true;
                for (int i = 0; i < lines.childCount; i++)
                {
                    Transform line = lines.GetChild(i);
                    if (!line.gameObject.activeSelf) continue;
                    active++;
                    CanvasGroup g = line.GetComponent<CanvasGroup>();
                    whole &= Mathf.Abs(line.localScale.x - 1f) < 1e-4f && (g == null || g.alpha >= 0.999f);
                }
                log.AreEqual(3, active, "BigText: three lines");
                log.IsTrue(whole, "BigText: all three at their size and opaque on the first frame (no punch, no stagger)");
                big.Advance(0f);
                log.Near(big.Dim.Peak, big.DimAlpha, 1e-4f, "BigText: the layer under it is up on that frame");
            }
            finally { UnityEngine.Object.DestroyImmediate(bigRoot); }
        }

        log.IsTrue(ReferenceEquals(VideoStyle.Active, VideoStyle.Classic) || VideoStyle.TakeBegun,
            "the test's style scope is closed again");
    }
}
