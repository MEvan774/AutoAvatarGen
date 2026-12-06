using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace MugsTech.Style
{
    /// <summary>
    /// ",Cut" written on ONE card, picture or overlay tag: that tag is shown
    /// the way a Video style without motion shows it — whole on the frame its
    /// tag fires, gone on the frame it ends — while everything around it does
    /// what it always did. It changes how a thing shows, never when.
    ///
    /// The rule for every tag: <b>",Cut" is the tag's LAST word</b>, after
    /// everything else, the side included — <c>{Stat:"$3B","…","…",5,Win,Right,Cut}</c>,
    /// <c>{Image:store,4,Cut}</c>, <c>{BigText:LINE,Cut}</c>, <c>{Pop:"phrase",Cut}</c>.
    /// The TTS stampers keep it last (<c>…,T=12.345,D=5,Win,Right,Cut}</c>).
    /// On an {Image:}, {Video:} or {BigImage:} it may be written ",Push,Cut":
    /// the picture cuts in and then keeps Classic's own motion (the push-in,
    /// a smooth scroll) instead of holding still.
    ///
    /// How old scripts are kept: every parser first takes the trailing words
    /// off its own families' tags here (<see cref="Take"/>) and remembers which
    /// tags had them; its regexes then see exactly the text they always saw.
    /// A script with no ",Cut" on these families goes through untouched.
    /// Pure: no engine calls, no logging — the self-tests read it offline.
    /// </summary>
    public static class TagCut
    {
        /// <summary>The content cards (ContentZoneTagParser), the {…:End} edges, marks and strikes included.</summary>
        public const string CardFamilies =
            "Headline|Excerpt|Quote|Stat|Logo|BRoll|Compare|Versus|Document|Timeline|Map|Graph|Facts|Clipping|Mark|BigMedia|BigText|BigImage";

        /// <summary>{Image:} and {Video:} (MediaPresentationSystem.ParseMediaMarkers).</summary>
        public const string MediaFamilies = "Image|Video";

        /// <summary>The stage's two overlays (StageTags).</summary>
        public const string OverlayFamilies = "Name|Pop";

        /// <summary>Every family that takes the keyword — what the stampers peel.</summary>
        public const string AllFamilies = CardFamilies + "|" + MediaFamilies + "|" + OverlayFamilies;

        /// <summary>The families on which ",Push" may stand before ",Cut".</summary>
        static bool TakesPush(string family) => family == "Image" || family == "Video" || family == "BigImage";

        // {Family:body[,Push],Cut}. Quoted fields may hold braces or span lines
        // (card text), so they are skipped as a unit; outside quotes a tag
        // stays on one line.
        static Regex TailOf(string families) => new Regex(
            @"\{(" + families + @"):((?:[^{}""\n]|""[^""]*"")+?)(,\s*Push)?(,\s*Cut)\}");

        static readonly Regex CardTail = TailOf(CardFamilies);
        static readonly Regex MediaTail = TailOf(MediaFamilies);
        static readonly Regex NameTail = TailOf("Name");
        static readonly Regex PopTail = TailOf("Pop");
        static readonly Regex AnyTail = TailOf(AllFamilies);

        // The inside of one tag (no braces), for the stampers.
        static readonly Regex InnerTail = new Regex(
            @"^(" + AllFamilies + @"):((?:[^{}""\n]|""[^""]*"")+?)(,\s*Push)?(,\s*Cut)$", RegexOptions.Singleline);

        /// <summary>What <see cref="Take"/> found.</summary>
        public sealed class Taken
        {
            /// <summary>The script with the trailing ",Cut" (and ",Push") of these families removed.</summary>
            public string Script;
            /// <summary>Where each tag that had ",Cut" starts — in <see cref="Script"/>, so a parser's Match.Index finds it.</summary>
            public readonly HashSet<int> CutAt = new HashSet<int>();
            /// <summary>…and the ones written ",Push,Cut".</summary>
            public readonly HashSet<int> PushAt = new HashSet<int>();
            /// <summary>A ",Push" on a tag that has no motion of its own to keep (taken off, ignored).</summary>
            public readonly List<string> Warnings = new List<string>();

            public bool IsCut(int index) => CutAt.Contains(index);
            public bool KeepsMotion(int index) => PushAt.Contains(index);
        }

        public static Taken TakeCards(string script) => Take(script, CardTail);
        public static Taken TakeMedia(string script) => Take(script, MediaTail);
        public static Taken TakeNames(string script) => Take(script, NameTail);
        public static Taken TakePops(string script) => Take(script, PopTail);

        static Taken Take(string script, Regex tail)
        {
            var taken = new Taken { Script = script ?? "" };
            if (taken.Script.IndexOf("Cut}", System.StringComparison.Ordinal) < 0) return taken;   // (nothing to do — the old scripts' path)

            var sb = new StringBuilder(taken.Script.Length);
            int cursor = 0;
            foreach (Match m in tail.Matches(taken.Script))
            {
                string family = m.Groups[1].Value, body = m.Groups[2].Value;
                // {BigMedia:Strike,Cut} strikes the logo called "Cut" — as it always did.
                if (family == "BigMedia" && body == "Strike" && !m.Groups[3].Success) continue;

                sb.Append(taken.Script, cursor, m.Index - cursor);
                int at = sb.Length;
                sb.Append('{').Append(family).Append(':').Append(body).Append('}');
                cursor = m.Index + m.Length;

                taken.CutAt.Add(at);
                if (m.Groups[3].Success)
                {
                    if (TakesPush(family)) taken.PushAt.Add(at);
                    else taken.Warnings.Add($"{{{family}:…,Push,Cut}}: \",Push\" only means something on an Image, a Video " +
                                            "or a BigImage (the picture keeps its own motion after the cut) — ignored.");
                }
            }
            if (cursor == 0) return taken;
            sb.Append(taken.Script, cursor, taken.Script.Length - cursor);
            taken.Script = sb.ToString();
            return taken;
        }

        /// <summary>
        /// For the stampers: the inside of a tag (no braces) split into the tag
        /// without its trailing words, and those words exactly as written
        /// (",Cut" or ",Push,Cut"). False for every tag that has none — the
        /// stamper then runs as it always did.
        /// </summary>
        public static bool SplitTail(string inner, out string bare, out string tailWords)
        {
            bare = inner;
            tailWords = "";
            if (string.IsNullOrEmpty(inner) || !inner.EndsWith("Cut", System.StringComparison.Ordinal)) return false;
            Match m = InnerTail.Match(inner);
            if (!m.Success) return false;
            if (m.Groups[1].Value == "BigMedia" && m.Groups[2].Value == "Strike" && !m.Groups[3].Success) return false;
            bare = m.Groups[1].Value + ":" + m.Groups[2].Value;
            tailWords = m.Groups[3].Value + m.Groups[4].Value;
            return true;
        }

        /// <summary>True when a whole tag ends in the keyword (any family that takes it).</summary>
        public static bool HasCut(string tag)
        {
            if (string.IsNullOrEmpty(tag)) return false;
            Match m = AnyTail.Match(tag);
            return m.Success && m.Index == 0 && m.Length == tag.Length &&
                   !(m.Groups[1].Value == "BigMedia" && m.Groups[2].Value == "Strike" && !m.Groups[3].Success);
        }

        // ---- What a picture does on its cut (one place for the rule) ---------------------

        /// <summary>
        /// Whether an {Image:} / {Video:} is there on its frame: the next item
        /// of a media run always is, so is one written ",Cut", and so is every
        /// one in a Video style whose media doesn't animate.
        /// </summary>
        public static bool MediaEntersOnCut(bool runItem, bool tagCut, VideoStyleProfile style) =>
            runItem || tagCut || !style.MediaAnimates;

        /// <summary>
        /// Whether a still picture may push in (its main-menu switch still
        /// decides): not after a plain ",Cut" — that one holds still, as
        /// Hand-drawn shows it — but after ",Push,Cut" it keeps Classic's push.
        /// </summary>
        public static bool PicturePushesIn(bool tagCut, bool keepsMotion, VideoStyleProfile style) =>
            style.MediaPushesIn && (!tagCut || keepsMotion);

        /// <summary>
        /// Whether a page goes down in page-down jumps instead of scrolling
        /// smoothly: in a style that scrolls in steps, and after a plain ",Cut".
        /// </summary>
        public static bool PageScrollsInSteps(bool tagCut, bool keepsMotion, VideoStyleProfile style) =>
            style.ScrollsInSteps || (tagCut && !keepsMotion);
    }
}
