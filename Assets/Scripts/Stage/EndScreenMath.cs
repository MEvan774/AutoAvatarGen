using System.Collections.Generic;
using UnityEngine;

namespace MugsTech.Stage
{
    /// <summary>
    /// The end screen's rules without the engine: <c>{EndScreen:15}</c> — a
    /// held closing layout with room for what YouTube lays over a video's last
    /// seconds (the next video, the subscribe button). Pure: no engine calls,
    /// no logging — the self-tests read it offline.
    ///
    /// When the voice has run to its end, whatever is still up ends and the
    /// layout is there on that frame: Mugs at his close stance on the left
    /// with the emotion he had, and on the right a short line over two EMPTY
    /// framed slots — one 16:9, one round. The slots hold nothing; the creator
    /// lays YouTube's elements over them in YouTube Studio. The take stays
    /// open for the tag's seconds and then ends as it always did (its 2 s
    /// tail, in which the music bed makes its fade).
    ///
    /// Geometry is in FRAME-NORMALISED coordinates: x 0..1 left to right,
    /// y 0..1 measured DOWN from the top edge (what YouTube Studio shows).
    /// </summary>
    public static class EndScreenMath
    {
        /// <summary>YouTube puts end screens on a video's last 5 to 20 seconds.</summary>
        public const float MinSeconds = 5f, MaxSeconds = 20f;

        // ---- The layout: the creator's pick from a sheet (2026-12-06, "(b) Close, one video") ----
        // Sizes are the YouTube ELEMENT each slot is for, on a 1920 x 1080 frame;
        // the slot is drawn FramePadPx larger all round, as a frame for it.
        // Show a sheet before changing any of them.

        /// <summary>Where Mugs stands: his close stance on the left (it always cuts).</summary>
        public const CharacterPosition Stance = CharacterPosition.CloseLeft;

        /// <summary>The one video element: 806 x 454 px (42 % of the width) at (859, 178).</summary>
        public static readonly Rect VideoElement = new Rect(859f / 1920f, 178f / 1080f, 806f / 1920f, 454f / 1080f);
        /// <summary>The round (subscribe) element: 298 px across at (1113, 666), centred under the video.</summary>
        public static readonly Rect RoundElement = new Rect(1113f / 1920f, 666f / 1080f, 298f / 1920f, 298f / 1080f);

        /// <summary>The line over the slots, in the chapter title's own type.</summary>
        public const string Line = "WATCH NEXT";
        /// <summary>Its capitals' top, as a share of the frame's height; it starts at the video element's left edge.</summary>
        public const float LineCapTop = 112f / 1080f;
        /// <summary>Its type size, px of a 1080-px-tall frame (the chapter title's).</summary>
        public const float LinePx = 44f;

        // ---- A slot's look (px of a 1080-px-tall frame) ----
        /// <summary>A slot is its element plus this much frame on every side.</summary>
        public const float FramePadPx = 10f;
        /// <summary>The frame's line, and the 16:9 slot's corner.</summary>
        public const float OutlinePx = 6f, CornerPx = 14f;
        /// <summary>How dark the inside of a slot is (black at this alpha over the backdrop).</summary>
        public const float ShadeAlpha = 0.34f;

        public const string KindVideo = "video", KindSubscribe = "subscribe";

        public struct Slot
        {
            public string Kind;
            /// <summary>The YouTube element's place, frame-normalised (what the result JSON reports).</summary>
            public Rect Element;
            /// <summary>True for the round slot.</summary>
            public bool Round;
        }

        /// <summary>The layout's slots, in the order they are reported.</summary>
        public static Slot[] Slots() => new[]
        {
            new Slot { Kind = KindVideo, Element = VideoElement, Round = false },
            new Slot { Kind = KindSubscribe, Element = RoundElement, Round = true },
        };

        /// <summary>A slot's drawn rect in frame px (x from the left, y DOWN from the top): its element plus the frame.</summary>
        public static Rect SlotRectPx(Rect element, float frameWidth, float frameHeight)
        {
            float pad = FramePadPx * frameHeight / 1080f;
            return new Rect(element.x * frameWidth - pad, element.y * frameHeight - pad,
                            element.width * frameWidth + 2f * pad, element.height * frameHeight + 2f * pad);
        }

        /// <summary>The tag's seconds as the take uses them: 5 to 20.</summary>
        public static float Clamp(float seconds, out bool clamped)
        {
            float c = Mathf.Clamp(seconds, MinSeconds, MaxSeconds);
            clamped = !Mathf.Approximately(c, seconds);
            return c;
        }

        /// <summary>
        /// How long the take is held open once the voice has ended: the end
        /// screen's seconds, then the tail every take has. With no end screen
        /// that is the tail alone — a take's length grows by exactly the tag's seconds.
        /// </summary>
        public static float HoldSeconds(float endScreenSeconds, float tailSeconds) =>
            Mathf.Max(0f, endScreenSeconds) + tailSeconds;

        /// <summary>
        /// The bed's "seconds since the last word" as its end fade must read
        /// them: the fade is made at the end of the end screen, so those
        /// seconds only start to count then. Unchanged when there is none.
        /// </summary>
        public static float SinceLastWordForFade(float sinceLastWord, float endScreenSeconds) =>
            sinceLastWord - Mathf.Max(0f, endScreenSeconds);
    }

    /// <summary>
    /// This take's end screen in seconds (0 = none), known as soon as the
    /// script is: the music bed is planned to cover it and the loudness
    /// measurement is built with it, and both of those start before any tag is
    /// parsed. Set by MediaPresentationSystem at the top of each take.
    /// </summary>
    public static class EndScreenPlan
    {
        public static float Seconds { get; private set; }
        public static void Set(float seconds) => Seconds = Mathf.Max(0f, seconds);
        public static void Reset() => Seconds = 0f;
    }

    /// <summary>This take's end screen, for the result JSON (stays after the scene).</summary>
    public static class EndScreenReport
    {
        public static bool Shown { get; private set; }
        /// <summary>Voice time at which it started (the voice's length).</summary>
        public static float Start { get; private set; }
        public static float Seconds { get; private set; }
        public static readonly List<EndScreenMath.Slot> Slots = new List<EndScreenMath.Slot>();

        public static void Reset()
        {
            Shown = false;
            Start = 0f;
            Seconds = 0f;
            Slots.Clear();
        }

        public static void Begin(float start, float seconds)
        {
            Shown = true;
            Start = start;
            Seconds = seconds;
            Slots.Clear();
            Slots.AddRange(EndScreenMath.Slots());
        }
    }
}
