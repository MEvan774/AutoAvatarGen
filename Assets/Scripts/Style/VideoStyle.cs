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
        /// True when the presenter travels: the side move (Glide / Dash) and
        /// the stage's moves (pop-up, slide-out, peek, lean). False: he is
        /// simply at his new place on the tag's frame.
        /// </summary>
        public bool PresenterTravels { get; }

        /// <summary>
        /// Whether a {Position:…} is a cut. <paramref name="cut"/> is what the
        /// tag and the scene say (",Cut", or the scene's hard cuts); a style
        /// whose presenter doesn't travel cuts whatever they say — ",Smooth"
        /// included. A cut is never led ("arrive on the word") and nothing
        /// waits for it to land: both follow from this one answer.
        /// </summary>
        public bool PositionCuts(bool cut) => cut || !PresenterTravels;

        /// <summary>True when the camera glides: {Zoom:In} / {Zoom:Out}, a run's release, a Pullback's drift. False: it cuts to each framing.</summary>
        public bool CameraEases { get; }

        /// <summary>True when the idle camera drift may run (its main-menu switch still decides).</summary>
        public bool IdleCameraDrift { get; }

        /// <summary>True when the presenter's idle sway may run (the scene's own switch still decides).</summary>
        public bool IdleSway { get; }

        /// <summary>True when an emotion change may animate (Hop, Crossfade, Grow, … — the menu and the tag still pick which). False: every change is a cut.</summary>
        public bool EmotionsAnimate { get; }

        /// <summary>True when a card slides, fades and plays its own entrance. False: everything a tag shows is there on its frame, and gone on the frame it ends.</summary>
        public bool CardsAnimate { get; }

        /// <summary>True when an {Image:} / {Video:} slides and fades in. False: it is there on its frame.</summary>
        public bool MediaAnimates { get; }

        /// <summary>True when a still image may push in slowly (its main-menu switch still decides).</summary>
        public bool MediaPushesIn { get; }

        /// <summary>
        /// False: a page scrolls smoothly. True: it goes down in page-down
        /// cuts (MugsTech.Stage.MediaMotionMath.PageDownProgress) — the same
        /// page at the same moments, in jumps.
        /// </summary>
        public bool ScrollsInSteps { get; }

        /// <summary>
        /// True when the sounds that belong to a move are played: the stage's
        /// whoosh and pop, a Stat's count-up clicks. A style without those
        /// moves is silent there (the sounds of a tag itself — a card, a
        /// BigText line — are not asked about here; they always play).
        /// </summary>
        public bool PlaysMotionSounds { get; }

        // ---- Look -----------------------------------------------------------------------
        // Every look question takes Classic's own value and gives it back
        // unchanged in Classic ("…Or(classic)"), so a card written for Classic
        // keeps its colours, shapes and shadows to the last digit.

        /// <summary>
        /// True when the backdrop is one flat page (<see cref="PageColor"/>):
        /// no animated backdrop is switched on, and a {Mood:…} has nothing to
        /// change (it is still logged).
        /// </summary>
        public bool FlatPage { get; private set; }

        /// <summary>The page: the flat backdrop, and what a full-screen card lays over the scene.</summary>
        public Color PageColor { get; private set; }

        /// <summary>
        /// True when cards are drawn like Paint's shape tools: a flat fill, a
        /// solid outline, square corners, no texture, one accent colour.
        /// </summary>
        public bool PaintLook { get; private set; }

        /// <summary>Outlines, text and every second colour of the paint look.</summary>
        public Color Ink { get; private set; }
        /// <summary>A card's fill in the paint look.</summary>
        public Color Paper { get; private set; }
        /// <summary>The paint look's one accent.</summary>
        public Color Accent { get; private set; }

        /// <summary>A card's outline, in 1080p pixels (0 = none).</summary>
        public float OutlinePx { get; private set; }
        /// <summary>The outline around an article or X-post screenshot, in 1080p pixels (0 = none).</summary>
        public float ScreenshotOutlinePx { get; private set; }
        /// <summary>How much of the frame a full-frame article takes (1 = edge to edge; less = a sheet on the page, so its outline shows).</summary>
        public float ArticleFrameShare { get; private set; }

        /// <summary>
        /// True when an image from the media root's Drawings folder, shown
        /// full frame, is shown WHOLE on the page — fitted inside the frame,
        /// never cropped — instead of filling the frame like a photo.
        /// </summary>
        public bool DrawingsShownWhole { get; private set; }

        /// <summary>The style's own presenter image folder (one image per emotion name); empty = the current presenter.</summary>
        public string PresenterFolder { get; private set; }

        /// <summary>True when cards, images and the presenter cast their soft shadows.</summary>
        public bool CastsShadows { get; private set; }
        /// <summary>True when what he stands in front of ({Position:…,Over}) dims.</summary>
        public bool HandoverDims { get; private set; }

        /// <summary>True when captions may show (their main-menu switch still decides).</summary>
        public bool ShowsCaptions { get; private set; }
        /// <summary>True when the on-screen chapter title may show (its switch still decides). The chapter MARKERS are logged either way.</summary>
        public bool ShowsChapterTitles { get; private set; }
        /// <summary>True when the {Echo:…} headline may show (its switch still decides).</summary>
        public bool ShowsEcho { get; private set; }

        /// <summary>A font file (.ttf / .otf) for card text; empty = the cards' own font. The cards' own fonts stay behind it as the fallback for any glyph it lacks.</summary>
        public string FontFile { get; private set; }

        /// <summary>A corner radius: Classic's, or square in the paint look.</summary>
        public int CornerRadius(int classic) => PaintLook ? 0 : classic;
        /// <summary>The width of a frame drawn round something: Classic's, or the style's own outline.</summary>
        public float OutlineOr(float classic) => PaintLook ? OutlinePx : classic;
        /// <summary>A shadow's colour: Classic's, or the same with no alpha where nothing casts a shadow.</summary>
        public Color Shadow(Color classic) => CastsShadows ? classic : new Color(classic.r, classic.g, classic.b, 0f);
        /// <summary>A card's fill.</summary>
        public Color PaperOr(Color classic) => PaintLook ? Paper : classic;
        /// <summary>Text, a rule, a second bar — anything that isn't the accent.</summary>
        public Color InkOr(Color classic) => PaintLook ? Ink : classic;
        /// <summary>The accent.</summary>
        public Color AccentOr(Color classic) => PaintLook ? Accent : classic;
        /// <summary>Text drawn ON a filled bar or block (a value inside its bar): Classic's, or the paper colour — it reads on the accent and on ink alike.</summary>
        public Color OnFillOr(Color classic) => PaintLook ? Paper : classic;
        /// <summary>A highlighter's colour: Classic's, or the accent, see-through.</summary>
        public Color Highlight(Color classic) => PaintLook ? new Color(Accent.r, Accent.g, Accent.b, PaintHighlightAlpha) : classic;
        /// <summary>The layer a full-screen card lays over the scene: Classic's dim colour, or the page.</summary>
        public Color Layer(Color classic) => PaintLook ? new Color(PageColor.r, PageColor.g, PageColor.b, classic.a) : classic;
        /// <summary>…and how opaque it is: Classic's dim, or fully (the scene is not seen through the page).</summary>
        public float LayerAlpha(float classic) => PaintLook ? 1f : classic;

        /// <summary>The paint look's highlighter: the accent at this alpha, so the words under it stay readable.</summary>
        public const float PaintHighlightAlpha = 0.35f;

        public VideoStyleProfile(VideoStyleId id, string name, string label, bool animates)
        {
            Id = id;
            Name = name;
            Label = label;
            Animates = animates;
            PresenterTravels = animates;
            CameraEases = animates;
            IdleCameraDrift = animates;
            IdleSway = animates;
            EmotionsAnimate = animates;
            CardsAnimate = animates;
            MediaAnimates = animates;
            MediaPushesIn = animates;
            ScrollsInSteps = !animates;
            PlaysMotionSounds = animates;

            // Classic's look: nothing is asked to change.
            FlatPage = false;
            PageColor = Color.white;
            PaintLook = false;
            Ink = Color.black;
            Paper = Color.white;
            Accent = Color.red;
            OutlinePx = 0f;
            ScreenshotOutlinePx = 0f;
            ArticleFrameShare = 1f;
            CastsShadows = true;
            HandoverDims = true;
            ShowsCaptions = true;
            ShowsChapterTitles = true;
            ShowsEcho = true;
            FontFile = "";
            DrawingsShownWhole = false;
            PresenterFolder = "";
        }

        /// <summary>The hand-drawn look on top of this profile's motion: a flat off-white page, white cards with a black outline, one red.</summary>
        public VideoStyleProfile WithPaintLook()
        {
            var p = (VideoStyleProfile)MemberwiseClone();
            p.FlatPage = true;
            p.PageColor = DefaultPageColor;
            p.PaintLook = true;
            p.Ink = Color.black;
            p.Paper = Color.white;
            p.Accent = DefaultAccent;
            p.OutlinePx = 4f;
            p.ScreenshotOutlinePx = 3f;
            p.ArticleFrameShare = 0.90f;
            p.CastsShadows = false;
            p.HandoverDims = false;
            p.ShowsCaptions = false;
            p.ShowsChapterTitles = false;
            p.ShowsEcho = false;
            p.DrawingsShownWhole = true;
            return p;
        }

        /// <summary>
        /// This profile with the creator's own choices (Settings ▸ Hand-drawn
        /// style): a page colour, an accent, a font file. Null / empty keeps
        /// the profile's own. Only a profile with the paint look takes them.
        /// </summary>
        public VideoStyleProfile With(Color? pageColor = null, Color? accent = null, string fontFile = null,
                                      string presenterFolder = null)
        {
            if (!PaintLook) return this;
            var p = (VideoStyleProfile)MemberwiseClone();
            if (pageColor.HasValue) p.PageColor = new Color(pageColor.Value.r, pageColor.Value.g, pageColor.Value.b, 1f);
            if (accent.HasValue) p.Accent = new Color(accent.Value.r, accent.Value.g, accent.Value.b, 1f);
            if (!string.IsNullOrWhiteSpace(fontFile)) p.FontFile = fontFile.Trim();
            if (!string.IsNullOrWhiteSpace(presenterFolder)) p.PresenterFolder = presenterFolder.Trim();
            return p;
        }

        /// <summary>The hand-drawn page when none is chosen: an off-white, a touch warm (#FBF9F4).</summary>
        public static readonly Color DefaultPageColor = new Color(0xFB / 255f, 0xF9 / 255f, 0xF4 / 255f, 1f);
        /// <summary>The hand-drawn accent when none is chosen: Paint's red (#ED1C24).</summary>
        public static readonly Color DefaultAccent = new Color(0xED / 255f, 0x1C / 255f, 0x24 / 255f, 1f);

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
            new VideoStyleProfile(VideoStyleId.HandDrawn, "handdrawn", "Hand-drawn", animates: false).WithPaintLook();

        // Hand-drawn's own fields (Settings ▸ Hand-drawn style). Absent / empty = the style's defaults.
        public const string PageColorPrefKey = "AutoAvatarGen.HandDrawn.PageColor";   // "#RRGGBB"
        public const string AccentPrefKey    = "AutoAvatarGen.HandDrawn.Accent";      // "#RRGGBB"
        public const string FontFilePrefKey  = "AutoAvatarGen.HandDrawn.FontFile";    // a .ttf / .otf path
        public const string PresenterFolderPrefKey = "AutoAvatarGen.HandDrawn.PresenterFolder";   // <Emotion>.png per emotion

        /// <summary>Reads "#RRGGBB" or "RRGGBB" (any case). False for anything else — the caller keeps its default.</summary>
        public static bool TryParseHex(string text, out Color color)
        {
            color = Color.black;
            if (string.IsNullOrWhiteSpace(text)) return false;
            string s = text.Trim();
            if (s.StartsWith("#")) s = s.Substring(1);
            if (s.Length != 6) return false;
            int value = 0;
            foreach (char ch in s)
            {
                int d = ch >= '0' && ch <= '9' ? ch - '0'
                      : ch >= 'a' && ch <= 'f' ? ch - 'a' + 10
                      : ch >= 'A' && ch <= 'F' ? ch - 'A' + 10 : -1;
                if (d < 0) return false;
                value = value * 16 + d;
            }
            color = new Color(((value >> 16) & 0xFF) / 255f, ((value >> 8) & 0xFF) / 255f, (value & 0xFF) / 255f, 1f);
            return true;
        }

        /// <summary>A colour as "#RRGGBB".</summary>
        public static string ToHex(Color c) =>
            $"#{Mathf.RoundToInt(Mathf.Clamp01(c.r) * 255f):X2}{Mathf.RoundToInt(Mathf.Clamp01(c.g) * 255f):X2}{Mathf.RoundToInt(Mathf.Clamp01(c.b) * 255f):X2}";

        /// <summary>The Hand-drawn profile with the saved page colour, accent and font file.</summary>
        static VideoStyleProfile HandDrawnAsSaved()
        {
            Color? page = TryParseHex(PlayerPrefs.GetString(PageColorPrefKey, ""), out Color pc) ? pc : (Color?)null;
            Color? accent = TryParseHex(PlayerPrefs.GetString(AccentPrefKey, ""), out Color ac) ? ac : (Color?)null;
            return HandDrawn.With(page, accent, PlayerPrefs.GetString(FontFilePrefKey, ""),
                                  PlayerPrefs.GetString(PresenterFolderPrefKey, ""));
        }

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

        /// <summary>The profile of the take in progress — Classic before the first take and between takes (the menus are never restyled).</summary>
        public static VideoStyleProfile Active { get; private set; } = Classic;

        // What the last take was made in, for the report (the take is over by then).
        static VideoStyleProfile lastTake;

        /// <summary>True once a take has begun in this process.</summary>
        public static bool TakeBegun => lastTake != null;

        /// <summary>A new take: its style is decided here, once, for the whole take.</summary>
        public static VideoStyleProfile BeginTake()
        {
            Active = lastTake = Requested == VideoStyleId.HandDrawn ? HandDrawnAsSaved() : Classic;
            Debug.Log($"[Style] Video style: {Active.Label}" +
                      (RunOverride.HasValue ? " (--auto-style, this run only)" : " (main menu)") +
                      (Active.PaintLook ? $" — page {ToHex(Active.PageColor)}, accent {ToHex(Active.Accent)}" +
                                          (Active.FontFile.Length > 0 ? $", font '{Active.FontFile}'" : ", the cards' own font") +
                                          (Active.PresenterFolder.Length > 0 ? $", presenter folder '{Active.PresenterFolder}'" : ", the current presenter") : ""));
            return Active;
        }

        /// <summary>The take is over (the recording scene is left): nothing outside a take is styled.</summary>
        public static void EndTake() => Active = Classic;

        /// <summary>
        /// For the self-tests and previews only: <paramref name="profile"/> is
        /// the take's profile until the returned scope is disposed, then the
        /// one before it again. A take never calls this.
        /// </summary>
        public static System.IDisposable Scoped(VideoStyleProfile profile) => new Scope(profile);

        sealed class Scope : System.IDisposable
        {
            readonly VideoStyleProfile before;
            public Scope(VideoStyleProfile profile) { before = Active; Active = profile ?? Classic; }
            public void Dispose() => Active = before;
        }

        /// <summary>The result JSON's "videoStyle": the take's style, or — when the run never got to a take — the one it asked for.</summary>
        public static string ReportName => (lastTake ?? Of(Requested)).Name;

        // Play pressed again without a domain reload: nothing carries over.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetForPlay()
        {
            Active = Classic;
            lastTake = null;
            RunOverride = null;
        }

        // Play pressed with the recording scene already open: no
        // RecordingSession.Begin runs before that scene's objects wake, so the
        // saved choice is taken here.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void ResolveAtStart()
        {
            if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == RecordingSession.RecordingSceneName)
                Active = Requested == VideoStyleId.HandDrawn ? HandDrawnAsSaved() : Classic;
        }
    }
}
