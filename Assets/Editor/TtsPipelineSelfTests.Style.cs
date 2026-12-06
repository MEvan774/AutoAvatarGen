using System.Collections.Generic;
using MugsTech.Stage;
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
        Style_PageDownCuts(log);
        Style_LayersOpenAtOnce(log);
        Style_ClippingLiesOnThePileAtOnce(log);
        Style_HandDrawnLook(log);
        Style_HexColours(log);
        Style_PresenterFolderRules(log);
        Style_DrawingsFolderIsSearchedLast(log);
        Style_Engine_CardsAreWholeOnTheirFrame(log);
        Style_Engine_PaintLook(log);
        Style_Engine_FontFallsBackToTheCardFont(log);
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

        // Every switch the systems ask about is where it was before there were styles.
        log.IsTrue(c.PresenterTravels, "Classic: the presenter travels");
        log.IsTrue(c.CameraEases, "Classic: the camera eases");
        log.IsTrue(c.IdleCameraDrift, "Classic: the idle drift may run (its menu switch decides)");
        log.IsTrue(c.IdleSway, "Classic: the idle sway may run");
        log.IsTrue(c.EmotionsAnimate, "Classic: emotion changes animate as the menu and the tag say");
        log.IsTrue(c.CardsAnimate, "Classic: cards animate");
        log.IsTrue(c.MediaAnimates, "Classic: images and clips slide in");
        log.IsTrue(c.MediaPushesIn, "Classic: the push-in may run (its menu switch decides)");
        log.IsTrue(!c.ScrollsInSteps, "Classic: a page scrolls smoothly");
        log.IsTrue(c.PlaysMotionSounds, "Classic: the sounds of a move play");

        // A layer built in Classic has Classic's fades: the default envelope and the
        // one given the constants are the same curve.
        var plain = new BigTextTypography.DimEnvelope(0.8f);
        var given = new BigTextTypography.DimEnvelope(0.8f, BigTextTypography.DimFadeInSeconds, BigTextTypography.DimFadeOutSeconds);
        plain.Open(1f); given.Open(1f);
        bool same = true;
        for (float t = 0.9f; t < 1.6f; t += 0.01f) same &= plain.AlphaAt(t) == given.AlphaAt(t);
        plain.Close(1.6f); given.Close(1.6f);
        for (float t = 1.6f; t < 2.1f; t += 0.01f) same &= plain.AlphaAt(t) == given.AlphaAt(t);
        log.IsTrue(same, "Classic: the dim's fade in and out are the curve they were");

        // A pile left alone is Classic's pile.
        log.IsTrue(new ClippingTypography.Pile().Animated, "Classic: a fresh clipping pile animates");

        // The look: every "…Or(classic)" question gives Classic's own value back.
        log.IsTrue(!c.FlatPage, "Classic: the animated backdrop, not a flat page");
        log.IsTrue(!c.PaintLook, "Classic: not the paint look");
        foreach (int radius in new[] { 0, 6, 10, 18, 64 })
            log.AreEqual(radius, c.CornerRadius(radius), $"Classic keeps a {radius} px corner");
        foreach (float px in new[] { 0f, 3f, 6f })
            log.AreEqual(px, c.OutlineOr(px), $"Classic keeps a {px} px frame line");
        var colours = new[]
        {
            new Color(0.1f, 0.2f, 0.3f, 0.4f), new Color(0f, 0f, 0f, 0.30f), new Color(1f, 0.886f, 0.26f, 0.80f),
            new Color(0x64 / 255f, 0x74 / 255f, 0x8B / 255f, 1f), Color.white, new Color(0f, 0f, 0f, 0f),
        };
        foreach (Color col in colours)
        {
            log.AreEqual(col, c.Shadow(col), $"Classic keeps a shadow {col}");
            log.AreEqual(col, c.PaperOr(col), $"Classic keeps a card fill {col}");
            log.AreEqual(col, c.InkOr(col), $"Classic keeps a text / line colour {col}");
            log.AreEqual(col, c.AccentOr(col), $"Classic keeps an accent {col}");
            log.AreEqual(col, c.Highlight(col), $"Classic keeps a highlighter {col}");
            log.AreEqual(col, c.OnFillOr(col), $"Classic keeps the colour of text on a bar {col}");
            log.AreEqual(col, c.Layer(col), $"Classic keeps a full-screen layer {col}");
        }
        foreach (float alpha in new[] { 0f, 0.5f, 0.83f, 0.87f, 1f })
            log.AreEqual(alpha, c.LayerAlpha(alpha), $"Classic keeps a dim of {alpha}");
        log.AreEqual(0f, c.OutlinePx, "Classic: cards have no outline");
        log.AreEqual(0f, c.ScreenshotOutlinePx, "Classic: screenshots have no outline");
        log.AreEqual(1f, c.ArticleFrameShare, "Classic: an article fills the frame edge to edge");
        log.IsTrue(c.CastsShadows, "Classic: shadows are cast");
        log.IsTrue(c.HandoverDims, "Classic: what he stands in front of dims");
        log.IsTrue(c.ShowsCaptions && c.ShowsChapterTitles && c.ShowsEcho, "Classic: captions, chapter titles and the Echo follow their own switches");
        log.AreEqual("", c.FontFile, "Classic: no style font");
        log.IsTrue(ReferenceEquals(c, c.With(Color.red, Color.blue, "/some/font.ttf")), "Classic takes none of Hand-drawn's fields");
    }

    // The hand-drawn look: a flat off-white page, white cards with a black outline, square, no shadow, one red.
    static void Style_HandDrawnLook(Log log)
    {
        VideoStyleProfile h = VideoStyle.HandDrawn;
        log.IsTrue(h.FlatPage, "Hand-drawn: one flat page for a backdrop");
        log.IsTrue(h.PaintLook, "Hand-drawn: the paint look");
        log.AreEqual("#FBF9F4", VideoStyle.ToHex(h.PageColor), "the default page is off-white");
        log.AreEqual("#ED1C24", VideoStyle.ToHex(h.Accent), "the default accent is Paint's red");
        log.AreEqual("#FFFFFF", VideoStyle.ToHex(h.Paper), "cards are filled white");
        log.AreEqual("#000000", VideoStyle.ToHex(h.Ink), "outlines and text are black");
        foreach (int radius in new[] { 6, 10, 18, 64 })
            log.AreEqual(0, h.CornerRadius(radius), $"a {radius} px corner is square");
        log.AreEqual(h.OutlinePx, h.OutlineOr(6f), "a frame line is the style's own outline");
        log.AreEqual(0f, h.Shadow(new Color(0f, 0f, 0f, 0.30f)).a, "no shadow is cast");
        log.IsTrue(!h.CastsShadows, "…none anywhere");
        log.AreEqual(h.Paper, h.PaperOr(new Color(0.96f, 0.95f, 0.89f, 0.9f)), "cream paper becomes opaque white");
        log.AreEqual(h.Ink, h.InkOr(new Color(0x64 / 255f, 0x74 / 255f, 0x8B / 255f, 1f)), "the slate second colour becomes ink");
        log.AreEqual(h.Accent, h.AccentOr(new Color(0x7B / 255f, 0x5C / 255f, 0xE5 / 255f, 1f)), "any backdrop's accent becomes the one red");
        Color hl = h.Highlight(new Color(1f, 0.886f, 0.26f, 0.80f));
        log.IsTrue(hl.r == h.Accent.r && hl.g == h.Accent.g && hl.b == h.Accent.b && hl.a < 0.5f && hl.a > 0.1f,
            "the highlighter is the accent, see-through enough to read the words under it");
        Color layer = h.Layer(new Color(0f, 0f, 0f, 0f));
        log.IsTrue(layer.r == h.PageColor.r && layer.g == h.PageColor.g && layer.b == h.PageColor.b && layer.a == 0f,
            "the layer under a full-screen card is the page (its alpha is the card's to set)");
        log.AreEqual(1f, h.LayerAlpha(0.83f), "…and opaque: the scene is not seen through it");
        log.IsTrue(h.OutlinePx >= 2f && h.OutlinePx <= 8f, $"cards have a solid outline ({h.OutlinePx} px)");
        log.IsTrue(h.ScreenshotOutlinePx > 0f && h.ScreenshotOutlinePx <= h.OutlinePx, "screenshots have a thinner one");
        log.IsTrue(h.ArticleFrameShare < 1f && h.ArticleFrameShare >= 0.8f, "an article is a sheet on the page, not edge to edge");
        log.IsTrue(!h.HandoverDims, "nothing dims under him");
        log.IsTrue(!h.ShowsCaptions && !h.ShowsChapterTitles && !h.ShowsEcho, "captions, the chapter title and the Echo are off");

        // The creator's own page, accent and font replace the defaults — and nothing else.
        VideoStyleProfile own = h.With(new Color(1f, 1f, 0.9f, 0.3f), new Color(0f, 0.4f, 0.8f, 1f), " /fonts/Hand.ttf ");
        log.AreEqual("#FFFFE6", VideoStyle.ToHex(own.PageColor), "a chosen page colour is used");
        log.AreEqual(1f, own.PageColor.a, "…always opaque");
        log.AreEqual("#0066CC", VideoStyle.ToHex(own.Accent), "a chosen accent is used");
        log.AreEqual("/fonts/Hand.ttf", own.FontFile, "a chosen font file is used (trimmed)");
        log.IsTrue(own.PaintLook && !own.Animates && own.Name == "handdrawn", "…on the same style");
        log.AreEqual("#FBF9F4", VideoStyle.ToHex(VideoStyle.HandDrawn.PageColor), "the built-in profile is untouched by it");
        VideoStyleProfile blank = h.With(null, null, "  ");
        log.AreEqual(h.PageColor, blank.PageColor, "no chosen page: the default");
        log.AreEqual("", blank.FontFile, "no chosen font: the cards' own");
    }

    // The style's presenter folder: unused when unset, empty or without a
    // Neutral; a missing emotion shows Neutral and is named.
    static void Style_PresenterFolderRules(Log log)
    {
        var emotions = new List<string> { "Neutral", "Excited", "Smirk", "EyebrowRaised" };

        log.IsTrue(!StylePresenter.Resolve("", null, emotions).Used, "no folder set: the current presenter");
        log.IsTrue(!StylePresenter.Resolve("/p", null, emotions).Used, "a folder that isn't there: the current presenter");
        log.IsTrue(!StylePresenter.Resolve("/p", new string[0], emotions).Used, "an empty folder: the current presenter");
        log.IsTrue(!StylePresenter.Resolve("/p", new[] { "/p/notes.txt", "/p/Neutral.psd" }, emotions).Used, "a folder with no images: the current presenter");
        StylePresenter.Plan noNeutral = StylePresenter.Resolve("/p", new[] { "/p/Smirk.png" }, emotions);
        log.IsTrue(!noNeutral.Used && noNeutral.Why.Contains("Neutral"), "images but no Neutral: the current presenter, and the reason says so");

        StylePresenter.Plan plan = StylePresenter.Resolve("/p",
            new[] { "/p/Neutral.png", "/p/smirk.JPG", "/p/Excited.jpeg", "/p/Shrug.png", "/p/readme.txt" }, emotions);
        log.IsTrue(plan.Used, "a folder with a Neutral is used");
        log.AreEqual("/p/Neutral.png", plan.Images["Neutral"], "Neutral has its image");
        log.AreEqual("/p/Excited.jpeg", plan.Images["Excited"], "a .jpeg counts");
        log.AreEqual("/p/smirk.JPG", plan.Images["Smirk"], "the file's name is matched in any case, under the emotion's own spelling");
        log.AreEqual("/p/Neutral.png", plan.Images["EyebrowRaised"], "an emotion without an image shows the folder's Neutral");
        log.AreEqual("EyebrowRaised", string.Join(",", plan.Missing), "…and is the one named in the warning");
        log.AreEqual("/p/Shrug.png", plan.Images["Shrug"], "an image for a new name becomes an emotion a script can fire");
        log.AreEqual(4, plan.OwnImages, "four emotions have their own image");
        log.IsTrue(!plan.Images.ContainsKey("readme"), "a file that is no image is ignored");

        StylePresenter.Plan twice = StylePresenter.Resolve("/p", new[] { "/p/Neutral.png", "/p/neutral.jpg" }, emotions);
        log.AreEqual("/p/Neutral.png", twice.Images["Neutral"], "two files for one name: the first in name order, every take the same");
        log.AreEqual(3, twice.Missing.Count, "…and the other three emotions are on Neutral");
    }

    // Drawings/ is in the resolver's list, last of the image folders: a name
    // that resolved before the folder existed resolves to the same file.
    static void Style_DrawingsFolderIsSearchedLast(Log log)
    {
        log.IsTrue(System.Array.IndexOf(MediaPresentationSystem.DefaultMediaSubfolders, "Drawings") >= 0, "Drawings is one of the media root's folders (created with the others)");

        string root = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "aag_style_selftest_" + System.Guid.NewGuid().ToString("N"));
        try
        {
            foreach (string sub in new[] { "Images", "Logos", "Drawings", "BRoll" })
                System.IO.Directory.CreateDirectory(System.IO.Path.Combine(root, sub));
            string P(string sub, string file) => System.IO.Path.Combine(root, sub, file);
            System.IO.File.WriteAllText(P("Drawings", "my_sketch.png"), "x");
            System.IO.File.WriteAllText(P("Drawings", "apple.png"), "x");
            System.IO.File.WriteAllText(P("Logos", "apple.png"), "x");
            System.IO.File.WriteAllText(P("Drawings", "chart.png"), "x");
            System.IO.File.WriteAllText(P("Images", "chart.jpg"), "x");
            System.IO.File.WriteAllText(P("Drawings", "loose.png"), "x");
            System.IO.File.WriteAllText(System.IO.Path.Combine(root, "loose.png"), "x");

            log.AreEqual(P("Drawings", "my_sketch.png"), MediaPresentationSystem.FindImageInRoot(root, "my_sketch"), "{Image:my_sketch} finds Drawings/my_sketch.png (no folder in the tag)");
            log.AreEqual(P("Logos", "apple.png"), MediaPresentationSystem.FindImageInRoot(root, "apple"), "a name that is also in Logos/ still resolves there");
            log.AreEqual(P("Images", "chart.jpg"), MediaPresentationSystem.FindImageInRoot(root, "chart"), "…and one that is also in Images/ resolves there");
            log.AreEqual(P("Drawings", "loose.png"), MediaPresentationSystem.FindImageInRoot(root, "loose"), "Drawings/ is still searched before the root itself");
            log.IsTrue(MediaPresentationSystem.MediaNameResolves(root, "my_sketch", video: false), "the TTS panel's tag check finds a drawing too");
            log.AreEqual(null, MediaPresentationSystem.FindImageInRoot(root, "not_there"), "a name that is nowhere resolves to nothing");
        }
        finally
        {
            try { System.IO.Directory.Delete(root, true); } catch { }
        }

        // Whole, never cropped: fitted inside the frame.
        log.AreEqual(new Vector2(1920f, 1080f), MediaMotionMath.ContainSize(1920f, 1080f, 3840f, 2160f), "a 16:9 drawing fills the frame exactly");
        log.AreEqual(new Vector2(1080f, 1080f), MediaMotionMath.ContainSize(1920f, 1080f, 800f, 800f), "a square drawing is as tall as the frame, the page at its sides");
        log.AreEqual(new Vector2(1920f, 480f), MediaMotionMath.ContainSize(1920f, 1080f, 2000f, 500f), "a wide strip is as wide as the frame, the page above and below");
        log.IsTrue(VideoStyle.HandDrawn.DrawingsShownWhole && !VideoStyle.Classic.DrawingsShownWhole, "drawings are shown whole in Hand-drawn; in Classic a drawing is a picture like any other");
        log.AreEqual("", VideoStyle.Classic.PresenterFolder, "Classic has no presenter folder of its own");
        log.AreEqual("/drawn/mugs", VideoStyle.HandDrawn.With(presenterFolder: " /drawn/mugs ").PresenterFolder, "Hand-drawn takes the chosen presenter folder");
    }

    static void Style_HexColours(Log log)
    {
        log.IsTrue(VideoStyle.TryParseHex("#FBF9F4", out Color a) && VideoStyle.ToHex(a) == "#FBF9F4", "#RRGGBB reads");
        log.IsTrue(VideoStyle.TryParseHex("ed1c24", out Color b) && VideoStyle.ToHex(b) == "#ED1C24", "RRGGBB without # and in lower case reads");
        log.IsTrue(VideoStyle.TryParseHex("  #000000 ", out Color k) && k == Color.black, "spaces around it are ignored");
        foreach (string bad in new[] { null, "", "#FFF", "#GGGGGG", "red", "#FBF9F4FF", "FBF9F" })
            log.IsTrue(!VideoStyle.TryParseHex(bad, out _), $"'{bad ?? "null"}' is no colour: the default is kept");
    }

    static void Style_HandDrawnCuts(Log log)
    {
        VideoStyleProfile h = VideoStyle.HandDrawn;
        log.IsTrue(!h.Animates, "Hand-drawn doesn't animate");
        foreach (float seconds in new[] { 0f, 0.15f, 0.3f, 0.55f, 0.7f, 1f, 3f })
            log.AreEqual(0f, h.Motion(seconds), $"Hand-drawn: a {seconds} s move takes no time");
        log.IsTrue(h.PositionCuts(true), "Hand-drawn: a ,Cut cuts");
        log.IsTrue(h.PositionCuts(false), "Hand-drawn: a ,Smooth cuts too");

        log.IsTrue(!h.PresenterTravels, "Hand-drawn: the presenter doesn't travel");
        log.IsTrue(!h.CameraEases, "Hand-drawn: the camera cuts to its framing");
        log.IsTrue(!h.IdleCameraDrift, "Hand-drawn: no idle camera drift");
        log.IsTrue(!h.IdleSway, "Hand-drawn: no idle sway");
        log.IsTrue(!h.EmotionsAnimate, "Hand-drawn: every emotion change is a cut");
        log.IsTrue(!h.CardsAnimate, "Hand-drawn: cards don't animate");
        log.IsTrue(!h.MediaAnimates, "Hand-drawn: images and clips cut in");
        log.IsTrue(!h.MediaPushesIn, "Hand-drawn: no push-in");
        log.IsTrue(h.ScrollsInSteps, "Hand-drawn: a page goes down in page-down cuts");
        log.IsTrue(!h.PlaysMotionSounds, "Hand-drawn: the sounds of a move are not heard");

        // A cut is never led and nothing waits for it: the arrival planner is
        // asked with Cut = true for every position, so no arrival starts early.
        var cues = new List<PositionCue>
        {
            new PositionCue { Time = 0f, Position = CharacterPosition.Center, Cut = h.PositionCuts(false) },
            new PositionCue { Time = 5f, Position = CharacterPosition.Off, Cut = h.PositionCuts(false) },
            new PositionCue { Time = 9f, Position = CharacterPosition.Left, Cut = h.PositionCuts(false) },
            new PositionCue { Time = 14f, Position = CharacterPosition.PeekRight, Cut = h.PositionCuts(false) },
        };
        ArrivalLead[] leads = ArrivalLeads.Plan(cues, new List<Vector2>());
        bool anyLed = false;
        foreach (ArrivalLead lead in leads) anyLed |= lead.Led;
        log.IsTrue(!anyLed, "Hand-drawn: no arrival starts early (a cut has no length to lead by)");
        var smooth = new List<PositionCue>(cues);
        for (int i = 0; i < smooth.Count; i++) { PositionCue q = smooth[i]; q.Cut = VideoStyle.Classic.PositionCuts(false); smooth[i] = q; }
        bool classicLed = false;
        foreach (ArrivalLead lead in ArrivalLeads.Plan(smooth, new List<Vector2>())) classicLed |= lead.Led;
        log.IsTrue(classicLed, "…while the same script in Classic still leads his return from off stage");
    }

    // A scroll as page-down cuts: same start, same end, jumps of at most 0.8 of a frame.
    static void Style_PageDownCuts(Log log)
    {
        log.AreEqual(0, MediaMotionMath.PageDownSteps(0f), "a page that fits has no jumps");
        log.AreEqual(1, MediaMotionMath.PageDownSteps(0.333f), "a 4:3 capture (a third of a frame below it) is one jump");
        log.AreEqual(1, MediaMotionMath.PageDownSteps(0.8f), "0.8 of a frame is still one jump");
        log.AreEqual(2, MediaMotionMath.PageDownSteps(0.81f), "a little more is two");
        log.AreEqual(4, MediaMotionMath.PageDownSteps(3f), "three frame heights are four jumps");

        foreach (float travel in new[] { 0.333f, 0.8f, 1.5f, 3f, 7.25f })
        {
            int steps = MediaMotionMath.PageDownSteps(travel);
            log.AreEqual(0f, MediaMotionMath.PageDownProgress(0f, travel), $"travel {travel}: it starts on its top");
            log.AreEqual(1f, MediaMotionMath.PageDownProgress(1f, travel), $"travel {travel}: it ends on exactly its bottom");

            float last = 0f, biggest = 0f;
            int jumps = 0;
            bool monotonic = true;
            for (int i = 0; i <= 2000; i++)
            {
                float p = MediaMotionMath.PageDownProgress(i / 2000f, travel);
                if (p < last - 1e-6f) monotonic = false;
                if (p > last + 1e-6f) { jumps++; biggest = Mathf.Max(biggest, (p - last) * travel); }
                last = p;
            }
            log.IsTrue(monotonic, $"travel {travel}: it never goes back up");
            log.AreEqual(steps, jumps, $"travel {travel}: {steps} jump(s)");
            log.IsTrue(biggest <= MediaMotionMath.PageDownStepFrames + 1e-3f,
                $"travel {travel}: no jump brings in more than {MediaMotionMath.PageDownStepFrames} of a frame ({biggest:F3})");
            // Each jump falls halfway through the stretch the smooth scroll spends on it.
            log.AreEqual(0f, MediaMotionMath.PageDownProgress(0.49f / steps, travel), $"travel {travel}: still on the top just before the first jump");
            log.Near(1f / steps, MediaMotionMath.PageDownProgress(0.51f / steps, travel), 1e-5f, $"travel {travel}: one stop down just after it");
        }
        log.AreEqual(0f, MediaMotionMath.PageDownProgress(0.7f, 0f), "a page with nowhere to go stays put");
    }

    // The layer under a full-screen card, with no fades: there on the frame it opens, gone on the frame it closes.
    static void Style_LayersOpenAtOnce(Log log)
    {
        var layer = new BigTextTypography.DimEnvelope(0.83f, 0f, 0f);
        log.AreEqual(0f, layer.AlphaAt(1f), "before it opens: nothing");
        layer.Open(2f);
        log.AreEqual(0.83f, layer.AlphaAt(2f), "open: at its full strength on that very frame");
        log.AreEqual(0.83f, layer.AlphaAt(9f), "…and it holds");
        layer.Close(10f);
        log.AreEqual(0f, layer.AlphaAt(10f), "closed: gone on that very frame");
        log.IsTrue(!float.IsNaN(layer.AlphaAt(2f)) && !float.IsNaN(layer.AlphaAt(10f)), "no division by a zero-length fade");
    }

    // A clipping pile without motion: a sheet lies there on the frame it is
    // added, its own highlight drawn, nothing pushes in — and it still counts
    // as arriving on its beat (the paper sound is the tag's own).
    static void Style_ClippingLiesOnThePileAtOnce(Log log)
    {
        var pile = new ClippingTypography.Pile { Animated = false };
        pile.Add(false, out bool beforeShow);
        log.IsTrue(!beforeShow, "a sheet added before the card shows waits, as always");
        log.IsTrue(pile.Show(), "the card shows: the waiting sheet arrives");
        log.Near(1f, pile.DropProgress(0), 1e-5f, "…and lies on the pile on that frame");
        log.IsTrue(pile.Landed(0), "…landed");
        log.IsTrue(pile.IsInstant(0), "…its own highlight drawn (no sweep)");
        log.AreEqual(1f, pile.BackdropAlpha, "the backdrop is there on that frame");
        pile.Advance(3f);
        log.AreEqual(1f, pile.Scale(0), "three seconds on, nothing has pushed in");

        pile.Add(false, out bool onItsBeat);
        log.IsTrue(onItsBeat, "a later sheet still arrives on its beat (its sound plays)");
        log.Near(1f, pile.DropProgress(1), 1e-5f, "…and lies on the pile on that frame");
        log.AreEqual(1f, pile.Scale(0), "the sheet under it keeps its size");
        log.AreEqual(1f, pile.Scale(1), "…and so does the new one");
    }

    // Cards built and shown in a style without card motion (edit mode, no
    // tweens): each is whole before a single frame has been stepped, and a
    // Hide is over before it returns.
    static void Style_Engine_CardsAreWholeOnTheirFrame(Log log)
    {
        using (VideoStyle.Scoped(VideoStyle.HandDrawn))
        {
            // ---- Compare: both bars full, both values in.
            var fields = new[] { "$6B+", "Binance, 2026", "$1.5B", "Bybit, 2025", "FBI; TRM Labs" };
            var compare = BuildCard<CompareCard>(out GameObject compareRoot);
            try
            {
                compare.Initialize(new ContentCardEvent { cardType = ContentCardType.Compare, fields = fields, primaryText = fields[0] }, null);
                compare.Show();
                log.AreEqual(1f, compare.GetComponent<CanvasGroup>().alpha, "Compare: opaque on the frame it shows");
                float a0 = compare.Bar(0).rectTransform.sizeDelta.x, b0 = compare.Bar(1).rectTransform.sizeDelta.x;
                log.IsTrue(compare.Bar(0).enabled && compare.Bar(1).enabled, "Compare: both bars drawn on the first frame");
                log.Near(1f, compare.ValueText(0).color.a, 1e-4f, "Compare: the first value is in");
                log.Near(1f, compare.ValueText(1).color.a, 1e-4f, "Compare: the second value is in (no 0.25 s wait)");
                for (int f = 0; f < 45; f++) compare.Advance(1f / 30f);
                log.Near(a0, compare.Bar(0).rectTransform.sizeDelta.x, 0.01f, "Compare: bar A had nothing left to grow");
                log.Near(b0, compare.Bar(1).rectTransform.sizeDelta.x, 0.01f, "Compare: bar B had nothing left to grow");
                log.IsTrue(a0 > b0 && b0 > 0f, $"Compare: the bars are in proportion ({a0:F0} px, {b0:F0} px)");

                bool done = false;
                compare.OnHideComplete = () => done = true;
                compare.Hide(fast: false);
                log.IsTrue(done, "Compare: a Hide is over before it returns");
                log.AreEqual(0f, compare.GetComponent<CanvasGroup>().alpha, "Compare: gone on that frame");
                log.IsTrue(compare.IsHiding, "Compare: marked as hiding");
            }
            finally { UnityEngine.Object.DestroyImmediate(compareRoot); }

            // ---- Versus: both panels at rest, the sign at its size, the layer up.
            var versus = BuildCard<VersusCard>(out GameObject versusRoot);
            try
            {
                ((RectTransform)versus.transform.parent).sizeDelta = new Vector2(1920f, 1080f);
                var vf = new[] { "What they said", "Free forever", "What they did", "Paywall in March" };
                versus.Initialize(new ContentCardEvent { cardType = ContentCardType.Versus, fields = vf, versusVs = false, primaryText = vf[1] }, null);
                versus.Show();
                Vector2 p0 = versus.Panel(0).anchoredPosition, p1 = versus.Panel(1).anchoredPosition;
                log.AreEqual(1f, versus.PanelAlpha(0), "Versus: the left panel is there on the first frame");
                log.AreEqual(1f, versus.PanelAlpha(1), "Versus: the right panel too (no 0.15 s wait)");
                log.AreEqual(1f, versus.BadgeAlpha, "Versus: the sign too");
                log.Near(1f, versus.Badge.localScale.x, 1e-4f, "Versus: the sign at its own size (no stamp)");
                versus.Advance(0f);
                log.Near(versus.Dim.Peak, versus.DimAlpha, 1e-4f, "Versus: the layer under it is up on that frame");
                for (int f = 0; f < 45; f++) versus.Advance(1f / 30f);
                log.IsTrue((versus.Panel(0).anchoredPosition - p0).magnitude < 0.01f, "Versus: the left panel never moved");
                log.IsTrue((versus.Panel(1).anchoredPosition - p1).magnitude < 0.01f, "Versus: the right panel never moved");

                bool done = false;
                versus.OnHideComplete = () => done = true;
                versus.Hide(fast: false);
                log.IsTrue(done, "Versus: a Hide is over before it returns");
            }
            finally { UnityEngine.Object.DestroyImmediate(versusRoot); }

            // ---- Graph: the chart drawn, the entrance over, on the first frame.
            var graph = BuildCard<GraphCard>(out GameObject graphRoot);
            try
            {
                ((RectTransform)graph.transform.parent).sizeDelta = new Vector2(1920f, 1080f);
                graph.Initialize(new ContentCardEvent
                {
                    cardType = ContentCardType.Graph, fields = new[] { "Weekly users", "ChatGPT=400M;Gemini=140M;Claude=30M", "Company reports" },
                    graphKind = GraphKind.Bars, primaryText = "Weekly users",
                }, null);
                graph.Show();
                log.AreEqual(1f, graph.ContentAlpha, "Graph: title and labels are in on the first frame");
                log.IsTrue(graph.EntranceDone, "Graph: nothing is left to draw");
                log.IsTrue(!graph.IsFallback, "Graph: the data is read");
                bool all = graph.PointCount > 0;
                var widths = new float[graph.PointCount];
                for (int i = 0; i < graph.PointCount; i++)
                {
                    all &= graph.Bar(i).enabled && graph.Bar(i).rectTransform.sizeDelta.x > 1f;
                    widths[i] = graph.Bar(i).rectTransform.sizeDelta.x;
                }
                log.IsTrue(all, "Graph: every bar is drawn on the first frame (no stagger)");
                // A value inside its bar must read on the bar: paper on the accent
                // and on ink (on the first take it was ink on the ink bar).
                for (int i = 0; i < graph.PointCount; i++)
                {
                    Color value = graph.PointValue(i).color, bar = graph.Bar(i).color;
                    bool reads = Mathf.Abs(value.r - bar.r) + Mathf.Abs(value.g - bar.g) + Mathf.Abs(value.b - bar.b) > 0.5f;
                    log.IsTrue(!graph.ValueInside(i) || reads, $"Graph: value {i + 1} can be read inside its bar");
                    log.IsTrue(graph.ValueInside(i) || (value.r < 0.1f && value.g < 0.1f && value.b < 0.1f), $"Graph: value {i + 1} past its bar's end is in ink on the page");
                }
                for (int f = 0; f < 60; f++) graph.Advance(1f / 30f);
                bool still = true;
                for (int i = 0; i < graph.PointCount; i++) still &= Mathf.Abs(graph.Bar(i).rectTransform.sizeDelta.x - widths[i]) < 0.01f;
                log.IsTrue(still, "Graph: the bars had nothing left to grow");
            }
            finally { UnityEngine.Object.DestroyImmediate(graphRoot); }

            // ---- BigText: every line of one tag at its size on the first frame.
            var big = BuildCard<BigTextCard>(out GameObject bigRoot);
            try
            {
                ((RectTransform)big.transform.parent).sizeDelta = new Vector2(1920f, 1080f);
                big.Initialize(new ContentCardEvent { cardType = ContentCardType.BigText, primaryText = "ONE+TWO+THREE", duration = 4f }, null);
                big.Show();
                Transform lines = big.transform.Find("Lines");
                int active = 0;
                bool whole = true;
                for (int i = 0; i < lines.childCount; i++)
                {
                    Transform line = lines.GetChild(i);
                    if (!line.gameObject.activeSelf) continue;
                    active++;
                    CanvasGroup g = line.GetComponent<CanvasGroup>();
                    whole &= Mathf.Abs(line.localScale.x - 1f) < 1e-4f && (g == null || g.alpha >= 0.999f);
                }
                log.AreEqual(3, active, "BigText: three lines");
                log.IsTrue(whole, "BigText: all three at their size and opaque on the first frame (no punch, no stagger)");
                big.Advance(0f);
                log.Near(big.Dim.Peak, big.DimAlpha, 1e-4f, "BigText: the layer under it is up on that frame");
            }
            finally { UnityEngine.Object.DestroyImmediate(bigRoot); }
        }

        log.IsTrue(ReferenceEquals(VideoStyle.Active, VideoStyle.Classic) || VideoStyle.TakeBegun,
            "the test's style scope is closed again");
    }

    // The paint look on real cards (edit mode): white, outlined, square, no
    // shadow, red and ink — and the same cards in Classic untouched.
    static void Style_Engine_PaintLook(Log log)
    {
        var fields = new[] { "$6B+", "Binance, 2026", "$1.5B", "Bybit, 2025", "FBI; TRM Labs" };
        Color classicAccent = ContentCardUIBuilder.AccentColor, classicSlate = CompareCard.Slate, classicPaper = DocumentTypography.Paper;
        log.AreEqual("#64748B", VideoStyle.ToHex(classicSlate), "Classic: the second colour is slate");
        log.AreEqual("#F6F1E4", VideoStyle.ToHex(classicPaper), "Classic: the Document's paper is cream");
        log.Near(0.30f, ContentCardUIBuilder.ShadowColor.a, 1e-4f, "Classic: a 30 % shadow");

        // ---- Classic: no outline, a shadow, rounded bars.
        var classic = BuildCard<CompareCard>(out GameObject classicRoot);
        try
        {
            classic.Initialize(new ContentCardEvent { cardType = ContentCardType.Compare, fields = fields, primaryText = fields[0] }, null);
            Transform bg = classic.transform.Find("Background");
            log.IsTrue(bg != null && bg.Find("Outline") == null, "Classic: a card has no outline");
            Transform shadow = classic.transform.Find("Shadow");
            log.IsTrue(shadow != null && shadow.GetComponent<UnityEngine.UI.Image>().color.a > 0.2f, "Classic: a card casts its shadow");
            log.IsTrue(classic.Bar(0).sprite != null && classic.Bar(0).sprite.border.x >= 9f, "Classic: bars have their 10 px corners");
            log.AreEqual(classicAccent, classic.Bar(0).color, "Classic: bar A in the accent");
            log.AreEqual(classicSlate, classic.Bar(1).color, "Classic: bar B in slate");
        }
        finally { UnityEngine.Object.DestroyImmediate(classicRoot); }

        VideoStyleProfile style = VideoStyle.HandDrawn;
        using (VideoStyle.Scoped(style))
        {
            log.AreEqual(style.Accent, ContentCardUIBuilder.AccentColor, "Hand-drawn: the accent is the one red");
            log.AreEqual(style.Ink, CompareCard.Slate, "Hand-drawn: the second colour is ink");
            log.AreEqual(style.Paper, DocumentTypography.Paper, "Hand-drawn: the Document's paper is white");
            log.AreEqual(style.Ink, DocumentTypography.Ink, "Hand-drawn: its ink is black");
            log.AreEqual(0f, ContentCardUIBuilder.ShadowColor.a, "Hand-drawn: no shadow");
            log.AreEqual(style.Ink, ContentCardUIBuilder.PositiveGreen, "Hand-drawn: an up arrow in ink");
            log.AreEqual(style.Accent, ContentCardUIBuilder.NegativeRed, "Hand-drawn: a down arrow in the accent");

            var card = BuildCard<CompareCard>(out GameObject root);
            try
            {
                card.Initialize(new ContentCardEvent { cardType = ContentCardType.Compare, fields = fields, primaryText = fields[0] }, null);
                Transform bg = card.transform.Find("Background");
                var fill = bg != null ? bg.GetComponent<UnityEngine.UI.Image>() : null;
                log.IsTrue(fill != null && fill.color == style.Paper, "Hand-drawn: the card is filled white, opaque");
                Transform outline = bg != null ? bg.Find("Outline") : null;
                var frame = outline != null ? outline.GetComponent<UnityEngine.UI.Image>() : null;
                log.IsTrue(frame != null, "Hand-drawn: the card has an outline");
                if (frame != null)
                {
                    log.AreEqual(style.Ink, frame.color, "…in ink");
                    log.IsTrue(frame.type == UnityEngine.UI.Image.Type.Sliced && !frame.fillCenter, "…a frame only: the fill shows through its middle");
                    log.Near(style.OutlinePx, frame.sprite.border.x, 0.01f, $"…{style.OutlinePx} px thick");
                    var frt = (RectTransform)frame.transform;
                    log.IsTrue(frt.anchorMin == Vector2.zero && frt.anchorMax == Vector2.one && frt.offsetMin == Vector2.zero && frt.offsetMax == Vector2.zero,
                        "…on the card's own edge");
                }
                Transform shadow = card.transform.Find("Shadow");
                log.IsTrue(shadow == null || shadow.GetComponent<UnityEngine.UI.Image>().color.a == 0f, "Hand-drawn: the card casts no shadow");
                log.IsTrue(card.Bar(0).sprite == null || card.Bar(0).sprite.border == Vector4.zero, "Hand-drawn: bars are square blocks");
                log.AreEqual(style.Accent, card.Bar(0).color, "Hand-drawn: bar A is a flat red block");
                log.AreEqual(style.Ink, card.Bar(1).color, "Hand-drawn: bar B is a flat ink block");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }

            // ---- A full-screen card sits on the opaque page, its text in ink.
            var versus = BuildCard<VersusCard>(out GameObject versusRoot);
            try
            {
                ((RectTransform)versus.transform.parent).sizeDelta = new Vector2(1920f, 1080f);
                var vf = new[] { "What they said", "Free forever", "What they did", "Paywall in March" };
                versus.Initialize(new ContentCardEvent { cardType = ContentCardType.Versus, fields = vf, versusVs = false, primaryText = vf[1] }, null);
                versus.Show();
                versus.Advance(0f);
                log.AreEqual(1f, versus.Dim.Peak, "Hand-drawn: the layer under a full-screen card is opaque");
                var layer = versus.transform.Find("Dim").GetComponent<UnityEngine.UI.Image>().color;
                log.IsTrue(Mathf.Abs(layer.r - style.PageColor.r) < 1e-4f && Mathf.Abs(layer.g - style.PageColor.g) < 1e-4f &&
                           Mathf.Abs(layer.b - style.PageColor.b) < 1e-4f && Mathf.Abs(layer.a - 1f) < 1e-4f,
                    "…and it is the page, not a dim");
            }
            finally { UnityEngine.Object.DestroyImmediate(versusRoot); }

            var media = BuildCard<BigMediaCard>(out GameObject mediaRoot);
            try
            {
                Transform page = media.transform.Find("Page");
                log.IsTrue(page != null && page.GetSiblingIndex() == 0, "Hand-drawn: BigMedia has the page behind its logos");
            }
            finally { UnityEngine.Object.DestroyImmediate(mediaRoot); }
        }

        var classicMedia = BuildCard<BigMediaCard>(out GameObject classicMediaRoot);
        try { log.IsTrue(classicMedia.transform.Find("Page") == null, "Classic: BigMedia has no page under it"); }
        finally { UnityEngine.Object.DestroyImmediate(classicMediaRoot); }

        log.AreEqual(classicAccent, ContentCardUIBuilder.AccentColor, "back in Classic: the accent it had");
        log.AreEqual(classicSlate, CompareCard.Slate, "back in Classic: slate");
    }

    // A style font built from a file keeps the cards' own fonts behind it, so
    // every Versus sign still renders whatever the file lacks.
    static void Style_Engine_FontFallsBackToTheCardFont(Log log)
    {
        log.IsTrue(VideoStyleFont.For("") == null, "no font file: the cards keep their own font");
        log.IsTrue(WarningsFrom(() => VideoStyleFont.For("/no/such/font.ttf")).Count == 1, "a missing font file: one warning, and the cards keep their own font");

        string file = System.IO.Path.Combine(Application.dataPath, "Resources/Fonts/AntonSC-Regular.ttf");
        TMPro.TMP_FontAsset font = VideoStyleFont.For(file);
        log.IsTrue(font != null, "a .ttf on disk becomes a font asset");
        if (font == null) return;
        log.IsTrue(ReferenceEquals(font, VideoStyleFont.For(file)), "the same file is built once");
        log.IsTrue(font.fallbackFontAssetTable != null && font.fallbackFontAssetTable.Count >= 1, "the cards' own fonts are its fallbacks");
        log.IsTrue(font.fallbackFontAssetTable.Contains(CardTypography.InterExtraBold), "…the heavy face (it has the signs) among them");

        // Bold and italic text is drawn in the style's font too — not in the card
        // font behind it (on the first take with a font file every bold label was Inter).
        foreach (var (style, weight, what) in new[]
        {
            (TMPro.FontStyles.Bold, TMPro.FontWeight.Bold, "bold"),
            (TMPro.FontStyles.Italic, TMPro.FontWeight.Regular, "italic"),
            (TMPro.FontStyles.Bold | TMPro.FontStyles.Italic, TMPro.FontWeight.Bold, "bold italic"),
            (TMPro.FontStyles.Normal, TMPro.FontWeight.Regular, "regular"),
        })
        {
            bool own = true;
            foreach (char ch in "Sign-up target 40%")
            {
                TMPro.TMP_Character c = TMPro.TMP_FontAssetUtilities.GetCharacterFromFontAsset(ch, font, true, style, weight, out _);
                if (c == null || !ReferenceEquals(c.textAsset, font)) own = false;
            }
            log.IsTrue(own, $"{what} text is drawn in the style's own font, not in a fallback");
        }

        int viaFallback = 0;
        foreach (VersusTypography.VersusSign sign in VersusTypography.AllSigns())
        {
            string glyph = VersusTypography.GlyphFor(sign);
            bool drawn = true, own = true;
            foreach (char ch in glyph)
            {
                if (!font.HasCharacter(ch, true, true)) drawn = false;
                if (!font.HasCharacter(ch, false, true)) own = false;
            }
            if (!own) viaFallback++;
            log.IsTrue(drawn, $"sign {glyph}: drawn with the style font or the card font behind it");
            // …also where the badge asks for it in bold.
            bool boldDrawn = true;
            foreach (char ch in glyph)
                if (TMPro.TMP_FontAssetUtilities.GetCharacterFromFontAsset(ch, font, true, TMPro.FontStyles.Bold, TMPro.FontWeight.Bold, out _) == null) boldDrawn = false;
            log.IsTrue(boldDrawn, $"sign {glyph}: drawn in bold too");
        }
        Debug.Log($"[Style] font test: {viaFallback} Versus sign(s) come from the card font behind '{font.name}'.");
    }
}
