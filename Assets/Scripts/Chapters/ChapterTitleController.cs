using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// Draws the on-screen chapter titles in a take (rules: <see cref="ChapterTitles"/>).
///
/// Created by MediaPresentationSystem once the script is parsed — only when
/// the main menu's "Show chapter titles" is on and the script has a second
/// {Timestamp}, so with the switch off nothing is built and the take renders
/// exactly as before. It never changes what {Timestamp} records.
///
/// Per chapter after the first: due 0.2 s after the section's opening
/// {Transition} has fully revealed (MediaPresentationSystem reports the
/// reveal), or on the Timestamp's word when the section has no transition.
/// Placed in the band above the cards on the side opposite Mugs (centred
/// when he is at Center), at the first spot clear of Mugs, any card or held
/// image; none free → not shown. Up for 2.5 s; a {Black}, an extreme
/// close-up, a new transition or a fullscreen card appearing hides it at
/// once, and it isn't shown again. A fullscreen card already up when the
/// title is due (a section that opens on a ,bigCenter headline) is the
/// backdrop it's drawn over — still clear of that card's own text / image.
///
/// Sort order 31500: above side cards (30000) and fullscreen cards (31000),
/// below transitions and {Black} (32000).
///
/// <b>Title + label</b> (the main menu's third choice; <see cref="ChapterTitles.Mode"/>):
/// when a title has had its time it does not leave — the same block, scaled
/// down and at part strength, stands in the top left corner until the next
/// chapter's title takes its place. A title at the left shrinks into the
/// corner beside it; one at the centre or the right leaves as it always did
/// and the label comes up in the corner after it (so does the label of a
/// title that was hidden early, or found no spot). The label is off the
/// frame — at once — under anything that takes the frame
/// (<see cref="ChapterTitles.LabelBlockers"/>) and fades back after. It is not
/// an event: <see cref="IsShowing"/> is the TITLE's time only, exactly as long
/// as without a label, so captions and the camera never notice it.
/// </summary>
public class ChapterTitleController : MonoBehaviour
{
    public const int SortOrder = 31500;

    class Chapter
    {
        public int Index;
        public string Label;
        public float Time;
        public TransitionMarkerData Opening; // null: shows on the Timestamp's word
        public float RevealedAt = float.NaN;
        public bool Done;
    }

    MediaPresentationSystem mps;
    AudioSource voice;
    readonly List<Chapter> chapters = new List<Chapter>();
    int timestampCount;

    // UI
    RectTransform overlay;
    RectTransform title;
    CanvasGroup titleGroup;
    TextMeshProUGUI label;
    RectTransform pipRow;
    readonly List<Image> pips = new List<Image>();
    static Sprite s_PipSprite;

    // The title up now
    Chapter current;
    float shownAtClock;
    float dueAtAudio;
    float clock;
    Vector2 restPosition;
    bool transitionStartedWhileUp;
    ContentCard featureAtShow;
    ContentCard lastSeenCard;
    float lastCardSeenAtClock;
    float pxToNormX = 1f / 1920f, pxToNormY = 1f / 1080f;

    // The standing label (Title + label)
    enum LabelPhase { None, Settling, Standing }
    bool labelMode;
    LabelPhase labelPhase;
    Chapter labelChapter;
    ChapterTitles.Side titleSide;
    Vector2 blockPxNow;                 // the block's size as a title, canvas px
    float settleStartClock;
    Vector2 settleFrom, settleTo;
    float labelScale = 1f;
    readonly ChapterTitles.LabelClock labelClock = new ChapterTitles.LabelClock();
    string labelHiddenBy;               // why it is off the frame (null: it shows)
    bool settleRefused;                 // this title fades out instead of settling (the frame is taken too soon)
    bool labelStateLogged;
    SpriteRenderer[] mugsRenderers;
    float mugsRenderersAtClock = -10f;
    readonly Dictionary<Sprite, Rect> outlineCache = new Dictionary<Sprite, Rect>();
    static readonly Vector3[] s_Corners = new Vector3[4];

    // =====================================================================
    // Creation
    // =====================================================================

    public static ChapterTitleController Create(MediaPresentationSystem mps, AudioSource voice,
        List<TimestampMarkerData> stamps, List<TransitionMarkerData> transitions)
    {
        if (stamps == null || ChapterTitles.TitleCount(stamps.Count) == 0) return null;
        if (!ChapterTitles.Enabled)
        {
            Debug.Log("[Chapter] chapter titles are off (main menu) — none shown.");
            return null;
        }
        // A Video style without the on-screen title. (The {Timestamp} markers
        // themselves are logged by MediaPresentationSystem.TrackTimestampsByTime,
        // which never asks: the YouTube chapters come from them in every style.)
        if (!MugsTech.Style.VideoStyle.Active.ShowsChapterTitles)
        {
            Debug.Log("[Chapter] chapter titles are off in this Video style — none shown (the markers are still logged).");
            return null;
        }
        if (mps == null || mps.mediaCanvas == null)
        {
            Debug.LogWarning("[Chapter] no media canvas — chapter titles can't be drawn.");
            return null;
        }

        var go = new GameObject("ChapterTitleController");
        go.transform.SetParent(mps.transform, false);
        var c = go.AddComponent<ChapterTitleController>();
        c.mps = mps;
        c.voice = voice;
        c.timestampCount = stamps.Count;
        c.labelMode = ChapterTitles.CurrentMode == ChapterTitles.Mode.TitleAndLabel;
        if (c.labelMode)
        {
            ChapterTitles.LabelReport.Begin();
            Debug.Log($"[Chapter] Title + label: each title settles into a label, top left " +
                      $"(capitals {ChapterTitles.LabelCapShare:P1} of the frame's height, {ChapterTitles.LabelStrength:P0} strength).");
        }

        var times = new List<float>();
        if (transitions != null) foreach (var t in transitions) times.Add(t.triggerTime);

        for (int i = 0; i < stamps.Count; i++)
        {
            var ch = new Chapter { Index = i, Label = stamps[i].label, Time = stamps[i].triggerTime };
            if (!ChapterTitles.ShowsTitle(i))
            {
                ch.Done = true;
                Debug.Log($"[Chapter] \"{ch.Label}\" 1/{stamps.Count} — the cold open, no title.");
            }
            else
            {
                int ti = ChapterTitles.OpeningTransition(ch.Time, times);
                if (ti >= 0) ch.Opening = transitions[ti];
            }
            c.chapters.Add(ch);
        }

        c.BuildUI(mps.mediaCanvas);
        return c;
    }

    void BuildUI(Canvas host)
    {
        var container = new GameObject("ChapterTitle_Container", typeof(RectTransform), typeof(Canvas));
        container.transform.SetParent(host.transform, false);
        overlay = container.GetComponent<RectTransform>();
        overlay.anchorMin = Vector2.zero;
        overlay.anchorMax = Vector2.one;
        overlay.offsetMin = overlay.offsetMax = Vector2.zero;
        Canvas sub = container.GetComponent<Canvas>();
        sub.overrideSorting = true;
        sub.sortingOrder = SortOrder;

        BuildTitle(overlay);
        title.gameObject.SetActive(false);
    }

    /// <summary>The title block (label + pip row) under <paramref name="parent"/>.
    /// Public for the self-tests, which build it without a take.</summary>
    public void BuildTitle(RectTransform parent)
    {
        var go = new GameObject("ChapterTitle", typeof(RectTransform), typeof(CanvasGroup));
        go.transform.SetParent(parent, false);
        title = go.GetComponent<RectTransform>();
        title.anchorMin = title.anchorMax = new Vector2(0.5f, 0.5f);
        titleGroup = go.GetComponent<CanvasGroup>();
        titleGroup.alpha = 0f;
        titleGroup.blocksRaycasts = false;

        label = ContentCardUIBuilder.CreateText(title, "Label", Color.white, ChapterTitles.LabelPx, TextAlignmentOptions.TopLeft);
        CardTypography.ApplyWeight(label, CardTypography.Weight.Bold);
        label.enableAutoSizing = false;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.overflowMode = TextOverflowModes.Overflow;
        label.characterSpacing = ChapterTitles.LabelLetterSpacing;
        label.color = Color.white;

        // Soft dark shadow (TMP underlay) so white reads on any backdrop.
        Material m = label.fontMaterial;
        m.EnableKeyword("UNDERLAY_ON");
        m.SetColor("_UnderlayColor", new Color(0f, 0f, 0f, 0.55f));
        m.SetFloat("_UnderlayOffsetX", 0f);
        m.SetFloat("_UnderlayOffsetY", -0.6f);
        m.SetFloat("_UnderlayDilate", 0.15f);
        m.SetFloat("_UnderlaySoftness", 0.6f);
        label.UpdateMeshPadding();

        pipRow = ContentCardUIBuilder.CreateChild(title, "Pips");
    }

    // =====================================================================
    // Events from MediaPresentationSystem
    // =====================================================================

    /// <summary>A {Transition} is starting its cover.</summary>
    public void OnTransitionStarted(TransitionMarkerData m)
    {
        if (current != null) transitionStartedWhileUp = true;
    }

    /// <summary>A {Transition}'s cover has fully opened again.</summary>
    public void OnTransitionRevealed(TransitionMarkerData m)
    {
        float now = voice != null ? voice.time : 0f;
        foreach (Chapter ch in chapters)
            if (!ch.Done && ch.Opening == m && float.IsNaN(ch.RevealedAt))
                ch.RevealedAt = now;
    }

    // =====================================================================
    // Per frame
    // =====================================================================

    void Update()
    {
        clock += Time.deltaTime;
        TrackActiveCard();
        if (voice == null) return;
        float now = voice.time;

        if (voice.isPlaying)
        {
            foreach (Chapter ch in chapters)
            {
                if (ch.Done) continue;
                if (ch.Opening != null)
                {
                    if (!float.IsNaN(ch.RevealedAt))
                    {
                        if (now >= ch.RevealedAt + ChapterTitles.AfterRevealDelay) Show(ch, now);
                    }
                    else if (now >= ch.Time + ChapterTitles.RevealFallbackSeconds)
                    {
                        Debug.Log($"[Chapter] \"{ch.Label}\": its {{Transition}} never reported a reveal " +
                                  "(another one was still running) — showing on its own.");
                        Show(ch, now);
                    }
                }
                else if (now >= ch.Time)
                {
                    Show(ch, now);
                }
                break; // chapters fire in order
            }
        }

        if (current != null) Tick(now);
    }

    // The label is stepped after every Update and coroutine of the frame, so
    // what takes the frame on this frame is never drawn under it.
    void LateUpdate()
    {
        if (labelPhase != LabelPhase.None) StepLabel(Time.deltaTime);
    }

    void Tick(float now)
    {
        float age = clock - shownAtClock;

        string reason = mps != null ? ChapterTitles.InterruptReason(ReadInterrupts(now)) : null;
        if (reason == null && mps != null)
        {
            Rect block = BlockRectNow();
            List<Rect> obstacles = Obstacles(out List<string> names, ignoreEnteringFeature: true);
            int hit = ChapterTitles.FirstOverlap(block, obstacles);
            if (hit >= 0) reason = $"it would now overlap {names[hit]} (title {Fmt(block)}; {names[hit]} {Fmt(obstacles[hit])})";
        }
        if (reason != null)
        {
            Debug.Log($"[Chapter] t={now:F2}s \"{current.Label}\" hidden early — {reason}.");
            HideNow();
            return;
        }

        if (labelMode && ChapterTitles.SettlesInPlace(titleSide) && age >= ChapterTitles.TitlePhaseSeconds && !settleRefused)
        {
            // Only onto a frame that stays free: otherwise the title leaves as
            // it always did and the label comes up when the frame is free again.
            if (SecondsUntilTaken(current, now) >= ChapterTitles.SettleSeconds + ChapterTitles.LabelMinStaySeconds)
            {
                BeginSettle(now);
                return;
            }
            settleRefused = true;
        }

        titleGroup.alpha = ChapterTitles.AlphaAt(age);
        title.anchoredPosition = restPosition + new Vector2(0f, ChapterTitles.SlideAt(age) * title.localScale.y);
        if (age >= ChapterTitles.TotalSeconds) HideNow();
    }

    ChapterTitles.InterruptState ReadInterrupts(float now)
    {
        var s = new ChapterTitles.InterruptState
        {
            TransitionStarted = transitionStartedWhileUp,
            BlackShowing = mps.blackPanelController != null && mps.blackPanelController.IsShowing,
            CloseUp = mps.IsCloseUpHeld || mps.IsCloseUpCutImminent,
        };

        ContentZoneController cz = mps.contentZoneController;
        ContentCard feature = cz != null && cz.ActiveCardIsFeature ? cz.ActiveCard : null;
        if (feature != null && feature != featureAtShow)
        {
            if (ChapterTitles.IsArrival(false, now - dueAtAudio))
            {
                s.FeatureCardArrived = true;
                s.FeatureCardName = feature.GetType().Name.Replace("Card", "");
            }
            else featureAtShow = feature; // landed with the title: its backdrop
        }
        return s;
    }

    // The title is over: its time is up, or something took the frame from it.
    void HideNow()
    {
        Chapter was = current;
        if (current != null) current.Done = true;
        current = null;
        titleGroup.alpha = 0f;
        title.gameObject.SetActive(false);
        if (labelMode && was != null) StartLabel(was);   // it comes up in the corner once the frame is free
    }

    void TrackActiveCard()
    {
        ContentZoneController cz = mps.contentZoneController;
        ContentCard c = cz != null ? cz.ActiveCard : null;
        if (c != lastSeenCard)
        {
            lastSeenCard = c;
            lastCardSeenAtClock = clock;
        }
    }

    // =====================================================================
    // Show
    // =====================================================================

    void Show(Chapter ch, float now)
    {
        // A new chapter replaces the old one — its title, and its label.
        if (current != null) { current.Done = true; current = null; }
        ClearLabel();
        ch.Done = true;

        Vector2 frame = OverlaySize();
        float k = frame.y / 1080f;
        pxToNormX = 1f / frame.x;
        pxToNormY = 1f / frame.y;

        title.gameObject.SetActive(true);
        Vector2 blockPx = Compose(ch, k, out bool shrunk, out bool truncated, out string shownText);
        float wN = blockPx.x * pxToNormX, hN = blockPx.y * pxToNormY;

        ChapterTitles.Side preferred = ChapterTitles.OppositeOf(mps.CurrentPosition);
        List<Rect> obstacles = Obstacles(out List<string> names, ignoreEnteringFeature: true);
        ChapterTitles.Side? side = ChapterTitles.ChooseSpot(preferred, wN, hN, obstacles);

        string part = $"{ch.Index + 1}/{timestampCount}";
        if (side == null)
        {
            Rect want = ChapterTitles.BlockRect(preferred, wN, hN);
            int hit = ChapterTitles.FirstOverlap(want, obstacles);
            Debug.Log($"[Chapter] t={now:F2}s \"{ch.Label}\" {part} not shown — no free spot in the top band" +
                      (hit >= 0 ? $" ({names[hit]} is in the way: title {Fmt(want)}; {names[hit]} {Fmt(obstacles[hit])})" : "") + ".");
            title.gameObject.SetActive(false);
            blockPxNow = blockPx;
            if (labelMode) StartLabel(ch);   // no title, but the chapter still gets its label
            return;
        }

        Place(side.Value, wN, hN, blockPx);
        titleSide = side.Value;
        blockPxNow = blockPx;
        settleRefused = false;
        current = ch;
        shownAtClock = clock;
        dueAtAudio = now;
        transitionStartedWhileUp = false;
        ContentZoneController cz = mps.contentZoneController;
        featureAtShow = cz != null && cz.ActiveCardIsFeature ? cz.ActiveCard : null;
        titleGroup.alpha = 0f;

        Debug.Log($"[Chapter] t={now:F2}s \"{ch.Label}\" {part} shown (side={side.Value})" +
                  (side.Value != preferred ? $" — {preferred} was blocked" : "") +
                  (featureAtShow != null ? $", over the {featureAtShow.GetType().Name.Replace("Card", "")} card" : "") + ".");
        if (truncated)
            Debug.LogWarning($"[Chapter] \"{ch.Label}\" is too long for the band — shrunk to {label.fontSize / k:F0} px " +
                             $"and cut to \"{shownText}\".");
        else if (shrunk)
            Debug.Log($"[Chapter] \"{ch.Label}\" shrunk to {label.fontSize / k:F0} px to fit the band.");
    }

    // =====================================================================
    // The standing label
    // =====================================================================

    // A title at the left has had its time: the same block shrinks into the
    // corner beside it, in place of its fade-out.
    void BeginSettle(float now)
    {
        labelChapter = current;
        current = null;
        labelPhase = LabelPhase.Settling;
        settleStartClock = clock;
        settleFrom = restPosition;
        PrepareLabelGeometry();
        titleGroup.alpha = 1f;
        title.anchoredPosition = restPosition;
        labelClock.StartShown();
        labelHiddenBy = null;
        labelStateLogged = true;
        Debug.Log($"[Chapter] t={now:F2}s \"{labelChapter.Label}\" settles into its label (top left).");
    }

    // The chapter's label without a settle: its title left from the centre or
    // the right, was hidden early, or found no spot. It fades in when the frame is free.
    void StartLabel(Chapter ch)
    {
        labelChapter = ch;
        labelPhase = LabelPhase.Standing;
        title.gameObject.SetActive(true);
        PlaceAsLabel();
        labelClock.StartHidden();
        titleGroup.alpha = 0f;
        labelHiddenBy = null;
        labelStateLogged = false;
    }

    void ClearLabel()
    {
        if (labelPhase == LabelPhase.None) return;
        labelPhase = LabelPhase.None;
        labelChapter = null;
        labelHiddenBy = null;
        titleGroup.alpha = 0f;
        title.gameObject.SetActive(false);
    }

    // The block's scale as a label and where its top-left corner stands.
    void PrepareLabelGeometry()
    {
        Vector2 frame = OverlaySize();
        float cap = CardTypography.CapHeight(label.font, label.fontSize);
        labelScale = ChapterTitles.LabelScale(frame.y, cap);
        settleTo = NormToOverlayLocal(new Vector2(ChapterTitles.LabelInset, ChapterTitles.LabelInset));
    }

    // The composed block as the label: left-aligned like a title at the left,
    // scaled, its top-left corner on the label's spot.
    void PlaceAsLabel()
    {
        PrepareLabelGeometry();
        label.alignment = TextAlignmentOptions.TopLeft;
        pipRow.anchoredPosition = new Vector2(0f, pipRow.anchoredPosition.y);
        bool mirrored = IsMirrored();
        title.pivot = new Vector2(0f, 1f);
        title.localScale = new Vector3(mirrored ? -labelScale : labelScale, labelScale, 1f);
        title.anchoredPosition = settleTo;
    }

    // A settling block, t (0..1) of the way from the title's spot to the label's.
    void ApplySettle(float t)
    {
        bool mirrored = title.localScale.x < 0f;
        float s = Mathf.Lerp(1f, labelScale, t);
        title.localScale = new Vector3(mirrored ? -s : s, s, 1f);
        title.anchoredPosition = Vector2.Lerp(settleFrom, settleTo, t);
        titleGroup.alpha = Mathf.Lerp(1f, ChapterTitles.LabelStrength, t);
    }

    void StepLabel(float dt)
    {
        float now = voice != null ? voice.time : 0f;

        // The chapter is over when the next one's opening starts: the label
        // goes then and does not come back between the transition and the
        // next title (on the first take it flashed up for 0.2 s there).
        if (voice != null && now >= ChapterEnd(labelChapter))
        {
            Debug.Log($"[Chapter] t={now:F2}s label \"{(labelChapter != null ? labelChapter.Label : "")}\" ends with its chapter.");
            ClearLabel();
            return;
        }

        string why = ChapterTitles.LabelHiddenBy(ReadLabelBlockers());
        bool free = why == null;
        if (free && labelPhase == LabelPhase.Standing &&
            !ChapterTitles.LabelMayShow(true, labelClock.Visibility, SecondsUntilTaken(labelChapter, now)))
        {
            why = $"the frame is taken again within {ChapterTitles.LabelMinStaySeconds:0.#} s";
            free = false;
        }

        if (labelPhase == LabelPhase.Settling)
        {
            if (free)
            {
                float t = ChapterTitles.SettleAt(clock - settleStartClock);
                ApplySettle(t);
                labelClock.Step(dt, true);
                if (t >= 1f) labelPhase = LabelPhase.Standing;
                ChapterTitles.LabelReport.Set(labelClock.ShownSeconds);
                return;
            }
            // Something took the frame mid-settle: it is the label from here, off until the frame is free.
            PlaceAsLabel();
            labelPhase = LabelPhase.Standing;
        }

        labelClock.Step(dt, free);
        float v = labelClock.Visibility;
        titleGroup.alpha = ChapterTitles.LabelStrength * v;
        bool on = v > 0f;
        if (title.gameObject.activeSelf != on) title.gameObject.SetActive(on);

        if (why != labelHiddenBy || !labelStateLogged)
        {
            string name = labelChapter != null ? labelChapter.Label : "";
            Debug.Log(free ? $"[Chapter] t={now:F2}s label \"{name}\" on the frame."
                           : $"[Chapter] t={now:F2}s label \"{name}\" off the frame — {why}.");
            labelHiddenBy = why;
            labelStateLogged = true;
        }
        ChapterTitles.LabelReport.Set(labelClock.ShownSeconds);
    }

    ChapterTitles.LabelBlockers ReadLabelBlockers()
    {
        var b = new ChapterTitles.LabelBlockers();
        if (mps == null) return b;
        ContentZoneController cz = mps.contentZoneController;
        ScreenTransitionController tr = mps.screenTransitionController != null
            ? mps.screenTransitionController : ScreenTransitionController.Instance;
        b.Black = mps.IsBlackShowing;
        b.Transition = tr != null && tr.IsBusy;
        b.FullScreenCard = cz != null && cz.ActiveCardIsFeature;
        b.FullFrameMedia = mps.IsMediaFullFrame;
        b.CloseUp = mps.IsCloseUpHeld || mps.IsCloseUpCutImminent;
        b.CloseStance = mps.IsPresenterClose;
        b.Echo = mps.IsEchoShowing;
        b.Pop = mps.IsPopShowing;
        b.Handover = mps.IsHandover;
        b.EndScreen = mps.IsEndScreenShowing;
        if (ChapterTitles.LabelHiddenBy(b) == null) b.Obstacle = LabelObstacle();
        return b;
    }

    // What stands in the label's corner: Mugs (his drawn outline) or a held
    // image in the side slot. Asked every frame for the
    // length of the video, so it makes no garbage: his renderers are looked
    // up once a second and each sprite's outline is measured once.
    string LabelObstacle()
    {
        Rect r = ChapterTitles.LabelRect(blockPxNow.x * pxToNormX, blockPxNow.y * pxToNormY, labelScale);

        if (mps.avatarParent != null)
        {
            if (mugsRenderers == null || clock - mugsRenderersAtClock > 1f)
            {
                mugsRenderers = mps.avatarParent.GetComponentsInChildren<SpriteRenderer>(true);
                mugsRenderersAtClock = clock;
            }
            foreach (SpriteRenderer sr in mugsRenderers)
            {
                if (sr == null || !sr.enabled || !sr.gameObject.activeInHierarchy || sr.sprite == null || sr.color.a < 0.05f) continue;
                if (sr.gameObject.name == ShadowRendererName) continue;
                if (!CachedOutlineWorld(sr, s_Corners)) continue;
                if (RectToNorm(s_Corners).Overlaps(r)) return "Mugs";
            }
        }

        if (mps.IsShowingMedia && mps.mediaDisplay != null && mps.mediaDisplay.gameObject.activeInHierarchy)
        {
            mps.mediaDisplay.rectTransform.GetWorldCorners(s_Corners);
            if (RectToNorm(s_Corners).Overlaps(r)) return "the held image";
        }

        // Not the side card: it sits under the band (its zone starts 9 % down
        // or lower), and the bounding box of a card that tilts in crosses the
        // corner for two frames — on the first take the label blinked there.
        return null;
    }

    // The voice time at which a chapter is over on screen: the next chapter's
    // opening transition starts, or — when it has none — its Timestamp is due.
    float ChapterEnd(Chapter ch)
    {
        int i = ch != null ? chapters.IndexOf(ch) : -1;
        if (i < 0 || i + 1 >= chapters.Count) return float.PositiveInfinity;
        Chapter next = chapters[i + 1];
        return next.Opening != null ? Mathf.Min(next.Opening.triggerTime, next.Time) : next.Time;
    }

    // Seconds until the frame is taken from this chapter's label: by the next
    // scripted thing that takes the whole frame, or by the chapter's end.
    float SecondsUntilTaken(Chapter ch, float now)
    {
        float next = ChapterEnd(ch);
        // (From a little before now: something that was due a moment ago may not be up yet.)
        if (mps != null) next = Mathf.Min(next, mps.NextFrameTaker(now - ChapterTitles.LabelLookBackSeconds));
        return next - now;
    }

    // SpriteOutlineWorld with the sprite's outline remembered (Sprite.vertices copies the mesh on every call).
    bool CachedOutlineWorld(SpriteRenderer sr, Vector3[] corners)
    {
        Sprite sp = sr.sprite;
        if (!outlineCache.TryGetValue(sp, out Rect o))
        {
            o = new Rect(0f, 0f, 0f, 0f);
            Vector2[] v = sp.vertices;
            if (v != null && v.Length > 0)
            {
                float xMin = float.MaxValue, xMax = float.MinValue, yMin = float.MaxValue, yMax = float.MinValue;
                foreach (Vector2 p in v)
                {
                    xMin = Mathf.Min(xMin, p.x); xMax = Mathf.Max(xMax, p.x);
                    yMin = Mathf.Min(yMin, p.y); yMax = Mathf.Max(yMax, p.y);
                }
                o = Rect.MinMaxRect(xMin, yMin, xMax, yMax);
            }
            outlineCache[sp] = o;
        }
        if (o.width <= 0f || o.height <= 0f) return false;
        float x0 = sr.flipX ? -o.xMax : o.xMin, x1 = sr.flipX ? -o.xMin : o.xMax;
        float y0 = sr.flipY ? -o.yMax : o.yMin, y1 = sr.flipY ? -o.yMin : o.yMax;
        Transform t = sr.transform;
        corners[0] = t.TransformPoint(new Vector3(x0, y0, 0f));
        corners[1] = t.TransformPoint(new Vector3(x0, y1, 0f));
        corners[2] = t.TransformPoint(new Vector3(x1, y1, 0f));
        corners[3] = t.TransformPoint(new Vector3(x1, y0, 0f));
        return true;
    }

    /// <summary>
    /// Sets the label (fitted) and pips for a chapter; returns the block's size
    /// in canvas px. Public for the self-tests.
    /// </summary>
    public Vector2 Compose(int chapterIndex, int count, string rawLabel, float k,
        out bool shrunk, out bool truncated, out string shownText)
    {
        timestampCount = count;
        return Compose(new Chapter { Index = chapterIndex, Label = rawLabel }, k, out shrunk, out truncated, out shownText);
    }

    Vector2 Compose(Chapter ch, float k, out bool shrunk, out bool truncated, out string shownText)
    {
        string text = ChapterTitles.DisplayLabel(ch.Label);
        float maxW = OverlaySize().x * ChapterTitles.MaxLabelWidth;
        ChapterTitles.LabelFit fit = ChapterTitles.FitLabel(text, (t, s) =>
        {
            label.text = t;
            return CardTypography.MeasureLineWidth(label, s);
        }, maxW, ChapterTitles.LabelPx * k, ChapterTitles.LabelMinPx * k);

        label.text = fit.Text;
        label.fontSize = fit.Size;
        shrunk = fit.Shrunk;
        truncated = fit.Truncated;
        shownText = fit.Text;

        float labelW = CardTypography.MeasureLineWidth(label, fit.Size);
        float cap = CardTypography.CapHeight(label.font, fit.Size);

        // Pips
        bool[] states = ChapterTitles.Pips(timestampCount, ch.Index);
        while (pips.Count < states.Length)
        {
            Image p = ContentCardUIBuilder.CreateImage(pipRow, "Pip", Color.white);
            p.sprite = PipSprite();
            var sh = p.gameObject.AddComponent<Shadow>();
            sh.effectColor = new Color(0f, 0f, 0f, 0.45f);
            sh.effectDistance = new Vector2(0f, -2f * k);
            pips.Add(p);
        }
        float d = ChapterTitles.PipDiameterPx * k, gap = ChapterTitles.PipGapPx * k;
        float pipsW = states.Length * d + Mathf.Max(0, states.Length - 1) * gap;
        for (int i = 0; i < pips.Count; i++)
        {
            bool on = i < states.Length;
            pips[i].gameObject.SetActive(on);
            if (!on) continue;
            pips[i].color = new Color(1f, 1f, 1f, states[i] ? 1f : ChapterTitles.PipEmptyAlpha);
        }

        float w = Mathf.Max(labelW, pipsW);
        float labelBoxH = label.GetPreferredValues(100000f, 100000f).y;
        float capTopInBox = CapTopOffset(label, fit.Size); // air above the capitals in TMP's line box
        float h = cap + ChapterTitles.LabelToPipsGapPx * k + d;

        // Layout inside the block (block top = top of the capitals).
        title.sizeDelta = new Vector2(w, h);
        RectTransform lrt = label.rectTransform;
        lrt.anchorMin = lrt.anchorMax = new Vector2(0f, 1f);
        lrt.pivot = new Vector2(0f, 1f);
        lrt.sizeDelta = new Vector2(w, labelBoxH);
        lrt.anchoredPosition = new Vector2(0f, capTopInBox);

        pipRow.anchorMin = pipRow.anchorMax = new Vector2(0f, 1f);
        pipRow.pivot = new Vector2(0f, 1f);
        pipRow.sizeDelta = new Vector2(w, d);
        pipRow.anchoredPosition = new Vector2(0f, -(cap + ChapterTitles.LabelToPipsGapPx * k));
        for (int i = 0; i < states.Length; i++)
        {
            RectTransform prt = pips[i].rectTransform;
            prt.anchorMin = prt.anchorMax = new Vector2(0f, 0.5f);
            prt.pivot = new Vector2(0f, 0.5f);
            prt.sizeDelta = new Vector2(d, d);
            prt.anchoredPosition = new Vector2(i * (d + gap), 0f);
        }
        return new Vector2(w, h);
    }

    // Distance from the top of TMP's line box down to the capitals' top.
    static float CapTopOffset(TMP_Text t, float size)
    {
        var fi = t.font.faceInfo;
        float scale = size / Mathf.Max(1f, fi.pointSize) * Mathf.Max(0.0001f, fi.scale);
        return (fi.ascentLine - fi.capLine) * scale;
    }

    // Aligns label and pips to the side and pins the block's top-left (Left),
    // top-centre (Center) or top-right (Right) to its spot.
    void Place(ChapterTitles.Side side, float wN, float hN, Vector2 blockPx)
    {
        TextAlignmentOptions align = side == ChapterTitles.Side.Left ? TextAlignmentOptions.TopLeft
                                   : side == ChapterTitles.Side.Right ? TextAlignmentOptions.TopRight
                                   : TextAlignmentOptions.Top;
        label.alignment = align;

        float d = pips.Count > 0 ? pips[0].rectTransform.sizeDelta.x : 0f;
        int n = 0;
        foreach (Image p in pips) if (p.gameObject.activeSelf) n++;
        float pipsW = n > 0 ? pips[n - 1].rectTransform.anchoredPosition.x + d : 0f;
        float shift = side == ChapterTitles.Side.Left ? 0f
                    : side == ChapterTitles.Side.Right ? blockPx.x - pipsW
                    : (blockPx.x - pipsW) * 0.5f;
        pipRow.anchoredPosition = new Vector2(shift, pipRow.anchoredPosition.y);

        Rect r = ChapterTitles.BlockRect(side, wN, hN);
        bool mirrored = IsMirrored();
        title.localScale = new Vector3(mirrored ? -1f : 1f, 1f, 1f);
        title.pivot = new Vector2(0f, 1f);
        // Pivot = the block's top-left; with the flip, it still grows rightwards on screen.
        restPosition = NormToOverlayLocal(new Vector2(r.xMin, r.yMin));
        title.anchoredPosition = restPosition;
    }

    // =====================================================================
    // Geometry: canvas ↔ frame-normalised
    // =====================================================================

    Vector2 OverlaySize()
    {
        RectTransform rt = overlay != null ? overlay : (title != null ? title.parent as RectTransform : null);
        if (rt == null) return new Vector2(1920f, 1080f);
        Rect r = rt.rect;
        return (r.width > 1f && r.height > 1f) ? r.size : new Vector2(1920f, 1080f);
    }

    Camera Cam()
    {
        if (mps == null) return null;
        if (mps.mediaCanvas != null && mps.mediaCanvas.worldCamera != null) return mps.mediaCanvas.worldCamera;
        return mps.mainCamera != null ? mps.mainCamera : Camera.main;
    }

    // World point → frame-normalised (x right, y down), as the recording camera sees it.
    bool WorldToNorm(Vector3 world, out Vector2 norm)
    {
        Camera cam = Cam();
        if (cam != null)
        {
            Vector3 s = cam.WorldToScreenPoint(world);
            Rect pr = cam.pixelRect;
            norm = new Vector2((s.x - pr.x) / pr.width, 1f - (s.y - pr.y) / pr.height);
            return true;
        }
        RectTransform rt = title.parent as RectTransform;
        Vector3 l = rt.InverseTransformPoint(world);
        Rect r = rt.rect;
        norm = new Vector2((l.x - r.xMin) / r.width, 1f - (l.y - r.yMin) / r.height);
        return true;
    }

    // Frame-normalised point → the title parent's local space (for anchoredPosition with centre anchors).
    Vector2 NormToOverlayLocal(Vector2 norm)
    {
        RectTransform rt = title.parent as RectTransform;
        Rect r = rt.rect;
        Camera cam = Cam();
        if (cam != null)
        {
            Rect pr = cam.pixelRect;
            Vector2 screen = new Vector2(pr.x + norm.x * pr.width, pr.y + (1f - norm.y) * pr.height);
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(rt, screen, cam, out Vector2 local))
                return local - r.center; // anchors at the centre
        }
        return new Vector2(r.xMin + norm.x * r.width, r.yMin + (1f - norm.y) * r.height) - r.center;
    }

    // The recorded canvas can be horizontally mirrored (see ContentCard):
    // when its +x runs right-to-left on screen, the title flips its own X
    // scale so the text reads correctly and grows rightwards on screen.
    bool IsMirrored()
    {
        RectTransform rt = title.parent as RectTransform;
        if (Cam() == null || rt == null) return false;
        WorldToNorm(rt.TransformPoint(new Vector3(rt.rect.xMin, 0f, 0f)), out Vector2 a);
        WorldToNorm(rt.TransformPoint(new Vector3(rt.rect.xMax, 0f, 0f)), out Vector2 b);
        return b.x < a.x;
    }

    Rect RectToNorm(Vector3[] worldCorners)
    {
        float xMin = float.MaxValue, xMax = float.MinValue, yMin = float.MaxValue, yMax = float.MinValue;
        foreach (Vector3 w in worldCorners)
        {
            WorldToNorm(w, out Vector2 n);
            xMin = Mathf.Min(xMin, n.x); xMax = Mathf.Max(xMax, n.x);
            yMin = Mathf.Min(yMin, n.y); yMax = Mathf.Max(yMax, n.y);
        }
        return Rect.MinMaxRect(xMin, yMin, xMax, yMax);
    }

    Rect BlockRectNow()
    {
        var corners = new Vector3[4];
        title.GetWorldCorners(corners);
        // The block's rest rect, not mid-slide.
        Rect r = RectToNorm(corners);
        r.y += ChapterTitles.SlideAt(clock - shownAtClock) * pxToNormY;
        return r;
    }

    /// <summary>
    /// Everything the title must stay clear of, frame-normalised: Mugs, the
    /// active side card, a held {Image}/{Video}, and a fullscreen card's own
    /// text / images (not its full-screen panel or dim — that is the backdrop).
    /// A fullscreen card still in its first 0.8 s is skipped: its headline
    /// slides in through the band on its way to the centre.
    /// </summary>
    List<Rect> Obstacles(out List<string> names, bool ignoreEnteringFeature)
    {
        var list = new List<Rect>();
        names = new List<string>();
        var corners = new Vector3[4];

        // Mugs: his sprite's drawn outline. NOT renderer.bounds — that is the
        // whole texture rectangle, and the emotion sprites carry ~8 % of
        // transparent canvas above his ears, which put his "top" at ~9 % of the
        // frame (inside the band) while his ears sit at ~19 % (2026-11-08 test
        // take: two centred titles hidden on their first frame). His drop
        // shadow is skipped: it draws a full-rect copy of the same sprite.
        if (mps.avatarParent != null)
            foreach (SpriteRenderer sr in mps.avatarParent.GetComponentsInChildren<SpriteRenderer>())
            {
                if (!sr.enabled || sr.sprite == null || sr.color.a < 0.05f) continue;
                if (sr.gameObject.name == ShadowRendererName) continue;
                if (!SpriteOutlineWorld(sr, corners)) continue;
                list.Add(RectToNorm(corners));
                names.Add("Mugs");
            }

        if (mps.IsShowingMedia && mps.mediaDisplay != null && mps.mediaDisplay.gameObject.activeInHierarchy)
        {
            mps.mediaDisplay.rectTransform.GetWorldCorners(corners);
            list.Add(RectToNorm(corners));
            names.Add("the held image");
        }

        ContentZoneController cz = mps.contentZoneController;
        ContentCard card = cz != null ? cz.ActiveCard : null;
        if (card != null)
        {
            string cardName = "the " + card.GetType().Name.Replace("Card", "").Replace("Display", "") + " card";
            if (!cz.ActiveCardIsFeature)
            {
                ((RectTransform)card.transform).GetWorldCorners(corners);
                list.Add(RectToNorm(corners));
                names.Add(cardName);
            }
            else if (!(ignoreEnteringFeature && clock - lastCardSeenAtClock < 0.8f))
            {
                foreach (Graphic g in card.GetComponentsInChildren<Graphic>())
                {
                    if (!g.enabled || g.color.a < 0.05f) continue;
                    Rect r;
                    if (g is TMP_Text t)
                    {
                        if (string.IsNullOrEmpty(t.text)) continue;
                        Bounds tb = t.textBounds;
                        if (tb.size.x <= 0f) continue;
                        corners[0] = t.rectTransform.TransformPoint(new Vector3(tb.min.x, tb.min.y));
                        corners[1] = t.rectTransform.TransformPoint(new Vector3(tb.min.x, tb.max.y));
                        corners[2] = t.rectTransform.TransformPoint(new Vector3(tb.max.x, tb.max.y));
                        corners[3] = t.rectTransform.TransformPoint(new Vector3(tb.max.x, tb.min.y));
                        r = RectToNorm(corners);
                    }
                    else
                    {
                        g.rectTransform.GetWorldCorners(corners);
                        r = RectToNorm(corners);
                        if (r.width >= 0.9f && r.height >= 0.9f) continue; // full-screen panel / dim
                    }
                    list.Add(r);
                    names.Add(cardName + "'s " + g.name);
                }
            }
        }
        return list;
    }

    /// <summary>PresenterShadow's child renderer (a blurred full-rect copy of Mugs).</summary>
    public const string ShadowRendererName = "PresenterShadowRenderer";

    /// <summary>
    /// The four world corners of a sprite's drawn outline — its tight mesh's
    /// extent, honouring flips — instead of its texture rectangle. False when
    /// the sprite has no geometry.
    /// </summary>
    public static bool SpriteOutlineWorld(SpriteRenderer sr, Vector3[] corners)
    {
        Sprite sp = sr != null ? sr.sprite : null;
        if (sp == null) return false;
        Vector2[] v = sp.vertices;
        if (v == null || v.Length == 0) return false;

        float xMin = float.MaxValue, xMax = float.MinValue, yMin = float.MaxValue, yMax = float.MinValue;
        foreach (Vector2 p in v)
        {
            float x = sr.flipX ? -p.x : p.x, y = sr.flipY ? -p.y : p.y;
            xMin = Mathf.Min(xMin, x); xMax = Mathf.Max(xMax, x);
            yMin = Mathf.Min(yMin, y); yMax = Mathf.Max(yMax, y);
        }
        Transform t = sr.transform;
        corners[0] = t.TransformPoint(new Vector3(xMin, yMin, 0f));
        corners[1] = t.TransformPoint(new Vector3(xMin, yMax, 0f));
        corners[2] = t.TransformPoint(new Vector3(xMax, yMax, 0f));
        corners[3] = t.TransformPoint(new Vector3(xMax, yMin, 0f));
        return true;
    }

    static string Fmt(Rect r) => $"x {r.xMin:F3}–{r.xMax:F3}, y {r.yMin:F3}–{r.yMax:F3}";

    static Sprite PipSprite()
    {
        if (s_PipSprite != null) return s_PipSprite;
        const int size = 64;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
        var px = new Color[size * size];
        float r = size * 0.5f - 1f;
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float dx = x + 0.5f - size * 0.5f, dy = y + 0.5f - size * 0.5f;
            float a = Mathf.Clamp01(r - Mathf.Sqrt(dx * dx + dy * dy) + 0.5f);
            px[y * size + x] = new Color(1f, 1f, 1f, a);
        }
        tex.SetPixels(px);
        tex.Apply();
        s_PipSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
        s_PipSprite.name = "ChapterPip";
        return s_PipSprite;
    }

    // ---- Self-test access ----------------------------------------------------
    public TMP_Text LabelText => label;
    public RectTransform TitleRect => title;

    /// <summary>
    /// True while a chapter TITLE is on screen (captions keep out of its way).
    /// The standing label is not an event and never counts; a title that
    /// settles into its label counts for as long as its fade-out would have
    /// taken, so its time is the same with a label as without.
    /// </summary>
    public bool IsShowing => title != null && title.gameObject.activeInHierarchy &&
        (labelPhase == LabelPhase.None ||
         (labelPhase == LabelPhase.Settling && clock - settleStartClock < ChapterTitles.FadeOutSeconds));

    /// <summary>True while the standing label is on the frame (at any strength).</summary>
    public bool IsLabelShowing => labelPhase != LabelPhase.None && title != null && title.gameObject.activeInHierarchy &&
                                  labelClock.Visibility > 0f;

    // ---- Self-test access (the label) --------------------------------------------
    public float LabelScaleNow => labelScale;
    /// <summary>Puts the composed block where the label stands. For the self-tests, which have no take.</summary>
    public void PlaceAsLabelForTest(Vector2 blockPx)
    {
        blockPxNow = blockPx;
        PlaceAsLabel();
        titleGroup.alpha = ChapterTitles.LabelStrength;
    }
    /// <summary>…and where a title at the left is, <paramref name="t"/> (0..1) of the way through its settle.</summary>
    public void PlaceSettlingForTest(Vector2 blockPx, float t)
    {
        blockPxNow = blockPx;
        PlaceForTest(ChapterTitles.Side.Left, blockPx);
        settleFrom = restPosition;
        PrepareLabelGeometry();
        ApplySettle(t);
    }
    public float GroupAlpha => titleGroup != null ? titleGroup.alpha : 0f;

    /// <summary>
    /// For the self-tests: the composed block goes up as a chapter's title at
    /// <paramref name="side"/>, with or without the label to follow, as Show
    /// would put it up in a take.
    /// </summary>
    public void StartTitleForTest(ChapterTitles.Side side, Vector2 blockPx, bool withLabel)
    {
        labelMode = withLabel;
        if (current != null) { current.Done = true; current = null; }
        ClearLabel();
        title.gameObject.SetActive(true);
        Vector2 frame = OverlaySize();
        pxToNormX = 1f / frame.x;
        pxToNormY = 1f / frame.y;
        Place(side, blockPx.x * pxToNormX, blockPx.y * pxToNormY, blockPx);
        titleSide = side;
        blockPxNow = blockPx;
        current = new Chapter { Index = 1, Label = label != null ? label.text : "", Done = true };
        shownAtClock = clock;
        transitionStartedWhileUp = false;
        featureAtShow = null;
        titleGroup.alpha = 0f;
    }

    /// <summary>For the self-tests: one frame of <paramref name="dt"/> seconds (Update, then LateUpdate).</summary>
    public void AdvanceForTest(float dt)
    {
        clock += dt;
        if (current != null) Tick(0f);
        if (labelPhase != LabelPhase.None) StepLabel(dt);
    }

    /// <summary>
    /// Voice time the next chapter title is due (+∞ when none is left): 0.2 s
    /// after its opening transition reveals (estimated from the transition's
    /// own length until the reveal is reported, never past the fallback),
    /// else its Timestamp's time. A title that is already due reads as
    /// <paramref name="now"/>. The captions don't start a phrase across it.
    /// </summary>
    public float NextDue(float now)
    {
        foreach (Chapter ch in chapters)
        {
            if (ch.Done) continue;
            float due = ch.Time;
            if (ch.Opening != null)
            {
                due = !float.IsNaN(ch.RevealedAt)
                    ? ch.RevealedAt + ChapterTitles.AfterRevealDelay
                    : Mathf.Min(ch.Time + ChapterTitles.RevealFallbackSeconds,
                                ch.Opening.triggerTime + ChapterTitles.AfterRevealDelay +
                                ScreenTransitionController.TotalSecondsFor(ch.Opening.transition, ch.Opening.durationScale));
            }
            return Mathf.Max(now, due);
        }
        return float.PositiveInfinity;
    }
    public IReadOnlyList<Image> PipImages => pips;
    public void PlaceForTest(ChapterTitles.Side side, Vector2 blockPx)
    {
        Vector2 frame = OverlaySize();
        Place(side, blockPx.x / frame.x, blockPx.y / frame.y, blockPx);
    }
}
