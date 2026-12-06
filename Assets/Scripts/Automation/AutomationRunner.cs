using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Text;
using MugsTech;
using MugsTech.Tts;
using UnityEngine;
using Diag = System.Diagnostics;

/// <summary>
/// One-shot command-line automation for the whole pipeline: script file in,
/// finished mp4 out, no clicks. Activated ONLY when the player is launched
/// with <c>--auto-script &lt;path&gt;</c>; a normal (double-clicked) run never
/// notices this class exists.
///
///   AutoAvatarGen.exe --auto-script C:\jobs\ep12.txt
///                     [--auto-result C:\jobs\ep12.result.json]
///                     [--auto-timeout-sec 5400]
///                     [--auto-reuse-generation &lt;generation folder&gt;]
///                     [--auto-style classic|handdrawn]
///
/// --auto-style picks the Video style of THIS run's take (main menu ▸ Video
/// style otherwise). It is held in memory only — the saved choice is not
/// changed. Any other word fails the run at stage "setup", before TTS.
///
/// With --auto-reuse-generation the TTS phase is replaced by the TTS panel's
/// "Update Tags Only" (<see cref="TagOnlyUpdate.Apply"/>): the script's tags
/// are re-timed against that generation's EXISTING voice, its _timed.txt
/// files are rewritten (previous ones backed up to tag_edits/), and the take
/// is recorded from it. No ElevenLabs call, no API key needed. The same rules
/// as the button apply — the spoken words, [stage directions], section
/// headings and {Transition:} tags must match the voice, or the run fails at
/// stage "tags" before anything is recorded.
///
/// Flow (mirrors what the menus do, via the same code paths):
///   1. TTS      — TtsGenerationJob renders the script into a fresh
///                 timestamped generation folder under the configured library
///                 root (same folder naming as TtsPanelController).
///   2. Select   — the new generation becomes the active one via the
///                 SelectedGeneration PlayerPref, exactly like the TTS panel.
///   3. Record   — RecordingSession.Begin() runs the take; we wait for its
///                 static LastResult to reach Saved/Failed (the session owns
///                 all mux/recovery logic — nothing is duplicated here).
///   4. Report   — a result JSON (path from --auto-result, default
///                 "&lt;script&gt;.result.json") is written atomically, then the
///                 app quits with exit code 0 (success) or 1 (failure).
///
/// While running, a small progress file ("&lt;result&gt;.progress") is rewritten
/// on every phase change so an external wrapper can show liveness without
/// parsing the player log.
///
/// Settings not covered by the script file (voice, visual style, avatar
/// emotions, output folders, API key) come from the app's saved state
/// (PlayerPrefs), i.e. a run behaves as if the user had pasted the script and
/// pressed Generate + Start themselves.
/// </summary>
public class AutomationRunner : MonoBehaviour
{
    const string ScriptArg  = "--auto-script";
    const string ResultArg  = "--auto-result";
    const string TimeoutArg = "--auto-timeout-sec";
    // Tag-only re-render: reuse this generation's voice (see class summary).
    // run_pipeline.py looks for this exact string in Assembly-CSharp.dll to
    // tell whether the build supports it — keep the spelling.
    const string ReuseArg   = "--auto-reuse-generation";
    // The Video style of this run only (MugsTech.Style.VideoStyle.RunOverride).
    const string StyleArg   = "--auto-style";

    const float DefaultTimeoutSec = 5400f; // 90 min — TTS + realtime take + mux headroom

    // Kept in sync with ScriptFileReader / MainMenuController. When this pref
    // is 1 the recording scene reads bundled StreamingAssets TTS output and
    // would silently ignore the generation we just rendered — automation must
    // always run against the external library.
    const string UseBundledTtsOutputPrefKey = "AutoAvatarGen.UseBundledTtsOutput";

    // Test hook — unset in production. Points at a previous generation's
    // chunks/ folder: the run then replays those cached takes through the
    // normal slicing instead of calling ElevenLabs (same audio, same length,
    // zero credits), so recording/finalize changes can be exercised on a
    // real-length take. The script must be the exact text that generation
    // was rendered from, or the cache is rejected and the run fails.
    const string TtsReplayCacheEnv = "AUTOAVATARGEN_TTS_REPLAY_CACHE";

    string scriptPath;
    string resultPath;
    string progressPath;
    string reuseGeneration;      // null = normal run (fresh TTS)
    string tagUpdateMessage;     // TagOnlyUpdate's outcome line, for the report
    string badStyleArg;          // an --auto-style that isn't a style: the run fails at setup
    float  timeoutSec = DefaultTimeoutSec;

    DateTime startedUtc;
    float    startedRealtime;
    float    lastProgressWrite = -999f;
    string   lastProgressPhase;

    // Carried from the TTS phase into the final report.
    string generationFolder = "";
    TtsGenerationJob.Result ttsResult;

    // -----------------------------------------------------------------------
    // Bootstrap
    // -----------------------------------------------------------------------

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Bootstrap()
    {
        string[] args = Environment.GetCommandLineArgs();
        string script = GetArgValue(args, ScriptArg);
        if (string.IsNullOrWhiteSpace(script)) return;   // interactive run — stay dormant

        GameObject host = new GameObject("[AutomationRunner]");
        DontDestroyOnLoad(host);
        host.AddComponent<AutomationRunner>().Configure(args, script);
    }

    static bool HasArg(string[] args, string name)
    {
        foreach (string a in args)
            if (string.Equals(a, name, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    static string GetArgValue(string[] args, string name)
    {
        for (int i = 0; i < args.Length - 1; i++)
            if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase))
                return args[i + 1];
        return null;
    }

    void Configure(string[] args, string script)
    {
        scriptPath = Path.GetFullPath(script);

        string result = GetArgValue(args, ResultArg);
        resultPath = string.IsNullOrWhiteSpace(result)
            ? scriptPath + ".result.json"
            : Path.GetFullPath(result);
        progressPath = resultPath + ".progress";

        string timeout = GetArgValue(args, TimeoutArg);
        if (!string.IsNullOrWhiteSpace(timeout) &&
            float.TryParse(timeout, NumberStyles.Float, CultureInfo.InvariantCulture, out float t) &&
            t > 0f)
        {
            timeoutSec = t;
        }

        string reuse = GetArgValue(args, ReuseArg);
        if (!string.IsNullOrWhiteSpace(reuse))
            reuseGeneration = Path.GetFullPath(reuse.TrimEnd('/', '\\'));

        // --auto-style: this run's Video style, in memory only (the main
        // menu's saved choice stays as it is).
        if (HasArg(args, StyleArg))
        {
            string style = GetArgValue(args, StyleArg);
            if (MugsTech.Style.VideoStyle.TryParse(style, out MugsTech.Style.VideoStyleId id))
                MugsTech.Style.VideoStyle.RunOverride = id;
            else
                badStyleArg = style ?? "";
        }

        startedUtc      = DateTime.UtcNow;
        startedRealtime = Time.realtimeSinceStartup;

        // The window may sit unfocused behind other work for the whole run —
        // the take must keep playing and capturing regardless.
        Application.runInBackground = true;

        // A stale result/progress pair from an earlier run must never be
        // mistaken for this run's outcome by the wrapper.
        TryDelete(resultPath);
        TryDelete(progressPath);

        Debug.Log($"[Automation] Run started. script='{scriptPath}' result='{resultPath}' " +
                  $"timeout={timeoutSec}s" +
                  (reuseGeneration != null ? $" reuse-generation='{reuseGeneration}'" : "") +
                  (MugsTech.Style.VideoStyle.RunOverride.HasValue
                      ? $" style={MugsTech.Style.VideoStyle.Of(MugsTech.Style.VideoStyle.RunOverride.Value).Name}" : ""));
        StartCoroutine(RunPipeline());
    }

    // -----------------------------------------------------------------------
    // Pipeline
    // -----------------------------------------------------------------------

    IEnumerator RunPipeline()
    {
        WriteProgress("boot", "Automation starting");
        yield return null;   // let scene-0 objects finish their Start() work

#if !UNITY_EDITOR
        // Two instances would fight over PlayerPrefs, the output folders and
        // the GPU encoder. Refuse to start rather than corrupt a take.
        if (AnotherInstanceRunning())
        {
            Finish(false, "setup", "Another instance of the app is already running. " +
                                   "Close it and retry.");
            yield break;
        }
#endif

        // ---- setup: --auto-style must name a style -------------------------
        if (badStyleArg != null)
        {
            Finish(false, "setup", $"Unknown {StyleArg} '{badStyleArg}'. Use classic or handdrawn.");
            yield break;
        }

        // ---- setup: script text -----------------------------------------
        string scriptText;
        try
        {
            scriptText = File.ReadAllText(scriptPath);
        }
        catch (Exception e)
        {
            Finish(false, "setup", $"Cannot read script file '{scriptPath}': {e.Message}");
            yield break;
        }
        if (string.IsNullOrWhiteSpace(scriptText))
        {
            Finish(false, "setup", $"Script file '{scriptPath}' is empty.");
            yield break;
        }

        // ---- setup: cached-take replay (test hook, see TtsReplayCacheEnv) --
        string replayCache = null;
        try { replayCache = Environment.GetEnvironmentVariable(TtsReplayCacheEnv); } catch { }
        bool replaying = !string.IsNullOrWhiteSpace(replayCache) && Directory.Exists(replayCache);
        if (replaying)
        {
            Debug.LogWarning($"[Automation] {TtsReplayCacheEnv} is set — replaying cached takes " +
                             $"from '{replayCache}'; ElevenLabs will NOT be called.");
        }

        // ---- setup: API key ---------------------------------------------
        string apiKey = TtsApiKeyPopup.LoadKey();
        if (string.IsNullOrWhiteSpace(apiKey))
            apiKey = Environment.GetEnvironmentVariable("ELEVENLABS_API_KEY");
        if (string.IsNullOrWhiteSpace(apiKey) && !replaying && reuseGeneration == null)
        {
            Finish(false, "setup",
                "No ElevenLabs API key. Open the app once and save it via the TTS panel's " +
                "Edit Key popup, or set the ELEVENLABS_API_KEY environment variable.");
            yield break;
        }

        // ---- setup: force the external output library --------------------
        if (PlayerPrefs.GetInt(UseBundledTtsOutputPrefKey, 0) == 1)
        {
            Debug.LogWarning("[Automation] 'Use bundled TTS output' was ON — turning it OFF " +
                             "so this run records the generation it just rendered.");
            PlayerPrefs.SetInt(UseBundledTtsOutputPrefKey, 0);
            PlayerPrefs.Save();
        }

        // ---- phase 1 (tag-only): reuse an existing generation's voice ------
        if (reuseGeneration != null)
        {
            WriteProgress("tags", "Re-timing tags against the existing voice (no ElevenLabs)");
            yield return null;

            if (!Directory.Exists(reuseGeneration))
            {
                Finish(false, "tags", $"Generation folder not found: '{reuseGeneration}'.");
                yield break;
            }

            TagOnlyUpdate.Outcome outcome;
            try
            {
                outcome = TagOnlyUpdate.Apply(reuseGeneration, scriptText);
            }
            catch (Exception e)
            {
                Finish(false, "tags", $"Update Tags Only crashed: {e.Message}");
                yield break;
            }
            foreach (string w in outcome.Warnings) Debug.LogWarning("[TagOnly] " + w);
            if (!outcome.Success)
            {
                Finish(false, "tags", outcome.Message);
                yield break;
            }

            tagUpdateMessage = outcome.Warnings.Count > 0
                ? outcome.Message + " Warning: " + string.Join(" ", outcome.Warnings)
                : outcome.Message;
            Debug.Log($"[Automation] Tags only: {tagUpdateMessage}");

            int sections = TtsScriptProcessor.SplitIntoSegments(scriptText).Count;
            generationFolder = reuseGeneration;
            ttsResult = new TtsGenerationJob.Result
            {
                Success           = true,
                SegmentsProcessed = sections,
                SegmentsTotal     = sections,
                ManifestPath      = Path.Combine(reuseGeneration, "manifest.json"),
            };
        }
        else
        {
        // ---- phase 1: TTS -------------------------------------------------
        // Same per-generation folder naming as TtsPanelController.StartJob so
        // the output library lists automated runs alongside manual ones.
        string outFolder = PlayerPrefs.GetString(
            MainMenuController.PythonOutputFolderPrefKey,
            MainMenuController.DefaultPythonOutputFolder);
        string rootAbs    = TtsGenerationJob.ResolveOutputFolder(outFolder);
        string baseFolder = Path.Combine(rootAbs, DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss"));
        generationFolder  = baseFolder;
        for (int n = 1; Directory.Exists(generationFolder); n++)
            generationFolder = $"{baseFolder}_{n}";

        WriteProgress("tts", "Rendering script through ElevenLabs");

        ttsResult = null;
        var cfg = new TtsGenerationJob.Config
        {
            ApiKey       = apiKey,
            OutputFolder = generationFolder,
            ScriptText   = scriptText,
            DryRun       = replaying,   // a dry run over a cache folder replays it
        };
        cfg.Chunked.DryRunCacheFolder = replaying ? replayCache : null;
        var job = new TtsGenerationJob(cfg,
            progress: p => WriteProgress("tts", $"Rendering — {Mathf.RoundToInt(p * 100f)}%"),
            status:   s => WriteProgress("tts", s),
            complete: r => ttsResult = r);
        CoroutineHost.Instance.StartCoroutine(job.Run());

        while (ttsResult == null)
        {
            if (TimedOut()) { FinishTimeout("tts"); yield break; }
            yield return null;
        }

        if (!ttsResult.Success)
        {
            Finish(false, "tts", ttsResult.ErrorMessage ?? "TTS generation failed.");
            yield break;
        }
        if (ttsResult.StalledSegments != null && ttsResult.StalledSegments.Count > 0)
        {
            // Audio exists but its word markers drifted — recording it would
            // burn a take on cards that miss their cues. Fail loudly instead
            // of silently re-spending ElevenLabs credits on an auto-retry.
            Finish(false, "tts",
                "TTS finished but these segments stalled (markers won't line up): " +
                string.Join(", ", ttsResult.StalledSegments) +
                ". Re-run the job; the voice model is non-deterministic so a retry usually clears it.");
            yield break;
        }
        }   // end of the fresh-TTS branch

        // ---- phase 2: make the fresh generation the active one ------------
        PlayerPrefs.SetString(TtsPanelController.SelectedGenerationPrefKey, generationFolder);
        PlayerPrefs.Save();
        Debug.Log($"[Automation] {(reuseGeneration != null ? "Tags updated" : "TTS done")} " +
                  $"({ttsResult.SegmentsProcessed}/{ttsResult.SegmentsTotal} " +
                  $"segments) -> '{generationFolder}'. Starting recording.");

        // ---- phase 3: record ---------------------------------------------
        WriteProgress("recording", "Recording take (realtime)");

        // LastResult is static and survives across runs in one process, so
        // remember what it pointed at before Begin() — only a NEW terminal
        // result belongs to this take.
        RecordingSession.RecordingResult stale = RecordingSession.LastResult;
        RecordingSession.Begin();

        while (true)
        {
            if (TimedOut()) { FinishTimeout("recording"); yield break; }

            RecordingSession.RecordingResult r = RecordingSession.LastResult;
            if (r != null && !ReferenceEquals(r, stale))
            {
                if (r.State == RecordingSession.RecordingResult.Status.Generating)
                    WriteProgress("finalizing", "Take done — muxing video");
                else
                    break;   // Saved or Failed — terminal
            }
            yield return null;
        }

        RecordingSession.RecordingResult rec = RecordingSession.LastResult;
        if (rec.State != RecordingSession.RecordingResult.Status.Saved)
        {
            Finish(false, "recording",
                string.IsNullOrEmpty(rec.ErrorMessage) ? "Recording failed." : rec.ErrorMessage);
            yield break;
        }
        if (string.IsNullOrEmpty(rec.SavePath) || !File.Exists(rec.SavePath))
        {
            Finish(false, "recording",
                $"Recording reported saved, but no file exists at '{rec.SavePath}'.");
            yield break;
        }

        Finish(true, "done", null, rec.SavePath);
    }

    bool TimedOut() => Time.realtimeSinceStartup - startedRealtime > timeoutSec;

    void FinishTimeout(string stage)
        => Finish(false, stage,
            $"Timed out after {timeoutSec:0}s during '{stage}'. " +
            "Raise --auto-timeout-sec for long scripts.");

    static bool AnotherInstanceRunning()
    {
        try
        {
            var current = Diag.Process.GetCurrentProcess();
            return Diag.Process.GetProcessesByName(current.ProcessName).Length > 1;
        }
        catch
        {
            return false;   // detection is best-effort — never block a run on it
        }
    }

    static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { }
    }

    // -----------------------------------------------------------------------
    // Reporting
    // -----------------------------------------------------------------------

    // Rewritten on phase changes and at most once per second within a phase,
    // so the TTS per-frame progress callbacks don't hammer the disk.
    void WriteProgress(string phase, string detail)
    {
        bool phaseChanged = phase != lastProgressPhase;
        if (!phaseChanged && Time.realtimeSinceStartup - lastProgressWrite < 1f) return;
        lastProgressPhase = phase;
        lastProgressWrite = Time.realtimeSinceStartup;

        var sb = new StringBuilder(256);
        sb.Append("{\n");
        sb.Append("  \"phase\": ").Append(JsonStr(phase)).Append(",\n");
        sb.Append("  \"detail\": ").Append(JsonStr(detail)).Append(",\n");
        sb.Append("  \"elapsedSec\": ").Append(F(Time.realtimeSinceStartup - startedRealtime)).Append(",\n");
        sb.Append("  \"updatedUtc\": ").Append(JsonStr(DateTime.UtcNow.ToString("o"))).Append('\n');
        sb.Append("}\n");
        try { File.WriteAllText(progressPath, sb.ToString(), new UTF8Encoding(false)); }
        catch { }   // progress is advisory — never fail the run over it
    }

    void Finish(bool ok, string stage, string error, string videoPath = null)
    {
        long videoSize = 0;
        if (ok && !string.IsNullOrEmpty(videoPath))
        {
            try { videoSize = new FileInfo(videoPath).Length; } catch { }
        }

        var sb = new StringBuilder(2048);
        sb.Append("{\n");
        sb.Append("  \"schema\": \"autoavatargen.automation/1\",\n");
        sb.Append("  \"success\": ").Append(ok ? "true" : "false").Append(",\n");
        sb.Append("  \"stage\": ").Append(JsonStr(stage)).Append(",\n");
        sb.Append("  \"error\": ").Append(JsonStr(error)).Append(",\n");
        sb.Append("  \"scriptPath\": ").Append(JsonStr(scriptPath)).Append(",\n");
        sb.Append("  \"generationFolder\": ").Append(JsonStr(generationFolder)).Append(",\n");
        sb.Append("  \"manifestPath\": ").Append(JsonStr(ttsResult != null ? ttsResult.ManifestPath : null)).Append(",\n");
        sb.Append("  \"segmentsProcessed\": ").Append(ttsResult != null ? ttsResult.SegmentsProcessed : 0).Append(",\n");
        sb.Append("  \"segmentsTotal\": ").Append(ttsResult != null ? ttsResult.SegmentsTotal : 0).Append(",\n");
        sb.Append("  \"reusedGeneration\": ").Append(reuseGeneration != null ? "true" : "false").Append(",\n");
        sb.Append("  \"tagUpdate\": ").Append(JsonStr(tagUpdateMessage)).Append(",\n");
        // The voice this take was RENDERED with: the generation's own render
        // manifest, so a reused v3 generation reports v3 whatever the voice
        // setting is now. No render manifest = eleven_v3, stability unknown.
        bool haveGeneration = !string.IsNullOrEmpty(generationFolder) && Directory.Exists(generationFolder);
        float? voiceStability = haveGeneration ? VoiceModel.StabilityOfGeneration(generationFolder) : null;
        sb.Append("  \"voiceModel\": ")
          .Append(haveGeneration ? JsonStr(VoiceModel.OfGeneration(generationFolder)) : "null").Append(",\n");
        sb.Append("  \"voiceStability\": ")
          .Append(voiceStability.HasValue ? F(voiceStability.Value) : "null").Append(",\n");
        sb.Append("  \"videoPath\": ").Append(JsonStr(videoPath)).Append(",\n");
        sb.Append("  \"videoSizeBytes\": ").Append(videoSize).Append(",\n");

        // Folder-mode background music (baked into the take by
        // BackgroundMusicPlayer): what played, where the credits sidecar is,
        // and — the loud flag — whether music failed while the take still
        // recorded. All null/empty when the Music folder pref is unset.
        sb.Append("  \"musicFolder\": ")
          .Append(JsonStr(MugsTech.Background.MusicTakeLog.FolderConfigured)).Append(",\n");
        sb.Append("  \"musicTracks\": [");
        var musicTracks = MugsTech.Background.MusicTakeLog.PlayedFileNames();
        for (int i = 0; i < musicTracks.Count; i++)
        {
            sb.Append(i == 0 ? "\n" : ",\n");
            sb.Append("    ").Append(JsonStr(musicTracks[i]));
        }
        sb.Append(musicTracks.Count > 0 ? "\n  ],\n" : "],\n");
        sb.Append("  \"musicCreditsPath\": ")
          .Append(JsonStr(MugsTech.Background.MusicTakeLog.CreditsPath)).Append(",\n");
        sb.Append("  \"musicVolume\": ")
          .Append(F(MugsTech.Background.MusicTakeLog.DuckVolume)).Append(",\n");
        sb.Append("  \"musicError\": ")
          .Append(JsonStr(MugsTech.Background.MusicTakeLog.Error)).Append(",\n");

        // The take's loudness normalisation (TakeLoudness): the mix as measured
        // before the gain, the gain applied, the target, and what it predicts.
        var loud = MugsTech.Background.TakeLoudness.Last;
        if (loud == null)
            sb.Append("  \"loudness\": null,\n");
        else
            sb.Append("  \"loudness\": {")
              .Append("\"enabled\": ").Append(loud.Enabled ? "true" : "false")
              .Append(", \"inputLufs\": ").Append(FN(loud.InputLufs))
              .Append(", \"gainDb\": ").Append(F(loud.GainDb))
              .Append(", \"targetLufs\": ").Append(F(loud.TargetLufs))
              .Append(", \"predictedLufs\": ").Append(FN(loud.PredictedLufs))
              .Append(", \"voiceLufs\": ").Append(FN(loud.VoiceLufs))
              .Append(", \"truePeakDbtp\": ").Append(FN(loud.InputTruePeakDbtp))
              .Append(", \"predictedTruePeakDbtp\": ").Append(FN(loud.PredictedTruePeakDbtp))
              .Append(", \"truePeakCapped\": ").Append(loud.Capped ? "true" : "false")
              .Append(", \"gainInFile\": ").Append(loud.GainInFile ? "true" : "false")
              .Append(", \"note\": ").Append(JsonStr(loud.Note))
              .Append("},\n");

        // The sound-effect layer (MugsTech.Sound.SoundLayer): the menu's level
        // (0 = off) and how many effects this take handed to its AudioSource.
        sb.Append("  \"sfxVolume\": ").Append(F(MugsTech.Sound.SoundLayer.Volume)).Append(",\n");
        // The idle camera drift (MugsTech.Motion.IdleDrift): how long the frame
        // breathed, in how many bare stretches, and how many zooms found it not
        // yet home (should be 0 — each is logged as a [Drift] warning).
        var drift = MugsTech.Motion.IdleDrift.Last;
        if (drift == null)
            sb.Append("  \"idleDrift\": null,\n");
        else
            sb.Append("  \"idleDrift\": {")
              .Append("\"enabled\": ").Append(drift.Enabled ? "true" : "false")
              .Append(", \"driftSeconds\": ").Append(F(drift.DriftSeconds))
              .Append(", \"stretches\": ").Append(drift.Stretches)
              .Append(", \"snaps\": ").Append(drift.Snaps)
              .Append(", \"background\": ").Append(JsonStr(drift.Background))
              .Append("},\n");
        // The evidence-first stage (MugsTech.Stage): Mugs's share of the take at
        // Left / Right / Center in view (the target is 0.40 or less), his share
        // peeking, and the detail behind them — seconds counted, times he went
        // off, time hidden behind a full-frame cover, empty-stage warnings (he
        // was off and nothing was on screen for over 3 s), zooms ignored while
        // he was away.
        var onStage = MugsTech.Stage.StageReport.Last;
        sb.Append("  \"mugsOnScreenShare\": ").Append(onStage != null ? F(onStage.OnScreenShare) : "null").Append(",\n");
        sb.Append("  \"mugsPeekShare\": ").Append(onStage != null ? F(onStage.PeekShare) : "null").Append(",\n");
        if (onStage == null)
            sb.Append("  \"stage\": null,\n");
        else
            sb.Append("  \"stage\": {")
              .Append("\"seconds\": ").Append(F(onStage.Seconds))
              .Append(", \"offShare\": ").Append(F(onStage.OffShare))
              .Append(", \"coveredShare\": ").Append(F(onStage.CoveredShare))
              .Append(", \"offCount\": ").Append(onStage.OffCount)
              .Append(", \"peekCount\": ").Append(onStage.PeekCount)
              .Append(", \"leanCount\": ").Append(onStage.LeanCount)   // {Position:LeanLeft/LeanRight}; their time is in mugsPeekShare
              .Append(", \"openedWithoutMugs\": ").Append(onStage.OpenedWithoutMugs ? "true" : "false")
              .Append(", \"emptyStageWarnings\": ").Append(onStage.EmptyStageWarnings)
              .Append(", \"longestEmptySeconds\": ").Append(F(onStage.LongestEmptySeconds))
              .Append(", \"ignoredZooms\": ").Append(onStage.IgnoredZooms)
              // {Position:…,Over}: how often he came up in front of what had
              // the frame, and for how many seconds he stood there.
              .Append(", \"handovers\": ").Append(onStage.HandoverCount)
              .Append(", \"overSeconds\": ").Append(F(onStage.HandoverSeconds))
              // Arrive on the word: arrivals from off stage whose move started
              // before the tag, and those that could not take their whole lead.
              .Append(", \"ledArrivals\": ").Append(onStage.LedArrivals)
              .Append(", \"shortenedLeads\": ").Append(onStage.ShortenedLeads)
              // Close stances ({Position:CloseLeft/CloseRight}): how often he cut
              // to one and for how long he stood there in view (those seconds
              // are in mugsOnScreenShare as well).
              .Append(", \"closeCount\": ").Append(onStage.CloseCount)
              .Append(", \"closeSeconds\": ").Append(F(onStage.CloseSeconds))
              // Corner busts ({Position:CornerLeft/CornerRight}); their time is in
              // mugsPeekShare. cornerTextWarnings: those that came up over text.
              .Append(", \"cornerCount\": ").Append(onStage.CornerCount)
              .Append(", \"cornerTextWarnings\": ").Append(onStage.CornerTextWarnings)
              .Append("},\n");
        // The Video style the take was made in (main menu ▸ Video style, or
        // this run's --auto-style): "classic" or "handdrawn".
        sb.Append("  \"videoStyle\": ").Append(JsonStr(MugsTech.Style.VideoStyle.ReportName)).Append(",\n");
        // The side move (main menu: "glide", the default, or "dash") and what
        // waited for Mugs to land because of it: how many cards, images and
        // clips were held, for how long in all, and the longest.
        sb.Append("  \"sideMove\": ").Append(onStage != null ? JsonStr(onStage.SideMove) : "null").Append(",\n");
        if (onStage == null)
            sb.Append("  \"presenterHolds\": null,\n");
        else
            sb.Append("  \"presenterHolds\": {")
              .Append("\"count\": ").Append(onStage.HoldCount)
              .Append(", \"totalSeconds\": ").Append(F(onStage.HoldSeconds))
              .Append(", \"longestSeconds\": ").Append(F(onStage.LongestHoldSeconds))
              .Append("},\n");
        // The standing chapter label (main menu: Show chapter titles = Title + label):
        // whether this take had it, and for how long it was on the frame.
        sb.Append("  \"chapterLabel\": {")
          .Append("\"enabled\": ").Append(ChapterTitles.LabelReport.Enabled ? "true" : "false")
          .Append(", \"shownSeconds\": ").Append(F(ChapterTitles.LabelReport.ShownSeconds))
          .Append("},\n");
        // The end screen ({EndScreen:N}): when it started (voice time), for how
        // long the take was held open for it, and where its empty slots are —
        // as shares of the frame, x from the left and y from the top, each the
        // YouTube element it is for — so the upload notes can say where to put them.
        if (!MugsTech.Stage.EndScreenReport.Shown)
            sb.Append("  \"endScreen\": null,\n");
        else
        {
            sb.Append("  \"endScreen\": {")
              .Append("\"start\": ").Append(F(MugsTech.Stage.EndScreenReport.Start))
              .Append(", \"seconds\": ").Append(F(MugsTech.Stage.EndScreenReport.Seconds))
              .Append(", \"slots\": [");
            for (int i = 0; i < MugsTech.Stage.EndScreenReport.Slots.Count; i++)
            {
                var slot = MugsTech.Stage.EndScreenReport.Slots[i];
                if (i > 0) sb.Append(", ");
                sb.Append("{\"kind\": ").Append(JsonStr(slot.Kind))
                  .Append(", \"x\": ").Append(slot.Element.x.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture))
                  .Append(", \"y\": ").Append(slot.Element.y.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture))
                  .Append(", \"w\": ").Append(slot.Element.width.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture))
                  .Append(", \"h\": ").Append(slot.Element.height.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture))
                  .Append("}");
            }
            sb.Append("]},\n");
        }
        // The thumbnail echo ({Echo:…}; MugsTech.Echo.EchoOverlay): what it said,
        // whether it showed from the first frame, its size, what ended it, and
        // any warning (a second Echo, over five words, an accent not in it).
        var echo = MugsTech.Echo.EchoOverlay.Last;
        if (echo == null || echo.Headline == null && echo.Warnings.Count == 0)
            sb.Append("  \"echo\": null,\n");
        else
        {
            sb.Append("  \"echo\": {")
              .Append("\"enabled\": ").Append(echo.Enabled ? "true" : "false")
              .Append(", \"headline\": ").Append(JsonStr(echo.Headline))
              .Append(", \"accent\": ").Append(JsonStr(echo.Accent))
              .Append(", \"accentShown\": ").Append(echo.AccentShown ? "true" : "false")
              .Append(", \"duration\": ").Append(F(echo.Duration))
              .Append(", \"shown\": ").Append(echo.Shown ? "true" : "false")
              .Append(", \"fromFirstFrame\": ").Append(echo.AtFirstFrame ? "true" : "false")
              .Append(", \"capPx\": ").Append(F(echo.CapPx))
              .Append(", \"endedBy\": ").Append(JsonStr(echo.EndedBy))
              .Append(", \"warnings\": [");
            for (int i = 0; i < echo.Warnings.Count; i++)
                sb.Append(i > 0 ? ", " : "").Append(JsonStr(echo.Warnings[i]));
            sb.Append("]},\n");
        }
        // Captions in the gaps (MugsTech.Captions.CaptionOverlay): phrases built,
        // phrases that were on screen, how many highlighted the spoken word and
        // how many were timed from the bracketing T= stamps instead; phrases
        // skipped because the frame came free after they had started
        // (skippedLate) or something was due before their last word
        // (skippedAhead); phrases something unannounced cut short
        // (interrupted, should be 0); the shortest time one was up.
        var cap = MugsTech.Captions.CaptionOverlay.Last;
        if (cap == null)
            sb.Append("  \"captions\": null,\n");
        else
            sb.Append("  \"captions\": {")
              .Append("\"enabled\": ").Append(cap.Enabled ? "true" : "false")
              .Append(", \"highlight\": ").Append(cap.Highlight ? "true" : "false")
              .Append(", \"shown\": ").Append(cap.Shown)
              .Append(", \"phrases\": ").Append(cap.Phrases)
              .Append(", \"highlightedPhrases\": ").Append(cap.HighlightedPhrases)
              .Append(", \"fallbackPhrases\": ").Append(cap.FallbackPhrases)
              .Append(", \"skippedLate\": ").Append(cap.SkippedLate)
              .Append(", \"skippedAhead\": ").Append(cap.SkippedAhead)
              .Append(", \"interrupted\": ").Append(cap.Interrupted)
              .Append(", \"shortestShownSeconds\": ").Append(FN(cap.ShortestShownSeconds))
              .Append(", \"note\": ").Append(JsonStr(cap.Note))
              .Append("},\n");
        sb.Append("  \"sfxPlayed\": ").Append(MugsTech.Sound.SoundLayer.Enabled ? MugsTech.Sound.SoundLayer.Played : 0).Append(",\n");
        // Samples the −1 dBFS soft ceiling bent where an effect met a loud syllable (0 = it never acted).
        sb.Append("  \"sfxCeilingSamples\": ").Append(MugsTech.Sound.SoundLayer.Enabled ? MugsTech.Background.ListenerGain.SoftenedSamples : 0).Append(",\n");

        // {Timestamp:"..."} chapter markers captured during the take — handed
        // through so the caller can build YouTube chapters without hunting for
        // the persistentDataPath JSON.
        sb.Append("  \"timestampsPath\": ").Append(JsonStr(TimestampMarkerLog.DiskPath)).Append(",\n");
        sb.Append("  \"timestamps\": [");
        var markers = TimestampMarkerLog.Markers;
        for (int i = 0; i < markers.Count; i++)
        {
            sb.Append(i == 0 ? "\n" : ",\n");
            sb.Append("    { \"label\": ").Append(JsonStr(markers[i].Label))
              .Append(", \"seconds\": ").Append(F(markers[i].Seconds)).Append(" }");
        }
        sb.Append(markers.Count > 0 ? "\n  ],\n" : "],\n");

        // {Pause:N} beats laid into the take (SegmentSequencer / PauseInserter):
        // one record per tag — the gap v3 had left there and the silence added.
        // "at" is section-local, "videoAt" on the finished take. A non-null
        // "warning" means the spot wants an ear; "severe" means nothing could be
        // done there safely (e.g. no silence near the tag), so nothing was.
        sb.Append("  \"pauses\": [");
        var pauses = SegmentSequencer.LastPauseReport;
        for (int i = 0; i < pauses.Count; i++)
        {
            var p = pauses[i];
            sb.Append(i == 0 ? "\n" : ",\n");
            sb.Append("    { \"section\": ").Append(JsonStr(p.Section))
              .Append(", \"tag\": ").Append(JsonStr(p.Tag))
              .Append(", \"at\": ").Append(F(p.At))
              .Append(", \"videoAt\": ").Append(F(p.VideoAt))
              .Append(", \"natural\": ").Append(F(p.Natural))
              .Append(", \"inserted\": ").Append(F(p.Inserted))
              .Append(", \"boundary\": ").Append(p.Boundary ? "true" : "false")
              .Append(", \"severe\": ").Append(p.Severe ? "true" : "false")
              .Append(", \"warning\": ").Append(JsonStr(p.Note))
              .Append(" }");
        }
        sb.Append(pauses.Count > 0 ? "\n  ],\n" : "],\n");

        // {Mark:"phrase"} tags that marked a PICTURE (a screenshot that came
        // with a marks file — MugsTech.Stage.MarkSidecar; marks on a text card
        // are not listed): voice seconds when the tag fired, the phrase as
        // written, the picture, and how long the highlight waited for its
        // lines to be in view (0 when it landed on its word). "shown": false —
        // the picture went before they were.
        sb.Append("  \"marks\": [");
        var pictureMarks = MugsTech.Stage.PictureMarkLog.Entries;
        for (int i = 0; i < pictureMarks.Count; i++)
        {
            var m = pictureMarks[i];
            sb.Append(i == 0 ? "\n" : ",\n");
            sb.Append("    { \"time\": ").Append(F(m.Time))
              .Append(", \"phrase\": ").Append(JsonStr(m.Phrase))
              .Append(", \"picture\": ").Append(JsonStr(m.Picture))
              .Append(", \"waitedSeconds\": ").Append(F(m.WaitedSeconds))
              .Append(", \"shown\": ").Append(m.Shown ? "true" : "false")
              .Append(" }");
        }
        sb.Append(pictureMarks.Count > 0 ? "\n  ],\n" : "],\n");

        // {Mood:X} changes as they happened (BackgroundStyleManager): seconds on
        // the voice clock, the script's mood name, and whether it was snapped in
        // (the opening mood, at frame 0) rather than crossfaded.
        sb.Append("  \"moods\": [");
        var moods = MugsTech.Background.BackgroundStyleManager.MoodEvents;
        for (int i = 0; i < moods.Count; i++)
        {
            sb.Append(i == 0 ? "\n" : ",\n");
            sb.Append("    { \"seconds\": ").Append(F(moods[i].Seconds))
              .Append(", \"mood\": ").Append(JsonStr(MugsTech.Background.MoodLook.ScriptName(moods[i].Mood)))
              .Append(", \"instant\": ").Append(moods[i].Instant ? "true" : "false")
              .Append(" }");
        }
        sb.Append(moods.Count > 0 ? "\n  ],\n" : "],\n");

        sb.Append("  \"playerLogPath\": ").Append(JsonStr(Application.consoleLogPath)).Append(",\n");
        sb.Append("  \"startedUtc\": ").Append(JsonStr(startedUtc.ToString("o"))).Append(",\n");
        sb.Append("  \"finishedUtc\": ").Append(JsonStr(DateTime.UtcNow.ToString("o"))).Append(",\n");
        sb.Append("  \"elapsedSec\": ").Append(F(Time.realtimeSinceStartup - startedRealtime)).Append('\n');
        sb.Append("}\n");

        // Atomic-enough hand-off: the wrapper only ever sees a complete file.
        try
        {
            string tmp = resultPath + ".tmp";
            File.WriteAllText(tmp, sb.ToString(), new UTF8Encoding(false));
            if (File.Exists(resultPath)) File.Delete(resultPath);
            File.Move(tmp, resultPath);
        }
        catch (Exception e)
        {
            Debug.LogError($"[Automation] Could not write result file '{resultPath}': {e}");
        }

        WriteProgress(ok ? "done" : "failed", ok ? videoPath : error);
        if (ok) Debug.Log($"[Automation] SUCCESS — video at '{videoPath}'.");
        else    Debug.LogError($"[Automation] FAILED at '{stage}': {error}");

        PlayerPrefs.Save();

#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit(ok ? 0 : 1);
#endif
    }

    // ---- tiny JSON emit helpers (same conventions as TtsGenerationJob) ----

    static string JsonStr(string s)
    {
        if (s == null) return "null";
        var sb = new StringBuilder(s.Length + 8).Append('"');
        foreach (char c in s)
        {
            switch (c)
            {
                case '"':  sb.Append("\\\""); break;
                case '\\': sb.Append("\\\\"); break;
                case '\b': sb.Append("\\b");  break;
                case '\f': sb.Append("\\f");  break;
                case '\n': sb.Append("\\n");  break;
                case '\r': sb.Append("\\r");  break;
                case '\t': sb.Append("\\t");  break;
                default:
                    if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4"));
                    else          sb.Append(c);
                    break;
            }
        }
        return sb.Append('"').ToString();
    }

    static string F(float v) => v.ToString("0.###", CultureInfo.InvariantCulture);
    static string FN(float v) => float.IsNaN(v) || float.IsInfinity(v) ? "null" : F(v);
}
