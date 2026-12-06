using System.Collections.Generic;
using System.IO;
using MugsTech.Stage;
using MugsTech.Style;
using UnityEngine;

// ============================================================================
// MediaPresentationSystem — marks on a real screenshot.
//
//   {Mark:"phrase"}   with no Document, Excerpt or Clipping open, and a picture
//                     that came with a marks file holding the frame (a
//                     full-frame {Image:}, or a {BigImage:}): the lines of that
//                     phrase are highlighted ON THE PICTURE.
//
// The engine never finds text in a picture: the rectangles come from the
// picture's sidecar, <name>.marks.json beside it (MugsTech.Stage.MarkSidecar),
// read in PreloadImage — before the take, never while the recorder runs. A
// picture without one is exactly what it always was, and so is a script that
// never marks one.
//
// What is here: the sidecars, the layer on the media slot (PictureMarkLayer —
// a child of the display, placed through MediaMotionMath.PictureToDisplay each
// frame, so a mark rides the scroll and the push-in), and the ROUTE: a
// scrolling page that has marks written for it goes to each mark instead of
// from its top to its bottom on its own clock (PageRoute), read ahead when
// the picture opens — the times are final by then. {BigImage} does the same
// for its own picture in BigImageCard.
// ============================================================================
public partial class MediaPresentationSystem
{
    // The marks files of the pictures the script names, by media name (read before the take).
    private readonly Dictionary<string, MarkSidecar> markSidecars =
        new Dictionary<string, MarkSidecar>(System.StringComparer.OrdinalIgnoreCase);

    private PictureMarkLayer mediaMarks;       // on the media slot; made the first time a picture with marks goes up
    private string mediaShownName;             // the image or clip on the slot
    private string mediaMarksPicture;          // …when it is a picture that came with a marks file (else null)
    private bool mediaMarksInSideSlot;

    // The route of the page that is up (null: it scrolls on its own clock, as ever).
    private PageRoute mediaRoute;
    private float mediaRouteTime;              // seconds since the page appeared: a frame clock that keeps to the voice's
    private float mediaRouteVoiceStart;

    /// <summary>The marks file a picture came with (read before the take), if it has one.</summary>
    public bool TryGetMarks(string mediaName, out MarkSidecar side)
    {
        side = null;
        return !string.IsNullOrEmpty(mediaName) && markSidecars.TryGetValue(mediaName, out side);
    }

    // Called for every image decoded before the take: its marks file, when one
    // lies beside it. Light or dark under each mark is measured here too.
    void NotePreloadedMarks(string mediaName, string diskPath, Texture2D tex)
    {
        if (tex == null || string.IsNullOrEmpty(mediaName) || string.IsNullOrEmpty(diskPath)) return;
        string path = MarkSidecar.PathFor(diskPath);
        if (path == null || !File.Exists(path)) return;       // no sidecar: the picture is what it always was

        MarkSidecar side = null;
        string problem;
        try { side = MarkSidecar.Parse(File.ReadAllText(path), out problem); }
        catch (System.Exception e) { problem = e.Message; }
        if (side == null)
        {
            Debug.LogWarning($"[Marks] {Path.GetFileName(path)} doesn't parse — {problem}. \"{mediaName}\" has no marks.");
            return;
        }

        int dark = 0;
        if (tex.isReadable)
        {
            Color32[] pixels = tex.GetPixels32();
            for (int i = 0; i < side.Marks.Count; i++)
            {
                float brightness = MarkSidecar.Brightness(pixels, tex.width, tex.height, side.RectsOn(i, tex.width, tex.height));
                side.Marks[i].Dark = brightness < MarkSidecar.DarkBelow;
                if (side.Marks[i].Dark) dark++;
            }
        }
        markSidecars[mediaName] = side;
        Debug.Log($"[Marks] \"{mediaName}\": {side.Marks.Count} mark(s) read from {Path.GetFileName(path)}" +
                  (side.Width != tex.width || side.Height != tex.height
                      ? $" (measured on {side.Width}×{side.Height}, the picture is {tex.width}×{tex.height}: scaled)" : "") +
                  (dark > 0 ? $"; {dark} on a dark part of the picture" : "") + ".");
    }

    bool MediaMarksUp => mediaMarks != null && mediaMarks.HasSidecar;

    // A picture goes on the slot (ShowDisplayOnStage, once its layout and its
    // own motion are known): its marks layer, and — when it scrolls and marks
    // are written for it — its route.
    void BeginMediaMarks(MediaMarkerData marker, Texture tex)
    {
        EndMediaMarks();
        mediaShownName = marker.mediaName;
        if (marker.mediaType != MediaType.IMAGE || tex == null) return;
        TryGetMarks(marker.mediaName, out MarkSidecar side);
        // No marks file and no {Point} in the script: the picture is exactly what it always was.
        if (side == null && pointMarkers == null) return;

        mediaRouteVoiceStart = voiceAudio != null ? voiceAudio.time : 0f;
        mediaRouteTime = 0f;
        if (side != null)
        {
            mediaMarksPicture = marker.mediaName;
            mediaMarksInSideSlot = !mediaIsFullFrame;
            if (!mediaMarksInSideSlot)           // (a {Mark} in the side slot is refused when it fires: too small to read)
            {
                if (mediaMarks == null) mediaMarks = PictureMarkLayer.Create(mediaDisplay.rectTransform);
                // A mark lands the way its picture was opened: whole on its frame on a
                // picture written ",Cut" or in a Video style without motion.
                mediaMarks.Begin(side, marker.mediaName, tex.width, tex.height,
                                 lands: !TagCut.MediaEntersOnCut(false, marker.cut, VideoStyle.Active));
            }
        }
        PlanMediaRoute(marker, side, tex);       // (its marks, and the {Point}s written while it is up)
    }

    void EndMediaMarks()
    {
        mediaRoute = null;
        mediaShownName = null;
        mediaMarksPicture = null;
        mediaMarksInSideSlot = false;
        if (mediaMarks != null) mediaMarks.Clear();
        if (mediaPointer != null) mediaPointer.Clear();     // a pointer goes with its picture
    }

    // The marks written for this page, read ahead: where it stops for each, and when.
    void PlanMediaRoute(MediaMarkerData marker, MarkSidecar side, Texture tex)
    {
        Rect uvAtTop;
        float travel;
        switch (mediaMotion)
        {
            case MediaMotion.ArticleScroll:
                travel = mediaPageTravel;
                uvAtTop = MediaMotionMath.ScrollUv(mediaVisibleShare, 0f);
                break;
            case MediaMotion.Scroll:
                travel = MediaMotionMath.PageTravelFrames(mediaVisibleShare);
                uvAtTop = MediaMotionMath.ScrollUv(mediaVisibleShare, 0f);
                break;
            case MediaMotion.PostScroll:
                travel = mediaPost.TravelFrames;
                uvAtTop = mediaPost.Uv;
                break;
            default:
                return;                          // a picture that doesn't scroll has nowhere to go
        }
        if (travel <= 0f || contentZoneController == null || voiceAudio == null) return;

        float now = voiceAudio.time, until = MediaEndsBy(marker, now);
        List<PageRoute.Stop> stops = RouteStops(side, side != null ? contentZoneController.MarksAhead(now, until, null) : null,
                                                PointsAhead(now, until), now, tex.width, tex.height, uvAtTop, travel);
        if (stops.Count == 0) return;            // no mark or pointer is written for it: it scrolls on its own clock, as ever

        mediaRoute = PageRoute.Plan(travel, stops);
        float slotHeight = mediaDisplay.rectTransform.rect.height;
        Debug.Log($"[Marks] t={now:F2}s {{Image:{marker.mediaName}}}: {stops.Count} mark(s) or pointer(s) written for it — the page goes to each " +
                  $"instead of from its top to its bottom ({mediaRoute.Describe(slotHeight > 1f ? slotHeight : 1080f)}).");
    }

    /// <summary>
    /// The stops of a page's route: one per {Mark} written while it is up
    /// whose phrase its marks file has — each once, <see cref="MarkSidecar.MaxMarksShown"/>
    /// at most (the same marks that will be shown). Shared with BigImageCard.
    /// </summary>
    public static List<PageRoute.Stop> RouteStops(MarkSidecar side, IList<ContentCardEvent> marksAhead, float shownAtVoiceTime,
                                                  float imageWidth, float imageHeight, Rect uvAtTop, float travelFrames) =>
        RouteStops(side, marksAhead, null, shownAtVoiceTime, imageWidth, imageHeight, uvAtTop, travelFrames);

    /// <summary>
    /// …and one per {Point} written while it is up (<paramref name="pointsAhead"/>):
    /// a phrase its marks file has, or a place in percent — the page goes to
    /// a pointer as it goes to a mark. In the order they are spoken.
    /// </summary>
    public static List<PageRoute.Stop> RouteStops(MarkSidecar side, IList<ContentCardEvent> marksAhead,
                                                  IList<StageTags.PointMarker> pointsAhead, float shownAtVoiceTime,
                                                  float imageWidth, float imageHeight, Rect uvAtTop, float travelFrames)
    {
        var stops = new List<PageRoute.Stop>();
        void Add(float time, float row) => stops.Add(new PageRoute.Stop
        {
            Time = time - shownAtVoiceTime,
            Offset = MediaMotionMath.RouteStopFor(MediaMotionMath.PageOffsetOf(row, imageHeight, uvAtTop), travelFrames),
        });

        if (side != null && marksAhead != null)
        {
            var seen = new HashSet<int>();
            foreach (ContentCardEvent e in marksAhead)
            {
                int i = side.Find(e.primaryText);
                if (i < 0 || seen.Contains(i) || seen.Count >= MarkSidecar.MaxMarksShown) continue;
                seen.Add(i);
                Add(e.triggerTime, MarkSidecar.CentreY(side.RectsOn(i, imageWidth, imageHeight)));
            }
        }
        if (pointsAhead != null)
            foreach (StageTags.PointMarker p in pointsAhead)
            {
                if (p.Ends) continue;
                if (!p.AtPhrase) { Add(p.Time, p.Y / 100f * imageHeight); continue; }
                int i = side != null ? side.Find(p.Phrase) : -1;
                if (i >= 0) Add(p.Time, MarkSidecar.CentreY(side.RectsOn(i, imageWidth, imageHeight)));
            }
        stops.Sort((a, b) => a.Time.CompareTo(b.Time));
        return stops;
    }

    // The latest this picture can still be up: a timed image's own time, or
    // the next media tag (its End, or what replaces it).
    float MediaEndsBy(MediaMarkerData marker, float now)
    {
        float until = float.PositiveInfinity;
        if (!marker.holdsOpen)
            until = now + (marker.displayDuration > 0f ? marker.displayDuration : DefaultMediaSeconds);
        int next = lastTriggeredMediaMarker + 1;
        if (mediaMarkers != null && next >= 0 && next < mediaMarkers.Count && mediaMarkers[next] != marker)
            until = Mathf.Min(until, Mathf.Max(now, mediaMarkers[next].triggerTime));
        return until;
    }

    // How far down its travel the routed page is now, 0–1 (page-down jumps
    // after a plain ",Cut" and in a Video style that scrolls in steps).
    float MediaRouteProgress(float travelFrames)
    {
        if (travelFrames <= 0f) return 0f;
        float at = mediaPagesDown ? mediaRoute.PositionPaged(mediaRouteTime) : mediaRoute.Position(mediaRouteTime);
        return Mathf.Clamp01(at / travelFrames);
    }

    // Each frame the picture is up, before its motion is applied.
    void AdvanceMediaOverlays(float dt)
    {
        if (MediaMarksUp) mediaMarks.Advance(dt);
        if (mediaPointer != null) mediaPointer.Advance(dt);
        // The marks fire on the voice's clock, so the route keeps to it — on a
        // clock of its own that runs on the frames (the voice's moves in
        // audio-buffer steps: read directly, the page judders).
        mediaRouteTime = PageRoute.FollowVoice(mediaRouteTime, dt,
            voiceAudio != null && voiceAudio.isPlaying ? voiceAudio.time - mediaRouteVoiceStart : float.NaN);
    }

    // …and after: the marks, placed for the window the display shows now.
    void StepMediaMarks()
    {
        if (!MediaMarksUp || mediaDisplay == null) return;
        mediaMarks.Step(mediaDisplay.uvRect, mediaDisplay.rectTransform.rect.size,
                        moreTravelComing: mediaRoute != null && mediaRoute.TravelsAfter(mediaRouteTime));
    }

    /// <summary>
    /// A {Mark:"phrase"} fired with no text card open: marks the picture on
    /// the media slot when it came with a marks file. False when there is no
    /// such picture — the caller then says what it always said
    /// (<paramref name="hint"/>: why not, when a picture IS up).
    /// </summary>
    public bool MarkPicture(string phrase, float t, out string hint)
    {
        hint = null;
        bool pictureUp = isShowingMedia && mediaShownIsImage && !mediaHandoverPending &&
                         mediaDisplay != null && mediaDisplay.gameObject.activeInHierarchy;
        if (!pictureUp) return false;
        if (mediaMarksPicture == null)
        {
            hint = $"the picture that is up, \"{mediaShownName}\", has no {mediaShownName}{MarkSidecar.Suffix} beside it, so nothing on it can be marked";
            return false;
        }
        if (mediaMarksInSideSlot)
        {
            Debug.LogWarning($"[Marks] t={t:F2}s {{Mark:\"{phrase}\"}}: \"{mediaMarksPicture}\" is in the side slot — the text of a small " +
                             "side picture is too small to read, so it isn't marked. Ignored. (A mark works on a full-frame {Image:} — " +
                             "while Mugs is off or peeking — and on a {BigImage:}.)");
            return true;
        }

        MarkResult result = mediaMarks.Add(phrase, t);
        PictureMarkLayer.Report(result, phrase, mediaMarksPicture, t);
        if (result == MarkResult.Ok) StepMediaMarks();        // on its word: drawn on this frame when its lines are in view
        return true;
    }
}
