using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Evereal.VideoCapture;
using Diag = System.Diagnostics;

/// <summary>
/// Persistent owner of a single recording run. Spawned by the main menu when the
/// user presses "Start Recording", survives across the scene swap into the
/// recording scene, hosts a full-screen Screen-Space-Overlay "recording in
/// progress" screen (NOT captured by Evereal when the recorder is in Camera
/// source mode — overlay UI is excluded from camera captures), subscribes to
/// the VideoCapture OnComplete/OnError events, and routes the result back to
/// the main menu.
///
/// Note on the progress screen: it relies on CrossPlatformRecorder's default
/// RecordingSource.Camera. In RecordingSource.Screen mode the whole window is
/// captured, overlay included, so the progress screen stays hidden for that take.
/// </summary>
public class RecordingSession : MonoBehaviour
{
    public const string RecordingSceneName = "SampleScene";
    public const string MainMenuSceneName  = "MainMenu";

    public class RecordingResult
    {
        public enum Status { Generating, Saved, Failed }
        public Status State = Status.Generating;
        public string SavePath;
        public string ErrorMessage;

        // Convenience for callers that only need a simple success/failure read.
        public bool Success => State == Status.Saved;
    }

    public static RecordingSession Instance { get; private set; }
    public static RecordingResult LastResult { get; private set; }

    /// <summary>
    /// Fired whenever <see cref="LastResult"/> changes (recording stopped and is
    /// generating, saved, failed). UI code can subscribe to refresh itself
    /// without polling.
    /// </summary>
    public static event System.Action ResultChanged;

    static void RaiseResultChanged()
    {
        var handler = ResultChanged;
        if (handler == null) return;
        try { handler(); }
        catch (System.Exception e)
        {
            Debug.LogError("[RecordingSession] ResultChanged handler threw: " + e);
        }
    }

    VideoCapture capture;
    bool subscribed;
    bool handedOff;   // capture has stopped and we've returned to the main menu
    bool finished;    // final result (saved/failed) has been delivered; session may be destroyed
    bool finalizing;          // OnComplete arrived; FinalizeAfterMux owns completion now
    bool muxRecoveryStarted;  // watchdog self-mux fallback owns completion now

    // The Evereal capture rig (the VideoCapture prefab's root GameObject) is
    // carried across the scene swap back to the main menu so its encoder
    // thread callbacks, muxer and event-delivering Update() keep running while
    // the video finalizes. Destroyed in OnDestroy with the session.
    GameObject preservedCaptureRoot;

    // Exact output paths snapshotted at hand-off time, while the encoder
    // objects are still alive, so the fallback mux never has to guess via
    // folder scans.
    string pendingVideoTempPath;   // encoder's video file (silent on wav+mux paths)
    string pendingWavPath;         // AudioRecorder's wav (null on GPU-native audio path)
    string pendingFinalVideoPath;  // where Evereal's muxer puts the finished file

    // Wall-clock length of the take, measured by the watchdog from the moment
    // capture reports STARTED to the moment it stops. Everything that has to
    // work through the whole recording afterwards (Evereal's muxer, the ffmpeg
    // fallback) is given time in proportion to it — see FinalizeBudgetSec.
    float takeStartedRealtime = -1f;
    float recordedSeconds;

    // Full-screen progress overlay — see BuildIndicator.
    GameObject indicatorRoot;
    Image glowImage;
    Image progressRing;
    RectTransform activityArc;
    Image recDot;
    Text stateText;
    Text takeNameText;
    Text percentText;
    Text timeText;
    Text statusText;
    Text remainingText;

    enum IndicatorPhase { Preparing, Recording, WrappingUp }

    // What the overlay's texts currently show, so they are only rebuilt when a
    // value changes — not every frame mid-take, where allocations cost frames.
    IndicatorPhase shownPhase;
    int shownPercent = -1;
    int shownElapsedSec = -1;
    int shownTotalSec = -1;
    bool takeNameShown;

    // Progress tracking — percent is audio-playback-driven: (voiceAudio.time /
    // voiceAudio.clip.length). Cached so we can latch to 100% during the
    // "generating" phase after the audio stops.
    AudioSource voiceAudio;
    float displayedPercent;
    float clipLengthSec;   // narration length once its clip is known (0 before)

    static Sprite cachedSolidSprite;
    static Sprite cachedDiskSprite;
    static Sprite cachedProgressRingSprite;
    static Sprite cachedThinRingSprite;
    static Sprite cachedGlowSprite;

    public static void Begin()
    {
        // Tear down any leftover session before starting a new one. A previous
        // take can still be alive here if it's finalizing a video in the
        // background, or if it got stuck because Evereal never raised
        // OnComplete/OnError (the watchdog otherwise keeps the session around
        // for its whole finalize budget). The Start button only exists on the
        // main menu, so
        // reaching this point always means a fresh take is wanted — never let a
        // stale session silently block it. This is what lets the user record
        // repeatedly without restarting the app.
        if (Instance != null)
            Instance.DisposeSession();

        // The take's Video style is decided here, once, BEFORE the recording
        // scene loads: that scene's objects ask it as they wake.
        MugsTech.Style.VideoStyle.BeginTake();

        GameObject host = new GameObject("RecordingSession");
        DontDestroyOnLoad(host);
        Instance = host.AddComponent<RecordingSession>();
        SceneManager.LoadScene(RecordingSceneName);
    }

    // Fully tears down this session right now, so a new one can take its place.
    // Stops coroutines (watchdog / finalize), drops capture subscriptions,
    // removes the overlay, and clears the singleton BEFORE the replacement
    // session's Awake runs (otherwise Awake would see a non-null Instance that
    // isn't itself and destroy the new session instead).
    void DisposeSession()
    {
        finished = true;            // neutralise any late OnComplete/OnError
        StopAllCoroutines();
        UnsubscribeFromCapture();
        SceneManager.sceneLoaded -= HandleSceneLoaded;
        if (indicatorRoot != null) { Destroy(indicatorRoot); indicatorRoot = null; }
        if (Instance == this) Instance = null;
        Destroy(gameObject);
    }

    // If the game is started with the recording scene already active (typical
    // editor workflow: press Play while SampleScene is open), nobody will have
    // called Begin() — no RecordingSession exists, and when the video ends
    // there is no one to load the main menu, so the user gets stuck in the
    // recording scene. Auto-spawn one here so the return path is guaranteed.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void AutoBootstrapInRecordingScene()
    {
        if (Instance != null) return;
        if (SceneManager.GetActiveScene().name != RecordingSceneName) return;
        GameObject host = new GameObject("RecordingSession");
        DontDestroyOnLoad(host);
        host.AddComponent<RecordingSession>();
    }

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;

        BuildIndicator();
        SetIndicatorVisible(false);
        SceneManager.sceneLoaded += HandleSceneLoaded;

        // sceneLoaded does NOT fire for a scene that is already active when we
        // subscribe (auto-bootstrap path). Run the same setup manually so the
        // indicator shows and we subscribe to capture events.
        if (SceneManager.GetActiveScene().name == RecordingSceneName)
            EnterRecordingScene();
    }

    void OnDestroy()
    {
        SceneManager.sceneLoaded -= HandleSceneLoaded;
        UnsubscribeFromCapture();
        // The indicator canvas is a separate DontDestroyOnLoad object, so it
        // isn't taken down with this GameObject automatically — destroy it here
        // so each finished take doesn't leave an orphan overlay canvas behind.
        if (indicatorRoot != null) { Destroy(indicatorRoot); indicatorRoot = null; }
        // Same for the preserved capture rig — every terminal path destroys
        // this session, so tearing the rig down here guarantees a stale
        // VideoCapture (and its AudioRecorder/FFmpegMuxer singletons) never
        // leaks into the next take.
        if (preservedCaptureRoot != null) { Destroy(preservedCaptureRoot); preservedCaptureRoot = null; }
        if (Instance == this) Instance = null;
    }

    // -----------------------------------------------------------------------
    // Scene transitions
    // -----------------------------------------------------------------------

    void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (scene.name == RecordingSceneName)     EnterRecordingScene();
        else if (scene.name == MainMenuSceneName)
        {
            MugsTech.Style.VideoStyle.EndTake();   // nothing outside a take is styled
            LeaveRecordingScene();
        }
    }

    void EnterRecordingScene()
    {
        finished = false;
        handedOff = false;
        finalizing = false;
        muxRecoveryStarted = false;
        pendingVideoTempPath = null;
        pendingWavPath = null;
        pendingFinalVideoPath = null;
        takeStartedRealtime = -1f;
        recordedSeconds = 0f;
        voiceAudio = null;
        displayedPercent = 0f;
        clipLengthSec = 0f;
        shownPercent = shownElapsedSec = shownTotalSec = -1;
        takeNameShown = false;
        if (takeNameText != null) takeNameText.text = "";
        if (progressRing != null) progressRing.fillAmount = 0f;

        // The overlay is opaque and full-screen — in Screen-source mode it would
        // BE the recording. Camera source (the default) renders off-screen.
        bool screenCapture = RecorderCapturesScreen();
        if (screenCapture)
            Debug.LogWarning("[RecordingSession] Recorder is in Screen source mode — the full-screen progress " +
                             "overlay would be recorded, so it stays hidden for this take.");
        SetIndicatorVisible(!screenCapture);
        StartCoroutine(SubscribeWhenReady());
    }

    static bool RecorderCapturesScreen()
    {
        var recorder = FindAnyObjectByType<CrossPlatformRecorder>(FindObjectsInactive.Include);
        return recorder != null && recorder.recordingSource == CrossPlatformRecorder.RecordingSource.Screen;
    }

    void LeaveRecordingScene()
    {
        SetIndicatorVisible(false);
        // IMPORTANT: do NOT destroy here. When we hand off on capture stop we
        // may still be in the Generating state — the session stays alive so
        // OnComplete can still deliver the final file path. Destruction is
        // performed by HandleCaptureComplete / HandleCaptureError / the
        // watchdog timeout / FinishWithFailure instead.
    }

    IEnumerator SubscribeWhenReady()
    {
        const float timeout = 15f;
        float elapsed = 0f;
        VideoCapture found = null;
        while (elapsed < timeout)
        {
            found = FindAnyObjectByType<VideoCapture>();
            if (found != null) break;
            elapsed += Time.unscaledDeltaTime;
            yield return null;
        }

        if (found == null)
        {
            Debug.LogError("[RecordingSession] No VideoCapture found in recording scene — returning to menu.");
            FinishWithFailure("VideoCapture component not found in scene");
            yield break;
        }

        capture = found;
        capture.OnComplete += HandleCaptureComplete;
        capture.OnError    += HandleCaptureError;
        subscribed = true;

        // Seed the narration AudioSource reference. UpdateProgressPercent will
        // re-acquire each frame if this initial pick turns out to be null or
        // doesn't have a clip assigned yet (audio is loaded asynchronously, so
        // .clip is typically still null at this point).
        TryDiscoverVoiceAudio();

        // Safety net: even if Evereal fails to raise OnComplete (encoder hiccup,
        // handler exception elsewhere, etc.), we still want to return to the
        // main menu. Watch capture.status instead and force the transition.
        StartCoroutine(WatchdogReturnToMenu());
    }

    IEnumerator WatchdogReturnToMenu()
    {
        // Wait up to 90 s for capture to actually start. (The folder-music
        // preload may legitimately hold the take for up to ~30 s on top of
        // audio/script loading, so the old 30 s window could give up on a
        // take that was about to begin.)
        float startWait = 0f;
        while (!handedOff && startWait < 90f)
        {
            if (capture != null && capture.status == CaptureStatus.STARTED) break;
            startWait += Time.unscaledDeltaTime;
            yield return null;
        }
        if (handedOff) yield break;
        if (capture == null || capture.status != CaptureStatus.STARTED) yield break;
        takeStartedRealtime = Time.realtimeSinceStartup;

        // Capture is running — wait until its status leaves STARTED. Evereal
        // logs "[VideoCapture] Video capture session stopped, generating video..."
        // from StopCapture() at that exact moment, so this is our reliable cue
        // that the recording itself is done (file finalisation still follows).
        while (!handedOff && capture != null && capture.status == CaptureStatus.STARTED)
            yield return null;
        recordedSeconds = Mathf.Max(0f, Time.realtimeSinceStartup - takeStartedRealtime);
        if (handedOff) yield break;

        // Hand off to the main menu immediately with a "Generating video..."
        // status. The session stays alive (DontDestroyOnLoad) so OnComplete /
        // OnError can still deliver the final save path and update the UI.
        Debug.Log("[RecordingSession] Capture stopped — generating video, returning to main menu.");
        HandOffAsGenerating();

        // With the capture rig preserved across the scene swap, OnComplete
        // normally arrives within seconds on a short take — but Evereal's muxer
        // works through the whole recording, so on a long 1080p take it
        // legitimately runs for minutes. Give it time in proportion to the take
        // (FinalizeBudgetSec). If it still hasn't reported by then, don't just
        // fail: SelfMuxRecover first looks for the muxer's own output on disk,
        // and only muxes the finished silent video + wav itself (ffmpeg is
        // bundled) when that output is missing or dead — so one video WITH
        // sound is still delivered either way.
        float finalizeTimeout = WatchdogBudgetSec();
        float elapsed = 0f;
        while (!finished && !finalizing && elapsed < finalizeTimeout)
        {
            elapsed += Time.unscaledDeltaTime;
            yield return null;
        }
        if (finished || finalizing) yield break;

        Debug.LogWarning("[RecordingSession] No completion event after " + finalizeTimeout.ToString("0") +
                         "s (take " + recordedSeconds.ToString("0") + "s, capture status " +
                         (capture != null ? capture.status.ToString() : "n/a") +
                         ") — checking the muxer's output before falling back.");
        yield return SelfMuxRecover();
    }

    // -----------------------------------------------------------------------
    // Finalize budgets
    // -----------------------------------------------------------------------
    //
    // Evereal's muxer and the ffmpeg fallback both work through the whole take,
    // so the time they legitimately need grows with the recording, and a fixed
    // constant is always wrong at some length: the old 60 s watchdog + 180 s
    // ffmpeg cap declared a perfectly healthy 7:39 take lost (2026-09-10).
    //
    // Sized against that take (1920x1080 @ 8 Mbps, 453 MB of video): Evereal's
    // muxer — a stream copy — delivered its file about 6 minutes after capture
    // stopped, ~0.8x the take's length, while a fallback ffmpeg was competing
    // for the same disk; that fallback managed 293 MB in the 180 s it was
    // allowed, i.e. ~1.5 MB/s each. 90 s per recorded minute is roughly twice
    // that pace. The floor is the old ffmpeg cap, so nothing gets shorter, and
    // covers short takes where fixed costs dominate. None of this is a hard
    // cut-off for a muxer that is visibly still writing (WaitForRealMuxerOutput
    // keeps waiting while its file grows) — it is when we start looking.
    const float FinalizeBudgetFloorSec     = 180f;
    const float FinalizeBudgetPerMinuteSec = 90f;

    // An `-i` probe only reads a header; a long cap would just delay a
    // genuine failure.
    const float FfmpegProbeTimeoutSec = 60f;

    // Test hooks — unset in production. They shrink the budgets so the race
    // between the watchdog, the fallback and Evereal's muxer can be forced on
    // any take without a rebuild.
    const string FinalizeBudgetEnv = "AUTOAVATARGEN_FINALIZE_BUDGET_SEC";
    const string MuxTimeoutEnv     = "AUTOAVATARGEN_FFMPEG_MUX_TIMEOUT_SEC";
    const string RealMuxGraceEnv   = "AUTOAVATARGEN_REALMUX_GRACE_SEC";

    static float FinalizeBudgetSec(float recordedSec)
        => FinalizeBudgetFloorSec + FinalizeBudgetPerMinuteSec * Mathf.Max(0f, recordedSec) / 60f;

    // How long the watchdog gives Evereal's muxer before looking for itself.
    float WatchdogBudgetSec() => EnvSecondsOr(FinalizeBudgetEnv, FinalizeBudgetSec(recordedSeconds));

    // How long one ffmpeg mux (the fallback, or the orphan-wav re-attach on
    // the normal path) may run before RunFfmpeg kills it.
    float MuxTimeoutSec() => EnvSecondsOr(MuxTimeoutEnv, FinalizeBudgetSec(recordedSeconds));

    // How long a check waits for Evereal's output file to appear at all.
    float RealMuxGraceSec() => EnvSecondsOr(RealMuxGraceEnv, RealMuxAppearGraceSec, allowZero: true);

    static float EnvSecondsOr(string name, float computed, bool allowZero = false)
    {
        string raw = null;
        try { raw = Environment.GetEnvironmentVariable(name); } catch { }
        if (string.IsNullOrWhiteSpace(raw)) return computed;
        if (!float.TryParse(raw, System.Globalization.NumberStyles.Float,
                            System.Globalization.CultureInfo.InvariantCulture, out float s) ||
            s < 0f || (s == 0f && !allowZero))
        {
            Debug.LogWarning($"[RecordingSession] Ignoring {name}='{raw}' (not a valid number of seconds).");
            return computed;
        }
        Debug.LogWarning($"[RecordingSession] {name}={s:0.##} overrides the computed {computed:0}s (test hook).");
        return s;
    }

    // Last-resort finalization when Evereal never raises OnComplete: combine
    // the snapshotted video + wav into the intended final file ourselves.
    //
    // Getting here does NOT prove the muxer is dead. Evereal's muxer writes
    // straight into pendingFinalVideoPath and on a long 1080p take legitimately
    // runs for minutes; and once we unsubscribe below, a successful mux can no
    // longer be observed through its event. So the file on disk is consulted
    // at every step — before starting a competing ffmpeg, after the fallback
    // fails, and after it succeeds — and a take that completes is reported as
    // completed, whichever muxer delivered it.
    IEnumerator SelfMuxRecover()
    {
        muxRecoveryStarted = true;
        // A late OnComplete must not start a second, concurrent finalize pass
        // over the same files.
        UnsubscribeFromCapture();

        // How long a wait for Evereal's output may run. Deliberately NOT the
        // (hookable) ffmpeg cap: a killed fallback must never "prove" the real
        // muxer dead while its file is visibly still growing.
        float waitBudget = FinalizeBudgetSec(recordedSeconds);
        float muxCap     = MuxTimeoutSec();
        var real = new RealMuxOutput();

        // If Evereal's muxer finished and only the completion event got lost,
        // its file is complete. If it is still writing, the file keeps growing
        // and we wait for it rather than launch a second ffmpeg over the same
        // inputs. Only a missing or dead output goes on to the fallback.
        yield return WaitForRealMuxerOutput(waitBudget, RealMuxGraceSec(), real);
        if (real.complete)
        {
            Debug.Log("[RecordingSession] The real muxer delivered '" + Path.GetFileName(real.path) +
                      "' (its completion event never arrived) — using it.");
            yield return AdoptRealMuxerOutput(real.path);
            yield break;
        }
        if (real.exists)
        {
            Debug.LogWarning("[RecordingSession] '" + Path.GetFileName(real.path) + "' exists but is not a " +
                             "readable video and has stopped growing — treating the real muxer as dead.");
        }

        string video = pendingVideoTempPath;
        if (string.IsNullOrEmpty(video) || !File.Exists(video))
        {
            FinishRecovery(false, null,
                "Recording produced no video file (expected '" + video + "').");
            yield break;
        }

        // The encoder thread may still be flushing — wait until the file size
        // is stable across two consecutive checks (capped at 30s).
        yield return WaitForFileSizeToSettle(video, 30f, 1, new FileSettleResult());

        string wav = (!string.IsNullOrEmpty(pendingWavPath) && File.Exists(pendingWavPath))
            ? pendingWavPath
            : FindRecentOrphanWav(Path.GetDirectoryName(video));
        string finalPath = !string.IsNullOrEmpty(pendingFinalVideoPath) ? pendingFinalVideoPath : video;

        if (wav == null)
        {
            // No separate audio file. On GPU-native paths that is normal —
            // the audio is baked straight into the video — but Evereal's
            // muxer also deletes its wav when it GIVES UP, and renaming that
            // silent video to the final name would report a take with no
            // sound as saved. So when audio was being captured, the video
            // must actually carry it.
            if (capture != null && capture.captureAudio)
            {
                string ffmpegProbePath = GetBundledFfmpegPath();
                ProcResult silentProbe = new ProcResult();
                if (!string.IsNullOrEmpty(ffmpegProbePath) && File.Exists(ffmpegProbePath))
                    yield return RunFfmpeg(ffmpegProbePath, $"-hide_banner -i \"{video}\"", silentProbe, FfmpegProbeTimeoutSec);
                if (silentProbe.started && silentProbe.stderr != null && !silentProbe.stderr.Contains("Audio:"))
                {
                    FinishRecovery(false, null,
                        "Recording produced a silent video and its audio file is gone — the muxer " +
                        $"never delivered a file with sound. Video kept: '{video}'.");
                    yield break;
                }
            }

            // Just give the file its intended final name.
            string dest = finalPath;
            try
            {
                if (!string.Equals(video, dest, StringComparison.OrdinalIgnoreCase))
                {
                    if (File.Exists(dest)) File.Delete(dest);
                    File.Move(video, dest);
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[RecordingSession] Could not rename '{video}' to '{dest}': {e.Message}");
                dest = video; // keep the original location — still a valid take
            }
            FinishRecovery(true, dest, null);
            yield break;
        }

        string ffmpegPath = GetBundledFfmpegPath();
        if (string.IsNullOrEmpty(ffmpegPath) || !File.Exists(ffmpegPath))
        {
            FinishRecovery(false, null,
                $"ffmpeg not found at '{ffmpegPath}'. Video: '{video}', audio: '{wav}'.");
            yield break;
        }

        // If the video already carries sound (GPU-native encoding bakes the
        // audio in directly), the wav we found is stale or belongs to another
        // take — muxing it in would REPLACE the correct audio. Rename only.
        ProcResult probe = new ProcResult();
        yield return RunFfmpeg(ffmpegPath, $"-hide_banner -i \"{video}\"", probe, FfmpegProbeTimeoutSec);
        if (probe.started && probe.stderr != null && probe.stderr.Contains("Audio:"))
        {
            Debug.Log("[RecordingSession] Video already has an audio stream — renaming only.");
            string dest = finalPath;
            try
            {
                if (!string.Equals(video, dest, StringComparison.OrdinalIgnoreCase))
                {
                    if (File.Exists(dest)) File.Delete(dest);
                    File.Move(video, dest);
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[RecordingSession] Could not rename '{video}' to '{dest}': {e.Message}");
                dest = video;
            }
            FinishRecovery(true, dest, null);
            yield break;
        }

        // Evereal's muxer starts the moment the encoder flush ends, which may
        // have been during the waits above — look once more before competing
        // with it over the same source files.
        yield return WaitForRealMuxerOutput(waitBudget, RealMuxGraceSec(), real);
        if (real.complete)
        {
            Debug.Log("[RecordingSession] The real muxer delivered '" + Path.GetFileName(real.path) +
                      "' while the fallback was preparing — using it.");
            yield return AdoptRealMuxerOutput(real.path);
            yield break;
        }

        string muxedTemp = finalPath + ".muxing.mp4";
        try { if (File.Exists(muxedTemp)) File.Delete(muxedTemp); }
        catch (Exception e)
        {
            FinishRecovery(false, null, $"Could not clear temp file '{muxedTemp}': {e.Message}");
            yield break;
        }

        string ffArgs = string.Format(
            "-y -hide_banner -loglevel warning -i \"{0}\" -i \"{1}\" " +
            "-map 0:v:0 -map 1:a:0 -c:v copy -c:a aac -shortest \"{2}\"",
            video, wav, muxedTemp);
        Debug.Log($"[RecordingSession] Mux fallback: '{Path.GetFileName(video)}' + " +
                  $"'{Path.GetFileName(wav)}' -> '{Path.GetFileName(finalPath)}' " +
                  $"(up to {muxCap:0}s).");

        ProcResult mux = new ProcResult();
        yield return RunFfmpeg(ffmpegPath, ffArgs, mux, muxCap);
        if (!mux.started || mux.exitCode != 0 || !File.Exists(muxedTemp))
        {
            // A killed ffmpeg can hold its output open for a moment longer.
            yield return DeleteFileWithRetry(muxedTemp);

            // Evereal may have finished while the fallback was running — we
            // stopped listening for its event above, so the file on disk is
            // the only signal.
            yield return WaitForRealMuxerOutput(waitBudget, RealMuxGraceSec(), real);
            if (real.complete)
            {
                Debug.LogWarning("[RecordingSession] Fallback mux failed, but the real muxer " +
                                 "delivered '" + Path.GetFileName(real.path) + "' — using it.");
                yield return AdoptRealMuxerOutput(real.path);
                yield break;
            }

            string why = mux.timedOut
                ? $"timed out — ffmpeg was killed after {mux.timeoutSec:0}s without finishing; " +
                  "this is a timeout, not an ffmpeg error"
                : !mux.started
                    ? "ffmpeg could not be started"
                    : $"ffmpeg exit {mux.exitCode}";
            FinishRecovery(false, null,
                $"Mux fallback failed ({why}). stderr: {mux.stderr} " +
                $"Files kept: video '{video}', audio '{wav}'.");
            yield break;
        }

        // The fallback produced a file. If Evereal has meanwhile delivered its
        // own, that one wins: it is the same take, and deleting a file a
        // still-running muxer holds open would fail anyway.
        yield return WaitForRealMuxerOutput(waitBudget, RealMuxGraceSec(), real);
        if (real.complete)
        {
            Debug.Log("[RecordingSession] Fallback mux succeeded, but the real muxer also delivered '" +
                      Path.GetFileName(real.path) + "' — using the real muxer's file.");
            yield return DeleteFileWithRetry(muxedTemp);
            yield return AdoptRealMuxerOutput(real.path);
            yield break;
        }

        try
        {
            if (File.Exists(finalPath) &&
                !string.Equals(finalPath, muxedTemp, StringComparison.OrdinalIgnoreCase))
            {
                File.Delete(finalPath);
            }
            File.Move(muxedTemp, finalPath);
        }
        catch (Exception e)
        {
            FinishRecovery(false, null, $"Muxed file could not be moved to '{finalPath}': {e.Message}");
            yield break;
        }

        // Cleanup of the now-redundant inputs must never fail the take.
        if (!string.Equals(video, finalPath, StringComparison.OrdinalIgnoreCase))
            yield return DeleteFileWithRetry(video);
        yield return DeleteFileWithRetry(wav);

        FinishRecovery(true, finalPath, null);
    }

    // -----------------------------------------------------------------------
    // Watching Evereal's own output
    // -----------------------------------------------------------------------
    //
    // Evereal's muxer writes straight into the final path, so its file exists
    // and grows for as long as it works, and the moov atom that makes an mp4
    // readable is written last. The file is accepted as the take once it has
    // stopped growing AND the bundled ffmpeg reads a video and an audio stream
    // from it — a half-written file fails that probe ("moov atom not found").
    // One that stops growing but never becomes readable is a dead partial (the
    // muxer died mid-write): after RealMuxDeadQuietSec of that it is given up
    // on, and the size it died at is remembered so later checks don't wait
    // for it again.
    const int   RealMuxQuietChecks    = 3;    // seconds without growth before probing
    const float RealMuxDeadQuietSec   = 90f;  // no growth and unreadable this long = dead
    const float RealMuxAppearGraceSec = 15f;  // a muxer just handed the video creates
                                              // its file within a couple of seconds
    const float EncoderQuietSec       = 10f;  // temp video not growing this long while the
                                              // status is still STOPPED = encoder parked

    class RealMuxOutput
    {
        public string path;          // pendingFinalVideoPath at the time of the check
        public bool   complete;      // stopped growing AND readable — this is the take
        public bool   exists;
        public long   size = -1;
        public long   deadSize = -1; // size at which it was judged a dead partial
    }

    IEnumerator WaitForRealMuxerOutput(float maxWaitSec, float appearGraceSec, RealMuxOutput r)
    {
        r.path = pendingFinalVideoPath;
        r.complete = false;
        r.exists = false;
        r.size = -1;
        if (string.IsNullOrEmpty(r.path)) yield break;

        // Not there (yet)? While the encoder is still writing the temp video
        // (capture status STOPPED, temp still growing) the muxer has not even
        // been handed the file, so its output cannot exist — keep waiting.
        // Once the encoder is done, Evereal creates its output within a
        // couple of seconds; allow appearGraceSec for that, then stop looking.
        float waited = 0f, graceUsed = 0f, tempQuiet = 0f;
        long  lastTemp = long.MinValue;
        while (MeasureFileSize(r.path) < 0)
        {
            if (waited >= maxWaitSec) yield break;
            bool encoderWriting = false;
            if (capture != null && capture.status == CaptureStatus.STOPPED &&
                !string.IsNullOrEmpty(pendingVideoTempPath))
            {
                long tempSize = MeasureFileSize(pendingVideoTempPath);
                if (tempSize != lastTemp) { lastTemp = tempSize; tempQuiet = 0f; }
                else tempQuiet += 1f;
                encoderWriting = tempQuiet < EncoderQuietSec;
            }
            if (!encoderWriting)
            {
                if (graceUsed >= appearGraceSec) yield break;
                graceUsed += 1f;
            }
            yield return new WaitForSecondsRealtime(1f);
            waited += 1f;
        }
        r.exists = true;

        string ffmpegPath = GetBundledFfmpegPath();
        bool canProbe = !string.IsNullOrEmpty(ffmpegPath) && File.Exists(ffmpegPath);
        var settle = new FileSettleResult();
        long  unreadableSize = -1;
        float unreadableFor  = 0f;
        while (waited < maxWaitSec)
        {
            yield return WaitForFileSizeToSettle(r.path, maxWaitSec - waited, RealMuxQuietChecks, settle);
            waited += settle.waitedSec;
            r.size = settle.size;
            if (settle.size < 0) { r.exists = false; yield break; }   // vanished
            if (!settle.settled) yield break;                         // still growing when the budget ran out
            if (settle.size == r.deadSize) yield break;               // already judged dead at this size

            if (settle.size != unreadableSize)
            {
                // Quiet at a new size — is it a finished video now?
                if (!canProbe)
                {
                    // Nothing to validate with; a settled file is the best
                    // signal there is (and without ffmpeg no fallback is
                    // possible anyway).
                    r.complete = true;
                    yield break;
                }
                ProcResult probe = new ProcResult();
                yield return RunFfmpeg(ffmpegPath, $"-hide_banner -i \"{r.path}\"", probe, FfmpegProbeTimeoutSec);
                if (probe.started && probe.stderr != null &&
                    probe.stderr.Contains("Video:") && probe.stderr.Contains("Audio:"))
                {
                    r.complete = true;
                    yield break;
                }
                unreadableSize = settle.size;
                unreadableFor  = 0f;
                continue;
            }

            // Quiet and still unreadable: either the writer paused, or it died.
            unreadableFor += settle.waitedSec;
            if (unreadableFor >= RealMuxDeadQuietSec)
            {
                r.deadSize = settle.size;
                yield break;
            }
        }
    }

    // The real muxer's file is the take. Its inputs — the silent temp video and
    // the wav — are normally deleted by Evereal's own muxer thread moments
    // after it finishes, but an automation run quits the app as soon as the
    // result lands and can cut that short, so finish the cleanup here. Never
    // fails the take.
    IEnumerator AdoptRealMuxerOutput(string path)
    {
        // Let Evereal's thread do its own cleanup first, so two deleters don't
        // race on the same file (File.Delete on a missing file is a no-op).
        yield return new WaitForSecondsRealtime(2f);
        foreach (string input in new[] { pendingVideoTempPath, pendingWavPath })
        {
            if (string.IsNullOrEmpty(input)) continue;
            if (string.Equals(input, path, StringComparison.OrdinalIgnoreCase)) continue;
            yield return DeleteFileWithRetry(input);
        }
        FinishRecovery(true, path, null);
    }

    class FileSettleResult
    {
        public bool  settled;    // size stayed the same for the requested checks
        public long  size = -1;  // last measured size, -1 if the file is missing
        public float waitedSec;  // seconds spent in this call
    }

    // Polls a file once per second until its size has stayed the same for
    // `stableChecks` consecutive polls (the writer has stopped), or
    // `maxWaitSec` passes. Returns at once if the file is missing.
    IEnumerator WaitForFileSizeToSettle(string path, float maxWaitSec, int stableChecks, FileSettleResult result)
    {
        result.settled = false;
        result.waitedSec = 0f;
        long lastSize = -1;
        int stable = 0;
        while (true)
        {
            long size = MeasureFileSize(path);
            result.size = size;
            if (size < 0) yield break;
            if (size > 0 && size == lastSize)
            {
                if (++stable >= stableChecks) { result.settled = true; yield break; }
            }
            else
            {
                stable = 0;
            }
            lastSize = size;
            if (result.waitedSec >= maxWaitSec) yield break;
            yield return new WaitForSecondsRealtime(1f);
            result.waitedSec += 1f;
        }
    }

    // Length of a file another process may still be writing, or -1 if it
    // doesn't exist. Reading it through an open handle reports the live size
    // even where the directory entry lags behind the writer.
    static long MeasureFileSize(string path)
    {
        try
        {
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read,
                                           FileShare.ReadWrite | FileShare.Delete))
                return fs.Length;
        }
        catch (FileNotFoundException) { return -1; }
        catch (DirectoryNotFoundException) { return -1; }
        catch
        {
            try { return File.Exists(path) ? new FileInfo(path).Length : -1; }
            catch { return -1; }
        }
    }

    void FinishRecovery(bool ok, string savePath, string error)
    {
        finished = true;
        if (ok)
        {
            Debug.Log($"[RecordingSession] Recovery produced '{savePath}'.");
            // Folder-music credits sidecar — written on EVERY saved take
            // (manual GUI and --auto-script alike), so it lives here on the
            // completion path, not in AutomationRunner. Never throws.
            MugsTech.Background.MusicTakeLog.WriteCreditsSidecar(savePath);
            LastResult = new RecordingResult
            {
                State = RecordingResult.Status.Saved,
                SavePath = savePath
            };
        }
        else
        {
            Debug.LogError($"[RecordingSession] {error}");
            LastResult = new RecordingResult
            {
                State = RecordingResult.Status.Failed,
                ErrorMessage = error
            };
        }
        RaiseResultChanged();
        Destroy(gameObject); // OnDestroy tears down the preserved rig + indicator
    }

    void HandOffAsGenerating()
    {
        if (handedOff) return;
        handedOff = true;
        // Must run BEFORE the scene swap: loading the main menu destroys the
        // recording scene, and with it the Evereal capture rig whose encoder
        // thread is still finishing the video.
        PreserveCapturePipeline();
        LastResult = new RecordingResult { State = RecordingResult.Status.Generating };
        RaiseResultChanged();
        ReturnToMainMenu();
    }

    // Carries the Evereal capture rig across the scene swap. Destroying it
    // with the recording scene (the old behavior) fires VideoCapture.OnDisable,
    // which unsubscribes the encoder-thread completion callback BEFORE the
    // encoder finishes (~1s after StopCapture). The muxer thread then never
    // receives the video file and parks forever, leaving a silent .mp4 plus an
    // orphan audio_*.wav, and OnComplete never fires — THAT was the
    // split-audio/video bug. The rig must stay ACTIVE (deactivating triggers
    // the same OnDisable), so only the components that would interfere with
    // the main menu are disabled.
    void PreserveCapturePipeline()
    {
        if (capture == null) return;

        // Snapshot the exact output paths while the encoder objects are alive,
        // for the self-mux fallback and the orphan-wav cleanup.
        EncoderBase encoder = capture.GetEncoder();
        pendingVideoTempPath = encoder != null ? encoder.videoSavePath : null;

        if (AudioRecorder.singleton != null)
        {
            string wav = AudioRecorder.singleton.GetRecordedAudio();
            // Recency guard: the singleton can outlive a take, so only trust a
            // wav that was actually written by this session's recording.
            if (!string.IsNullOrEmpty(wav) && File.Exists(wav) &&
                File.GetLastWriteTime(wav) > DateTime.Now.AddMinutes(-10))
            {
                pendingWavPath = wav;
            }
        }

        if (FFmpegMuxer.singleton != null && encoder != null &&
            !string.IsNullOrEmpty(FFmpegMuxer.singleton.customFileName))
        {
            // Mirrors FFmpegMuxer.StartMux's output naming (saveFolderFullPath
            // already ends with a separator).
            pendingFinalVideoPath = FFmpegMuxer.singleton.saveFolderFullPath +
                                    FFmpegMuxer.singleton.customFileName + "." +
                                    Utils.GetEncoderPresetExt(encoder.encoderPreset);
        }

        GameObject root = capture.transform.root.gameObject;
        DontDestroyOnLoad(root);
        preservedCaptureRoot = root;
        foreach (Camera cam in root.GetComponentsInChildren<Camera>(true))
            cam.enabled = false;
        foreach (AudioListener listener in root.GetComponentsInChildren<AudioListener>(true))
            listener.enabled = false;
        foreach (AudioSource src in root.GetComponentsInChildren<AudioSource>(true))
            src.Stop();

        Debug.Log("[RecordingSession] Capture rig preserved across scene swap. " +
                  $"video='{pendingVideoTempPath}', audio='{pendingWavPath}', " +
                  $"final='{pendingFinalVideoPath}'.");
    }

    void UnsubscribeFromCapture()
    {
        if (subscribed && capture != null)
        {
            capture.OnComplete -= HandleCaptureComplete;
            capture.OnError    -= HandleCaptureError;
        }
        subscribed = false;
    }

    // -----------------------------------------------------------------------
    // Capture callbacks
    // -----------------------------------------------------------------------

    void HandleCaptureComplete(object sender, CaptureCompleteEventArgs args)
    {
        if (finished || muxRecoveryStarted) return;
        finalizing = true; // the watchdog must not start a concurrent recovery
        Debug.Log($"[RecordingSession] Capture complete: {args.SavePath}");
        UnsubscribeFromCapture();
        // Fold a leftover audio_*.wav (Evereal's intermediate or a failed-mux
        // leftover) back into the .mp4 before we mark the result Saved, so the
        // user only ever sees a single combined file.
        StartCoroutine(FinalizeAfterMux(args.SavePath));
    }

    IEnumerator FinalizeAfterMux(string videoPath)
    {
        yield return CombineOrphanAudioIntoVideo(videoPath);

        if (finished) yield break;
        finished = true;
        // Folder-music credits sidecar — see FinishRecovery for why it lives
        // on the completion paths. Never throws.
        MugsTech.Background.MusicTakeLog.WriteCreditsSidecar(videoPath);
        LastResult = new RecordingResult
        {
            State = RecordingResult.Status.Saved,
            SavePath = videoPath
        };
        RaiseResultChanged();

        if (!handedOff && SceneManager.GetActiveScene().name == RecordingSceneName)
        {
            handedOff = true;
            ReturnToMainMenu();
        }
        Destroy(gameObject);
    }

    void HandleCaptureError(object sender, CaptureErrorEventArgs args)
    {
        if (finished) return;
        finished = true;
        LastResult = new RecordingResult
        {
            State = RecordingResult.Status.Failed,
            ErrorMessage = args.ErrorCode.ToString()
        };
        Debug.LogError($"[RecordingSession] Capture error: {args.ErrorCode}");
        RaiseResultChanged();
        UnsubscribeFromCapture();

        if (!handedOff && SceneManager.GetActiveScene().name == RecordingSceneName)
        {
            handedOff = true;
            ReturnToMainMenu();
        }
        Destroy(gameObject);
    }

    void FinishWithFailure(string message)
    {
        finished = true;
        handedOff = true;
        LastResult = new RecordingResult
        {
            State = RecordingResult.Status.Failed,
            ErrorMessage = message
        };
        RaiseResultChanged();
        UnsubscribeFromCapture();
        ReturnToMainMenu();
        Destroy(gameObject);
    }

    void ReturnToMainMenu()
    {
        SceneManager.LoadScene(MainMenuSceneName);
    }

    // -----------------------------------------------------------------------
    // Indicator UI — a full-screen, fully opaque Screen Space Overlay.
    //
    // Opaque on purpose: while capturing, the window behind it only shows
    // Evereal's live-preview blit, which flickers badly on Linux/GL (the
    // recorded file is clean — the capture camera renders off-screen into its
    // own texture). Covering every pixel every frame hides that, and Overlay UI
    // never reaches a Camera-source capture. Nothing on it takes input
    // (raycastTarget off), so it never swallows clicks meant for the scene.
    //
    //   ● RECORDING                                  COLD_OPEN_STITCHED_…
    //
    //                         ╭─────────╮
    //                        │    42%    │   ← ring fills with the take;
    //                        │ 03:21/07:58│     a thin arc circles it
    //                         ╰─────────╯
    //                     Recording the take
    //                      4:37 remaining
    //
    //     The video is recorded off-screen — this screen is not part of it.
    // -----------------------------------------------------------------------

    static readonly Color OverlayBackground = new Color(0.055f, 0.063f, 0.082f, 1f);
    static readonly Color RecordRed         = new Color(1f, 0.32f, 0.28f, 1f);
    static readonly Color StandbyAmber      = new Color(1f, 0.76f, 0.34f, 1f);
    static readonly Color TextPrimary       = new Color(0.95f, 0.96f, 0.98f, 1f);
    static readonly Color TextMuted         = new Color(0.60f, 0.64f, 0.72f, 1f);
    static readonly Color TextFaint         = new Color(0.40f, 0.43f, 0.50f, 1f);

    const float RingDiameter = 460f;
    static readonly Vector2 Center = new Vector2(0.5f, 0.5f);
    static readonly Vector2 RingCenter = new Vector2(0f, 40f);

    void BuildIndicator()
    {
        indicatorRoot = new GameObject("RecordingIndicatorCanvas", typeof(RectTransform));
        // Edit mode too: the editor's overlay preview (RecordingOverlayPreview) builds it.
        if (Application.isPlaying) DontDestroyOnLoad(indicatorRoot);

        Canvas canvas = indicatorRoot.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 32000;
        CanvasScaler scaler = indicatorRoot.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;
        Transform root = indicatorRoot.transform;

        // Backdrop: solid, edge to edge — plus a soft glow behind the ring.
        Stretch(AddImage(root, "Backdrop", GetSolidSprite(), OverlayBackground).rectTransform);
        glowImage = AddImage(root, "Glow", GetGlowSprite(), Color.clear);
        Place(glowImage.rectTransform, Center, RingCenter, new Vector2(1150f, 1150f));

        // Header: phase dot + label (top-left), take name (top-right).
        recDot = AddImage(root, "RecDot", GetDiskSprite(), StandbyAmber);
        Place(recDot.rectTransform, new Vector2(0f, 1f), new Vector2(92f, -84f), new Vector2(22f, 22f));
        stateText = AddText(root, "State", "PREPARING", 28, FontStyle.Bold, TextPrimary, TextAnchor.MiddleLeft);
        Place(stateText.rectTransform, new Vector2(0f, 1f), new Vector2(120f, -84f), new Vector2(600f, 40f), new Vector2(0f, 0.5f));
        takeNameText = AddText(root, "TakeName", "", 22, FontStyle.Normal, TextMuted, TextAnchor.MiddleRight);
        Place(takeNameText.rectTransform, new Vector2(1f, 1f), new Vector2(-80f, -84f), new Vector2(1000f, 40f), new Vector2(1f, 0.5f));

        // Progress ring: faint track, red fill growing clockwise from the top
        // with the take, and a thin arc circling outside it so the screen
        // visibly lives even while the percentage sits still (e.g. preparing).
        Image track = AddImage(root, "RingTrack", GetProgressRingSprite(), new Color(1f, 1f, 1f, 0.035f));
        Place(track.rectTransform, Center, RingCenter, new Vector2(RingDiameter, RingDiameter));

        progressRing = AddImage(root, "RingFill", GetProgressRingSprite(), RecordRed);
        progressRing.type          = Image.Type.Filled;
        progressRing.fillMethod    = Image.FillMethod.Radial360;
        progressRing.fillOrigin    = (int)Image.Origin360.Top;
        progressRing.fillClockwise = true;
        progressRing.fillAmount    = 0f;
        Place(progressRing.rectTransform, Center, RingCenter, new Vector2(RingDiameter, RingDiameter));

        Image arc = AddImage(root, "ActivityArc", GetThinRingSprite(), new Color(1f, 1f, 1f, 0.30f));
        arc.type          = Image.Type.Filled;
        arc.fillMethod    = Image.FillMethod.Radial360;
        arc.fillOrigin    = (int)Image.Origin360.Top;
        arc.fillClockwise = true;
        arc.fillAmount    = 0.08f;
        Place(arc.rectTransform, Center, RingCenter, new Vector2(RingDiameter + 56f, RingDiameter + 56f));
        activityArc = arc.rectTransform;

        // Inside the ring: big percentage over elapsed / total.
        percentText = AddText(root, "Percent", "0%", 120, FontStyle.Bold, TextPrimary, TextAnchor.MiddleCenter);
        Place(percentText.rectTransform, Center, RingCenter + new Vector2(0f, 22f), new Vector2(420f, 150f));
        timeText = AddText(root, "Time", "--:-- / --:--", 30, FontStyle.Normal, TextMuted, TextAnchor.MiddleCenter);
        Place(timeText.rectTransform, Center, RingCenter + new Vector2(0f, -80f), new Vector2(420f, 44f));

        // Under the ring: what is happening, and how long is left.
        statusText = AddText(root, "Status", "", 36, FontStyle.Normal, TextPrimary, TextAnchor.MiddleCenter);
        Place(statusText.rectTransform, Center, new Vector2(0f, -272f), new Vector2(1400f, 50f));
        remainingText = AddText(root, "Remaining", "", 26, FontStyle.Normal, TextMuted, TextAnchor.MiddleCenter);
        Place(remainingText.rectTransform, Center, new Vector2(0f, -320f), new Vector2(1400f, 40f));

        Text hint = AddText(root, "Hint",
            "The video is recorded off-screen \u2014 this screen is not part of it.\n" +
            "Leave the window open; it returns to the menu when the take is finished.",
            22, FontStyle.Normal, TextFaint, TextAnchor.MiddleCenter);
        Place(hint.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 90f), new Vector2(1600f, 70f));

        ApplyIndicatorPhase(IndicatorPhase.Preparing);
    }

    static Image AddImage(Transform parent, string name, Sprite sprite, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        Image image = go.AddComponent<Image>();
        image.sprite = sprite;
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    static Text AddText(Transform parent, string name, string value, int size, FontStyle style, Color color, TextAnchor alignment)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        Text text = go.AddComponent<Text>();
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.text = value;
        text.fontSize = size;
        text.fontStyle = style;
        text.color = color;
        text.alignment = alignment;
        text.horizontalOverflow = HorizontalWrapMode.Overflow;
        text.verticalOverflow   = VerticalWrapMode.Overflow;
        text.raycastTarget = false;
        return text;
    }

    static void Place(RectTransform rect, Vector2 anchor, Vector2 position, Vector2 size, Vector2? pivot = null)
    {
        rect.anchorMin = anchor;
        rect.anchorMax = anchor;
        rect.pivot = pivot ?? new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
    }

    static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }

    void SetIndicatorVisible(bool visible)
    {
        if (indicatorRoot != null) indicatorRoot.SetActive(visible);
    }

    void Update()
    {
        if (indicatorRoot == null || !indicatorRoot.activeSelf) return;

        UpdateProgressPercent();

        bool capturing = capture != null && capture.status == CaptureStatus.STARTED;
        bool narrating = voiceAudio != null && voiceAudio.isPlaying;
        IndicatorPhase phase =
            !capturing || (!narrating && displayedPercent <= 0f) ? IndicatorPhase.Preparing
            : !narrating && displayedPercent >= 99f              ? IndicatorPhase.WrappingUp
            :                                                      IndicatorPhase.Recording;

        if (activityArc != null)
            activityArc.Rotate(0f, 0f, -150f * Time.unscaledDeltaTime);

        // The take's file name is only set once capture has started.
        if (!takeNameShown && capturing && takeNameText != null)
        {
            takeNameShown = true;
            if (FFmpegMuxer.singleton != null && !string.IsNullOrEmpty(FFmpegMuxer.singleton.customFileName))
                takeNameText.text = FFmpegMuxer.singleton.customFileName;
        }

        ApplyIndicatorPhase(phase);
    }

    // Phase colours and the readouts. Amber only while preparing — wrapping up
    // is still capturing, so it keeps the pulsing red dot. The texts are
    // rebuilt only when something visible changed.
    void ApplyIndicatorPhase(IndicatorPhase phase)
    {
        bool capturing = phase != IndicatorPhase.Preparing;
        Color phaseColor = capturing ? RecordRed : StandbyAmber;
        if (glowImage != null)
            glowImage.color = new Color(phaseColor.r, phaseColor.g, phaseColor.b, 0.08f);
        if (recDot != null)
        {
            phaseColor.a = capturing ? 0.45f + 0.55f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * 2.4f)) : 1f;
            recDot.color = phaseColor;
        }

        int percent    = phase == IndicatorPhase.WrappingUp ? 100 : Mathf.FloorToInt(displayedPercent);
        int totalSec   = Mathf.FloorToInt(clipLengthSec);
        int elapsedSec = phase == IndicatorPhase.WrappingUp
            ? totalSec
            : Mathf.FloorToInt(clipLengthSec * displayedPercent * 0.01f);

        if (phase == shownPhase && percent == shownPercent &&
            elapsedSec == shownElapsedSec && totalSec == shownTotalSec)
            return;
        shownPhase = phase;
        shownPercent = percent;
        shownElapsedSec = elapsedSec;
        shownTotalSec = totalSec;

        bool clipKnown = totalSec > 0;
        percentText.text = percent + "%";
        timeText.text = clipKnown ? FormatTime(elapsedSec) + " / " + FormatTime(totalSec) : "--:-- / --:--";

        switch (phase)
        {
            case IndicatorPhase.Preparing:
                stateText.text = "PREPARING";
                statusText.text = "Getting the scene ready\u2026";
                remainingText.text = "";
                break;
            case IndicatorPhase.Recording:
                stateText.text = "RECORDING";
                statusText.text = "Recording the take";
                remainingText.text = clipKnown ? FormatTime(totalSec - elapsedSec) + " remaining" : "";
                break;
            case IndicatorPhase.WrappingUp:
                stateText.text = "WRAPPING UP";
                statusText.text = "Letting the last visuals play out\u2026";
                remainingText.text = "";
                break;
        }
    }

    static string FormatTime(int seconds)
    {
        seconds = Mathf.Max(0, seconds);
        return seconds >= 3600
            ? (seconds / 3600) + ":" + (seconds / 60 % 60).ToString("00") + ":" + (seconds % 60).ToString("00")
            : (seconds / 60).ToString("00") + ":" + (seconds % 60).ToString("00");
    }

    // Drives the progress ring (and, via RefreshIndicatorTexts, the readouts).
    // Progress is measured against audio playback (voiceAudio.time /
    // clip.length — one stitched clip for the whole take) so it tracks the
    // actual narrative length the user will see in the output.
    //
    // State machine:
    //   - Before playback: 0%
    //   - While audio playing: monotonically increasing fraction of clip
    //   - After audio stops: latched at the last known value, then snapped to
    //     100% once capture is handed off (the "generating video" phase).
    void UpdateProgressPercent()
    {
        // If our voiceAudio reference is unusable (null, destroyed, or its
        // clip hasn't been assigned yet), try to re-acquire from the systems
        // that actually own the narration AudioSource. The reference cached
        // in SubscribeWhenReady can be stale if the recorder's inspector slot
        // was empty or pointed at a different AudioSource than the one that
        // ultimately gets the clip (HybridAvatarSystem.ProcessWithExistingAudio
        // is what assigns .clip and calls .Play). Without this re-acquisition
        // the percentage sticks at 0% the entire take.
        if (voiceAudio == null || voiceAudio.clip == null)
            TryDiscoverVoiceAudio();

        float pct = displayedPercent;

        if (voiceAudio != null && voiceAudio.clip != null && voiceAudio.clip.length > 0f)
        {
            clipLengthSec = voiceAudio.clip.length;
            float fraction = Mathf.Clamp01(voiceAudio.time / voiceAudio.clip.length);
            float live = fraction * 100f;

            if (voiceAudio.isPlaying)
            {
                // Don't go backwards — AudioSource.time can briefly reset to 0
                // on loop/seek boundaries which would cause a visual snap.
                pct = Mathf.Max(displayedPercent, live);
            }
            else if (handedOff || finished)
            {
                pct = 100f;
            }
            else if (live > 0f)
            {
                // Audio paused/ended but still in recording phase — hold where
                // it was rather than reset.
                pct = Mathf.Max(displayedPercent, live);
            }
        }
        else if (handedOff || finished)
        {
            pct = 100f;
        }

        displayedPercent = Mathf.Clamp(pct, 0f, 100f);
        if (progressRing != null)
            progressRing.fillAmount = displayedPercent * 0.01f;
    }

    // Walks the scene for the AudioSource that's actually carrying the
    // narration clip. We prefer the references wired on HybridAvatarSystem /
    // MediaPresentationSystem (which set .clip themselves) over the recorder
    // slot — the recorder's voiceAudio is sometimes left unset in scenes that
    // pre-date that field.
    void TryDiscoverVoiceAudio()
    {
        AudioSource candidate = voiceAudio;

        var avatarSystem = FindAnyObjectByType<HybridAvatarSystem>();
        if (avatarSystem != null && avatarSystem.voiceAudio != null)
            candidate = avatarSystem.voiceAudio;

        if (candidate == null || candidate.clip == null)
        {
            var mediaSystem = FindAnyObjectByType<MediaPresentationSystem>();
            if (mediaSystem != null && mediaSystem.voiceAudio != null &&
                (candidate == null || mediaSystem.voiceAudio.clip != null))
            {
                candidate = mediaSystem.voiceAudio;
            }
        }

        if (candidate == null)
        {
            var recorder = FindAnyObjectByType<CrossPlatformRecorder>();
            if (recorder != null && recorder.voiceAudio != null)
                candidate = recorder.voiceAudio;
        }

        if (candidate != null) voiceAudio = candidate;
    }

    // -----------------------------------------------------------------------
    // Post-capture: fold leftover audio_*.wav into the .mp4 so we end up with
    // a single combined file. Evereal usually handles this, but on some
    // GPU/driver paths its native muxer either silently skips the cleanup or
    // fails outright — this ensures we always converge on one output.
    // -----------------------------------------------------------------------

    IEnumerator CombineOrphanAudioIntoVideo(string videoPath)
    {
        if (string.IsNullOrEmpty(videoPath) || !File.Exists(videoPath))
            yield break;

        string folder = Path.GetDirectoryName(videoPath);
        if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder))
            yield break;

        // Prefer the wav path snapshotted at hand-off; fall back to scanning
        // the video's folder for takes that never went through hand-off.
        string orphanWav = (!string.IsNullOrEmpty(pendingWavPath) && File.Exists(pendingWavPath))
            ? pendingWavPath
            : FindRecentOrphanWav(folder);
        if (orphanWav == null) yield break;

        string ffmpegPath = GetBundledFfmpegPath();
        if (string.IsNullOrEmpty(ffmpegPath) || !File.Exists(ffmpegPath))
        {
            Debug.LogWarning(
                $"[RecordingSession] ffmpeg not found at '{ffmpegPath}' — leaving .wav beside the .mp4.");
            yield break;
        }

        // When Evereal's own muxer succeeded (the normal path now that the
        // capture rig survives the scene swap), the video already carries the
        // sound and the leftover wav is just the muxer thread's cleanup still
        // in flight — re-muxing would race that deletion for no benefit.
        ProcResult probe = new ProcResult();
        yield return RunFfmpeg(ffmpegPath, $"-hide_banner -i \"{videoPath}\"", probe, FfmpegProbeTimeoutSec);
        if (probe.started && probe.stderr != null && probe.stderr.Contains("Audio:"))
        {
            Debug.Log("[RecordingSession] Video already has an audio stream — no re-mux needed.");
            yield break;
        }

        string muxedTemp = videoPath + ".muxing.mp4";
        try { if (File.Exists(muxedTemp)) File.Delete(muxedTemp); }
        catch (Exception e)
        {
            Debug.LogError($"[RecordingSession] Could not clear temp file '{muxedTemp}': {e.Message}");
            yield break;
        }

        // -map 0:v:0 -map 1:a:0 pins the output to exactly one video + one
        // audio stream so we don't get duplicates even if Evereal already
        // embedded sound.
        string ffArgs = string.Format(
            "-y -hide_banner -loglevel warning -i \"{0}\" -i \"{1}\" " +
            "-map 0:v:0 -map 1:a:0 -c:v copy -c:a aac -shortest \"{2}\"",
            videoPath, orphanWav, muxedTemp);

        Debug.Log($"[RecordingSession] Combining '{Path.GetFileName(videoPath)}' + " +
                  $"'{Path.GetFileName(orphanWav)}' into one file.");

        ProcResult mux = new ProcResult();
        yield return RunFfmpeg(ffmpegPath, ffArgs, mux, MuxTimeoutSec());

        if (!mux.started || mux.exitCode != 0 || !File.Exists(muxedTemp))
        {
            string why = mux.timedOut
                ? $"timed out after {mux.timeoutSec:0}s — ffmpeg was killed; a timeout, not an ffmpeg error"
                : $"exit {mux.exitCode}";
            Debug.LogError($"[RecordingSession] ffmpeg mux failed ({why}). stderr: {mux.stderr}");
            try { if (File.Exists(muxedTemp)) File.Delete(muxedTemp); } catch { }
            yield break;
        }

        bool swapped = false;
        try
        {
            File.Delete(videoPath);
            File.Move(muxedTemp, videoPath);
            swapped = true;
            Debug.Log($"[RecordingSession] Combined into '{videoPath}'.");
        }
        catch (Exception e)
        {
            Debug.LogError($"[RecordingSession] Mux succeeded but swap failed: {e.Message}");
        }
        if (swapped)
            yield return DeleteFileWithRetry(orphanWav);
    }

    // -----------------------------------------------------------------------
    // ffmpeg process helpers
    // -----------------------------------------------------------------------

    class ProcResult
    {
        public bool started;
        public int exitCode = -1;
        public string stderr = "";
        // Set when RunFfmpeg killed the process at its cap. exitCode stays -1
        // then, so callers must look here first: a timeout is not an ffmpeg
        // error and must never be reported as one.
        public bool timedOut;
        public float timeoutSec;
    }

    // Runs ffmpeg and waits for it, killing it after `timeoutSec` (see
    // FfmpegProbeTimeoutSec for probes and MuxTimeoutSec() for muxes — a mux
    // works through the whole take, a probe only reads a header).
    IEnumerator RunFfmpeg(string ffmpegPath, string args, ProcResult result, float timeoutSec)
    {
        result.timeoutSec = timeoutSec;
        Diag.Process process;
        System.Threading.Tasks.Task<string> stderrTask;
        try
        {
            process = Diag.Process.Start(new Diag.ProcessStartInfo
            {
                FileName = ffmpegPath,
                Arguments = args,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardError = true,
                RedirectStandardOutput = true,
            });
            // Drain both pipes asynchronously so ffmpeg can never block on a
            // full pipe buffer while we wait for it to exit.
            stderrTask = process.StandardError.ReadToEndAsync();
            process.StandardOutput.ReadToEndAsync();
            result.started = true;
        }
        catch (Exception e)
        {
            Debug.LogError($"[RecordingSession] Failed to start ffmpeg: {e.Message}");
            yield break;
        }

        float waited = 0f;
        while (!process.HasExited && waited < timeoutSec)
        {
            waited += Time.unscaledDeltaTime;
            yield return null;
        }
        if (!process.HasExited)
        {
            result.timedOut = true;
            Debug.LogError($"[RecordingSession] ffmpeg did not finish within {timeoutSec:0}s — killing it. " +
                           "(This is a timeout, not an ffmpeg error.)");
            try { process.Kill(); } catch { }
            process.Dispose();
            yield break;
        }

        result.exitCode = process.ExitCode;
        try { result.stderr = stderrTask.Result; } catch { result.stderr = ""; }
        process.Dispose();
    }

    // Deleting leftover inputs must never fail a take — the wav can still be
    // briefly locked by Evereal's muxer thread. Retry a few times, then leave
    // the file in place with a warning.
    IEnumerator DeleteFileWithRetry(string path)
    {
        if (string.IsNullOrEmpty(path)) yield break;
        for (int attempt = 0; attempt < 3; attempt++)
        {
            bool done = false;
            try
            {
                if (File.Exists(path)) File.Delete(path);
                done = true;
            }
            catch { }
            if (done) yield break;
            yield return new WaitForSecondsRealtime(1f);
        }
        Debug.LogWarning($"[RecordingSession] Could not delete '{path}' — leaving it in place.");
    }

    // Evereal writes "audio_<timestamp>_<rand>.wav" next to the video. Pick
    // the newest one written in the last few minutes so we don't accidentally
    // fold in a file from an earlier session.
    static string FindRecentOrphanWav(string folder)
    {
        if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder))
            return null;

        string newest = null;
        DateTime newestTime = DateTime.MinValue;
        DateTime cutoff = DateTime.Now.AddMinutes(-5);

        foreach (string wav in Directory.EnumerateFiles(folder, "audio_*.wav"))
        {
            DateTime t = File.GetLastWriteTime(wav);
            if (t < cutoff) continue;
            if (t > newestTime)
            {
                newestTime = t;
                newest = wav;
            }
        }
        return newest;
    }

    static string GetBundledFfmpegPath()
    {
#if UNITY_EDITOR_LINUX || (UNITY_STANDALONE_LINUX && !UNITY_EDITOR)
        // LINUX: the system ffmpeg Evereal's recorder resolved (pref → bundled →
        // PATH), as a FULL path — every caller File.Exists()es it, which the bare
        // "ffmpeg" below would always fail, silently disabling the mux fallback.
        return FFmpegConfig.path;
#elif UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        return Path.Combine(Application.streamingAssetsPath, "FFmpeg", "x86_64", "ffmpeg.exe");
#elif UNITY_STANDALONE_OSX || UNITY_EDITOR_OSX
        return Path.Combine(Application.streamingAssetsPath, "FFmpeg", "ffmpeg");
#else
        return "ffmpeg";
#endif
    }

    // -----------------------------------------------------------------------
    // Sprite helpers — generate once, reuse
    // -----------------------------------------------------------------------

    static Sprite GetSolidSprite()
    {
        if (cachedSolidSprite != null) return cachedSolidSprite;
        Texture2D tex = Texture2D.whiteTexture;
        cachedSolidSprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f));
        return cachedSolidSprite;
    }

    // Thick progress ring (track + fill), sized for the full-screen overlay.
    static Sprite GetProgressRingSprite()
    {
        if (cachedProgressRingSprite == null) cachedProgressRingSprite = MakeRingSprite(512, 0.90f);
        return cachedProgressRingSprite;
    }

    // Hairline ring for the activity arc circling the progress ring.
    static Sprite GetThinRingSprite()
    {
        if (cachedThinRingSprite == null) cachedThinRingSprite = MakeRingSprite(512, 0.985f);
        return cachedThinRingSprite;
    }

    // Anti-aliased white ring; innerRatio = inner radius / outer radius.
    static Sprite MakeRingSprite(int size, float innerRatio)
    {
        float r      = size * 0.5f;
        float rOuter = r - 1f;
        float rInner = rOuter * innerRatio;
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float dx = x - r + 0.5f;
            float dy = y - r + 0.5f;
            float d  = Mathf.Sqrt(dx * dx + dy * dy);
            float a  = Mathf.Clamp01(rOuter - d + 0.5f) * Mathf.Clamp01(d - rInner + 0.5f);
            pixels[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255f));
        }
        return SpriteFromPixels(size, pixels);
    }

    // Soft radial falloff, white at the centre to clear at the edge.
    static Sprite GetGlowSprite()
    {
        if (cachedGlowSprite != null) return cachedGlowSprite;
        const int size = 256;
        float r = size * 0.5f;
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float dx = x - r + 0.5f;
            float dy = y - r + 0.5f;
            float falloff = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy) / r);
            pixels[y * size + x] = new Color32(255, 255, 255, (byte)(falloff * falloff * 255f));
        }
        cachedGlowSprite = SpriteFromPixels(size, pixels);
        return cachedGlowSprite;
    }

    static Sprite SpriteFromPixels(int size, Color32[] pixels)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Bilinear;
        tex.wrapMode   = TextureWrapMode.Clamp;
        tex.hideFlags  = HideFlags.DontUnloadUnusedAsset;
        tex.SetPixels32(pixels);
        tex.Apply(false, true);
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
    }

    static Sprite GetDiskSprite()
    {
        if (cachedDiskSprite != null) return cachedDiskSprite;
        const int size = 64;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Bilinear;
        float r = size * 0.5f;
        float rOuter = r - 1f;
        Color opaque = Color.white;
        Color clear  = new Color(1, 1, 1, 0);
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float dx = x - r + 0.5f;
            float dy = y - r + 0.5f;
            float d  = Mathf.Sqrt(dx * dx + dy * dy);
            tex.SetPixel(x, y, d <= rOuter ? opaque : clear);
        }
        tex.Apply();
        cachedDiskSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
        return cachedDiskSprite;
    }
}
