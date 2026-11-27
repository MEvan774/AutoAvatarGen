using UnityEngine;

namespace MugsTech.Style
{
    /// <summary>The look a whole video is made in (main menu ▸ Video style). No tag names it.</summary>
    public enum VideoStyleId
    {
        Classic   = 0,   // the look every video up to now was made in — the default
        HandDrawn = 1,   // one person drew it in Paint: a white page, flat shapes, hard cuts
    }

    /// <summary>
    /// One style's answers to what the recording scene asks. The systems ask
    /// the take's profile (<see cref="VideoStyle.Active"/>) a question — "does
    /// anything ease?", "how long is this fade?" — instead of testing which
    /// style is on, so a style is described in one place: here.
    ///
    /// The rule that keeps old videos the same: <b>Classic answers every
    /// question with what the code did before the question existed</b> — a
    /// number comes back unchanged, a switch keeps the value it was given
    /// (<c>Style_ClassicIsPassThrough</c> in the self-tests holds that).
    ///
    /// Pure: no engine calls, so the self-tests read it offline.
    /// </summary>
    public sealed class VideoStyleProfile
    {
        public VideoStyleId Id { get; }

        /// <summary>The word in the result JSON and after <c>--auto-style</c>: "classic" / "handdrawn".</summary>
        public string Name { get; }

        /// <summary>The main menu's word: "Classic" / "Hand-drawn".</summary>
        public string Label { get; }

        // ---- Motion ---------------------------------------------------------------------

        /// <summary>
        /// True when things move, fade and ease. False: everything appears,
        /// changes place and leaves on a cut, on the frame its tag fires.
        /// </summary>
        public bool Animates { get; }

        /// <summary>How long a move, a fade or an ease takes in this style: its own length, or nothing.</summary>
        public float Motion(float seconds) => Animates ? seconds : 0f;

        /// <summary>
        /// Whether a {Position:…} is a cut. <paramref name="cut"/> is what the
        /// tag and the scene say (",Cut", or the scene's hard cuts); a style
        /// that doesn't animate cuts whatever they say — ",Smooth" included.
        /// </summary>
        public bool PositionCuts(bool cut) => cut || !Animates;

        public VideoStyleProfile(VideoStyleId id, string name, string label, bool animates)
        {
            Id = id;
            Name = name;
            Label = label;
            Animates = animates;
        }

        public override string ToString() => Label;
    }

    /// <summary>
    /// The Video style setting: the main-menu choice (PlayerPref
    /// <see cref="PrefKey"/>, 0 or absent = Classic, 1 = Hand-drawn), the
    /// <c>--auto-style</c> override of one automated run, and the profile the
    /// take in progress was started with.
    ///
    /// It is read ONCE per take — <see cref="BeginTake"/>, called by
    /// RecordingSession.Begin before the recording scene loads, because the
    /// presenter's shadow, the card animator and the backdrop are all built
    /// while that scene loads. Nothing re-reads the pref during a take.
    /// </summary>
    public static class VideoStyle
    {
        public const string PrefKey = "AutoAvatarGen.VideoStyle";

        public static readonly VideoStyleProfile Classic =
            new VideoStyleProfile(VideoStyleId.Classic, "classic", "Classic", animates: true);

        public static readonly VideoStyleProfile HandDrawn =
            new VideoStyleProfile(VideoStyleId.HandDrawn, "handdrawn", "Hand-drawn", animates: false);

        public static VideoStyleProfile Of(VideoStyleId id) => id == VideoStyleId.HandDrawn ? HandDrawn : Classic;

        /// <summary>The pref's number as a style: 1 = Hand-drawn; 0, absent or anything else = Classic.</summary>
        public static VideoStyleId FromPref(int value) => value == 1 ? VideoStyleId.HandDrawn : VideoStyleId.Classic;

        /// <summary>
        /// Reads the word after <c>--auto-style</c>: "classic" or "handdrawn"
        /// (any case; "hand-drawn" and "hand_drawn" are taken too). False for
        /// anything else — the run then fails at setup instead of guessing.
        /// </summary>
        public static bool TryParse(string word, out VideoStyleId id)
        {
            id = VideoStyleId.Classic;
            if (string.IsNullOrWhiteSpace(word)) return false;
            switch (word.Trim().ToLowerInvariant().Replace("-", "").Replace("_", ""))
            {
                case "classic":   id = VideoStyleId.Classic;   return true;
                case "handdrawn": id = VideoStyleId.HandDrawn; return true;
                default:          return false;
            }
        }

        /// <summary>The style a take gets: this run's override when there is one, else the saved choice.</summary>
        public static VideoStyleId Pick(int prefValue, VideoStyleId? runOverride) => runOverride ?? FromPref(prefValue);

        // ---- The setting (engine side) ----------------------------------------------------

        /// <summary>The main menu's choice.</summary>
        public static VideoStyleId Saved
        {
            get => FromPref(PlayerPrefs.GetInt(PrefKey, 0));
            set { PlayerPrefs.SetInt(PrefKey, (int)value); PlayerPrefs.Save(); }
        }

        /// <summary>
        /// <c>--auto-style</c>: the style of THIS run's takes. Held in memory
        /// only — it never touches the pref, so the next ordinary run is back
        /// on the main menu's choice.
        /// </summary>
        public static VideoStyleId? RunOverride { get; set; }

        /// <summary>What a take started now would be made in.</summary>
        public static VideoStyleId Requested => Pick(PlayerPrefs.GetInt(PrefKey, 0), RunOverride);

        /// <summary>The profile of the take in progress (Classic until one has begun).</summary>
        public static VideoStyleProfile Active { get; private set; } = Classic;

        /// <summary>True once a take has begun in this process.</summary>
        public static bool TakeBegun { get; private set; }

        /// <summary>A new take: its style is decided here, once, for the whole take.</summary>
        public static VideoStyleProfile BeginTake()
        {
            Active = Of(Requested);
            TakeBegun = true;
            Debug.Log($"[Style] Video style: {Active.Label}" +
                      (RunOverride.HasValue ? " (--auto-style, this run only)" : " (main menu)"));
            return Active;
        }

        /// <summary>The result JSON's "videoStyle": the take's style, or — when the run never got to a take — the one it asked for.</summary>
        public static string ReportName => (TakeBegun ? Active : Of(Requested)).Name;

        // Play pressed again without a domain reload: nothing carries over.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetForPlay()
        {
            Active = Classic;
            TakeBegun = false;
            RunOverride = null;
        }

        // Play pressed with the recording scene already open: no
        // RecordingSession.Begin runs before that scene's objects wake, so the
        // saved choice is taken here.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void ResolveAtStart() => Active = Of(Requested);
    }
}
