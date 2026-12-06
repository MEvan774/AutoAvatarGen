using System.Collections;
using System.Collections.Generic;
using DG.Tweening;
using MugsTech.Sound;
using MugsTech.Stage;
using MugsTech.Style;
using UnityEngine;

// ============================================================================
// MediaPresentationSystem — the evidence-first stage.
//
//   {Position:Off}                 Mugs leaves the frame (slides out; ,Cut = gone on the frame)
//   {Position:PeekLeft|PeekRight}  only his head comes up over the bottom edge
//   {Position:Left|Right|Center}   from either of those: he pops up from below
//
// While he is off or peeking the stage is WIDE: side cards are drawn centred
// and larger (ContentZoneController.SetStageWide), {Image:}/{Video:} fill the
// frame (cover-cropped), and a held image or clip arriving while another
// full-frame one is up CUTS to it (a media run). Left ↔ Right ↔ Center moves,
// and every existing script, run through the untouched code in
// MediaPresentationSystem.cs.
//
// The maths (where he goes, the easing, the screen-time count) is in
// MugsTech.Stage.StageMath, pure, so the self-tests cover it offline.
// ============================================================================
public partial class MediaPresentationSystem
{
    // ---- The presenter on the stage ---------------------------------------------------

    // True while one of the stage's own moves runs (slide-out, pop-up, peek
    // rise or drop). presenterGliding is set as well only when he is ARRIVING
    // at Left / Right / Center — that is what cards and media wait for.
    private bool stageMoving;

    // The script's first {Position:…} was Off: he was taken off before the
    // recorder started, so Start() must not put him back at Center.
    private bool openedWithoutPresenter;

    // {Zoom:ExtremeIn} tags ignored while he was away, still owed a quiet ExtremeOut.
    private int ignoredExtremeIns;
    private int stageIgnoredZooms;

    private Vector3 presenterRestScale = Vector3.one;
    private bool presenterRestKnown;

    // His size on the stage (1, or the peek's scale) — kept apart from the
    // transform, whose scale also carries a leg's squash and stretch.
    private float presenterUniform = 1f;

    // True while a leg's pose (StageMoves) is on the transform: its scale and
    // rotation are then not his own, and stageShapeRotation is what to go back to.
    private bool stageShaped;
    private Quaternion stageShapeRotation = Quaternion.identity;

    // The leg that is running (null between moves). A {Position:…} that
    // arrives meanwhile plans from it: where he is, how big, how he leans.
    private StageLegRun stageRun;

    // His outline as last measured in his own shape (a squash would distort it).
    private StageMath.Body stageBody;
    private bool stageBodyKnown;
    private Vector2 stageCameraCentre;
    private bool stageCameraKnown;

    /// <summary>True while Mugs is off or only peeking: cards go centred and wide, media fills the frame.</summary>
    public bool IsStageWide => StageMath.IsWide(currentPosition);

    /// <summary>True while Mugs is out of frame ({Position:Off}).</summary>
    public bool IsPresenterOff => currentPosition == CharacterPosition.Off;

    /// <summary>True while only his head shows ({Position:PeekLeft/PeekRight}).</summary>
    public bool IsPresenterPeeking => StageMath.IsSmall(currentPosition);

    /// <summary>
    /// True while he stands at a close stance ({Position:CloseLeft / CloseRight /
    /// CloseCenter}). The captions stay off the frame meanwhile: their band
    /// lies across his chest, his tie and his mug at that size.
    /// </summary>
    public bool IsPresenterClose => StageMath.IsClose(currentPosition);

    /// <summary>
    /// True while he is travelling in any way — a glide between sides, a
    /// slide-out, a pop-up, a peek rising or dropping. The captions stay off
    /// the frame meanwhile (he can pass through their band).
    /// </summary>
    public bool IsPresenterMoving => presenterGliding || stageMoving;

    /// <summary>True while a {Pop:…} run softens the frame (its clearing fade included).</summary>
    public bool IsPopShowing => pop != null && pop.IsShowing;

    /// <summary>True from a {Pop:…} run's first phrase to its {Pop:End}: cards that come due wait behind it.</summary>
    public bool IsPopRunning => pop != null && pop.IsRunning;

    /// <summary>True while a {Name:…} label is on screen.</summary>
    public bool IsNameShowing => nameLabel != null && nameLabel.IsShowing;

    float StageClock() => voiceAudio != null && voiceAudio.isPlaying ? voiceAudio.time : 0f;

    // The frame at rest, in world units. The centre is read once, before the
    // take (the idle drift and the zooms move the camera later).
    StageMath.Frame StageFrame()
    {
        if (!stageCameraKnown && mainCamera != null)
        {
            stageCameraCentre = mainCamera.transform.position;
            stageCameraKnown = true;
        }
        float half = defaultCameraSize > 0f ? defaultCameraSize
                   : mainCamera != null ? mainCamera.orthographicSize : 5f;
        float aspect = mainCamera != null && mainCamera.aspect > 0.1f ? mainCamera.aspect : 16f / 9f;
        return new StageMath.Frame { Centre = stageCameraCentre, HalfHeight = half, HalfWidth = half * aspect };
    }

    float PresenterScale() => avatarParent == null ? 1f : presenterUniform;

    // His drawn outline relative to the transform that is moved, at scale 1 —
    // the sprite's tight mesh, not its texture rectangle (the emotion sprites
    // carry transparent canvas above his ears; see ChapterTitleController).
    StageMath.Body PresenterBody()
    {
        if (avatarParent == null || characterRenderer == null || characterRenderer.sprite == null)
            return StageMath.DefaultBody;

        // Measured in the moved transform's OWN space, so it is the same
        // outline however he is turned (a lean), sized (a peek) or squashed.
        var corners = new Vector3[4];
        if (!ChapterTitleController.SpriteOutlineWorld(characterRenderer, corners))
        {
            Bounds wb = characterRenderer.bounds;
            corners[0] = new Vector3(wb.min.x, wb.min.y, wb.center.z);
            corners[1] = new Vector3(wb.min.x, wb.max.y, wb.center.z);
            corners[2] = new Vector3(wb.max.x, wb.max.y, wb.center.z);
            corners[3] = new Vector3(wb.max.x, wb.min.y, wb.center.z);
        }

        var min = new Vector2(float.MaxValue, float.MaxValue);
        var max = new Vector2(float.MinValue, float.MinValue);
        foreach (Vector3 c in corners)
        {
            Vector2 local = avatarParent.InverseTransformPoint(c);
            min = Vector2.Min(min, local);
            max = Vector2.Max(max, local);
        }

        // Local units → world units at his full size.
        var rest = new Vector2(Mathf.Abs(presenterRestScale.x), Mathf.Abs(presenterRestScale.y));
        Vector2 centre = Vector2.Scale((min + max) * 0.5f, rest);
        Vector2 size = Vector2.Scale(max - min, rest);
        if (size.x < 0.05f || size.y < 0.05f) return StageMath.DefaultBody;
        return new StageMath.Body { CentreOffset = centre, Size = size };
    }

    void SetPresenter(Vector2 at, float scale, bool peekSorting)
    {
        if (avatarParent == null) return;
        avatarParent.position = new Vector3(at.x, at.y, avatarParent.position.z);
        presenterUniform = scale;
        avatarParent.localScale = presenterRestScale * scale;
        SetPresenterLayer(peekSorting);
    }

    // A leg was cut short: his own shape again, upright, on this frame.
    void EndStageShape()
    {
        if (stageShaped && avatarParent != null)
        {
            avatarParent.localScale = presenterRestScale * presenterUniform;
            avatarParent.rotation = stageShapeRotation;
        }
        stageShaped = false;
    }

    // ---- Arrive on the word -----------------------------------------------------------

    // The stage's own change for a return that started early, kept for the tag's time.
    struct PendingStageChange
    {
        public bool active;
        public float at;          // the tag's time
        public bool endsMedia;    // his return ends the {Image:}/{Video:} that is up
    }
    private PendingStageChange pendingStage;

    // Set by the position tracker for the one marker it fires early: that tag's own time.
    private float positionLedUntil = float.NaN;
    private int stageLedArrivals, stageShortenedLeads;

    // A led arrival lands BEFORE the stage changes for it: the wide card he
    // rose in front of is still up, then closes or glides to its side. He
    // keeps the peek's layer (in front of the card zones) until it has — on
    // the first take he stood behind it for three frames after every landing.
    private bool frontHeld;
    private float frontHeldUntil = float.PositiveInfinity;   // voice time; +∞ until the stage has changed
    // How far short of its planned lead an arrival may start and still count as on time.
    const float LeadSlackSeconds = 0.05f;

    // What the stage does for his return, on the tag's time: the picture
    // ends, the zone follows his position (Center hides side cards, a wide
    // card glides to its side). If his lead was cut short he is still rising:
    // what comes due now waits for the rest of it.
    void ApplyPendingStageChange()
    {
        if (!pendingStage.active) return;
        pendingStage.active = false;

        if (pendingStage.endsMedia)
        {
            DismissActiveMedia();
            if (!isShowingMedia) ReleaseMediaHandover(hide: true);
        }
        if (contentZoneController != null && !handover)
        {
            if (currentPosition == CharacterPosition.Center) contentZoneController.PauseTimeline();
            else contentZoneController.ResumeTimeline();
            contentZoneController.SetStageWide(StageMath.IsWide(currentPosition), instant: false);
        }
        if (stageMoving && StageMath.IsFull(currentPosition)) presenterGliding = true;

        // From here the card that was up closes (0.3 s) or glides aside (0.35 s).
        if (frontHeld) frontHeldUntil = StageClock() + StageMath.CardGlideSeconds + 0.05f;
    }

    // Each frame: he goes back to his own layer once nothing is left in front of him.
    void StepFrontHold()
    {
        if (!frontHeld) return;
        bool cardUp = contentZoneController != null && contentZoneController.IsCardActive;
        if (pendingStage.active || (cardUp && StageClock() < frontHeldUntil)) return;
        frontHeld = false;
        frontHeldUntil = float.PositiveInfinity;
        if (stageRun == null && (StageMath.IsFull(currentPosition) || StageMath.IsClose(currentPosition))) SetPresenterLayer(false);
    }

    // Which arrivals start early, from the parsed (final) times. The
    // positions on {Transition} lines are part of the chain: they decide
    // where he is before the next standalone tag.
    void PlanArrivalLeads(float takeSeconds)
    {
        shotCutTimes = null;
        if (positionMarkers == null || positionMarkers.Count == 0) return;

        var cues = new List<PositionCue>();
        var owner = new List<PositionMarkerData>();   // null for a transition line's position
        foreach (PositionMarkerData m in positionMarkers)
        {
            // (A close stance is always cut to: never led.)
            cues.Add(new PositionCue { Time = m.triggerTime, Position = m.position,
                                       Cut = PositionCuts(m.hardCutOverride) || StageMath.IsClose(m.position) });
            owner.Add(m);
        }
        if (transitionMarkers != null)
            foreach (TransitionMarkerData tr in transitionMarkers)
                if (tr.hasPosition)
                {
                    cues.Add(new PositionCue { Time = tr.triggerTime, Position = tr.position, Cut = true, OnTransition = true });
                    owner.Add(null);
                }
        var order = new List<int>();
        for (int i = 0; i < cues.Count; i++) order.Add(i);
        order.Sort((a, b) => cues[a].Time != cues[b].Time ? cues[a].Time.CompareTo(cues[b].Time) : a.CompareTo(b));
        var sorted = new List<PositionCue>();
        foreach (int i in order) sorted.Add(cues[i]);

        var blacks = new List<(float time, float seconds, bool held, bool isEnd)>();
        if (blackPanelMarkers != null)
            foreach (BlackPanelMarkerData b in blackPanelMarkers)
                blacks.Add((b.triggerTime, b.duration, b.holdsOpen, b.endsPanel));

        // The changes of shot (a cut to or from a close stance): a face change on that beat cuts with it.
        shotCutTimes = StageMath.ShotCutTimes(sorted);

        ArrivalLead[] leads = ArrivalLeads.Plan(sorted, ArrivalLeads.BlackStretches(blacks, takeSeconds));
        for (int k = 0; k < leads.Length; k++)
        {
            PositionMarkerData m = owner[order[k]];
            if (m == null) continue;
            m.led = leads[k].Led;
            m.startTime = leads[k].Start;
            m.leadShortened = leads[k].Shortened;
            if (m.led)
                Debug.Log($"[Stage] {{Position:{m.position}}} at {m.triggerTime:F2}s: his move starts {leads[k].Seconds:F2} s early (at {m.startTime:F2}s) so he has landed on the word" +
                          (m.leadShortened ? " — shortened: the move that took him off ends then" : ""));
            else if (m.position != CharacterPosition.Off && sorted[k].Time > 0f && leads[k].Why != null &&
                     leads[k].Why != "he is on screen, so he moves on the word" && leads[k].Why != "he is already there")
                Debug.Log($"[Stage] {{Position:{m.position}}} at {m.triggerTime:F2}s starts on its tag ({leads[k].Why})");
        }
    }

    private List<float> shotCutTimes;

    /// <summary>
    /// True when a change of shot — a cut to a close stance, or from one back
    /// to Left / Right / Center — fires within <paramref name="window"/>
    /// seconds of <paramref name="time"/>. HybridAvatarSystem cuts an emotion
    /// change written on that beat instead of animating it across the cut
    /// (as it does on an extreme-zoom cut). Never true for a script without a
    /// close stance.
    /// </summary>
    public bool HasShotCutNear(float time, float window)
    {
        if (shotCutTimes == null) return false;
        foreach (float t in shotCutTimes)
            if (Mathf.Abs(t - time) <= window) return true;
        return false;
    }

    /// <summary>The arrivals that start early, as (start of the move, the tag's time): HybridAvatarSystem puts his arrival face on the first.</summary>
    public List<Vector2> LedArrivalWindows()
    {
        var windows = new List<Vector2>();
        if (positionMarkers != null)
            foreach (PositionMarkerData m in positionMarkers)
                if (m.led) windows.Add(new Vector2(m.startTime, m.triggerTime));
        return windows;
    }

    // His rotation with no lean on it (the marks all share it).
    Quaternion UprightRotation() => centerLocation != null ? centerLocation.rotation : Quaternion.identity;

    // His outline as it will be once he faces that way: the sprite is mirrored
    // about the moved transform, and his outline is not centred on it.
    StageMath.Body FacingBody(StageMath.Body body, bool mirrored) =>
        characterRenderer != null && characterRenderer.flipX != mirrored ? StageMath.Mirrored(body) : body;

    // A peek faces into the frame.
    void SetPeekFacing(CharacterPosition peek)
    {
        if (characterRenderer != null)
            characterRenderer.flipX = StageMath.IsAtRight(peek);
    }

    /// <summary>
    /// A new take: the stage starts narrow with the count at zero. If the
    /// script's first {Position:…} is Off (with or without ,Cut) he is taken
    /// off NOW — before the recorder starts — so he isn't drawn on the first
    /// frame and nothing slides out; his first Left / Right / Center is then
    /// his entrance. (Every other opening position still lands on the first
    /// word, as it always has.)
    /// </summary>
    void BeginStageRun()
    {
        stageMeter = new StageMeter();
        emptyStage = new EmptyStageWatch();
        stageRunning = false;
        stageReported = false;
        stageLastVoiceTime = float.NaN;
        ignoredExtremeIns = 0;
        stageIgnoredZooms = 0;
        StageReport.Last = null;
        PresenterHolds.Reset();
        PictureMarkLog.Reset();
        pendingStage = default;
        coveredExit = default;
        coveredExitCount = 0;
        frontHeld = false;
        frontHeldUntil = float.PositiveInfinity;
        positionLedUntil = float.NaN;
        stageLedArrivals = 0;
        stageShortenedLeads = 0;
        closeScaleWarned = false;
        closeSoloScaleWarned = false;
        closeRestTilt = 0f;
        cornerTextWarnings = 0;
        handover = false;
        handoverTail = false;
        handoverMedia = false;
        handoverMediaFading = false;
        handoverClosing = false;
        handoverCount = 0;
        handoverSeconds = 0f;
        positionIsOver = false;
        if (handoverDim != null) handoverDim.FadeTo(false, 0f);

        // The take's Video style (decided when the take began — see
        // VideoStyle.BeginTake) and the main-menu Side move, for the whole take.
        Debug.Log($"[Stage] Video style: {VideoStyle.Active.Label}");
        sideMoveDash = StagePrefs.SideMoveIsDash;
        Debug.Log(sideMoveDash
            ? $"[Stage] Side move: Dash ({SideMoveSeconds:F2} s between Left, Right and Center)"
            : $"[Stage] Side move: Glide ({SideMoveSeconds:F2} s between Left, Right and Center)");

        if (avatarParent != null && !presenterRestKnown)
        {
            presenterRestScale = avatarParent.localScale;
            presenterRestKnown = true;
        }
        StageFrame(); // reads the camera's rest centre while nothing has moved it

        if (positionMarkers == null || positionMarkers.Count == 0 ||
            positionMarkers[0].position != CharacterPosition.Off) return;

        // A {Position:…} on an earlier {Transition} line would be the script's first.
        float first = positionMarkers[0].triggerTime;
        if (transitionMarkers != null)
            foreach (TransitionMarkerData t in transitionMarkers)
                if (t.hasPosition && t.triggerTime < first) return;

        openedWithoutPresenter = true;
        if (avatarParent != null)
        {
            // Start() may not have run yet: park him from the centre mark.
            Vector2 at = centerLocation != null ? (Vector2)centerLocation.position : (Vector2)avatarParent.position;
            Vector2 gone = StageMath.Park(CharacterPosition.Center,
                StageMath.SlideOutTarget(CharacterPosition.Center, at, PresenterBody(), StageFrame()));
            SetPresenter(gone, 1f, peekSorting: false);
        }
        currentPosition = CharacterPosition.Off;
        if (contentZoneController != null)
        {
            contentZoneController.ResumeTimeline();
            contentZoneController.SetStageWide(true, instant: true);
        }
        Debug.Log("[Stage] t=0.00s the take opens without Mugs (the script's first {Position:} is Off).");
    }

    /// <summary>
    /// True when the next {Position:} is due on the voice clock and changes the
    /// layout (wide ↔ side). Media that comes due on the same word waits a
    /// frame for it — see ShowMedia.
    /// </summary>
    bool StageChangeIsDue()
    {
        // (A led arrival's own stage change, kept for its tag's time, counts too.)
        if (pendingStage.active && voiceAudio != null && voiceAudio.time >= pendingStage.at) return true;
        int next = lastTriggeredPositionMarker + 1;
        if (positionMarkers == null || next >= positionMarkers.Count || voiceAudio == null) return false;
        PositionMarkerData m = positionMarkers[next];
        return voiceAudio.time >= m.triggerTime && StageMath.IsWide(m.position) != IsStageWide;
    }

    // In, Pullback and ExtremeIn need a face to frame. While he is off or
    // peeking each is ignored with one warning; the ExtremeOut that pairs with
    // an ignored ExtremeIn is then a quiet no-op (even if he is back by then).
    bool StageIgnoresZoom(ZoomType type)
    {
        if (type == ZoomType.ExtremeOut && float.IsNaN(extremeRestoreSize) && ignoredExtremeIns > 0)
        {
            ignoredExtremeIns--;
            Debug.Log("[Stage] {Zoom:ExtremeOut} — its ExtremeIn was ignored while Mugs was away; nothing to undo.");
            return true;
        }
        // …and while he stands in front of a card or picture ({Position:…,Over})
        // the camera would move him and not what is under him.
        // …and at a close stance: the shot is already close, and the camera
        // would enlarge the card beside him with him.
        bool close = StageMath.IsClose(currentPosition);
        if (!IsStageWide && !handover && !close) return false;
        if (type != ZoomType.In && type != ZoomType.Pullback && type != ZoomType.ExtremeIn) return false;

        stageIgnoredZooms++;
        if (type == ZoomType.ExtremeIn) ignoredExtremeIns++;
        Debug.LogWarning($"[Stage] t={StageClock():F2}s {{Zoom:{type}}} ignored — Mugs is " +
                         (IsPresenterOff ? "off screen, so there is no face to frame."
                          : IsStageWide ? "only peeking, so there is no face to frame."
                          : handover ? $"in front of {handoverOver ?? "a card"}, and the camera would move him and not it — zoom once it has closed."
                          : "at a close stance, which is already the closer shot — zoom from Left, Right or Center."));
        return true;
    }

    // -----------------------------------------------------------------------
    // A move that involves Off or a peek (MoveToPosition hands these over).
    // -----------------------------------------------------------------------
    void MoveOnStage(CharacterPosition target, bool? cutOverride, bool over = false, float ledUntil = float.NaN)
    {
        // A cut to Off that was waiting for its picture to cover him: he goes
        // now — whatever comes next starts from a stage he has really left.
        FinishCoveredExit("another {Position:…} came first");

        CharacterPosition from = currentPosition;
        if (target == from)
        {
            Debug.Log($"[Stage] {{Position:{target}}} — he is already there; nothing to do.");
            return;
        }

        bool cut = MoveCuts(from, target, cutOverride);
        float t = StageClock();
        if (cutOverride == false && StageMath.AlwaysCuts(from, target) && !PositionCuts(cutOverride))
            Debug.Log($"[Stage] t={t:F2}s {{Position:{target},Smooth}} — " +
                      (StageMath.IsClose(target) ? "a close stance is a change of shot" : "leaving a close stance for a full position is a change of shot") +
                      ": read as \",Cut\".");
        // A led arrival that is told to leave again before its tag's time: the
        // stage never changed for it, so there is nothing to change back.
        bool stageStillWide = false;
        if (pendingStage.active)
        {
            if (StageMath.IsWide(target)) { pendingStage.active = false; stageStillWide = true; }
            else ApplyPendingStageChange();
        }
        bool wasWide = stageStillWide || StageMath.IsWide(from), nowWide = StageMath.IsWide(target);

        // "Arrive on the word": his travel starts now, ahead of the tag; what
        // the stage does for his return (the picture ending, the wide card
        // gliding to its side, Center hiding side cards) still happens on the
        // tag's own time — ApplyPendingStageChange, from the position tracker.
        bool led = !float.IsNaN(ledUntil) && !cut && from == CharacterPosition.Off && target != CharacterPosition.Off;

        // ",Over": he comes up in front of what has the frame, and it stays as
        // it is. With nothing there he moves as he would without the word.
        string under = null;
        bool handOver = false;
        if (over)
        {
            bool somethingHasTheFrame = WhatHasTheFrame(out under);
            handOver = StageMath.CanHandOver(from, somethingHasTheFrame, handover);
            if (!handOver)
                Debug.LogWarning($"[Stage] t={t:F2}s {{Position:{target},Over}} — " +
                                 (somethingHasTheFrame ? $"he is already on stage at {from}, not away from {under}; "
                                                       : "nothing has the frame for him to come up in front of; ") +
                                 "he moves as he would without \",Over\".");
        }
        // A move without ",Over" while he stands in front of something: to Off
        // or a peek he leaves it there (it carries on); to a full position the
        // normal rules take over.
        bool leaves = handover && !handOver;
        bool leavesItUp = leaves && nowWide;

        // The layout changing is a new beat for whatever {Image:}/{Video:} is up,
        // exactly as a change of side is. Off ↔ peek keeps the stage wide, so
        // the media stays — and so does what a handover is in front of.
        bool endsMedia = StageMath.MoveEndsMedia(stageStillWide ? CharacterPosition.Off : from, target) && !handOver && !leavesItUp;
        if (endsMedia && !led)
        {
            DismissActiveMedia();
            if (!isShowingMedia) ReleaseMediaHandover(hide: true);
        }

        // {Position:Off,Cut} written with a picture or clip that fills the
        // frame: he stays until it has landed over him (StepCoveredExit).
        string coveredBy = null;
        bool coveredCut = cut && target == CharacterPosition.Off && avatarParent != null && CoverIsComing(from, t, out coveredBy);

        // No face left to lean in on. (A cut he is still seen through glides: nothing hides a snap.)
        if (nowWide && !wasWide)
            EndZoomRun($"{{Position:{target}}}", hiddenBehindCover: cut && !coveredCut);
        // A close stance has no zoom: a {Zoom:In} run that is open is released
        // on the frame of the cut (the cut is the change of framing).
        else if (StageMath.IsClose(target))
        {
            EndZoomRun($"{{Position:{target}}}", hiddenBehindCover: true);
            // (A run that was released a moment ago and is still gliding home: home now.)
            if (zoomCoroutine != null && !float.IsNaN(zoomEaseTarget) && mainCamera != null)
            {
                float home = zoomEaseTarget;
                StopZoomEase();
                mainCamera.orthographicSize = home;
            }
        }

        // What the move is made of — planned from where he IS: a move that was
        // running is not finished first and not jumped out of.
        List<StageLeg> legs = null;
        CharacterPosition exitAs = from;
        StageLegRun finishFirst = null;   // he was leaving: that leg carries on, then these legs
        if (!cut && avatarParent != null) legs = PlanStageMove(from, target, out exitAs, out finishFirst);

        if (movementCoroutine != null) StopCoroutine(movementCoroutine);
        bool interrupted = presenterGliding || stageMoving;
        stageRun = null;
        presenterGliding = false;
        stageMoving = false;

        currentPosition = target;

        // Cards: Center still hides the side card; anything else lets them
        // show, in the wide slot while he is away. An open side card glides
        // to its new slot (or snaps there on a cut / under a transition cover).
        if (contentZoneController != null)
        {
            if (handOver)
                contentZoneController.BeginHandover(centred: StageMath.HidesSideCards(target), wide: nowWide);
            else if (leavesItUp)
                contentZoneController.LeaveHandover(wide: true);
            else if (!led)
            {
                if (leaves) contentZoneController.EndHandover();
                if (StageMath.HidesSideCards(target)) contentZoneController.PauseTimeline();   // Center, and its close-up
                else contentZoneController.ResumeTimeline();
                contentZoneController.SetStageWide(nowWide, instant: cut);
            }
        }
        if (led && !handOver)
        {
            pendingStage = new PendingStageChange { active = true, at = ledUntil, endsMedia = endsMedia };
            if (StageMath.IsFull(target)) { frontHeld = true; frontHeldUntil = float.PositiveInfinity; }
        }
        else if (!led) { frontHeld = false; frontHeldUntil = float.PositiveInfinity; }

        // The handover itself, before he moves: his layer is set as his legs begin.
        if (handOver)
            BeginHandover(target, under, legs != null && legs.Count > 0 ? StageMath.LegSeconds(legs[0]) : 0f, cut);
        else if (leavesItUp)
            LeaveHandover();
        else if (leaves)
            FinishHandover("his next move follows the normal rules", atOnce: cut);

        string how;
        if (avatarParent == null)
        {
            how = "no presenter object";
        }
        else if (coveredCut)
        {
            // He is "off" from now on — the stage is wide, the picture takes the
            // frame — but he is left standing where he is until it covers him.
            coveredExit = new CoveredExit { active = true, from = from, until = t + StageMath.CoveredExitMaxSeconds, by = coveredBy };
            how = $"cut once {coveredBy} has landed over him";
        }
        else if (cut)
        {
            EndStageShape();
            PlacePresenter(target, from);
            how = "cut";
            // A change of shot is one frame: a face change that is still
            // animating lands on its face now, not across the cut.
            if (StageMath.AlwaysCuts(from, target) && avatarSystem != null) avatarSystem.FinishEmotionTransitionNow();
            // Cut in from the wide stage while a card is still up: it closes
            // (or snaps to its side) on this beat, and he is in FRONT of it
            // until it has — as his pop-up is. At his own order he would
            // stand behind a wide card for the frames it takes to fade.
            if (StageMath.IsClose(target) && !handOver && wasWide && contentZoneController != null && contentZoneController.IsCardActive)
            {
                frontHeld = true;
                frontHeldUntil = t + StageMath.CardGlideSeconds + 0.05f;
                SetPresenterLayer(true);
            }
            if (StageMath.IsCorner(target)) WarnIfCornerCoversText(target);
            // In front of what has the frame, a side close stance leans into it.
            if (handOver && StageMath.IsClose(target) && target != CharacterPosition.CloseCenter) LeanCloseStanceIn(target);
            // A change of shot between two places he stands at (Left → CloseLeft,
            // CloseRight → Right, …) sounds like the cut to that side always
            // has: the position's own tag sound. (From off stage a cut is
            // silent, as it is to Left / Right / Center.)
            if (StageMath.AlwaysCuts(from, target) && (StageMath.IsFull(from) || StageMath.IsClose(from)))
                TagSfxPlayer.Instance.Play(StageMath.SideOf(target));
        }
        else
        {
            // Cards wait for an ARRIVAL, never for him leaving — and nothing waits
            // for a handover, or for an arrival that started early (he has landed
            // by the tag's time; a shortened lead holds only for what is left).
            presenterGliding = !handOver && !led && StageMath.CardsWaitFor(from, target);
            stageMoving = true;
            movementCoroutine = StartCoroutine(StageTravel(legs, target, exitAs, finishFirst));
            // (The sound of the move — never heard in a Video style whose presenter doesn't travel.)
            if (VideoStyle.Active.PlaysMotionSounds)
                SoundLayer.Fire(target == CharacterPosition.Off ? SfxKind.StageOut : SfxKind.StageIn);
            StageLeg first = legs.Count > 0 ? legs[0] : StageLeg.Park;
            how = first == StageLeg.ToFull ? "comes back from where he was"
                : first == StageLeg.ToPeek || first == StageLeg.ToCorner ? "comes back up from where he was"
                : first == StageLeg.ToLean ? "comes back in from where he was"
                : StageMath.IsLean(target) ? "leans in"
                : target == CharacterPosition.Off ? (finishFirst != null ? "he was leaving already" : interrupted ? "leaves from where he was" : "slides out")
                : StageMath.IsPeek(target) ? "head comes up"
                : StageMath.IsCorner(target) ? "comes up to his belly"
                : "pops up";
            if (finishFirst != null && target != CharacterPosition.Off) how += " once he has finished leaving";
        }
        if (handOver) how += " over " + under;
        if (led)
        {
            float early = ledUntil - t, full = legs != null && legs.Count > 0 ? StageMath.LegSeconds(legs[0]) : 0f;
            stageLedArrivals++;
            // (The voice clock moves in ~21 ms steps against 33 ms frames, so a
            // start within a frame or so of the planned one is a full lead.)
            bool shortened = early < full - LeadSlackSeconds;
            if (shortened) stageShortenedLeads++;
            how += $", started {early:F2} s early" + (shortened ? $" — {full - early:F2} s short of his {full:F2} s move, so he lands that late" : "");
            t = ledUntil;   // the log gives the tag's time
        }

        Debug.Log(target == CharacterPosition.Off
            ? $"[Stage] t={t:F2}s Mugs off ({how}) — the stage is wide"
            : StageMath.IsLean(target)
                ? $"[Stage] t={t:F2}s Mugs leans in from the {(target == CharacterPosition.LeanRight ? "right" : "left")} ({how}) — the stage is wide"
            : StageMath.IsPeek(target)
                ? $"[Stage] t={t:F2}s Mugs peeks {(target == CharacterPosition.PeekRight ? "right" : "left")} ({how}) — the stage is wide"
            : StageMath.IsCorner(target)
                ? $"[Stage] t={t:F2}s Mugs at the lower {(target == CharacterPosition.CornerRight ? "right" : "left")} corner ({how}) — the stage is wide"
            : target == CharacterPosition.CloseCenter
                ? $"[Stage] t={t:F2}s Mugs close, alone ({how}, {presenterUniform:F2}×)"
            : StageMath.IsClose(target)
                ? $"[Stage] t={t:F2}s Mugs close at the {(target == CharacterPosition.CloseRight ? "right" : "left")} ({how}, {presenterUniform:F2}×)"
                : $"[Stage] t={t:F2}s Mugs back at {target} ({how})");
    }

    // -----------------------------------------------------------------------
    // {Position:Off,Cut} under a picture that fills the frame
    // -----------------------------------------------------------------------
    // Cut on the tag, he vanished two frames before the clip had even started
    // to ease in — the creator saw him blink out of an empty stage (0:36 of
    // the 2026-11-18 take). So when an image or clip that FILLS the frame is
    // written on the same beat, the cut waits: he is left where he stands
    // (behind the media's layer) until its entry has landed, and is removed
    // then, unseen. Only from Left / Right / Center at his own sorting order —
    // a peek, a lean or a handover is drawn in front of the media, and under a
    // {Transition}'s cover nobody sees him go anyway.

    private struct CoveredExit
    {
        public bool active;
        public CharacterPosition from;
        public float until;     // voice time: if nothing has covered him by then, he goes anyway
        public string by;
    }
    private CoveredExit coveredExit;
    private bool underTransitionCover;
    private int coveredExitCount;
    private Canvas mediaCoverCanvas;        // on the media display, added the first time it has to cover him
    private bool mediaLiftedOverPresenter;

    // He stands in front of the media canvas, so a picture that is to COVER
    // him is lifted over him for as long as it is up: its display gets a
    // nested canvas with its own sorting order. (Added on first use only — a
    // script without {Position:Off,Cut} never gets the component.)
    void LiftMediaOverPresenter(bool lift)
    {
        if (mediaDisplay == null || (!lift && mediaCoverCanvas == null)) { mediaLiftedOverPresenter = false; return; }
        if (mediaCoverCanvas == null)
        {
            mediaCoverCanvas = mediaDisplay.GetComponent<Canvas>();
            if (mediaCoverCanvas == null) mediaCoverCanvas = mediaDisplay.gameObject.AddComponent<Canvas>();
        }
        mediaCoverCanvas.overrideSorting = lift;
        if (lift) mediaCoverCanvas.sortingOrder = StageMath.CoverSortingOrder;
        mediaLiftedOverPresenter = lift;
    }

    /// <summary>True while a {Position:Off,Cut} is waiting for its picture to land over him.</summary>
    public bool IsCoveredExitPending => coveredExit.active;

    // An image or clip that fills the frame is written on this beat.
    bool CoverIsComing(CharacterPosition from, float t, out string by)
    {
        by = null;
        if (underTransitionCover || handover || !(StageMath.IsFull(from) || StageMath.IsClose(from)) || PresenterOrderNow != null) return false;
        if (mediaMarkers == null) return false;
        foreach (MediaMarkerData m in mediaMarkers)
        {
            if (m.endsMedia || Mathf.Abs(m.triggerTime - t) > StageMath.CoverBeatSeconds) continue;
            if (!MediaFillsTheFrame(m)) continue;
            by = $"{{{(m.mediaType == MediaType.IMAGE ? "Image" : "Video")}:{m.mediaName}}}";
            return true;
        }
        return false;
    }

    // At full frame: a clip, a photo, an article and a ,Scroll page cover the
    // frame; an X post floats on the backdrop and covers nothing — and
    // neither does an article in a Video style that lays it on the page as a sheet.
    bool MediaFillsTheFrame(MediaMarkerData m) =>
        m.mediaType == MediaType.VIDEO || m.scroll ||
        (ShotKindOf(m.mediaName) != MediaMotionMath.ShotKind.Post && ArticleFrameShare(m) >= 1f &&
         !ShownWholeAsDrawing(m.mediaName));

    // True for an image that lives in the media root's Drawings folder, in a
    // Video style that shows drawings whole (never in Classic: a drawing is
    // then a picture like any other, on the old paths).
    bool ShownWholeAsDrawing(string mediaName)
    {
        if (!VideoStyle.Active.DrawingsShownWhole || string.IsNullOrWhiteSpace(mediaName)) return false;
        if (MediaMotionMath.KindFor(mediaName) != MediaMotionMath.ShotKind.Photo) return false;   // a screenshot keeps its own rules
        string path = null;
        try { path = ResolveImagePath(mediaName); } catch (System.ArgumentException) { }
        if (path == null) return false;
        string folder = System.IO.Path.GetFileName(System.IO.Path.GetDirectoryName(path));
        return string.Equals(folder, (drawingsSubfolder ?? "").Trim(), System.StringComparison.OrdinalIgnoreCase);
    }

    // How much of the frame this media takes at full frame: all of it, except
    // an article (not an explicit ,Scroll) where the take's Video style says less.
    float ArticleFrameShare(MediaMarkerData m) =>
        m.mediaType == MediaType.IMAGE && !m.scroll && VideoStyle.Active.ArticleFrameShare < 1f &&
        ShotKindOf(m.mediaName) == MediaMotionMath.ShotKind.Article
            ? Mathf.Clamp(VideoStyle.Active.ArticleFrameShare, 0.5f, 1f) : 1f;

    // The screenshot outline (never built in a Video style without one).
    private UnityEngine.UI.Image mediaOutline;

    void SetMediaOutline(bool on)
    {
        float px = VideoStyle.Active.ScreenshotOutlinePx;
        if (px <= 0f || mediaDisplay == null) on = false;
        if (on && mediaOutline == null)
            mediaOutline = CardLook.Frame(mediaDisplay.rectTransform, px, VideoStyle.Active.Ink);
        if (mediaOutline != null && mediaOutline.enabled != on) mediaOutline.enabled = on;
    }

    // Each frame: he goes once the media stands on the frame, fully faded in.
    void StepCoveredExit()
    {
        if (!coveredExit.active) return;
        bool landed = isShowingMedia && mediaIsFullFrame && mediaDisplay != null && mediaDisplay.gameObject.activeInHierarchy &&
                      mediaLiftedOverPresenter &&
                      (mediaEntrySequence == null || !mediaEntrySequence.IsActive() || mediaEntrySequence.IsComplete()) &&
                      (mediaDisplayGroup == null || mediaDisplayGroup.alpha >= 0.999f);
        if (landed) FinishCoveredExit(null);
        else if (StageClock() >= coveredExit.until) FinishCoveredExit("nothing covered him in time");
    }

    // Removes him now. why: null = the media has landed over him (the plan).
    void FinishCoveredExit(string why)
    {
        if (!coveredExit.active) return;
        CoveredExit exit = coveredExit;
        coveredExit = default;
        if (avatarParent == null) return;
        EndStageShape();
        PlacePresenter(CharacterPosition.Off, exit.from);
        if (why == null)
        {
            coveredExitCount++;
            Debug.Log($"[Stage] t={StageClock():F2}s {exit.by} has landed — Mugs is gone behind it");
        }
        else Debug.Log($"[Stage] t={StageClock():F2}s Mugs off now ({why})");
    }

    // The legs of a stage move from where he is now, and the edge he leaves
    // through (exitAs: Left / Right = that side, anything else = down).
    // At rest that is StageMath.PlanTravel and his position's own edge. With a
    // move still running:
    //   - he is on his way OUT (StageMath.PlanWhileLeaving): back to the place
    //     he is leaving, still in view → he comes back from where he is;
    //     anywhere else → that leg carries on untouched (finishFirst) and the
    //     arrival follows it;
    //   - he is popping up → he goes back down the way he came;
    //   - he is between his marks → he leaves through the nearest edge.
    List<StageLeg> PlanStageMove(CharacterPosition from, CharacterPosition target,
                                 out CharacterPosition exitAs, out StageLegRun finishFirst)
    {
        StageMath.Frame frame = StageFrame();
        StageMath.Body body = StageBody();
        Vector2 here = avatarParent.position;
        bool inView = StageMath.InView(here, body, frame, presenterUniform);

        if (PlanWhileLeaving(target, inView, here, frame, out List<StageLeg> legs, out exitAs, out finishFirst))
            return legs;

        exitAs = StageMath.SideOf(from);   // (a close stance leaves through its own side's edge)
        if (StageMath.IsFull(from) && (presenterGliding || stageMoving))
            exitAs = stageRun != null && stageRun.Leg == StageLeg.PopUp
                ? CharacterPosition.Center
                : StageMath.ExitFrom(here.x, frame);

        return StageMath.PlanTravel(from, target, inView);
    }

    // True when a leg that takes him out is running: the plan for a move that
    // arrives now (see StageMath.PlanWhileLeaving), the edge that leg takes him
    // through, and the leg itself when it has to be finished first.
    bool PlanWhileLeaving(CharacterPosition target, bool inView, Vector2 here, StageMath.Frame frame,
                          out List<StageLeg> legs, out CharacterPosition exitAs, out StageLegRun finishFirst)
    {
        legs = null;
        exitAs = target;
        finishFirst = null;
        StageLegRun run = stageMoving ? stageRun : null;
        if (run == null || !StageMath.IsLeaving(run.Leg)) return false;

        // What he is leaving: the peek or the lean; for a slide-out, the mark he is nearest to.
        // (Sliding out of a close stance he is leaving neither: a close stance
        // is cut to, never come back into, and there is no full position at
        // that size — so that slide-out is always finished first.)
        CharacterPosition leaving = run.Leg != StageLeg.SlideOut ? run.ExitAs
                                  : Mathf.Abs(run.SizeA - 1f) > 0.01f ? CharacterPosition.Off
                                  : StageMath.ExitFrom(here.x, frame);
        legs = StageMath.PlanWhileLeaving(leaving, target, inView, out bool finish);
        exitAs = run.ExitAs;
        if (finish) finishFirst = run;
        return true;
    }

    // A Left / Right / Center move that arrives while he is still on his way
    // in from Off, a peek or a lean (MoveToPosition asks; never true for an
    // old script). While he is still dropping out of the peek (or pulling out
    // of the lean) that leg is finished and he pops up at the new mark. Once
    // his pop-up is running it is turned towards the new mark from where he
    // is — or, if he hasn't come into view yet, he simply pops up there.
    bool RedirectStageArrival(CharacterPosition target)
    {
        if (!stageMoving || avatarParent == null || GetTransformForPosition(target) == null) return false;

        List<StageLeg> legs = PlanStageRedirect(target, out CharacterPosition exitAs, out StageLegRun finishFirst);

        if (movementCoroutine != null) StopCoroutine(movementCoroutine);
        stageRun = null;
        presenterGliding = true;
        stageMoving = true;
        movementCoroutine = StartCoroutine(StageTravel(legs, target, exitAs, finishFirst));
        Debug.Log($"[Stage] t={StageClock():F2}s Mugs turns to {target} " +
                  (finishFirst != null ? "(he finishes leaving, then pops up there)"
                   : legs.Count > 0 && legs[0] == StageLeg.ToFull ? "from where he was (his arrival was still running)"
                   : "(pops up there instead)"));
        return true;
    }

    // What that redirect is made of, from where he is now.
    List<StageLeg> PlanStageRedirect(CharacterPosition target, out CharacterPosition exitAs, out StageLegRun finishFirst)
    {
        StageMath.Frame frame = StageFrame();
        Vector2 here = avatarParent.position;
        bool inView = StageMath.InView(here, StageBody(), frame, presenterUniform);
        if (PlanWhileLeaving(target, inView, here, frame, out List<StageLeg> legs, out exitAs, out finishFirst))
            return legs;
        exitAs = target;
        return StageMath.PlanTravel(CharacterPosition.Off, target, inView);
    }

    // The pose a position ends in, set on this frame (a cut, or under a transition's cover).
    void PlacePresenter(CharacterPosition target, CharacterPosition from)
    {
        StageMath.Frame frame = StageFrame();
        StageMath.Body body = PresenterBody();
        closeRestTilt = 0f;   // (every branch below sets him upright, or at a lean's own tilt)

        if (target == CharacterPosition.Off)
        {
            Vector2 gone = StageMath.Park(from,
                StageMath.SlideOutTarget(from, avatarParent.position, body, frame, PresenterScale()));
            SetPresenter(gone, 1f, peekSorting: false);
            avatarParent.rotation = UprightRotation();   // (he may have been leaning)
        }
        else if (StageMath.IsPeek(target) || StageMath.IsCorner(target))
        {
            StageMath.PeekPose pose = SmallPoseFor(target, body, frame);
            SetPresenter(pose.Rest, pose.Scale, peekSorting: true);
            avatarParent.rotation = UprightRotation();
            SetPeekFacing(target);
        }
        else if (StageMath.IsLean(target))
        {
            // His head and one shoulder over the side edge, tilted into the
            // frame, facing its centre — so his back (the tail) is outside.
            bool right = target == CharacterPosition.LeanRight;
            StageMath.LeanPose pose = StageMath.Lean(right, FacingBody(body, right), frame);
            SetPresenter(pose.Rest, pose.Scale, peekSorting: true);
            avatarParent.rotation = UprightRotation() * Quaternion.Euler(0f, 0f, pose.Tilt);
            SetPeekFacing(target);
        }
        else if (StageMath.IsClose(target))
        {
            // Larger, at his side, his feet under the frame, facing the card
            // as at Left / Right — at his own sorting order, behind the cards.
            // (The solo close-up: alone, a little left of the middle, facing the camera as at Center.)
            bool right = target == CharacterPosition.CloseRight;
            StageMath.ClosePose pose = target == CharacterPosition.CloseCenter ? CloseSoloPose() : ClosePoseFor(right);
            SetPresenter(pose.Rest, pose.Scale, peekSorting: false);
            avatarParent.rotation = UprightRotation();
            if (characterRenderer != null) characterRenderer.flipX = right;
        }
        else
        {
            Transform rest = GetTransformForPosition(target);
            if (rest == null) return;
            SetPresenter(rest.position, 1f, peekSorting: false);
            avatarParent.rotation = rest.rotation;
            if (avatarSystem != null) avatarSystem.SetSwayBase(rest.position, rest.rotation);
            UpdateFacing(target);
        }
    }

    // A peek's pose, or a corner bust's. The corner bust is sized from the
    // REFERENCE outline (ReferenceBody), as the close stances are: the same
    // pose whatever face he has; the peek keeps the outline of the sprite
    // that is showing, as it always has.
    StageMath.PeekPose SmallPoseFor(CharacterPosition target, StageMath.Body body, StageMath.Frame frame)
    {
        bool right = StageMath.IsAtRight(target);
        if (!StageMath.IsCorner(target)) return StageMath.Peek(right, body, frame);
        StageMath.Body reference = ReferenceBody();
        return StageMath.Corner(right, right ? StageMath.Mirrored(reference) : reference, frame);
    }

    // A corner bust stands IN FRONT of what has the frame — which is the
    // point over a photo or a clip, and a loss over something that is read.
    // One warning per tag when it has come up over an article capture, or
    // over part of an X post or a wide card. It still shows.
    private int cornerTextWarnings;

    void WarnIfCornerCoversText(CharacterPosition corner)
    {
        if (!StageMath.IsCorner(corner) || currentPosition != corner) return;
        bool right = corner == CharacterPosition.CornerRight;
        StageMath.Body reference = ReferenceBody();
        StageMath.Frame frame = StageFrame();
        Rect his = StageMath.CornerCovers(right, StageMath.Corner(right, right ? StageMath.Mirrored(reference) : reference, frame), frame);

        string over = null;
        if (isShowingMedia && mediaIsFullFrame && mediaShownIsImage && mediaShownKind == MediaMotionMath.ShotKind.Article)
            over = "an article capture — its text is under him";
        else if (isShowingMedia && mediaIsFullFrame && mediaShownIsImage && mediaShownKind == MediaMotionMath.ShotKind.Post &&
                 mediaDisplay != null && FrameShares(mediaDisplay.rectTransform, mediaCanvas != null ? mediaCanvas.transform as RectTransform : null, out Rect post) &&
                 StageMath.BoxesOverlap(his, post))
            over = "the X post";
        else if (!handover && contentZoneController != null && contentZoneController.ActiveCard != null &&
                 !contentZoneController.ActiveCardIsFeature && !contentZoneController.ActiveCard.IsHiding &&
                 // (The card's ZONE, not the card: a card written on his beat is still sliding in from the side.)
                 FrameShares(contentZoneController.ActiveCard.transform.parent as RectTransform,
                             contentZoneController.contentZone != null ? contentZoneController.contentZone.parent as RectTransform : null, out Rect card) &&
                 StageMath.BoxesOverlap(his, card))
            over = $"the {contentZoneController.ActiveCardName} card";
        if (over == null) return;

        cornerTextWarnings++;
        Debug.LogWarning($"[Stage] t={StageClock():F2}s {{Position:{corner}}} came up over {over}: a corner bust covers the lower " +
                         $"{(right ? "right" : "left")} of the frame ({his.width:P0} × {his.height:P0}). Use it over a photo or a clip, " +
                         "or use a peek or a lean here.");
    }

    // A UI rect as shares of the frame (x from the left, y from the bottom).
    // canvas: the rect that IS the frame — the media canvas, which is also
    // the card zones' parent.
    static bool FrameShares(RectTransform rect, RectTransform canvas, out Rect shares)
    {
        shares = default;
        if (rect == null || canvas == null) return false;
        var f = new Vector3[4]; var r = new Vector3[4];
        canvas.GetWorldCorners(f);
        rect.GetWorldCorners(r);
        Vector3 across = f[3] - f[0], up = f[1] - f[0];
        float w = across.magnitude, h = up.magnitude;
        if (w < 1e-4f || h < 1e-4f) return false;
        across /= w; up /= h;
        float xMin = float.MaxValue, xMax = float.MinValue, yMin = float.MaxValue, yMax = float.MinValue;
        foreach (Vector3 c in r)
        {
            float x = Vector3.Dot(c - f[0], across) / w, y = Vector3.Dot(c - f[0], up) / h;
            xMin = Mathf.Min(xMin, x); xMax = Mathf.Max(xMax, x);
            yMin = Mathf.Min(yMin, y); yMax = Mathf.Max(yMax, y);
        }
        shares = Rect.MinMaxRect(xMin, yMin, xMax, yMax);
        return true;
    }

    // The close stance's pose for this take's presenter and side zones. His
    // outline is the REFERENCE one (ReferenceBody), so the stance is the same
    // shot whatever face he has when its tag fires.
    StageMath.ClosePose ClosePoseFor(bool right)
    {
        StageMath.Body body = ReferenceBody();
        float near = StageMath.DefaultCardZoneNear;
        if (contentZoneController != null && contentZoneController.TryGetOppositeZoneNear(out float measured)) near = measured;
        StageMath.ClosePose pose = StageMath.Close(right, right ? StageMath.Mirrored(body) : body, StageFrame(), near);
        if (pose.ScaledDown && !closeScaleWarned)
        {
            closeScaleWarned = true;
            Debug.LogWarning($"[Stage] The close stance is {pose.Scale:F2}×, not {StageMath.CloseScale:F1}×: at full size the presenter's outline " +
                             $"would reach the side card zone or hang more than {StageMath.CloseMaxOutsideShare:P0} out of the frame." +
                             (pose.TooSmall ? $" Under {StageMath.CloseMinScale:F1}× it hardly reads as a closer shot." : ""));
        }
        return pose;
    }
    private bool closeScaleWarned;

    // The tilt he RESTS at in a close stance in front of what has the frame
    // (StageMath.CloseOverTilt, signed), 0 everywhere else. Like the lean's,
    // it is a rest that is not upright: every way out sets him upright
    // (PlacePresenter, Park and each arriving leg do), and a slide-out that
    // starts from it carries it out of the frame instead of snapping it away.
    private float closeRestTilt;

    // {Position:CloseLeft,Over} / {Position:CloseRight,Over}: the close
    // stance, leaning into the frame. Called right after PlacePresenter has
    // put him in the upright pose.
    void LeanCloseStanceIn(CharacterPosition target)
    {
        if (avatarParent == null) return;
        bool right = target == CharacterPosition.CloseRight;
        StageMath.Body reference = ReferenceBody();
        StageMath.Body facing = right ? StageMath.Mirrored(reference) : reference;
        StageMath.ClosePose pose = StageMath.CloseTilted(ClosePoseFor(right), right, facing, StageFrame());
        avatarParent.position = new Vector3(pose.Rest.x, pose.Rest.y, avatarParent.position.z);
        avatarParent.rotation = UprightRotation() * Quaternion.Euler(0f, 0f, pose.Tilt);
        closeRestTilt = pose.Tilt;
    }

    // The solo close-up's pose, from the same reference outline.
    StageMath.ClosePose CloseSoloPose()
    {
        float markX = centerLocation != null ? centerLocation.position.x : float.NaN;
        StageMath.ClosePose pose = StageMath.CloseSolo(ReferenceBody(), StageFrame(), markX);
        if (pose.ScaledDown && !closeSoloScaleWarned)
        {
            closeSoloScaleWarned = true;
            Debug.LogWarning($"[Stage] The solo close-up is {pose.Scale:F2}×, not {StageMath.CloseSoloScale:F1}×: at full size the presenter's ears " +
                             "would reach the strip the chapter titles sit in, or his outline would leave the frame.");
        }
        return pose;
    }
    private bool closeSoloScaleWarned;

    // His outline for a pose that must not depend on the face he has: the
    // Neutral sprite's, at rest (no sway, hop or squash on it), facing right,
    // at scale 1. (PresenterBody measures the sprite that is showing, as it is
    // — the emotion sprites differ in width by half, and the idle sway turns
    // them.) Falls back to the showing sprite, turned to face right.
    StageMath.Body ReferenceBody()
    {
        if (avatarParent != null && avatarSystem != null &&
            avatarSystem.TryGetRestOutline(avatarParent, out Vector2 min, out Vector2 max))
        {
            var rest = new Vector2(Mathf.Abs(presenterRestScale.x), Mathf.Abs(presenterRestScale.y));
            Vector2 size = Vector2.Scale(max - min, rest);
            if (size.x >= 0.05f && size.y >= 0.05f)
                return new StageMath.Body { CentreOffset = Vector2.Scale((min + max) * 0.5f, rest), Size = size };
        }
        StageMath.Body now = PresenterBody();
        return characterRenderer != null && characterRenderer.flipX ? StageMath.Mirrored(now) : now;
    }

    // Leaves where he is (a slide off the nearest edge, or a drop from a peek),
    // then arrives: parked out of reach, head rising for a peek, or popping up
    // from below the frame at a full position. Time.deltaTime, like MoveAvatar.
    // A Left/Right/Center move that arrives while he is still on his way back
    // from Off or a peek: the old move code stops the coroutine, so the return
    // is completed here first — rest pose, full scale, rest sorting, and the
    // stage no longer "moving" (captions and waiting cards read that flag).
    void FinishStageTravelNow()
    {
        if (!stageMoving) return;
        if (movementCoroutine != null) { StopCoroutine(movementCoroutine); movementCoroutine = null; }
        stageRun = null;
        EndStageShape();
        stageMoving = false;
        presenterGliding = false;
        if (avatarParent != null && StageMath.IsFull(currentPosition))
            PlacePresenter(currentPosition, currentPosition);
    }

    // His outline at scale 1, measured while he has his own shape (a leg's
    // squash or lean would distort it — then the last good one is used).
    StageMath.Body StageBody()
    {
        if (!stageShaped || !stageBodyKnown)
        {
            stageBody = PresenterBody();
            stageBodyKnown = true;
        }
        return stageBody;
    }

    // One leg of a stage move, set up from where he is.
    sealed class StageLegRun
    {
        public StageLeg Leg;
        public Vector2 A, B;                    // the moved transform: where the leg starts and ends
        public float SizeA = 1f, SizeB = 1f;    // his size on the stage at each end (1, or a peek's scale)
        public bool EdgeIsFrame;                // the line that holds still: the frame's bottom edge (a peek) or his feet
        public float Edge;                      // the frame's bottom, or his feet below the transform at size 1
        public bool Sideways;                   // a slide-out through a side edge (he leans)
        public float Lean;                      // +1: leaning into the travel turns him counter-clockwise (to the left)
        public Quaternion Upright = Quaternion.identity;   // his rotation without any lean
        public bool EdgeIsSide;                 // a lean: the line that holds still is the frame's SIDE edge (Edge = its x)
        public float TiltA, TiltB;              // the tilt he RESTS at, at each end (a lean's 35°; 0 anywhere else)
        public Vector2 Carried = Vector2.one;   // the squash / stretch he had when the leg began…
        public float CarriedTilt;               // …and the lean: both eased away (StageMoves.CarryLeft)
        public System.Action AtHalf;            // a change of facing, made halfway
        public bool HalfDone;
        public bool EndsAtFull;                 // lands at Left / Right / Center: rest sorting, sway base
        public Transform Rest;
        public CharacterPosition ExitAs;        // the edge a leaving leg takes him through (Park needs it)
        public float T;                         // how far into the leg its NEXT frame is
        public int PosedFrame = -1;             // the frame it was last posed on
    }

    // Leaves where he is, then arrives. Every leg starts from the transform
    // as it is: his place, his size, and whatever squash and lean a cut-short
    // move left on him. finishFirst: the leg that was taking him out when this
    // move arrived — it carries on from the frame it had reached, as if nothing
    // had happened, and the legs follow it. Time.deltaTime, like MoveAvatar.
    IEnumerator StageTravel(List<StageLeg> legs, CharacterPosition target, CharacterPosition exitAs,
                            StageLegRun finishFirst = null)
    {
        StageMath.Frame frame = StageFrame();
        StageMath.Body body = StageBody();

        for (int i = finishFirst != null ? -1 : 0; i < legs.Count; i++)
        {
            StageLegRun run;
            float t = 0f;
            if (i < 0)
            {
                run = finishFirst;
                t = run.T;
                // (Already posed on this frame by the move it belonged to: its next frame is the next one.)
                if (run.PosedFrame == Time.frameCount) { stageRun = run; yield return null; }
            }
            else
            {
                StageLeg leg = legs[i];
                if (leg == StageLeg.Park)
                {
                    EndStageShape();
                    SetPresenter(StageMath.Park(exitAs, avatarParent.position), 1f, peekSorting: false);
                    avatarParent.rotation = UprightRotation();   // (a lean leaves tilted)
                    continue;
                }

                run = BeginStageLeg(leg, target, exitAs, frame, body);
                if (run == null) continue;
            }
            stageRun = run;

            float seconds = StageMath.LegSeconds(run.Leg);
            while (t < seconds)
            {
                PoseStageLeg(run, t);
                run.PosedFrame = Time.frameCount;
                t += Time.deltaTime;
                run.T = t;
                yield return null;
            }
            PoseStageLeg(run, seconds);
            stageShaped = false;
            stageRun = null;

            if (run.EndsAtFull)
            {
                SetPresenter(run.B, 1f, peekSorting: frontHeld);   // (a led arrival stays in front of the card that is still up)
                if (avatarSystem != null) avatarSystem.SetSwayBase(run.Rest.position, run.Rest.rotation);
            }
        }

        stageMoving = false;
        presenterGliding = false;
        // (What is under a corner bust is judged once he stands there: a card
        // or picture written on his beat is up by then.)
        if (StageMath.IsCorner(target)) WarnIfCornerCoversText(target);
    }

    // Sets a leg up from the transform as it is now. Legs that start out of
    // sight (a pop-up, a peek's rise) place him at their hidden start first;
    // every other leg starts exactly where and how he is.
    StageLegRun BeginStageLeg(StageLeg leg, CharacterPosition target, CharacterPosition exitAs,
                              StageMath.Frame frame, StageMath.Body body)
    {
        Vector2 here = avatarParent.position;
        Quaternion upright = stageShaped ? stageShapeRotation : avatarParent.rotation;
        var run = new StageLegRun
        {
            Leg = leg, A = here, B = here, SizeA = presenterUniform, SizeB = presenterUniform,
            Edge = body.CentreOffset.y - body.Size.y * 0.5f,   // his feet: the line a squash holds still
            Upright = upright,
            ExitAs = exitAs,
        };

        switch (leg)
        {
            case StageLeg.SlideOut:
                // Through a side edge (he leans into it), or down.
                run.Sideways = exitAs == CharacterPosition.Left || exitAs == CharacterPosition.Right;
                run.Lean = exitAs == CharacterPosition.Left ? 1f : -1f;
                run.B = StageMath.SlideOutTarget(exitAs, here, body, frame, presenterUniform);
                if (closeRestTilt != 0f)
                {
                    // Out of a close stance that leans into the frame: the tilt he
                    // rests at goes out with him (as a lean's does); Park sets him upright.
                    run.Upright = UprightRotation();
                    CarryShape(run);
                    TiltFromHereTo(run, run.CarriedTilt);
                    closeRestTilt = 0f;
                    break;
                }
                CarryShape(run);
                break;

            case StageLeg.DropFromPeek:
            case StageLeg.DropFromCorner:
                run.EdgeIsFrame = true;
                run.Edge = frame.Bottom;
                run.B = StageMath.BelowFrame(here, body, frame, presenterUniform);
                CarryShape(run);
                break;

            case StageLeg.RiseToPeek:
            case StageLeg.RiseToCorner:
            {
                StageMath.PeekPose pose = SmallPoseFor(target, body, frame);
                run.Upright = UprightRotation();
                SetPresenter(pose.Hidden, pose.Scale, peekSorting: true);
                avatarParent.rotation = run.Upright;
                SetPeekFacing(target);
                run.A = pose.Hidden;
                run.B = pose.Rest;
                run.SizeA = run.SizeB = pose.Scale;
                run.EdgeIsFrame = true;
                run.Edge = frame.Bottom;
                break;
            }

            case StageLeg.PopUp:
            {
                Transform rest = GetTransformForPosition(target);
                if (rest == null) return null;
                Vector2 r = rest.position;
                Vector2 below = StageMath.BelowFrame(r, body, frame);
                // In front of the card zones while he rises: a wide card that is
                // closing (or gliding to its side) on this beat fades BEHIND him —
                // on the first real take he came up behind a translucent Stat.
                SetPresenter(below, 1f, peekSorting: true);
                avatarParent.rotation = rest.rotation;
                UpdateFacing(target);
                run.A = below;
                run.B = r;
                run.SizeA = run.SizeB = 1f;
                run.Upright = rest.rotation;
                run.EndsAtFull = true;
                run.Rest = rest;
                break;
            }

            case StageLeg.ToFull:
            {
                // From where he is — sliding out of this mark, or popping up
                // at another — to his mark (never out of a peek or a lean: he
                // leaves those first). He keeps the peek's sorting order until
                // he lands.
                Transform rest = GetTransformForPosition(target);
                if (rest == null) return null;
                SetPresenterLayer(true);
                run.B = rest.position;
                run.SizeB = 1f;
                run.Upright = rest.rotation;
                run.AtHalf = () => UpdateFacing(target);
                run.EndsAtFull = true;
                run.Rest = rest;
                CarryShape(run);
                TiltFromHereTo(run, 0f);
                break;
            }

            case StageLeg.ToPeek:
            case StageLeg.ToCorner:
            {
                // Back up into the peek (or the corner bust) he was dropping out of, from where he is.
                StageMath.PeekPose pose = SmallPoseFor(target, body, frame);
                SetPresenterLayer(true);
                run.B = pose.Rest;
                run.SizeB = pose.Scale;
                run.EdgeIsFrame = true;
                run.Edge = frame.Bottom;
                run.AtHalf = () => SetPeekFacing(target);
                CarryShape(run);
                TiltFromHereTo(run, 0f);
                break;
            }

            case StageLeg.LeanIn:
            {
                // His head and one shoulder come in over the side edge, already tilted.
                bool right = target == CharacterPosition.LeanRight;
                StageMath.LeanPose pose = StageMath.Lean(right, FacingBody(body, right), frame);
                run.Upright = UprightRotation();
                SetPresenter(pose.Hidden, pose.Scale, peekSorting: true);
                avatarParent.rotation = run.Upright * Quaternion.Euler(0f, 0f, pose.Tilt);
                SetPeekFacing(target);
                run.A = pose.Hidden;
                run.B = pose.Rest;
                run.SizeA = run.SizeB = pose.Scale;
                run.TiltA = run.TiltB = pose.Tilt;
                run.EdgeIsSide = true;
                run.Edge = right ? frame.Right : frame.Left;
                break;
            }

            case StageLeg.LeanOut:
            {
                // Back out through the edge he leans over, as he is.
                bool right = exitAs == CharacterPosition.LeanRight || exitAs == CharacterPosition.Right;
                run.Upright = UprightRotation();
                run.B = StageMath.SlideOutTarget(right ? CharacterPosition.Right : CharacterPosition.Left,
                                                 here, body, frame, presenterUniform);
                run.EdgeIsSide = true;
                run.Edge = right ? frame.Right : frame.Left;
                CarryShape(run);
                TiltFromHereTo(run, run.CarriedTilt);   // he keeps the lean's tilt all the way out
                break;
            }

            case StageLeg.ToLean:
            {
                // Back into the lean he was pulling out of, from where he is.
                bool right = target == CharacterPosition.LeanRight;
                StageMath.LeanPose pose = StageMath.Lean(right, FacingBody(body, right), frame);
                SetPresenterLayer(true);
                run.Upright = UprightRotation();
                run.B = pose.Rest;
                run.SizeB = pose.Scale;
                run.EdgeIsSide = true;
                run.Edge = right ? frame.Right : frame.Left;
                run.AtHalf = () => SetPeekFacing(target);
                CarryShape(run);
                TiltFromHereTo(run, pose.Tilt);
                break;
            }

            default:
                return null;
        }

        stageShapeRotation = run.Upright;
        stageShaped = true;
        return run;
    }

    // What is on him as the leg begins — the squash, stretch and lean of a
    // move that was cut short — so the leg's first frame is the frame he is on.
    void CarryShape(StageLegRun run)
    {
        Vector3 own = presenterRestScale * presenterUniform, now = avatarParent.localScale;
        run.Carried = new Vector2(Mathf.Abs(own.x) > 1e-5f ? now.x / own.x : 1f,
                                  Mathf.Abs(own.y) > 1e-5f ? now.y / own.y : 1f);
        run.CarriedTilt = Mathf.DeltaAngle(run.Upright.eulerAngles.z, avatarParent.eulerAngles.z);
    }

    // The tilt he has now becomes the leg's own, turning into the tilt he
    // rests at where the leg ends (instead of being eased away as a leftover).
    static void TiltFromHereTo(StageLegRun run, float restTilt)
    {
        run.TiltA = run.CarriedTilt;
        run.TiltB = restTilt;
        run.CarriedTilt = 0f;
    }

    // One frame of a leg: StageMoves' pose for that time (how far along, how
    // stretched, how far leaning) — and, at the leg's end, exactly its end
    // with his own shape.
    void PoseStageLeg(StageLegRun run, float t)
    {
        float seconds = StageMath.LegSeconds(run.Leg);
        ApplyStagePose(run, t >= seconds ? StageMoves.Rest : StageMoves.For(run.Leg, t, run.Sideways),
                       t >= seconds ? 0f : StageMoves.CarryLeft(t));
    }

    // Puts one pose of a leg on the moved transform. His shape and lean ride
    // on the same transform as his place, so the Hop / Grow / Shrink and the
    // idle sway on the rig below it carry on underneath; the drop shadow is a
    // child of the sprite and follows. carry: how much of the shape he started
    // the leg with is still on him (1 → 0).
    void ApplyStagePose(StageLegRun run, StageMoves.Pose pose, float carry)
    {
        Vector2 p = Vector2.LerpUnclamped(run.A, run.B, pose.Travel);
        float size = Mathf.Lerp(run.SizeA, run.SizeB, pose.Travel);
        float tilt = pose.Tilt * run.Lean;
        float restTilt = Mathf.Lerp(run.TiltA, run.TiltB, pose.Travel);
        // The line that holds still while his shape changes: the frame's side
        // edge where a lean crosses it, its bottom edge under a peek, else his feet.
        p = run.EdgeIsSide ? StageMoves.HoldSideEdge(p, run.Edge, restTilt, pose.ScaleY)
          : StageMoves.HoldEdge(p, run.EdgeIsFrame ? run.Edge : p.y + run.Edge * size, pose.ScaleY, tilt);

        presenterUniform = size;
        avatarParent.position = new Vector3(p.x, p.y, avatarParent.position.z);
        Vector3 own = presenterRestScale * size;
        avatarParent.localScale = new Vector3(own.x * pose.ScaleX * Mathf.Lerp(1f, run.Carried.x, carry),
                                              own.y * pose.ScaleY * Mathf.Lerp(1f, run.Carried.y, carry), own.z);
        avatarParent.rotation = run.Upright * Quaternion.Euler(0f, 0f, restTilt + tilt + run.CarriedTilt * carry);

        if (!run.HalfDone && pose.Travel >= 0.5f)
        {
            run.HalfDone = true;
            run.AtHalf?.Invoke();
        }
    }

    // A {Black} is a hard cut to nothing: the devices that sit on top of the
    // scene for a beat end with it — a Clipping pile, a {Name:} label, a {Pop:}
    // phrase. (The older full-screen cards stay under the black, as before.)
    void StageOnBlack()
    {
        FinishCoveredExit("a {Black} covers the frame");
        if (contentZoneController != null) contentZoneController.ClearClippingForBlack();
        CloseStageOverlays("{Black}");
    }

    // The {Name:} label and the {Pop:} phrase both end early on a transition
    // (at its covered midpoint), a {Black} and an extreme close-up.
    void CloseStageOverlays(string by, float startedBefore = float.PositiveInfinity)
    {
        // startedBefore: a transition passes its own trigger time, so a label
        // or phrase written ON the transition line (same T=) is left alone —
        // judged by the tag's own T=, not by the clock: the cover lands about
        // a third of a second after the transition's T=.
        if (nameLabel != null) nameLabel.CloseNow(by, startedBefore);
        if (pop != null) pop.EndNow(by, startedBefore);
    }

    // -----------------------------------------------------------------------
    // His screen time, and the empty-stage fault
    // -----------------------------------------------------------------------

    private StageMeter stageMeter;
    private EmptyStageWatch emptyStage;
    private bool stageRunning, stageReported;
    private float stageLastVoiceTime = float.NaN;
    private int mediaHandoverIdleFrames;

    void Update()
    {
        StepHandover();
        StepFrontHold();
        StepCoveredExit();
        StepStageMeter();

        // A held-over image whose successor never came (blocked, missing) must not stay up.
        if (mediaHandoverPending && !isShowingMedia)
        {
            if (++mediaHandoverIdleFrames > 3) ReleaseMediaHandover(hide: true);
        }
        else mediaHandoverIdleFrames = 0;
    }

    void StepStageMeter()
    {
        if (stageMeter == null || stageReported || voiceAudio == null) return;

        if (!voiceAudio.isPlaying)
        {
            // Not the recorder's warm-up gap (the voice restarts from 0 after
            // it): the clip has run to its end.
            AudioClip clip = voiceAudio.clip;
            if (stageRunning && clip != null && stageLastVoiceTime >= clip.length - 0.5f)
                FinishStageRun();
            return;
        }

        float t = voiceAudio.time;
        if (stageRunning && t < stageLastVoiceTime - 0.05f)
        {
            // The voice restarted (the recorder's warm-up): count from the real start.
            stageMeter = new StageMeter();
            emptyStage = new EmptyStageWatch();
            stageRunning = false;
        }
        float dt = stageRunning ? Mathf.Max(0f, t - stageLastVoiceTime) : 0f;
        stageRunning = true;
        stageLastVoiceTime = t;

        stageMeter.Add(dt, StageState(), StageMath.IsClose(currentPosition));
        if (handover) handoverSeconds += dt;
        string warning = emptyStage.Step(t, dt, StageIsEmpty());
        if (warning != null) Debug.LogWarning(warning);
    }

    MugsOnScreen StageState()
    {
        if (currentPosition == CharacterPosition.Off) return MugsOnScreen.Off;
        if (StageMath.IsLean(currentPosition)) return MugsOnScreen.Lean;
        if (StageMath.IsCorner(currentPosition)) return MugsOnScreen.Corner;
        if (StageMath.IsPeek(currentPosition)) return MugsOnScreen.Peek;
        // In front of a card he is on screen even where that card would cover him. Black still does.
        if (handover) return IsBlackShowing ? MugsOnScreen.Covered : MugsOnScreen.Full;
        bool covered = IsBlackShowing ||
                       (contentZoneController != null && contentZoneController.ActiveCardCoversPresenter);
        return covered ? MugsOnScreen.Covered : MugsOnScreen.Full;
    }

    // He is off and nothing carries the frame: no card (up or queued), no
    // image or clip, no black, no transition, no Echo, no Pop. A {Name:} label
    // on its own is not content, and the captions aren't either.
    bool StageIsEmpty()
    {
        if (!IsPresenterOff) return false;
        if (contentZoneController != null && contentZoneController.HasActiveOrQueuedCard) return false;
        if (isShowingMedia || mediaHandoverPending || IsBlackShowing || IsEchoShowing || IsPopShowing) return false;
        if (screenTransitionController != null && screenTransitionController.IsBusy) return false;
        return true;
    }

    void FinishStageRun()
    {
        if (stageReported || stageMeter == null) return;
        stageReported = true;

        string warning = emptyStage != null ? emptyStage.Finish() : null;
        if (warning != null) Debug.LogWarning(warning);

        Debug.Log(stageMeter.Line());
        float total = Mathf.Max(stageMeter.Total, 1e-6f);
        StageReport.Last = new StageReport
        {
            Seconds = stageMeter.Total,
            OnScreenShare = stageMeter.OnScreenShare,
            PeekShare = stageMeter.PeekShare,
            OffShare = stageMeter.OffSeconds / total,
            CoveredShare = stageMeter.CoveredSeconds / total,
            OffCount = stageMeter.OffCount,
            PeekCount = stageMeter.PeekCount,
            LeanCount = stageMeter.LeanCount,
            CornerCount = stageMeter.CornerCount,
            CornerTextWarnings = cornerTextWarnings,
            EmptyStageWarnings = emptyStage != null ? emptyStage.Warnings : 0,
            LongestEmptySeconds = emptyStage != null ? emptyStage.LongestSeconds : 0f,
            IgnoredZooms = stageIgnoredZooms,
            OpenedWithoutMugs = openedWithoutPresenter,
            SideMove = sideMoveDash ? "dash" : "glide",
            HoldCount = PresenterHolds.Count,
            HoldSeconds = PresenterHolds.TotalSeconds,
            LongestHoldSeconds = PresenterHolds.LongestSeconds,
            HandoverCount = handoverCount,
            HandoverSeconds = handoverSeconds,
            CloseCount = stageMeter.CloseCount,
            CloseSeconds = stageMeter.CloseSeconds,
            LedArrivals = stageLedArrivals,
            ShortenedLeads = stageShortenedLeads,
        };
    }

    // -----------------------------------------------------------------------
    // Media on the wide stage: full frame, runs that cut, the push-in, ,Scroll
    // -----------------------------------------------------------------------

    private enum MediaMotion { None, PushIn, Scroll, PostPush, PostScroll, ArticleScroll }

    private bool mediaIsFullFrame;
    private MediaMotion mediaMotion;
    private Rect mediaCoverUv = new Rect(0f, 0f, 1f, 1f);
    private float mediaMotionClock;      // seconds this media has been up
    private float mediaMotionDuration;   // > 0: timed; 0: held
    private float mediaVisibleShare = 1f;
    private Vector2 mediaFocus = MediaMotionMath.CentreFocus;
    private float mediaPushMax = MediaMotionMath.PushInMax;

    // A screenshot at full frame (MediaMotionMath, "Screenshots at full
    // frame"): an article_… capture keeps its top; an x_post_… is shown whole,
    // or scrolls when it is too tall to read whole.
    private MediaMotionMath.PostLayout mediaPost;
    private float mediaPageTravel;                      // an article's scroll, in frame heights
    private bool mediaPostScaled;                       // the display's scale is the post's push: put it back
    private Vector3 mediaDisplayOwnScale = Vector3.one;
    // The post itself inside each post image (the part that isn't see-through),
    // measured once — before the take for every image the script names.
    private readonly Dictionary<string, RectInt> postBounds =
        new Dictionary<string, RectInt>(System.StringComparer.OrdinalIgnoreCase);

    /// <summary>What kind of picture a media name is: its name says it, or the posts folder it is found in.</summary>
    MediaMotionMath.ShotKind ShotKindOf(string mediaName)
    {
        MediaMotionMath.ShotKind kind = MediaMotionMath.KindFor(mediaName);
        if (kind != MediaMotionMath.ShotKind.Photo || string.IsNullOrWhiteSpace(mediaName)) return kind;
        string path = null;
        try { path = ResolveImagePath(mediaName); } catch (System.ArgumentException) { }
        if (path == null) return kind;
        return MediaMotionMath.KindFor(mediaName, System.IO.Path.GetFileName(System.IO.Path.GetDirectoryName(path)), twitterPostsSubfolder);
    }

    // Called for every image decoded before the take: a post's bounds are
    // measured here, so nothing reads 7 million pixels while the recorder runs.
    void NotePreloadedShot(string mediaName, Texture2D tex)
    {
        if (tex != null && ShotKindOf(mediaName) == MediaMotionMath.ShotKind.Post)
            PostBoundsOf(mediaName, tex);
    }

    RectInt PostBoundsOf(string mediaName, Texture2D tex)
    {
        if (tex == null) return new RectInt(0, 0, 0, 0);
        if (postBounds.TryGetValue(mediaName, out RectInt known) && known.width > 0) return known;
        // (A Resources import isn't readable: its whole rectangle, then.)
        RectInt bounds = tex.isReadable
            ? MediaMotionMath.OpaqueBounds(tex.GetPixels32(), tex.width, tex.height)
            : new RectInt(0, 0, tex.width, tex.height);
        postBounds[mediaName] = bounds;
        return bounds;
    }

    // The display's own scale back, after a post's push.
    void EndPostScale()
    {
        if (!mediaPostScaled) return;
        mediaPostScaled = false;
        if (mediaDisplay != null) mediaDisplay.rectTransform.localScale = mediaDisplayOwnScale;
    }

    // A run: the full-frame media that just ended stays on the slot until the
    // one that replaces it has a texture to show, so the change is a cut with
    // no frame of background between them.
    private bool mediaHandoverPending;
    private Object mediaHandoverOwned;   // a disk texture or a clip's RenderTexture to free on the cut

    /// <summary>True while a full-frame image or clip is on screen (or held over for a cut).</summary>
    public bool IsMediaFullFrame => (isShowingMedia && mediaIsFullFrame) || mediaHandoverPending;

    // The slot for this media: the frame while the stage is wide, else the
    // authored side slot. Called from ShowDisplay once the texture is set.
    void ShowDisplayOnStage(MediaMarkerData marker, bool onRight)
    {
        RectTransform rt = mediaDisplay.rectTransform;
        Texture tex = mediaDisplay.texture;
        bool isImage = marker.mediaType == MediaType.IMAGE;
        mediaShownIsImage = isImage;
        float timed = marker.holdsOpen || !isImage ? 0f
                    : marker.displayDuration > 0f ? marker.displayDuration : DefaultMediaSeconds;

        // ",Cut" on its tag (MugsTech.Style.TagCut): there on its frame and
        // holding still — or, written ",Push,Cut", keeping Classic's own motion.
        mediaShownCut = marker.cut;
        mediaPushes = StagePrefs.PushIn && TagCut.PicturePushesIn(marker.cut, marker.keepsMotion, VideoStyle.Active);
        mediaPagesDown = TagCut.PageScrollsInSteps(marker.cut, marker.keepsMotion, VideoStyle.Active);

        mediaMotion = MediaMotion.None;
        mediaMotionClock = 0f;
        mediaMotionDuration = timed;
        mediaCoverUv = new Rect(0f, 0f, 1f, 1f);
        mediaFocus = MediaMotionMath.FocusFor(marker.mediaName);
        mediaPushMax = MediaMotionMath.PushInMax;
        EndPostScale();
        MediaDisplayShadow.CutoutShownWhole = null;

        if (IsStageWide)
        {
            // The frame — or, for an article in a Video style that lays it on
            // the page as a sheet, the frame's own shape a little smaller
            // (Classic: the whole frame, as it always was).
            float inset = (1f - ArticleFrameShare(marker)) * 0.5f;
            rt.anchorMin = new Vector2(inset, inset);
            rt.anchorMax = new Vector2(1f - inset, 1f - inset);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            mediaIsFullFrame = true;
        }
        else
        {
            ApplyMediaSide(onRight);
            mediaIsFullFrame = false;
            // A page that scrolls keeps the whole authored slot (it is fitted
            // to the slot's width, not letterboxed to its own shape).
            if (marker.scroll && isImage && mediaDisplayBaseSize.x > 0f)
                rt.sizeDelta = mediaDisplayBaseSize;
        }

        Rect slot = rt.rect;
        float slotW = slot.width > 1f ? slot.width : 1920f, slotH = slot.height > 1f ? slot.height : 1080f;

        if (marker.scroll && isImage)
        {
            float share = MediaMotionMath.VisibleShare(slotW, slotH, tex.width, tex.height);
            if (MediaMotionMath.CanScroll(share))
            {
                mediaMotion = MediaMotion.Scroll;
                mediaVisibleShare = share;
            }
            else
            {
                Debug.LogWarning($"[Media] {{Image:{marker.mediaName},…,Scroll}}: the image ({tex.width}×{tex.height}) is not " +
                                 "taller than its slot at that width — shown without scrolling.");
                if (!mediaIsFullFrame) FitDisplayToAspect(tex.width, tex.height);
            }
        }

        // A screenshot is text: it is never cropped the way a photo is. (An
        // explicit ,Scroll is the author's own framing and stays as written.)
        MediaMotionMath.ShotKind kind = isImage && mediaIsFullFrame && mediaMotion != MediaMotion.Scroll
            ? ShotKindOf(marker.mediaName) : MediaMotionMath.ShotKind.Photo;
        string shown = null;
        mediaShownKind = kind;

        if (kind == MediaMotionMath.ShotKind.Post)
        {
            // The post itself, whole and centred on the backdrop — or, too tall
            // to read whole, at a readable width in a column the frame's height.
            mediaPost = MediaMotionMath.LayoutPost(slotW, slotH, tex.width, tex.height,
                                                   PostBoundsOf(marker.mediaName, tex as Texture2D));
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = mediaPost.SlotSize;
            mediaCoverUv = mediaPost.Uv;
            if (mediaPost.Scrolls)
            {
                mediaMotion = MediaMotion.PostScroll;
                float needs = MediaMotionMath.PostSecondsNeeded(mediaPost.TravelFrames);
                shown = $"a tall post: readable, scrolling {mediaPost.TravelFrames * slotH:F0} px";
                if (timed > 0f && timed < needs - 0.05f)
                    Debug.LogWarning($"[Media] {{Image:{marker.mediaName},{timed:0.##}}}: the post is too tall to show whole, so it scrolls — " +
                                     $"{mediaPost.TravelFrames * slotH:F0} px in {timed:0.##} s is too fast to read. " +
                                     $"Give it at least {Mathf.Ceil(needs):F0} s, or hold it with ,Start … {{Image:End}}.");
            }
            else
            {
                if (mediaPushes) mediaMotion = MediaMotion.PostPush;
                MediaDisplayShadow.CutoutShownWhole = tex;   // the display is the post's own rectangle: it casts the cards' shadow
                shown = $"a post, whole: {mediaPost.SlotSize.x / slotW:P0} of the frame's width";
            }
        }
        else if (mediaMotion != MediaMotion.Scroll && mediaIsFullFrame)
        {
            float aspect = (float)tex.width / Mathf.Max(1, tex.height);
            if (kind == MediaMotionMath.ShotKind.Article)
            {
                // Fills the frame like a photo, but starts on its TOP — masthead
                // and headline — and then scrolls down slowly to show the rest.
                mediaCoverUv = MediaMotionMath.CoverUvKeepTop(aspect, slotW / slotH);
                mediaVisibleShare = MediaMotionMath.VisibleShare(slotW, slotH, tex.width, tex.height);
                mediaPageTravel = MediaMotionMath.PageTravelFrames(mediaVisibleShare);
                if (mediaPageTravel > 0f)
                {
                    mediaMotion = MediaMotion.ArticleScroll;
                    shown = $"an article: from its top, scrolling {mediaPageTravel * slotH:F0} px in {MediaMotionMath.ArticleScrollSeconds(mediaPageTravel):F1} s";
                }
                else
                {
                    // Not taller than the frame: nothing to scroll to. A slight push-in that holds the top edge.
                    mediaFocus = MediaMotionMath.ArticleFrameFocus;
                    mediaPushMax = MediaMotionMath.ArticlePushInMax;
                    shown = "an article: its top kept";
                }
            }
            else if (isImage && ShownWholeAsDrawing(marker.mediaName))
            {
                // One of the creator's drawings, in a Video style that never
                // crops them: fitted inside the frame, on the page (a drawing
                // of the frame's own shape fills it exactly).
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.anchoredPosition = Vector2.zero;
                rt.sizeDelta = MediaMotionMath.ContainSize(slotW, slotH, tex.width, tex.height);
                shown = $"a drawing, whole: {rt.sizeDelta.x / slotW:P0} × {rt.sizeDelta.y / slotH:P0} of the frame";
            }
            else mediaCoverUv = MediaMotionMath.CoverUv(aspect, slotW / slotH);
            if (mediaMotion == MediaMotion.None && isImage && mediaPushes) mediaMotion = MediaMotion.PushIn;
        }
        // A picture that came with a marks file: its layer and — when it
        // scrolls and marks are written for it — its route (…Marks.cs).
        BeginMediaMarks(marker, tex);
        if (mediaRoute != null)      // (the log line below: it no longer goes from its top to its bottom)
            shown = (kind == MediaMotionMath.ShotKind.Article ? "an article" : kind == MediaMotionMath.ShotKind.Post ? "a tall post" : "a page") +
                    ": from its top, to each of its marks";
        ApplyMediaMotion();
        StepMediaMarks();

        // A screenshot's thin outline, in a Video style that draws one: an
        // article anywhere; a post where the display is the post's own rectangle.
        // (Asked only where the style draws one: Classic looks nothing up for it.)
        SetMediaOutline(VideoStyle.Active.ScreenshotOutlinePx > 0f && isImage &&
                        (mediaIsFullFrame ? kind != MediaMotionMath.ShotKind.Photo
                                          : ShotKindOf(marker.mediaName) == MediaMotionMath.ShotKind.Article));

        // A run cuts to its next item; in a Video style whose media doesn't
        // animate, every image and clip is there on its frame — and so is
        // one written with ",Cut".
        bool run = mediaHandoverPending && mediaIsFullFrame;
        bool cut = TagCut.MediaEntersOnCut(run, marker.cut, VideoStyle.Active);
        ReleaseMediaHandover(hide: false);
        mediaDisplay.gameObject.SetActive(true);
        // {Position:Off,Cut} is waiting for this picture: it comes in OVER him.
        LiftMediaOverPresenter(coveredExit.active && mediaIsFullFrame && kind != MediaMotionMath.ShotKind.Post);

        string what = $"{{{(isImage ? "Image" : "Video")}:{marker.mediaName}}}";
        if (cut)
        {
            // The next item of a run: on the frame, no slide, no fade.
            if (mediaEntrySequence != null && mediaEntrySequence.IsActive()) mediaEntrySequence.Kill();
            mediaEntrySequence = null;
            if (mediaDisplayGroup != null) mediaDisplayGroup.alpha = 1f;
            Debug.Log($"[Media] t={StageClock():F2}s {what} cut in (" +
                      (mediaIsFullFrame ? "full frame" : onRight ? "right slot" : "left slot") +
                      (run ? ", a media run" : "") + (marker.cut ? (marker.keepsMotion ? ", ,Push,Cut" : ", ,Cut") : "") +
                      (shown != null ? "; " + shown : "") + ")");
        }
        else if (mediaIsFullFrame)
        {
            PlayMediaEntryFullFrame(onRight ? EntryDirection.FromRight : EntryDirection.FromLeft);
            Debug.Log($"[Media] t={StageClock():F2}s {what} shown full frame" +
                      (shown != null ? $" ({shown})"
                       : mediaMotion == MediaMotion.Scroll ? " (scrolling)" : mediaMotion == MediaMotion.PushIn ? " (push-in)" : ""));
        }
        else
        {
            PlayMediaEntry(onRight ? EntryDirection.FromRight : EntryDirection.FromLeft);
            if (mediaMotion == MediaMotion.Scroll)
                Debug.Log($"[Media] t={StageClock():F2}s {what} shown scrolling ({(onRight ? "right" : "left")} slot)");
        }
    }

    // The side entry without its overshoot or idle float: an image that fills
    // the frame must never bare the frame's edge once it has landed.
    void PlayMediaEntryFullFrame(EntryDirection dir)
    {
        if (mediaEntrySequence != null && mediaEntrySequence.IsActive())
            mediaEntrySequence.Kill();

        CardEntryAnimator anim = CardEntryAnimator.Instance;
        RectTransform rt = mediaDisplay.rectTransform;
        float width = rt.rect.width > 1f ? rt.rect.width : 1920f;
        Vector2 endPos = rt.anchoredPosition;
        Vector2 startOffset = new Vector2(dir == EntryDirection.FromRight ? width : -width, 0f);

        RectTransform parent = rt.parent as RectTransform;
        if (parent != null)
        {
            Matrix4x4 m = parent.localToWorldMatrix;
            if (m.m00 * m.m11 - m.m01 * m.m10 < 0f) startOffset.x = -startOffset.x;
        }

        rt.anchoredPosition = endPos + startOffset;
        if (mediaDisplayGroup != null) mediaDisplayGroup.alpha = 0f;

        Sequence seq = DOTween.Sequence()
            .Join(rt.DOAnchorPos(endPos, anim.defaultSlideDuration).SetEase(Ease.OutCubic));
        if (mediaDisplayGroup != null)
            seq.Join(mediaDisplayGroup.DOFade(1f, anim.DefaultEntryFadeDuration).SetEase(Ease.OutQuad));
        mediaEntrySequence = seq;
    }

    // The picture on the slot now: written with ",Cut" (it then holds still
    // and goes on its cut, even in front of him), whether it may push in
    // ("Push in on full-frame images": the main-menu switch, in a Video style
    // whose media pushes in at all, not after a plain ,Cut), and whether a
    // page goes down in page-down jumps. Set as each one is shown.
    private bool mediaShownCut;
    // What kind of picture the full-frame media is (a photo, an article capture, an X post): a corner bust asks.
    private MediaMotionMath.ShotKind mediaShownKind = MediaMotionMath.ShotKind.Photo;
    private bool mediaPushes;
    private bool mediaPagesDown;

    // A scroll's progress as this picture shows it: smooth, or — in a Video
    // style without motion, or after a plain ",Cut" — held on page-down stops
    // (the same page at the same moments).
    float Paged(float progress, float travelFrames) =>
        mediaPagesDown ? MediaMotionMath.PageDownProgress(progress, travelFrames) : progress;

    // One frame of the media's own motion (called from the display loops).
    void StepMediaMotion(float dt)
    {
        mediaMotionClock += Mathf.Max(0f, dt);
        // (Only a picture with marks, a route or a pointer on it: nothing for any other.)
        bool overlays = MediaMarksUp || mediaRoute != null || MediaPointerUp;
        if (overlays) AdvanceMediaOverlays(dt);
        if (mediaMotion != MediaMotion.None) ApplyMediaMotion();
        if (overlays)
        {
            StepMediaMarks();                        // its marks, for the window it shows now
            StepMediaPointer();                      // …and its pointer
        }
    }

    void ApplyMediaMotion()
    {
        if (mediaDisplay == null) return;
        switch (mediaMotion)
        {
            case MediaMotion.PushIn:
                mediaDisplay.uvRect = MediaMotionMath.PushUv(mediaCoverUv,
                    MediaMotionMath.PushScaleAt(mediaMotionClock, mediaMotionDuration, mediaPushMax), mediaFocus);
                break;
            case MediaMotion.PostPush:
            {
                // The whole card grows a little: it has room around it, so nothing is cropped.
                RectTransform rt = mediaDisplay.rectTransform;
                if (!mediaPostScaled) { mediaDisplayOwnScale = rt.localScale; mediaPostScaled = true; }
                mediaDisplay.uvRect = mediaCoverUv;
                rt.localScale = mediaDisplayOwnScale *
                    MediaMotionMath.PushScaleAt(mediaMotionClock, mediaMotionDuration, MediaMotionMath.PostPushInMax);
                break;
            }
            // (A page that has marks written for it goes to each mark instead
            // of from its top to its bottom on its own clock: mediaRoute.)
            case MediaMotion.PostScroll:
                mediaDisplay.uvRect = MediaMotionMath.PostScrollUv(mediaPost, mediaRoute != null
                    ? MediaRouteProgress(mediaPost.TravelFrames)
                    : Paged(MediaMotionMath.PostScrollProgress(mediaMotionClock, mediaMotionDuration, mediaPost.TravelFrames),
                            mediaPost.TravelFrames));
                break;
            case MediaMotion.ArticleScroll:
                mediaDisplay.uvRect = MediaMotionMath.ScrollUv(mediaVisibleShare, mediaRoute != null
                    ? MediaRouteProgress(mediaPageTravel)
                    : Paged(MediaMotionMath.ArticleScrollProgress(mediaMotionClock, mediaPageTravel), mediaPageTravel));
                break;
            case MediaMotion.Scroll:
                mediaDisplay.uvRect = MediaMotionMath.ScrollUv(mediaVisibleShare, mediaRoute != null
                    ? MediaRouteProgress(MediaMotionMath.PageTravelFrames(mediaVisibleShare))
                    : Paged(MediaMotionMath.ScrollProgress(mediaMotionClock, mediaMotionDuration, mediaVisibleShare),
                            MediaMotionMath.PageTravelFrames(mediaVisibleShare)));
                break;
            default:
                mediaDisplay.uvRect = mediaCoverUv;
                break;
        }
    }

    // True when the media ending now should stay up for the one that is due:
    // both full frame, the stage still wide, nothing else claiming the frame.
    bool NextMediaCutsIn()
    {
        if (!mediaIsFullFrame || !IsStageWide) return false;
        int next = lastTriggeredMediaMarker + 1;
        if (mediaMarkers == null || next >= mediaMarkers.Count || voiceAudio == null) return false;
        MediaMarkerData m = mediaMarkers[next];
        if (m.endsMedia || voiceAudio.time < m.triggerTime) return false;
        if (IsCloseUpHeld || IsCloseUpCutImminent || StageChangeIsDue()) return false;
        if (contentZoneController != null && contentZoneController.IsCardActive) return false;
        return true;
    }

    // A timed full-frame image is cut by a held image or a clip arriving (a
    // run); in the side layout a timed image still holds for its duration.
    bool TimedImageIsCutByARun()
    {
        if (!NextMediaCutsIn()) return false;
        MediaMarkerData m = mediaMarkers[lastTriggeredMediaMarker + 1];
        return m.holdsOpen || m.mediaType == MediaType.VIDEO;
    }

    void HoldMediaForCut(Object owned, MediaMarkerData marker)
    {
        if (mediaMotionClock < MediaMotionMath.MinRunImageSeconds)
            Debug.LogWarning($"[Media] {{{(marker.mediaType == MediaType.IMAGE ? "Image" : "Video")}:{marker.mediaName}}} was replaced " +
                             $"{mediaMotionClock:F2}s after it appeared — under {MediaMotionMath.MinRunImageSeconds:F1}s is too short to read. Shown anyway.");
        ReleaseMediaHandover(hide: false);
        mediaHandoverPending = true;
        mediaHandoverOwned = owned;
        mediaHandoverIdleFrames = 0;
        mediaMotion = MediaMotion.None;   // it holds its last frame until the cut
    }

    void ReleaseMediaHandover(bool hide)
    {
        if (mediaHandoverOwned != null) Destroy(mediaHandoverOwned);
        mediaHandoverOwned = null;
        if (!mediaHandoverPending) return;
        mediaHandoverPending = false;
        if (hide) ResetMediaSlot();
    }

    // Puts the slot back as the scene authored it (left side, full size, whole
    // texture, opaque) and hides it.
    void ResetMediaSlot()
    {
        if (mediaHandoverOwned != null) Destroy(mediaHandoverOwned);
        mediaHandoverOwned = null;
        mediaHandoverPending = false;
        mediaIsFullFrame = false;
        mediaMotion = MediaMotion.None;
        mediaShownKind = MediaMotionMath.ShotKind.Photo;
        MediaDisplayShadow.CutoutShownWhole = null;
        SetMediaOutline(false);
        EndMediaMarks();
        if (mediaDisplay == null) return;

        EndPostScale();
        LiftMediaOverPresenter(false);
        ApplyMediaSide(false);
        if (mediaDisplayBaseSize.x > 0f && mediaDisplayBaseSize.y > 0f)
            mediaDisplay.rectTransform.sizeDelta = mediaDisplayBaseSize;
        mediaDisplay.uvRect = new Rect(0f, 0f, 1f, 1f);
        if (mediaDisplayGroup != null) mediaDisplayGroup.alpha = 1f;

        // Drop the texture before hiding: whatever it points at is about to be
        // destroyed, and a RawImage holding a dead texture is the white quad
        // again the next time something activates it.
        mediaDisplay.texture = null;
        mediaDisplay.gameObject.SetActive(false);
    }
}
