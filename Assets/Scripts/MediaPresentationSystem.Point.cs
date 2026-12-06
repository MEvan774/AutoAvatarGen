using System.Collections;
using System.Collections.Generic;
using MugsTech.Stage;
using MugsTech.Style;
using UnityEngine;

// ============================================================================
// MediaPresentationSystem — the pointer.
//
//   {Point:"phrase"}        an arrow at that sentence of the picture's marks file
//   {Point:62,40}           an arrow at 62 % across, 40 % down the picture
//   {Point:62,40,Circle}    a ring there instead (also with a phrase: round its lines)
//   {Point:End}             takes it away
//
// It acts on the picture or clip that is up — a full-frame or side-slot
// {Image:} / {Video:}, or a {BigImage:} — one at a time: a new one replaces
// the one that is up, and it goes with its picture. Parsed in StageTags before
// any card or media parser sees the script; drawn by PicturePointer (a child
// of the display, so it rides what the display does) through the same mapping
// the marks use (MediaMotionMath.PictureToDisplay). On a scrolling page it
// joins the page's route like a mark (PlanMediaRoute). A script without a
// {Point} makes none of this.
// ============================================================================
public partial class MediaPresentationSystem
{
    private List<StageTags.PointMarker> pointMarkers;
    private int lastTriggeredPoint = -1;
    private PicturePointer mediaPointer;       // on the media slot; made the first time a {Point} lands there

    // A {Point} written on the same word as its picture fires a frame or two
    // before the picture is up: it waits this long for one.
    const float PointWaitsForPictureSeconds = 0.35f;
    private StageTags.PointMarker pendingPoint;
    private float pendingPointUntil;

    void BeginPointRun(StageTags.Parsed<StageTags.PointMarker> parsed)
    {
        pointMarkers = parsed != null && parsed.Markers.Count > 0 ? parsed.Markers : null;
        lastTriggeredPoint = -1;
        pendingPoint = null;
        if (parsed == null) return;
        foreach (string warning in parsed.Warnings) Debug.LogWarning("[Point] " + warning);
        if (pointMarkers != null)
            foreach (StageTags.PointMarker p in pointMarkers)
                Debug.Log($"  Point at {p.Time:F2}s: {p.Written}");
    }

    bool MediaPointerUp => mediaPointer != null && mediaPointer.IsUp;

    /// <summary>
    /// The {Point:…} tags written from voice time <paramref name="from"/> to
    /// <paramref name="until"/> (their Ends left out), in order: a scrolling
    /// page that is up then goes to each, as it goes to its marks.
    /// </summary>
    public List<StageTags.PointMarker> PointsAhead(float from, float until)
    {
        var ahead = new List<StageTags.PointMarker>();
        if (pointMarkers == null) return ahead;
        foreach (StageTags.PointMarker p in pointMarkers)
            if (!p.Ends && p.Time >= from && p.Time <= until) ahead.Add(p);
        return ahead;
    }

    IEnumerator TrackPointsByTime()
    {
        lastTriggeredPoint = -1;
        pendingPoint = null;
        if (pointMarkers == null || pointMarkers.Count == 0) yield break;
        yield return WaitForPlaybackStart();

        while (voiceAudio != null && (voiceAudio.isPlaying || isShowingMedia))
        {
            float now = voiceAudio.time;
            if (voiceAudio.isPlaying)
                for (int i = lastTriggeredPoint + 1; i < pointMarkers.Count && now >= pointMarkers[i].Time; i++)
                {
                    lastTriggeredPoint = i;
                    FirePoint(pointMarkers[i], now);
                }
            if (pendingPoint != null && !PlacePoint(pendingPoint, now) && (!voiceAudio.isPlaying || now >= pendingPointUntil))
            {
                Debug.LogWarning($"[Point] t={pendingPoint.Time:F2}s {pendingPoint.Written} fired with no picture or clip up — ignored.");
                pendingPoint = null;
            }
            yield return null;
        }
    }

    void FirePoint(StageTags.PointMarker point, float now)
    {
        if (point.Ends)
        {
            bool waitingOne = pendingPoint != null;
            pendingPoint = null;
            BigImageCard big = contentZoneController != null ? contentZoneController.ActiveBigImage : null;
            bool took = (big != null && big.EndPointer()) | (mediaPointer != null && mediaPointer.End());
            Debug.Log($"[Point] t={now:F2}s {{Point:End}}" + (took ? "" : waitingOne ? " — the pointer it ends was still waiting for its picture" : " — none was up (it went with its picture)"));
            return;
        }
        pendingPoint = point;
        pendingPointUntil = point.Time + PointWaitsForPictureSeconds;
        if (PlacePoint(point, now)) pendingPoint = null;
    }

    // Puts the pointer on what is up. True once it is dealt with (placed, or
    // refused with its warning); false while nothing is up to put it on.
    bool PlacePoint(StageTags.PointMarker point, float now)
    {
        // A {BigImage} is in front of everything else that could carry one.
        BigImageCard big = contentZoneController != null ? contentZoneController.ActiveBigImage : null;
        if (big != null && big.HasPicture)
        {
            big.ShowPointer(point, now);
            pendingPoint = null;
            return true;
        }

        bool up = isShowingMedia && !mediaHandoverPending && mediaDisplay != null &&
                  mediaDisplay.gameObject.activeInHierarchy && mediaDisplay.texture != null;
        if (!up) return false;

        if (mediaPointer == null) mediaPointer = PicturePointer.Create(mediaDisplay.rectTransform);
        MarkSidecar side = null;
        if (mediaShownIsImage) TryGetMarks(mediaShownName, out side);
        Texture tex = mediaDisplay.texture;
        // It takes its cut from the picture it is on: whole on its frame on a
        // picture written ",Cut" and in a Video style without motion.
        PicturePointer.Outcome outcome = mediaPointer.Show(point, now, side, mediaShownName, tex.width, tex.height,
            landsAnimated: !TagCut.MediaEntersOnCut(false, mediaShownCut, VideoStyle.Active));
        PicturePointer.Report(outcome, point, mediaShownName, now);
        if (outcome == PicturePointer.Outcome.Shown) StepMediaPointer();      // on its word: drawn on this frame when its spot is in view
        pendingPoint = null;
        return true;
    }

    void StepMediaPointer()
    {
        if (!MediaPointerUp || mediaDisplay == null) return;
        mediaPointer.Step(mediaDisplay.uvRect, mediaDisplay.rectTransform.rect.size,
                          moreTravelComing: mediaRoute != null && mediaRoute.TravelsAfter(mediaRouteTime));
    }
}
