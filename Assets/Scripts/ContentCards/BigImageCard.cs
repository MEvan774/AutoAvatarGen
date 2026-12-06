using UnityEngine;
using UnityEngine.UI;
using DG.Tweening;
using MugsTech.Style;

/// <summary>
/// Large website-article / headline screenshot that covers the left 3/4 of the
/// screen, leaving the right quarter open for the presenter to stand in. The
/// image fills that box edge-to-edge (cover-crop — aspect preserved, overflow
/// cropped) and slides in from the top with the shared overshoot curve, matching
/// the other feature cards.
///
/// Tag: {BigImage:name,duration}
///   name      — image file in the external media Images/Logos folder (the SAME
///               place {Image:...} looks), or Resources/Media as a fallback.
///   duration  — seconds on screen.
///
/// Lives in the fullscreen feature-media zone (in front of the character), so it
/// renders over the presenter. It does NOT move the presenter — stand them in the
/// open (right) quarter with a {Position:...} tag.
///
/// Mirror note: ContentZoneController counter-scales each card so its local space
/// matches the final-video orientation. That's why anchoring the image to the
/// LEFT here lands it on the left of the recording, and why sliding this child
/// rect needs no per-direction mirror sign (the counter-scale already cancels it;
/// a from-top slide is mirror-agnostic anyway).
/// </summary>
public class BigImageCard : ContentCard
{
    protected override ContentCardType CardType => ContentCardType.BigImage;

    // Fraction of the zone width the image covers (anchored to the left edge).
    // The remaining (1 - COVER_WIDTH_FRACTION) on the right stays open for the
    // presenter.
    private const float COVER_WIDTH_FRACTION = 0.75f;

    // Off-screen travel in pixels BEFORE the per-card Slide Distance Factor.
    // Fixed value (not rect.height) so the entrance works on the very first frame,
    // same approach as BigCenter/BigText.
    private const float SLIDE_TRAVEL_BASE = 1200f;

    // Small inset (px, 1920x1080 reference) between the image's resting box and the
    // left / top / bottom screen edges. The right edge stays flush at
    // COVER_WIDTH_FRACTION — that's the interior boundary toward the presenter's
    // open quarter, not a screen edge.
    private const float EDGE_MARGIN = 40f;

    private RawImage image;
    private RectTransform imageRect;
    private Vector2 restPos; // settled anchoredPosition (shifted by the edge margins)

    // Soft drop shadow behind the image box. Built as an earlier sibling with
    // the image's own anchors/offsets (grown + shifted by the shadow geometry),
    // then kept glued to the image in LateUpdate so it rides the entry/exit
    // slide, which animates imageRect.anchoredPosition directly.
    private RectTransform shadowRect;
    private Vector2 shadowRestDelta; // shadowRect.anchoredPosition − imageRect.anchoredPosition at build

    // Non-null only when we decoded the texture from disk — we own it and must
    // Destroy() it on teardown. A Resources texture is shared and left alone.
    private Texture2D ownedTexture;

    // Cached cover-crop inputs so uvRect is only recomputed when the box size or
    // the texture actually changes (the slide translates the rect but never
    // resizes it, so this settles after one frame).
    private float lastBoxW = float.NaN;
    private float lastBoxH = float.NaN;
    private int lastTexW = -1;
    private int lastTexH = -1;

    // The image's own motion while it is up (MugsTech.Stage.MediaMotionMath):
    //   ,Scroll     — a tall page fitted to the box's WIDTH and panned from its
    //                 top to its bottom over the card's time on screen;
    //   the push-in — only while Mugs is away and the image has the full
    //                 width: a slow lean toward the headline third.
    // Both change the uvRect only, so the image can never show its own edge.
    private bool scrollAsked, scrolls, scrollWarned, pushesIn;
    private float motionClock = -1f;     // seconds since Show (< 0: not shown yet)
    private float motionDuration;
    private float visibleShare = 1f;
    private Rect coverUv = new Rect(0f, 0f, 1f, 1f);
    private Vector2 focus = MugsTech.Stage.MediaMotionMath.CentreFocus;
    private string imageName = "";

    // Marks on the picture — a {Mark:"phrase"} while this card is up, when
    // the image came with a marks file (MugsTech.Stage.MarkSidecar): the
    // layer that draws them (a child of the image, placed through
    // MediaMotionMath.PictureToDisplay each frame), and, for a ,Scroll page
    // that has marks written for it, the route it travels instead of going
    // from its top to its bottom over its time (MugsTech.Stage.PageRoute).
    private MugsTech.Stage.PictureMarkLayer marks;
    private MugsTech.Stage.MarkSidecar sidecar;
    private System.Collections.Generic.List<ContentCardEvent> marksAhead;
    private MugsTech.Stage.PageRoute route;
    private float cardTime;                      // the tag's time on the voice's clock
    private float shownAtVoice = float.NaN;      // the voice's clock when the card showed (NaN: not known)
    private float routeClock;                    // seconds since the card showed: a frame clock that keeps to the voice's

    // The pointer — a {Point:…} while this card is up (MugsTech.Stage.PicturePointer):
    // made the first time one lands here; the {Point}s written while the card
    // is up are read ahead too, so a ,Scroll page goes to them as to its marks.
    private MugsTech.Stage.PicturePointer pointer;
    private System.Collections.Generic.List<MugsTech.Stage.StageTags.PointMarker> pointsAhead;

    /// <summary>The pointer on this card's picture, once a {Point} has landed on it (read by the self-tests).</summary>
    public MugsTech.Stage.PicturePointer Pointer => pointer;
    /// <summary>True when the card shows a picture a {Point} can go on.</summary>
    public bool HasPicture => image != null && image.enabled && image.texture != null;

    /// <summary>The marks layer, when the image came with a marks file (read by the self-tests).</summary>
    public MugsTech.Stage.PictureMarkLayer Marks => marks;
    /// <summary>The page's route, when marks are written for a scrolling image (read by the self-tests).</summary>
    public MugsTech.Stage.PageRoute Route => route;

    /// <summary>True when the image is panning top to bottom (read by the self-tests).</summary>
    public bool IsScrolling => scrolls;
    public Rect UvRect => image != null ? image.uvRect : new Rect(0f, 0f, 1f, 1f);

    protected override void BuildUI()
    {
        // (A Video style that puts full-screen cards on a page: the page, behind everything.)
        CardLook.Page(rectTransform);

        // Soft drop shadow behind the image box (created first so it renders
        // behind). Same anchors as the image; its offsets are the image's grown
        // by the blur padding and shifted down, so the blurred edge falls just
        // outside the image on every side.
        GameObject shadowGO = new GameObject("Shadow", typeof(RectTransform));
        shadowGO.transform.SetParent(rectTransform, false);
        shadowRect = shadowGO.GetComponent<RectTransform>();
        shadowRect.anchorMin = new Vector2(0f, 0f);
        shadowRect.anchorMax = new Vector2(COVER_WIDTH_FRACTION, 1f);
        float g = ContentCardUIBuilder.ShadowGrowPx;
        float dy = ContentCardUIBuilder.ShadowOffsetYPx;
        shadowRect.offsetMin = new Vector2(EDGE_MARGIN - g, EDGE_MARGIN - g - dy);
        shadowRect.offsetMax = new Vector2(g, -EDGE_MARGIN + g - dy);

        Image shadowImg = shadowGO.AddComponent<Image>();
        shadowImg.sprite = MugsTech.Style.StyleSpriteFactory.GetRoundedRectShadow(
            0, ContentCardUIBuilder.ShadowBlurPx);
        shadowImg.type = Image.Type.Sliced;
        shadowImg.color = ContentCardUIBuilder.ShadowColor;
        shadowImg.raycastTarget = false;

        // RawImage covering the LEFT COVER_WIDTH_FRACTION of the card, full height.
        // The card root is stretched to fill the (fullscreen) feature zone by the
        // base Awake; anchoring to the left here — under the controller's mirror
        // counter-scale — puts the image on the left of the final video.
        GameObject imgGO = new GameObject("Image", typeof(RectTransform));
        imgGO.transform.SetParent(rectTransform, false);

        image = imgGO.AddComponent<RawImage>();
        image.raycastTarget = false;
        image.uvRect = new Rect(0f, 0f, 1f, 1f); // refined to cover-crop in LateUpdate

        imageRect = image.rectTransform;
        imageRect.anchorMin = new Vector2(0f, 0f);
        imageRect.anchorMax = new Vector2(COVER_WIDTH_FRACTION, 1f);
        // Inset the resting box from the left, top and bottom screen edges by
        // EDGE_MARGIN; the right edge stays flush at COVER_WIDTH_FRACTION.
        imageRect.offsetMin = new Vector2(EDGE_MARGIN, EDGE_MARGIN); // left, bottom
        imageRect.offsetMax = new Vector2(0f, -EDGE_MARGIN);         // right flush, top
        restPos = imageRect.anchoredPosition; // settled position the slide returns to

        shadowRestDelta = shadowRect.anchoredPosition - restPos;
    }

    public override void Initialize(ContentCardEvent data, ContentCardAssets assets)
    {
        Texture2D tex = null;
        bool owned = false;
        imageName = data.primaryText ?? "";
        scrollAsked = data.scroll;
        motionDuration = data.duration;
        focus = MugsTech.Stage.MediaMotionMath.FocusFor(imageName);

        // Same lookup {Image:...} uses (external Images → Logos → Resources/Media),
        // routed through MediaPresentationSystem so the external-folder override
        // saved from the main menu is honored.
        var mps = FindObjectOfType<MediaPresentationSystem>();
        if (mps != null)
            tex = mps.LoadImageTexture(data.primaryText, out owned);

        // Mugs is off or peeking: nobody needs the open right quarter, so the
        // article takes the full width (same margins all round).
        if (mps != null && mps.IsStageWide) UseFullWidth();
        if (tex == null)
            tex = Resources.Load<Texture2D>($"Media/{data.primaryText}");

        if (tex != null)
        {
            image.texture = tex;
            ownedTexture = owned ? tex : null;

            // A PNG with transparent margins would show the rectangular shadow
            // as a dark box around the artwork.
            if (shadowRect != null && MediaDisplayShadow.HasTransparentEdge(tex))
                shadowRect.gameObject.SetActive(false);

            if (mps != null)
            {
                cardTime = data.triggerTime;
                // The {Point}s written while this card is up (read ahead, for a page's route).
                pointsAhead = mps.PointsAhead(data.triggerTime, data.triggerTime + data.duration);
                // The image came with a marks file: its layer, and the marks written while the card is up.
                if (mps.TryGetMarks(imageName, out sidecar))
                {
                    if (mps.contentZoneController != null)
                        marksAhead = mps.contentZoneController.MarksAhead(data.triggerTime, data.triggerTime + data.duration, data);
                    marks = MugsTech.Stage.PictureMarkLayer.Create(imageRect);
                    marks.Begin(sidecar, imageName, tex.width, tex.height, lands: Animated);
                }
            }
        }
        else
        {
            // Hide the RawImage so a failed lookup shows nothing instead of a
            // white box sliding in. The shadow goes with it — a floating shadow
            // under an empty card would read as a rendering glitch.
            image.enabled = false;
            if (shadowRect != null) shadowRect.gameObject.SetActive(false);
            Debug.LogWarning($"[BigImage] Could not load image \"{data.primaryText}\" — checked the " +
                             $"external Images/Logos folders and Resources/Media. Showing an empty card.");
        }
    }

    /// <summary>True when the image covers the full width (the wide stage) instead of the left 3/4.</summary>
    public bool IsFullWidth { get; private set; }

    private void UseFullWidth()
    {
        IsFullWidth = true;
        imageRect.anchorMax = new Vector2(1f, 1f);
        imageRect.offsetMin = new Vector2(EDGE_MARGIN, EDGE_MARGIN);
        imageRect.offsetMax = new Vector2(-EDGE_MARGIN, -EDGE_MARGIN);
        restPos = imageRect.anchoredPosition;

        if (shadowRect != null)
        {
            float g = ContentCardUIBuilder.ShadowGrowPx, dy = ContentCardUIBuilder.ShadowOffsetYPx;
            shadowRect.anchorMax = new Vector2(1f, 1f);
            shadowRect.offsetMin = new Vector2(EDGE_MARGIN - g, EDGE_MARGIN - g - dy);
            shadowRect.offsetMax = new Vector2(-EDGE_MARGIN + g, -EDGE_MARGIN + g - dy);
            shadowRestDelta = shadowRect.anchoredPosition - restPos;
        }
    }

    public override void Show()
    {
        KillCurrentSequence();

        // This card owns its entry — flatten any preset rotation, force the
        // CanvasGroup visible as the slide begins, then ease the image in from the
        // resolved direction (defaults to FromTop) with the shared entry ease.
        rectTransform.localEulerAngles = Vector3.zero;
        imageRect.localEulerAngles = Vector3.zero;
        canvasGroup.alpha = 0f;
        motionClock = 0f;   // the scroll / push-in runs from here
        shownAtVoice = MugsTech.Background.TakeLoudness.VoiceTime;   // (the marks fire on the voice's clock: a route keeps to it)
        routeClock = 0f;

        // No card motion in this take's Video style: the image is in place on this frame.
        if (!Animated)
        {
            canvasGroup.alpha = 1f;
            imageRect.anchoredPosition = restPos;
            return;
        }

        Vector2 offset = EntryOffset(ResolvedEntryDirection, SLIDE_TRAVEL_BASE * SlideDistanceFactor);
        imageRect.anchoredPosition = restPos + offset;

        // Ease + fade follow the menu's entry style (see ContentCard.Show).
        currentSequence = DOTween.Sequence()
            .Join(canvasGroup.DOFade(1f, EntryFadeDuration).SetEase(EntryFadeEase))
            .Join(ApplyEntryEase(imageRect.DOAnchorPos(restPos, SlideDuration)))
            .OnComplete(() => StartIdleFloat());
    }

    public override void Hide(bool fast = false)
    {
        if (HideOnCut()) return;

        if (fast)
        {
            base.Hide(fast: true);
            return;
        }

        KillCurrentSequence();
        StopIdleFloat();

        // Mirror the entrance: slide back out the way it came in, fading as it goes.
        Vector2 offset = EntryOffset(ResolvedEntryDirection, SLIDE_TRAVEL_BASE * SlideDistanceFactor);
        float dur = FadeOutDuration;

        currentSequence = DOTween.Sequence()
            .Join(canvasGroup.DOFade(0f, dur).SetEase(Ease.InQuad))
            .Join(imageRect.DOAnchorPos(restPos + offset, dur).SetEase(Ease.InQuad))
            .OnComplete(() => OnHideComplete?.Invoke());
    }

    // Cover-crop: pick the centered UV window whose aspect matches the box so the
    // image fills it edge-to-edge without distortion (overflow on the long axis is
    // cropped). Recomputed only when the box or texture changes. Also keeps the
    // drop shadow glued to the image box through the entry/exit slide (which
    // animates imageRect.anchoredPosition directly).
    void LateUpdate()
    {
        if (image == null || image.texture == null) return;

        if (shadowRect != null)
            shadowRect.anchoredPosition = imageRect.anchoredPosition + shadowRestDelta;

        Rect box = imageRect.rect;
        float boxW = box.width;
        float boxH = box.height;
        if (boxW < 1f || boxH < 1f) return; // layout not resolved yet

        int texW = image.texture.width;
        int texH = image.texture.height;

        bool unchanged = boxW == lastBoxW && boxH == lastBoxH && texW == lastTexW && texH == lastTexH;
        if (unchanged && !scrolls && !pushesIn && marks == null && pointer == null)
            return;

        if (!unchanged)
        {
            lastBoxW = boxW; lastBoxH = boxH; lastTexW = texW; lastTexH = texH;

            float boxAspect = boxW / boxH;
            float texAspect = (float)texW / Mathf.Max(1, texH);

            if (texAspect > boxAspect)
            {
                // Texture is wider than the box → keep full height, crop the sides.
                float w = boxAspect / texAspect;            // < 1
                coverUv = new Rect((1f - w) * 0.5f, 0f, w, 1f);
            }
            else
            {
                // Texture is taller than the box → keep full width, crop top/bottom.
                float h = texAspect / boxAspect;            // <= 1
                coverUv = new Rect(0f, (1f - h) * 0.5f, 1f, h);
            }
            image.uvRect = coverUv;

            // ,Scroll: only an image taller than the box at the box's width can pan.
            visibleShare = MugsTech.Stage.MediaMotionMath.VisibleShare(boxW, boxH, texW, texH);
            scrolls = scrollAsked && MugsTech.Stage.MediaMotionMath.CanScroll(visibleShare);
            if (scrollAsked && !scrolls && !scrollWarned)
            {
                scrollWarned = true;
                Debug.LogWarning($"[BigImage] {{BigImage:{imageName},…,Scroll}}: the image ({texW}×{texH}) is not taller than " +
                                 "its slot at that width — shown without scrolling.");
            }
            // The push-in never runs on a scrolling image, nor on the classic left-3/4 card.
            pushesIn = !scrolls && IsFullWidth && MugsTech.Stage.StagePrefs.PushIn && PicturePushesIn;   // (not after a plain ,Cut)

            PlanRoute(texW, texH);   // (only a ,Scroll page that has marks written for it)
        }

        float t = Mathf.Max(0f, motionClock);
        if (scrolls)
        {
            float travel = MugsTech.Stage.MediaMotionMath.PageTravelFrames(visibleShare);
            float progress;
            if (route != null)
            {
                // Marks are written for it: it goes to each instead of from
                // its top to its bottom over its time.
                float at = PageScrollsInSteps ? route.PositionPaged(RouteTime()) : route.Position(RouteTime());
                progress = travel > 0f ? Mathf.Clamp01(at / travel) : 0f;
            }
            else
            {
                // (A Video style without motion, or a plain ,Cut: the page goes down in page-down cuts.)
                progress = MugsTech.Stage.MediaMotionMath.ScrollProgress(t, motionDuration, visibleShare);
                if (PageScrollsInSteps)
                    progress = MugsTech.Stage.MediaMotionMath.PageDownProgress(progress, travel);
            }
            image.uvRect = MugsTech.Stage.MediaMotionMath.ScrollUv(visibleShare, progress);
        }
        else if (pushesIn)
            image.uvRect = MugsTech.Stage.MediaMotionMath.PushUv(coverUv,
                MugsTech.Stage.MediaMotionMath.PushScaleAt(t, motionDuration, MugsTech.Stage.MediaMotionMath.BigImagePushInMax), focus);

        if (marks != null)
            marks.Step(image.uvRect, new Vector2(boxW, boxH), moreTravelComing: route != null && route.TravelsAfter(RouteTime()));
        if (pointer != null)
            pointer.Step(image.uvRect, new Vector2(boxW, boxH), moreTravelComing: route != null && route.TravelsAfter(RouteTime()));
    }

    /// <summary>A {Point:…} fired while this card is up: the pointer goes on its picture (a new one replaces the one that is up).</summary>
    public void ShowPointer(MugsTech.Stage.StageTags.PointMarker point, float t)
    {
        if (!HasPicture) return;
        if (pointer == null) pointer = MugsTech.Stage.PicturePointer.Create(imageRect);
        MugsTech.Stage.PicturePointer.Outcome outcome = pointer.Show(point, t, sidecar, imageName,
            image.texture.width, image.texture.height, landsAnimated: Animated);
        MugsTech.Stage.PicturePointer.Report(outcome, point, imageName, t);
        if (outcome == MugsTech.Stage.PicturePointer.Outcome.Shown)       // on its word: drawn on this frame when its spot is in view
            pointer.Step(image.uvRect, imageRect.rect.size, moreTravelComing: route != null && route.TravelsAfter(RouteTime()));
    }

    /// <summary>{Point:End}: takes this card's pointer away. False when it has none up.</summary>
    public bool EndPointer() => pointer != null && pointer.End();

    // The marks written while this page is up, read ahead: where it stops for
    // each, and when (planned again whenever the box or the image changes).
    private void PlanRoute(int texW, int texH)
    {
        route = null;
        bool marksWritten = sidecar != null && marksAhead != null && marksAhead.Count > 0;
        bool pointsWritten = pointsAhead != null && pointsAhead.Count > 0;
        if (!scrolls || (!marksWritten && !pointsWritten)) return;
        float travel = MugsTech.Stage.MediaMotionMath.PageTravelFrames(visibleShare);
        float origin = float.IsNaN(shownAtVoice) ? cardTime : shownAtVoice;
        var stops = MediaPresentationSystem.RouteStops(sidecar, marksAhead, pointsAhead, origin, texW, texH,
                                                       MugsTech.Stage.MediaMotionMath.ScrollUv(visibleShare, 0f), travel);
        if (stops.Count == 0) return;
        route = MugsTech.Stage.PageRoute.Plan(travel, stops);
        Debug.Log($"[Marks] {{BigImage:{imageName},…,Scroll}}: {stops.Count} mark(s) or pointer(s) written for it — the page goes to each instead of " +
                  $"from its top to its bottom ({route.Describe(lastBoxH)}).");
    }

    // Seconds since the card showed, for the route: a clock that runs on the
    // frames and keeps to the voice's when there is one (the marks fire on it;
    // read directly it moves in audio-buffer steps, and the page would judder).
    private float RouteTime() => routeClock;

    private void StepOverlayClocks(float dt)
    {
        if (marks != null) marks.Advance(dt);
        if (pointer != null) pointer.Advance(dt);
        if (marks != null || route != null) StepRouteClock(dt);
    }

    private void StepRouteClock(float dt)
    {
        float voice = MugsTech.Background.TakeLoudness.VoiceTime;
        routeClock = MugsTech.Stage.PageRoute.FollowVoice(routeClock, dt,
            !float.IsNaN(voice) && !float.IsNaN(shownAtVoice) ? voice - shownAtVoice : float.NaN);
    }

    /// <summary>
    /// A {Mark:"phrase"} fired while this card is up: marks the picture when
    /// it came with a marks file. False when it didn't (<paramref name="hint"/>
    /// says so) — the caller then warns as it always did.
    /// </summary>
    public bool MarkPicture(string phrase, float t, out string hint)
    {
        hint = null;
        if (marks == null || !marks.HasSidecar || image == null || image.texture == null)
        {
            hint = $"the {{BigImage}} that is up, \"{imageName}\", has no {imageName}{MugsTech.Stage.MarkSidecar.Suffix} beside it, so nothing on it can be marked";
            return false;
        }
        MarkResult result = marks.Add(phrase, t);
        MugsTech.Stage.PictureMarkLayer.Report(result, phrase, imageName, t);
        if (result == MarkResult.Ok)       // on its word: drawn on this frame when its lines are in view
            marks.Step(image.uvRect, imageRect.rect.size, moreTravelComing: route != null && route.TravelsAfter(RouteTime()));
        return true;
    }

    void Update()
    {
        if (motionClock < 0f) return;
        motionClock += Time.deltaTime;
        StepOverlayClocks(Time.deltaTime);
    }

    /// <summary>One frame of the image's motion; public so the self-tests can step it in edit mode.</summary>
    public void Advance(float dt)
    {
        if (motionClock < 0f) motionClock = 0f;
        motionClock += dt;
        StepOverlayClocks(dt);
        LateUpdate();
    }

    private static Vector2 EntryOffset(EntryDirection dir, float dist)
    {
        switch (dir)
        {
            case EntryDirection.FromLeft:   return new Vector2(-dist, 0f);
            case EntryDirection.FromRight:  return new Vector2( dist, 0f);
            case EntryDirection.FromTop:    return new Vector2(0f,  dist);
            case EntryDirection.FromBottom: return new Vector2(0f, -dist);
            default:                        return new Vector2(0f,  dist); // default = from top
        }
    }

    protected override void OnDestroy()
    {
        base.OnDestroy();
        if (marks != null) marks.Clear();   // (a mark still waiting for its lines says so)
        if (ownedTexture != null)
        {
            Destroy(ownedTexture);
            ownedTexture = null;
        }
    }
}
