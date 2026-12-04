using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using MugsTech.Stage;
using MugsTech.Style;
using MugsTech.Tts;
using UnityEngine;

// ============================================================================
// Self-tests for the stances — more places for Mugs to stand.
//
//   {Position:CloseLeft} / {Position:CloseRight}   the side layout, shot closer:
//                                                   1.6×, his feet under the frame
//   {Position:CloseCenter}                         the solo close-up: Center's layout,
//                                                   1.8×, alone, a little left of the middle
//   {Position:CornerLeft} / {Position:CornerRight} the corner bust: a larger small appearance,
//                                                   from the belly up, in front of the picture
//   {Position:Close…,Over}                         a close stance in front of what has the frame;
//                                                   the side ones lean 6° into it
//
// A stance is a place and a size for the sprites he has; it is always cut to.
// The pose is pure (StageMath.Close); the rig tests need the engine.
// ============================================================================
public static partial class TtsPipelineSelfTests
{
    static void RunStanceTests(Log log)
    {
        Stance_WordsParseAndStamp(log);
        Stance_WhatACloseStanceIs(log);
        Stance_ClosePoseLimits(log);
        Stance_SoloPoseLimits(log);
        Stance_Plans(log);
        Stance_MeterCountsThem(log);
        Stance_CornerWordsAndRules(log);
        Stance_CornerPoseLimits(log);
        Stance_CornerPlans(log);
        Stance_OverTilt(log);

        try
        {
            Stance_CloseOnTheRig_Engine(log);
            Stance_SoloOnTheRig_Engine(log);
            Stance_CornerOnTheRig_Engine(log);
            Stance_CloseOverOnTheRig_Engine(log);
        }
        catch (Exception e)
        {
            // Scene objects need the engine — offline harnesses land here.
            log.IsTrue(false, $"stance engine checks threw {e.GetType().Name}: {e.Message}");
        }
    }

    // His measured outline in the recording scene (the Neutral sprite, tail and
    // mug included): 5.74 × 5.985 world units, its centre 0.56 behind the
    // transform and 3.335 above it. What the 2026-12-02 pose sheet was made with.
    static StageMath.Body MeasuredBody => new StageMath.Body { CentreOffset = new Vector2(-0.56f, 3.335f), Size = new Vector2(5.74f, 5.985f) };

    static void Stance_WordsParseAndStamp(Log log)
    {
        // Appended: the eight positions that existed keep their numbers.
        log.IsTrue((int)CharacterPosition.Left == 0 && (int)CharacterPosition.Right == 1 && (int)CharacterPosition.Center == 2 &&
                   (int)CharacterPosition.Off == 3 && (int)CharacterPosition.PeekLeft == 4 && (int)CharacterPosition.PeekRight == 5 &&
                   (int)CharacterPosition.LeanLeft == 6 && (int)CharacterPosition.LeanRight == 7,
            "stance: the eight positions that existed keep their numbers");
        log.IsTrue((int)CharacterPosition.CloseLeft == 8 && (int)CharacterPosition.CloseRight == 9, "stance: the close stances are appended");
        log.IsTrue((int)CharacterPosition.CloseCenter == 10, "stance: …and the solo close-up after them");
        log.IsTrue(StageMath.TryParsePosition("CloseCenter", out CharacterPosition solo) && solo == CharacterPosition.CloseCenter, "stance: CloseCenter is a position word");

        log.IsTrue(StageMath.TryParsePosition("CloseLeft", out CharacterPosition p) && p == CharacterPosition.CloseLeft, "stance: CloseLeft is a position word");
        log.IsTrue(StageMath.TryParsePosition("CloseRight", out p) && p == CharacterPosition.CloseRight, "stance: CloseRight is a position word");
        log.IsTrue(StageMath.TryParsePosition(" closeleft ", out p) && p == CharacterPosition.CloseLeft, "stance: …read like the other words (any case, trimmed)");
        log.IsTrue(!StageMath.TryParsePosition("Close", out p) && p == CharacterPosition.Center, "stance: \"Close\" alone is not a position (the old fallback: Center, with a warning)");

        Regex tag = MediaPresentationSystem.PositionTagRegex;
        foreach (string side in new[] { "CloseLeft", "CloseRight", "CloseCenter" })
            foreach (string word in new[] { "", ",Cut", ",Smooth" })
            {
                string written = $"{{Position:{side}{word}}}";
                Match m = tag.Match(written);
                log.IsTrue(m.Success && m.Length == written.Length && m.Groups[1].Value == side, $"stance: {written} is a position tag");

                // Both stampers and the retimer: Unstamp(Stamp(x)) == x, and it is a known marker.
                string body = $"{written}\nThe target was forty percent.\n";
                StageAllRecognised(log, body, $"stance: {written}");
                string timed = StageRoundTrip(log, body, $"stance: {written}");
                Match stamped = tag.Match(timed);
                log.IsTrue(stamped.Success && stamped.Groups[1].Value == side && stamped.Groups[5].Success,
                    $"stance: the stamped {written.TrimEnd('}')},T=…}} is what the runtime parser reads");
            }
        var (_, clean) = TtsScriptProcessor.ExtractMarkers("Four buyers {Position:CloseRight}in ten.");
        log.IsTrue(!clean.Contains("{") && !clean.Contains("Close"), $"stance: a close stance is never read aloud (\"{clean}\")");
    }

    static void Stance_WhatACloseStanceIs(Log log)
    {
        CharacterPosition L = CharacterPosition.Left, R = CharacterPosition.Right, C = CharacterPosition.Center, Off = CharacterPosition.Off,
                          PL = CharacterPosition.PeekLeft, PR = CharacterPosition.PeekRight, LL = CharacterPosition.LeanLeft, LR = CharacterPosition.LeanRight,
                          CL = CharacterPosition.CloseLeft, CR = CharacterPosition.CloseRight, CC = CharacterPosition.CloseCenter;

        foreach (CharacterPosition close in new[] { CL, CR, CC })
        {
            log.IsTrue(StageMath.IsClose(close), $"stance: {close} is a close stance");
            log.IsTrue(!StageMath.IsFull(close), $"stance: {close} is NOT a full position — the side move never sees it");
            log.IsTrue(!StageMath.IsWide(close) && !StageMath.IsSmall(close) && !StageMath.IsPeek(close) && !StageMath.IsLean(close),
                $"stance: {close} is not wide and not a small appearance: the side layout stays");
        }
        foreach (CharacterPosition old in new[] { L, R, C, Off, PL, PR, LL, LR })
            log.IsTrue(!StageMath.IsClose(old), $"stance: {old} is not a close stance");
        log.IsTrue(StageMath.IsFull(L) && StageMath.IsFull(R) && StageMath.IsFull(C) && !StageMath.IsFull(Off) && !StageMath.IsFull(PL) && !StageMath.IsFull(LL),
            "stance: IsFull is exactly the three it was");

        log.IsTrue(StageMath.SideOf(CL) == L && StageMath.SideOf(CR) == R, "stance: a close stance is a closer shot of Left / Right");
        log.IsTrue(StageMath.SideOf(CC) == C, "stance: the solo close-up is a closer shot of Center");
        log.IsTrue(StageMath.HidesSideCards(C) && StageMath.HidesSideCards(CC), "stance: Center's layout (side cards hidden and paused) is Center's and its close-up's");
        foreach (CharacterPosition other in new[] { L, R, Off, PL, PR, LL, LR, CL, CR })
            log.IsTrue(!StageMath.HidesSideCards(other), $"stance: …and not {other}'s");
        foreach (CharacterPosition old in new[] { L, R, C, Off, PL, PR, LL, LR })
            log.IsTrue(StageMath.SideOf(old) == old, $"stance: …and {old} is its own side");

        // It always cuts: to it from anywhere, and from it back to a full position or the other close stance.
        foreach (CharacterPosition from in new[] { L, R, C, Off, PL, PR, LL, LR })
        {
            log.IsTrue(StageMath.AlwaysCuts(from, CL) && StageMath.AlwaysCuts(from, CR) && StageMath.AlwaysCuts(from, CC), $"stance: {from} → a close stance is a cut, whatever the tag says");
            foreach (CharacterPosition to in new[] { L, R, C, Off, PL, PR, LL, LR })
                log.IsTrue(!StageMath.AlwaysCuts(from, to), $"stance: {from} → {to} is no forced cut (as before)");
        }
        log.IsTrue(StageMath.AlwaysCuts(CL, CR) && StageMath.AlwaysCuts(CR, CL), "stance: one close stance → the other is a cut");
        log.IsTrue(StageMath.AlwaysCuts(CC, CL) && StageMath.AlwaysCuts(CR, CC) && !StageMath.AlwaysCuts(CC, CC), "stance: …the solo close-up included");
        log.IsTrue(!StageMath.AlwaysCuts(CL, CL), "stance: the same close stance again is nothing at all");
        foreach (CharacterPosition full in new[] { L, R, C })
            log.IsTrue(StageMath.AlwaysCuts(CL, full) && StageMath.AlwaysCuts(CR, full) && StageMath.AlwaysCuts(CC, full), $"stance: a close stance → {full} is a cut");
        foreach (CharacterPosition away in new[] { Off, PL, PR, LL, LR })
            log.IsTrue(!StageMath.AlwaysCuts(CL, away) && !StageMath.AlwaysCuts(CR, away) && !StageMath.AlwaysCuts(CC, away), $"stance: a close stance → {away} is a move (he slides out at his size)");

        // Nothing waits for a cut.
        log.IsTrue(!StageMath.CardsWaitFor(L, CL) && !StageMath.CardsWaitFor(Off, CR) && !StageMath.CardsWaitFor(C, CL), "stance: cards never wait for a close stance");

        // The picture beside him: the same side and layout keeps it; anything else ends it, as it did.
        log.IsTrue(!StageMath.MoveEndsMedia(L, CL), "stance: Left → CloseLeft does NOT end the media (the shot cuts closer; the picture stays)");
        log.IsTrue(!StageMath.MoveEndsMedia(CL, L), "stance: CloseLeft → Left does not either");
        log.IsTrue(!StageMath.MoveEndsMedia(R, CR) && !StageMath.MoveEndsMedia(CR, R), "stance: Right ↔ CloseRight the same");
        log.IsTrue(StageMath.MoveEndsMedia(L, CR), "stance: Left → CloseRight ends it (a change of side)");
        log.IsTrue(StageMath.MoveEndsMedia(R, CL) && StageMath.MoveEndsMedia(CL, R) && StageMath.MoveEndsMedia(CR, L), "stance: …every change of side does");
        log.IsTrue(StageMath.MoveEndsMedia(CL, CR), "stance: CloseLeft → CloseRight ends it");
        log.IsTrue(StageMath.MoveEndsMedia(CL, C) && StageMath.MoveEndsMedia(C, CR), "stance: to or from Center ends it");
        log.IsTrue(!StageMath.MoveEndsMedia(C, CC) && !StageMath.MoveEndsMedia(CC, C), "stance: Center ↔ CloseCenter keeps what is up (the same layout, a closer shot)");
        log.IsTrue(StageMath.MoveEndsMedia(CC, CL) && StageMath.MoveEndsMedia(CR, CC) && StageMath.MoveEndsMedia(CC, L) && StageMath.MoveEndsMedia(R, CC) &&
                   StageMath.MoveEndsMedia(CC, Off) && StageMath.MoveEndsMedia(PL, CC),
            "stance: the solo close-up to or from a side, or the wide stage, ends it");
        log.IsTrue(StageMath.MoveEndsMedia(CL, Off) && StageMath.MoveEndsMedia(Off, CL) && StageMath.MoveEndsMedia(CR, PR) && StageMath.MoveEndsMedia(LL, CL),
            "stance: to or from the wide stage ends it (the layout changes)");
        log.IsTrue(StageMath.MoveEndsMedia(L, R) && StageMath.MoveEndsMedia(L, C) && StageMath.MoveEndsMedia(L, Off) && !StageMath.MoveEndsMedia(Off, PL) &&
                   !StageMath.MoveEndsMedia(PL, LR) && !StageMath.MoveEndsMedia(L, L),
            "stance: the old answers are the old answers");

        // Which corner a {Name:} label takes, and where a chapter title prefers to sit.
        log.IsTrue(NameLabelMath.OnRight(CL) && !NameLabelMath.OnRight(CR), "stance: a name label keeps away from him (CloseLeft → the right corner)");
        log.IsTrue(!NameLabelMath.OnRight(CC) && ChapterTitles.OppositeOf(CC) == ChapterTitles.Side.Center, "stance: at the solo close-up a label and a title go where they go at Center");
        log.IsTrue(ChapterTitles.OppositeOf(CL) == ChapterTitles.Side.Right && ChapterTitles.OppositeOf(CR) == ChapterTitles.Side.Left,
            "stance: a chapter title prefers the side opposite him");
    }

    static void Stance_ClosePoseLimits(Log log)
    {
        StageMath.Frame frame = TestFrame;   // 16:9, 10 units high
        float near = StageMath.DefaultCardZoneNear;

        // The outline's edges once he stands in the pose (body as he faces: mirrored at the right).
        void Edges(StageMath.ClosePose pose, StageMath.Body facing, out float left, out float right, out float bottom, out float top)
        {
            Vector2 centre = pose.Rest + facing.CentreOffset * pose.Scale;
            left = centre.x - facing.Size.x * pose.Scale * 0.5f;
            right = centre.x + facing.Size.x * pose.Scale * 0.5f;
            bottom = centre.y - facing.Size.y * pose.Scale * 0.5f;
            top = centre.y + facing.Size.y * pose.Scale * 0.5f;
        }

        var bodies = new (string name, StageMath.Body body)[]
        {
            ("his measured outline", MeasuredBody),
            ("the default outline", StageMath.DefaultBody),
            ("a narrow outline", new StageMath.Body { CentreOffset = new Vector2(0.1f, 3.0f), Size = new Vector2(2.6f, 6.0f) }),
            ("a wide outline", new StageMath.Body { CentreOffset = new Vector2(-1.1f, 3.2f), Size = new Vector2(8.0f, 6.2f) }),
        };
        foreach (var (name, body) in bodies)
            foreach (bool right in new[] { false, true })
            {
                string what = $"close pose ({name}, {(right ? "right" : "left")})";
                StageMath.Body facing = right ? StageMath.Mirrored(body) : body;
                StageMath.ClosePose pose = StageMath.Close(right, facing, frame, near);
                Edges(pose, facing, out float l, out float r, out float b, out float t);

                log.IsTrue(pose.Scale > 0f && pose.Scale <= StageMath.CloseScale + 1e-5f, $"{what}: never larger than {StageMath.CloseScale}× ({pose.Scale:F3})");
                log.Near(facing.Size.x * pose.Scale, pose.Width, 1e-4f, $"{what}: the width it reports is his outline at that scale");

                // Never inside the card zone: his inner edge is at least the gap clear of it.
                float zoneEdge = right ? frame.Right - near * frame.Width : frame.Left + near * frame.Width;
                float gap = right ? l - zoneEdge : zoneEdge - r;
                log.IsTrue(gap >= StageMath.CloseGapOfFrame * frame.Width - 1e-3f, $"{what}: his inner edge is {StageMath.CloseGapOfFrame:P0} of the frame clear of the card zone (gap {gap:F3})");
                log.Near(gap, pose.Gap, 1e-3f, $"{what}: …and that is the gap it reports");

                // No more than a third of him hangs out on his own side — and never on the other.
                float outside = right ? r - frame.Right : frame.Left - l;
                log.IsTrue(outside <= StageMath.CloseMaxOutsideShare * pose.Width + 1e-3f, $"{what}: at most {StageMath.CloseMaxOutsideShare:P0} of his width is outside the frame ({outside / pose.Width:P1})");
                log.Near(Mathf.Max(0f, outside) / pose.Width, pose.OutsideShare, 1e-3f, $"{what}: …as it reports");
                log.IsTrue(outside >= -1e-3f, $"{what}: his outer edge is on or outside the frame's edge — he stands at the side, not adrift in the frame");

                // Sunk: the bottom 15 % of his outline is under the frame.
                log.Near(frame.Bottom - StageMath.CloseSunkShare * (t - b), b, 1e-3f, $"{what}: the bottom {StageMath.CloseSunkShare:P0} of him is under the frame's bottom edge");
                log.IsTrue(t < frame.Top, $"{what}: his head is in the frame (top at {(frame.Top - t) / frame.Height:P0} down)");
            }

        // His own outline: the full 1.6×, his tail out as at Left today — the pose the creator picked.
        StageMath.ClosePose mine = StageMath.Close(false, MeasuredBody, frame, near);
        log.Near(StageMath.CloseScale, mine.Scale, 1e-5f, "close pose: his own outline stands at the full 1.6×");
        log.IsTrue(!mine.ScaledDown && !mine.TooSmall, "close pose: …nothing had to come down");
        log.IsTrue(mine.OutsideShare > 0.30f && mine.OutsideShare < StageMath.CloseMaxOutsideShare, $"close pose: …about a third of him (his tail) is outside the frame ({mine.OutsideShare:P1}), as at Left today");
        log.Near(StageMath.CloseGapOfFrame * frame.Width, mine.Gap, 1e-3f, "close pose: …and his inner edge sits exactly on the gap");
        log.Near(0.517f, mine.Width / frame.Width, 0.002f, "close pose: …51.7 % of the frame's width (the pose sheet's number)");

        // The right side is the mirror image of the left.
        StageMath.ClosePose mirrored = StageMath.Close(true, StageMath.Mirrored(MeasuredBody), frame, near);
        log.IsTrue(Mathf.Abs(mirrored.Rest.x + mine.Rest.x) < 1e-4f && Mathf.Abs(mirrored.Rest.y - mine.Rest.y) < 1e-5f && Mathf.Abs(mirrored.Scale - mine.Scale) < 1e-6f,
            "close pose: CloseRight is CloseLeft mirrored");

        // A narrow outline: flush with his own edge, further from the card.
        StageMath.ClosePose narrow = StageMath.Close(false, bodies[2].body, frame, near);
        log.IsTrue(!narrow.ScaledDown && Mathf.Abs(narrow.OutsideShare) < 1e-5f && narrow.Gap > StageMath.CloseGapOfFrame * frame.Width + 1f,
            "close pose: a narrow outline stands with its outer edge on the frame's edge, further from the card");

        // A wide outline: the scale comes down until both limits hold — and says when the stance is not worth having.
        StageMath.ClosePose wide = StageMath.Close(false, bodies[3].body, frame, near);
        float want = (near - StageMath.CloseGapOfFrame) * frame.Width / ((1f - StageMath.CloseMaxOutsideShare) * 8.0f);
        log.IsTrue(wide.ScaledDown, "close pose: a wide outline is scaled down");
        log.Near(want, wide.Scale, 1e-4f, $"close pose: …to the largest size that keeps the gap with a third of him outside ({want:F3}×)");
        log.IsTrue(wide.TooSmall == (want < StageMath.CloseMinScale), $"close pose: …and under {StageMath.CloseMinScale}× it says so");
        log.IsTrue(wide.TooSmall, "close pose: (this one is)");

        // A nearer zone takes the scale down for his own outline too; a farther one changes only where he stands.
        StageMath.ClosePose nearer = StageMath.Close(false, MeasuredBody, frame, 0.30f);
        log.IsTrue(nearer.ScaledDown && nearer.Scale < StageMath.CloseScale && nearer.Gap >= StageMath.CloseGapOfFrame * frame.Width - 1e-3f,
            $"close pose: with the card zone nearer (30 % in) the scale comes down ({nearer.Scale:F2}×) and the gap holds");
        StageMath.ClosePose farther = StageMath.Close(false, MeasuredBody, frame, 0.45f);
        log.IsTrue(!farther.ScaledDown && farther.OutsideShare < mine.OutsideShare, "close pose: with it farther he stands further in, at full size");
    }

    static void Stance_SoloPoseLimits(Log log)
    {
        StageMath.Frame frame = TestFrame;   // 16:9, 10 units high, centred on 0

        void Edges(StageMath.ClosePose pose, StageMath.Body body, out float left, out float right, out float bottom, out float top)
        {
            Vector2 centre = pose.Rest + body.CentreOffset * pose.Scale;
            left = centre.x - body.Size.x * pose.Scale * 0.5f;
            right = centre.x + body.Size.x * pose.Scale * 0.5f;
            bottom = centre.y - body.Size.y * pose.Scale * 0.5f;
            top = centre.y + body.Size.y * pose.Scale * 0.5f;
        }

        var bodies = new (string name, StageMath.Body body)[]
        {
            ("his measured outline", MeasuredBody),
            ("the default outline", StageMath.DefaultBody),
            ("a tall outline", new StageMath.Body { CentreOffset = new Vector2(0f, 4.2f), Size = new Vector2(3.4f, 8.2f) }),
            ("a wide outline", new StageMath.Body { CentreOffset = new Vector2(-1.4f, 3.1f), Size = new Vector2(9.5f, 6.0f) }),
        };
        foreach (var (name, body) in bodies)
        {
            string what = $"solo pose ({name})";
            StageMath.ClosePose pose = StageMath.CloseSolo(body, frame);
            Edges(pose, body, out float l, out float r, out float b, out float t);
            log.IsTrue(pose.Scale > 0f && pose.Scale <= StageMath.CloseSoloScale + 1e-5f, $"{what}: never larger than {StageMath.CloseSoloScale}× ({pose.Scale:F3})");
            log.Near(frame.Centre.x - StageMath.CloseSoloLeftOfFrame * frame.Width, pose.Rest.x, 1e-4f, $"{what}: he stands {StageMath.CloseSoloLeftOfFrame:P0} of the frame's width left of the Center mark");
            log.Near(frame.Bottom - StageMath.CloseSoloSunkShare * (t - b), b, 1e-3f, $"{what}: the bottom {StageMath.CloseSoloSunkShare:P0} of him is under the frame");
            log.IsTrue(frame.Top - t >= StageMath.CloseSoloTopClearOfFrame * frame.Height - 1e-3f, $"{what}: his ears are clear of the title strip ({(frame.Top - t) / frame.Height:P1} down)");
            log.IsTrue(l >= frame.Left - 1e-3f && r <= frame.Right + 1e-3f, $"{what}: his outline is inside the frame on both sides");
            log.Near(body.Size.x * pose.Scale, pose.Width, 1e-4f, $"{what}: the width it reports is his outline at that scale");
        }

        // His own outline: the pose the creator picked — 1.8×, 58 % of the frame wide, ears 14 % down, head 4 % left of the middle.
        StageMath.ClosePose mine = StageMath.CloseSolo(MeasuredBody, frame);
        log.Near(StageMath.CloseSoloScale, mine.Scale, 1e-5f, "solo pose: his own outline stands at the full 1.8×");
        log.IsTrue(!mine.ScaledDown && !mine.TooSmall, "solo pose: …nothing had to come down");
        log.Near(0.581f, mine.Width / frame.Width, 0.002f, "solo pose: …58 % of the frame's width (the pose sheet's number)");
        Edges(mine, MeasuredBody, out float ml, out float mr, out float mb, out float mt);
        log.Near(0.138f, (frame.Top - mt) / frame.Height, 0.003f, "solo pose: …his ears 14 % down");
        float head = ml + 0.62f * (mr - ml);   // the middle of his head, 62 % across his outline from his tail
        log.Near(-0.037f, (head - frame.Centre.x) / frame.Width, 0.004f, "solo pose: …his head 4 % of the frame's width left of the middle");
        log.IsTrue(mine.Scale > StageMath.CloseScale, "solo pose: larger than the side close stance (alone on the stage he has the room)");

        // The Center mark is where the scene puts it.
        StageMath.ClosePose moved = StageMath.CloseSolo(MeasuredBody, frame, 1.5f);
        log.Near(1.5f - StageMath.CloseSoloLeftOfFrame * frame.Width, moved.Rest.x, 1e-4f, "solo pose: it is placed from the scene's Center mark");

        // A taller outline comes down until his ears clear the strip; a wider one until it is inside the frame.
        StageMath.ClosePose tall = StageMath.CloseSolo(bodies[2].body, frame);
        log.IsTrue(tall.ScaledDown, "solo pose: a tall outline is scaled down");
        log.Near((1f - StageMath.CloseSoloTopClearOfFrame) * frame.Height / ((1f - StageMath.CloseSoloSunkShare) * 8.2f), tall.Scale, 1e-4f,
            "solo pose: …to the size that leaves his ears just under the title strip");
        StageMath.ClosePose wide = StageMath.CloseSolo(bodies[3].body, frame);
        log.IsTrue(wide.ScaledDown && wide.Scale < StageMath.CloseSoloScale, "solo pose: a wide outline is scaled down until it is inside the frame");
    }

    static void Stance_Plans(Log log)
    {
        // "from>to" → its legs, for both close stances against every other position.
        // A close stance is cut to (no leg) and cut back from to a full position;
        // to Off, a peek or a lean he slides out at his size, then arrives as from off stage.
        var all = new[]
        {
            CharacterPosition.Left, CharacterPosition.Right, CharacterPosition.Center, CharacterPosition.Off,
            CharacterPosition.PeekLeft, CharacterPosition.PeekRight, CharacterPosition.LeanLeft, CharacterPosition.LeanRight,
            CharacterPosition.CloseLeft, CharacterPosition.CloseRight, CharacterPosition.CloseCenter,
        };
        foreach (CharacterPosition close in new[] { CharacterPosition.CloseLeft, CharacterPosition.CloseRight, CharacterPosition.CloseCenter })
            foreach (CharacterPosition other in all)
            {
                if (other == close) continue;
                log.AreEqual("", Legs(StageMath.PlanTravel(other, close)), $"stance plan: {other} → {close} has no leg (it is a cut)");
                log.AreEqual("", Legs(StageMath.PlanTravel(other, close, inView: true)), $"stance plan: …also while he is in view ({other} → {close})");
                log.Near(0f, StageMath.TravelSeconds(other, close), 1e-6f, $"stance plan: …and takes no time ({other} → {close})");

                string want = StageMath.IsFull(other) || StageMath.IsClose(other) ? ""
                            : other == CharacterPosition.Off ? "SlideOut,Park"
                            : StageMath.IsPeek(other) ? "SlideOut,RiseToPeek"
                            : "SlideOut,LeanIn";
                log.AreEqual(want, Legs(StageMath.PlanTravel(close, other)), $"stance plan: {close} → {other}");
            }
        log.Near(StageMath.SlideOutSeconds, StageMath.TravelSeconds(CharacterPosition.CloseLeft, CharacterPosition.Off), 1e-6f,
            "stance plan: leaving a close stance is the slide-out he already has (0.60 s)");
        log.Near(StageMath.SlideOutSeconds + StageMath.PeekRiseSeconds, StageMath.TravelSeconds(CharacterPosition.CloseRight, CharacterPosition.PeekRight), 1e-6f,
            "stance plan: …and to a peek it is out, then in");

        // He leaves through his own side's edge, at his size, and is parked beyond it.
        StageMath.Frame frame = TestFrame;
        StageMath.Body body = MeasuredBody;
        StageMath.ClosePose left = StageMath.Close(false, body, frame);
        Vector2 gone = StageMath.SlideOutTarget(CharacterPosition.CloseLeft, left.Rest, body, frame, left.Scale);
        log.IsTrue(gone.x < left.Rest.x && Mathf.Abs(gone.y - left.Rest.y) < 1e-6f && !StageMath.InView(gone, body, frame, left.Scale),
            "stance plan: from CloseLeft he slides out through the left edge, wholly out at 1.6×");
        log.IsTrue(StageMath.Park(CharacterPosition.CloseLeft, gone).x < gone.x - 10f, "stance plan: …and is parked beyond it");
        StageMath.Body flipped = StageMath.Mirrored(body);
        StageMath.ClosePose right = StageMath.Close(true, flipped, frame);
        gone = StageMath.SlideOutTarget(CharacterPosition.CloseRight, right.Rest, flipped, frame, right.Scale);
        log.IsTrue(gone.x > right.Rest.x && !StageMath.InView(gone, flipped, frame, right.Scale) && StageMath.Park(CharacterPosition.CloseRight, gone).x > gone.x + 10f,
            "stance plan: from CloseRight through the right edge");

        // The solo close-up leaves straight down, like Center.
        StageMath.ClosePose alone = StageMath.CloseSolo(body, frame);
        gone = StageMath.SlideOutTarget(CharacterPosition.CloseCenter, alone.Rest, body, frame, alone.Scale);
        log.IsTrue(Mathf.Abs(gone.x - alone.Rest.x) < 1e-6f && gone.y < alone.Rest.y && !StageMath.InView(gone, body, frame, alone.Scale) &&
                   StageMath.Park(CharacterPosition.CloseCenter, gone).y < gone.y - 10f,
            "stance plan: from CloseCenter he sinks straight down, wholly out at 1.8×, and is parked below");

        // Never led: a close stance is cut to on its tag.
        var cues = new List<PositionCue>
        {
            new PositionCue { Time = 0f, Position = CharacterPosition.Off },
            new PositionCue { Time = 6f, Position = CharacterPosition.CloseLeft, Cut = true },
            new PositionCue { Time = 9f, Position = CharacterPosition.Off },
            new PositionCue { Time = 15f, Position = CharacterPosition.CloseRight },   // even if nobody said it cuts
            new PositionCue { Time = 18f, Position = CharacterPosition.Off },
            new PositionCue { Time = 24f, Position = CharacterPosition.Left },
        };
        ArrivalLead[] leads = ArrivalLeads.Plan(cues, null);
        log.IsTrue(!leads[1].Led && Mathf.Abs(leads[1].Start - 6f) < 1e-6f, "stance plan: an arrival at a close stance is not led — he is there on the tag");
        log.IsTrue(!leads[3].Led && Mathf.Abs(leads[3].Start - 15f) < 1e-6f, "stance plan: …whoever plans it (it has no travel to start early)");
        log.IsTrue(leads[5].Led && Mathf.Abs(leads[5].Seconds - StageMath.PopUpSeconds) < 1e-4f,
            "stance plan: the pop-up after he slid out of a close stance is led as ever (his slide-out is over by then)");

        // The changes of shot of a take: a face change on one of those beats cuts with it.
        var shots = new List<PositionCue>
        {
            new PositionCue { Time = 1f, Position = CharacterPosition.Left },
            new PositionCue { Time = 2f, Position = CharacterPosition.CloseLeft },    // a cut closer
            new PositionCue { Time = 3f, Position = CharacterPosition.Left },         // and back
            new PositionCue { Time = 4f, Position = CharacterPosition.Center },       // the side move
            new PositionCue { Time = 5f, Position = CharacterPosition.CloseRight },   // closer, from Center
            new PositionCue { Time = 6f, Position = CharacterPosition.Off },          // he slides out: a move
            new PositionCue { Time = 7f, Position = CharacterPosition.CloseLeft },    // closer, from off stage
            new PositionCue { Time = 8f, Position = CharacterPosition.CloseLeft },    // again: nothing
        };
        log.AreEqual("2,3,5,7", string.Join(",", StageMath.ShotCutTimes(shots)), "stance plan: the changes of shot are the cuts to a close stance and back from one");
        var oldScript = new List<PositionCue>
        {
            new PositionCue { Time = 1f, Position = CharacterPosition.Left }, new PositionCue { Time = 2f, Position = CharacterPosition.Off },
            new PositionCue { Time = 3f, Position = CharacterPosition.PeekRight }, new PositionCue { Time = 4f, Position = CharacterPosition.Center },
        };
        log.AreEqual(0, StageMath.ShotCutTimes(oldScript).Count, "stance plan: a script without a close stance has none (its faces change as they always did)");
        log.AreEqual(0, StageMath.ShotCutTimes(null).Count, "stance plan: …nor has no script at all");
    }

    static void Stance_MeterCountsThem(Log log)
    {
        var meter = new StageMeter();
        meter.Add(1f, MugsOnScreen.Full);
        log.IsTrue(meter.CloseCount == 0 && meter.CloseSeconds == 0f, "stance meter: at Left nothing is counted as close");
        meter.Add(2f, MugsOnScreen.Full, close: true);
        log.IsTrue(meter.CloseCount == 1 && Mathf.Abs(meter.CloseSeconds - 2f) < 1e-6f, "stance meter: a cut to a close stance is counted, with its seconds");
        meter.Add(1f, MugsOnScreen.Covered, close: true);
        log.IsTrue(meter.CloseCount == 1 && Mathf.Abs(meter.CloseSeconds - 2f) < 1e-6f, "stance meter: behind a full-frame cover he is still there (not counted again), but not seen");
        meter.Add(1f, MugsOnScreen.Full, close: true);
        log.IsTrue(meter.CloseCount == 1 && Mathf.Abs(meter.CloseSeconds - 3f) < 1e-6f, "stance meter: …and the count goes on when the cover has gone");
        meter.Add(1f, MugsOnScreen.Full);
        meter.Add(1f, MugsOnScreen.Full, close: true);
        log.IsTrue(meter.CloseCount == 2 && Mathf.Abs(meter.CloseSeconds - 4f) < 1e-6f, "stance meter: back at Left and close again is a second one");
        log.Near(6f, meter.FullSeconds, 1e-6f, "stance meter: a close stance counts as a full position: his seconds there are on-screen seconds");
        log.Near(6f / 7f, meter.OnScreenShare, 1e-6f, "stance meter: …in mugsOnScreenShare");
        log.IsTrue(meter.OffCount == 0 && meter.PeekCount == 0 && meter.LeanCount == 0 && meter.PeekSeconds == 0f, "stance meter: it is not an exit, a peek or a lean");

        // The old call (no close flag) counts exactly as before.
        var old = new StageMeter();
        old.Add(2f, MugsOnScreen.Full); old.Add(1f, MugsOnScreen.Off); old.Add(1f, MugsOnScreen.Peek);
        log.IsTrue(old.CloseCount == 0 && old.CloseSeconds == 0f && old.OffCount == 1 && old.PeekCount == 1 && Mathf.Abs(old.OnScreenShare - 0.5f) < 1e-6f,
            "stance meter: a take without a close stance counts exactly as before");
    }

    // -----------------------------------------------------------------------
    // Engine: the stance on the rig
    // -----------------------------------------------------------------------

    static void Stance_CloseOnTheRig_Engine(Log log)
    {
        StageRig rig = BuildStageRig();
        ContentZoneController cz = BuildStageZone(out GameObject zoneRoot, out RectTransform sideZone);
        try
        {
            StageMath.Frame frame = TestFrame;
            StageMath.Body body = StageMath.DefaultBody;   // (the rig has no sprite: the default outline, not mirrored — its centre is on the transform)
            CharacterPosition L = CharacterPosition.Left, R = CharacterPosition.Right, C = CharacterPosition.Center, Off = CharacterPosition.Off,
                              PR = CharacterPosition.PeekRight, CL = CharacterPosition.CloseLeft, CR = CharacterPosition.CloseRight;

            // The zone the pose keeps clear of, measured from the scene: 1000 px of 1920, 200 px in.
            log.IsTrue(cz.TryGetOppositeZoneNear(out float near), "close rig: the opposite side zone can be measured");
            log.Near(0.375f, near, 1e-4f, "close rig: …it begins 37.5 % of the frame's width from his side edge");
            cz.mediaPresentationSystem = rig.Mps;
            rig.Mps.contentZoneController = cz;

            StageMath.ClosePose left = StageMath.Close(false, body, frame, near), right = StageMath.Close(true, body, frame, near);
            bool AtPose(StageMath.ClosePose pose) =>
                ((Vector2)rig.Presenter.position - pose.Rest).magnitude < 1e-4f &&
                Mathf.Abs(rig.Presenter.localScale.x - pose.Scale) < 1e-5f && Mathf.Abs(rig.Presenter.localScale.y - pose.Scale) < 1e-5f &&
                Quaternion.Angle(rig.Presenter.rotation, Quaternion.identity) < 1e-3f;
            bool Still() => !rig.Mps.IsPresenterMoving && !rig.Mps.IsPresenterGliding;

            // From Left, with no second word: he is there on the frame of the tag — nothing travels.
            rig.Call("MoveToPosition", L, (bool?)true);
            rig.Call("MoveToPosition", CL, (bool?)null);
            log.IsTrue(rig.Mps.CurrentPosition == CL && AtPose(left), "close rig: {Position:CloseLeft} from Left — in the pose on that frame, 1.6×, upright");
            log.IsTrue(Still(), "close rig: …nothing travels, and nothing waits for him");
            log.IsTrue(!rig.Mps.IsStageWide && !cz.IsStageWide && !rig.Mps.IsPresenterPeeking, "close rig: …the stage is not wide: side cards stay at the side");
            log.IsTrue(rig.Mps.PresenterOrderNow == null, "close rig: …at his own sorting order, behind the cards");
            log.AreEqual(MugsOnScreen.Full, (MugsOnScreen)rig.Call("StageState"), "close rig: …counted as a full position");

            // ",Smooth" is read as a cut.
            rig.Call("MoveToPosition", L, (bool?)null);
            log.IsTrue(rig.Mps.CurrentPosition == L && (rig.Presenter.position - rig.Left.position).magnitude < 1e-4f && rig.Presenter.localScale == Vector3.one && Still(),
                "close rig: {Position:Left} from CloseLeft — a cut: on his mark, full size, at once");
            rig.Call("MoveToPosition", CL, (bool?)false);
            log.IsTrue(AtPose(left) && Still(), "close rig: {Position:CloseLeft,Smooth} — read as a cut");

            log.IsTrue(!rig.Mps.HasShotCutNear(0f, 10f), "close rig: (with no script parsed there is no change of shot for a face to cut on)");

            // The other side, Center, and back.
            rig.Call("MoveToPosition", CR, (bool?)null);
            log.IsTrue(rig.Mps.CurrentPosition == CR && AtPose(right) && Still(), "close rig: CloseLeft → CloseRight — a cut to the pose at the right");
            rig.Call("MoveToPosition", C, (bool?)false);
            log.IsTrue(rig.Mps.CurrentPosition == C && (rig.Presenter.position - rig.Center.position).magnitude < 1e-4f && rig.Presenter.localScale == Vector3.one && Still(),
                "close rig: {Position:Center,Smooth} from a close stance — a cut too");

            // From off stage and from a peek: a cut, at his own layer (a peek's layer is put back).
            rig.Call("MoveToPosition", Off, (bool?)true);
            rig.Call("MoveToPosition", CR, (bool?)null);
            log.IsTrue(AtPose(right) && Still() && !rig.Mps.IsStageWide, "close rig: from off stage — there on the frame, no pop-up");
            rig.Call("MoveToPosition", Off, (bool?)true);
            log.IsTrue(rig.Mps.IsPresenterOff && rig.Presenter.localScale == Vector3.one && !StageMath.InView(rig.Presenter.position, body, frame),
                "close rig: {Position:Off,Cut} from a close stance — gone, and his own size again");
            rig.Call("MoveToPosition", PR, (bool?)true);
            log.AreEqual((int?)StageMath.PeekSortingOrder, rig.Mps.PresenterOrderNow, "close rig: (a peek is drawn at the peek's order)");
            rig.Call("MoveToPosition", CL, (bool?)null);
            log.IsTrue(AtPose(left) && rig.Mps.PresenterOrderNow == null, "close rig: from a peek — the close pose, back at his own order");

            // No zoom at a close stance; a run that is open is released on the frame of the cut.
            int ignoredBefore = rig.Get<int>("stageIgnoredZooms");
            log.IsTrue((bool)rig.Call("StageIgnoresZoom", ZoomType.In) && (bool)rig.Call("StageIgnoresZoom", ZoomType.Pullback) && (bool)rig.Call("StageIgnoresZoom", ZoomType.ExtremeIn),
                "close rig: {Zoom:In}, {Zoom:Pullback} and {Zoom:ExtremeIn} are ignored there");
            log.AreEqual(ignoredBefore + 3, rig.Get<int>("stageIgnoredZooms"), "close rig: …and counted in IgnoredZooms");
            log.IsTrue((bool)rig.Call("StageIgnoresZoom", ZoomType.ExtremeOut), "close rig: the ExtremeOut of that ignored ExtremeIn is a quiet no-op");
            log.IsTrue(!(bool)rig.Call("StageIgnoresZoom", ZoomType.Out) && !(bool)rig.Call("StageIgnoresZoom", ZoomType.Reset), "close rig: Out and Reset are not ignored (they only ever go home)");
            rig.Call("MoveToPosition", L, (bool?)null);
            log.IsTrue(!(bool)rig.Call("StageIgnoresZoom", ZoomType.In), "close rig: back at Left a zoom is a zoom again");
            rig.Set("zoomStep", 2);
            rig.Camera.orthographicSize = 5f / 1.24f;
            rig.Call("MoveToPosition", CL, (bool?)null);
            log.IsTrue(rig.Get<int>("zoomStep") == 0 && Mathf.Abs(rig.Camera.orthographicSize - 5f) < 1e-5f,
                "close rig: a {Zoom:In} run that is open when he cuts to a close stance is released on that frame (the camera is home)");

            // Leaving for Off: the slide-out he has, through his own side's edge, at his size.
            Vector3 pos = rig.Presenter.position, scale = rig.Presenter.localScale;
            var args = new object[] { CL, Off, null, null };
            var legs = (List<StageLeg>)rig.Call("PlanStageMove", args);
            log.AreEqual("SlideOut,Park", Legs(legs), "close rig: {Position:Off} from a close stance slides him out");
            log.AreEqual(L, (CharacterPosition)args[2], "close rig: …through the left edge from CloseLeft");
            object slide = BeginLeg(rig, legs[0], Off, (CharacterPosition)args[2]);
            PoseLeg(rig, slide, 0f);
            log.IsTrue((rig.Presenter.position - pos).magnitude < 1e-5f && (rig.Presenter.localScale - scale).magnitude < 1e-6f,
                "close rig: the slide-out's first frame is the pose he is in, at 1.6×");
            PoseLeg(rig, slide, StageMath.SlideOutSeconds);
            log.IsTrue(rig.Presenter.position.x < pos.x - 1f && !StageMath.InView(rig.Presenter.position, body, frame, left.Scale),
                "close rig: …and it ends wholly outside the left edge, still at his size");
            log.Near(left.Scale, rig.Presenter.localScale.x, 1e-5f, "close rig: (unsquashed at its end)");
            rig.Call("EndStageShape");

            // …and for a peek: out, then in.
            rig.Set("currentPosition", Off);
            rig.Call("MoveToPosition", CR, (bool?)null);
            args = new object[] { CR, PR, null, null };
            legs = (List<StageLeg>)rig.Call("PlanStageMove", args);
            log.AreEqual("SlideOut,RiseToPeek", Legs(legs), "close rig: {Position:PeekRight} from CloseRight — out through the right edge, then the peek rises");
            log.AreEqual(R, (CharacterPosition)args[2], "close rig: …through the right edge");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(rig.Root);
            UnityEngine.Object.DestroyImmediate(zoneRoot);
        }
    }

    static void Stance_SoloOnTheRig_Engine(Log log)
    {
        TMPro.TMP_FontAsset savedFont = VisualsRuntimeApplier.CardFontOverride;
        VisualsRuntimeApplier.CardFontOverride = null;
        StageRig rig = BuildStageRig();
        ContentZoneController cz = BuildStageZone(out GameObject zoneRoot, out RectTransform sideZone);
        try
        {
            StageMath.Frame frame = TestFrame;
            StageMath.Body body = StageMath.DefaultBody;
            CharacterPosition L = CharacterPosition.Left, C = CharacterPosition.Center, Off = CharacterPosition.Off,
                              CL = CharacterPosition.CloseLeft, CC = CharacterPosition.CloseCenter;
            cz.mediaPresentationSystem = rig.Mps;
            rig.Mps.contentZoneController = cz;

            StageMath.ClosePose alone = StageMath.CloseSolo(body, frame, rig.Center.position.x);
            bool AtPose() =>
                ((Vector2)rig.Presenter.position - alone.Rest).magnitude < 1e-4f &&
                Mathf.Abs(rig.Presenter.localScale.x - alone.Scale) < 1e-5f && Mathf.Abs(rig.Presenter.localScale.y - alone.Scale) < 1e-5f &&
                Quaternion.Angle(rig.Presenter.rotation, Quaternion.identity) < 1e-3f;
            bool Still() => !rig.Mps.IsPresenterMoving && !rig.Mps.IsPresenterGliding;

            // From Center: a cut to the pose; Center's layout; counted as a full position.
            rig.Call("MoveToPosition", C, (bool?)true);
            log.IsTrue(!rig.Mps.IsPresenterClose, "solo rig: (at Center he is not at a close stance)");
            int token = rig.Get<int>("mediaDismissToken");
            rig.Call("MoveToPosition", CC, (bool?)null);
            log.IsTrue(rig.Mps.CurrentPosition == CC && AtPose() && Still(), "solo rig: {Position:CloseCenter} from Center — in the pose on that frame, upright, nothing travels");
            log.AreEqual(token, rig.Get<int>("mediaDismissToken"), "solo rig: …and what was up at Center is not ended (the same layout, a closer shot)");
            log.IsTrue(ZoneField<bool>(cz, "isPaused") && !cz.IsStageWide && !rig.Mps.IsStageWide, "solo rig: …Center's layout: side cards are hidden and paused, the stage is not wide");
            log.IsTrue(rig.Mps.PresenterOrderNow == null, "solo rig: …at his own sorting order (full-screen cards cover him as they cover Center)");
            log.AreEqual(MugsOnScreen.Full, (MugsOnScreen)rig.Call("StageState"), "solo rig: …counted as a full position");
            log.IsTrue(rig.Mps.IsPresenterClose, "solo rig: …and the captions stay off the frame while he stands there (IsPresenterClose)");
            log.IsTrue((bool)rig.Call("StageIgnoresZoom", ZoomType.In), "solo rig: a {Zoom:In} is ignored there");

            // Back to Center, and to a side: cuts.
            rig.Call("MoveToPosition", C, (bool?)false);
            log.IsTrue(rig.Mps.CurrentPosition == C && (rig.Presenter.position - rig.Center.position).magnitude < 1e-4f && rig.Presenter.localScale == Vector3.one && Still(),
                "solo rig: {Position:Center,Smooth} from the close-up — a cut: on his mark, his own size");
            rig.Call("MoveToPosition", CC, (bool?)null);
            token = rig.Get<int>("mediaDismissToken");
            rig.Call("MoveToPosition", L, (bool?)null);
            log.IsTrue(rig.Mps.CurrentPosition == L && (rig.Presenter.position - rig.Left.position).magnitude < 1e-4f && rig.Presenter.localScale == Vector3.one && Still(),
                "solo rig: {Position:Left} from the close-up — a cut to his mark");
            log.IsTrue(!ZoneField<bool>(cz, "isPaused"), "solo rig: …and the side cards may show again");
            log.IsTrue(rig.Get<int>("mediaDismissToken") != token, "solo rig: …which is a change of layout: a picture that was up ends");
            rig.Call("MoveToPosition", CL, (bool?)null);
            log.IsTrue(rig.Mps.IsPresenterClose, "solo rig: (the side close stances keep the captions off too)");

            // Leaving for Off: he sinks straight down at his size.
            rig.Call("MoveToPosition", CC, (bool?)null);
            Vector3 pos = rig.Presenter.position;
            var args = new object[] { CC, Off, null, null };
            var legs = (List<StageLeg>)rig.Call("PlanStageMove", args);
            log.AreEqual("SlideOut,Park", Legs(legs), "solo rig: {Position:Off} from the close-up slides him out");
            log.AreEqual(C, (CharacterPosition)args[2], "solo rig: …straight down, as from Center");
            object slide = BeginLeg(rig, legs[0], Off, (CharacterPosition)args[2]);
            PoseLeg(rig, slide, StageMath.SlideOutSeconds);
            log.IsTrue(Mathf.Abs(rig.Presenter.position.x - pos.x) < 1e-4f && rig.Presenter.position.y < pos.y - 1f &&
                       !StageMath.InView(rig.Presenter.position, body, frame, alone.Scale),
                "solo rig: …and it ends wholly under the frame, still at 1.8×");
            rig.Call("EndStageShape");

            // The captions' stop: the next cut to a close stance.
            rig.Set("positionMarkers", new List<PositionMarkerData>
            {
                new PositionMarkerData { triggerTime = 5f, position = C },
                new PositionMarkerData { triggerTime = 12f, position = CC },
                new PositionMarkerData { triggerTime = 20f, position = C },
                new PositionMarkerData { triggerTime = 31f, position = CL },
            });
            rig.Set("lastTriggeredPositionMarker", 0);
            log.Near(12f, (float)rig.Call("NextCloseStanceTime", 6f), 1e-6f, "solo rig: a caption phrase must be over before the next cut to a close stance (NextCaptionStop lists it)");
            log.Near(31f, (float)rig.Call("NextCloseStanceTime", 12f), 1e-6f, "solo rig: …then before the one after it");
            rig.Set("lastTriggeredPositionMarker", 3);
            log.IsTrue(float.IsPositiveInfinity((float)rig.Call("NextCloseStanceTime", 32f)), "solo rig: …and none when there is none left");
            rig.Set("positionMarkers", new List<PositionMarkerData>());
            rig.Set("lastTriggeredPositionMarker", -1);

            // Cut in from off stage while a wide card is still up: it is hidden by
            // Center's layout, and he is in FRONT of it until it has gone.
            rig.Set("currentPosition", C);
            rig.Call("MoveToPosition", Off, (bool?)true);
            ContentCardEvent statEvt = StatEvent("40%", 1f, EntryDirection.FromRight);
            cz.SetTimeline(new List<ContentCardEvent> { statEvt }, null);
            cz.ShowCard(statEvt);
            ContentCard stat = cz.ActiveCard;
            log.IsTrue(stat != null && stat.transform.parent.name == "ContentZone_Cards_Wide", "solo rig: (he is off and a Stat is up in the wide slot)");
            rig.Call("MoveToPosition", CC, (bool?)null);
            log.IsTrue(AtPose() && stat != null && stat.IsHiding, "solo rig: {Position:CloseCenter} from off stage — he is there, and the wide card closes (Center's layout)");
            log.AreEqual((int?)StageMath.PeekSortingOrder, rig.Mps.PresenterOrderNow, "solo rig: …in front of the card while it closes, not behind it");
            rig.Call("StepFrontHold");
            log.AreEqual((int?)StageMath.PeekSortingOrder, rig.Mps.PresenterOrderNow, "solo rig: …for as long as it is still fading");
            cz.ClearForTransition();
            rig.Call("StepFrontHold");
            log.IsTrue(rig.Mps.PresenterOrderNow == null, "solo rig: …and back at his own order once it has gone");
        }
        finally
        {
            VisualsRuntimeApplier.CardFontOverride = savedFont;
            UnityEngine.Object.DestroyImmediate(rig.Root);
            UnityEngine.Object.DestroyImmediate(zoneRoot);
        }
    }

    // -----------------------------------------------------------------------
    // The corner bust
    // -----------------------------------------------------------------------

    static void Stance_CornerWordsAndRules(Log log)
    {
        CharacterPosition L = CharacterPosition.Left, R = CharacterPosition.Right, C = CharacterPosition.Center, Off = CharacterPosition.Off,
                          PL = CharacterPosition.PeekLeft, PR = CharacterPosition.PeekRight, LL = CharacterPosition.LeanLeft, LR = CharacterPosition.LeanRight,
                          CL = CharacterPosition.CloseLeft, CR = CharacterPosition.CloseRight, CC = CharacterPosition.CloseCenter,
                          KL = CharacterPosition.CornerLeft, KR = CharacterPosition.CornerRight;

        log.IsTrue((int)KL == 11 && (int)KR == 12, "corner: the corner busts are appended (every older position keeps its number)");
        log.IsTrue(StageMath.TryParsePosition("CornerLeft", out CharacterPosition p) && p == KL && StageMath.TryParsePosition("cornerright", out p) && p == KR,
            "corner: CornerLeft and CornerRight are position words");

        Regex tag = MediaPresentationSystem.PositionTagRegex;
        foreach (string side in new[] { "CornerLeft", "CornerRight" })
            foreach (string word in new[] { "", ",Cut", ",Over" })
            {
                string written = $"{{Position:{side}{word}}}";
                Match m = tag.Match(written);
                log.IsTrue(m.Success && m.Length == written.Length && m.Groups[1].Value == side, $"corner: {written} is a position tag");
                string body = $"{written}\nNone of them are named.\n";
                StageAllRecognised(log, body, $"corner: {written}");
                string timed = StageRoundTrip(log, body, $"corner: {written}");
                Match stamped = tag.Match(timed);
                log.IsTrue(stamped.Success && stamped.Groups[1].Value == side && stamped.Groups[5].Success, $"corner: the stamped {written.TrimEnd('}')},T=…}} is what the runtime parser reads");
            }

        foreach (CharacterPosition corner in new[] { KL, KR })
        {
            log.IsTrue(StageMath.IsCorner(corner) && StageMath.IsSmall(corner) && StageMath.IsWide(corner), $"corner: {corner} is a small appearance: the stage stays wide");
            log.IsTrue(!StageMath.IsFull(corner) && !StageMath.IsClose(corner) && !StageMath.IsPeek(corner) && !StageMath.IsLean(corner),
                $"corner: {corner} is not a full position, a close stance, a peek or a lean");
            log.IsTrue(StageMath.SideOf(corner) == corner && !StageMath.HidesSideCards(corner), $"corner: {corner} is its own place; it hides no cards");
            log.IsTrue(!StageMath.CardsWaitFor(Off, corner) && !StageMath.CardsWaitFor(L, corner), $"corner: cards never wait for {corner}");
            log.IsTrue(!StageMath.MoveEndsMedia(Off, corner) && !StageMath.MoveEndsMedia(corner, Off) && !StageMath.MoveEndsMedia(PL, corner) && !StageMath.MoveEndsMedia(corner, LR),
                $"corner: off ↔ {corner} ↔ a peek or a lean keeps the picture (the stage stays wide)");
            log.IsTrue(StageMath.MoveEndsMedia(corner, L) && StageMath.MoveEndsMedia(C, corner) && StageMath.MoveEndsMedia(corner, CL) && StageMath.MoveEndsMedia(CC, corner),
                $"corner: {corner} ↔ a full position or a close stance ends it (the layout changes)");
            log.IsTrue(StageMath.CanHandOver(corner, true, false), $"corner: from {corner} a ,Over is a handover (he was away from what has the frame)");
            log.IsTrue(StageMath.AlwaysCuts(corner, CL) && StageMath.AlwaysCuts(corner, CC) && !StageMath.AlwaysCuts(CL, corner) && !StageMath.AlwaysCuts(CC, corner) &&
                       !StageMath.AlwaysCuts(L, corner) && !StageMath.AlwaysCuts(Off, corner) && !StageMath.AlwaysCuts(corner, C),
                $"corner: {corner} is a move, never a forced cut — only a close stance is cut to");
        }
        foreach (CharacterPosition old in new[] { L, R, C, Off, PL, PR, LL, LR, CL, CR, CC })
            log.IsTrue(!StageMath.IsCorner(old), $"corner: {old} is not a corner bust");
        log.IsTrue(StageMath.IsAtRight(KR) && StageMath.IsAtRight(PR) && StageMath.IsAtRight(LR) && !StageMath.IsAtRight(KL) && !StageMath.IsAtRight(PL) && !StageMath.IsAtRight(LL) && !StageMath.IsAtRight(R),
            "corner: he faces into the frame — mirrored at the right-hand corner, peek and lean");
        log.IsTrue(NameLabelMath.OnRight(KL) && !NameLabelMath.OnRight(KR), "corner: a name label keeps to the other lower corner");
        log.IsTrue(ChapterTitles.OppositeOf(KL) == ChapterTitles.Side.Center, "corner: a chapter title goes where it goes over a peek");

        // The meter: its seconds are peek seconds, its count is its own.
        var meter = new StageMeter();
        meter.Add(2f, MugsOnScreen.Off); meter.Add(3f, MugsOnScreen.Corner); meter.Add(1f, MugsOnScreen.Off); meter.Add(1f, MugsOnScreen.Peek); meter.Add(2f, MugsOnScreen.Corner);
        log.IsTrue(meter.CornerCount == 2 && meter.PeekCount == 1 && meter.LeanCount == 0, "corner meter: corner busts are counted apart from peeks and leans");
        log.Near(6f, meter.PeekSeconds, 1e-6f, "corner meter: their seconds are peek seconds");
        log.Near(6f / 9f, meter.PeekShare, 1e-6f, "corner meter: …in mugsPeekShare");
        log.IsTrue(meter.FullSeconds == 0f && meter.CloseCount == 0, "corner meter: not on-screen time at a full position");
        log.IsTrue(meter.Line().Contains("peek"), "corner meter: the take's log line names the peek share when there was only a corner bust");
    }

    static void Stance_CornerPoseLimits(Log log)
    {
        StageMath.Frame frame = TestFrame;

        void Edges(StageMath.PeekPose pose, StageMath.Body facing, out float left, out float right, out float bottom, out float top)
        {
            Vector2 centre = pose.Rest + facing.CentreOffset * pose.Scale;
            left = centre.x - facing.Size.x * pose.Scale * 0.5f;
            right = centre.x + facing.Size.x * pose.Scale * 0.5f;
            bottom = centre.y - facing.Size.y * pose.Scale * 0.5f;
            top = centre.y + facing.Size.y * pose.Scale * 0.5f;
        }

        var bodies = new (string name, StageMath.Body body)[]
        {
            ("his measured outline", MeasuredBody),
            ("the default outline", StageMath.DefaultBody),
            ("a narrow outline", new StageMath.Body { CentreOffset = new Vector2(0.1f, 3.0f), Size = new Vector2(2.6f, 6.0f) }),
            ("a wide outline", new StageMath.Body { CentreOffset = new Vector2(-1.1f, 3.2f), Size = new Vector2(9.0f, 6.2f) }),
        };
        foreach (var (name, body) in bodies)
            foreach (bool right in new[] { false, true })
            {
                string what = $"corner pose ({name}, {(right ? "right" : "left")})";
                StageMath.Body facing = right ? StageMath.Mirrored(body) : body;
                StageMath.PeekPose pose = StageMath.Corner(right, facing, frame);
                Edges(pose, facing, out float l, out float r, out float b, out float t);
                float w = r - l, h = t - b;

                log.IsTrue(pose.Scale > 0f && pose.Scale <= StageMath.CornerMaxScale + 1e-5f, $"{what}: never larger than {StageMath.CornerMaxScale}× ({pose.Scale:F3})");
                log.IsTrue(pose.VisibleWidth <= StageMath.CornerMaxWidthOfFrame * frame.Width + 1e-3f, $"{what}: what shows is at most {StageMath.CornerMaxWidthOfFrame:P0} of the frame's width ({pose.VisibleWidth / frame.Width:P1})");
                log.IsTrue(pose.VisibleHeight <= StageMath.CornerMaxHeightOfFrame * frame.Height + 1e-3f, $"{what}: …and at most {StageMath.CornerMaxHeightOfFrame:P0} of its height ({pose.VisibleHeight / frame.Height:P1})");
                log.Near(Mathf.Min(StageMath.CornerSpriteShare * h, StageMath.CornerMaxHeightOfFrame * frame.Height), pose.VisibleHeight, 1e-3f,
                    $"{what}: from the belly up — the top {StageMath.CornerSpriteShare:P0} of him, or as much as the height limit allows");
                log.Near(frame.Bottom + pose.VisibleHeight, t, 1e-3f, $"{what}: that much of him is above the frame's bottom edge");

                // His tail is outside the side edge; the rest of his width is what shows.
                float outside = right ? r - frame.Right : frame.Left - l;
                log.Near(StageMath.CornerOutsideShare * w, outside, 1e-3f, $"{what}: {StageMath.CornerOutsideShare:P0} of his width — his tail — is outside the side edge");
                log.Near(w - outside, pose.VisibleWidth, 1e-3f, $"{what}: …and the rest is the width it reports");
                log.IsTrue(!StageMath.InView(pose.Hidden, facing, frame, pose.Scale), $"{what}: his hidden start is wholly below the frame");
                log.IsTrue(Mathf.Abs(pose.Hidden.x - pose.Rest.x) < 1e-6f, $"{what}: …straight below where he rests (he rises, he does not slide)");

                Rect covers = StageMath.CornerCovers(right, pose, frame);
                log.IsTrue(Mathf.Abs((right ? covers.xMax - 1f : covers.xMin)) < 1e-5f && Mathf.Abs(covers.yMin) < 1e-5f &&
                           Mathf.Abs(covers.width - pose.VisibleWidth / frame.Width) < 1e-5f && Mathf.Abs(covers.height - pose.VisibleHeight / frame.Height) < 1e-5f,
                    $"{what}: what he covers is that box in the frame's lower corner");
            }

        // His own outline: the pose the creator picked — 1.3×, 28 % of the frame wide, 52 % high, two thirds of him.
        StageMath.PeekPose mine = StageMath.Corner(false, MeasuredBody, frame);
        log.Near(StageMath.CornerMaxScale, mine.Scale, 1e-5f, "corner pose: his own outline stands at the full 1.3×");
        log.Near(0.277f, mine.VisibleWidth / frame.Width, 0.003f, "corner pose: …28 % of the frame's width (the pose sheet's number)");
        log.Near(0.52f, mine.VisibleHeight / frame.Height, 1e-4f, "corner pose: …52 % of its height (the height limit)");
        log.Near(0.67f, mine.VisibleHeight / (MeasuredBody.Size.y * mine.Scale), 0.01f, "corner pose: …the top 67 % of him");
        StageMath.PeekPose peek = StageMath.Peek(false, MeasuredBody, frame);
        log.IsTrue(mine.Scale > peek.Scale * 1.5f && mine.VisibleHeight > peek.VisibleHeight * 2f, "corner pose: far larger than a peek — his hands are in the frame");
        StageMath.PeekPose mirrored = StageMath.Corner(true, StageMath.Mirrored(MeasuredBody), frame);
        log.IsTrue(Mathf.Abs(mirrored.Rest.x + mine.Rest.x) < 1e-4f && Mathf.Abs(mirrored.Rest.y - mine.Rest.y) < 1e-5f, "corner pose: CornerRight is CornerLeft mirrored");

        // A wide outline comes down in scale until what shows is 30 % of the frame.
        StageMath.PeekPose wide = StageMath.Corner(false, bodies[3].body, frame);
        log.Near(StageMath.CornerMaxWidthOfFrame * frame.Width / ((1f - StageMath.CornerOutsideShare) * 9.0f), wide.Scale, 1e-4f, "corner pose: a wide outline is scaled down to the width limit");

        // What it covers, against what is read. (Boxes in shares of the frame, y from the bottom.)
        Rect left = StageMath.CornerCovers(false, mine, frame), rightBox = StageMath.CornerCovers(true, mirrored, frame);
        Rect wideCard = Rect.MinMaxRect(StageMath.WideXMin, 1f - StageMath.WideYMax, StageMath.WideXMax, 1f - StageMath.WideYMin);
        log.IsTrue(StageMath.BoxesOverlap(left, wideCard) && StageMath.BoxesOverlap(rightBox, wideCard), "corner covers: a corner bust overlaps a wide card (it is warned about)");
        Rect narrowPost = Rect.MinMaxRect(0.32f, 0.08f, 0.68f, 0.92f), widePost = Rect.MinMaxRect(0.18f, 0.2f, 0.82f, 0.8f);
        log.IsTrue(!StageMath.BoxesOverlap(left, narrowPost) && !StageMath.BoxesOverlap(rightBox, narrowPost), "corner covers: a post in the middle of the frame is clear of both corners");
        log.IsTrue(StageMath.BoxesOverlap(left, widePost) && StageMath.BoxesOverlap(rightBox, widePost), "corner covers: a wider post is not");
        log.IsTrue(!StageMath.BoxesOverlap(left, Rect.MinMaxRect(left.xMax, 0f, 1f, 1f)) && !StageMath.BoxesOverlap(left, Rect.MinMaxRect(0f, left.yMax, 1f, 1f)),
            "corner covers: boxes that only touch do not overlap");
    }

    static void Stance_CornerPlans(Log log)
    {
        var all = new[]
        {
            CharacterPosition.Left, CharacterPosition.Right, CharacterPosition.Center, CharacterPosition.Off,
            CharacterPosition.PeekLeft, CharacterPosition.PeekRight, CharacterPosition.LeanLeft, CharacterPosition.LeanRight,
            CharacterPosition.CloseLeft, CharacterPosition.CloseRight, CharacterPosition.CloseCenter,
            CharacterPosition.CornerLeft, CharacterPosition.CornerRight,
        };
        // Always out, then in — the rule a peek has.
        foreach (CharacterPosition corner in new[] { CharacterPosition.CornerLeft, CharacterPosition.CornerRight })
            foreach (CharacterPosition other in all)
            {
                if (other == corner) continue;
                string to = other == CharacterPosition.Off ? "RiseToCorner"
                          : StageMath.IsPeek(other) ? "DropFromPeek,RiseToCorner"
                          : StageMath.IsLean(other) ? "LeanOut,RiseToCorner"
                          : StageMath.IsCorner(other) ? "DropFromCorner,RiseToCorner"
                          : "SlideOut,RiseToCorner";   // a full position, or a close stance (he slides out at his size)
                log.AreEqual(to, Legs(StageMath.PlanTravel(other, corner)), $"corner plan: {other} → {corner}");

                string from = StageMath.IsClose(other) ? ""   // a close stance is cut to
                            : other == CharacterPosition.Off ? "DropFromCorner,Park"
                            : StageMath.IsPeek(other) ? "DropFromCorner,RiseToPeek"
                            : StageMath.IsLean(other) ? "DropFromCorner,LeanIn"
                            : StageMath.IsCorner(other) ? "DropFromCorner,RiseToCorner"
                            : "DropFromCorner,PopUp";
                log.AreEqual(from, Legs(StageMath.PlanTravel(corner, other)), $"corner plan: {corner} → {other}");
            }
        log.AreEqual("ToCorner", Legs(StageMath.PlanTravel(CharacterPosition.Off, CharacterPosition.CornerRight, inView: true)),
            "corner plan: caught still in view on his way off and wanted as a corner bust, he comes up from where he is");

        log.Near(0.65f, StageMath.CornerRiseSeconds, 1e-6f, "corner plan: he comes up in 0.65 s — his pop-up's time (the creator's pick; the brief's 0.50 s was too quick next to the peek)");
        log.Near(0.50f, StageMath.CornerDropSeconds, 1e-6f, "corner plan: …and is down again in 0.50 s");
        log.IsTrue(StageMath.CornerRiseSeconds > StageMath.PeekRiseSeconds && StageMath.CornerDropSeconds > StageMath.PeekDropSeconds,
            "corner plan: both are longer than the peek's: he travels nearly twice as far");
        log.Near(StageMath.CornerRiseSeconds, StageMath.TravelSeconds(CharacterPosition.Off, CharacterPosition.CornerLeft), 1e-6f, "corner plan: from off stage that is the whole move");
        log.Near(StageMath.CornerDropSeconds + StageMath.PopUpSeconds, StageMath.TravelSeconds(CharacterPosition.CornerLeft, CharacterPosition.Center), 1e-6f,
            "corner plan: to Center it is the drop, then the pop-up (out, then in)");
        log.IsTrue(StageMath.CornerDropSeconds + StageMath.PopUpSeconds <= StageMath.LongestArrivalSeconds + 0.25f,
            "corner plan: …which still lands inside the longest wait a card may have for him (the cap is unchanged for every script)");
        log.Near(1.00f, StageMath.LongestArrivalSeconds, 1e-6f, "corner plan: (the longest arrival the cap is made from is the peek's, as it was)");

        // A tag that catches him dropping out of a corner bust.
        void Leaving(CharacterPosition leaving, CharacterPosition target, bool inView, string wantLegs, bool wantFinish, string what)
        {
            List<StageLeg> legs = StageMath.PlanWhileLeaving(leaving, target, inView, out bool finish);
            log.AreEqual(wantLegs, Legs(legs), $"corner plan: {what}");
            log.IsTrue(finish == wantFinish, $"corner plan: {what} — " + (wantFinish ? "the drop is finished first" : "nothing is finished first"));
        }
        CharacterPosition KR = CharacterPosition.CornerRight;
        Leaving(KR, KR, true, "ToCorner", false, "dropping out of a corner bust and wanted back in it, he comes back up from where he is");
        Leaving(KR, CharacterPosition.Center, true, "PopUp", true, "dropping out of one and wanted at Center — it never grows into an entrance");
        Leaving(KR, CharacterPosition.PeekRight, true, "RiseToPeek", true, "dropping out of one and wanted as a peek");
        Leaving(CharacterPosition.PeekLeft, KR, true, "RiseToCorner", true, "dropping out of a peek and wanted as a corner bust");
        Leaving(KR, KR, false, "RiseToCorner", false, "already out of sight below it and wanted back");
        log.IsTrue(StageMath.IsLeaving(StageLeg.DropFromCorner) && !StageMath.IsLeaving(StageLeg.RiseToCorner) && !StageMath.IsLeaving(StageLeg.ToCorner),
            "corner plan: the drop is a leaving leg; the rise and the come-back are not");

        // The same move as the peek's, given longer: at every share of its time it is as far along.
        for (int i = 0; i <= 20; i++)
        {
            float x = i / 20f;
            StageMoves.Pose rise = StageMoves.For(StageLeg.RiseToCorner, x * StageMath.CornerRiseSeconds, false),
                            peekRise = StageMoves.For(StageLeg.RiseToPeek, x * StageMath.PeekRiseSeconds, false),
                            drop = StageMoves.For(StageLeg.DropFromCorner, x * StageMath.CornerDropSeconds, false),
                            peekDrop = StageMoves.For(StageLeg.DropFromPeek, x * StageMath.PeekDropSeconds, false);
            log.IsTrue(Mathf.Abs(rise.Travel - peekRise.Travel) < 1e-4f && Mathf.Abs(drop.Travel - peekDrop.Travel) < 1e-4f,
                $"corner plan: at {x:P0} of its time the rise and the drop are as far along as the peek's");
            log.IsTrue(Mathf.Abs(rise.ScaleY - peekRise.ScaleY) < 1e-4f && Mathf.Abs(drop.ScaleY - peekDrop.ScaleY) < 1e-4f && rise.Tilt == 0f && drop.Tilt == 0f,
                $"corner plan: …with the peek's own give, and upright ({x:P0})");
        }

        // Led like a peek: he is standing there on the word.
        var cues = new List<PositionCue>
        {
            new PositionCue { Time = 0f, Position = CharacterPosition.Off },
            new PositionCue { Time = 10f, Position = CharacterPosition.CornerRight },
            new PositionCue { Time = 14f, Position = CharacterPosition.Off },
            new PositionCue { Time = 20f, Position = CharacterPosition.CornerLeft, Cut = true },
        };
        ArrivalLead[] leads = ArrivalLeads.Plan(cues, null);
        log.IsTrue(leads[1].Led && Mathf.Abs(leads[1].Seconds - StageMath.CornerRiseSeconds) < 1e-4f, "corner plan: a corner bust from off stage starts early by its rise, like a peek");
        log.IsTrue(!leads[3].Led, "corner plan: …and with ,Cut it is a cut on the tag");
    }

    static void Stance_CornerOnTheRig_Engine(Log log)
    {
        TMPro.TMP_FontAsset savedFont = VisualsRuntimeApplier.CardFontOverride;
        VisualsRuntimeApplier.CardFontOverride = null;
        StageRig rig = BuildStageRig();
        ContentZoneController cz = BuildStageZone(out GameObject zoneRoot, out RectTransform sideZone);
        try
        {
            StageMath.Frame frame = TestFrame;
            StageMath.Body body = StageMath.DefaultBody;
            CharacterPosition L = CharacterPosition.Left, C = CharacterPosition.Center, Off = CharacterPosition.Off,
                              PR = CharacterPosition.PeekRight, CL = CharacterPosition.CloseLeft,
                              KL = CharacterPosition.CornerLeft, KR = CharacterPosition.CornerRight;
            cz.mediaPresentationSystem = rig.Mps;
            rig.Mps.contentZoneController = cz;
            StageMath.PeekPose left = StageMath.Corner(false, body, frame), right = StageMath.Corner(true, body, frame);
            bool AtPose(StageMath.PeekPose pose) =>
                ((Vector2)rig.Presenter.position - pose.Rest).magnitude < 1e-4f && Mathf.Abs(rig.Presenter.localScale.x - pose.Scale) < 1e-5f &&
                Quaternion.Angle(rig.Presenter.rotation, Quaternion.identity) < 1e-3f;

            // Placed on a cut: the pose, at its size, in front of the cards; the stage wide; counted as a corner bust.
            rig.Call("MoveToPosition", Off, (bool?)true);
            List<string> warnings = WarningsFrom(() => rig.Call("MoveToPosition", KR, (bool?)true));
            log.IsTrue(rig.Mps.CurrentPosition == KR && AtPose(right), "corner rig: {Position:CornerRight,Cut} — in the pose, at its size, upright");
            log.Near(StageMath.CornerMaxScale, rig.Presenter.localScale.x, 1e-5f, "corner rig: …1.3×: larger than at a full position");
            log.IsTrue(rig.Mps.IsStageWide && rig.Mps.IsPresenterPeeking && !rig.Mps.IsPresenterClose, "corner rig: …the stage stays wide; he is a small appearance");
            log.AreEqual((int?)StageMath.PeekSortingOrder, rig.Mps.PresenterOrderNow, "corner rig: …at the peek's sorting order (in front of side cards and pictures, behind full-screen cards)");
            log.AreEqual(MugsOnScreen.Corner, (MugsOnScreen)rig.Call("StageState"), "corner rig: …counted as a corner bust");
            log.AreEqual(0, warnings.Count, "corner rig: …with nothing under him there is no warning");
            log.IsTrue((bool)rig.Call("StageIgnoresZoom", ZoomType.In), "corner rig: a zoom is ignored there, as at a peek");

            // The rise: from wholly below the frame to exactly the pose; the frame's bottom edge holds still.
            rig.Call("MoveToPosition", Off, (bool?)true);
            log.IsTrue(rig.Presenter.localScale == Vector3.one, "corner rig: {Position:Off,Cut} from it — gone, his own size again");
            rig.Set("currentPosition", KL);
            object rise = BeginLeg(rig, StageLeg.RiseToCorner, KL, Off);
            log.IsTrue(((Vector2)rig.Presenter.position - left.Hidden).magnitude < 1e-4f && !StageMath.InView(rig.Presenter.position, body, frame, left.Scale),
                "corner rig: the rise starts wholly below the frame, at the lower left");
            PoseLeg(rig, rise, StageMath.CornerRiseSeconds);
            log.IsTrue(AtPose(left) && Mathf.Abs(rig.Presenter.localScale.y - left.Scale) < 1e-6f, "corner rig: …and ends exactly in the pose, unsquashed");
            rig.Set("stageShaped", false);

            // The drop, and out-then-in to everything else.
            Vector3 pos = rig.Presenter.position;
            var args = new object[] { KL, Off, null, null };
            var legs = (List<StageLeg>)rig.Call("PlanStageMove", args);
            log.AreEqual("DropFromCorner,Park", Legs(legs), "corner rig: {Position:Off} drops him again");
            object drop = BeginLeg(rig, legs[0], Off, (CharacterPosition)args[2]);
            PoseLeg(rig, drop, 0f);
            log.IsTrue((rig.Presenter.position - pos).magnitude < 1e-5f, "corner rig: the drop's first frame is the pose he is in");
            PoseLeg(rig, drop, StageMath.CornerDropSeconds);
            log.IsTrue(Mathf.Abs(rig.Presenter.position.x - pos.x) < 1e-4f && !StageMath.InView(rig.Presenter.position, body, frame, left.Scale),
                "corner rig: …and it ends wholly below the frame, straight down");
            rig.Call("EndStageShape");
            rig.Set("currentPosition", Off);
            rig.Call("MoveToPosition", KL, (bool?)true);
            foreach (var (to, want) in new[] { (C, "DropFromCorner,PopUp"), (L, "DropFromCorner,PopUp"), (PR, "DropFromCorner,RiseToPeek"), (KR, "DropFromCorner,RiseToCorner") })
            {
                args = new object[] { KL, to, null, null };
                log.AreEqual(want, Legs((List<StageLeg>)rig.Call("PlanStageMove", args)), $"corner rig: {{Position:{to}}} from a corner bust is out, then in");
            }

            // To a close stance: a cut, at his own layer.
            rig.Call("MoveToPosition", CL, (bool?)null);
            log.IsTrue(rig.Mps.CurrentPosition == CL && !rig.Mps.IsPresenterMoving && rig.Mps.PresenterOrderNow == null, "corner rig: a close stance from a corner bust is a cut");

            // Over text: one warning per tag, and he still shows.
            rig.Call("MoveToPosition", Off, (bool?)true);
            ContentCardEvent statEvt = StatEvent("40%", 1f, EntryDirection.FromRight);
            cz.SetTimeline(new List<ContentCardEvent> { statEvt }, null);
            cz.ShowCard(statEvt);
            log.IsTrue(cz.ActiveCard != null && cz.ActiveCard.transform.parent.name == "ContentZone_Cards_Wide", "corner rig: (he is off and a Stat is up in the wide slot)");
            int before = rig.Get<int>("cornerTextWarnings");
            warnings = WarningsFrom(() => rig.Call("MoveToPosition", KL, (bool?)true));
            log.IsTrue(AtPose(left), "corner rig: over a wide card he still comes up");
            log.IsTrue(warnings.Count == 1 && warnings[0].Contains("{Position:CornerLeft}") && warnings[0].Contains("came up over"),
                $"corner rig: …with one warning that names the tag ({warnings.Count}: {(warnings.Count > 0 ? warnings[0] : "")})");
            log.AreEqual(before + 1, rig.Get<int>("cornerTextWarnings"), "corner rig: …counted for the render report");
            log.IsTrue(cz.ActiveCard != null && !cz.ActiveCard.IsHiding && cz.IsStageWide, "corner rig: …and the card stays as it is (the stage is still wide)");
            cz.ClearForTransition();
        }
        finally
        {
            VisualsRuntimeApplier.CardFontOverride = savedFont;
            UnityEngine.Object.DestroyImmediate(rig.Root);
            UnityEngine.Object.DestroyImmediate(zoneRoot);
        }
    }

    // -----------------------------------------------------------------------
    // The close stance in front: {Position:Close…,Over}
    // -----------------------------------------------------------------------

    static void Stance_OverTilt(Log log)
    {
        StageMath.Frame frame = TestFrame;
        log.Near(6f, StageMath.CloseOverTilt, 1e-6f, "over tilt: a side close stance leans 6° into the frame (the creator's pick; the brief started at 8°)");

        foreach (bool right in new[] { false, true })
        {
            string side = right ? "right" : "left";
            StageMath.Body facing = right ? StageMath.Mirrored(MeasuredBody) : MeasuredBody;
            StageMath.ClosePose upright = StageMath.Close(right, facing, frame);
            StageMath.ClosePose tilted = StageMath.CloseTilted(upright, right, facing, frame);

            log.Near(right ? StageMath.CloseOverTilt : -StageMath.CloseOverTilt, tilted.Tilt, 1e-6f, $"over tilt ({side}): his head leans towards the middle of the frame");
            log.Near(upright.Scale, tilted.Scale, 1e-6f, $"over tilt ({side}): the same size as the plain close stance");
            log.Near(0f, upright.Tilt, 1e-6f, $"over tilt ({side}): (which is upright)");

            // He turns about the point where the middle of his outline crosses the frame's bottom edge:
            // that point of him is where it was.
            var pivot = new Vector2(upright.Rest.x + facing.CentreOffset.x * upright.Scale, frame.Bottom);
            Vector2 inHim = pivot - upright.Rest;   // the pivot, measured from the transform, before the turn
            float rad = tilted.Tilt * Mathf.Deg2Rad;
            var turned = new Vector2(inHim.x * Mathf.Cos(rad) - inHim.y * Mathf.Sin(rad), inHim.x * Mathf.Sin(rad) + inHim.y * Mathf.Cos(rad));
            log.IsTrue((tilted.Rest + turned - pivot).magnitude < 1e-4f, $"over tilt ({side}): what is at the frame's bottom edge stays put — his head comes in, his body does not slide");

            // His head (the top of his outline, above its middle) has moved into the frame, by about a tenth of his height.
            Vector2 Top(StageMath.ClosePose pose)
            {
                var local = new Vector2(facing.CentreOffset.x, facing.CentreOffset.y + facing.Size.y * 0.5f) * pose.Scale;
                float r = pose.Tilt * Mathf.Deg2Rad;
                return pose.Rest + new Vector2(local.x * Mathf.Cos(r) - local.y * Mathf.Sin(r), local.x * Mathf.Sin(r) + local.y * Mathf.Cos(r));
            }
            float moved = (Top(tilted).x - Top(upright).x) * (right ? -1f : 1f);
            log.IsTrue(moved > 0.5f && moved < 1.2f, $"over tilt ({side}): the top of his head is {moved:F2} units further into the frame");

            StageMath.ClosePose none = StageMath.CloseTilted(upright, right, facing, frame, 0f);
            log.IsTrue((none.Rest - upright.Rest).magnitude < 1e-6f && none.Tilt == 0f, $"over tilt ({side}): 0° is the plain pose");
        }
    }

    static void Stance_CloseOverOnTheRig_Engine(Log log)
    {
        TMPro.TMP_FontAsset savedFont = VisualsRuntimeApplier.CardFontOverride;
        VisualsRuntimeApplier.CardFontOverride = null;
        StageRig rig = BuildStageRig();
        ContentZoneController cz = BuildStageZone(out GameObject zoneRoot, out RectTransform sideZone);
        try
        {
            StageMath.Frame frame = TestFrame;
            StageMath.Body body = StageMath.DefaultBody;
            cz.mediaPresentationSystem = rig.Mps;
            rig.Mps.contentZoneController = cz;
            rig.Mps.mediaCanvas = zoneRoot.GetComponent<Canvas>();   // where the dim is built
            CharacterPosition L = CharacterPosition.Left, C = CharacterPosition.Center, Off = CharacterPosition.Off, PR = CharacterPosition.PeekRight,
                              CL = CharacterPosition.CloseLeft, CR = CharacterPosition.CloseRight, CC = CharacterPosition.CloseCenter;
            cz.TryGetOppositeZoneNear(out float near);

            ContentCardEvent Versus() => new ContentCardEvent
            {
                cardType = ContentCardType.Versus, triggerTime = 2f, duration = 0f,
                fields = new[] { "Apple's rule for apps", "Removed.", "Apple's own stores", "A 40% target" },
                primaryText = "Removed.", secondaryText = "A 40% target",
            };
            void Reset()
            {
                rig.Call("FinishHandover", "(test reset)", true);
                cz.ClearForTransition();
                rig.Set("currentPosition", C);
                rig.Call("MoveToPosition", Off, (bool?)true);
            }
            bool Upright() => Quaternion.Angle(rig.Presenter.rotation, Quaternion.identity) < 1e-3f;
            StageMath.ClosePose leftUp = StageMath.Close(false, body, frame, near), rightUp = StageMath.Close(true, body, frame, near);
            StageMath.ClosePose left = StageMath.CloseTilted(leftUp, false, body, frame), right = StageMath.CloseTilted(rightUp, true, body, frame);

            // From off stage, in front of a full-screen card: there on the frame, leaning in, the dim up.
            Reset();
            cz.ShowCard(Versus());
            ContentCard versus = cz.ActiveCard;
            int handovers = rig.Get<int>("handoverCount");
            List<string> warnings = WarningsFrom(() => rig.Call("MoveToPositionOver", CL, (bool?)null));
            log.IsTrue(rig.Mps.IsHandover && rig.Mps.CurrentPosition == CL, "close over: {Position:CloseLeft,Over} with a Versus up — he is in front of it");
            log.AreEqual(0, warnings.Count, "close over: …with no warning");
            log.IsTrue(!rig.Mps.IsPresenterMoving && !rig.Mps.IsPresenterGliding, "close over: …on the tag's frame: no pop-up, nothing travels");
            log.IsTrue(((Vector2)rig.Presenter.position - left.Rest).magnitude < 1e-4f && Mathf.Abs(rig.Presenter.localScale.x - left.Scale) < 1e-5f,
                "close over: …in the close stance's pose, at 1.6×");
            log.Near(-StageMath.CloseOverTilt, LeanOf(rig.Presenter), 1e-3f, "close over: …leaning 6° into the frame");
            log.AreEqual((int?)StageMath.OverSortingOrder, rig.Mps.PresenterOrderNow, "close over: …drawn at the handover's order (above the full-screen cards)");
            log.IsTrue(rig.Mps.HandoverDimSheet != null && rig.Mps.HandoverDimSheet.IsShowing, "close over: …and what is under him is dimmed on that same frame");
            log.IsTrue(cz.ActiveCard == versus && versus != null && !versus.IsHiding, "close over: the Versus is the same card, not hidden");
            log.AreEqual(handovers + 1, rig.Get<int>("handoverCount"), "close over: it is counted as a handover (stage.handovers; its seconds are overSeconds)");
            log.IsTrue((bool)rig.Call("StageIgnoresZoom", ZoomType.In), "close over: a zoom is ignored meanwhile");

            // Every way out of the tilted rest ends upright.
            rig.Call("MoveToPosition", L, (bool?)null);
            log.IsTrue(rig.Mps.CurrentPosition == L && Upright() && (rig.Presenter.position - rig.Left.position).magnitude < 1e-4f && rig.Presenter.localScale == Vector3.one,
                "close over: {Position:Left} — a cut to his mark, upright, his own size");
            log.IsTrue(!rig.Mps.IsHandover, "close over: …and the handover is over (his move follows the normal rules)");

            Reset();
            cz.ShowCard(Versus());
            rig.Call("MoveToPositionOver", CR, (bool?)null);
            log.IsTrue(((Vector2)rig.Presenter.position - right.Rest).magnitude < 1e-4f, "close over: {Position:CloseRight,Over} — the pose at the right");
            log.Near(StageMath.CloseOverTilt, LeanOf(rig.Presenter), 1e-3f, "close over: …leaning the other way: into the frame");
            rig.Call("MoveToPosition", Off, (bool?)true);
            log.IsTrue(rig.Mps.IsPresenterOff && Upright() && !rig.Mps.IsHandover, "close over: {Position:Off,Cut} — gone, upright again, and what was under him carries on");
            log.IsTrue(cz.ActiveCard != null && !cz.ActiveCard.IsHiding, "close over: (the card is still up)");

            Reset();
            cz.ShowCard(Versus());
            rig.Call("MoveToPositionOver", CL, (bool?)null);
            rig.Call("MoveToPosition", PR, (bool?)true);
            log.IsTrue(rig.Mps.CurrentPosition == PR && Upright(), "close over: a cut to a peek — upright");

            Reset();
            cz.ShowCard(Versus());
            rig.Call("MoveToPositionOver", CL, (bool?)null);
            rig.Call("MoveToPosition", CC, (bool?)null);
            log.IsTrue(rig.Mps.CurrentPosition == CC && Upright(), "close over: a cut to the solo close-up — upright");

            // Sliding out: the tilt goes out with him (as a lean's does), then he is parked upright.
            Reset();
            cz.ShowCard(Versus());
            rig.Call("MoveToPositionOver", CL, (bool?)null);
            Vector3 pos = rig.Presenter.position;
            var args = new object[] { CL, Off, null, null };
            var legs = (List<StageLeg>)rig.Call("PlanStageMove", args);
            log.AreEqual("SlideOut,Park", Legs(legs), "close over: {Position:Off} slides him out");
            object slide = BeginLeg(rig, legs[0], Off, (CharacterPosition)args[2]);
            PoseLeg(rig, slide, 0f);
            log.IsTrue((rig.Presenter.position - pos).magnitude < 1e-4f, "close over: the slide-out's first frame is where he stands");
            log.Near(-StageMath.CloseOverTilt, LeanOf(rig.Presenter), 1e-2f, "close over: …as he leans");
            PoseLeg(rig, slide, StageMath.SlideOutSeconds);
            log.Near(-StageMath.CloseOverTilt, LeanOf(rig.Presenter), 1e-2f, "close over: he keeps the lean all the way out (it is not snapped away in view)");
            rig.Call("EndStageShape");
            log.IsTrue(Upright(), "close over: …and once the move is over (or cut short) he is upright");
            rig.Call("PlacePresenter", Off, CL);
            log.IsTrue(Upright() && rig.Get<float>("closeRestTilt") == 0f, "close over: parked off stage he is upright, with no tilt left to carry");

            // The solo close-up in front: upright, dimmed, Center's rule for anything new.
            Reset();
            cz.ShowCard(Versus());
            rig.Call("MoveToPositionOver", CC, (bool?)null);
            log.IsTrue(rig.Mps.IsHandover && rig.Mps.CurrentPosition == CC && Upright(), "close over: {Position:CloseCenter,Over} — in front of it, upright (only the side stances lean)");
            log.IsTrue(rig.Mps.HandoverDimSheet != null && rig.Mps.HandoverDimSheet.IsShowing && ZoneField<bool>(cz, "isPaused"),
                "close over: …dimmed under him, and for anything new the zone follows Center's rule");

            // Refused from a full position, as a handover always is: he cuts to the plain close stance.
            Reset();
            rig.Call("MoveToPosition", L, (bool?)true);
            cz.ShowCard(Versus());
            warnings = WarningsFrom(() => rig.Call("MoveToPositionOver", CL, (bool?)null));
            log.IsTrue(!rig.Mps.IsHandover && rig.Mps.CurrentPosition == CL && Upright() && ((Vector2)rig.Presenter.position - leftUp.Rest).magnitude < 1e-4f,
                "close over: from Left, {Position:CloseLeft,Over} is not a handover — he cuts to the plain close stance, upright");
            log.IsTrue(warnings.Count == 1 && warnings[0].Contains("already on stage"), $"close over: …with one warning ({(warnings.Count > 0 ? warnings[0] : "none")})");
            log.IsTrue(rig.Mps.PresenterOrderNow == null, "close over: …at his own sorting order");

            // …and with nothing on the frame.
            Reset();
            warnings = WarningsFrom(() => rig.Call("MoveToPositionOver", CR, (bool?)null));
            log.IsTrue(!rig.Mps.IsHandover && rig.Mps.CurrentPosition == CR && Upright(), "close over: with nothing on the frame, ,Over does nothing: the plain close stance");
            log.IsTrue(warnings.Count == 1 && warnings[0].Contains("nothing has the frame"), "close over: …with one warning");
        }
        finally
        {
            VisualsRuntimeApplier.CardFontOverride = savedFont;
            UnityEngine.Object.DestroyImmediate(rig.Root);
            UnityEngine.Object.DestroyImmediate(zoneRoot);
        }
    }
}
