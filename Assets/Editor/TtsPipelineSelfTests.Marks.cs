using System;
using System.Collections.Generic;
using System.IO;
using MugsTech.Stage;
using UnityEngine;

// ============================================================================
// Self-tests for marks on a real screenshot.
//
//   {Mark:"phrase"}   with no text card open and a picture that came with a
//                     marks file holding the frame: the phrase's lines are
//                     highlighted on the picture, and a scrolling page goes
//                     to each mark instead of from its top to its bottom.
//
// The rectangles come from <picture>.marks.json (MarkSidecar) — the engine
// never looks for text. Pure: the mapping from the picture's pixels to the
// display under every way a picture is shown (MediaMotionMath), the route
// (PageRoute), the file, the phrases. The display and the card need the engine.
// ============================================================================
public static partial class TtsPipelineSelfTests
{
    static void RunMarksGroup(Log log)
    {
        Marks_MappingUnderEveryWindow(log);
        Marks_WhereThePageStops(log);
        Marks_RouteArrivesInTimeAndNeverHurries(log);
        Marks_RouteInPageDownJumps(log);
        Marks_RouteClockKeepsToTheVoiceSmoothly(log);
        Marks_PhraseMatching(log);
        Marks_SidecarParsing(log);
        Marks_LightOrDark(log);
        Marks_ReadAhead(log);

        try
        {
            Marks_OnTheDisplay_Engine(log);
            Marks_RouteOnTheDisplay_Engine(log);
            Marks_OnABigImage_Engine(log);
        }
        catch (Exception e)
        {
            // Scene objects need the engine — offline harnesses land here.
            log.IsTrue(false, $"marks engine checks threw {e.GetType().Name}: {e.Message}");
        }
    }

    // The lab's own article capture: 2048 × 1536 on a 1920 × 1080 frame.
    const float MarksImageW = 2048f, MarksImageH = 1536f, MarksFrameW = 1920f, MarksFrameH = 1080f;

    static void NearRect(Log log, Rect want, Rect got, float tol, string what)
    {
        log.IsTrue(Mathf.Abs(want.xMin - got.xMin) <= tol && Mathf.Abs(want.yMin - got.yMin) <= tol &&
                   Mathf.Abs(want.width - got.width) <= tol && Mathf.Abs(want.height - got.height) <= tol,
                   $"{what} — expected ({want.xMin:F2}, {want.yMin:F2}, {want.width:F2} × {want.height:F2}), got ({got.xMin:F2}, {got.yMin:F2}, {got.width:F2} × {got.height:F2})");
    }

    // -----------------------------------------------------------------------
    // From the picture's pixels to the display
    // -----------------------------------------------------------------------

    static void Marks_MappingUnderEveryWindow(Log log)
    {
        var headline = new Rect(66f, 597f, 1105f, 44f);
        float k = MarksFrameW / MarksImageW;                         // the page fitted to the frame's width

        // The kept top (a full-frame article before it scrolls): the picture's top-left is the frame's.
        Rect top = MediaMotionMath.CoverUvKeepTop(MarksImageW / MarksImageH, MarksFrameW / MarksFrameH);
        NearRect(log, new Rect(66f * k, 597f * k, 1105f * k, 44f * k),
                 MediaMotionMath.PictureToDisplay(headline, MarksImageW, MarksImageH, top, MarksFrameW, MarksFrameH), 0.01f,
                 "marks map: under the kept top a rectangle is at its own place × the page's scale");

        // The scroll: the same size, moved up by how far the page has gone.
        float share = MediaMotionMath.VisibleShare(MarksFrameW, MarksFrameH, MarksImageW, MarksImageH);
        float travelPx = MediaMotionMath.PageTravelFrames(share) * MarksFrameH;
        log.Near(360f, travelPx, 0.01f, "marks map: (the lab capture travels 360 px)");
        foreach (float progress in new[] { 0f, 0.25f, 0.5f, 1f })
            NearRect(log, new Rect(66f * k, 597f * k - progress * travelPx, 1105f * k, 44f * k),
                     MediaMotionMath.PictureToDisplay(headline, MarksImageW, MarksImageH, MediaMotionMath.ScrollUv(share, progress), MarksFrameW, MarksFrameH), 0.01f,
                     $"marks map: scrolled {progress:P0} of the way, the mark has moved up with the page and kept its size");

        // Cover (a photo wider than the frame): the sides are cropped evenly; the picture's centre is the frame's.
        Rect cover = MediaMotionMath.CoverUv(2000f / 1000f, MarksFrameW / MarksFrameH);
        var middle = new Rect(900f, 450f, 200f, 100f);
        Rect onCover = MediaMotionMath.PictureToDisplay(middle, 2000f, 1000f, cover, MarksFrameW, MarksFrameH);
        NearRect(log, new Rect(960f - 108f, 540f - 54f, 216f, 108f), onCover, 0.01f,
                 "marks map: under a cover crop the picture's middle is the frame's middle, at the frame's height ÷ the picture's");
        log.IsTrue(MediaMotionMath.PictureToDisplay(new Rect(0f, 0f, 20f, 20f), 2000f, 1000f, cover, MarksFrameW, MarksFrameH).xMax < 0f,
                   "marks map: …and what the crop cut off lies outside the display");

        // The push-in: everything grows about the focus; a mark AT the focus stays where it is.
        foreach (float scale in new[] { 1.04f, 1.08f })
        {
            Rect pushed = MediaMotionMath.PushUv(cover, scale, MediaMotionMath.CentreFocus);
            Rect r = MediaMotionMath.PictureToDisplay(middle, 2000f, 1000f, pushed, MarksFrameW, MarksFrameH);
            log.Near(960f, r.center.x, 0.02f, $"marks map: pushed in {scale:F2}×, a mark at the focus keeps its place (x)");
            log.Near(540f, r.center.y, 0.02f, "marks map: …(y)");
            log.Near(216f * scale, r.width, 0.02f, "marks map: …and has grown with the picture");
            Rect off = MediaMotionMath.PictureToDisplay(new Rect(1300f, 450f, 100f, 100f), 2000f, 1000f, pushed, MarksFrameW, MarksFrameH);
            Rect offBefore = MediaMotionMath.PictureToDisplay(new Rect(1300f, 450f, 100f, 100f), 2000f, 1000f, cover, MarksFrameW, MarksFrameH);
            log.Near((offBefore.center.x - 960f) * scale, off.center.x - 960f, 0.05f, "marks map: …one beside the focus has moved away from it by the same factor");
        }

        // An article that isn't taller than the frame: pushed in about the middle of its top edge.
        Rect wideTop = MediaMotionMath.PushUv(MediaMotionMath.CoverUvKeepTop(16f / 9f, 16f / 9f), MediaMotionMath.ArticlePushInMax, MediaMotionMath.ArticleFrameFocus);
        Rect mast = MediaMotionMath.PictureToDisplay(new Rect(900f, 0f, 120f, 40f), 1920f, 1080f, wideTop, MarksFrameW, MarksFrameH);
        log.Near(0f, mast.yMin, 0.02f, "marks map: an article's 2 % push keeps its top edge on the frame's");
        log.Near(960f, mast.center.x, 0.02f, "marks map: …about the middle of that edge");

        // A post shown whole: the display IS the post's own rectangle.
        var bounds = new RectInt(384, 192, 1650, 1317);
        MediaMotionMath.PostLayout whole = MediaMotionMath.LayoutPost(MarksFrameW, MarksFrameH, 2418, 1701, bounds);
        log.IsTrue(!whole.Scrolls, "marks map: (the lab's post is shown whole)");
        NearRect(log, new Rect(0f, 0f, whole.SlotSize.x, whole.SlotSize.y),
                 MediaMotionMath.PictureToDisplay(new Rect(384f, 192f, 1650f, 1317f), 2418f, 1701f, whole.Uv, whole.SlotSize.x, whole.SlotSize.y), 0.02f,
                 "marks map: on a post shown whole, the post's own bounds are the display");
        var sentence = new Rect(960f, 558f, 990f, 71f);
        NearRect(log, new Rect((960f - 384f) * whole.Scale, (558f - 192f) * whole.Scale, 990f * whole.Scale, 71f * whole.Scale),
                 MediaMotionMath.PictureToDisplay(sentence, 2418f, 1701f, whole.Uv, whole.SlotSize.x, whole.SlotSize.y), 0.02f,
                 "marks map: …and a line of it is at its place inside the post × the post's scale");

        // A tall post: a column the frame's height, its window travelling down.
        var tallBounds = new RectInt(384, 192, 1650, 2715);
        MediaMotionMath.PostLayout tall = MediaMotionMath.LayoutPost(MarksFrameW, MarksFrameH, 2418, 3099, tallBounds);
        log.IsTrue(tall.Scrolls, "marks map: (the lab's tall post scrolls)");
        var deep = new Rect(500f, 2000f, 600f, 60f);
        Rect atStart = MediaMotionMath.PictureToDisplay(deep, 2418f, 3099f, MediaMotionMath.PostScrollUv(tall, 0f), tall.SlotSize.x, tall.SlotSize.y);
        Rect atEnd = MediaMotionMath.PictureToDisplay(deep, 2418f, 3099f, MediaMotionMath.PostScrollUv(tall, 1f), tall.SlotSize.x, tall.SlotSize.y);
        log.Near(tall.TravelFrames * MarksFrameH, atStart.yMin - atEnd.yMin, 0.05f, "marks map: a tall post's mark moves up by exactly the post's travel");
        log.Near((500f - 384f) * tall.Scale, atStart.xMin, 0.02f, "marks map: …and keeps its place across the column");
        log.Near(600f * tall.Scale, atEnd.width, 0.02f, "marks map: …and its size");

        // Clipping, and "wholly in view".
        Rect half = MediaMotionMath.ClipToDisplay(new Rect(-50f, 1040f, 200f, 80f), MarksFrameW, MarksFrameH);
        NearRect(log, new Rect(0f, 1040f, 150f, 40f), half, 1e-4f, "marks map: a rectangle over the display's edge is cut at the edge");
        Rect none = MediaMotionMath.ClipToDisplay(new Rect(2000f, 100f, 50f, 50f), MarksFrameW, MarksFrameH);
        log.IsTrue(none.width <= 0f, "marks map: one wholly outside it has no width left");
        log.IsTrue(MediaMotionMath.FullyInView(new Rect(10f, 10f, 100f, 40f), MarksFrameW, MarksFrameH), "marks map: a rectangle inside the display is in view");
        log.IsTrue(!MediaMotionMath.FullyInView(new Rect(10f, 1050f, 100f, 40f), MarksFrameW, MarksFrameH), "marks map: one that hangs over the bottom edge is not");
        log.IsTrue(!MediaMotionMath.FullyInView(new Rect(10f, -30f, 100f, 40f), MarksFrameW, MarksFrameH), "marks map: …nor over the top edge");
        log.IsTrue(MediaMotionMath.FullyInView(new Rect(-0.5f, 0f, 100f, 40f), MarksFrameW, MarksFrameH), "marks map: (half a pixel is not hanging over)");
        log.IsTrue(MediaMotionMath.PictureToDisplay(headline, 0f, 0f, top, MarksFrameW, MarksFrameH).width == 0f, "marks map: a picture with no size maps to nothing");
    }

    static void Marks_WhereThePageStops(Log log)
    {
        float share = MediaMotionMath.VisibleShare(MarksFrameW, MarksFrameH, MarksImageW, MarksImageH);
        float travel = MediaMotionMath.PageTravelFrames(share);
        Rect uvTop = MediaMotionMath.ScrollUv(share, 0f);

        // The lab's three marks: the headline, the paragraph's second sentence, the sidebar's title.
        float headline = MediaMotionMath.PageOffsetOf(641f, MarksImageH, uvTop);
        log.Near(641f * (MarksFrameW / MarksImageW) / MarksFrameH, headline, 1e-4f, "marks stop: a row's place down the page, in frame heights");
        float stop1 = MediaMotionMath.RouteStopFor(headline, travel);
        log.Near(168.9f, stop1 * MarksFrameH, 0.2f, "marks stop: the page goes 169 px down for the headline");
        // …which puts it 40 % of the way down the frame.
        Rect at = MediaMotionMath.PictureToDisplay(new Rect(66f, 597f, 1105f, 88f), MarksImageW, MarksImageH,
                                                   MediaMotionMath.ScrollUv(share, stop1 / travel), MarksFrameW, MarksFrameH);
        log.Near(MediaMotionMath.MarkRestsAt * MarksFrameH, at.center.y, 0.5f, "marks stop: …where its lines sit 40 % of the way down the frame");

        float stop2 = MediaMotionMath.RouteStopFor(MediaMotionMath.PageOffsetOf(898f, MarksImageH, uvTop), travel);
        log.Near(travel, stop2, 1e-5f, "marks stop: a mark lower than the page can bring to 40 % stops it on its bottom");
        float stop3 = MediaMotionMath.RouteStopFor(MediaMotionMath.PageOffsetOf(1335f, MarksImageH, uvTop), travel);
        log.Near(travel, stop3, 1e-5f, "marks stop: …and so does one lower still");
        log.Near(0f, MediaMotionMath.RouteStopFor(MediaMotionMath.PageOffsetOf(95f, MarksImageH, uvTop), travel), 1e-6f,
                 "marks stop: a mark near the top leaves the page on its top");
        log.Near(0f, MediaMotionMath.RouteStopFor(2f, 0f), 1e-6f, "marks stop: a page that can't scroll has one stop");

        // A tall post measures the same way from the window it starts on.
        MediaMotionMath.PostLayout tall = MediaMotionMath.LayoutPost(MarksFrameW, MarksFrameH, 2418, 3099, new RectInt(384, 192, 1650, 2715));
        float row = 1800f;
        float stop = MediaMotionMath.RouteStopFor(MediaMotionMath.PageOffsetOf(row, 3099f, tall.Uv), tall.TravelFrames);
        Rect line = MediaMotionMath.PictureToDisplay(new Rect(500f, row - 30f, 600f, 60f), 2418f, 3099f,
                                                     MediaMotionMath.PostScrollUv(tall, stop / tall.TravelFrames), tall.SlotSize.x, tall.SlotSize.y);
        log.Near(MediaMotionMath.MarkRestsAt * MarksFrameH, line.center.y, 0.5f, "marks stop: a tall post's mark is brought to 40 % of the frame too");
    }

    // -----------------------------------------------------------------------
    // The route
    // -----------------------------------------------------------------------

    static List<PageRoute.Stop> Stops(params float[] timeThenOffset)
    {
        var stops = new List<PageRoute.Stop>();
        for (int i = 0; i + 1 < timeThenOffset.Length; i += 2)
            stops.Add(new PageRoute.Stop { Time = timeThenOffset[i], Offset = timeThenOffset[i + 1] });
        return stops;
    }

    // Walks a route frame by frame: it never jumps, never passes its top speed, never leaves the page.
    static void RouteIsCalm(Log log, PageRoute route, string what, bool paged = false)
    {
        const float dt = 1f / 60f;
        float end = route.EndTime + 2f, worst = 0f, low = float.MaxValue, high = float.MinValue;
        float before = paged ? route.PositionPaged(0f) : route.Position(0f);
        for (float t = dt; t <= end; t += dt)
        {
            float p = paged ? route.PositionPaged(t) : route.Position(t);
            worst = Mathf.Max(worst, Mathf.Abs(p - before) / dt);
            low = Mathf.Min(low, p);
            high = Mathf.Max(high, p);
            before = p;
        }
        if (!paged)
            log.IsTrue(worst <= PageRoute.MaxPerSecond * 1.01f,
                       $"{what}: never faster than twice the calm rate, and so never a jump (fastest {worst * 1080f:F0} px/s of {PageRoute.MaxPerSecond * 1080f:F0})");
        log.IsTrue(low >= -1e-5f && high <= route.Travel + 1e-5f, $"{what}: never past the page's top or bottom ({low:F4} … {high:F4} of {route.Travel:F4})");
    }

    static void Marks_RouteArrivesInTimeAndNeverHurries(Log log)
    {
        log.Near(2f * MediaMotionMath.HeldScrollPerSecond, PageRoute.MaxPerSecond, 1e-6f, "route: its top speed is twice the page's calm rate");
        log.Near(0.5f / PageRoute.CalmPerSecond + PageRoute.RampSeconds, PageRoute.Duration(0.5f, PageRoute.CalmPerSecond), 1e-4f,
                 "route: a leg takes its distance ÷ its speed, plus one ramp (it eases up and down)");
        log.IsTrue(PageRoute.Duration(0.01f, PageRoute.CalmPerSecond) < 2f * PageRoute.RampSeconds, "route: a short leg never reaches its speed and takes less than two ramps");
        log.Near(0f, PageRoute.Duration(0f, PageRoute.CalmPerSecond), 1e-6f, "route: no distance, no time");

        // Time to spare: calm, as late as that allows, after a rest on its top.
        PageRoute easy = PageRoute.Plan(2f, Stops(20f, 0.5f, 45f, 1.5f));
        log.AreEqual(2, easy.Legs.Count, "route: two marks apart on the page are two legs");
        foreach (PageRoute.Leg l in easy.Legs)
        {
            log.Near(PageRoute.CalmPerSecond, l.Peak, 1e-5f, "route: with time to spare a leg goes at the calm rate");
            log.Near(l.WordTime - PageRoute.LeadSeconds, l.Arrive, 1e-3f, "route: …and is there 0.3 s before its word — no earlier, so the page rests first");
            log.Near(0f, l.LateSeconds, 1e-4f, "route: …in time");
        }
        log.Near(0f, easy.Position(PageRoute.TopRestSeconds), 1e-6f, "route: it rests on its top first");
        log.Near(0.5f, easy.Position(20f - PageRoute.LeadSeconds), 1e-4f, "route: at 0.3 s before the first word the page is at the first mark");
        log.Near(0.5f, easy.Position(20f + PageRoute.DwellSeconds), 1e-4f, "route: it stays there while the line is read");
        log.Near(1.5f, easy.Position(45f - PageRoute.LeadSeconds), 1e-4f, "route: …and is at the second mark 0.3 s before its word");
        log.Near(1.5f, easy.Position(1000f), 1e-5f, "route: after the last mark it rests (it never goes on to the bottom)");
        log.Near(1.5f, easy.EndOffset, 1e-6f, "route: …there");
        log.IsTrue(easy.TravelsAfter(30f) && !easy.TravelsAfter(45f), "route: it knows when its travelling is over");
        RouteIsCalm(log, easy, "route (time to spare)");

        // Not enough time at the calm rate, enough at up to twice it: it speeds up — and no more than it must.
        PageRoute brisk = PageRoute.Plan(2f, Stops(8f, 0.5f));
        log.AreEqual(1, brisk.Legs.Count, "route: (one mark)");
        log.IsTrue(brisk.Legs[0].Peak > PageRoute.CalmPerSecond + 1e-4f && brisk.Legs[0].Peak < PageRoute.MaxPerSecond - 1e-4f,
                   $"route: with less time it goes faster than calm, slower than its top speed ({brisk.Legs[0].Peak * 1080f:F0} px/s)");
        log.Near(PageRoute.TopRestSeconds, brisk.Legs[0].Depart, 1e-3f, "route: …keeping its rest on the top");
        log.Near(8f - PageRoute.LeadSeconds, brisk.Legs[0].Arrive, 1e-2f, "route: …and is there 0.3 s before the word");
        RouteIsCalm(log, brisk, "route (brisk)");

        // Too far for the time even at top speed: it leaves at once, goes at top speed — and is late, not faster.
        PageRoute tight = PageRoute.Plan(2f, Stops(3f, 0.3f));
        log.Near(PageRoute.MaxPerSecond, tight.Legs[0].Peak, 1e-6f, "route: a mark too far to reach in time is travelled to at top speed, no faster");
        log.Near(0f, tight.Legs[0].Depart, 1e-5f, "route: …leaving as the page appears (no rest on the top)");
        float need = 0.3f / PageRoute.MaxPerSecond + PageRoute.RampSeconds;
        log.Near(need - (3f - PageRoute.LeadSeconds), tight.Legs[0].LateSeconds, 1e-3f, "route: …and it says by how much it is late");
        log.Near(tight.Legs[0].LateSeconds, tight.WorstLate, 1e-6f, "route: (the route's worst is that leg's)");
        RouteIsCalm(log, tight, "route (too far)");

        // The second mark is too far from the first for the time between their words: the page LEAVES EARLIER —
        // it is at the first mark sooner than that mark alone would ask.
        PageRoute early = PageRoute.Plan(2f, Stops(10f, 0.1f, 12f, 1.0f));
        log.AreEqual(2, early.Legs.Count, "route: (two legs)");
        float second = 0.9f / PageRoute.MaxPerSecond + PageRoute.RampSeconds;
        log.IsTrue(early.Legs[0].Arrive <= 12f - PageRoute.LeadSeconds - second + 1e-3f,
                   $"route: a far second mark makes the page reach the first one early (at {early.Legs[0].Arrive:F2} s, its word is at 10 s)");
        log.Near(0f, early.Legs[0].LateSeconds, 1e-4f, "route: …the first is in time");
        log.Near(0f, early.Legs[1].LateSeconds, 1e-3f, "route: …and so is the second");
        log.IsTrue(early.Legs[1].Depart >= early.Legs[0].Arrive - 1e-5f, "route: a leg never leaves before the one before it has arrived");
        log.Near(1.0f, early.Position(12f - PageRoute.LeadSeconds), 1e-3f, "route: it is at the second mark 0.3 s before its word");
        RouteIsCalm(log, early, "route (leaves earlier)");

        // A later mark higher up the page: it goes back up.
        PageRoute back = PageRoute.Plan(2f, Stops(15f, 1.2f, 40f, 0.2f));
        log.IsTrue(back.Legs.Count == 2 && back.Legs[1].To < back.Legs[1].From, "route: a mark above the last one takes the page back up");
        log.Near(0.2f, back.Position(40f - PageRoute.LeadSeconds), 1e-4f, "route: …to it, in time");
        RouteIsCalm(log, back, "route (back up)");

        // Two marks the page shows from the same stop; a stop past the page's end; no marks at all.
        PageRoute same = PageRoute.Plan(1f / 3f, Stops(10f, 1f / 3f, 14f, 1f / 3f));
        log.AreEqual(1, same.Legs.Count, "route: two marks at the same stop are one leg");
        PageRoute past = PageRoute.Plan(0.5f, Stops(30f, 7f));
        log.Near(0.5f, past.EndOffset, 1e-6f, "route: a stop past the page's bottom is its bottom");
        RouteIsCalm(log, past, "route (clamped)");
        PageRoute none = PageRoute.Plan(1f, Stops());
        log.IsTrue(none.Legs.Count == 0 && none.Position(50f) == 0f && !none.TravelsAfter(0f), "route: with no marks the page has no route");
        PageRoute still = PageRoute.Plan(0f, Stops(5f, 0.2f));
        log.AreEqual(0, still.Legs.Count, "route: a page that can't scroll has none either");

        // The lab's article: the headline's word comes 1.5 s in — too soon for a page that needs 2.1 s to get
        // there — then the page has time to go to its bottom calmly; the third mark is at the same stop.
        float travel = 1f / 3f;
        PageRoute lab = PageRoute.Plan(travel, Stops(1.5f, 168.9f / 1080f, 7.5f, travel, 12f, travel));
        log.AreEqual(2, lab.Legs.Count, "route (lab): the headline, then the bottom — the third mark needs no move");
        log.IsTrue(lab.Legs[0].LateSeconds > 0.5f && lab.Legs[0].Peak >= PageRoute.MaxPerSecond - 1e-6f, "route (lab): the first leg is late and at top speed");
        log.Near(0f, lab.Legs[1].LateSeconds, 1e-4f, "route (lab): the second is in time");
        log.Near(PageRoute.CalmPerSecond, lab.Legs[1].Peak, 1e-5f, "route (lab): …at the calm rate");
        RouteIsCalm(log, lab, "route (lab)");
        log.IsTrue(lab.Describe(1080f).Contains("AFTER its word"), "route (lab): the log line says which leg is late");
    }

    static void Marks_RouteInPageDownJumps(Log log)
    {
        // A leg shorter than a page-down step is one jump, halfway through the stretch the smooth leg takes.
        PageRoute oneJump = PageRoute.Plan(2f, Stops(20f, 0.5f));
        PageRoute.Leg leg = oneJump.Legs[0];
        float mid = 0.5f * (leg.Depart + leg.Arrive);
        log.Near(0f, oneJump.PositionPaged(mid - 0.2f), 1e-6f, "route paged: before the middle of a short leg the page is still where it was");
        log.Near(0.5f, oneJump.PositionPaged(mid + 0.2f), 1e-6f, "route paged: after it, it is at the mark — one jump");
        log.IsTrue(oneJump.PositionPaged(20f - PageRoute.LeadSeconds) == 0.5f, "route paged: so it is there no later than the smooth route");

        // A long leg goes in several jumps of at most 0.8 of a frame.
        PageRoute far = PageRoute.Plan(3f, Stops(60f, 2.0f));
        var seen = new List<float>();
        for (float t = 0f; t <= far.EndTime + 1f; t += 1f / 60f)
        {
            float p = far.PositionPaged(t);
            if (seen.Count == 0 || Mathf.Abs(seen[seen.Count - 1] - p) > 1e-6f) seen.Add(p);
        }
        log.AreEqual(MediaMotionMath.PageDownSteps(2.0f) + 1, seen.Count, "route paged: a 2-frame leg stands on its start and on three stops");
        for (int i = 1; i < seen.Count; i++)
            log.IsTrue(seen[i] - seen[i - 1] <= MediaMotionMath.PageDownStepFrames + 1e-4f, "route paged: no jump brings in more than 0.8 of a frame");
        log.Near(2.0f, seen[seen.Count - 1], 1e-5f, "route paged: it ends exactly on the mark");
        RouteIsCalm(log, far, "route paged", paged: true);
    }

    // The route's clock runs on the frames and only leans toward the voice's, whose time moves in
    // audio-buffer steps: read directly, the page went down in steps of 2 to 7 px a frame (the first take).
    static void Marks_RouteClockKeepsToTheVoiceSmoothly(Log log)
    {
        const float dt = 1f / 30f, buffer = 1024f / 48000f;
        float clock = 0f, least = float.MaxValue, most = 0f, worstGap = 0f;
        for (int frame = 1; frame <= 30 * 60; frame++)
        {
            float real = frame * dt;
            float voice = Mathf.Floor(real / buffer) * buffer;        // what an AudioSource reports: the last buffer's start
            float next = PageRoute.FollowVoice(clock, dt, voice);
            least = Mathf.Min(least, next - clock);
            most = Mathf.Max(most, next - clock);
            clock = next;
            if (frame > 90) worstGap = Mathf.Max(worstGap, Mathf.Abs(clock - real));
        }
        log.IsTrue(least > dt * 0.97f && most < dt * 1.03f,
                   $"route clock: against a voice clock that moves in 21 ms steps, every frame's step is within 3 % of a frame ({least / dt:P1} … {most / dt:P1})");
        log.IsTrue(worstGap < 0.03f, $"route clock: …and it stays within 30 ms of the voice over a minute (worst {worstGap * 1000f:F0} ms)");

        // No voice running (a self-test, the narration over): the frames alone.
        log.Near(1f + dt, PageRoute.FollowVoice(1f, dt, float.NaN), 1e-6f, "route clock: with no voice it is the frame clock");
        log.Near(1f, PageRoute.FollowVoice(1f, -0.5f, 3f), 1e-6f, "route clock: it never runs backwards");

        // The voice is suddenly 0.3 s ahead (the picture took frames the voice didn't wait for): it catches
        // up at a fifth faster at most — the page speeds up a little, it never jumps.
        clock = 5f;
        float t = 5.3f, fastest = 0f;
        int frames = 0;
        while (Mathf.Abs(t - clock) > 0.02f && frames < 600)
        {
            float next = PageRoute.FollowVoice(clock, dt, t);
            fastest = Mathf.Max(fastest, (next - clock) / dt);
            clock = next;
            t += dt;
            frames++;
        }
        log.IsTrue(frames < 600 && fastest <= 1f + PageRoute.FollowMost + 1e-4f,
                   $"route clock: a 0.3 s gap is closed in {frames * dt:F1} s, never more than {PageRoute.FollowMost:P0} faster than the frames (fastest {fastest:F2}×)");
    }

    // -----------------------------------------------------------------------
    // The marks file
    // -----------------------------------------------------------------------

    const string GoodSidecar =
        "{\n  \"version\": 1,\n  \"image\": { \"width\": 1440, \"height\": 3120 },\n  \"marks\": [\n" +
        "    { \"text\": \"The target was forty percent of device buyers, tracked per employee.\",\n" +
        "      \"rects\": [[96, 1410, 1180, 44], [96, 1458, 620, 44]] },\n" +
        "    { \"text\": \"Apple said \\u201cit\\u2019s a gift\\u201d — twice.\", \"rects\": [[96, 2000.5, 400, 44]] },\n" +
        "    { \"text\": \"The target was missed.\", \"rects\": [[96, 2400, 300, 44]] }\n  ]\n}\n";

    static void Marks_PhraseMatching(Log log)
    {
        log.AreEqual("the target was forty percent", MarkSidecar.Normalise("  The   TARGET was\tforty percent \n"),
                     "marks phrase: compared without case, runs of spaces (of any kind) as one, nothing at the ends");
        log.AreEqual("\"it's a gift\"", MarkSidecar.Normalise("“It’s a gift”"), "marks phrase: curly quotes are straight ones");
        log.AreEqual("", MarkSidecar.Normalise(null), "marks phrase: (nothing is nothing)");

        MarkSidecar side = MarkSidecar.Parse(GoodSidecar, out string problem);
        log.IsTrue(side != null && problem == null, $"marks phrase: (the file reads: {problem})");
        if (side == null) return;
        log.AreEqual(0, side.Find("forty percent of device buyers"), "marks phrase: a phrase finds the mark whose text contains it");
        log.AreEqual(0, side.Find("FORTY  percent"), "marks phrase: …whatever its case and spacing");
        log.AreEqual(0, side.Find("The target was"), "marks phrase: the FIRST mark that contains it wins");
        log.AreEqual(2, side.Find("target was missed"), "marks phrase: a longer phrase finds the later one");
        log.AreEqual(1, side.Find("\"it's a gift\""), "marks phrase: straight quotes in the script find curly ones in the file");
        log.AreEqual(1, side.Find("“it’s a gift”"), "marks phrase: …and curly ones do too");
        log.AreEqual(-1, side.Find("sixty percent"), "marks phrase: a phrase no mark contains finds nothing");
        log.AreEqual(-1, side.Find("   "), "marks phrase: an empty phrase finds nothing");
    }

    static void Marks_SidecarParsing(Log log)
    {
        MarkSidecar side = MarkSidecar.Parse(GoodSidecar, out string problem);
        log.IsTrue(side != null, $"marks file: the brief's example reads ({problem})");
        if (side != null)
        {
            log.IsTrue(side.Width == 1440 && side.Height == 3120, "marks file: the size its rectangles were measured on");
            log.AreEqual(3, side.Marks.Count, "marks file: its marks");
            log.AreEqual(2, side.Marks[0].Rects.Length, "marks file: one rectangle per line of text");
            log.IsTrue(side.Marks[0].Rects[1] == new Rect(96f, 1458f, 620f, 44f), "marks file: [x, y, width, height]");
            log.Near(2000.5f, side.Marks[1].Rects[0].y, 1e-3f, "marks file: (a number may have a fraction)");
            log.IsTrue(side.Marks[1].Text.Contains("“it’s"), "marks file: \\u escapes are read");
            log.IsTrue(!side.Marks[0].Dark, "marks file: (light until the picture says otherwise)");

            // A picture of another size scales them.
            Rect[] half = side.RectsOn(0, 720f, 1560f);
            log.IsTrue(half[0] == new Rect(48f, 705f, 590f, 22f), "marks file: a picture half the size has them at half");
            Rect[] same = side.RectsOn(0, 1440f, 3120f);
            log.IsTrue(same[1] == side.Marks[0].Rects[1], "marks file: the measured size has them as written");
            log.AreEqual(0, side.RectsOn(9, 1440f, 3120f).Length, "marks file: (no such mark: no rectangles)");
            log.Near(0.5f * (1410f + 1502f), MarkSidecar.CentreY(same), 1e-3f, "marks file: a mark's row is halfway down its lines");
        }

        log.AreEqual(Path.Combine("media", "Images", "article_x.marks.json"), MarkSidecar.PathFor(Path.Combine("media", "Images", "article_x.png")),
                     "marks file: it lies beside its picture, <name>.marks.json");
        log.AreEqual("a.b.marks.json", MarkSidecar.PathFor("a.b.jpeg"), "marks file: (only the picture's extension goes)");

        // What doesn't read: null and a reason — one warning, no marks.
        var bad = new (string json, string why)[]
        {
            ("", "an empty file"),
            ("not json", "text that isn't JSON"),
            ("[1, 2]", "a list, not an object"),
            ("{ \"image\": { \"width\": 10, \"height\": 10 }, \"marks\": [] }", "no version"),
            ("{ \"version\": 2, \"image\": { \"width\": 10, \"height\": 10 }, \"marks\": [] }", "a version this build doesn't know"),
            ("{ \"version\": 1, \"marks\": [] }", "no image size"),
            ("{ \"version\": 1, \"image\": { \"width\": 0, \"height\": 10 }, \"marks\": [] }", "an image with no width"),
            ("{ \"version\": 1, \"image\": { \"width\": 10, \"height\": 10 } }", "no marks list"),
            ("{ \"version\": 1, \"image\": { \"width\": 10, \"height\": 10 }, \"marks\": [ { \"rects\": [[1, 2, 3, 4]] } ] }", "a mark without its text"),
            ("{ \"version\": 1, \"image\": { \"width\": 10, \"height\": 10 }, \"marks\": [ { \"text\": \"a\" } ] }", "a mark without rectangles"),
            ("{ \"version\": 1, \"image\": { \"width\": 10, \"height\": 10 }, \"marks\": [ { \"text\": \"a\", \"rects\": [] } ] }", "a mark with none"),
            ("{ \"version\": 1, \"image\": { \"width\": 10, \"height\": 10 }, \"marks\": [ { \"text\": \"a\", \"rects\": [[1, 2, 3]] } ] }", "a rectangle of three numbers"),
            ("{ \"version\": 1, \"image\": { \"width\": 10, \"height\": 10 }, \"marks\": [ { \"text\": \"a\", \"rects\": [[1, 2, 0, 4]] } ] }", "a rectangle with no width"),
            ("{ \"version\": 1, \"image\": { \"width\": 10, \"height\": 10 }, \"marks\": [ { \"text\": \"a\", \"rects\": [[1, 2, \"3\", 4]] } ] }", "a rectangle with a word in it"),
            ("{ \"version\": 1, \"image\": { \"width\": 10, \"height\": 10 }, \"marks\": [] } trailing", "text after the closing brace"),
            ("{ \"version\": 1, \"image\": { \"width\": 10, \"height\": 10 }, \"marks\": [", "a file that ends too soon"),
        };
        foreach (var (json, why) in bad)
        {
            MarkSidecar none = MarkSidecar.Parse(json, out string reason);
            log.IsTrue(none == null && !string.IsNullOrEmpty(reason), $"marks file: {why} doesn't read, and says why ({reason})");
        }
        MarkSidecar empty = MarkSidecar.Parse("{ \"version\": 1, \"image\": { \"width\": 10, \"height\": 10 }, \"marks\": [], \"madeBy\": \"hand\" }", out string ok);
        log.IsTrue(empty != null && empty.Marks.Count == 0 && ok == null, "marks file: no marks, and a field this build doesn't know, still read");
    }

    static void Marks_LightOrDark(Log log)
    {
        // A white page 40 × 30 with a dark bar across rows 10–14 FROM THE TOP (pixels are stored from the bottom).
        const int w = 40, h = 30;
        var px = new Color32[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int fromTop = h - 1 - y;
                px[y * w + x] = fromTop >= 10 && fromTop < 15 ? new Color32(100, 0, 0, 255) : new Color32(255, 255, 255, 255);
            }
        float onBar = MarkSidecar.Brightness(px, w, h, new[] { new Rect(4f, 10f, 30f, 5f) });
        float onPage = MarkSidecar.Brightness(px, w, h, new[] { new Rect(4f, 20f, 30f, 5f) });
        log.IsTrue(onBar < MarkSidecar.DarkBelow, $"marks look: a mark on the dark bar is on a dark part of the picture (brightness {onBar:F2})");
        log.IsTrue(onPage > 0.95f, $"marks look: a mark on the white page is not ({onPage:F2})");
        log.Near(1f, MarkSidecar.Brightness(px, w, h, new[] { new Rect(100f, 100f, 5f, 5f) }), 1e-6f, "marks look: a rectangle outside the picture reads as light");
        log.Near(1f, MarkSidecar.Brightness(null, w, h, new[] { new Rect(0f, 0f, 5f, 5f) }), 1e-6f, "marks look: …and so does a picture that can't be read");

        // The dark page's band: 22.5 % on the sheet; in a project that blends in linear space, the alpha that gives that band.
        log.Near(0.225f, PictureMarkLook.DarkBandAlpha(0.80f, 1f, linearBlending: false), 1e-4f, "marks look: on a dark page the band is the highlighter at 28 % of its strength");
        float linear = PictureMarkLook.DarkBandAlpha(0.80f, 1f, linearBlending: true);
        log.Near(PictureMarkLook.GammaToLinear(0.225f), linear, 1e-6f, "marks look: …turned into linear space where the project blends there");
        log.IsTrue(linear > 0.03f && linear < 0.06f, $"marks look: …a much smaller number ({linear:F4})");
        log.IsTrue(PictureMarkLook.DarkBandAlpha(0.80f, DocumentTypography.EarlierMarkAlpha, false) < 0.1f, "marks look: an earlier mark's band is fainter");
        log.Near(1f, PictureMarkLook.GammaToLinear(1f), 1e-5f, "marks look: (white is white in both spaces)");
        log.Near(0.2140f, PictureMarkLook.GammaToLinear(0.5f), 1e-3f, "marks look: (mid grey is 21 %)");
    }

    // -----------------------------------------------------------------------
    // The marks written for a picture, read ahead
    // -----------------------------------------------------------------------

    static ContentCardEvent MarkAt(float t, string phrase, int order) =>
        new ContentCardEvent { triggerTime = t, isMark = true, primaryText = phrase, cardType = ContentCardType.Document, sourceIndex = order };

    static void Marks_ReadAhead(Log log)
    {
        var picture = new ContentCardEvent { triggerTime = 10f, cardType = ContentCardType.BigImage, primaryText = "page", duration = 30f, sourceIndex = 5 };
        var timeline = new List<ContentCardEvent>
        {
            MarkAt(4f, "before the picture", 1),
            picture,
            MarkAt(18f, "second", 20),
            MarkAt(12f, "first", 10),
            new ContentCardEvent { triggerTime = 14f, cardType = ContentCardType.Stat, dismissesCard = true, sourceIndex = 12 },
            new ContentCardEvent { triggerTime = 15f, cardType = ContentCardType.BigMedia, strikesLogo = true, primaryText = "x", sourceIndex = 13 },
            MarkAt(25f, "third", 30),
            new ContentCardEvent { triggerTime = 30f, cardType = ContentCardType.Document, primaryText = "a card", duration = 5f, sourceIndex = 40 },
            MarkAt(32f, "for the card", 50),
            MarkAt(60f, "after the picture", 60),
        };

        List<ContentCardEvent> ahead = ContentZoneController.MarksAhead(timeline, 10f, 40f, picture);
        log.AreEqual(3, ahead.Count, "marks ahead: the marks written while the picture is up, before the next card opens");
        log.IsTrue(ahead.Count == 3 && ahead[0].primaryText == "first" && ahead[1].primaryText == "second" && ahead[2].primaryText == "third",
                   "marks ahead: …in the order they are spoken (an End and a logo strike between them are not cards opening)");
        log.AreEqual(3, ContentZoneController.MarksAhead(timeline, 10f, 40f, null).Count,
                     "marks ahead: (a tag AT the start is not one that opens after it)");
        log.AreEqual(2, ContentZoneController.MarksAhead(timeline, 10f, 20f, picture).Count, "marks ahead: a picture that ends sooner has fewer");
        log.AreEqual(1, ContentZoneController.MarksAhead(timeline, 0f, 100f, null).Count,
                     "marks ahead: a card that opens ends the marks — asked from 0 s, only the one before the {BigImage}'s own tag");
        log.AreEqual(4, ContentZoneController.MarksAhead(timeline, 0f, 100f, picture).Count,
                     "marks ahead: …unless that card IS the picture: then up to the next card");
        log.AreEqual(0, ContentZoneController.MarksAhead(null, 0f, 10f, null).Count, "marks ahead: (no timeline, no marks)");

        // …and the stops they make: each mark of the file once, in order; phrases it doesn't have are left out.
        MarkSidecar side = MarkSidecar.Parse(
            "{ \"version\": 1, \"image\": { \"width\": 2048, \"height\": 1536 }, \"marks\": [" +
            " { \"text\": \"The first line.\", \"rects\": [[66, 597, 1105, 88]] }," +
            " { \"text\": \"The second line, lower.\", \"rects\": [[66, 858, 1100, 80]] }," +
            " { \"text\": \"A third one.\", \"rects\": [[1495, 1300, 487, 70]] } ] }", out _);
        float share = MediaMotionMath.VisibleShare(MarksFrameW, MarksFrameH, MarksImageW, MarksImageH);
        float travel = MediaMotionMath.PageTravelFrames(share);
        var written = new List<ContentCardEvent>
        {
            MarkAt(12f, "the FIRST line", 1), MarkAt(14f, "not on this page", 2), MarkAt(18f, "second line", 3),
            MarkAt(20f, "The first line.", 4), MarkAt(25f, "a third", 5),
        };
        List<PageRoute.Stop> stops = MediaPresentationSystem.RouteStops(side, written, 10f, MarksImageW, MarksImageH, MediaMotionMath.ScrollUv(share, 0f), travel);
        log.AreEqual(3, stops.Count, "marks ahead: one stop per mark of the file — a phrase it doesn't have, and a repeat, make none");
        if (stops.Count == 3)
        {
            log.Near(2f, stops[0].Time, 1e-5f, "marks ahead: a stop's time is counted from when the picture appeared");
            log.Near(168.9f / 1080f, stops[0].Offset, 2e-4f, "marks ahead: …and its place is where the page stops for that mark");
            log.Near(travel, stops[1].Offset, 1e-5f, "marks ahead: (the second is on the page's bottom)");
            log.Near(15f, stops[2].Time, 1e-5f, "marks ahead: (the third comes 15 s in)");
        }
        var many = new List<ContentCardEvent>();
        var sb = new System.Text.StringBuilder("{ \"version\": 1, \"image\": { \"width\": 100, \"height\": 800 }, \"marks\": [");
        for (int i = 0; i < 7; i++)
        {
            sb.Append(i == 0 ? "" : ",").Append($" {{ \"text\": \"line number {i} here\", \"rects\": [[10, {100 * i + 20}, 60, 20]] }}");
            many.Add(MarkAt(5f + i, $"number {i} here", i));
        }
        MarkSidecar seven = MarkSidecar.Parse(sb.Append(" ] }").ToString(), out _);
        log.AreEqual(MarkSidecar.MaxMarksShown, MediaPresentationSystem.RouteStops(seven, many, 0f, 100f, 800f, new Rect(0f, 0.75f, 1f, 0.25f), 3f).Count,
                     "marks ahead: a picture takes five marks, so its route has five stops at most");
        log.AreEqual(0, MediaPresentationSystem.RouteStops(null, many, 0f, 100f, 800f, new Rect(0f, 0f, 1f, 1f), 3f).Count, "marks ahead: (no file, no stops)");
    }

    // -----------------------------------------------------------------------
    // Engine: the media slot
    // -----------------------------------------------------------------------

    // A 4:3 page, 720 × 540, light, with a dark bar across rows 200–240 from the top.
    static Texture2D MarksPage(List<Texture2D> made)
    {
        const int w = 720, h = 540;
        var t = new Texture2D(w, h, TextureFormat.RGBA32, false);
        var px = new Color32[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int fromTop = h - 1 - y;
                px[y * w + x] = fromTop >= 200 && fromTop < 240 ? new Color32(110, 0, 0, 255) : new Color32(250, 250, 250, 255);
            }
        t.SetPixels32(px);
        t.Apply(false);
        made.Add(t);
        return t;
    }

    // Its marks file, measured on a capture twice that size (1440 × 1080).
    const string MarksPageSidecar =
        "{ \"version\": 1, \"image\": { \"width\": 1440, \"height\": 1080 }, \"marks\": [" +
        " { \"text\": \"The first line, near the top.\", \"rects\": [[100, 120, 900, 40]] }," +
        " { \"text\": \"The headline on its dark bar\", \"rects\": [[100, 410, 700, 60]] }," +
        " { \"text\": \"A sentence in the middle of the page that runs on.\", \"rects\": [[400, 600, 800, 40], [100, 644, 500, 40]] }," +
        " { \"text\": \"Near the bottom of the page.\", \"rects\": [[100, 980, 600, 40]] }," +
        " { \"text\": \"Another line.\", \"rects\": [[100, 700, 300, 40]] }," +
        " { \"text\": \"One more line.\", \"rects\": [[100, 760, 300, 40]] }," +
        " { \"text\": \"The seventh and last.\", \"rects\": [[100, 820, 300, 40]] } ] }";

    // A page twice as tall (720 × 1080): at the frame's width it is 2.67 frames high, so its route has room.
    static Texture2D MarksTallPage(List<Texture2D> made)
    {
        const int w = 720, h = 1080;
        var t = new Texture2D(w, h, TextureFormat.RGBA32, false);
        var px = new Color32[w * h];
        for (int i = 0; i < px.Length; i++) px[i] = new Color32(250, 250, 250, 255);
        t.SetPixels32(px);
        t.Apply(false);
        made.Add(t);
        return t;
    }

    // Its marks file, measured on 1440 × 2160.
    const string MarksTallSidecar =
        "{ \"version\": 1, \"image\": { \"width\": 1440, \"height\": 2160 }, \"marks\": [" +
        " { \"text\": \"The first line, near the top.\", \"rects\": [[100, 120, 900, 40]] }," +
        " { \"text\": \"A sentence in the middle of the page that runs on.\", \"rects\": [[400, 900, 800, 40], [100, 944, 500, 40]] }," +
        " { \"text\": \"Near the bottom of the page.\", \"rects\": [[100, 2000, 600, 40]] } ] }";

    sealed class MarksRig
    {
        public StageRig Rig;
        public UnityEngine.UI.RawImage Display;
        public RectTransform DisplayRt;
        public List<Texture2D> Made = new List<Texture2D>();
        public string Folder;

        public PictureMarkLayer Layer => Rig.Get<PictureMarkLayer>("mediaMarks");

        public void Show(string name, Texture2D tex, bool held = true, float seconds = 0f, bool cut = false, bool scroll = false)
        {
            Display.texture = tex;
            Rig.Set("mediaHandoverPending", true);   // (a run's cut: no entry tween to wait for)
            Rig.Call("ShowDisplayOnStage", new MediaMarkerData { mediaType = MediaType.IMAGE, mediaName = name, displayDuration = seconds, holdsOpen = held, scroll = scroll, cut = cut }, false);
            Rig.Set("isShowingMedia", true);
        }

        public void Step(float dt) => Rig.Call("StepMediaMotion", dt);

        public bool Mark(string phrase, float t, out string hint)
        {
            object[] args = { phrase, t, null };
            bool taken = (bool)typeof(MediaPresentationSystem).GetMethod("MarkPicture").Invoke(Rig.Mps, args);
            hint = (string)args[2];
            return taken;
        }

        // Writes <name>.marks.json into a scratch folder and has the system read it, as PreloadImage does.
        public void GiveMarks(string name, Texture2D tex, string json)
        {
            File.WriteAllText(Path.Combine(Folder, name + MarkSidecar.Suffix), json);
            Rig.Call("NotePreloadedMarks", name, Path.Combine(Folder, name + ".png"), tex);
        }

        public Rect Mapped(Rect measuredOn1440, Texture2D tex) =>
            MediaMotionMath.PictureToDisplay(new Rect(measuredOn1440.x * 0.5f, measuredOn1440.y * 0.5f, measuredOn1440.width * 0.5f, measuredOn1440.height * 0.5f),
                                             tex.width, tex.height, Display.uvRect, DisplayRt.rect.width, DisplayRt.rect.height);

        public void Dispose()
        {
            foreach (Texture2D t in Made) UnityEngine.Object.DestroyImmediate(t);
            UnityEngine.Object.DestroyImmediate(Rig.Root);
            try { if (Folder != null && Directory.Exists(Folder)) Directory.Delete(Folder, true); } catch (IOException) { }
        }
    }

    static MarksRig BuildMarksRig()
    {
        var m = new MarksRig { Rig = BuildStageRig() };
        var frame = new GameObject("MediaFrame", typeof(RectTransform));   // (a plain 1920 × 1080 rect: a root Canvas would size itself to the screen)
        frame.transform.SetParent(m.Rig.Root.transform, false);
        ((RectTransform)frame.transform).sizeDelta = new Vector2(1920f, 1080f);
        var displayGo = new GameObject("MediaDisplay", typeof(RectTransform), typeof(UnityEngine.UI.RawImage));
        displayGo.transform.SetParent(frame.transform, false);
        m.Display = displayGo.GetComponent<UnityEngine.UI.RawImage>();
        m.DisplayRt = m.Display.rectTransform;
        m.DisplayRt.anchorMin = m.DisplayRt.anchorMax = new Vector2(0.25f, 0.5f);   // the authored side slot
        m.DisplayRt.sizeDelta = new Vector2(800f, 640f);
        m.Rig.Mps.mediaDisplay = m.Display;
        m.Rig.Set("mediaDisplayBaseSize", m.DisplayRt.sizeDelta);
        m.Rig.Set("mediaDisplayBaseAnchorMin", m.DisplayRt.anchorMin);
        m.Rig.Set("mediaDisplayBaseAnchorMax", m.DisplayRt.anchorMax);
        m.Rig.Set("mediaDisplayBasePivot", m.DisplayRt.pivot);
        m.Rig.Set("mediaDisplayBaseAnchoredPos", m.DisplayRt.anchoredPosition);
        m.Folder = Path.Combine(Path.GetTempPath(), "aag_marks_selftest_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(m.Folder);
        return m;
    }

    static void Marks_OnTheDisplay_Engine(Log log)
    {
        MarksRig m = BuildMarksRig();
        bool savedPush = StagePrefs.PushIn;
        PictureMarkLog.Reset();
        try
        {
            StagePrefs.PushIn = true;
            m.Rig.Call("MoveToPosition", CharacterPosition.Off, (bool?)true);   // the stage is wide
            Texture2D page = MarksPage(m.Made);

            // The file is read before the take; light or dark is measured under each mark.
            List<string> read = WarningsFrom(() => m.GiveMarks("article_selftest_marked", page, MarksPageSidecar));
            log.AreEqual(0, read.Count, "marks rig: a good marks file reads without a warning");
            log.IsTrue(m.Rig.Mps.TryGetMarks("article_selftest_marked", out MarkSidecar side) && side.Marks.Count == 7, "marks rig: the picture has its marks");
            log.IsTrue(side != null && !side.Marks[0].Dark && side.Marks[1].Dark && !side.Marks[2].Dark,
                       "marks rig: the mark on the dark bar is a dark one, the others are light — measured from the picture");
            List<string> badRead = WarningsFrom(() => m.GiveMarks("article_selftest_bad", page, "{ \"version\": 1, \"marks\": 3 }"));
            log.AreEqual(1, badRead.Count, "marks rig: a file that doesn't read is ONE warning");
            log.IsTrue(!m.Rig.Mps.TryGetMarks("article_selftest_bad", out _), "marks rig: …and that picture has no marks");
            log.IsTrue(!m.Rig.Mps.TryGetMarks("article_selftest_plain", out _), "marks rig: a picture with no file beside it has none (and nothing is said)");

            // No picture up at all: the caller says what it always said.
            log.IsTrue(!m.Mark("first line", 0.5f, out string noHint) && noHint == null, "marks rig: with no picture up, a {Mark} is not taken (the old warning follows)");

            // A picture WITHOUT a marks file: exactly as before, and a {Mark} is not taken.
            m.Show("article_selftest_plain", page);
            log.IsTrue(m.Layer == null, "marks rig: a picture with no marks file makes no layer at all");
            log.IsTrue(!m.Mark("first line", 1f, out string hint) && hint != null && hint.Contains("article_selftest_plain.marks.json"),
                       "marks rig: …a {Mark} on it is not taken, and the hint names the file that is missing");
            m.Step(4f);
            Rect plainUv = m.Display.uvRect;

            // The same page WITH its file, and no mark written for it: it scrolls on its own clock, as ever.
            m.Show("article_selftest_marked", page);
            log.IsTrue(m.Layer != null && m.Layer.HasSidecar && m.Layer.transform.parent == m.DisplayRt, "marks rig: a picture with a marks file gets its layer, a child of the display");
            log.IsTrue(m.Rig.Get<PageRoute>("mediaRoute") == null, "marks rig: with no mark written for it, the page has no route");
            m.Step(4f);
            log.IsTrue(m.Display.uvRect == plainUv, "marks rig: …and is exactly as far down after 4 s as the same page without a file");

            // A mark: taken, drawn where the mapping says, and it rides the scroll.
            m.Show("article_selftest_marked", page);
            List<string> w = WarningsFrom(() => log.IsTrue(m.Mark("the first line", 2f, out _), "marks rig: a {Mark} on a picture with a marks file is taken"));
            log.AreEqual(0, w.Count, "marks rig: …without a warning");
            log.AreEqual(1, m.Layer.Count, "marks rig: the picture carries one mark");
            log.IsTrue(!m.Layer.IsWaiting(0), "marks rig: its lines are in view, so it lands on its word");
            m.Step(0.5f);
            var first = new Rect(100f, 120f, 900f, 40f);
            log.IsTrue(m.Layer.TryGetBand(0, 0, out Rect band), "marks rig: its band is drawn");
            NearRect(log, m.Mapped(first, page), band, 0.05f, "marks rig: …on its line (the file's rectangle, scaled to the picture and mapped to the display)");
            log.IsTrue(!m.Layer.IsDark(0), "marks rig: a light page: the filled band");
            log.Near(DocumentTypography.Marker.a, m.Layer.BandColour(0).a, 1e-3f, "marks rig: …at the highlighter's own strength");
            Rect before = band;
            m.Step(2f);                                   // the page has left its top and scrolled on
            log.IsTrue(m.Layer.TryGetBand(0, 0, out band), "marks rig: (the line is still in view 2.5 s in)");
            NearRect(log, m.Mapped(first, page), band, 0.05f, "marks rig: after the page has scrolled, the band is still on its line");
            log.IsTrue(band.yMin < before.yMin - 20f, $"marks rig: …which has moved up the frame ({before.yMin:F0} → {band.yMin:F0})");
            m.Step(60f);                                  // …to its bottom: that line has left the frame
            log.IsTrue(m.Mapped(first, page).yMax < 0f && !m.Layer.TryGetBand(0, 0, out _), "marks rig: a line that has scrolled off the top is not drawn past the picture's edge");

            // A sweep: the band grows along its line; a second mark fades the first to its pale tint.
            m.Show("article_selftest_marked", page);
            m.Mark("first line", 1f, out _);
            m.Step(0.1f);
            log.IsTrue(m.Layer.TryGetBand(0, 0, out band) && band.width < m.Mapped(first, page).width - 5f, "marks rig: 0.1 s in, the band is still sweeping along its line");
            m.Step(0.3f);
            log.IsTrue(m.Layer.TryGetBand(0, 0, out band) && Mathf.Abs(band.width - m.Mapped(first, page).width) < 0.05f, "marks rig: after 0.3 s it covers the line");
            m.Mark("headline on its dark bar", 2f, out _);
            m.Step(0.5f);
            log.IsTrue(m.Layer.IsDark(1), "marks rig: the mark on the dark bar is drawn the dark page's way");
            log.Near(DocumentTypography.Marker.a * DocumentTypography.EarlierMarkAlpha, m.Layer.BandColour(0).a, 1e-3f, "marks rig: the earlier mark has faded to its pale tint, and stays");
            log.IsTrue(m.Layer.BandColour(1).a < 0.3f, "marks rig: the dark page's band is a faint one (its underline carries it)");

            // The limits.
            List<string> notThere = WarningsFrom(() => log.IsTrue(m.Mark("words the page doesn't have", 3f, out _), "marks rig: (a phrase the file doesn't have is still this picture's to refuse)"));
            log.IsTrue(notThere.Count == 1 && notThere[0].Contains("isn't in article_selftest_marked.marks.json"), "marks rig: a phrase that isn't in the file is ignored with a warning");
            List<string> again = WarningsFrom(() => m.Mark("THE FIRST LINE", 3.5f, out _));
            log.IsTrue(again.Count == 1 && again[0].Contains("already marked"), "marks rig: the same line again is ignored with a warning");
            m.Mark("a sentence in the middle", 4f, out _);
            m.Mark("another line", 5f, out _);
            m.Mark("one more line", 6f, out _);
            log.AreEqual(MarkSidecar.MaxMarksShown, m.Layer.Count, "marks rig: (five marks are on the picture)");
            List<string> sixth = WarningsFrom(() => m.Mark("the seventh and last", 7f, out _));
            log.IsTrue(sixth.Count == 1 && sixth[0].Contains("at most 5") && m.Layer.Count == MarkSidecar.MaxMarksShown, "marks rig: a sixth is ignored with a warning");
            m.Step(1f);
            log.IsTrue(m.Layer.TryGetBand(2, 1, out Rect secondLine) && m.Layer.TryGetBand(2, 0, out Rect firstLine) && secondLine.yMin > firstLine.yMin,
                       "marks rig: a phrase over two lines has a band on each");

            // The log for the result JSON: the marks that were taken, on time.
            log.IsTrue(PictureMarkLog.Entries.Count >= 5, "marks rig: every picture mark is in the take's log");
            PictureMarkLog.Entry e0 = PictureMarkLog.Entries[0];
            log.IsTrue(e0.Picture == "article_selftest_marked" && e0.Phrase == "the first line" && e0.Shown && e0.WaitedSeconds < 0.02f && Mathf.Abs(e0.Time - 2f) < 1e-4f,
                       "marks rig: …with its time, its phrase as written, its picture, and no wait");

            // When the picture goes, its marks go.
            m.Rig.Call("ResetMediaSlot");
            log.IsTrue(!m.Layer.HasSidecar && m.Layer.Count == 0, "marks rig: the marks go with their picture");

            // A picture written ",Cut": a mark is whole on its frame, as on a cut card.
            m.Show("article_selftest_marked", page, cut: true);
            m.Mark("first line", 1f, out _);
            log.IsTrue(m.Layer.TryGetBand(0, 0, out band) && Mathf.Abs(band.width - m.Mapped(first, page).width) < 0.05f,
                       "marks rig: on a picture written ,Cut the band covers its line on the tag's own frame");
            m.Mark("a sentence in the middle", 1.5f, out _);
            log.Near(DocumentTypography.Marker.a * DocumentTypography.EarlierMarkAlpha, m.Layer.BandColour(0).a, 1e-3f, "marks rig: …and the earlier one is at its pale tint at once");

            // In the side slot a picture is too small to read: refused, with a warning — and nothing drawn.
            m.Rig.Call("ResetMediaSlot");
            m.Rig.Set("currentPosition", CharacterPosition.Left);
            m.Show("article_selftest_marked", page, held: false, seconds: 4f);
            log.IsTrue(!m.Rig.Get<bool>("mediaIsFullFrame"), "marks rig: (with Mugs at a side, the picture is in the side slot)");
            List<string> small = WarningsFrom(() => log.IsTrue(m.Mark("first line", 1f, out _), "marks rig: a {Mark} on a side picture is this picture's to refuse"));
            log.IsTrue(small.Count == 1 && small[0].Contains("side slot"), "marks rig: …with a warning that says why");
            log.IsTrue(m.Layer.Count == 0, "marks rig: …and nothing is drawn");
            m.Rig.Call("ResetMediaSlot");
            m.Rig.Set("currentPosition", CharacterPosition.Off);

            // A post shown whole: the layer is a child of the display, so it grows with the post's push.
            Texture2D post = new Texture2D(1209, 602, TextureFormat.RGBA32, false);
            post.SetPixels32(CutoutPixels(1209, 602, 192, 96, 825, 410));
            post.Apply(false);
            m.Made.Add(post);
            m.GiveMarks("x_post_selftest_marked", post, "{ \"version\": 1, \"image\": { \"width\": 1209, \"height\": 602 }, \"marks\": [ { \"text\": \"A line of the post.\", \"rects\": [[250, 200, 500, 40]] } ] }");
            m.Show("x_post_selftest_marked", post, held: false, seconds: 5f);
            m.Mark("a line of the post", 1f, out _);
            m.Step(5f);
            log.IsTrue(m.DisplayRt.localScale.x > 1.02f, "marks rig: (a whole post has grown 3 %)");
            log.IsTrue(m.Layer.TryGetBand(0, 0, out band), "marks rig: its mark is drawn");
            NearRect(log, MediaMotionMath.PictureToDisplay(new Rect(250f, 200f, 500f, 40f), 1209f, 602f, m.Display.uvRect, m.DisplayRt.rect.width, m.DisplayRt.rect.height), band, 0.05f,
                     "marks rig: …at its place in the display's own units — the display's scale carries it, as it carries the post");
        }
        finally
        {
            StagePrefs.PushIn = savedPush;
            MediaDisplayShadow.CutoutShownWhole = null;
            PictureMarkLog.Reset();
            m.Dispose();
        }
    }

    static void Marks_RouteOnTheDisplay_Engine(Log log)
    {
        MarksRig m = BuildMarksRig();
        PictureMarkLog.Reset();
        try
        {
            m.Rig.Call("MoveToPosition", CharacterPosition.Off, (bool?)true);
            Texture2D page = MarksTallPage(m.Made);
            m.GiveMarks("article_selftest_route", page, MarksTallSidecar);
            m.Rig.Mps.TryGetMarks("article_selftest_route", out MarkSidecar side);
            float share = MediaMotionMath.VisibleShare(1920f, 1080f, page.width, page.height);
            float travel = MediaMotionMath.PageTravelFrames(share);
            float StopOf(int mark) => MediaMotionMath.RouteStopFor(
                MediaMotionMath.PageOffsetOf(MarkSidecar.CentreY(side.RectsOn(mark, page.width, page.height)), page.height, MediaMotionMath.ScrollUv(share, 0f)), travel);
            // (the window's top edge, in uv, when the page is `stop` frame heights down)
            float TopAt(float stop) => 1f - stop * share;

            // The marks written for it, on the card timeline: the middle sentence at 12 s, the bottom line at 30 s.
            var cards = m.Rig.Root.AddComponent<ContentZoneController>();
            var voice = m.Rig.Root.AddComponent<AudioSource>();
            cards.SetTimeline(new List<ContentCardEvent> { MarkAt(12f, "a sentence in the middle", 1), MarkAt(30f, "near the bottom of the page", 2) }, voice);
            m.Rig.Mps.contentZoneController = cards;
            m.Rig.Set("voiceAudio", voice);

            float now = 0f;
            void To(float t) { m.Step(t - now); now = t; }

            m.Show("article_selftest_route", page);
            PageRoute route = m.Rig.Get<PageRoute>("mediaRoute");
            log.IsTrue(route != null && route.Legs.Count == 2, "route rig: marks are written for the page, so it has a route — two legs");
            if (route == null) return;
            log.Near(StopOf(1), route.Legs[0].To, 1e-4f, "route rig: the first stop is where the middle sentence sits 40 % down the frame");
            log.Near(travel, route.Legs[1].To, 1e-4f, "route rig: the second is the page's bottom (its last line can't come higher)");
            log.Near(0f, route.WorstLate, 1e-3f, "route rig: both are reached in time");

            // 0.3 s before the mark's word the page is at its stop — not where its own clock would have it.
            To(12f - PageRoute.LeadSeconds);
            log.Near(TopAt(StopOf(1)), m.Display.uvRect.yMax, 1e-3f, "route rig: 0.3 s before the mark's word, the page is at its stop");
            var sentenceTop = new Rect(400f, 900f, 800f, 40f);
            var sentence = new Rect(100f, 900f, 1100f, 84f);
            log.Near(MediaMotionMath.MarkRestsAt * 1080f, m.Mapped(sentence, page).center.y, 1.5f, "route rig: …with the sentence's lines 40 % of the way down the frame");

            // Fired on its word: in view, so it lands at once.
            To(12f);
            log.IsTrue(m.Mark("a sentence in the middle", 12f, out _) && !m.Layer.IsWaiting(0), "route rig: the mark lands on its word");
            To(12.5f);
            log.IsTrue(m.Layer.TryGetBand(0, 0, out Rect band), "route rig: its band is drawn");
            NearRect(log, m.Mapped(sentenceTop, page), band, 0.05f, "route rig: …on its first line");
            Rect rested = band;

            // The page moves on toward the bottom line: the mark rides it.
            To(17f);
            log.IsTrue(m.Layer.TryGetBand(0, 0, out band) && band.yMin < rested.yMin - 20f, "route rig: when the page moves on, the mark moves up the frame with it");
            NearRect(log, m.Mapped(sentenceTop, page), band, 0.05f, "route rig: …still on its line");
            To(30f - PageRoute.LeadSeconds);
            log.Near(0f, m.Display.uvRect.yMin, 1e-3f, "route rig: 0.3 s before the second mark's word the page is on its bottom");
            To(130f);
            log.Near(0f, m.Display.uvRect.yMin, 1e-3f, "route rig: after its last mark the page rests");

            // One mark, in the middle: the page goes there and STAYS — it does not go on to its bottom.
            cards.SetTimeline(new List<ContentCardEvent> { MarkAt(12f, "a sentence in the middle", 1) }, voice);
            m.Show("article_selftest_route", page);
            now = 0f;
            To(200f);
            log.Near(TopAt(StopOf(1)), m.Display.uvRect.yMax, 1e-3f, "route rig: a page with one mark in its middle rests there, long after its own scroll would have ended");

            // A mark fired BEFORE its lines are in view waits for the page to bring them in — it never lands off screen.
            cards.SetTimeline(new List<ContentCardEvent> { MarkAt(3f, "near the bottom of the page", 1) }, voice);
            m.Show("article_selftest_route", page);
            now = 0f;
            route = m.Rig.Get<PageRoute>("mediaRoute");
            log.IsTrue(route != null && route.WorstLate > 0.5f, "route rig: (a bottom line 3 s in can't be reached in time: the route is late)");
            To(3f);
            var bottom = new Rect(100f, 2000f, 600f, 40f);
            log.IsTrue(m.Mapped(bottom, page).yMax > 1080f, "route rig: (on the mark's word its line is still below the frame)");
            log.IsTrue(m.Mark("near the bottom", 3f, out _) && m.Layer.IsWaiting(0), "route rig: the mark is taken, and waits");
            log.IsTrue(!m.Layer.TryGetBand(0, 0, out _), "route rig: …nothing is drawn yet");
            float waited = 0f;
            for (int i = 0; i < 900 && m.Layer.IsWaiting(0); i++) { m.Step(1f / 30f); waited += 1f / 30f; }
            log.IsTrue(!m.Layer.IsWaiting(0), "route rig: it lands once the page has brought its line in");
            Rect line = m.Mapped(bottom, page);
            log.IsTrue(line.yMax <= 1080f + 1f && line.yMax > 1080f - 12f, $"route rig: …on the frame the line is wholly in view (its foot at {line.yMax:F1} of 1080)");
            PictureMarkLog.Entry e = PictureMarkLog.Entries[PictureMarkLog.Entries.Count - 1];
            log.IsTrue(e.Shown && Mathf.Abs(e.WaitedSeconds - waited) < 0.05f && e.WaitedSeconds > 1f, $"route rig: the log says how long it waited ({e.WaitedSeconds:F2} s)");

            // In page-down jumps (a picture written ,Cut): the same route, in jumps.
            cards.SetTimeline(new List<ContentCardEvent> { MarkAt(12f, "a sentence in the middle", 1) }, voice);
            m.Show("article_selftest_route", page, cut: true);
            var stood = new List<float>();
            for (float t = 0f; t < 13f; t += 1f / 30f)
            {
                m.Step(1f / 30f);
                float y = m.Display.uvRect.yMax;
                if (stood.Count == 0 || Mathf.Abs(stood[stood.Count - 1] - y) > 1e-5f) stood.Add(y);
            }
            log.AreEqual(2, stood.Count, "route rig: a cut picture goes to its mark in one page-down jump (it stands on two places)");
            log.Near(TopAt(StopOf(1)), m.Display.uvRect.yMax, 1e-3f, "route rig: …and stands on the mark's stop");

            // The picture goes while a mark still waits: it says so, and the log has it as not shown.
            cards.SetTimeline(new List<ContentCardEvent> { MarkAt(2f, "near the bottom of the page", 1) }, voice);
            m.Show("article_selftest_route", page);
            m.Step(2f);
            m.Mark("near the bottom", 2f, out _);
            List<string> gone = WarningsFrom(() => m.Rig.Call("ResetMediaSlot"));
            log.IsTrue(gone.Count == 1 && gone[0].Contains("never shown"), "route rig: a mark whose picture goes before its lines are in view says so");
            log.IsTrue(!PictureMarkLog.Entries[PictureMarkLog.Entries.Count - 1].Shown, "route rig: …and is in the log as not shown");
        }
        finally
        {
            MediaDisplayShadow.CutoutShownWhole = null;
            PictureMarkLog.Reset();
            m.Dispose();
        }
    }

    static Rect TryBand(PictureMarkLayer layer, int mark, int line) => layer.TryGetBand(mark, line, out Rect r) ? r : new Rect(0f, 0f, 0f, 0f);

    // -----------------------------------------------------------------------
    // Engine: a {BigImage}
    // -----------------------------------------------------------------------

    static void Marks_OnABigImage_Engine(Log log)
    {
        MarksRig m = BuildMarksRig();
        PictureMarkLog.Reset();
        GameObject root = null;
        try
        {
            Texture2D page = MarksTallPage(m.Made);
            m.GiveMarks("article_selftest_big", page, MarksTallSidecar);
            // The card loads its image through the system's pre-take cache.
            m.Rig.Get<Dictionary<string, Texture2D>>("preloadedImages")["article_selftest_big"] = page;

            var cards = m.Rig.Root.AddComponent<ContentZoneController>();
            var opening = new ContentCardEvent { cardType = ContentCardType.BigImage, primaryText = "article_selftest_big", duration = 40f, scroll = true, triggerTime = 5f, sourceIndex = 0 };
            cards.SetTimeline(new List<ContentCardEvent> { opening, MarkAt(20f, "a sentence in the middle", 1) }, null);
            m.Rig.Mps.contentZoneController = cards;

            root = new GameObject("BigImageMarksSelfTest", typeof(RectTransform), typeof(Canvas));
            var frame = new GameObject("Frame", typeof(RectTransform)).GetComponent<RectTransform>();
            frame.SetParent(root.transform, false);
            frame.anchorMin = frame.anchorMax = new Vector2(0.5f, 0.5f);
            frame.sizeDelta = new Vector2(1920f, 1080f);
            var go = new GameObject("BigImageCard", typeof(RectTransform), typeof(CanvasGroup));
            go.transform.SetParent(frame, false);
            var card = go.AddComponent<BigImageCard>();
            card.EnsureBuilt();
            card.Initialize(opening, null);
            log.IsTrue(card.Marks != null && card.Marks.HasSidecar, "BigImage marks: an image that came with a marks file gets its layer");
            card.Advance(0f);
            log.IsTrue(card.IsScrolling && card.Route != null && card.Route.Legs.Count == 1, "BigImage marks: a ,Scroll page with a mark written for it has a route");
            if (card.Route == null) return;

            // 0.3 s before the mark's word (15 s after the card's own tag), the page is at its stop.
            var raw = card.GetComponentInChildren<UnityEngine.UI.RawImage>(true);
            Rect box = raw.rectTransform.rect;
            var line = new Rect(200f, 450f, 400f, 20f);        // the sentence's first line, in the loaded picture's pixels
            Rect Line() => MediaMotionMath.PictureToDisplay(line, page.width, page.height, card.UvRect, box.width, box.height);
            card.Advance(15f - PageRoute.LeadSeconds);
            Rect at = Line();
            log.IsTrue(at.yMin >= 0f && at.yMax <= box.height + 0.5f, "BigImage marks: 0.3 s before its word the marked line is in view");
            log.Near(MediaMotionMath.MarkRestsAt * box.height, at.yMax, 8f, "BigImage marks: …40 % of the way down the image's box");
            log.IsTrue(card.MarkPicture("a sentence in the middle", 20f, out _), "BigImage marks: a {Mark} is taken by the card's picture");
            card.Advance(0.5f);
            log.IsTrue(card.Marks.TryGetBand(0, 0, out Rect band), "BigImage marks: its band is drawn");
            NearRect(log, Line(), band, 0.05f, "BigImage marks: …on its line, inside the card's own image box");

            // After its mark the page rests: it does not run on to its bottom over the card's time.
            Rect uvAtMark = card.UvRect;
            card.Advance(60f);
            log.IsTrue(card.UvRect == uvAtMark && card.UvRect.yMin > 0.05f, "BigImage marks: after its mark the page rests there (its own scroll would be on the bottom by now)");

            List<string> w = WarningsFrom(() => log.IsTrue(card.MarkPicture("words it doesn't have", 21f, out _), "BigImage marks: (a phrase the file doesn't have is the card's to refuse)"));
            log.IsTrue(w.Count == 1 && w[0].Contains("isn't in article_selftest_big.marks.json"), "BigImage marks: …with the same warning as on the media slot");

            // The same page with NO mark written for it scrolls over its time, as it always did.
            cards.SetTimeline(new List<ContentCardEvent> { opening }, null);
            var go2 = new GameObject("BigImageCardUnmarked", typeof(RectTransform), typeof(CanvasGroup));
            go2.transform.SetParent(frame, false);
            var unmarked = go2.AddComponent<BigImageCard>();
            unmarked.EnsureBuilt();
            unmarked.Initialize(opening, null);
            unmarked.Advance(0f);
            log.IsTrue(unmarked.IsScrolling && unmarked.Route == null, "BigImage marks: with no mark written for it the page has no route");
            unmarked.Advance(40.1f);
            log.Near(0f, unmarked.UvRect.yMin, 1e-3f, "BigImage marks: …and reaches its bottom as its time is up, as before");

            // A {BigImage} whose image has no file: not taken, and the hint says why.
            var plainGo = new GameObject("BigImageCardPlain", typeof(RectTransform), typeof(CanvasGroup));
            plainGo.transform.SetParent(frame, false);
            var plain = plainGo.AddComponent<BigImageCard>();
            plain.EnsureBuilt();
            plain.Initialize(new ContentCardEvent { cardType = ContentCardType.BigImage, primaryText = "no_such_image", duration = 8f }, null);
            log.IsTrue(plain.Marks == null && !plain.MarkPicture("anything", 1f, out string hint) && hint != null && hint.Contains("no_such_image.marks.json"),
                       "BigImage marks: an image with no marks file takes no {Mark}, and says which file is missing");
        }
        finally
        {
            if (root != null) UnityEngine.Object.DestroyImmediate(root);
            PictureMarkLog.Reset();
            m.Dispose();
        }
    }
}
