using System.Collections;
using DG.Tweening;
using UnityEngine;
using MugsTech.Stage;

/// <summary>
/// The end screen — <c>{EndScreen:15}</c>, the script's last tag (rules and
/// layout: <see cref="EndScreenMath"/>; drawing: <see cref="EndScreenOverlay"/>).
///
/// It starts on the frame the voice has run to its end, whatever its stamp
/// says: everything still up ends (as under a transition's cover, but in the
/// open — every one of those calls is a cut), Mugs is cut to his close stance
/// on the left with the emotion he has, and the layout is there. From then on
/// nothing moves but his idle sway: no zoom, no camera drift, no captions, no
/// chapter label.
///
/// The take is held open for the tag's seconds and then for the tail every
/// take has (<see cref="HasActiveTrailingVisual"/>, which the recorder already
/// waits on) — so a take grows by exactly the tag's seconds, and the layout
/// stays to its last frame. No script without the tag reaches any of this.
/// </summary>
public partial class MediaPresentationSystem
{
    StageTags.EndScreenMarker endScreenMarker;     // null: this script has no end screen
    EndScreenOverlay endScreenOverlay;
    bool endScreenUp;
    float endScreenStartedAt = float.NaN;          // Time.unscaledTime

    /// <summary>True from the frame the end screen is up to the end of the take.</summary>
    public bool IsEndScreenShowing => endScreenUp;

    /// <summary>The voice time the end screen starts at — the voice's end — or +∞ when the script has none.</summary>
    public float EndScreenTime =>
        endScreenMarker != null && voiceAudio != null && voiceAudio.clip != null ? voiceAudio.clip.length : float.PositiveInfinity;

    // True while the end screen keeps the take open: its seconds, then the take's tail.
    bool EndScreenHoldsTheTake =>
        endScreenUp && Time.unscaledTime - endScreenStartedAt < EndScreenMath.HoldSeconds(endScreenMarker.Seconds, EndTailSeconds);

    /// <summary>
    /// Reads the script's {EndScreen} before anything else does, and takes it
    /// (and whatever is written after it) out. Called at the very top of a
    /// take: the music bed is planned and the loudness measured right after,
    /// and both need its seconds.
    /// </summary>
    string ParseEndScreen(string script, AudioClip audio)
    {
        endScreenMarker = null;
        endScreenUp = false;
        endScreenStartedAt = float.NaN;
        if (endScreenOverlay != null) { Destroy(endScreenOverlay.gameObject); endScreenOverlay = null; }
        EndScreenPlan.Reset();
        EndScreenReport.Reset();

        StageTags.Parsed<StageTags.EndScreenMarker> parsed = StageTags.ParseEndScreen(script, audio != null ? audio.length : 0f);
        foreach (string w in parsed.Warnings) Debug.LogWarning("[EndScreen] " + w);
        if (parsed.Markers.Count == 0) return parsed.Script;

        endScreenMarker = parsed.Markers[0];
        EndScreenPlan.Set(endScreenMarker.Seconds);
        Debug.Log($"[EndScreen] {{EndScreen:{endScreenMarker.Written:0.##}}} — a closing layout for {endScreenMarker.Seconds:0.##} s once the voice has ended " +
                  $"({(audio != null ? audio.length : 0f):F2} s); the take is that much longer.");
        return parsed.Script;
    }

    // Builds the layout (hidden) and waits for the voice's end. Started with the take's other trackers.
    IEnumerator TrackEndScreen()
    {
        if (endScreenMarker == null) yield break;
        if (endScreenOverlay == null) endScreenOverlay = EndScreenOverlay.Create(this);

        // The recorder stops the first Play() and restarts it when the encoder
        // is warm: only a voice that has run to its END starts the end screen.
        bool seen = false;
        float last = 0f;
        while (!endScreenUp)
        {
            if (voiceAudio != null && voiceAudio.clip != null)
            {
                if (voiceAudio.isPlaying) { seen = true; last = voiceAudio.time; }
                else if (seen && last >= voiceAudio.clip.length - 0.5f) ShowEndScreen();
            }
            yield return null;
        }
    }

    void ShowEndScreen()
    {
        if (endScreenUp || endScreenMarker == null) return;
        float start = voiceAudio != null && voiceAudio.clip != null ? voiceAudio.clip.length : 0f;
        Debug.Log($"[EndScreen] t={start:F2}s the voice has ended — the end screen is up for {endScreenMarker.Seconds:0.##} s, " +
                  $"then the take's {EndTailSeconds:0.#} s tail.");

        // Whatever is still up ends, on this frame.
        EndZoomRun("{EndScreen}", hiddenBehindCover: true);
        if (IsCloseUpHeld) ApplyZoom(ZoomType.ExtremeOut, cut: true);
        FinishHandover("the end screen takes the frame", atOnce: true);
        CloseStageOverlays("the end screen");
        FinishCoveredExit("the end screen takes the frame");
        if (blackPanelController != null && blackPanelController.IsShowing) blackPanelController.HideImmediate();
        if (contentZoneController != null) contentZoneController.ClearForEndScreen();
        EndMediaForEndScreen();

        // Mugs at his close stance, with the emotion he has (a close stance is always a cut).
        MoveToPosition(EndScreenMath.Stance, cutOverride: true);

        endScreenUp = true;
        endScreenStartedAt = Time.unscaledTime;
        if (endScreenOverlay != null) endScreenOverlay.Show();
        EndScreenReport.Begin(start, endScreenMarker.Seconds);
    }

    // A picture or clip still up when the voice ends goes on this frame (no exit of its own).
    void EndMediaForEndScreen()
    {
        if (!isShowingMedia && currentMediaCoroutine == null) return;
        if (currentMediaCoroutine != null) { StopCoroutine(currentMediaCoroutine); currentMediaCoroutine = null; }
        if (mediaEntrySequence != null && mediaEntrySequence.IsActive()) mediaEntrySequence.Kill();
        mediaEntrySequence = null;
        if (mediaDisplay != null) CardIdleFloat.StopOn(mediaDisplay.rectTransform);
        if (videoPlayer != null && videoPlayer.isPlaying) videoPlayer.Stop();
        ResetMediaSlot();
        isShowingMedia = false;
    }
}
