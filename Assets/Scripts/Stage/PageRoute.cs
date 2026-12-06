using System.Collections.Generic;
using UnityEngine;

namespace MugsTech.Stage
{
    /// <summary>
    /// A scrolling page that has marks written for it does not run from its
    /// top to its bottom on its own clock: it travels a route — its top, then
    /// each mark in order — and rests after the last one. Pure.
    ///
    /// Positions are scroll positions in SLOT HEIGHTS down from where the page
    /// starts (0 … travel), the unit every scroll in
    /// <see cref="MediaMotionMath"/> uses; times are seconds after the page
    /// appeared.
    ///
    /// The rules (the brief's, 2026-12-04):
    ///   it has arrived at a mark <see cref="LeadSeconds"/> before the mark's
    ///   word (or earlier);
    ///   it never moves faster than <see cref="MaxPerSecond"/> — twice the
    ///   page's calm rate; a mark too far to reach in time at that speed makes
    ///   it LEAVE EARLIER (the stop before it is reached earlier, and so on
    ///   back to the top), and what still can't be reached in time is reached
    ///   late (<see cref="Leg.LateSeconds"/>) — it never jumps;
    ///   with time to spare it goes at the calm rate and leaves as late as
    ///   that allows, so the page rests while the line it just marked is read.
    /// Every leg eases up to its speed and down again, like the article's own
    /// scroll (<see cref="MediaMotionMath.ArticleScrollProgress"/>).
    /// </summary>
    public sealed class PageRoute
    {
        /// <summary>The page is at a mark this long before the mark's word.</summary>
        public const float LeadSeconds = 0.3f;
        /// <summary>The page's calm rate, in slot heights a second (the article's own).</summary>
        public const float CalmPerSecond = MediaMotionMath.HeldScrollPerSecond;
        /// <summary>It never travels faster than this.</summary>
        public const float MaxPerSecond = 2f * CalmPerSecond;
        /// <summary>A leg takes this long to reach its speed, and as long to stop.</summary>
        public const float RampSeconds = MediaMotionMath.ArticleScrollRampSeconds;
        /// <summary>With time to spare, the page rests on its top this long first (the article's own rest).</summary>
        public const float TopRestSeconds = MediaMotionMath.ArticleTopHoldSeconds;
        /// <summary>…and this long on a mark after its word, before it moves on.</summary>
        public const float DwellSeconds = 0.6f;
        /// <summary>Two stops nearer than this are one (a tenth of a pixel).</summary>
        public const float SameStop = 1e-4f;

        // ---- The route's clock ----------------------------------------------------------
        //
        // The marks fire on the voice's clock, so the route keeps to it — but
        // never READS the page's place off it: an AudioSource's time moves in
        // audio-buffer steps (about 21 ms), not in frames, and on the first
        // take the page went down in steps of 2 to 7 px a frame instead of an
        // even 4.3 (measured on the frames, 2026-12-04). The route's clock
        // runs on the frames and only leans toward the voice.

        /// <summary>The route's clock closes this share of its gap to the voice's a second…</summary>
        public const float FollowPerSecond = 1f;
        /// <summary>…by running at most this much faster or slower than the frames.</summary>
        public const float FollowMost = 0.2f;

        /// <summary>
        /// The route's clock one frame on: <paramref name="dt"/> later, leaning
        /// toward <paramref name="voiceElapsed"/> — the voice's seconds since
        /// the page appeared (NaN: no voice is running, the frames alone).
        /// </summary>
        public static float FollowVoice(float clock, float dt, float voiceElapsed)
        {
            dt = Mathf.Max(0f, dt);
            if (float.IsNaN(voiceElapsed)) return clock + dt;
            return clock + dt * (1f + Mathf.Clamp(FollowPerSecond * (voiceElapsed - clock), -FollowMost, FollowMost));
        }

        /// <summary>One mark of the route: when its word is spoken, and where the page stops for it.</summary>
        public struct Stop
        {
            public float Time;
            public float Offset;
        }

        /// <summary>One stretch of travel.</summary>
        public struct Leg
        {
            public float Depart, Arrive;
            public float From, To;
            /// <summary>Its top speed (slot heights a second).</summary>
            public float Peak;
            /// <summary>The word it travels for.</summary>
            public float WordTime;
            /// <summary>How long after <see cref="LeadSeconds"/> before its word it arrives (0: in time).</summary>
            public float LateSeconds;
        }

        readonly List<Leg> legs = new List<Leg>();

        public IReadOnlyList<Leg> Legs => legs;
        /// <summary>How far the page can go, in slot heights.</summary>
        public float Travel { get; private set; }
        /// <summary>When the last leg has arrived (0 when the page never has to move).</summary>
        public float EndTime => legs.Count > 0 ? legs[legs.Count - 1].Arrive : 0f;
        /// <summary>Where the page rests after its last mark.</summary>
        public float EndOffset => legs.Count > 0 ? legs[legs.Count - 1].To : 0f;
        /// <summary>The most any leg is late (0: every mark is reached in time).</summary>
        public float WorstLate
        {
            get
            {
                float worst = 0f;
                foreach (Leg l in legs) worst = Mathf.Max(worst, l.LateSeconds);
                return worst;
            }
        }

        /// <summary>How long a leg of <paramref name="distance"/> takes at top speed <paramref name="peak"/> (ramps included).</summary>
        public static float Duration(float distance, float peak)
        {
            distance = Mathf.Abs(distance);
            if (distance <= 0f || peak <= 0f) return 0f;
            // Too short to reach its speed: a triangle of speed, not a trapezoid.
            if (distance < peak * RampSeconds) return 2f * Mathf.Sqrt(distance * RampSeconds / peak);
            return distance / peak + RampSeconds;
        }

        /// <summary>
        /// The route for a page that can travel <paramref name="travelFrames"/>
        /// and has these marks written for it, in the order they are spoken.
        /// </summary>
        public static PageRoute Plan(float travelFrames, IList<Stop> stops)
        {
            var route = new PageRoute { Travel = Mathf.Max(0f, travelFrames) };
            int n = stops != null ? stops.Count : 0;
            if (n == 0 || route.Travel <= 0f) return route;

            var at = new float[n + 1];      // at[0]: the top
            var word = new float[n + 1];
            for (int i = 1; i <= n; i++)
            {
                at[i] = Mathf.Clamp(stops[i - 1].Offset, 0f, route.Travel);
                word[i] = stops[i - 1].Time;
            }

            // Backwards: the latest each stop may be reached and still leave
            // time to reach the next one at top speed.
            var latest = new float[n + 2];
            latest[n] = word[n] - LeadSeconds;
            for (int i = n - 1; i >= 1; i--)
                latest[i] = Mathf.Min(word[i] - LeadSeconds, latest[i + 1] - Duration(at[i + 1] - at[i], MaxPerSecond));

            // Forwards: each leg as calm and as late as that leaves room for.
            float here = 0f, arrived = 0f;
            for (int i = 1; i <= n; i++)
            {
                float distance = Mathf.Abs(at[i] - here);
                if (distance <= SameStop) continue;      // already there

                float soonest = arrived;                                              // it can't leave before it has arrived
                float rested = Mathf.Max(soonest, i == 1 ? TopRestSeconds : word[i - 1] + DwellSeconds);
                float deadline = latest[i];

                float peak, depart;
                if (deadline - rested >= Duration(distance, CalmPerSecond))
                {
                    peak = CalmPerSecond;
                    depart = deadline - Duration(distance, CalmPerSecond);
                }
                else if (deadline - rested >= Duration(distance, MaxPerSecond))
                {
                    peak = PeakFor(distance, deadline - rested);
                    depart = rested;
                }
                else
                {
                    peak = MaxPerSecond;
                    depart = Mathf.Max(soonest, deadline - Duration(distance, MaxPerSecond));
                }

                float arrive = depart + Duration(distance, peak);
                route.legs.Add(new Leg
                {
                    Depart = depart, Arrive = arrive, From = here, To = at[i], Peak = peak, WordTime = word[i],
                    LateSeconds = Mathf.Max(0f, arrive - (word[i] - LeadSeconds)),
                });
                here = at[i];
                arrived = arrive;
            }
            return route;
        }

        // The top speed, between calm and the most, at which the leg takes exactly `seconds`.
        static float PeakFor(float distance, float seconds)
        {
            float lo = CalmPerSecond, hi = MaxPerSecond;     // Duration falls as the speed rises
            for (int k = 0; k < 24; k++)
            {
                float mid = 0.5f * (lo + hi);
                if (Duration(distance, mid) > seconds) lo = mid; else hi = mid;
            }
            return hi;
        }

        /// <summary>Where the page is <paramref name="t"/> s after it appeared (slot heights down from its start).</summary>
        public float Position(float t) => PositionAt(t, paged: false);

        /// <summary>
        /// The same route in page-down jumps (a picture written ",Cut", a Video
        /// style without motion): every leg held on
        /// <see cref="MediaMotionMath.PageDownSteps"/> equal stops, each jump
        /// halfway through the stretch the smooth leg spends on it — so the
        /// page is at each mark no later than the smooth route is.
        /// </summary>
        public float PositionPaged(float t) => PositionAt(t, paged: true);

        float PositionAt(float t, bool paged)
        {
            float here = 0f;
            foreach (Leg l in legs)
            {
                if (t <= l.Depart) return here;
                if (t < l.Arrive)
                {
                    float x = LegProgress(t - l.Depart, Mathf.Abs(l.To - l.From), l.Peak);
                    if (paged) x = MediaMotionMath.PageDownProgress(x, Mathf.Abs(l.To - l.From));
                    return Mathf.Lerp(l.From, l.To, x);
                }
                here = l.To;
            }
            return here;
        }

        /// <summary>True while the page still has travelling to do after <paramref name="t"/>.</summary>
        public bool TravelsAfter(float t) => legs.Count > 0 && t < EndTime;

        // How much of a leg is done `tau` s after it left: a trapezoid of speed
        // (up over the ramp, steady, down over the ramp), or a triangle when
        // the leg is too short to reach its speed.
        static float LegProgress(float tau, float distance, float peak)
        {
            if (distance <= 0f || peak <= 0f) return 1f;
            if (tau <= 0f) return 0f;
            float each = RampSeconds, top = peak;
            if (distance < peak * RampSeconds)
            {
                each = Mathf.Sqrt(distance * RampSeconds / peak);
                top = peak * each / RampSeconds;
            }
            float steady = Mathf.Max(0f, (distance - top * each) / top);
            float total = 2f * each + steady;
            if (tau >= total) return 1f;

            float done;
            if (tau < each) done = 0.5f * top * tau * tau / each;
            else if (tau < each + steady) done = 0.5f * top * each + top * (tau - each);
            else
            {
                float left = total - tau;
                done = distance - 0.5f * top * left * left / each;
            }
            return Mathf.Clamp01(done / distance);
        }

        /// <summary>One line for the take's log: every stop, when it is reached, and what is late.</summary>
        public string Describe(float slotHeightPx)
        {
            if (legs.Count == 0) return "the page stays where it is";
            var sb = new System.Text.StringBuilder();
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            for (int i = 0; i < legs.Count; i++)
            {
                Leg l = legs[i];
                if (i > 0) sb.Append("; ");
                sb.Append((l.From * slotHeightPx).ToString("F0", inv)).Append(" → ").Append((l.To * slotHeightPx).ToString("F0", inv))
                  .Append(" px, ").Append(l.Depart.ToString("F2", inv)).Append("–").Append(l.Arrive.ToString("F2", inv)).Append(" s at ")
                  .Append((l.Peak * slotHeightPx).ToString("F0", inv)).Append(" px/s");
                if (l.Arrive > l.WordTime + 0.005f)
                    sb.Append(" (there ").Append((l.Arrive - l.WordTime).ToString("F2", inv)).Append(" s AFTER its word)");
                else if (l.LateSeconds > 0.005f)
                    sb.Append(" (only ").Append((l.WordTime - l.Arrive).ToString("F2", inv)).Append(" s before its word)");
            }
            return sb.ToString();
        }
    }
}
