using MugsTech.Style;
using UnityEditor;
using UnityEngine;

/// <summary>
/// The Video style setting (main menu ▸ Video style: Classic / Hand-drawn).
///
/// The Style_* checks hold the two rules the setting stands on: Classic
/// answers every question with what the code did before the question existed
/// (so every existing video renders the same), and the choice is read from one
/// pref plus one run-only override. All pure — they run offline.
/// </summary>
public static partial class TtsPipelineSelfTests
{
    [MenuItem("MugsTech/Stage/Run Video Style Self-Tests")]
    public static void RunStyle()
    {
        var log = new Log();
        RunStyleGroup(log);
        log.Report();
    }

    static void RunStyleGroup(Log log)
    {
        Style_SettingIsOnePrefAndOneOverride(log);
        Style_WordsParse(log);
        Style_ClassicIsPassThrough(log);
        Style_HandDrawnCuts(log);
    }

    // PlayerPref 0 or absent = Classic, 1 = Hand-drawn; --auto-style wins for
    // its run and is never written back.
    static void Style_SettingIsOnePrefAndOneOverride(Log log)
    {
        log.AreEqual("AutoAvatarGen.VideoStyle", VideoStyle.PrefKey, "the pref's key");
        log.AreEqual(VideoStyleId.Classic, VideoStyle.FromPref(0), "0 (or no pref) is Classic");
        log.AreEqual(VideoStyleId.HandDrawn, VideoStyle.FromPref(1), "1 is Hand-drawn");
        log.AreEqual(VideoStyleId.Classic, VideoStyle.FromPref(2), "a number that is no style is Classic");
        log.AreEqual(VideoStyleId.Classic, VideoStyle.FromPref(-1), "so is a negative one");
        log.AreEqual(0, (int)VideoStyleId.Classic, "Classic is saved as 0");
        log.AreEqual(1, (int)VideoStyleId.HandDrawn, "Hand-drawn is saved as 1");

        log.AreEqual(VideoStyleId.HandDrawn, VideoStyle.Pick(1, null), "no override: the saved choice");
        log.AreEqual(VideoStyleId.Classic, VideoStyle.Pick(0, null), "no override: the saved choice (Classic)");
        log.AreEqual(VideoStyleId.Classic, VideoStyle.Pick(1, VideoStyleId.Classic), "--auto-style classic beats a saved Hand-drawn");
        log.AreEqual(VideoStyleId.HandDrawn, VideoStyle.Pick(0, VideoStyleId.HandDrawn), "--auto-style handdrawn beats a saved Classic");

        log.AreEqual("classic", VideoStyle.Of(VideoStyleId.Classic).Name, "the result JSON's word for Classic");
        log.AreEqual("handdrawn", VideoStyle.Of(VideoStyleId.HandDrawn).Name, "the result JSON's word for Hand-drawn");
        log.AreEqual("Classic", VideoStyle.Classic.Label, "the menu's word for Classic");
        log.AreEqual("Hand-drawn", VideoStyle.HandDrawn.Label, "the menu's word for Hand-drawn");
        log.IsTrue(ReferenceEquals(VideoStyle.Classic, VideoStyle.Of(VideoStyle.FromPref(0))), "one Classic profile");
    }

    static void Style_WordsParse(Log log)
    {
        foreach (string word in new[] { "classic", "Classic", " CLASSIC " })
            log.IsTrue(VideoStyle.TryParse(word, out VideoStyleId id) && id == VideoStyleId.Classic, $"'{word}' is Classic");
        foreach (string word in new[] { "handdrawn", "HandDrawn", "hand-drawn", "hand_drawn", " Hand-Drawn " })
            log.IsTrue(VideoStyle.TryParse(word, out VideoStyleId id) && id == VideoStyleId.HandDrawn, $"'{word}' is Hand-drawn");
        foreach (string word in new[] { null, "", "  ", "paint", "1", "classic2", "hand drawn" })
            log.IsTrue(!VideoStyle.TryParse(word, out _), $"'{word ?? "null"}' is no style: the run fails at setup instead of guessing");
    }

    // Every question, asked of Classic, comes back as what was passed in.
    static void Style_ClassicIsPassThrough(Log log)
    {
        VideoStyleProfile c = VideoStyle.Classic;
        log.IsTrue(c.Animates, "Classic animates");
        foreach (float seconds in new[] { 0f, 0.05f, 0.15f, 0.3f, 0.55f, 0.7f, 1f, 3f })
            log.AreEqual(seconds, c.Motion(seconds), $"Classic keeps a {seconds} s move at {seconds} s");
        log.IsTrue(c.PositionCuts(true), "Classic: a ,Cut cuts");
        log.IsTrue(!c.PositionCuts(false), "Classic: a ,Smooth (or the scene's default) moves");
    }

    static void Style_HandDrawnCuts(Log log)
    {
        VideoStyleProfile h = VideoStyle.HandDrawn;
        log.IsTrue(!h.Animates, "Hand-drawn doesn't animate");
        foreach (float seconds in new[] { 0f, 0.15f, 0.3f, 0.55f, 0.7f, 1f, 3f })
            log.AreEqual(0f, h.Motion(seconds), $"Hand-drawn: a {seconds} s move takes no time");
        log.IsTrue(h.PositionCuts(true), "Hand-drawn: a ,Cut cuts");
        log.IsTrue(h.PositionCuts(false), "Hand-drawn: a ,Smooth cuts too");
    }
}
