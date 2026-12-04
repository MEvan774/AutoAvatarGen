using UnityEngine;
using System.Collections;
using System.Collections.Generic;
using System.Text.RegularExpressions;

public class HybridAvatarSystem : MonoBehaviour
{
    [Header("Components")]
    public AudioSource voiceAudio;
    public SpriteRenderer avatarRenderer;
    public GameObject pivot;

    [Header("Emotion Sprites")]
    public Sprite neutralSprite;
    public Sprite excitedSprite;
    public Sprite seriousSprite;
    public Sprite sadSprite;
    public Sprite concernedSprite;

    [Header("Emotion Image Array Override")]
    [Tooltip("When checked, the avatar's expressions are driven ENTIRELY by the " +
             "Emotion Images array below — overriding the five sprite fields above " +
             "AND any per-emotion images set in the in-app Visuals menu / active save. " +
             "Leave unchecked to use the normal menu/save pipeline.")]
    public bool useEmotionArrayOverride = false;

    [Tooltip("Name -> sprite pairs used when 'Use Emotion Array Override' is on. The " +
             "Name is the token your script (and Claude) fire as {Name}, e.g. {Hyped}. " +
             "Use only letters, digits, and underscores in names. Include a 'Neutral' " +
             "entry — it's the idle / fallback expression. Use the 'Copy Emotion Names " +
             "for Claude' button at the bottom of this component to hand the list to Claude.")]
    public EmotionImageEntry[] emotionImageOverrides;

    [Header("Timing Adjustment")]
    [Range(-2f, 2f)]
    [Tooltip("Adjust if emotions trigger too early (negative) or too late (positive)")]
    public float timingOffset = 0f;

    [Header("Transition Style")]
    [Tooltip("Fallback transition used only when the main-menu \"Presenter " +
             "transition\" selector has never been touched: on = Crossfade, " +
             "off = Squash & Stretch. Once the user picks a style in the main " +
             "menu, that choice (including Shake) wins.")]
    public bool useCrossfade = false;
    [Range(0.1f, 1.5f)]
    [Tooltip("Duration of the crossfade transition in seconds")]
    public float crossfadeDuration = 0.4f;
    [Range(0.1f, 2f)]
    [Tooltip("Total duration of the 'Grow' transition: the presenter swells to " +
             "the peak size, swaps at the peak, and settles back to the original size.")]
    public float growDuration = 0.9f;
    [Range(1.01f, 1.6f)]
    [Tooltip("Peak scale multiplier the presenter reaches at the middle of the " +
             "'Grow' transition before returning to the original size.")]
    public float growAmount = 1.15f;
    [Range(0.1f, 2f)]
    [Tooltip("Total duration of the 'Shrink' transition: the expression swaps " +
             "instantly, the presenter dips to Shrink Amount, then springs back " +
             "to the original size. 0.2s reads snappy.")]
    public float shrinkDuration = 0.2f;
    [Range(0.5f, 0.99f)]
    [Tooltip("Smallest scale multiplier the presenter dips to during the 'Shrink' " +
             "transition (0.93 = 7% smaller).")]
    public float shrinkAmount = 0.93f;
    [Range(0.1f, 0.9f)]
    [Tooltip("Share of Shrink Duration spent dipping down; the rest is the spring " +
             "back up. Below 0.5 = a quick dip and a softer recovery (snappier).")]
    public float shrinkDipFraction = 0.375f;
    [Range(0.15f, 1f)]
    [Tooltip("Total duration of the 'Hop' transition: he ducks, the expression " +
             "changes at the bottom of the duck, and he springs back up a little " +
             "past his rest pose and settles. 0.36s matches his pop-up onto the stage.")]
    public float hopDuration = 0.36f;
    [Range(0.01f, 0.2f)]
    [Tooltip("How far he ducks during the 'Hop' transition, as a share of his own " +
             "height (0.05 = 5%). He springs about a third of this above rest.")]
    public float hopDuckAmount = 0.05f;
    [Range(0f, 0.3f)]
    [Tooltip("How much shorter (and half as much wider) he is at the bottom of the " +
             "'Hop' duck (0.08 = 8%). 0 = he moves without squashing.")]
    public float hopSquash = 0.08f;
    [Tooltip("Optional MugsShake driven by the 'Shake' transition style. If left " +
             "empty, one is added to the pivot at runtime with default settings. " +
             "Assign your own (on the pivot, or a child that holds only the visual) " +
             "to tune amplitude / angle / duration in the Inspector.")]
    public MugsShake mugsShake;
    [Tooltip("Emotion changes scheduled within this many seconds of the start " +
             "jump-cut instead of animating, so no squash / crossfade / shake / " +
             "blink plays in the first moment of a recording. Set to 0 to animate " +
             "from the very first marker.")]
    public float instantCutStartWindow = 1f;
    [Tooltip("Emotion changes scheduled within this many seconds of a " +
             "{Zoom:ExtremeIn} / {Zoom:ExtremeOut} jump-cut instead of animating: " +
             "the camera snap IS the transition, and a shrink / grow / crossfade " +
             "playing under it reads as a glitch. Set to 0 to always animate.")]
    public float extremeZoomCutWindow = 0.4f;
    [Tooltip("Optional MugsEmotionTransition driving the 'Blink' / 'Blink (Heavy)' " +
             "styles. If left empty, one is added to the pivot at runtime. Attach " +
             "your own on the centred visual holder to tune the blink timings.")]
    public MugsEmotionTransition mugsBlink;

    [Header("Sprite Size Normalization")]
    [Tooltip("If true, all emotion sprites render at the same size as the neutral sprite, regardless of source image dimensions.")]
    public bool normalizeSpriteSize = true;

    private float animationDuration = 0.15f;
    private float squashAmount = 1.6f;
    private SpriteRenderer crossfadeRenderer;
    // Target of a crossfade that is still blending; ChangeEmotion commits it
    // instantly if the fade is interrupted, so the presenter is never left
    // semi-transparent or snapped back to the pre-fade expression.
    private Sprite pendingCrossfadeSprite;

    // Captured at Awake — used as the reference size for all emotion swaps.
    private Vector3 initialAvatarScale;
    private float baselineSpriteHeight;

    private Coroutine currentAnimation;

    // Rest scale of the pivot while a Grow / Shrink transition is mid-scale.
    // Restored when the animation is interrupted so the next one never inherits
    // the enlarged / shrunken pose. growRunning also tells Update that the
    // running transition is SCALE-ONLY: Grow / Shrink never touch the pivot's
    // position or rotation, so idle sway keeps composing with them (see Update).
    private Vector3 growRestScale;
    private bool growRunning;

    // Like growRunning, but for Crossfade: it only writes renderer colors /
    // sprites, never the pivot transform, so idle sway keeps composing with it
    // (see Update). Reset in ChangeEmotion when the fade is interrupted.
    private bool crossfadeRunning;

    // Resolved in Awake from PresenterTransitionSettings (the main-menu choice),
    // falling back to the useCrossfade toggle when the user hasn't picked one.
    private PresenterTransitionSettings.Style activeTransition;

    private Dictionary<string, Sprite> emotionMap;
    private string cleanScript;
    private List<TimeMarkerData> timeMarkers; // Changed to time-based
    private int lastTriggeredMarker = -1;

    [Header("Recording")]
    public CrossPlatformRecorder recorder;
    public bool autoRecord = true;

    [Header("Idle Sway Settings")]
    public bool enableIdleSway = true;
    [Range(0.1f, 2f)]
    public float swaySpeed = 0.5f;
    [Range(0.01f, 0.5f)]
    public float swayAmountX = 0.1f;
    [Range(0.01f, 0.5f)]
    public float swayAmountY = 0.15f;
    [Range(0f, 10f)]
    public float rotationAmount = 3f;

    private Vector3 originalPosition;
    private Quaternion originalRotation;
    private float noiseOffsetX;
    private float noiseOffsetY;
    private float noiseOffsetRotation;

    private Vector3 swayBasePosition;
    private Quaternion swayBaseRotation;
    private bool useSwayBase = false;

    void Awake()
    {
        // Build the emotion lookup. With "Use Emotion Array Override" on, the
        // emotionImageOverrides array is authoritative: the five sprite fields
        // above — and any images pushed later by VisualsRuntimeApplier — are
        // ignored (ApplyEmotionOverrides early-outs while the toggle is on).
        Sprite initialSprite;
        if (useEmotionArrayOverride)
        {
            emotionMap = BuildEmotionMapFromArray(out initialSprite);
        }
        else
        {
            emotionMap = new Dictionary<string, Sprite>()
            {
                {"Neutral", neutralSprite},
                {"Excited", excitedSprite},
                {"Serious", seriousSprite},
                {"Sad", sadSprite},
                {"Concerned", concernedSprite}
            };
            initialSprite = neutralSprite;
        }

        // Capture baseline BEFORE setting the sprite — this preserves the scale the
        // user configured in the Inspector. The baseline sprite height is whatever
        // the initial (neutral) sprite's world-space height is.
        initialAvatarScale = avatarRenderer.transform.localScale;
        baselineSpriteHeight = (initialSprite != null) ? initialSprite.bounds.size.y : 1f;

        avatarRenderer.sprite = initialSprite;
        NormalizeSpriteSize(avatarRenderer);

        // Create a second SpriteRenderer for crossfade transitions.
        // It's a SIBLING of avatarRenderer (not a child) so we can scale each one
        // independently based on its current sprite's dimensions.
        GameObject crossfadeObj = new GameObject("CrossfadeRenderer");
        crossfadeObj.transform.SetParent(avatarRenderer.transform.parent, false);
        crossfadeObj.transform.localPosition = avatarRenderer.transform.localPosition;
        crossfadeObj.transform.localRotation = avatarRenderer.transform.localRotation;
        crossfadeObj.transform.localScale = initialAvatarScale;
        crossfadeRenderer = crossfadeObj.AddComponent<SpriteRenderer>();
        crossfadeRenderer.sortingLayerID = avatarRenderer.sortingLayerID;
        crossfadeRenderer.sortingOrder = avatarRenderer.sortingOrder + 1;
        crossfadeRenderer.color = new Color(1f, 1f, 1f, 0f);

        // Soft drop shadow behind the presenter — the same CSS-style elevation
        // the content cards carry. Auto-added like MugsShake below; add the
        // component in the Inspector to override its knobs. It gets the
        // crossfade overlay so its opacity tracks the composited pair during
        // a crossfade instead of pulsing with the fading main renderer.
        // (Not in a Video style where nothing casts a shadow: none is added,
        // and one wired in the Inspector is switched off before it builds.)
        PresenterShadow presenterShadow = avatarRenderer.GetComponent<PresenterShadow>();
        if (!MugsTech.Style.VideoStyle.Active.CastsShadows)
        {
            if (presenterShadow != null) presenterShadow.enabled = false;
        }
        else
        {
            if (presenterShadow == null)
                presenterShadow = avatarRenderer.gameObject.AddComponent<PresenterShadow>();
            presenterShadow.crossfadeOverlay = crossfadeRenderer;
        }

        if (pivot != null)
        {
            originalPosition = pivot.transform.localPosition;
            originalRotation = pivot.transform.localRotation;

            // Initialize sway base to world position
            swayBasePosition = pivot.transform.position;
            swayBaseRotation = pivot.transform.rotation;
            useSwayBase = false; // Start with local sway
        }

        noiseOffsetX = Random.Range(0f, 100f);
        noiseOffsetY = Random.Range(0f, 100f);
        noiseOffsetRotation = Random.Range(0f, 100f);

        // Resolve the emotion-transition style the user picked in the main menu.
        // No saved choice → fall back to the inspector `useCrossfade` toggle so
        // existing scenes behave exactly as before.
        activeTransition = PresenterTransitionSettings.LoadStyle(
            useCrossfade ? PresenterTransitionSettings.Style.Crossfade
                         : PresenterTransitionSettings.Style.SquashStretch);

        // The Shake variant drives a MugsShake on the pivot — the whole-character
        // rig that idle sway and squash already move — so the shudder rides on the
        // rest pose without fighting Left/Right/Center positioning (which lives on
        // an ancestor). Auto-add one if the user didn't wire their own.
        if (mugsShake == null && pivot != null)
            mugsShake = pivot.GetComponent<MugsShake>() ?? pivot.AddComponent<MugsShake>();

        // The Blink / Blink (Heavy) styles are driven by MugsEmotionTransition,
        // which squashes the pivot's height around its centre. Auto-add one if the
        // user didn't wire their own. (Cut needs no component — it's an instant swap.)
        if (mugsBlink == null && pivot != null)
            mugsBlink = pivot.GetComponent<MugsEmotionTransition>() ?? pivot.AddComponent<MugsEmotionTransition>();
    }

    void Update()
    {
        // Idle sway pauses for transitions that write the pivot's position /
        // rotation themselves (squash, shake) — but NOT for the ones that never
        // touch it (Grow / Shrink are scale-only, Crossfade is color-only).
        // Pausing it there froze the presenter for the transition's length and
        // then, because the sway samples Perlin noise at the CURRENT time,
        // snapped it to wherever the sway had drifted to meanwhile. Letting the
        // sway run underneath keeps the motion continuous through and after the
        // transition.
        // (Not in a Video style without idle motion: he stands still.)
        if (enableIdleSway && MugsTech.Style.VideoStyle.Active.IdleSway && pivot != null &&
            (currentAnimation == null || growRunning || crossfadeRunning || hopRunning))
        {
            ApplyIdleSway();
        }

        // Keep crossfade renderer flip in sync with main renderer
        if (crossfadeRenderer != null)
        {
            crossfadeRenderer.flipX = avatarRenderer.flipX;
        }
    }

    /// <summary>
    /// Replaces the per-emotion sprites with runtime-loaded ones (e.g. from a
    /// user's VisualsSave). Called after Awake by VisualsRuntimeApplier on
    /// scene load. Updates the inspector-assigned sprite fields (for the
    /// canonical five names, so the Inspector reflects the override), grows
    /// the live emotionMap with every entry — including user-named ones not
    /// covered by the hardcoded fields — and refreshes the avatar's baseline
    /// height when Neutral is overridden.
    /// </summary>
    public void ApplyEmotionOverrides(IDictionary<string, Sprite> overrides)
    {
        // The Inspector emotion-image array is authoritative while the override
        // toggle is on — ignore menu/save-driven sprite overrides entirely so the
        // array "fully replaces" them (see useEmotionArrayOverride).
        if (useEmotionArrayOverride) return;

        if (overrides == null || overrides.Count == 0) return;
        if (emotionMap == null) emotionMap = new Dictionary<string, Sprite>();

        foreach (var kv in overrides)
        {
            if (string.IsNullOrEmpty(kv.Key) || kv.Value == null) continue;

            // Mirror to the inspector-serialized sprite fields for the
            // canonical five names so existing scene saves / debug views stay
            // in sync. Any name beyond those lives only in emotionMap, which
            // is the actual lookup source for ChangeEmotion.
            switch (kv.Key)
            {
                case "Neutral":   neutralSprite   = kv.Value; break;
                case "Excited":   excitedSprite   = kv.Value; break;
                case "Serious":   seriousSprite   = kv.Value; break;
                case "Sad":       sadSprite       = kv.Value; break;
                case "Concerned": concernedSprite = kv.Value; break;
            }

            emotionMap[kv.Key] = kv.Value;
        }

        if (avatarRenderer != null && neutralSprite != null)
        {
            avatarRenderer.sprite = neutralSprite;
            baselineSpriteHeight  = neutralSprite.bounds.size.y;
            NormalizeSpriteSize(avatarRenderer);
        }
    }

    /// <summary>The emotion names the presenter can show right now (the keys scripts fire).</summary>
    public List<string> EmotionNames()
    {
        var names = new List<string>();
        if (emotionMap != null) names.AddRange(emotionMap.Keys);
        return names;
    }

    /// <summary>
    /// A Video style's own presenter images: each name in
    /// <paramref name="sprites"/> replaces (or adds) that emotion's image.
    /// Unlike <see cref="ApplyEmotionOverrides"/> it also applies when the
    /// Inspector's emotion array is in charge — the style is chosen for the
    /// whole take — and it leaves his SIZE alone: the baseline height stays
    /// the current presenter's, so a drawing of any pixel size stands as tall
    /// on the stage as he did (NormalizeSpriteSize scales it to that height).
    /// </summary>
    public void ReplaceEmotionSprites(IDictionary<string, Sprite> sprites)
    {
        if (sprites == null || sprites.Count == 0) return;
        if (emotionMap == null) emotionMap = new Dictionary<string, Sprite>();

        foreach (var kv in sprites)
        {
            if (string.IsNullOrEmpty(kv.Key) || kv.Value == null) continue;
            switch (kv.Key)
            {
                case "Neutral":   neutralSprite   = kv.Value; break;
                case "Excited":   excitedSprite   = kv.Value; break;
                case "Serious":   seriousSprite   = kv.Value; break;
                case "Sad":       sadSprite       = kv.Value; break;
                case "Concerned": concernedSprite = kv.Value; break;
            }
            emotionMap[kv.Key] = kv.Value;
        }

        if (avatarRenderer != null && emotionMap.TryGetValue("Neutral", out Sprite neutral) && neutral != null)
        {
            avatarRenderer.sprite = neutral;
            NormalizeSpriteSize(avatarRenderer);
        }
    }

    /// <summary>
    /// Builds the emotion name→sprite map from the inspector emotionImageOverrides
    /// array (used when useEmotionArrayOverride is on). Skips blank names / null
    /// sprites; on a duplicate name the later entry wins. Resolves the idle /
    /// fallback sprite via the out parameter: the entry literally named "Neutral",
    /// else the first valid entry, else the inspector neutralSprite. Always
    /// guarantees a "Neutral" key so idle / fallback lookups resolve.
    /// </summary>
    Dictionary<string, Sprite> BuildEmotionMapFromArray(out Sprite neutral)
    {
        var map = new Dictionary<string, Sprite>();
        neutral = null;

        if (emotionImageOverrides != null)
        {
            foreach (var entry in emotionImageOverrides)
            {
                if (entry == null) continue;
                string key = (entry.emotionName ?? "").Trim();
                if (string.IsNullOrEmpty(key) || entry.sprite == null) continue;

                map[key] = entry.sprite; // last wins on a duplicate name
                if (neutral == null && string.Equals(key, "Neutral", System.StringComparison.Ordinal))
                    neutral = entry.sprite;
            }
        }

        if (neutral == null)
            foreach (var kv in map) { neutral = kv.Value; break; } // first valid entry
        if (neutral == null)
            neutral = neutralSprite; // last resort — the inspector field

        if (neutral != null && !map.ContainsKey("Neutral"))
            map["Neutral"] = neutral; // idle / fallback must always resolve

        if (map.Count == 0)
            Debug.LogWarning("[HybridAvatarSystem] 'Use Emotion Array Override' is ON but the " +
                             "Emotion Images array has no valid Name + Sprite entries.");

        return map;
    }

    /// <summary>
    /// The emotion names declared in the inspector emotionImageOverrides array,
    /// in order, de-duplicated, blanks skipped. Independent of the override
    /// toggle. Empty when nothing is configured. Consumed by the custom inspector's
    /// "Copy Emotion Names for Claude" button.
    /// </summary>
    public List<string> GetEmotionArrayNames()
    {
        var names = new List<string>();
        if (emotionImageOverrides == null) return names;
        foreach (var entry in emotionImageOverrides)
        {
            if (entry == null) continue;
            string n = (entry.emotionName ?? "").Trim();
            if (!string.IsNullOrEmpty(n) && !names.Contains(n)) names.Add(n);
        }
        return names;
    }

    private int restSortingOrder;
    private bool restSortingKnown;

    /// <summary>
    /// A peek ({Position:PeekLeft/PeekRight}) draws him IN FRONT of the cards
    /// and full-frame media: his sprites take a sorting order above the card
    /// zone (and below the full-screen cards) while it lasts, and their
    /// authored order again afterwards. The drop shadow follows on its own.
    /// </summary>
    public void SetPeekSorting(bool peeking) =>
        SetStageSorting(peeking ? MugsTech.Stage.StageMath.PeekSortingOrder : (int?)null);

    /// <summary>
    /// His sprites' sorting order on the stage: a peek's (in front of the card
    /// zones), the handover's (in front of the full-screen cards too —
    /// {Position:…,Over}), or null for the order the scene gave them. The drop
    /// shadow follows on its own.
    /// </summary>
    public void SetStageSorting(int? stageOrder)
    {
        if (avatarRenderer == null) return;
        if (!restSortingKnown)
        {
            restSortingOrder = avatarRenderer.sortingOrder;
            restSortingKnown = true;
        }
        int order = stageOrder ?? restSortingOrder;
        if (avatarRenderer.sortingOrder == order) return;
        avatarRenderer.sortingOrder = order;
        if (crossfadeRenderer != null) crossfadeRenderer.sortingOrder = order + 1;
    }

    /// <summary>
    /// The drawn outline (the tight mesh, not the texture rectangle) of his
    /// NEUTRAL sprite in the space of <paramref name="rigParent"/> — the
    /// transform the stage moves — with the rig at rest: no idle sway, hop or
    /// transition on it, unmirrored. A stage pose sized from this is the same
    /// whatever face he has on the frame it is computed (the emotion sprites
    /// differ in width, and the sway turns them). False when the rig is not
    /// built the way the recording scene builds it (renderer under the pivot,
    /// pivot under <paramref name="rigParent"/>) or there is no sprite.
    /// </summary>
    public bool TryGetRestOutline(Transform rigParent, out Vector2 min, out Vector2 max)
    {
        min = max = Vector2.zero;
        if (avatarRenderer == null || pivot == null) return false;
        Transform rend = avatarRenderer.transform, rig = pivot.transform;
        if (rend.parent != rig || rig.parent != rigParent) return false;

        Sprite neutral = null;
        if (emotionMap != null) emotionMap.TryGetValue("Neutral", out neutral);
        if (neutral == null) neutral = neutralSprite;
        if (neutral == null) return false;
        Vector2[] vertices = neutral.vertices;
        if (vertices == null || vertices.Length == 0) return false;

        // The renderer's scale while Neutral shows (NormalizeSpriteSize).
        float height = neutral.bounds.size.y;
        Vector3 scale = normalizeSpriteSize && baselineSpriteHeight > 0f && height > 0f
            ? initialAvatarScale * (baselineSpriteHeight / height) : initialAvatarScale;

        min = new Vector2(float.MaxValue, float.MaxValue);
        max = new Vector2(float.MinValue, float.MinValue);
        foreach (Vector2 v in vertices)
        {
            Vector3 inRig = rend.localPosition + rend.localRotation * Vector3.Scale(scale, new Vector3(v.x, v.y, 0f));
            Vector2 p = originalPosition + originalRotation * inRig;
            min = Vector2.Min(min, p);
            max = Vector2.Max(max, p);
        }
        return true;
    }

    public void SetSwayBase(Vector3 basePosition, Quaternion baseRotation)
    {
        swayBasePosition = basePosition;
        swayBaseRotation = baseRotation;
        useSwayBase = true;

        Debug.Log($"Sway base set to: {basePosition}");
    }

    // NEW: Method to return to local sway mode
    public void ReturnToLocalSway()
    {
        useSwayBase = false;
        pivot.transform.localPosition = originalPosition;
        pivot.transform.localRotation = originalRotation;

        Debug.Log("Returned to local sway mode");
    }

    void ApplyIdleSway()
    {
        float time = Time.time * swaySpeed;

        float noiseX = (Mathf.PerlinNoise(time + noiseOffsetX, 0f) - 0.5f) * 2f;
        float noiseY = (Mathf.PerlinNoise(time + noiseOffsetY, 1f) - 0.5f) * 2f;
        float noiseRotation = (Mathf.PerlinNoise(time + noiseOffsetRotation, 2f) - 0.5f) * 2f;

        Vector3 swayPosition = originalPosition + new Vector3(
            noiseX * swayAmountX,
            noiseY * swayAmountY,
            0f
        );

        // A Hop rides on top of the sway (zero unless one is running).
        pivot.transform.localPosition = swayPosition + hopOffset;

        Quaternion swayRotation = originalRotation * Quaternion.Euler(0f, 0f, noiseRotation * rotationAmount);
        pivot.transform.localRotation = swayRotation;
    }

    // NEW: Time-based processing
    public void ProcessWithExistingAudio(string scriptWithMarkers, AudioClip audio)
    {
        // Folder-mode background music plans its playlist against the
        // assembled voice length, which is first known right here — and the
        // recorder must not start until the bed is decoded and measured, or
        // the music would join the take late. When the media path already ran
        // (MediaPresentationSystem gates before forwarding) or folder mode is
        // off, the preload reports not-pending and this stays the original
        // fully synchronous flow.
        MugsTech.Background.BackgroundMusicPlayer.BeginFolderPreload(audio.length);
        MugsTech.Background.TakeLoudness.Begin(audio, voiceAudio); // no-op when the media path already started it
        if (MugsTech.Background.BackgroundMusicPlayer.FolderPreloadPending || MugsTech.Background.TakeLoudness.Pending)
        {
            StartCoroutine(BeginPlaybackWhenMusicReady(scriptWithMarkers, audio));
            return;
        }
        BeginPlaybackAndTracking(scriptWithMarkers, audio);
    }

    // Bounded wait so a music hiccup can never hang a take: the preloader
    // self-caps at 30s and flags the failure via MusicTakeLog; this cap is
    // only a belt-and-braces backstop above that.
    IEnumerator BeginPlaybackWhenMusicReady(string scriptWithMarkers, AudioClip audio)
    {
        const float timeout = 65f; // music preload (self-caps at 30 s) + the loudness pass
        float waited = 0f;
        while (waited < timeout && (MugsTech.Background.BackgroundMusicPlayer.FolderPreloadPending ||
                                    MugsTech.Background.TakeLoudness.Pending))
        {
            waited += Time.unscaledDeltaTime;
            yield return null;
        }
        BeginPlaybackAndTracking(scriptWithMarkers, audio);
    }

    void BeginPlaybackAndTracking(string scriptWithMarkers, AudioClip audio)
    {
        (cleanScript, timeMarkers) = ParseScriptWithTimeMarkers(scriptWithMarkers, audio.length);

        // An emotion written on the same beat as an extreme-zoom cut fires on
        // the cut's own frame. SegmentSequencer already joins tags written
        // together (TagBeats); this catches anything it couldn't, e.g. a run
        // with no measured pause to snap to.
        if (mediaPresentation == null)
            mediaPresentation = FindObjectOfType<MediaPresentationSystem>();
        if (extremeZoomCutWindow > 0f && mediaPresentation != null)
            foreach (string moved in ShareExtremeZoomCutFrames(timeMarkers, mediaPresentation.ExtremeZoomCutTimes(),
                                                               extremeZoomCutWindow))
                Debug.Log("[Zoom] " + moved);

        // Arrive on the word: an emotion that would change his face while he
        // is rising from off stage is put on the first frame of the rise, as a
        // cut — he comes up already wearing it instead of changing on landing.
        if (mediaPresentation != null)
            foreach (string moved in ApplyArrivalFaces(timeMarkers, mediaPresentation.LedArrivalWindows()))
                Debug.Log("[Stage] " + moved);

        voiceAudio.clip = audio;
        voiceAudio.Play();  // Always play audio, recording or not

        if (autoRecord && recorder != null)
        {
            // The recorder STOPS this playback and restarts it once the video
            // encoder is warm, so the narration is never spoken into the
            // encoder's spawn-stall padding (which put every visual ~0.7s late
            // in the muxed file). Trackers wait for the restart — see
            // WaitForPlaybackStart / PlayWhenCaptureWarm.
            recorder.StartRecordingWithAudio();
        }

        StartCoroutine(TrackEmotionsByTime());
    }

    // Resolved lazily by TrackEmotionsByTime. Anything that stops the narration
    // AudioSource mid-script (a {Video:} used to Pause() it) makes isPlaying read
    // FALSE, so the loop consults IsShowingMedia to tell a still-running take
    // apart from a finished one — and to keep firing while a trailing clip or
    // image is on screen after the audio ends.
    private MediaPresentationSystem mediaPresentation;

    // SIMPLIFIED: Pure time-based tracking
    // True when an extreme-zoom jump-cut ({Zoom:ExtremeIn} / {Zoom:ExtremeOut})
    // fires within extremeZoomCutWindow of the given marker time — those
    // emotion changes swap instantly instead of animating. See
    // MediaPresentationSystem.HasExtremeZoomCutNear.
    bool OnExtremeZoomCut(float markerTime)
    {
        return extremeZoomCutWindow > 0f
            && mediaPresentation != null
            && mediaPresentation.HasExtremeZoomCutNear(markerTime, extremeZoomCutWindow);
    }

    // True when a change of shot — a cut to a close stance or back from one
    // (MugsTech.Stage.StageMath.AlwaysCuts) — fires on this marker's beat:
    // the face changes with the cut, not across it. Never true for a script
    // without a close stance.
    bool OnShotCut(float markerTime)
    {
        return mediaPresentation != null
            && mediaPresentation.HasShotCutNear(markerTime, MugsTech.Stage.StageMath.ShotCutBeatSeconds);
    }

    // The emotion last asked for (what a transition that is still running is on its way to).
    private string lastEmotionAsked;

    /// <summary>
    /// A change of shot lands on this frame: an emotion change that is still
    /// animating (a crossfade mid-blend, a grow, a hop, a squash) ends on its
    /// face now. Nothing happens when no transition is running.
    /// </summary>
    public void FinishEmotionTransitionNow()
    {
        if (currentAnimation == null && pendingCrossfadeSprite == null && !crossfadeRunning && !growRunning && !hopRunning) return;
        if (string.IsNullOrEmpty(lastEmotionAsked) || emotionMap == null || !emotionMap.ContainsKey(lastEmotionAsked)) return;
        ChangeEmotion(lastEmotionAsked, PresenterTransitionSettings.Style.Cut);
    }

    /// <summary>
    /// Each window is an arrival from off stage that starts early: (the
    /// start of his move, its tag's time). An emotion whose time falls in a
    /// window — the face written with the arrival — moves to the window's
    /// start and becomes a cut. Emotions outside the windows are untouched.
    /// Returns one line per emotion moved.
    /// </summary>
    public static List<string> ApplyArrivalFaces(List<TimeMarkerData> markers, IList<Vector2> windows)
    {
        var moved = new List<string>();
        if (markers == null || windows == null || windows.Count == 0) return moved;
        const float after = 0.02f;   // a face stamped a moment after the tag is still the arrival's
        foreach (TimeMarkerData m in markers)
            foreach (Vector2 w in windows)
            {
                if (m.triggerTime < w.x - 1e-3f || m.triggerTime > w.y + after) continue;
                moved.Add($"{m.emotion} at {m.triggerTime:F3}s is the face he arrives with: applied at {w.x:F3}s, as his rise starts (a cut).");
                m.triggerTime = w.x;
                m.transitionOverride = PresenterTransitionSettings.Style.Cut;
                break;
            }
        if (moved.Count > 0)
        {
            var order = new Dictionary<TimeMarkerData, int>();
            for (int i = 0; i < markers.Count; i++) order[markers[i]] = i;
            markers.Sort((a, b) => a.triggerTime != b.triggerTime ? a.triggerTime.CompareTo(b.triggerTime) : order[a].CompareTo(order[b]));
        }
        return moved;
    }

    /// <summary>
    /// Moves every emotion marker within <paramref name="window"/> seconds of an
    /// extreme-zoom cut onto that cut's time (the nearest one), so the swap and
    /// the camera snap land on the same frame, then re-sorts by time (stable,
    /// so markers sharing a time keep script order and the last one written
    /// wins, as before). Returns one line per marker moved. Pure.
    /// </summary>
    public static List<string> ShareExtremeZoomCutFrames(List<TimeMarkerData> markers, IList<float> cuts, float window)
    {
        var moved = new List<string>();
        if (markers == null || cuts == null || cuts.Count == 0 || window <= 0f) return moved;
        foreach (TimeMarkerData m in markers)
        {
            float best = float.NaN;
            foreach (float c in cuts)
                if (Mathf.Abs(c - m.triggerTime) <= window &&
                    (float.IsNaN(best) || Mathf.Abs(c - m.triggerTime) < Mathf.Abs(best - m.triggerTime)))
                    best = c;
            if (float.IsNaN(best) || Mathf.Abs(best - m.triggerTime) < 0.0005f) continue;
            moved.Add($"{m.emotion} moved {m.triggerTime:F3}s -> {best:F3}s onto the extreme-zoom cut " +
                      $"({(best - m.triggerTime) * 1000f:+0;-0} ms).");
            m.triggerTime = best;
        }
        if (moved.Count > 0)
        {
            var order = new Dictionary<TimeMarkerData, int>();
            for (int i = 0; i < markers.Count; i++) order[markers[i]] = i;
            markers.Sort((a, b) => a.triggerTime != b.triggerTime
                ? a.triggerTime.CompareTo(b.triggerTime)
                : order[a].CompareTo(order[b]));
        }
        return moved;
    }

    IEnumerator TrackEmotionsByTime()
    {
        lastTriggeredMarker = -1;

        if (mediaPresentation == null)
            mediaPresentation = FindObjectOfType<MediaPresentationSystem>();

        // When a recording is being made, playback starts a few frames AFTER
        // this coroutine: the recorder holds voiceAudio.Play() until the video
        // encoder's frame pacing settles (CrossPlatformRecorder.PlayWhenCaptureWarm),
        // so sampling isPlaying on the first frame would exit before the take
        // began. Wait for playback, bounded so a failed take can't hang us.
        float waitedForStart = 0f;
        while ((voiceAudio == null || !voiceAudio.isPlaying) && waitedForStart < 10f)
        {
            waitedForStart += Time.unscaledDeltaTime;
            yield return null;
        }

        // Without the `|| IsShowingMedia` guard this loop exits the moment the
        // AudioSource stops and every later emotion is silently dropped.
        while (voiceAudio.isPlaying ||
               (mediaPresentation != null && mediaPresentation.IsShowingMedia))
        {
            float currentTime = voiceAudio.time + timingOffset;

            // Check each marker
            for (int i = lastTriggeredMarker + 1; i < timeMarkers.Count; i++)
            {
                if (currentTime >= timeMarkers[i].triggerTime)
                {
                    var marker = timeMarkers[i];

                    // Precedence: an explicit per-tag override ({Emotion,Style})
                    // wins; otherwise markers inside the start window jump-cut
                    // (Cut) so nothing animates in the first moment of the
                    // recording; otherwise markers riding an extreme-zoom camera
                    // cut jump-cut too (the snap is the transition); otherwise
                    // the global style from the main menu.
                    PresenterTransitionSettings.Style style =
                        marker.transitionOverride
                        ?? (marker.triggerTime < instantCutStartWindow || OnExtremeZoomCut(marker.triggerTime) || OnShotCut(marker.triggerTime)
                                ? PresenterTransitionSettings.Style.Cut
                                : activeTransition);

                    // A Video style without animated changes: every one is a cut,
                    // whatever the menu and the tag ask for.
                    if (!MugsTech.Style.VideoStyle.Active.EmotionsAnimate)
                        style = PresenterTransitionSettings.Style.Cut;

                    Debug.Log($"Triggering emotion {marker.emotion} at {currentTime:F2}s ({PresenterTransitionSettings.Label(style)})");
                    ChangeEmotion(marker.emotion, style);
                    lastTriggeredMarker = i;
                }
                else
                {
                    break; // Haven't reached this marker yet
                }
            }

            yield return null;
        }

        Debug.Log("Audio finished playing");
    }

    /// <summary>
    /// Instantly swap to an emotion with no transition animation — a clean
    /// jump-cut. Used by ScreenTransitionController's onCovered so the expression
    /// is already changed while the screen is fully covered (the squash / crossfade
    /// / shake would otherwise play in view as the transition reveals). No-op for
    /// an unknown emotion name (logs a warning, same as the timed path).
    /// </summary>
    public void SetEmotionImmediate(string emotion)
    {
        ChangeEmotion(emotion, PresenterTransitionSettings.Style.Cut);
    }

    void ChangeEmotion(string emotion, PresenterTransitionSettings.Style style)
    {
        if (emotionMap == null || string.IsNullOrEmpty(emotion))
        {
            Debug.LogError("Invalid emotion or emotionMap!");
            return;
        }

        if (emotionMap.ContainsKey(emotion))
        {
            lastEmotionAsked = emotion;
            if (avatarRenderer != null)
            {
                if (currentAnimation != null)
                {
                    StopCoroutine(currentAnimation);
                    currentAnimation = null;
                }
                // A stopped crossfade leaves both renderers mid-blend: land it
                // on its target and restore full opacity before the next
                // transition starts from a clean frame.
                if (pendingCrossfadeSprite != null)
                {
                    avatarRenderer.sprite = pendingCrossfadeSprite;
                    NormalizeSpriteSize(avatarRenderer);
                    pendingCrossfadeSprite = null;
                }
                crossfadeRunning = false;
                avatarRenderer.color = Color.white;
                if (crossfadeRenderer != null)
                {
                    crossfadeRenderer.color  = new Color(1f, 1f, 1f, 0f);
                    crossfadeRenderer.sprite = null;
                }
                if (growRunning)
                {
                    pivot.transform.localScale = growRestScale;
                    growRunning = false;
                }
                if (hopRunning) EndHop();

                Sprite sprite = emotionMap[emotion];
                switch (style)
                {
                    case PresenterTransitionSettings.Style.Crossfade:
                        currentAnimation = StartCoroutine(CrossfadeAnimation(sprite));
                        break;
                    case PresenterTransitionSettings.Style.Grow:
                        currentAnimation = StartCoroutine(GrowAnimation(sprite));
                        break;
                    case PresenterTransitionSettings.Style.Shrink:
                        currentAnimation = StartCoroutine(ShrinkAnimation(sprite));
                        break;
                    case PresenterTransitionSettings.Style.Hop:
                        currentAnimation = StartCoroutine(HopAnimation(sprite));
                        break;
                    case PresenterTransitionSettings.Style.Shake:
                        currentAnimation = StartCoroutine(ShakeTransition(sprite));
                        break;
                    case PresenterTransitionSettings.Style.Blink:
                    case PresenterTransitionSettings.Style.BlinkHeavy:
                    case PresenterTransitionSettings.Style.Cut:
                        RouteThroughBlink(style, sprite);
                        break;
                    default:
                        currentAnimation = StartCoroutine(SquashStretchAnimation(sprite));
                        break;
                }
                Debug.Log($"Changed emotion to: {emotion} ({PresenterTransitionSettings.Label(style)})");
            }
        }
        else
        {
            Debug.LogWarning($"Emotion '{emotion}' not found!");
        }
    }

    // Routes Blink / Blink (Heavy) / Cut through MugsEmotionTransition: the actual
    // sprite swap (and crossfade-overlay cleanup) runs at the fully-closed instant
    // of the blink — or immediately, for Cut. The blink only scales the pivot's
    // height, so idle sway (position/rotation) composes with it and we leave
    // currentAnimation null. Falls back to an instant swap if no blink component
    // is available (e.g. pivot unassigned).
    void RouteThroughBlink(PresenterTransitionSettings.Style style, Sprite newSprite)
    {
        System.Action apply = () =>
        {
            avatarRenderer.sprite = newSprite;
            NormalizeSpriteSize(avatarRenderer);

            if (crossfadeRenderer != null)
            {
                crossfadeRenderer.color  = new Color(1f, 1f, 1f, 0f);
                crossfadeRenderer.sprite = null;
            }
        };

        if (mugsBlink != null)
        {
            EmotionTransition t =
                style == PresenterTransitionSettings.Style.BlinkHeavy ? EmotionTransition.BlinkHeavy :
                style == PresenterTransitionSettings.Style.Cut        ? EmotionTransition.Cut        :
                                                                        EmotionTransition.Blink;
            mugsBlink.ChangeEmotion(apply, t);
        }
        else
        {
            apply();
        }

        currentAnimation = null;
    }

    // 'Hop' style — chosen in the main menu only; there is deliberately no
    // {Emotion,Hop} tag keyword (the creator's call, 2026-11-16).
    // (MugsTech.Stage.HopMath): he ducks, the expression changes at
    // the bottom of the duck, and he springs back up a little past rest and
    // settles. Position and scale are both offsets on the pivot — the idle
    // sway keeps running underneath (it adds hopOffset), and the stage's own
    // moves live on the parent, so a hop composes with a pop-up or a peek.
    private bool hopRunning;
    private Vector3 hopOffset;
    private Vector3 hopRestScale;

    IEnumerator HopAnimation(Sprite newSprite)
    {
        Transform rig = pivot.transform;
        hopRestScale = rig.localScale;
        hopRunning = true;

        // His height in the pivot's own space, so the duck is the same share
        // of him at any size (he is smaller while he peeks).
        float height = avatarRenderer.bounds.size.y;
        Transform parent = rig.parent;
        float toLocal = parent != null && Mathf.Abs(parent.lossyScale.y) > 1e-5f ? 1f / parent.lossyScale.y : 1f;

        bool swapped = false;
        float t = 0f;
        float total = Mathf.Max(0.05f, hopDuration);
        while (t < total)
        {
            t += Time.deltaTime;
            MugsTech.Stage.HopMath.Pose pose = MugsTech.Stage.HopMath.At(t, total, hopDuckAmount, hopSquash);
            if (pose.Swapped && !swapped)
            {
                avatarRenderer.sprite = newSprite;
                NormalizeSpriteSize(avatarRenderer);
                swapped = true;
            }
            hopOffset = new Vector3(0f, pose.Lift * height * toLocal, 0f);
            rig.localScale = new Vector3(hopRestScale.x * pose.ScaleX, hopRestScale.y * pose.ScaleY, hopRestScale.z);
            if (!enableIdleSway) rig.localPosition = originalPosition + hopOffset;
            yield return null;
        }

        if (!swapped)
        {
            avatarRenderer.sprite = newSprite;
            NormalizeSpriteSize(avatarRenderer);
        }
        EndHop();
        currentAnimation = null;
    }

    // Back to the rest pose exactly — at the end of a hop, or when another
    // emotion change interrupts one.
    void EndHop()
    {
        hopOffset = Vector3.zero;
        if (pivot != null)
        {
            pivot.transform.localScale = hopRestScale;
            if (!enableIdleSway) pivot.transform.localPosition = originalPosition;
        }
        hopRunning = false;
    }

    IEnumerator SquashStretchAnimation(Sprite newSprite)
    {
        Transform avatarTransform = pivot.transform;
        Vector3 originalScale = avatarTransform.localScale;

        float elapsed = 0f;
        float phaseDuration = animationDuration / 3f;

        // Phase 1: Squash down
        while (elapsed < phaseDuration)
        {
            elapsed += Time.deltaTime;
            float t = elapsed / phaseDuration;
            t = t * t;

            float scaleY = Mathf.Lerp(1f, 1f / squashAmount, t);
            float scaleX = Mathf.Lerp(1f, squashAmount, t);

            avatarTransform.localScale = new Vector3(
                originalScale.x * scaleX,
                originalScale.y * scaleY,
                originalScale.z
            );

            yield return null;
        }

        avatarRenderer.sprite = newSprite;
        NormalizeSpriteSize(avatarRenderer);

        elapsed = 0f;

        // Phase 2: Stretch up
        while (elapsed < phaseDuration)
        {
            elapsed += Time.deltaTime;
            float t = elapsed / phaseDuration;
            t = 1f - (1f - t) * (1f - t);

            float scaleY = Mathf.Lerp(1f / squashAmount, squashAmount, t);
            float scaleX = Mathf.Lerp(squashAmount, 1f / squashAmount, t);

            avatarTransform.localScale = new Vector3(
                originalScale.x * scaleX,
                originalScale.y * scaleY,
                originalScale.z
            );

            yield return null;
        }

        elapsed = 0f;

        // Phase 3: Settle back
        while (elapsed < phaseDuration)
        {
            elapsed += Time.deltaTime;
            float t = elapsed / phaseDuration;
            t = t * t * t;

            float scaleY = Mathf.Lerp(squashAmount, 1f, t);
            float scaleX = Mathf.Lerp(1f / squashAmount, 1f, t);

            avatarTransform.localScale = new Vector3(
                originalScale.x * scaleX,
                originalScale.y * scaleY,
                originalScale.z
            );

            yield return null;
        }

        avatarTransform.localScale = originalScale;

        currentAnimation = null;
    }

    // 'Grow' style: the presenter swells uniformly to growAmount over the first
    // half of growDuration, the sprite swaps at the peak, then it settles back to
    // the original size over the second half. Ease-out both ways so the swell
    // launches quickly and the return lands softly.
    IEnumerator GrowAnimation(Sprite newSprite)
    {
        Transform avatarTransform = pivot.transform;
        growRestScale = avatarTransform.localScale;
        growRunning = true;

        float halfDuration = growDuration / 2f;
        float elapsed = 0f;

        // Phase 1: grow to the peak
        while (elapsed < halfDuration)
        {
            elapsed += Time.deltaTime;
            float t = elapsed / halfDuration;
            t = 1f - (1f - t) * (1f - t);

            avatarTransform.localScale = growRestScale * Mathf.Lerp(1f, growAmount, t);
            yield return null;
        }

        avatarRenderer.sprite = newSprite;
        NormalizeSpriteSize(avatarRenderer);

        elapsed = 0f;

        // Phase 2: settle back to the original size
        while (elapsed < halfDuration)
        {
            elapsed += Time.deltaTime;
            float t = elapsed / halfDuration;
            t = 1f - (1f - t) * (1f - t);

            avatarTransform.localScale = growRestScale * Mathf.Lerp(growAmount, 1f, t);
            yield return null;
        }

        avatarTransform.localScale = growRestScale;
        growRunning = false;

        currentAnimation = null;
    }

    // 'Shrink' style — the mirror of Grow, with the swap up front: the new
    // expression lands instantly, then the presenter dips uniformly to
    // shrinkAmount over the first shrinkDipFraction of shrinkDuration and springs
    // back to the original size over the rest. Ease-out on both legs — the dip
    // launches quickly and the recovery lands softly — so a 0.2s run reads as a
    // snappy "recoil" rather than a bounce. Shares Grow's rest-scale bookkeeping
    // so an interruption restores the pivot exactly like Grow does, and — like
    // Grow — only ever writes localScale, so idle sway keeps running underneath
    // (growRunning lets Update know; see there).
    IEnumerator ShrinkAnimation(Sprite newSprite)
    {
        avatarRenderer.sprite = newSprite;
        NormalizeSpriteSize(avatarRenderer);

        Transform avatarTransform = pivot.transform;
        growRestScale = avatarTransform.localScale;
        growRunning = true;

        float dipDuration    = shrinkDuration * shrinkDipFraction;
        float returnDuration = shrinkDuration - dipDuration;
        float elapsed = 0f;

        // Phase 1: dip down to the smallest size
        while (elapsed < dipDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / dipDuration);
            t = 1f - (1f - t) * (1f - t);

            avatarTransform.localScale = growRestScale * Mathf.Lerp(1f, shrinkAmount, t);
            yield return null;
        }

        elapsed = 0f;

        // Phase 2: spring back to the original size
        while (elapsed < returnDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / returnDuration);
            t = 1f - (1f - t) * (1f - t);

            avatarTransform.localScale = growRestScale * Mathf.Lerp(shrinkAmount, 1f, t);
            yield return null;
        }

        avatarTransform.localScale = growRestScale;
        growRunning = false;

        currentAnimation = null;
    }

    IEnumerator CrossfadeAnimation(Sprite newSprite)
    {
        // True crossfade: the incoming sprite fades in on the overlay renderer
        // while the outgoing one fades away underneath it, so parts of the old
        // silhouette that stick out past the new one dissolve instead of
        // popping off on the final frame.
        crossfadeRenderer.sprite = newSprite;
        crossfadeRenderer.flipX = avatarRenderer.flipX;
        NormalizeSpriteSize(crossfadeRenderer);
        pendingCrossfadeSprite = newSprite;
        crossfadeRunning = true;

        float elapsed = 0f;
        while (elapsed < crossfadeDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / crossfadeDuration);
            float inAlpha = t * t * (3f - 2f * t);

            // Two stacked translucent sprites can only composite to full
            // opacity while the BOTTOM one is fully opaque — any overlap of
            // the two fades lets the background bleed through the presenter.
            // So the outgoing sprite holds alpha 1 until the incoming one is
            // nearly solid, then releases over the last quarter: worst-case
            // combined coverage stays ~98% (vs ~89% when the fades overlapped,
            // a visible translucency flash on bright backdrops).
            float outAlpha = 1f;
            if (t > 0.75f)
            {
                float u = (t - 0.75f) / 0.25f;
                outAlpha = 1f - u * u * (3f - 2f * u);
            }

            crossfadeRenderer.color = new Color(1f, 1f, 1f, inAlpha);
            avatarRenderer.color    = new Color(1f, 1f, 1f, outAlpha);
            yield return null;
        }

        // Swap: the main renderer takes over the new sprite, overlay goes invisible
        avatarRenderer.sprite = newSprite;
        NormalizeSpriteSize(avatarRenderer);
        avatarRenderer.color = Color.white;
        crossfadeRenderer.color = new Color(1f, 1f, 1f, 0f);
        crossfadeRenderer.sprite = null;
        pendingCrossfadeSprite = null;
        crossfadeRunning = false;

        currentAnimation = null;
    }

    // Shake variant — reproduces the MugsTech preview's "Shake" transition:
    // swap the expression instantly, then let MugsShake shudder the character
    // side-to-side and settle. We hold currentAnimation non-null for the shake's
    // length so idle sway (which writes the same pivot transform) stays
    // suppressed until the shudder settles back to rest. Falls back to a plain
    // instant swap if no MugsShake is available (e.g. pivot unassigned).
    IEnumerator ShakeTransition(Sprite newSprite)
    {
        avatarRenderer.sprite = newSprite;
        NormalizeSpriteSize(avatarRenderer);

        if (mugsShake != null)
        {
            mugsShake.Play();
            yield return new WaitForSeconds(mugsShake.duration);
        }
        else
        {
            // No shake component — yield one frame so ChangeEmotion's
            // currentAnimation assignment lands before we clear it below
            // (otherwise idle sway would stay suppressed).
            yield return null;
        }

        currentAnimation = null;
    }

    /// <summary>
    /// Rescales the given renderer's transform so its sprite renders at the same
    /// world-space height as the baseline (neutral) sprite — regardless of the
    /// source image's pixel dimensions. Preserves the scale the user configured
    /// on avatarRenderer in the Inspector by applying a multiplicative ratio.
    /// </summary>
    void NormalizeSpriteSize(SpriteRenderer renderer)
    {
        if (!normalizeSpriteSize) return;
        if (renderer == null || renderer.sprite == null) return;
        if (baselineSpriteHeight <= 0f) return;

        float currentHeight = renderer.sprite.bounds.size.y;
        if (currentHeight <= 0f) return;

        float ratio = baselineSpriteHeight / currentHeight;
        renderer.transform.localScale = initialAvatarScale * ratio;
    }

    // {Emotion}, {Emotion,T=X.XXX}, or with a per-tag transition override:
    // {Emotion,Style} where Style is one of Cut / Blink / BlinkHeavy /
    // SquashStretch / Crossfade / Shake / Grow / Shrink (BlinkHeavy is listed
    // before Blink so the longer keyword wins). The Style modifier is accepted either before
    // (group 2) or after (group 4) the pre-processor's appended ,T= so all of
    // {Emotion,Style}, {Emotion,Style,T=X} and {Emotion,T=X,Style} parse.
    // Position/Zoom/Media markers carry a ':' and are stripped before this runs —
    // and a colon tag can never match anyway: a stray {Pause:0.8,T=1.2} is not
    // an emotion (TtsPipelineSelfTests checks it against this very regex).
    const string EmotionStyleAlt = "Cut|BlinkHeavy|Blink|SquashStretch|Crossfade|Shake|Grow|Shrink";
    public static readonly Regex EmotionTagRegex = new Regex(
        @"\{(\w+)(?:,(" + EmotionStyleAlt + @"))?(?:,T=(\d+(?:\.\d+)?))?(?:,(" + EmotionStyleAlt + @"))?\}");

    // Time-based markers. Prefers exact T=X.XXX timestamps baked in by the
    // ElevenLabs pre-processor; falls back to proportional char-count timing
    // when no T= is present (scripts that haven't been pre-processed).
    (string, List<TimeMarkerData>) ParseScriptWithTimeMarkers(string script, float audioDuration)
    {
        List<TimeMarkerData> markerList = new List<TimeMarkerData>();
        string clean = script;

        Regex regex = EmotionTagRegex;
        MatchCollection matches = regex.Matches(script);

        string scriptWithoutMarkers = regex.Replace(script, "");
        int totalChars = Mathf.Max(1, scriptWithoutMarkers.Length);

        foreach (Match match in matches)
        {
            string emotion = match.Groups[1].Value;

            // Optional per-tag transition override, accepted before (group 2) or
            // after (group 4) the appended ,T=. Null when absent → the marker uses
            // the global / start-window style chosen at trigger time.
            string modifier = match.Groups[2].Success ? match.Groups[2].Value
                            : match.Groups[4].Success ? match.Groups[4].Value
                            : null;
            PresenterTransitionSettings.Style? styleOverride = null;
            if (modifier != null &&
                PresenterTransitionSettings.TryParse(modifier,
                                                     out PresenterTransitionSettings.Style parsedStyle))
            {
                styleOverride = parsedStyle;
            }

            float markerTime;
            if (match.Groups[3].Success &&
                float.TryParse(match.Groups[3].Value,
                               System.Globalization.NumberStyles.Float,
                               System.Globalization.CultureInfo.InvariantCulture,
                               out float parsed))
            {
                markerTime = parsed;
            }
            else
            {
                string textBeforeMarker = script.Substring(0, match.Index);
                string cleanTextBefore = regex.Replace(textBeforeMarker, "");
                markerTime = (cleanTextBefore.Length / (float)totalChars) * audioDuration;
            }

            markerList.Add(new TimeMarkerData
            {
                triggerTime = markerTime,
                emotion = emotion,
                transitionOverride = styleOverride
            });

            Debug.Log($"Marker '{emotion}'{(styleOverride.HasValue ? $" [{styleOverride.Value}]" : "")} will trigger at {markerTime:F2}s");

            clean = clean.Replace(match.Value, "");
        }

        return (clean, markerList);
    }
}

[System.Serializable]
public class TimeMarkerData
{
    public float triggerTime; // Time in seconds when emotion should trigger
    public string emotion;

    // Optional per-tag transition override from {Emotion,Style}. Null = use the
    // global style (or the start-window jump-cut) chosen at trigger time.
    public PresenterTransitionSettings.Style? transitionOverride;
}

/// <summary>
/// One Name → Sprite pair for HybridAvatarSystem.emotionImageOverrides, the
/// inspector-authored emotion set used when "Use Emotion Array Override" is on.
/// </summary>
[System.Serializable]
public class EmotionImageEntry
{
    [Tooltip("The {Name} your script / Claude fires for this expression, e.g. " +
             "Hyped → {Hyped}. Letters, digits, and underscores only (this is what " +
             "the script tag parser matches).")]
    public string emotionName;

    [Tooltip("The sprite shown for this emotion.")]
    public Sprite sprite;
}