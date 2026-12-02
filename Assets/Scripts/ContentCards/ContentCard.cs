using UnityEngine;
using DG.Tweening;
using System;
using MugsTech.Style;

/// <summary>
/// Abstract base class for all content zone cards.
/// Self-building: each card constructs its own UI hierarchy in Awake.
/// Handles fade in/out animations via DOTween, duration timing, and self-cleanup.
///
/// Animation timing & overshoot curve come from <see cref="CardEntryAnimator"/>.
/// To tweak the curve, slide duration, fade duration, or pick an entry direction
/// per card type, edit the CardEntryAnimator component (lives on the
/// ContentZoneController GameObject by default).
/// </summary>
[RequireComponent(typeof(CanvasGroup))]
[RequireComponent(typeof(RectTransform))]
public abstract class ContentCard : MonoBehaviour
{
    protected CanvasGroup canvasGroup;
    protected RectTransform rectTransform;

    /// <summary>Called by ContentZoneController after hide animation finishes.</summary>
    public Action OnHideComplete;

    protected Sequence currentSequence;

    // Direction set by ContentZoneController before Show() is called. Used as
    // a fallback when the animator's per-card row has Override Direction off.
    private EntryDirection runtimeDirection = EntryDirection.FromBottom;

    // Per-event forced direction from a "{Tag:...,Left|Right}" suffix in the
    // script. When set it wins over BOTH the animator's per-card override and the
    // runtime direction — it's an explicit author choice for this one card.
    // null = no suffix; resolve direction the usual way.
    private EntryDirection? eventDirectionOverride = null;

    // +1 normally; -1 when the parent zone is horizontally mirrored (a 180°
    // Y-rotation or negative X-scale somewhere above it — the scene renders
    // mirrored for recording). ContentZoneController sets this from the SAME
    // reflection test it uses to flip the card's own X scale so text reads
    // correctly. That counter-scale fixes the card's graphics but NOT its slide:
    // the slide animates anchoredPosition in the still-mirrored zone space, so a
    // "FromLeft" entry would visually come in from the right. We negate the
    // horizontal start offset to bring the on-screen motion back in line.
    private float parentMirrorSign = 1f;

    /// <summary>
    /// Concrete card type — used by <see cref="CardEntryAnimator"/> to look up
    /// per-card direction & timing.
    /// </summary>
    protected abstract ContentCardType CardType { get; }

    // ---- The wide stage (Mugs off or peeking) ---------------------------------
    // A side card is then drawn in the centred, wider slot. Its rect is all a
    // card needs to re-fit itself (every size scales with the card's width);
    // these two are for the few sizes tied to the FRAME instead — the wide
    // Stat's capitals, the wide Quote's type-on.

    /// <summary>True while this card sits in the wide slot.</summary>
    public bool IsWideLayout { get; private set; }
    /// <summary>The frame's height in card px (0 when unknown).</summary>
    public float StageFrameHeight { get; private set; }

    /// <summary>Set by ContentZoneController before Initialize, and again when the stage changes under an open card.</summary>
    public void SetStageLayout(bool wide, float frameHeight)
    {
        bool changed = wide != IsWideLayout;
        IsWideLayout = wide;
        StageFrameHeight = frameHeight;
        if (changed) OnStageLayoutChanged();
    }

    /// <summary>The card moved between the side slot and the wide slot while open.</summary>
    protected virtual void OnStageLayoutChanged() { }

    // The wide slot is 44 % wider than the side card but hardly taller, so a
    // card laid out at the full width's scale can run out of height (on the
    // first real take a wide Compare's source line fell off the card). In the
    // wide layout the scale is therefore stepped down until the card's own
    // layout report says the content fits — never below the scale at which the
    // side card itself fits. The side layout never multiplies by this.
    private float wideFit = 1f;

    /// <summary>Reference px → this card's px: <c>CardTypography.ScaleFor</c>, fitted to the slot's height in the wide layout.</summary>
    protected float LayoutScale(Vector2 size) =>
        IsWideLayout ? CardTypography.ScaleFor(size) * wideFit : CardTypography.ScaleFor(size);

    /// <summary>The wide layout's scale relative to the full-width scale (1 = nothing had to shrink).</summary>
    public float WideFit => IsWideLayout ? wideFit : 1f;

    /// <summary>Lays the card out for the wide slot: at full scale first, then smaller until <paramref name="report"/> fits.</summary>
    protected void FitWide(System.Action layoutOnce, System.Func<CardTypography.Report> report)
    {
        Vector2 size = CardTypography.CardSize(rectTransform);
        float full = CardTypography.ScaleFor(size);
        float floor = full > 0f ? Mathf.Min(1f, size.y / CardTypography.ReferenceCardHeight / full) : 1f;
        wideFit = 1f;
        layoutOnce();
        for (int i = 0; i < 10; i++)
        {
            CardTypography.Report r = report();
            // Strictly inside (and a hair under): the cards warn when their group
            // exceeds the inner height at all, so "641 of 641 px" must not happen.
            if (r == null || r.InnerHeight <= 0f || r.GroupHeight <= r.InnerHeight - 1f || wideFit <= floor + 1e-3f) break;
            wideFit = Mathf.Max(floor, wideFit * Mathf.Clamp((r.InnerHeight - 2f) / r.GroupHeight, 0.8f, 0.985f));
            layoutOnce();
        }
    }

    private Tween zoneTween;
    /// <summary>True once Hide has started (the card is on its way out).</summary>
    public bool IsHiding { get; private set; }

    /// <summary>
    /// Moves an open card to another slot (side ↔ wide): it keeps the place
    /// and size it has on screen, then glides and grows / shrinks into the new
    /// slot over <paramref name="seconds"/> (0 = at once). The card re-fits
    /// itself as its rect changes, exactly as it does when first laid out.
    /// Both slots must share one parent.
    /// </summary>
    public void MoveToZone(RectTransform zone, float seconds)
    {
        if (zone == null || rectTransform == null) return;
        RectTransform from = rectTransform.parent as RectTransform;
        if (from == null || from == zone) return;

        // Land the entry first — its slide tweens the same rect the glide is
        // about to own.
        if (!IsHiding && currentSequence != null && currentSequence.IsActive())
        {
            currentSequence.Complete(true);
            currentSequence = null;
        }
        KillZoneTween();
        StopIdleFloat();

        Rect a = RectInParent(from), b = RectInParent(zone);
        Vector2 heldMin = a.min + rectTransform.offsetMin, heldMax = a.max + rectTransform.offsetMax;
        rectTransform.SetParent(zone, false);

        Vector2 startMin = heldMin - b.min, startMax = heldMax - b.max;
        Vector3 zs = zone.localScale;
        if (Mathf.Abs(zs.x) > 1e-5f && Mathf.Abs(zs.y) > 1e-5f)
        {
            startMin = new Vector2(startMin.x / zs.x, startMin.y / zs.y);
            startMax = new Vector2(startMax.x / zs.x, startMax.y / zs.y);
        }

        // (A card written with ",Cut" never travels: it is simply in its new slot.)
        if (seconds <= 0f || cutHere || !Application.isPlaying)
        {
            rectTransform.offsetMin = Vector2.zero;
            rectTransform.offsetMax = Vector2.zero;
            if (!IsHiding) StartIdleFloat();
            return;
        }

        rectTransform.offsetMin = startMin;
        rectTransform.offsetMax = startMax;
        float x = 0f;
        zoneTween = DOTween.To(() => x, v =>
            {
                x = v;
                if (rectTransform == null) return;
                rectTransform.offsetMin = Vector2.LerpUnclamped(startMin, Vector2.zero, v);
                rectTransform.offsetMax = Vector2.LerpUnclamped(startMax, Vector2.zero, v);
            }, 1f, seconds)
            .SetEase(Ease.InOutCubic)
            .SetTarget(this)
            .OnComplete(() =>
            {
                zoneTween = null;
                if (!IsHiding) StartIdleFloat();
            });
    }

    // A child rect in its parent's space (the slots are never rotated).
    private static Rect RectInParent(RectTransform rt)
    {
        Rect r = rt.rect;
        Vector3 p = rt.localPosition, s = rt.localScale;
        float x0 = p.x + r.xMin * s.x, x1 = p.x + r.xMax * s.x;
        float y0 = p.y + r.yMin * s.y, y1 = p.y + r.yMax * s.y;
        return Rect.MinMaxRect(Mathf.Min(x0, x1), Mathf.Min(y0, y1), Mathf.Max(x0, x1), Mathf.Max(y0, y1));
    }

    private void KillZoneTween()
    {
        if (zoneTween != null && zoneTween.IsActive()) zoneTween.Kill();
        zoneTween = null;
    }

    // ---- The take's Video style (MugsTech.Style.VideoStyle) ------------------
    // Classic: cards slide, fade and play their own entrances, as they always
    // have. A style without card motion: everything a tag shows is there on
    // its frame, whole, and gone on the frame it ends. The questions below
    // are the only way a card learns which — every duration it reads from
    // the animator already comes through Anim.
    //
    // A tag written with ",Cut" (MugsTech.Style.TagCut) gives THIS card that
    // same answer in any style: the controller says so (SetCut) before the
    // card is initialised, and the card then takes the very paths a style
    // without card motion takes. Every other card is asked the style alone.

    // ",Cut" on this card's opening tag (and ",Push,Cut" on a BigImage).
    private bool cutHere;
    private bool keepsMotionHere;

    /// <summary>True when this card was written with ",Cut": whole on its frame, gone on the frame it ends.</summary>
    public bool IsCut => cutHere;

    /// <summary>
    /// The tag's ",Cut" — set by ContentZoneController once the card is built
    /// and before Initialize. <paramref name="keepsMotion"/> is ",Push,Cut"
    /// (a BigImage keeps its push-in / smooth scroll after the cut).
    /// </summary>
    public void SetCut(bool cut, bool keepsMotion = false)
    {
        keepsMotionHere = cut && keepsMotion;
        if (cut == cutHere) return;
        cutHere = cut;
        OnCutChanged();
    }

    /// <summary>
    /// The card's cut changed after BuildUI — for what BuildUI already made
    /// from the style's answers (the four dimmed cards' layer). Before Show.
    /// </summary>
    protected virtual void OnCutChanged() { }

    /// <summary>True when this card animates: the take's cards do, and its tag has no ",Cut".</summary>
    protected bool Animated => !cutHere && VideoStyle.Active.CardsAnimate;

    /// <summary>How long one of the card's animations takes: its own length, or nothing.</summary>
    protected float Anim(float seconds) => Animated ? seconds : 0f;

    /// <summary>
    /// The age of one of the card's own animations as this card plays it: on
    /// a cut, an animation that has started is already over (so it shows its
    /// end state on its first frame). Not started yet (a negative age) stays
    /// not started.
    /// </summary>
    protected float Settled(float age) => Animated || age < 0f ? age : SettledAge;

    /// <summary>True when the sounds of this card's own motion play (a Stat's count clicks): never on a cut.</summary>
    protected bool PlaysMotionSounds => Animated && VideoStyle.Active.PlaysMotionSounds;

    /// <summary>A still picture on this card may push in (its main-menu switch still decides): not after a plain ",Cut".</summary>
    protected bool PicturePushesIn => TagCut.PicturePushesIn(cutHere, keepsMotionHere, VideoStyle.Active);

    /// <summary>A page on this card goes down in page-down jumps instead of a smooth scroll: in a style that does, and after a plain ",Cut".</summary>
    protected bool PageScrollsInSteps => TagCut.PageScrollsInSteps(cutHere, keepsMotionHere, VideoStyle.Active);

    /// <summary>An age at which every entrance is certainly over (finite, so sums and differences stay numbers).</summary>
    protected const float SettledAge = 1e6f;

    /// <summary>
    /// The layer a full-screen card lays over the scene (BigText, Versus, the
    /// wide Timeline, Graph) with this card's fade lengths: Classic's dim
    /// fading in and out, or — in a style without fades, or on a ",Cut" —
    /// there on the frame the card shows and gone on the frame it ends.
    /// </summary>
    protected BigTextTypography.DimEnvelope NewDimEnvelope() =>
        new BigTextTypography.DimEnvelope(
            CardLook.LayerAlpha(BigTextTypography.DimAlpha(QualitySettings.activeColorSpace == ColorSpace.Linear)),
            Anim(BigTextTypography.DimFadeInSeconds), Anim(BigTextTypography.DimFadeOutSeconds));

    // ---- Convenience accessors that route through the central animator ----
    protected AnimationCurve OvershootCurve => CardEntryAnimator.Instance.Curve;
    protected float FadeInDuration  => Anim(CardEntryAnimator.Instance.GetFadeInDuration(CardType));
    protected float SlideDuration   => Anim(CardEntryAnimator.Instance.GetSlideDuration(CardType));
    protected float FadeOutDuration => Anim(CardEntryAnimator.Instance.fadeOutDuration);
    protected float FastFadeDuration => Anim(CardEntryAnimator.Instance.fastFadeOutDuration);
    protected float SlideDistanceFactor => CardEntryAnimator.Instance.GetSlideDistanceFactor(CardType);
    protected EntryDirection ResolvedEntryDirection
        => eventDirectionOverride ?? CardEntryAnimator.Instance.ResolveDirection(CardType, runtimeDirection);

    // ---- Entry style (Overshoot vs Ease in + fade, picked in the main menu) --
    // Route every entry slide/pop through ApplyEntryEase and every entry fade
    // through EntryFadeDuration/EntryFadeEase so the menu switch covers them.
    protected bool  UseOvershootEntry => CardEntryAnimator.Instance.UseOvershoot;
    protected float EntryFadeDuration => Anim(CardEntryAnimator.Instance.GetEntryFadeDuration(CardType));
    protected Ease  EntryFadeEase     => CardEntryAnimator.Instance.EntryFadeEase;
    protected T ApplyEntryEase<T>(T tween) where T : Tween
        => CardEntryAnimator.Instance.ApplyEntryEase(tween);

    // Idle float running on this card (root, or a child container for cards
    // that animate children — BigCenter floats its headline, not the
    // screen-covering panel). Started from the entry tween's OnComplete so it
    // never fights the slide; frozen at the top of Hide.
    private CardIdleFloat floatMotion;

    /// <summary>
    /// Starts the slow idle drift on <paramref name="target"/> (the card root
    /// when null) if the animator's entry style calls for it. Safe to call more
    /// than once — an already-running float is left alone.
    /// </summary>
    protected void StartIdleFloat(RectTransform target = null)
    {
        CardEntryAnimator anim = CardEntryAnimator.Instance;
        if (!Animated || !anim.IdleFloatActive) return;   // (a style without card motion: a resting card holds still)
        floatMotion = CardIdleFloat.Begin(target != null ? target : rectTransform, anim.idleFloat);
    }

    /// <summary>Freezes the idle drift where it is (the hide animates from there).</summary>
    protected void StopIdleFloat()
    {
        if (floatMotion != null) floatMotion.Stop();
    }

    /// <summary>
    /// CanvasGroup on a child container so it can fade independently of the
    /// card root (Big* cards force the root visible and animate children).
    /// </summary>
    protected static CanvasGroup EnsureGroup(Component child)
    {
        var g = child.GetComponent<CanvasGroup>();
        if (g == null) g = child.gameObject.AddComponent<CanvasGroup>();
        return g;
    }

    protected virtual void Awake()
    {
        canvasGroup = GetComponent<CanvasGroup>();
        rectTransform = GetComponent<RectTransform>();

        // Stretch to fill parent
        rectTransform.anchorMin = Vector2.zero;
        rectTransform.anchorMax = Vector2.one;
        rectTransform.offsetMin = Vector2.zero;
        rectTransform.offsetMax = Vector2.zero;

        // Start invisible
        canvasGroup.alpha = 0f;
        canvasGroup.blocksRaycasts = false;

        BuildUI();
    }

    /// <summary>
    /// Builds the card if its Awake hasn't run — which only happens for a card
    /// added in edit mode (the self-tests drive ContentZoneController there).
    /// In play mode Awake always runs first and this does nothing.
    /// </summary>
    public void EnsureBuilt()
    {
        if (canvasGroup == null) Awake();
    }

    /// <summary>
    /// Construct the card's UI hierarchy programmatically.
    /// Called from Awake — implementations should create all child GameObjects
    /// (background, text, images) and store references for Initialize().
    /// </summary>
    protected abstract void BuildUI();

    /// <summary>
    /// Populate the card's UI elements from event data.
    /// Called once after instantiation, before Show().
    /// </summary>
    public abstract void Initialize(ContentCardEvent data, ContentCardAssets assets);

    /// <summary>
    /// Set the entry direction for the next Show() call. Called by
    /// ContentZoneController based on the active preset and character position.
    /// Used only when the animator's per-card row has Override Direction off.
    /// </summary>
    public void SetEntryDirection(EntryDirection direction)
    {
        runtimeDirection = direction;
    }

    /// <summary>
    /// Force the entry direction for this one card from a script "{Tag:...,Left|Right}"
    /// suffix. Overrides both the animator's per-card setting and the runtime
    /// direction. Pass null (or don't call) to leave direction resolution to the
    /// usual animator/runtime path. The horizontal slide is still mirror-corrected
    /// in Show() via the parent mirror sign, so a forced FromRight enters from the
    /// visually-correct side during the mirrored recording too.
    /// </summary>
    public void SetDirectionOverride(EntryDirection? direction)
    {
        eventDirectionOverride = direction;
    }

    /// <summary>
    /// Tells the card whether its parent zone is horizontally mirrored so the
    /// entry slide can be flipped to enter from the visually-correct side. Pass
    /// the parent's X-scale sign (+1 or -1). Set by ContentZoneController from the
    /// same reflection test that counters the card's text mirroring, so the slide
    /// and the text always agree.
    /// </summary>
    public void SetParentMirrorSign(float sign)
    {
        parentMirrorSign = sign < 0f ? -1f : 1f;
    }

    /// <summary>
    /// Fade in + slide from the resolved direction with the central overshoot
    /// curve. With an active style preset, also applies a small random Z
    /// rotation and an optional elastic wobble.
    /// </summary>
    public virtual void Show()
    {
        KillCurrentSequence();

        // No card motion in this take's Video style: the card is on the frame
        // now — in its place, upright, opaque — and holds still.
        if (!Animated)
        {
            canvasGroup.alpha = 1f;
            return;
        }

        ChannelStylePreset preset = StyleManager.Instance != null ? StyleManager.Instance.ActivePreset : null;

        EntryDirection dir = ResolvedEntryDirection;
        Vector2 endPos = rectTransform.anchoredPosition;
        Vector2 startOffset = ComputeStartOffset(dir, rectTransform, SlideDistanceFactor);

        // Counter a horizontally-mirrored parent zone. anchoredPosition's +X then
        // points to screen-LEFT, so a horizontal slide enters from the wrong side
        // (the bug: cards easing in right-to-left during recording). Negating X
        // makes the on-screen motion match the intended direction. Vertical
        // entries have x == 0, so they're untouched. (This lives only here, on the
        // card-root slide — the Big* cards slide child containers that sit under
        // the card's own counter-scale, which already cancels the mirror.)
        startOffset.x *= parentMirrorSign;

        rectTransform.anchoredPosition = endPos + startOffset;

        if (preset != null)
        {
            float rotationZ = preset.GetRandomEntryRotation();
            rectTransform.localEulerAngles = new Vector3(0f, 0f, rotationZ);
        }

        // Ease + fade durations follow the menu's entry style: Overshoot keeps
        // the short OutQuad fade under the curve; Ease in + fade stretches the
        // fade over the whole slide and eases both with the same smooth curve.
        Sequence seq = DOTween.Sequence()
            .Join(canvasGroup.DOFade(1f, EntryFadeDuration).SetEase(EntryFadeEase))
            .Join(ApplyEntryEase(rectTransform.DOAnchorPos(endPos, SlideDuration)))
            .OnComplete(() => StartIdleFloat());

        if (preset != null && preset.wobbleIntensity > 0.001f)
        {
            float w = preset.wobbleIntensity * 0.15f;
            seq.Join(rectTransform
                .DOPunchScale(new Vector3(w, w, 0f), FadeInDuration + 0.1f, vibrato: 4, elasticity: 0.7f));
        }

        currentSequence = seq;
    }

    /// <summary>
    /// Fade out. Normal vs fast duration come from the animator.
    /// Invokes OnHideComplete when done.
    /// </summary>
    public virtual void Hide(bool fast = false)
    {
        if (HideOnCut()) return;

        IsHiding = true;
        KillCurrentSequence();
        StopIdleFloat();

        float duration = fast ? FastFadeDuration : FadeOutDuration;

        currentSequence = DOTween.Sequence()
            .Append(canvasGroup.DOFade(0f, duration).SetEase(Ease.InQuad))
            .OnComplete(() => OnHideComplete?.Invoke());
    }

    /// <summary>
    /// In a Video style without card motion — or for a card written with
    /// ",Cut" — the card is gone on this frame: hidden, and OnHideComplete
    /// called before this returns (the controller destroys the card and opens
    /// the next one from it, on the same frame). A Hide override calls this
    /// first and returns when it says true; for an eased card it does nothing
    /// and says false.
    /// </summary>
    protected bool HideOnCut()
    {
        if (Animated) return false;
        IsHiding = true;
        KillCurrentSequence();
        StopIdleFloat();
        canvasGroup.alpha = 0f;
        OnHideComplete?.Invoke();
        return true;
    }

    // -----------------------------------------------------------------------
    // Helpers
    // -----------------------------------------------------------------------

    /// <summary>
    /// Translate an EntryDirection into an off-screen offset. Horizontal
    /// directions use the rect's width; vertical directions use its height.
    /// The factor scales the off-screen distance (1 = exactly off the edge).
    /// </summary>
    protected static Vector2 ComputeStartOffset(EntryDirection dir, RectTransform rt, float factor)
    {
        float w = rt.rect.width  > 1f ? rt.rect.width  : 400f;
        float h = rt.rect.height > 1f ? rt.rect.height : 400f;

        switch (dir)
        {
            case EntryDirection.FromLeft:   return new Vector2(-w * factor, 0f);
            case EntryDirection.FromRight:  return new Vector2( w * factor, 0f);
            case EntryDirection.FromTop:    return new Vector2(0f,  h * factor);
            case EntryDirection.FromBottom: return new Vector2(0f, -h * factor);
            default:                        return new Vector2(0f, -h * factor);
        }
    }

    /// <summary>
    /// Kills every tween on this card before it is destroyed outright (a
    /// transition clear or a {Zoom:ExtremeIn} cut): the show/hide sequence,
    /// the idle float, and the loose per-element tweens some cards start
    /// alongside it (Quote marks, Logo pop, Stat arrow and count-up), so
    /// nothing keeps animating the destroyed hierarchy. Never fires
    /// OnHideComplete.
    /// </summary>
    public void KillAllTweens()
    {
        KillCurrentSequence();
        StopIdleFloat();
        foreach (Component c in GetComponentsInChildren<Component>(true))
            if (c != null) DOTween.Kill(c);
    }

    protected void KillCurrentSequence()
    {
        if (currentSequence != null && currentSequence.IsActive())
        {
            currentSequence.Kill();
            currentSequence = null;
        }
    }

    protected virtual void OnDestroy()
    {
        KillCurrentSequence();
        KillZoneTween();
    }
}
