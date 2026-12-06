using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using MugsTech.Stage;
using MugsTech.Tts;
using UnityEngine;

// ============================================================================
// Self-tests for the pointer.
//
//   {Point:"phrase"}        an arrow at that sentence of the picture's marks file
//   {Point:62,40}           an arrow at 62 % across, 40 % down the picture
//   {Point:62,40,Circle}    a ring there instead (also with a phrase)
//   {Point:End}             takes it away
//
// One at a time, on the picture or clip that is up; it goes with its picture.
// Pure: the tag (both stampers agree on these stamps — the Python side is
// checked by running its _stamp_marker on the same table), where the arrow
// goes and its outline (PointerMath), the route. The display needs the engine.
// ============================================================================
public static partial class TtsPipelineSelfTests
{
    static void RunPointGroup(Log log)
    {
        Point_TagParsing(log);
        Point_TagIsKnownStampedAndUnstamped(log);
        Point_TagOnlyAcceptsIt(log);
        Point_WhereTheArrowGoes(log);
        Point_TipUnderEachMapping(log);
        Point_Outlines(log);
        Point_JoinsTheRoute(log);

        try
        {
            Point_OnThePicture_Engine(log);
            Point_OnAPageAndABigImage_Engine(log);
        }
        catch (Exception e)
        {
            // Scene objects need the engine — offline harnesses land here.
            log.IsTrue(false, $"point engine checks threw {e.GetType().Name}: {e.Message}");
        }
    }

    // (as written, as stamped at T=1.234)
    static readonly (string tag, string stamped)[] PointTags =
    {
        (@"{Point:""almost all of the display faults""}",
         @"{Point:""almost all of the display faults"",T=1.234}"),
        (@"{Point:""a phrase, with a comma"",Circle}",
         @"{Point:""a phrase, with a comma"",Circle,T=1.234}"),
        (@"{Point:62,40}",
         @"{Point:62,40,T=1.234}"),
        (@"{Point:62.5,40.25,Circle}",
         @"{Point:62.5,40.25,Circle,T=1.234}"),
        (@"{Point:End}",
         @"{Point:End,T=1.234}"),
    };

    // -----------------------------------------------------------------------
    // The tag
    // -----------------------------------------------------------------------

    static void Point_TagParsing(Log log)
    {
        const string script =
            "## A\n{Image:page,Start}\nOne {Point:\"Almost all of the display faults\"}two three. {Point:\"a short phrase\",Circle}Four.\n" +
            "{Point:62,40}\nFive six. {Point:62.5,40.25,Circle}Seven.\n{Point:End}\nEight.\n" +
            "{Point:10,90,T=3.500}{Point:0,100,Circle,T=4.250}{Point:\"stamped phrase\",T=5.000}{Point:\"ring it\",Circle,T=5.500}{Point:End,T=6.000}Nine.\n";
        StageTags.Parsed<StageTags.PointMarker> p = StageTags.ParsePoints(script, 60f);
        log.AreEqual(0, p.Warnings.Count, "point tag: every written form is valid" + (p.Warnings.Count > 0 ? " (" + p.Warnings[0] + ")" : ""));
        log.AreEqual(10, p.Markers.Count, "point tag: one marker per tag, in script order");
        log.IsTrue(!p.Script.Contains("{Point") && p.Script.Contains("One two three. Four.") && p.Script.Contains("{Image:page,Start}"),
                   "point tag: the tags are taken out of the script; everything else stays");
        if (p.Markers.Count != 10) return;

        StageTags.PointMarker m = p.Markers[0];
        log.IsTrue(m.AtPhrase && m.Phrase == "Almost all of the display faults" && !m.Circle && !m.Ends, "point tag: {Point:\"phrase\"} is an arrow at a phrase");
        log.IsTrue(p.Markers[1].AtPhrase && p.Markers[1].Circle, "point tag: …,Circle makes it a ring");
        m = p.Markers[2];
        log.IsTrue(!m.AtPhrase && m.X == 62f && m.Y == 40f && !m.Circle, "point tag: {Point:62,40} is an arrow at a place in percent");
        m = p.Markers[3];
        log.IsTrue(!m.AtPhrase && Mathf.Abs(m.X - 62.5f) < 1e-4f && Mathf.Abs(m.Y - 40.25f) < 1e-4f && m.Circle, "point tag: a place may have fractions, and a ,Circle");
        log.IsTrue(p.Markers[4].Ends, "point tag: {Point:End} ends it");
        log.IsTrue(p.Markers[0].Time < p.Markers[2].Time && p.Markers[2].Time < p.Markers[4].Time, "point tag: unstamped tags get a time from their place in the script");

        // The stamped forms: the time last.
        log.Near(3.5f, p.Markers[5].Time, 1e-4f, "point tag: a stamped place carries its time");
        log.IsTrue(p.Markers[5].X == 10f && p.Markers[5].Y == 90f, "point tag: …and its place is not read as part of the stamp");
        log.IsTrue(p.Markers[6].Circle && p.Markers[6].X == 0f && p.Markers[6].Y == 100f && Mathf.Abs(p.Markers[6].Time - 4.25f) < 1e-4f, "point tag: a stamped ring (0 and 100 are in range)");
        log.IsTrue(p.Markers[7].Phrase == "stamped phrase" && Mathf.Abs(p.Markers[7].Time - 5f) < 1e-4f, "point tag: a stamped phrase");
        log.IsTrue(p.Markers[8].Circle && p.Markers[8].AtPhrase && Mathf.Abs(p.Markers[8].Time - 5.5f) < 1e-4f, "point tag: a stamped ring round a phrase");
        log.IsTrue(p.Markers[9].Ends && Mathf.Abs(p.Markers[9].Time - 6f) < 1e-4f, "point tag: a stamped End");
        log.AreEqual("{Point:62.5,40.25,Circle}", p.Markers[3].Written, "point tag: a marker says how it was written (for the log)");
        log.AreEqual("{Point:\"a short phrase\",Circle}", p.Markers[1].Written, "point tag: …a phrase too");

        // What isn't one: a warning each, skipped — and still taken out of the script.
        foreach (string bad in new[] { "{Point:}", "{Point:62}", "{Point:62,40,Ring}", "{Point:\"a\",\"b\"}", "{Point:120,40}", "{Point:40,100.5}",
                                       "{Point:\"\"}", "{Point:left}", "{Point:62,40,5}", "{Point:End,Cut}" })
        {
            StageTags.Parsed<StageTags.PointMarker> b = StageTags.ParsePoints("Before " + bad + " after.", 10f);
            log.IsTrue(b.Markers.Count == 0 && b.Warnings.Count == 1, $"point tag: {bad} is not a pointer — one warning, nothing shown");
            log.AreEqual("Before  after.", b.Script, $"point tag: …and {bad} is still taken out of the script");
        }

        // A script without one is returned as it came — and {PointCard} is an emotion, not a pointer.
        const string plain = "## A\n{PointCard}\nWords. {Pop:\"Point: taken\"}More.\n";
        StageTags.Parsed<StageTags.PointMarker> none = StageTags.ParsePoints(plain, 10f);
        log.IsTrue(none.Markers.Count == 0 && none.Warnings.Count == 0 && ReferenceEquals(none.Script, plain), "point tag: a script with no {Point:…} is untouched");
        Match emotion = HybridAvatarSystem.EmotionTagRegex.Match("{PointCard}");
        log.IsTrue(emotion.Success && emotion.Length == "{PointCard}".Length, "point tag: {PointCard} is still the emotion it always was");
    }

    static void Point_TagIsKnownStampedAndUnstamped(Log log)
    {
        foreach (var (tag, stamped) in PointTags)
        {
            log.IsTrue(TtsScriptProcessor.IsRecognisedMarker(tag), $"point: {tag} is a known marker");

            string raw = "Some words " + tag + " and more words.";
            var (markers, clean) = TtsScriptProcessor.ExtractMarkers(raw);
            log.AreEqual(1, markers.Count, $"point: {tag} is one marker");
            log.AreEqual("Some words and more words.", clean, $"point: {tag} leaves nothing in the spoken text");
            if (markers.Count != 1) continue;

            var timed = new List<TtsScriptProcessor.TimedMarker>
            {
                new TtsScriptProcessor.TimedMarker { Marker = markers[0], TriggerTime = 1.234f },
            };
            string rebuilt = TtsScriptProcessor.RebuildTimedScript(raw, timed);
            log.AreEqual("Some words " + stamped + " and more words.", rebuilt, $"point: {tag} is stamped as agreed (the time last)");

            var times = new List<float>();
            string back = TagOnlyRetimer.Unstamp(rebuilt, times);
            log.AreEqual(raw, back, $"point: Unstamp(Stamp({tag})) gives it back as written — it has no duration slot");
            log.IsTrue(times.Count == 1 && Mathf.Abs(times[0] - 1.234f) < 1e-4f, $"point: {tag} gives its T= back");

            // The runtime parser reads what the stamper wrote.
            StageTags.Parsed<StageTags.PointMarker> p = StageTags.ParsePoints(rebuilt, 10f);
            log.IsTrue(p.Markers.Count == 1 && p.Warnings.Count == 0 && Mathf.Abs(p.Markers[0].Time - 1.234f) < 1e-4f, $"point: {stamped} is read back with its time");
            if (p.Markers.Count == 1) log.AreEqual(tag, p.Markers[0].Written, $"point: …as the pointer that was written");

            // Never an emotion; only its own T= is a stamp (a place's numbers are not).
            var e = HybridAvatarSystem.EmotionTagRegex.Match(stamped);
            log.IsTrue(!e.Success || e.Length != stamped.Length, $"point: {stamped} is not an emotion");
            log.AreEqual(1, TagBeats.Find(stamped + "word").Count, $"point: {stamped} carries one stamp");
        }

        // Misspelt forms are still stripped (the catch-all) — just not known.
        foreach (string typo in new[] { "{Point:62}", "{Point:left}", "{Point:62,40,Ring}", "{Point:\"a\",\"b\"}" })
        {
            var (markers, clean) = TtsScriptProcessor.ExtractMarkers("Before " + typo + " after.");
            log.IsTrue(!clean.Contains("{") && !clean.Contains("}"), $"point: a malformed {typo} is never read aloud");
            log.IsTrue(markers.Count == 1 && !TtsScriptProcessor.IsRecognisedMarker(markers[0].Text), $"point: …and is reported as unrecognised ({typo})");
        }
        // It takes its cut from its picture: it has no ,Cut of its own.
        log.IsTrue(!TtsScriptProcessor.IsRecognisedMarker("{Point:62,40,Cut}"), "point: {Point:…,Cut} is not a tag (it takes its cut from the picture it is on)");
    }

    // An existing voice, re-tagged with pointers: the retimer takes the edit, and a second pass changes nothing.
    static void Point_TagOnlyAcceptsIt(Log log)
    {
        const string original =
            "## THE GIFT\n" +
            "{Position:Off}\n" +
            "{Image:page,Start}\n" +
            "The button lives on their device. Three outlets reported it. One of them called it a gift.\n" +
            "{Image:End}\n";
        var gen = TagGeneration(original, keepCues: false);

        string edited =
            "## THE GIFT\n" +
            "{Position:Off}\n" +
            "{Image:page,Start}\n" +
            "The button lives {Point:\"on their device\"}on their device. Three outlets {Point:62,40,Circle}reported it. {Point:End}One of them called it a gift.\n" +
            "{Image:End}\n";
        var r = TagOnlyRetimer.Retime(edited, gen);
        log.IsTrue(r.Success, $"point tag-only: a script re-tagged with pointers is accepted ({r.Error})");
        if (!r.Success) return;
        log.AreEqual(0, r.Warnings.FindAll(w => w.Contains("isn't a tag") || w.Contains("unrecognised") || w.Contains("not recognised")).Count,
                     "point tag-only: none of them is reported as unrecognised");
        string timed = r.Sections[0].TimedScript;
        foreach (string needle in new[] { "{Point:\"on their device\",T=", "{Point:62,40,Circle,T=", "{Point:End,T=" })
            log.IsTrue(timed.Contains(needle), $"point tag-only: the rebuilt _timed.txt carries {needle}…");
        log.AreEqual(TtsScriptProcessor.SplitIntoSegments(edited)[0].Raw, TagOnlyRetimer.Unstamp(timed, null), "point tag-only: and un-stamps back to the edited script");
        StageTags.Parsed<StageTags.PointMarker> p = StageTags.ParsePoints(timed, 10f);
        log.IsTrue(p.Markers.Count == 3 && p.Warnings.Count == 0 && p.Markers[0].Time < p.Markers[1].Time && p.Markers[1].Time < p.Markers[2].Time,
                   "point tag-only: the player reads the three pointers back, each on its own word");
    }

    // -----------------------------------------------------------------------
    // Where the arrow goes
    // -----------------------------------------------------------------------

    static readonly Vector2 PointFrame = new Vector2(1920f, 1080f);

    static void Point_WhereTheArrowGoes(Log log)
    {
        float reach = PointerMath.Reach(1f);
        log.Near((PointerMath.ArrowLength + PointerMath.TipGap) * 0.70710678f, reach, 1e-3f, "arrow: it reaches its length and its gap, at 45°");

        // At a place: from the side with more room.
        PointerMath.Arrow left = PointerMath.ArrowAtPoint(new Vector2(500f, 600f), PointFrame, 1f);
        log.AreEqual(PointerMath.From.UpperRight, left.Side, "arrow: a place in the left half is pointed at from the upper right (more room there)");
        PointerMath.Arrow right = PointerMath.ArrowAtPoint(new Vector2(1500f, 600f), PointFrame, 1f);
        log.AreEqual(PointerMath.From.UpperLeft, right.Side, "arrow: a place in the right half, from the upper left");
        PointerMath.Arrow top = PointerMath.ArrowAtPoint(new Vector2(500f, 60f), PointFrame, 1f);
        log.AreEqual(PointerMath.From.LowerRight, top.Side, "arrow: a place too near the top to come down to is pointed at from below");
        PointerMath.Arrow high = PointerMath.ArrowAtPoint(new Vector2(500f, reach + 1f), PointFrame, 1f);
        log.AreEqual(PointerMath.From.UpperRight, high.Side, "arrow: …but from above as soon as it fits there");

        // The tip stops short of what it points at, on the arrow's own side.
        foreach (PointerMath.Arrow a in new[] { left, right, top })
        {
            Vector2 d = PointerMath.Direction(a.Side);
            log.Near(1f, d.magnitude, 1e-5f, "arrow: (its direction is a unit vector)");
            log.Near(PointerMath.TipGap, (a.Target - a.Tip).magnitude, 1e-3f, "arrow: its tip is 10 px short of what it points at");
            log.IsTrue(Vector2.Dot(a.Target - a.Tip, d) > PointerMath.TipGap * 0.99f, "arrow: …and points straight at it");
        }
        log.IsTrue(PointerMath.Direction(PointerMath.From.UpperRight).x < 0f && PointerMath.Direction(PointerMath.From.UpperRight).y > 0f,
                   "arrow: from the upper right it points down and to the left (y is down)");
        log.IsTrue(PointerMath.Direction(PointerMath.From.LowerLeft).x > 0f && PointerMath.Direction(PointerMath.From.LowerLeft).y < 0f,
                   "arrow: from the lower left, up and to the right");

        // At a phrase: the END of its first line, from the upper right (the column's margin is there).
        var line = new Rect(694f, 444f, 457f, 36f);
        PointerMath.Arrow atLine = PointerMath.ArrowAtLine(line, PointFrame, 1f);
        log.AreEqual(PointerMath.From.UpperRight, atLine.Side, "arrow: at a phrase it comes from the upper right");
        log.IsTrue(atLine.Target == new Vector2(line.xMax, line.center.y), "arrow: …to the end of the phrase's first line, half way up it");
        // …even when the phrase sits in the right half of the frame, as long as there is room.
        log.AreEqual(PointerMath.From.UpperRight, PointerMath.ArrowAtLine(new Rect(1100f, 500f, 500f, 36f), PointFrame, 1f).Side,
                     "arrow: a phrase in the right half is still pointed at from the right while the arrow fits there");
        PointerMath.Arrow tight = PointerMath.ArrowAtLine(new Rect(1300f, 500f, 560f, 36f), PointFrame, 1f);
        log.IsTrue(tight.Side == PointerMath.From.UpperLeft && tight.Target == new Vector2(1300f, 518f),
                   "arrow: a line that runs to the display's right edge is pointed at from the left, at its start");
        log.AreEqual(PointerMath.From.LowerRight, PointerMath.ArrowAtLine(new Rect(300f, 40f, 500f, 36f), PointFrame, 1f).Side,
                     "arrow: a phrase on the page's top line is pointed at from below");

        // Its size: full on a frame-wide display, smaller in the side slot, never under 60 %.
        log.Near(1f, PointerMath.ScaleFor(1920f), 1e-6f, "pointer: full size at full frame");
        log.Near(1f, PointerMath.ScaleFor(1400f), 1e-6f, "pointer: …and on a {BigImage}");
        log.Near(800f / PointerMath.FullSizeAtWidth, PointerMath.ScaleFor(800f), 1e-5f, "pointer: smaller in the side slot");
        log.Near(PointerMath.SmallestScale, PointerMath.ScaleFor(300f), 1e-6f, "pointer: never under 60 %");

        // Drawn on in a quarter of a second; taken away in 0.15 s.
        log.Near(0f, PointerMath.DrawOn(0f), 1e-6f, "pointer: nothing of it is drawn on its tag's own frame…");
        log.IsTrue(PointerMath.DrawOn(0.1f) > 0.2f && PointerMath.DrawOn(0.1f) < 0.5f, "pointer: …part of it 0.1 s on");
        log.Near(1f, PointerMath.DrawOn(PointerMath.DrawOnSeconds), 1e-6f, "pointer: all of it after 0.25 s");
        log.Near(1f, PointerMath.Leaving(0f), 1e-6f, "pointer: {Point:End} starts from all of it");
        log.Near(0f, PointerMath.Leaving(PointerMath.AwaySeconds), 1e-6f, "pointer: …and it is gone 0.15 s later");
    }

    static void Point_TipUnderEachMapping(Log log)
    {
        // {Point:62,40} on the lab's article (2048 × 1536 on a 1920 × 1080 frame): 62 % across and 40 % down the WHOLE page.
        var pixel = new Rect(0.62f * MarksImageW, 0.40f * MarksImageH, 0f, 0f);
        float share = MediaMotionMath.VisibleShare(MarksFrameW, MarksFrameH, MarksImageW, MarksImageH);
        foreach (float progress in new[] { 0f, 0.5f, 1f })
        {
            Vector2 on = MediaMotionMath.PictureToDisplay(pixel, MarksImageW, MarksImageH, MediaMotionMath.ScrollUv(share, progress), MarksFrameW, MarksFrameH).position;
            log.Near(0.62f * 1920f, on.x, 0.02f, $"point map: scrolled {progress:P0}, the place is still 62 % across the page");
            log.Near(0.40f * 1440f - progress * 360f, on.y, 0.02f, "point map: …and has moved up with the page");
            PointerMath.Arrow a = PointerMath.ArrowAtPoint(on, PointFrame, 1f);
            log.Near(PointerMath.TipGap, (a.Tip - on).magnitude, 1e-3f, "point map: the tip rides 10 px from it");
        }

        // Under a cover crop and its push-in: percent of the whole picture, not of the part in view.
        Rect cover = MediaMotionMath.CoverUv(2000f / 1000f, 16f / 9f);
        var centre = new Rect(1000f, 500f, 0f, 0f);
        var corner = new Rect(0.05f * 2000f, 0.5f * 1000f, 0f, 0f);
        log.IsTrue((MediaMotionMath.PictureToDisplay(centre, 2000f, 1000f, cover, 1920f, 1080f).position - new Vector2(960f, 540f)).magnitude < 0.02f,
                   "point map: 50,50 of a cover-cropped photo is the middle of the frame");
        log.IsTrue(MediaMotionMath.PictureToDisplay(corner, 2000f, 1000f, cover, 1920f, 1080f).x < 0f,
                   "point map: 5 % across a photo whose sides are cropped is outside the frame — percent is of the whole picture");
        Rect pushed = MediaMotionMath.PushUv(cover, 1.08f, MediaMotionMath.CentreFocus);
        Vector2 off = MediaMotionMath.PictureToDisplay(new Rect(1300f, 500f, 0f, 0f), 2000f, 1000f, pushed, 1920f, 1080f).position;
        Vector2 offBefore = MediaMotionMath.PictureToDisplay(new Rect(1300f, 500f, 0f, 0f), 2000f, 1000f, cover, 1920f, 1080f).position;
        log.Near((offBefore.x - 960f) * 1.08f, off.x - 960f, 0.05f, "point map: a place moves out from the focus as the picture pushes in");

        // On a post shown whole, and on a clip (no file: only its frame).
        MediaMotionMath.PostLayout whole = MediaMotionMath.LayoutPost(1920f, 1080f, 2418, 1701, new RectInt(384, 192, 1650, 1317));
        Vector2 onPost = MediaMotionMath.PictureToDisplay(new Rect(0.5f * 2418f, 0.5f * 1701f, 0f, 0f), 2418f, 1701f, whole.Uv, whole.SlotSize.x, whole.SlotSize.y).position;
        log.IsTrue(Mathf.Abs(onPost.x - whole.SlotSize.x * 0.5f) < 0.5f && Mathf.Abs(onPost.y - whole.SlotSize.y * 0.5f) < 0.5f,
                   "point map: 50,50 of a post is the middle of the post (its see-through margin is even here)");
        Vector2 onClip = MediaMotionMath.PictureToDisplay(new Rect(0.33f * 1920f, 0.46f * 1080f, 0f, 0f), 1920f, 1080f, MediaMotionMath.CoverUv(16f / 9f, 16f / 9f), 1920f, 1080f).position;
        log.IsTrue((onClip - new Vector2(0.33f * 1920f, 0.46f * 1080f)).magnitude < 0.02f, "point map: on a clip that fills the frame, percent of the clip is percent of the frame");
    }

    static void Point_Outlines(Log log)
    {
        foreach (PointerMath.From side in new[] { PointerMath.From.UpperRight, PointerMath.From.UpperLeft, PointerMath.From.LowerRight, PointerMath.From.LowerLeft })
        {
            List<Vector2> arrow = PointerMath.ArrowOutline(side, 1f, 1f);
            Vector2 d = PointerMath.Direction(side);
            log.AreEqual(12, arrow.Count, $"outline ({side}): tip, two barbs, the neck, the shaft and a round tail");
            log.IsTrue((arrow[0] - (-d * PointerMath.TipGap)).magnitude < 1e-3f, "outline: the tip is 10 px short of the target, on the arrow's side");
            float nearest = float.MaxValue, farthest = 0f;
            foreach (Vector2 p in arrow)
            {
                nearest = Mathf.Min(nearest, p.magnitude);
                farthest = Mathf.Max(farthest, p.magnitude);
                log.IsTrue(Vector2.Dot(p, -d) > PointerMath.TipGap * 0.99f, "outline: every point of the arrow is on its own side of the target — it never covers it");
            }
            log.Near(PointerMath.TipGap, nearest, 1e-3f, "outline: nothing of it is nearer the target than its tip");
            log.IsTrue(farthest > PointerMath.TipGap + PointerMath.ArrowLength && farthest < PointerMath.TipGap + PointerMath.ArrowLength + PointerMath.ArrowShaft,
                       $"outline: it is 260 px long ({farthest:F1} from the target to the back of its tail)");

            // Triangles cover exactly the outline — and the grown outline (the white edge, the shadow) too.
            float area = Mathf.Abs(PointerMath.SignedArea2(arrow)) * 0.5f;
            log.Near(area, PointerMath.Area(arrow, PointerMath.Triangulate(arrow)), area * 1e-3f, "outline: its triangles cover the arrow and nothing else");
            List<Vector2> edge = PointerMath.Grow(arrow, PointerMath.EdgePx);
            float edgeArea = Mathf.Abs(PointerMath.SignedArea2(edge)) * 0.5f;
            log.IsTrue(edgeArea > area * 1.1f && edgeArea < area * 1.6f, $"outline: the white edge is a little larger than the arrow ({edgeArea / area:F2}×)");
            log.Near(edgeArea, PointerMath.Area(edge, PointerMath.Triangulate(edge)), edgeArea * 2e-3f, "outline: …and triangulates as cleanly");
            float lowest = float.MaxValue;
            for (int i = 0; i < arrow.Count; i++) lowest = Mathf.Min(lowest, (edge[i] - arrow[i]).magnitude);
            log.IsTrue(lowest >= PointerMath.EdgePx * 0.99f, "outline: the edge is at least 3 px outside the arrow all round");

            // Drawn on from the tail: the tail stays where it is, the tip comes forward.
            List<Vector2> part = PointerMath.ArrowOutline(side, 1f, 0.4f);
            log.IsTrue(part.Count == 12 && (part[5] - arrow[5]).magnitude < 15f, "outline: 40 % drawn, the tail is where it will stay");
            log.IsTrue(part[0].magnitude > arrow[0].magnitude + 100f, "outline: …and the tip is still well short");
        }
        log.AreEqual(0, PointerMath.ArrowOutline(PointerMath.From.UpperRight, 1f, 0f).Count, "outline: nothing of an arrow is drawn on its tag's own frame");
        log.Near(PointerMath.ArrowOutline(PointerMath.From.UpperRight, 1f, 1f)[5].magnitude * 0.6f + PointerMath.TipGap * 0.4f,
                 PointerMath.ArrowOutline(PointerMath.From.UpperRight, 0.6f, 1f)[5].magnitude, 6f, "outline: at 60 % it is 60 % as long (its gap stays 10 px)");

        // The ring: a circle of 100 px about the target, from its top, clockwise as seen.
        List<Vector2> ring = PointerMath.RingPath(1f);
        foreach (Vector2 p in ring) log.Near(PointerMath.RingRadius, p.magnitude, 1e-2f, "ring: every point is 100 px from the target");
        log.IsTrue(Mathf.Abs(ring[0].x) < 1e-3f && ring[0].y < 0f, "ring: it starts at its top (y is down)");
        log.IsTrue(ring[ring.Count / 4].x > 99f && Mathf.Abs(ring[ring.Count / 4].y) < 1e-2f, "ring: a quarter of the way round it is at its right — clockwise as seen");

        // A ring with a phrase: round the lines' box, 14 px outside it, never inside it.
        var box = new Vector2(457f, 66f);
        List<Vector2> lasso = PointerMath.LassoPath(box, 1f);
        float hw = box.x * 0.5f + PointerMath.LassoPad, hh = box.y * 0.5f + PointerMath.LassoPad;
        foreach (Vector2 p in lasso)
        {
            log.IsTrue(Mathf.Abs(p.x) <= hw + 1e-3f && Mathf.Abs(p.y) <= hh + 1e-3f, "lasso: it stays 14 px outside the phrase's box at most");
            log.IsTrue(Mathf.Abs(p.x) >= box.x * 0.5f - 1e-3f || Mathf.Abs(p.y) >= box.y * 0.5f - 1e-3f, "lasso: …and never crosses the box");
        }
        log.IsTrue(lasso[0] == new Vector2(0f, -hh), "lasso: it starts at the middle of its top edge");
        log.IsTrue(PointerMath.SignedArea2(lasso) != 0f && PointerMath.SignedArea2(ring) * PointerMath.SignedArea2(lasso) > 0f, "lasso: it goes round the same way as the ring");
    }

    static void Point_JoinsTheRoute(Log log)
    {
        float share = MediaMotionMath.VisibleShare(MarksFrameW, MarksFrameH, MarksImageW, MarksImageH);
        float travel = MediaMotionMath.PageTravelFrames(share);
        Rect top = MediaMotionMath.ScrollUv(share, 0f);
        MarkSidecar side = MarkSidecar.Parse(
            "{ \"version\": 1, \"image\": { \"width\": 2048, \"height\": 1536 }, \"marks\": [" +
            " { \"text\": \"The first line.\", \"rects\": [[66, 597, 1105, 88]] }," +
            " { \"text\": \"The second line, lower.\", \"rects\": [[66, 858, 1100, 80]] } ] }", out _);
        var points = new List<StageTags.PointMarker>
        {
            new StageTags.PointMarker { Time = 14f, X = 50f, Y = 41.7f },                       // the headline's row, given in percent
            new StageTags.PointMarker { Time = 16f, Ends = true },
            new StageTags.PointMarker { Time = 22f, Phrase = "second line" },
            new StageTags.PointMarker { Time = 26f, Phrase = "not on this page" },
        };

        // Without a marks file: a place in percent is a stop; a phrase can't be.
        List<PageRoute.Stop> alone = MediaPresentationSystem.RouteStops(null, null, points, 10f, MarksImageW, MarksImageH, top, travel);
        log.AreEqual(1, alone.Count, "point route: with no marks file, only a {Point:x,y} makes a stop (an End and a phrase make none)");
        if (alone.Count == 1)
        {
            log.Near(4f, alone[0].Time, 1e-5f, "point route: its time counted from when the picture appeared");
            log.Near(MediaMotionMath.RouteStopFor(MediaMotionMath.PageOffsetOf(0.417f * MarksImageH, MarksImageH, top), travel), alone[0].Offset, 1e-5f,
                     "point route: …and its place where that row sits 40 % down the frame");
            log.Near(168.9f / 1080f, alone[0].Offset, 2e-3f, "point route: (the headline's row: the stop its mark makes)");
        }

        // With one: phrases too — and marks and pointers take their turns in the order they are spoken.
        var marks = new List<ContentCardEvent> { MarkAt(18f, "the first line", 1) };
        List<PageRoute.Stop> both = MediaPresentationSystem.RouteStops(side, marks, points, 10f, MarksImageW, MarksImageH, top, travel);
        log.AreEqual(3, both.Count, "point route: a mark and two pointers are three stops (the phrase the file doesn't have is left out)");
        log.IsTrue(both.Count == 3 && both[0].Time == 4f && both[1].Time == 8f && both[2].Time == 12f, "point route: …in the order they are spoken");
        log.IsTrue(both.Count == 3 && Mathf.Abs(both[2].Offset - travel) < 1e-5f, "point route: a pointer at the lower sentence stops the page on its bottom, as its mark would");
        log.AreEqual(1, MediaPresentationSystem.RouteStops(side, marks, null, 10f, MarksImageW, MarksImageH, top, travel).Count,
                     "point route: (with no pointers written, the marks alone — as before)");
    }

    // -----------------------------------------------------------------------
    // Engine: the media slot
    // -----------------------------------------------------------------------

    static StageTags.PointMarker PointAt(float x, float y, bool circle = false) => new StageTags.PointMarker { X = x, Y = y, Circle = circle };
    static StageTags.PointMarker PointAtPhrase(string phrase, bool circle = false) => new StageTags.PointMarker { Phrase = phrase, Circle = circle };

    static void Point_OnThePicture_Engine(Log log)
    {
        MarksRig m = BuildMarksRig();
        bool savedPush = StagePrefs.PushIn;
        try
        {
            StagePrefs.PushIn = true;
            m.Rig.Call("MoveToPosition", CharacterPosition.Off, (bool?)true);   // the stage is wide
            PicturePointer Pointer() => m.Rig.Get<PicturePointer>("mediaPointer");
            bool Place(StageTags.PointMarker p, float t) => (bool)m.Rig.Call("PlacePoint", p, t);
            Vector2 Mapped(float xPercent, float yPercent, Texture tex) =>
                MediaMotionMath.PictureToDisplay(new Rect(xPercent / 100f * tex.width, yPercent / 100f * tex.height, 0f, 0f), tex.width, tex.height,
                                                 m.Display.uvRect, m.DisplayRt.rect.width, m.DisplayRt.rect.height).position;

            // Nothing up: not placed (the tracker then waits a moment for a picture, and warns).
            log.IsTrue(!Place(PointAt(25f, 50f), 1f) && Pointer() == null, "point rig: with no picture or clip up, a {Point} has nothing to go on");

            // A photo at full frame, no marks file: a place in percent needs none.
            var photo = new Texture2D(800, 400, TextureFormat.RGBA32, false);
            m.Made.Add(photo);
            m.Show("selftest_photo", photo, held: false, seconds: 6f);
            log.IsTrue(m.Layer == null, "point rig: (a picture with no marks file has no marks layer)");
            List<string> w = WarningsFrom(() => log.IsTrue(Place(PointAt(25f, 50f), 1f), "point rig: a {Point:x,y} goes on the picture that is up"));
            log.AreEqual(0, w.Count, "point rig: …without a warning");
            PicturePointer p = Pointer();
            log.IsTrue(p != null && p.IsUp && !p.IsWaiting && p.transform.parent == m.DisplayRt, "point rig: the pointer is up, a child of the display");
            if (p == null) return;
            log.IsTrue(!p.IsRing && p.Side == PointerMath.From.UpperRight, "point rig: an arrow, from the upper right (the place is in the left half)");
            log.IsTrue((p.TargetOnDisplay - Mapped(25f, 50f, photo)).magnitude < 0.05f, "point rig: it points at 25 % across, 50 % down the WHOLE picture");
            log.Near(0f, p.Drawn, 1e-5f, "point rig: nothing of it is drawn on the tag's own frame");
            m.Step(0.1f);
            log.IsTrue(p.Drawn > 0.1f && p.Drawn < 0.9f && p.IsDrawn, "point rig: 0.1 s on it is being drawn");
            m.Step(0.2f);
            log.Near(1f, p.Drawn, 1e-5f, "point rig: after 0.25 s it is whole");
            // The picture pushes in: the pointer stays on its spot.
            Vector2 before = p.TargetOnDisplay;
            m.Step(4f);
            log.IsTrue((p.TargetOnDisplay - Mapped(25f, 50f, photo)).magnitude < 0.05f, "point rig: after the push-in it is still on its spot");
            log.IsTrue((p.TargetOnDisplay - before).magnitude > 5f, $"point rig: …which has moved out from the middle of the frame ({before.x:F0} → {p.TargetOnDisplay.x:F0})");
            log.Near(PointerMath.TipGap, (p.TipOnDisplay - p.TargetOnDisplay).magnitude, 1e-3f, "point rig: its tip is 10 px from it");
            log.Near(1f, p.Scale, 1e-5f, "point rig: full size at full frame");

            // A new one replaces it; a ring.
            Place(PointAt(80f, 40f, circle: true), 5f);
            log.IsTrue(p.IsUp && p.IsRing && (p.TargetOnDisplay - Mapped(80f, 40f, photo)).magnitude < 0.05f, "point rig: a new {Point} replaces the one that was up — a ring, at its own spot");
            m.Step(0.3f);
            log.IsTrue(p.IsDrawn, "point rig: the ring is drawn");

            // {Point:End} takes it away in 0.15 s.
            m.Rig.Call("FirePoint", new StageTags.PointMarker { Ends = true, Time = 5.5f }, 5.5f);
            log.IsTrue(p.IsUp, "point rig: {Point:End}: it is on its way out…");
            m.Step(0.2f);
            log.IsTrue(!p.IsUp && !p.IsDrawn, "point rig: …and gone 0.15 s later");

            // A phrase needs the picture's marks file.
            w = WarningsFrom(() => log.IsTrue(Place(PointAtPhrase("some words"), 6f), "point rig: (a phrase on a picture with no marks file is the picture's to refuse)"));
            log.IsTrue(w.Count == 1 && w[0].Contains("selftest_photo.marks.json") && !p.IsUp, "point rig: …with a warning that names the missing file, and nothing shown");

            // It goes with its picture.
            Place(PointAt(50f, 50f), 6.5f);
            log.IsTrue(p.IsUp, "point rig: (a pointer is up again)");
            m.Rig.Call("ResetMediaSlot");
            log.IsTrue(!p.IsUp, "point rig: when its picture goes, the pointer goes with it");

            // A picture written ,Cut: whole on its frame; and {Point:End} takes it on its frame.
            m.Show("selftest_photo", photo, held: false, seconds: 6f, cut: true);
            Place(PointAt(50f, 50f), 1f);
            log.IsTrue(p.IsUp && Mathf.Approximately(p.Drawn, 1f) && p.IsDrawn, "point rig: on a picture written ,Cut it is whole on its tag's frame");
            m.Rig.Call("FirePoint", new StageTags.PointMarker { Ends = true, Time = 2f }, 2f);
            log.IsTrue(!p.IsUp, "point rig: …and {Point:End} takes it away on its frame");
            m.Rig.Call("ResetMediaSlot");

            // A page with a marks file: a phrase — at the end of its first line, from the upper right.
            Texture2D page = MarksPage(m.Made);
            m.GiveMarks("article_selftest_pointed", page, MarksPageSidecar);
            m.Show("article_selftest_pointed", page);
            w = WarningsFrom(() => Place(PointAtPhrase("a SENTENCE in the middle"), 1f));
            log.AreEqual(0, w.Count, "point rig: a phrase the marks file has is found (without case)");
            Rect firstLine = m.Mapped(new Rect(400f, 600f, 800f, 40f), page);
            log.IsTrue(p.IsUp && !p.IsRing && p.Side == PointerMath.From.UpperRight, "point rig: an arrow at a phrase comes from the upper right");
            log.IsTrue((p.TargetOnDisplay - new Vector2(firstLine.xMax, firstLine.center.y)).magnitude < 0.05f, "point rig: …to the end of the phrase's first line");
            Place(PointAtPhrase("a sentence in the middle", circle: true), 2f);
            Rect box = m.Mapped(new Rect(100f, 600f, 1100f, 84f), page);
            log.IsTrue(p.IsRing && (p.TargetOnDisplay - box.center).magnitude < 0.05f, "point rig: a ring with a phrase sits round the phrase's lines");
            w = WarningsFrom(() => Place(PointAtPhrase("words the page doesn't have"), 3f));
            log.IsTrue(w.Count == 1 && w[0].Contains("isn't in article_selftest_pointed.marks.json"), "point rig: a phrase the file doesn't have is ignored with a warning");
            log.IsTrue(p.IsUp && p.IsRing, "point rig: …and the pointer that was up stays");
            m.Rig.Call("ResetMediaSlot");

            // The side slot: allowed, and drawn smaller.
            m.Rig.Set("currentPosition", CharacterPosition.Left);
            m.Show("selftest_photo", photo, held: false, seconds: 4f);
            log.IsTrue(!m.Rig.Get<bool>("mediaIsFullFrame"), "point rig: (with Mugs at a side, the picture is in the side slot)");
            w = WarningsFrom(() => log.IsTrue(Place(PointAt(50f, 50f), 1f), "point rig: a {Point} works on a side picture too"));
            log.IsTrue(w.Count == 0 && p.IsUp && p.Scale < 0.75f && p.Scale >= PointerMath.SmallestScale, $"point rig: …drawn smaller there ({p.Scale:F2}×)");
            m.Rig.Call("ResetMediaSlot");
            m.Rig.Set("currentPosition", CharacterPosition.Off);

            // A clip: a place in percent, on its frame.
            var clipFrame = new Texture2D(640, 360, TextureFormat.RGBA32, false);
            m.Made.Add(clipFrame);
            m.Display.texture = clipFrame;
            m.Rig.Set("mediaHandoverPending", true);
            m.Rig.Call("ShowDisplayOnStage", new MediaMarkerData { mediaType = MediaType.VIDEO, mediaName = "selftest_clip", displayDuration = 0f }, false);
            m.Rig.Set("isShowingMedia", true);
            w = WarningsFrom(() => log.IsTrue(Place(PointAt(33f, 46f), 1f), "point rig: a {Point:x,y} goes on a clip"));
            log.IsTrue(w.Count == 0 && p.IsUp && (p.TargetOnDisplay - new Vector2(0.33f * 1920f, 0.46f * 1080f)).magnitude < 0.5f,
                       "point rig: …at that place of the frame the clip fills");
            w = WarningsFrom(() => Place(PointAtPhrase("words"), 2f));
            log.IsTrue(w.Count == 1 && w[0].Contains("{Point:x,y}"), "point rig: a phrase on a clip is refused, and told to give the place in percent");
        }
        finally
        {
            StagePrefs.PushIn = savedPush;
            MediaDisplayShadow.CutoutShownWhole = null;
            m.Dispose();
        }
    }

    static void Point_OnAPageAndABigImage_Engine(Log log)
    {
        MarksRig m = BuildMarksRig();
        GameObject root = null;
        try
        {
            m.Rig.Call("MoveToPosition", CharacterPosition.Off, (bool?)true);
            Texture2D page = MarksTallPage(m.Made);                                   // no marks file: a page all the same
            var cards = m.Rig.Root.AddComponent<ContentZoneController>();
            var voice = m.Rig.Root.AddComponent<AudioSource>();
            cards.SetTimeline(new List<ContentCardEvent>(), voice);
            m.Rig.Mps.contentZoneController = cards;
            m.Rig.Set("voiceAudio", voice);
            PicturePointer Pointer() => m.Rig.Get<PicturePointer>("mediaPointer");
            float share = MediaMotionMath.VisibleShare(1920f, 1080f, page.width, page.height);
            float travel = MediaMotionMath.PageTravelFrames(share);

            // A {Point} written for a scrolling page: the page goes to it, as to a mark.
            var middle = new StageTags.PointMarker { Time = 12f, X = 50f, Y = 43f };
            m.Rig.Set("pointMarkers", new List<StageTags.PointMarker> { middle });
            m.Show("article_selftest_scrolling", page);
            PageRoute route = m.Rig.Get<PageRoute>("mediaRoute");
            log.IsTrue(route != null && route.Legs.Count == 1, "point page: a {Point} written for a scrolling page gives it a route — without any marks file");
            if (route == null) return;
            float stop = MediaMotionMath.RouteStopFor(MediaMotionMath.PageOffsetOf(0.43f * page.height, page.height, MediaMotionMath.ScrollUv(share, 0f)), travel);
            log.Near(stop, route.Legs[0].To, 1e-4f, "point page: its stop is where the place sits 40 % down the frame");
            m.Step(12f - PageRoute.LeadSeconds);
            log.Near(1f - stop * share, m.Display.uvRect.yMax, 1e-3f, "point page: 0.3 s before the pointer's word the page is there");
            m.Rig.Call("PlacePoint", middle, 12f);
            PicturePointer p = Pointer();
            log.IsTrue(p != null && p.IsUp && !p.IsWaiting, "point page: the pointer lands on its word");
            if (p == null) return;
            log.Near(MediaMotionMath.MarkRestsAt * 1080f, p.TargetOnDisplay.y, 1.5f, "point page: …at a place that is 40 % down the frame");
            m.Step(200f);
            log.Near(1f - stop * share, m.Display.uvRect.yMax, 1e-3f, "point page: the page rests there (it does not go on to its bottom)");

            // No {Point} written for the page: it scrolls on its own clock, as ever.
            m.Rig.Set("pointMarkers", new List<StageTags.PointMarker> { new StageTags.PointMarker { Time = 500f, X = 50f, Y = 50f } });
            m.Show("article_selftest_scrolling", page);
            log.IsTrue(m.Rig.Get<PageRoute>("mediaRoute") != null, "point page: (a pointer far ahead is still written while a held page is up)");
            m.Rig.Set("pointMarkers", null);
            m.Show("article_selftest_scrolling", page);
            log.IsTrue(m.Rig.Get<PageRoute>("mediaRoute") == null, "point page: a script with no {Point} — and a page with no marks file — has no route");

            // Fired before its spot is in view: it waits for the page, like a mark.
            var low = new StageTags.PointMarker { Time = 3f, X = 50f, Y = 93f };
            m.Rig.Set("pointMarkers", new List<StageTags.PointMarker> { low });
            m.Show("article_selftest_scrolling", page);
            m.Step(3f);
            m.Rig.Call("PlacePoint", low, 3f);
            log.IsTrue(p.IsUp && p.IsWaiting && !p.IsDrawn, "point page: a pointer whose spot is still below the frame waits — nothing is drawn");
            for (int i = 0; i < 900 && p.IsWaiting; i++) m.Step(1f / 30f);
            log.IsTrue(!p.IsWaiting && p.TargetOnDisplay.y <= 1080f && p.TargetOnDisplay.y > 1060f, $"point page: it lands as its spot comes into view (at {p.TargetOnDisplay.y:F0} of 1080)");
            m.Rig.Call("ResetMediaSlot");

            // A {BigImage}: the pointer goes on the card's picture, in front of everything else that could carry one.
            m.Rig.Get<Dictionary<string, Texture2D>>("preloadedImages")["article_selftest_bigpoint"] = page;
            var point = new StageTags.PointMarker { Time = 20f, X = 50f, Y = 43f };
            m.Rig.Set("pointMarkers", new List<StageTags.PointMarker> { point });
            var opening = new ContentCardEvent { cardType = ContentCardType.BigImage, primaryText = "article_selftest_bigpoint", duration = 40f, scroll = true, triggerTime = 5f };
            root = new GameObject("BigImagePointSelfTest", typeof(RectTransform), typeof(Canvas));
            var frame = new GameObject("Frame", typeof(RectTransform)).GetComponent<RectTransform>();
            frame.SetParent(root.transform, false);
            frame.anchorMin = frame.anchorMax = new Vector2(0.5f, 0.5f);
            frame.sizeDelta = new Vector2(1920f, 1080f);
            var go = new GameObject("BigImageCard", typeof(RectTransform), typeof(CanvasGroup));
            go.transform.SetParent(frame, false);
            var card = go.AddComponent<BigImageCard>();
            card.EnsureBuilt();
            card.Initialize(opening, null);
            card.Advance(0f);
            log.IsTrue(card.HasPicture && card.Marks == null, "BigImage point: (a card whose image has no marks file)");
            log.IsTrue(card.IsScrolling && card.Route != null && card.Route.Legs.Count == 1, "BigImage point: a {Point} written while a ,Scroll card is up gives its page a route");
            card.Advance(15f - PageRoute.LeadSeconds);
            card.ShowPointer(point, 20f);
            log.IsTrue(card.Pointer != null && card.Pointer.IsUp && !card.Pointer.IsWaiting, "BigImage point: the pointer goes on the card's picture, on its word");
            var raw = card.GetComponentInChildren<UnityEngine.UI.RawImage>(true);
            Rect boxRect = raw.rectTransform.rect;
            Vector2 want = MediaMotionMath.PictureToDisplay(new Rect(0.5f * page.width, 0.43f * page.height, 0f, 0f), page.width, page.height, card.UvRect, boxRect.width, boxRect.height).position;
            log.IsTrue(card.Pointer != null && (card.Pointer.TargetOnDisplay - want).magnitude < 0.05f, "BigImage point: …at its place in the card's own image box");
            log.Near(MediaMotionMath.MarkRestsAt * boxRect.height, want.y, 1.5f, "BigImage point: …which the page has brought 40 % down the box");
            log.IsTrue(card.EndPointer(), "BigImage point: {Point:End} takes it away");
            card.Advance(0.2f);
            log.IsTrue(!card.Pointer.IsUp, "BigImage point: …in 0.15 s");
            List<string> w = WarningsFrom(() => card.ShowPointer(PointAtPhrase("some words"), 21f));
            log.IsTrue(w.Count == 1 && w[0].Contains("article_selftest_bigpoint.marks.json"), "BigImage point: a phrase on a card with no marks file is refused, with the same warning");
        }
        finally
        {
            if (root != null) UnityEngine.Object.DestroyImmediate(root);
            MediaDisplayShadow.CutoutShownWhole = null;
            m.Dispose();
        }
    }
}
