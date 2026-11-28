using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

namespace MugsTech.Style
{
    /// <summary>
    /// A Video style's own font for card text, built from a font FILE
    /// (.ttf / .otf) the creator points at (Settings ▸ Hand-drawn style ▸
    /// Font). The cards' own fonts stay behind it as fallbacks, so a glyph the
    /// file lacks — the Versus signs ≠ ≈ → ×, a currency sign — still renders.
    ///
    /// Built when the recording scene loads, before the recorder starts, with
    /// the common glyphs baked up front like the cards' heavy face
    /// (CardTypography): a glyph first met mid-take would rasterise on that frame.
    /// </summary>
    public static class VideoStyleFont
    {
        static string s_Path;
        static TMP_FontAsset s_Asset;

        const string PrewarmCharacters =
            " !\"#$%&'()*+,-./0123456789:;<=>?@ABCDEFGHIJKLMNOPQRSTUVWXYZ[\\]^_`" +
            "abcdefghijklmnopqrstuvwxyz{|}~€£¥¢°±×÷–—‘’“”…‰•≠≈→";

        /// <summary>
        /// The font asset for <paramref name="fontFile"/>, or null when it is
        /// empty, missing or unreadable (one warning; the cards keep their own
        /// font). The same file is built once and reused.
        /// </summary>
        public static TMP_FontAsset For(string fontFile)
        {
            if (string.IsNullOrWhiteSpace(fontFile)) return null;
            string path = fontFile.Trim();
            if (s_Asset != null && s_Path == path) return s_Asset;

            if (!File.Exists(path))
            {
                Debug.LogWarning($"[Style] The style's font file '{path}' does not exist — the cards keep their own font.");
                return null;
            }

            TMP_FontAsset asset = null;
            try
            {
                asset = TMP_FontAsset.CreateFontAsset(path, 0, 90, 9, GlyphRenderMode.SDFAA, 1024, 1024);
            }
            catch (System.Exception e)
            {
                Debug.LogWarning($"[Style] Could not build a font from '{path}': {e.Message}");
            }
            if (asset == null)
            {
                Debug.LogWarning($"[Style] '{path}' is not a font this build can read — the cards keep their own font.");
                return null;
            }

            asset.name = Path.GetFileNameWithoutExtension(path) + " SDF (video style)";
            asset.hideFlags = HideFlags.DontUnloadUnusedAsset;

            // One hand, one weight: the font is its own typeface for every weight
            // and for italic. TMP looks a BOLD (or italic) character up in the
            // weight table's typeface and, finding none there, in the FALLBACKS —
            // before the font's own regular glyphs. With the cards' fonts as
            // fallbacks every bold label, value and title therefore came out in
            // Inter and only the regular lines in the style's font (the
            // 2026-11-28 take). Listed as its own bold, it is found first; a glyph
            // it really lacks still goes on to the fallbacks.
            TMP_FontWeightPair[] weights = asset.fontWeightTable;
            if (weights != null)
                for (int i = 0; i < weights.Length; i++)
                {
                    weights[i].regularTypeface = asset;
                    weights[i].italicTypeface = asset;
                }

            asset.fallbackFontAssetTable = Fallbacks();
            asset.TryAddCharacters(PrewarmCharacters, out string missing);
            if (!string.IsNullOrEmpty(missing))
                Debug.Log($"[Style] The style's font has no glyph for \"{missing}\" — those come from the cards' own font.");

            s_Path = path;
            s_Asset = asset;
            return asset;
        }

        /// <summary>The cards' own faces, heaviest first: what a glyph missing from the style's font is drawn in.</summary>
        public static List<TMP_FontAsset> Fallbacks()
        {
            var list = new List<TMP_FontAsset>();
            foreach (TMP_FontAsset f in new[] { CardTypography.InterExtraBold, ContentCardUIBuilder.InterBold, ContentCardUIBuilder.InterRegular })
                if (f != null && !list.Contains(f)) list.Add(f);
            return list;
        }
    }
}
