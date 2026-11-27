using System.Collections.Generic;
using System.IO;

namespace MugsTech.Style
{
    /// <summary>
    /// A Video style's own presenter: a folder with one image per emotion
    /// name (<c>Neutral.png</c>, <c>Smirk.png</c>, … — the same names the
    /// script fires, any case, .png / .jpg / .jpeg).
    ///
    /// The rules, in one pure place:
    ///   - no folder, a folder that isn't there, or one with no images: the
    ///     current presenter is used;
    ///   - a folder without a Neutral image can't be used either (Neutral is
    ///     what a missing emotion falls back to);
    ///   - an emotion the folder has no image for shows the folder's Neutral
    ///     and is listed in <see cref="Plan.Missing"/> (one warning names them);
    ///   - an image whose name is not one of the current emotions is taken
    ///     too: it becomes an emotion a script can fire.
    /// </summary>
    public static class StylePresenter
    {
        static readonly string[] Extensions = { ".png", ".jpg", ".jpeg" };

        public sealed class Plan
        {
            /// <summary>True when the folder's images replace the presenter.</summary>
            public bool Used;
            /// <summary>Why not, when it isn't.</summary>
            public string Why;
            public string Folder;
            public string NeutralFile;
            /// <summary>Emotion name → image file (a missing emotion points at the Neutral file).</summary>
            public Dictionary<string, string> Images = new Dictionary<string, string>(System.StringComparer.Ordinal);
            /// <summary>Emotions of the current presenter the folder has no image for, in order.</summary>
            public List<string> Missing = new List<string>();
            /// <summary>Emotions that got an image of their own.</summary>
            public int OwnImages;
        }

        public static Plan NotUsed(string folder, string why) => new Plan { Used = false, Why = why, Folder = folder };

        /// <summary>
        /// What the presenter is made of. <paramref name="files"/>: the
        /// folder's files (null when it doesn't exist);
        /// <paramref name="emotions"/>: the names the current presenter has.
        /// </summary>
        public static Plan Resolve(string folder, IEnumerable<string> files, IEnumerable<string> emotions)
        {
            if (string.IsNullOrWhiteSpace(folder)) return NotUsed(folder, "no presenter folder is set");
            if (files == null) return NotUsed(folder, "the presenter folder does not exist");

            // Image files by name, any case. Two files for one name (Smirk.png + smirk.jpg): the first in name order.
            var byName = new SortedDictionary<string, string>(System.StringComparer.OrdinalIgnoreCase);
            var sorted = new List<string>(files);
            sorted.Sort(System.StringComparer.Ordinal);
            foreach (string file in sorted)
            {
                if (string.IsNullOrEmpty(file)) continue;
                string ext = Path.GetExtension(file).ToLowerInvariant();
                if (System.Array.IndexOf(Extensions, ext) < 0) continue;
                string name = Path.GetFileNameWithoutExtension(file);
                if (name.Length > 0 && !byName.ContainsKey(name)) byName[name] = file;
            }
            if (byName.Count == 0) return NotUsed(folder, "the presenter folder holds no images");
            if (!byName.TryGetValue("Neutral", out string neutral))
                return NotUsed(folder, "the presenter folder has no Neutral image (a missing emotion falls back to it)");

            var plan = new Plan { Used = true, Folder = folder, NeutralFile = neutral };
            var taken = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase);

            // The current presenter's emotions, under their own spelling.
            if (emotions != null)
                foreach (string emotion in emotions)
                {
                    if (string.IsNullOrEmpty(emotion) || plan.Images.ContainsKey(emotion)) continue;
                    if (byName.TryGetValue(emotion, out string file))
                    {
                        plan.Images[emotion] = file;
                        plan.OwnImages++;
                        taken.Add(emotion);
                    }
                    else
                    {
                        plan.Images[emotion] = neutral;
                        plan.Missing.Add(emotion);
                    }
                }

            // Images for names he doesn't have yet: new emotions, named as the file is.
            foreach (var kv in byName)
            {
                if (taken.Contains(kv.Key) || plan.Images.ContainsKey(kv.Key)) continue;
                plan.Images[kv.Key] = kv.Value;
                plan.OwnImages++;
            }
            if (!plan.Images.ContainsKey("Neutral")) { plan.Images["Neutral"] = neutral; }
            return plan;
        }
    }
}
