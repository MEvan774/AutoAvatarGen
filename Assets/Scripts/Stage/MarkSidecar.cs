using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace MugsTech.Stage
{
    /// <summary>
    /// The marks of one picture: a small file written by whatever made the
    /// picture (the capture tool; by hand for the lab), read before the take.
    /// The engine never finds text in a picture — a {Mark:"phrase"} on a
    /// screenshot highlights the rectangles this file gives for that phrase,
    /// or nothing. Pure (its own reader: JsonUtility can't hold a list of
    /// lists, and the self-tests run with no engine).
    ///
    ///   <c>&lt;picture's file name without extension&gt;.marks.json</c>, beside the picture:
    ///   {
    ///     "version": 1,
    ///     "image": { "width": 1440, "height": 3120 },
    ///     "marks": [
    ///       { "text": "The target was forty percent of device buyers.",
    ///         "rects": [[96, 1410, 1180, 44], [96, 1458, 620, 44]] }
    ///     ]
    ///   }
    ///
    /// <c>rects</c>: [x, y, width, height] in the picture's own pixels, from
    /// its top-left, one per line of text the phrase runs over. <c>image</c>
    /// is the size they were measured on; a picture of another size scales
    /// them. Nothing mistakes the file for media: every lookup — the player's,
    /// generate_media_library.py's, media_check.py's — goes by the picture
    /// extensions.
    /// </summary>
    public sealed class MarkSidecar
    {
        public const int KnownVersion = 1;
        public const string Suffix = ".marks.json";
        /// <summary>A picture takes at most this many marks in one showing.</summary>
        public const int MaxMarksShown = 5;
        /// <summary>A mark over pixels darker than this on average (0–1) is on a dark page.</summary>
        public const float DarkBelow = 0.45f;

        public sealed class Mark
        {
            /// <summary>The words, as the file has them.</summary>
            public string Text;
            /// <summary>The same, as phrases are compared (<see cref="Normalise"/>).</summary>
            public string Key;
            /// <summary>One per line of text: x, y from the TOP-left, in the pixels the file was measured on.</summary>
            public Rect[] Rects;
            /// <summary>The picture is dark under it (measured before the take; false until then).</summary>
            public bool Dark;
        }

        public int Width { get; private set; }
        public int Height { get; private set; }
        public List<Mark> Marks { get; } = new List<Mark>();

        /// <summary>Where a picture's sidecar is: the same folder, the same name, <see cref="Suffix"/> for its extension.</summary>
        public static string PathFor(string picturePath)
        {
            if (string.IsNullOrEmpty(picturePath)) return null;
            string dir = System.IO.Path.GetDirectoryName(picturePath) ?? "";
            return System.IO.Path.Combine(dir, System.IO.Path.GetFileNameWithoutExtension(picturePath) + Suffix);
        }

        // ---- Phrases ------------------------------------------------------------------

        /// <summary>
        /// A phrase as it is compared: without case, runs of spaces (of any
        /// kind) as one space, curly quotes as straight ones, no space at
        /// either end.
        /// </summary>
        public static string Normalise(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new StringBuilder(s.Length);
            bool space = false;
            foreach (char raw in s)
            {
                char c = raw;
                if (char.IsWhiteSpace(c) || c == ' ' || c == ' ' || c == ' ') { space = sb.Length > 0; continue; }
                switch (c)
                {
                    case '‘': case '’': case '‚': case '‛': case '′': c = '\''; break;
                    case '“': case '”': case '„': case '‟': case '″': c = '"'; break;
                }
                if (space) { sb.Append(' '); space = false; }
                sb.Append(char.ToLowerInvariant(c));
            }
            return sb.ToString();
        }

        /// <summary>The first mark whose text contains <paramref name="phrase"/> (compared by <see cref="Normalise"/>), or -1.</summary>
        public int Find(string phrase)
        {
            string key = Normalise(phrase);
            if (key.Length == 0) return -1;
            for (int i = 0; i < Marks.Count; i++)
                if (Marks[i].Key.IndexOf(key, System.StringComparison.Ordinal) >= 0) return i;
            return -1;
        }

        // ---- Geometry -----------------------------------------------------------------

        /// <summary>A mark's rectangles in the pixels of the picture as it was LOADED (the file's own size scales to it).</summary>
        public Rect[] RectsOn(int mark, float imageWidth, float imageHeight)
        {
            if (mark < 0 || mark >= Marks.Count) return new Rect[0];
            float sx = Width > 0 ? imageWidth / Width : 1f, sy = Height > 0 ? imageHeight / Height : 1f;
            Rect[] src = Marks[mark].Rects;
            var scaled = new Rect[src.Length];
            for (int i = 0; i < src.Length; i++)
                scaled[i] = new Rect(src[i].x * sx, src[i].y * sy, src[i].width * sx, src[i].height * sy);
            return scaled;
        }

        /// <summary>The row halfway down a mark's lines (pixels from the top of the loaded picture): where the page aims.</summary>
        public static float CentreY(Rect[] rects)
        {
            if (rects == null || rects.Length == 0) return 0f;
            float top = float.MaxValue, bottom = float.MinValue;
            foreach (Rect r in rects) { top = Mathf.Min(top, r.yMin); bottom = Mathf.Max(bottom, r.yMax); }
            return 0.5f * (top + bottom);
        }

        /// <summary>
        /// How bright the picture is under a mark, 0–1 (Rec. 709 luma, every
        /// second pixel). <paramref name="pixels"/> in Unity's order — rows
        /// from the BOTTOM; <paramref name="rects"/> from the top-left, in
        /// those pixels. 1 when nothing of it is inside the picture.
        /// </summary>
        public static float Brightness(Color32[] pixels, int width, int height, Rect[] rects)
        {
            if (pixels == null || rects == null || width <= 0 || height <= 0 || pixels.Length < width * height) return 1f;
            double sum = 0; long count = 0;
            foreach (Rect r in rects)
            {
                int x0 = Mathf.Clamp(Mathf.FloorToInt(r.xMin), 0, width), x1 = Mathf.Clamp(Mathf.CeilToInt(r.xMax), 0, width);
                int y0 = Mathf.Clamp(Mathf.FloorToInt(r.yMin), 0, height), y1 = Mathf.Clamp(Mathf.CeilToInt(r.yMax), 0, height);
                for (int y = y0; y < y1; y += 2)
                {
                    int row = (height - 1 - y) * width;
                    for (int x = x0; x < x1; x += 2)
                    {
                        Color32 c = pixels[row + x];
                        sum += (0.2126 * c.r + 0.7152 * c.g + 0.0722 * c.b) / 255.0;
                        count++;
                    }
                }
            }
            return count > 0 ? (float)(sum / count) : 1f;
        }

        // ---- Reading ------------------------------------------------------------------

        /// <summary>
        /// The sidecar in <paramref name="json"/>, or null with
        /// <paramref name="problem"/> saying why (the caller logs ONE warning
        /// and the picture has no marks).
        /// </summary>
        public static MarkSidecar Parse(string json, out string problem)
        {
            problem = null;
            object root;
            try { root = new Reader(json ?? "").ReadDocument(); }
            catch (System.FormatException e) { problem = e.Message; return null; }

            if (!(root is Dictionary<string, object> doc)) { problem = "it isn't a JSON object"; return null; }
            if (!doc.TryGetValue("version", out object v) || !(v is double version)) { problem = "it has no \"version\" number"; return null; }
            if ((int)version != KnownVersion) { problem = $"its version is {version.ToString(CultureInfo.InvariantCulture)}; this build reads version {KnownVersion}"; return null; }

            var side = new MarkSidecar();
            if (!doc.TryGetValue("image", out object im) || !(im is Dictionary<string, object> image) ||
                !Number(image, "width", out double w) || !Number(image, "height", out double h) || w < 1 || h < 1)
            { problem = "it has no \"image\": { \"width\", \"height\" } (the size its rectangles were measured on)"; return null; }
            side.Width = (int)w;
            side.Height = (int)h;

            if (!doc.TryGetValue("marks", out object m) || !(m is List<object> marks)) { problem = "it has no \"marks\" list"; return null; }
            for (int i = 0; i < marks.Count; i++)
            {
                if (!(marks[i] is Dictionary<string, object> entry)) { problem = $"mark {i + 1} isn't an object"; return null; }
                if (!entry.TryGetValue("text", out object t) || !(t is string text) || Normalise(text).Length == 0)
                { problem = $"mark {i + 1} has no \"text\""; return null; }
                if (!entry.TryGetValue("rects", out object r) || !(r is List<object> rects) || rects.Count == 0)
                { problem = $"mark {i + 1} (\"{Short(text)}\") has no \"rects\""; return null; }

                var list = new Rect[rects.Count];
                for (int k = 0; k < rects.Count; k++)
                {
                    if (!(rects[k] is List<object> four) || four.Count != 4 ||
                        !(four[0] is double x) || !(four[1] is double y) || !(four[2] is double rw) || !(four[3] is double rh) || rw <= 0 || rh <= 0)
                    { problem = $"mark {i + 1} (\"{Short(text)}\"): rectangle {k + 1} isn't [x, y, width, height] with a width and a height"; return null; }
                    list[k] = new Rect((float)x, (float)y, (float)rw, (float)rh);
                }
                side.Marks.Add(new Mark { Text = text, Key = Normalise(text), Rects = list });
            }
            return side;
        }

        static bool Number(Dictionary<string, object> obj, string key, out double value)
        {
            value = 0;
            if (!obj.TryGetValue(key, out object o) || !(o is double d)) return false;
            value = d;
            return true;
        }

        static string Short(string s) => s.Length <= 32 ? s : s.Substring(0, 29) + "…";

        // A JSON reader for this one file: objects, lists, strings, numbers,
        // true / false / null. Numbers come back as double.
        sealed class Reader
        {
            readonly string s;
            int i;
            public Reader(string text) { s = text; }

            public object ReadDocument()
            {
                object value = ReadValue();
                SkipSpace();
                if (i < s.Length) throw Bad("there is text after the closing brace");
                return value;
            }

            System.FormatException Bad(string what) => new System.FormatException($"{what} (character {i + 1})");

            void SkipSpace() { while (i < s.Length && (char.IsWhiteSpace(s[i]) || s[i] == '﻿')) i++; }

            object ReadValue()
            {
                SkipSpace();
                if (i >= s.Length) throw Bad("the file ends too soon");
                char c = s[i];
                if (c == '{') return ReadObject();
                if (c == '[') return ReadList();
                if (c == '"') return ReadString();
                if (c == '-' || (c >= '0' && c <= '9')) return ReadNumber();
                if (Take("true")) return true;
                if (Take("false")) return false;
                if (Take("null")) return null;
                throw Bad($"'{c}' isn't the start of a value");
            }

            bool Take(string word)
            {
                if (string.CompareOrdinal(s, i, word, 0, word.Length) != 0) return false;
                i += word.Length;
                return true;
            }

            Dictionary<string, object> ReadObject()
            {
                var obj = new Dictionary<string, object>();
                i++;                                     // {
                SkipSpace();
                if (i < s.Length && s[i] == '}') { i++; return obj; }
                while (true)
                {
                    SkipSpace();
                    if (i >= s.Length || s[i] != '"') throw Bad("a name in quotes is expected");
                    string key = ReadString();
                    SkipSpace();
                    if (i >= s.Length || s[i] != ':') throw Bad("a ':' is expected after a name");
                    i++;
                    obj[key] = ReadValue();
                    SkipSpace();
                    if (i < s.Length && s[i] == ',') { i++; continue; }
                    if (i < s.Length && s[i] == '}') { i++; return obj; }
                    throw Bad("a ',' or a '}' is expected");
                }
            }

            List<object> ReadList()
            {
                var list = new List<object>();
                i++;                                     // [
                SkipSpace();
                if (i < s.Length && s[i] == ']') { i++; return list; }
                while (true)
                {
                    list.Add(ReadValue());
                    SkipSpace();
                    if (i < s.Length && s[i] == ',') { i++; continue; }
                    if (i < s.Length && s[i] == ']') { i++; return list; }
                    throw Bad("a ',' or a ']' is expected");
                }
            }

            string ReadString()
            {
                var sb = new StringBuilder();
                i++;                                     // "
                while (true)
                {
                    if (i >= s.Length) throw Bad("a string is never closed");
                    char c = s[i++];
                    if (c == '"') return sb.ToString();
                    if (c != '\\') { sb.Append(c); continue; }
                    if (i >= s.Length) throw Bad("a string is never closed");
                    char e = s[i++];
                    switch (e)
                    {
                        case '"': sb.Append('"'); break;
                        case '\\': sb.Append('\\'); break;
                        case '/': sb.Append('/'); break;
                        case 'b': sb.Append('\b'); break;
                        case 'f': sb.Append('\f'); break;
                        case 'n': sb.Append('\n'); break;
                        case 'r': sb.Append('\r'); break;
                        case 't': sb.Append('\t'); break;
                        case 'u':
                            if (i + 4 > s.Length || !int.TryParse(s.Substring(i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int code))
                                throw Bad("a \\u escape needs four hex digits");
                            sb.Append((char)code);
                            i += 4;
                            break;
                        default: throw Bad($"'\\{e}' isn't an escape");
                    }
                }
            }

            object ReadNumber()
            {
                int start = i;
                while (i < s.Length && "+-0123456789.eE".IndexOf(s[i]) >= 0) i++;
                if (!double.TryParse(s.Substring(start, i - start), NumberStyles.Float, CultureInfo.InvariantCulture, out double d))
                    throw Bad("that isn't a number");
                return d;
            }
        }
    }

    /// <summary>
    /// How a mark on a picture is drawn — the creator's pick from the look
    /// sheet (2026-12-04): on a light page a filled highlighter band; on a
    /// dark one the band at half strength with an underline. The colour is
    /// CardLook.Highlight's, and its alpha is the highlighter's strength
    /// (the Document card's: 80 %). Pure numbers.
    ///
    /// LIGHT: the band MULTIPLIES the picture (Shaders/UIMultiply) — white
    /// paper takes the colour, black letters stay black. Laid over, as the UI
    /// ordinarily blends, the words under it go pale.
    /// DARK: a multiplying band is invisible there, so it is laid over. The
    /// sheet was composed in gamma space and the project blends in linear
    /// space, where a light colour laid over a dark one comes out far
    /// lighter than the same number on the sheet: <see cref="DarkBandAlpha"/>
    /// gives the alpha that makes the sheet's band.
    /// Light or dark is decided PER MARK, from the picture under it
    /// (<see cref="MarkSidecar.Brightness"/>, before the take): a white page
    /// can carry a dark headline bar.
    /// </summary>
    public static class PictureMarkLook
    {
        /// <summary>On a dark page the band was shown at this share of the highlighter's own strength (22.5 % of the frame's colour, on the sheet)…</summary>
        public const float DarkBandShare = 0.28125f;
        /// <summary>…with a line under each line of text this thick (px of a 1080-px-tall frame)…</summary>
        public const float UnderlinePx = 5f;
        /// <summary>…and this strong.</summary>
        public const float UnderlineAlpha = 0.95f;
        /// <summary>A band's corner (px).</summary>
        public const int CornerPx = 4;

        /// <summary>sRGB → linear (the engine's own conversion is not pure).</summary>
        public static float GammaToLinear(float v) =>
            v <= 0.04045f ? v / 12.92f : Mathf.Pow((v + 0.055f) / 1.055f, 2.4f);

        /// <summary>
        /// The alpha of the band laid over a dark page:
        /// <paramref name="highlighterAlpha"/> × <see cref="DarkBandShare"/>
        /// × <paramref name="strength"/> as the sheet shows it — and, in a
        /// project that blends in linear space, the alpha that gives that
        /// same band over black.
        /// </summary>
        public static float DarkBandAlpha(float highlighterAlpha, float strength, bool linearBlending)
        {
            float onSheet = Mathf.Clamp01(highlighterAlpha * DarkBandShare * strength);
            return linearBlending ? GammaToLinear(onSheet) : onSheet;
        }
    }

    /// <summary>The picture marks of this take, for the result JSON (stays after the scene; reset when a take begins).</summary>
    public static class PictureMarkLog
    {
        public sealed class Entry
        {
            /// <summary>Voice seconds when the tag fired.</summary>
            public float Time;
            public string Phrase;
            public string Picture;
            /// <summary>How long the highlight waited for its lines to be in view (0: on its word).</summary>
            public float WaitedSeconds;
            /// <summary>True while it is still waiting.</summary>
            public bool Waiting;
            /// <summary>True once it was drawn (false: its picture went first).</summary>
            public bool Shown;
        }

        static readonly List<Entry> entries = new List<Entry>();
        public static IReadOnlyList<Entry> Entries => entries;

        public static void Reset() => entries.Clear();

        public static Entry Add(float time, string phrase, string picture)
        {
            var e = new Entry { Time = time, Phrase = phrase, Picture = picture };
            entries.Add(e);
            return e;
        }
    }
}
