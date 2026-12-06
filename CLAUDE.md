# AutoAvatarGen

Unity 6000.3.6f1 (Windows) app that turns a tagged text script into a finished
avatar video: ElevenLabs TTS → timed markers → an avatar "performs" the script
in a recording scene while Evereal VideoCapture records → muxed mp4.

## Pipeline (two phases, both in-app)

1. **TTS** — `TtsGenerationJob` (Assets/Scripts/Tts) splits the script on
   `## SECTION` headings, then renders the voice as **two long takes** and
   slices them back into one file per section (`ChunkedTtsGenerationJob`).
   Output is unchanged: mp3 + `_timed.txt` + `manifest.json` (+ a
   `render_manifest.json` debug trail and the raw takes under `chunks/`) in a
   timestamped *generation folder* under the output library root (PlayerPref
   `AutoAvatarGen.PythonOutputFolder`). The chosen generation is stored in
   PlayerPref `AutoAvatarGen.SelectedGeneration`. Entry points: the in-app TTS
   panel, `--auto-script`, and **MugsTech ▸ TTS ▸ Chunked Pipeline** in the
   editor. `ffmpeg` on PATH (or `AutoAvatarGen.FfmpegPath`) is used for
   loudness and mp3 encoding; without it the pipeline still runs and writes WAV.
   The voice is **eleven_v4** unless the *Voice* row of the TTS panel (or the
   editor window's *Model*) is switched to eleven_v3 — a setting, not a build
   option (`Tts/VoiceModel`; see *Hard-won constraints*).
2. **Recording** — `RecordingSession.Begin()` swaps to `SampleScene`;
   `ScriptFileReader` auto-loads the selected generation and dispatches to
   `MediaPresentationSystem`/`HybridAvatarSystem`, which starts
   `CrossPlatformRecorder` (Evereal). Terminal outcome lands in the static
   `RecordingSession.LastResult` (Saved + path, or Failed + error).

**Tag-only updates** (no credits): the TTS panel's *Load From Generation* /
*Update Tags Only* buttons (cloned from Generate at runtime in
`TtsPanelController.BuildTagEditRow`) re-time an edited script's tags against
the active generation's existing voice — `TagOnlyRetimer` (pure) +
`TagOnlyUpdate` (folder IO). Only `_timed.txt` and `script.txt` are rewritten;
the old ones go to `tag_edits/<time>/`. Narration, `## SECTION` headings,
`{Transition:…}` tags and voiced `[stage directions]` are locked. Times come
from `chunks/` + `render_manifest.json` (exact) or `word_timestamps/`.

**Saved copies**: after a real Generate, the TTS panel copies the whole
generation folder to its *Save copies to* folder (PlayerPref
`AutoAvatarGen.GenerationSaveFolder`, default `Documents/AutoAvatarGen Saves`,
empty = off) as `<yyyy-MM-dd_HH-mm> <Video name>` (`GenerationSave`), then
makes the **copy** the selected generation so tag edits and recordings stay
with it. The output library lists the save folder too. The extra panel rows
(these two, and the *Voice* row above them: model button + v4 stability field)
are cloned from the output folder row at runtime (`BuildSaveRows`), which grows
the panel by three rows instead of touching the scene.

## Headless-style automation (Claude Cowork)

`AutoAvatarGen.exe --auto-script <file>` runs the full pipeline unattended and
quits (driver: `Assets/Scripts/Automation/AutomationRunner.cs`). Use the
wrapper — see the `generate-video` skill (.claude/skills/generate-video):

```
python Automation/generate_video.py path\to\script.txt
```

Real GPU rendering is required, so the window opens and a run takes about the
video's length; there is no true `-batchmode` mode. Each run spends ElevenLabs
credits. One run at a time. `--style classic|handdrawn` picks the Video style
for that run only. The result JSON's `voiceModel` / `voiceStability`
are read from the generation's `render_manifest.json` — the voice the take was
rendered with, so a reused v3 generation says v3 whatever the setting is.

## Script format

Tags (`{Timestamp:"..."}`, emotions, media, …) are documented in
`Assets/Python/script/SCRIPT_TAG_GUIDE.md`. A new tag must be handled in the
parser AND both TTS marker processors AND the guide, or it breaks silently —
and if `StampMarker` gives it a `D=` slot, `TagOnlyRetimer.UnstampDuration`
must turn that back into the authored form.

Worked example — `{Pause:N}`: `KnownMarkers` + an explicit `StampMarker`
branch (C#) and `_ALL_MARKERS` + `_stamp_marker` (Python) stamp it
`{Pause:0.8,T=…}`; no `D=` slot, so `Unstamp` needs no case; it is consumed
in `SegmentSequencer` (via the pure `Tts/PauseInserter`) before any runtime
parser and stripped again in `ScriptFileReader.Dispatch` as a safety net;
the guide covers it in §3/§4/§5/§7; the `Pause_*` self-tests cover it
offline. The `--auto-script` result JSON reports each one in `pauses[]`.

## The evidence-first stage (Mugs off, peek, wide cards)

`{Position:Off}` / `PeekLeft` / `PeekRight` and the devices built on them
(`,Scroll`, logo runs + `Strike`, `{Name}`, Quote `,Photo=` + type-on,
`{Clipping}`, `{Mark}`, `{Timeline:…,Wide}` + `Span`, `{Pop}`, `{Graph}`) are
documented for authors in the tag guide (§4 *"Mugs off stage"* onward). Where
it lives: `Stage/StageMath` (pure: travel plans, leg durations, wide slot,
`StageMeter`, `EmptyStageWatch`), `Stage/StageMoves` (pure: the pose of each
leg), `MediaPresentationSystem.Stage.cs` (the moves, full-frame media, the
meter), `ContentZoneController` (wide zone, runs, marks, strikes),
`Stage/NameOverlay` + `Stage/PopOverlay` (parsed by the pure `Stage/StageTags`,
before any card or media parser sees the script).

- **A stage move is a pose per frame, on `avatarParent`** (`StageMoves`, built
  like `HopMath`: travel that may pass 1 a little, scale X/Y, tilt;
  `ApplyStagePose` puts it on the transform). Nothing else writes that
  transform's scale or rotation, so the Hop / Grow / Shrink and the idle sway
  on the pivot below it keep running under a move and the shadow follows.
  Three things to keep: his size on the stage is `presenterUniform`, never
  read back from `localScale` (it carries the squash); `StageMoves.HoldEdge`
  moves the transform so the line he stands on — his feet, or the frame edge
  under a peek — stays still (the transform's origin is ~0.4 above his feet);
  a `,Cut` that stops a leg must call `EndStageShape`. A departure ends at
  speed, out of sight; an arrival ends on exactly rest.
- **The moves are calm — the creator's eye, not the brief's numbers.** The
  brief asked for nothing longer than half a second, with anticipation and a
  hard landing; on screen that was "way too hyper" for Mugs (he is relaxed; the
  1 s Glide is his reference). The timings in `StageMath` (pop-up 0.65,
  slide-out 0.60, peek and lean 0.40 in / 0.35 out) and the shapes in
  `StageMoves` (`Arrive`: eases up, ~3 % past his mark, a soft give, no dead
  stop; `Depart`: no wind-up, slow off the mark) were picked from a
  side-by-side preview on 2026-11-17. Show a preview before changing either.
- **A stage move is planned from where he is, never from where a move would
  have ended** (`PlanStageMove`, `BeginStageLeg`). A peek or a lean ↔ a full
  position is ALWAYS out, then in (`StageMath.PlanTravel`): Tier 5 first made
  a peek rise straight into `Center` in one leg and the creator rejected it on
  screen ("looks wrong") — don't bring that back.
  A `{Position:…}` during a move never jumps. Caught while LEAVING
  (`StageMath.IsLeaving` / `PlanWhileLeaving`): back to the place he is leaving,
  still in view (`StageMath.InView`), he comes back from where he is (`ToFull` /
  `ToPeek` / `ToLean`, the only use of those legs besides the redirect); for
  anywhere else the running leg carries on untouched (`finishFirst`:
  `StageTravel` resumes that same `StageLegRun` at `run.T`) and the arrival
  follows it. Caught while arriving: he goes back down out of a pop-up, leaves
  through the nearest edge between marks (`ExitFrom`); the squash and lean he
  had are eased away over 0.10 s (`CarryShape`), not dropped. A Left / Right /
  Center tag during an arrival redirects it (`RedirectStageArrival`, planned by
  `PlanStageRedirect`) — the only stage code `MoveToPosition`'s side path
  reaches, and only while `stageMoving`. A Glide
  cut short by another Glide still starts from the mark, as it always has. The `Tier5_*` self-tests
  (`TtsPipelineSelfTests.Motion.cs`) hold every pose to its limits.
- **The side move has two styles, chosen in the main menu** (*Side move*,
  PlayerPref `AutoAvatarGen.SideMove`, 0/absent = Glide, 1 = Dash; read once
  per take in `BeginStageRun`; no tag keyword, like the Hop). Glide is
  `MoveAvatar`, untouched, and must stay the default: every existing video
  re-renders the same until the creator picks Dash. Dash is `Stage/DashMath`
  (pure) applied by `MediaPresentationSystem.Dash.cs` on `avatarParent`, from
  where he is; its turn closes his width and mirrors the sprite at zero.
  `PresenterLandCap` is the longer of `SideMoveSeconds` and
  `StageMath.LongestArrivalSeconds` (a peek's drop + the pop-up), + 0.25 s:
  1.25 s in both styles. The result JSON carries
  `sideMove` and `presenterHolds{count,totalSeconds,longestSeconds}`
  (`Stage.PresenterHolds`, fed by both "Held … for the presenter to land"
  sites). The menu row sits in the Sound card: the Look column is full.
- **The handover — `{Position:…,Over}`** (`MediaPresentationSystem.Handover.cs`):
  from off or a peek he comes up IN FRONT of what has the frame and it stays
  exactly as it is until its own End. Three mechanisms, each easy to break:
  (1) his sprites go to `StageMath.OverSortingOrder` 31200 through
  `SetPresenterLayer` — every stage sorting change goes through it, never
  straight to `SetPeekSorting` — with `HandoverDim` at 31100 under him;
  (2) `ContentZoneController.BeginHandover` sets the zone's flags for his new
  position WITHOUT `PauseTimeline` / `SetStageWide`, which would hide or move
  the card under him, and `ActsOnHandoverCard` lets that card's End through
  Center's skip; (3) `MoveOnStage` skips `DismissActiveMedia`. It ends when
  `StepHandover` sees the card instance and the full-frame media gone (so he
  keeps his layer through the fade), on a new beat (`HandoverNewBeat`, called
  from the card tracker and the media tracker), on `{Position:Off}` / a plain
  peek (`LeaveHandover`: it carries on) or a transition. He keeps the handover's
  layer until the dim has gone (`handoverTail`) — on the first take an image
  that ended on its usual cut left him UNDER the fading sheet for 9 frames;
  an image under him now fades out behind him (`FadeMediaBehindPresenter`,
  before its texture is destroyed; a clip still cuts). Zooms are ignored
  meanwhile (`StageIgnoresZoom`). Both stampers already took a 2nd word on
  `{Position:}`, so `,Over` needed no stamper change — the runtime regex is
  `PositionTagRegex` (a 2nd word other than Cut / Smooth / Over is still not a
  position tag). The result JSON's `stage{}` has `handovers`, `overSeconds`.
- **The lean — `{Position:LeanLeft}` / `{Position:LeanRight}`** is the peek's
  twin at a side edge (`StageMath.IsSmall` = peek or lean; ask that, not
  `IsPeek`, for "a small appearance"). Its pose (`StageMath.Lean`) is tilted
  **35°**, not the brief's 12°: at 12° his whole front was in the frame and he
  read as standing cut off by the edge — the creator chose 35° from take
  frames on 2026-11-17. It is the only position he RESTS at tilted, so a leg
  carries the tilt it starts and ends at (`StageLegRun.TiltA/TiltB`), every
  way out sets him upright (`UprightRotation`), and `PresenterBody` measures
  his outline in `avatarParent`'s own space (a world-space box of a tilted
  sprite is the wrong size). The sprite's outline is not centred on the
  transform and mirrors with `flipX`: a pose that faces the other way is
  computed from `FacingBody`. Lean legs hold the frame's SIDE edge still
  (`StageMoves.HoldSideEdge`) and reuse the peek's shapes. A lean ↔ a full
  position is out, then in, like a peek (also on its own side). The meter
  counts a lean's seconds as peek seconds and its count apart (`leanCount`).
- **The close stance — `{Position:CloseLeft}` / `{Position:CloseRight}`** is
  the side layout of Left / Right shot closer: a place and a size for the
  sprites he has, nothing else (brief `UNITY_STANCES_BRIEF.md`, step 1). The
  pose is `StageMath.Close` (pure): **1.6×**, the bottom 15 % of his outline
  under the frame, his inner edge 3 % of the frame's width clear of the
  opposite side zone, at most a third of him (his tail) outside the frame —
  the scale comes down before either limit breaks. The creator picked 1.6×
  from a sheet of stills on 2026-12-02 (1.4 / 1.6 / 1.8 beside a Stat and the
  largest card); show a sheet before changing a number. Four things to keep:
  (1) **`IsFull` is still the three it was.** A close stance is `IsClose`,
  never full and never wide, so `MoveToPosition` hands every move that touches
  one to `MoveOnStage` and the Glide, the Dash and `GetTransformForPosition`
  never see it; `StageMath.SideOf` gives the full position it is a shot of
  (the edge he leaves through, the sound, the title's and the label's side).
  (2) **It always cuts** — `StageMath.AlwaysCuts(from, target)`: to a close
  stance from anywhere, and from one to Left / Right / Center or the other
  one; `,Smooth` is read as `,Cut` (one log line). Everything that asks
  "is this move a cut?" asks `MoveCuts(from, target, tag)`, not
  `PositionCuts(tag)` alone — the move, `SmoothMoveIsDue` (or a card waits a
  frame for a cut), `NextGlideTime` (or captions stop for it) and the lead plan.
  To Off, a peek or a lean he slides out at his size (the old slide-out), and
  a tag that catches that slide-out always lets it finish (`PlanWhileLeaving`
  reads a slide-out at another size as leaving nowhere).
  (3) **The pose is sized from `ReferenceBody()`, not `PresenterBody()`**: the
  Neutral sprite's outline with the rig at rest
  (`HybridAvatarSystem.TryGetRestOutline`). The emotion sprites differ in
  width by half and the idle sway turns them, so a pose from the showing
  sprite would be a different shot per face. His outline INCLUDES the tail and
  the mug (32 % of the frame's width at scale 1; at Left a third of it is
  already outside the frame) — a rule written as "share of his width" means
  that width. The zone is measured, not assumed:
  `ContentZoneController.TryGetOppositeZoneNear`.
  (4) **Same side, same layout keeps what is up**: `MoveEndsMedia` is false
  for Left ↔ CloseLeft and Right ↔ CloseRight — the card is up and the shot
  cuts closer for his line about it. No zoom there (`StageIgnoresZoom`; a run
  that is open is snapped home on the cut). The meter counts it as Full, plus
  `closeCount` / `closeSeconds` in `stage{}` (`StageMeter.Add(…, close:)`).
  A change of shot is ONE frame for his face too: an emotion written within
  `StageMath.ShotCutBeatSeconds` of one is cut (`HasShotCutNear`, asked next to
  `OnExtremeZoomCut`), and one still animating is landed on the cut
  (`HybridAvatarSystem.FinishEmotionTransitionNow`) — on the first take the
  Crossfade left the old pose's arm fading over him at the new size. A cut
  from a close stance straight to Center lands him behind the closing side
  card (as any `{Position:Center,Cut}` beside a card does): the guide tells
  writers to go back to the plain side first, on the same beat.
  **`{Position:CloseCenter}` — the solo close-up** (step 2) is the third close
  stance: `IsClose`, `SideOf` → Center, so every rule above holds for it and
  only three things are its own. The pose is `StageMath.CloseSolo`: **1.8×**,
  20 % of his outline under the frame, 5 % of the frame's width left of the
  Center mark (his head 4 % left of the middle), his ears at least 12 % down —
  clear of the title strip; picked from a sheet on 2026-12-02 (1.6 / 1.8 /
  2.0, on the mark and 5 % left). The layout is Center's
  (`StageMath.HidesSideCards`: `PauseTimeline`), and Center ↔ CloseCenter
  keeps what is up. **Captions are off the frame at EVERY close stance**
  (their band lies across his chest, tie and mug at that size — the white
  words were lost on the mug in the sheet): `IsPresenterClose` in
  `CaptionOverlay.FrameBare` and `NextCloseStanceTime` in `NextCaptionStop`,
  both, as *Hard-won constraints* asks. The chapter title needs nothing: it
  already treats his real outline as an obstacle. And a cut to a close stance
  FROM THE WIDE STAGE while a card is up puts him at the peek's layer until
  that card has gone (`frontHeld`, as a led pop-up has it): at his own order
  he would stand behind the wide card for the frames it takes to close.
  **`{Position:Close…,Over}`** (step 4) is a handover by the existing rules
  (`CanHandOver`: only from the wide stage) that is ALSO a cut — which needed
  no new mechanism: `MoveOnStage`'s cut branch is the path Hand-drawn already
  takes for every handover (`BeginHandover(…, cut: true)` puts the dim up in
  0 s, `PlacePresenter` sets him at 31200). What had to learn the word: the
  dim's two `IsFull` tests (`BeginHandover`, `StepHandover`) take `IsClose`
  too, and the zone's `centred` flag is `HidesSideCards(target)`. The two side
  stances **lean 6° into the frame** (`StageMath.CloseOverTilt`,
  `CloseTilted`: turned about the point where his middle crosses the frame's
  bottom edge; picked from a sheet of 0 / 6 / 10° on 2026-12-02 — the brief
  started at 8°); CloseCenter stays upright. It is a rest that is not
  upright, like the lean's: `closeRestTilt` remembers it, `PlacePresenter`
  clears it (every placement is upright), and a slide-out that starts from it
  carries the tilt out of the frame (`TiltFromHereTo`) instead of easing it
  away in view — Park then sets him upright. He keeps pose and tilt after the
  handover ends, until the next `{Position:…}` (the brief's rule; the guide
  tells writers to write one).
  The `Stance_*` self-tests (`TtsPipelineSelfTests.Stance.cs`) hold all of it.
- **The corner bust — `{Position:CornerLeft}` / `{Position:CornerRight}`** (the
  stances brief's step 3) is a larger small appearance: `IsCorner`, and through
  `IsSmall` / `IsWide` everything a peek is (the stage stays wide, the peek's
  layer 30500, led, cards never wait, zooms ignored, captions off). Its own:
  the pose `StageMath.Corner` — **1.3×, a third of his outline (his tail)
  outside the side edge**, the top 72 % of him above the bottom edge but never
  more than 52 % of the frame's height, what shows at most 30 % of its width.
  The creator picked that over the brief's 26 / 30 / 34 % (whole outline in
  the frame, the peek's way) from a sheet on 2026-12-02: with the tail
  counted, 30 % is 0.93× — smaller than he stands at Left. It is sized from
  `ReferenceBody()` (`SmallPoseFor`; a peek still measures the sprite that is
  showing). Its legs are `RiseToCorner` / `DropFromCorner` / `ToCorner`: the
  peek's shapes at their own length — **`CornerRiseSeconds` 0.65,
  `CornerDropSeconds` 0.50**, the creator's pick after the first take (at the
  brief's 0.50 / 0.40 the rise's fastest step measured 106–142 px a frame
  against the peek's 70) — always out, then in. `LongestArrivalSeconds` was
  NOT raised for them: `PresenterLandCap` stays 1.25 s for every script
  (corner → full is 1.15 s, inside it). The meter counts its seconds as peek seconds and its
  count apart (`cornerCount`, `MugsOnScreen.Corner`). **It warns when it
  covers text** (`WarnIfCornerCoversText`, once per tag, judged when he
  stands there): an `article_…` capture under him, or his box
  (`StageMath.CornerCovers`) overlapping an X post or the ZONE of a wide card
  — the zone, not the card: a card written on his beat is still sliding in.
  `stage.cornerTextWarnings` counts them. `mediaShownKind` remembers what kind
  of picture has the frame.
- **Arrive on the word: an arrival from off stage starts early, and its tag
  is never moved.** `Stage/ArrivalLeads` (pure) plans it from the PARSED
  times — final by then, so the three timing defences, the `{Pause}` pins and
  the same-beat join are untouched; do not move this into `SegmentSequencer`.
  `PositionMarkerData.startTime` is when the travel starts; `triggerTime` is
  still when the STAGE changes: `MoveOnStage(…, ledUntil)` leaves the media
  dismissal, `PauseTimeline` and `SetStageWide` to `ApplyPendingStageChange`
  on the tag's time (run early, a wide card would glide to its side 0.3 s
  before its own End). `StageChangeIsDue` counts that pending change, or
  media written on the same word would open and be dismissed on one frame.
  The tracker starts him only once he is really off and still (a live clamp
  on top of the planned one). `NextCaptionStop` and `NextCameraStop` use
  `startTime`. `HybridAvatarSystem.ApplyArrivalFaces` puts an emotion that
  would fire during the rise on its first frame as a cut. He lands BEFORE the
  wide card he rose in front of starts to close, so he keeps the peek's layer
  until it has (`frontHeld` / `StepFrontHold`) — without that he stood behind
  it for three frames after every landing (found in frames). Not led: leaving,
  `,Cut`, a move while on screen, under a `{Black}`, a `{Transition}` line,
  the first position. `stage{}` reports `ledArrivals`, `shortenedLeads`.
- **Old scripts must not notice.** Everything is reached only through a new
  `{Position:…}` value, a new tag or a new optional keyword; the side layout,
  the timed `{BigMedia:a+b,4}` row, the plain Quote and the vertical Timeline
  are the old code paths (the disk `Logos/` lookup is for logo RUNS only — on
  the timed row it would turn an old script's text fallback into a logo).
  Keep it that way when adding to a card.
- **"Wide" = Off or peeking** (`StageMath.IsWide`). Side cards then open in
  `ContentZone_Cards_Wide` and lay out through `ContentCard.LayoutScale` —
  the full width's scale, stepped down by `FitWide` until the card's own
  report fits the slot's height (the slot is 44 % wider than the side card but
  hardly taller: on the first real take a wide Compare's source fell off the
  card). The side layout never goes through that fit. `{Image}`/`{Video}` fill the frame by `uvRect` (cover, push-in,
  scroll — the slot never moves, so an image can't show its edge). A wide ↔
  side change ends the media like a change of side; Off ↔ peek keeps it.
- **A full-frame screenshot is never cropped like a photo** (`MediaMotionMath`,
  *"Screenshots at full frame"*; the creator picked both looks from mock-ups of
  their own files on 2026-11-18). The file's NAME decides (`KindFor` /
  `ShotKindOf`), no keyword: `article_…` still fills the frame but STARTS ON
  ITS TOP (`CoverUvKeepTop` — the centred crop cut the masthead off every 4:3
  capture), rests there 1.2 s and then scrolls down at the page's calm rate
  until its bottom is in (`ArticleScroll` / `ArticleScrollProgress`: a
  trapezoid of speed, the same timed or held — the creator asked for the
  scroll after the first take, where a quarter of each capture never showed;
  one that isn't taller than the frame keeps its top and pushes in 2 %, not
  8 %: at 4 % a logo 2 % from the page's edge was clipped); `x_post_…`, or anything found in
  `TwitterPosts/`, is a see-through cut-out and is shown WHOLE (`LayoutPost`):
  the display is re-sized to the post's own bounds (`OpaqueBounds`, measured
  in `PreloadImage` — before the take, never while the recorder runs) and
  centred, and that is the one case a see-through image casts the display's
  shadow (`MediaDisplayShadow.CutoutShownWhole`). A post too tall to read
  whole sits at half the frame's width in a column the frame's height and its
  window travels down (`PostScroll`; a timed one too fast to read is warned
  about with the seconds it needs). The post's 3 % push is the display's
  `localScale` — `EndPostScale` puts it back; nothing else scales that rect.
  Full frame only: the side slot, `{BigImage}` and an explicit `,Scroll` are
  the old paths. `mediaIsFullFrame` stays true for a post (it has the frame:
  the handover, the run's cut and the empty-stage watch all read it).
- **`{Mark}` has a second target: a picture that came with a marks file**
  (`Stage/MarkSidecar`, `Stage/PictureMarkLayer`, `Stage/PageRoute`,
  `MediaPresentationSystem.Marks.cs`; brief `UNITY_EVIDENCE_EDITING_BRIEF.md`,
  step 1). With no Document / Excerpt / Clipping open,
  `ContentZoneController.ApplyMark` hands the tag to the `{BigImage}` that is
  up (`BigImageCard.MarkPicture`) or to the full-frame `{Image:}` on the media
  slot (`MediaPresentationSystem.MarkPicture`); neither → the warning it always
  gave, plus a hint. **The engine never finds text in a picture**: the
  rectangles are `<name>.marks.json` beside the picture — found from the path
  the picture RESOLVED to (`MarkSidecar.PathFor`), never by a second lookup —
  read in `PreloadImage` (`NotePreloadedMarks`) with its own JSON reader
  (JsonUtility can't hold a list of lists, and the tests run offline). No file
  = the old paths exactly: not even a layer is made. To keep:
  (1) **One mapping.** Every way a picture has the frame only ever writes a
  `uvRect`, so `MediaMotionMath.PictureToDisplay(pixels, image size, uvRect,
  display size)` places a mark under all of them (cover, kept top, scroll,
  push-in, a post's bounds). The layer is a CHILD of the display, as the
  Hand-drawn outline is — that carries what is NOT in the uvRect: the entry
  slide, the fade, an X post's `localScale` push. Clipped in code
  (`ClipToDisplay`), no mask.
  (2) **The route.** A scrolling page with marks written for it
  (`ContentZoneController.MarksAhead`, read when the picture opens, up to the
  first card that opens) goes to each mark instead of from its top to its
  bottom on its own clock: `PageRoute.Plan`, positions in slot heights like
  every scroll; the mark's lines at `MarkRestsAt` (40 % down), there
  `LeadSeconds` (0.3 s) before the word, never above `MaxPerSecond` (twice the
  calm rate). A mark too far to reach in time makes the page LEAVE EARLIER
  (the backward pass); what still can't be made is late — never faster, never
  a jump. With time to spare it goes calmly and as late as that allows, and it
  rests after the last mark. Its clock keeps to the VOICE's (the marks fire on
  it) but runs on the frames and only leans toward it (`PageRoute.FollowVoice`):
  `AudioSource.time` moves in audio-buffer steps, and read directly the page
  went down in steps of 2–7 px a frame instead of an even 4.3 (measured on the
  first take's frames) — don't read a position off the voice clock. A plain
  `,Cut` picture and Hand-drawn take the same route in page-down
  jumps (`PositionPaged`). No mark written for the page = no route = the
  scroll it always had.
  (3) **A mark never lands off screen**: `PictureMarkLayer.Step` lands a
  waiting mark only when all its lines are `FullyInView` — or when the page has
  no travelling left (then clipped, with a warning). The result JSON's
  `marks[]` has `waitedSeconds` / `shown` per picture mark.
  (4) **The look is decided per MARK, from the picture**: `MarkSidecar.Brightness`
  under its rectangles, measured in `NotePreloadedMarks` (< 0.45 = dark) — a
  light page can carry a dark headline bar (the lab's MacRumors capture does).
  Light: a filled band through `Resources/Shaders/UIMultiply` — the UI's
  ordinary blend lays the colour OVER the words and they go pale (the text
  cards never needed it: they draw the marker behind their own text). Dark: a
  faint band laid over, and a 5 px underline. The creator picked both from a
  sheet on 2026-12-04; show a sheet before changing either. **The project
  renders in linear colour space and the sheet was composed in gamma space**:
  the shader mixes in gamma and converts for the multiply, and
  `PictureMarkLook.DarkBandAlpha` turns the sheet's 22.5 % into the alpha that
  gives that band under linear blending (0.04). Don't retune either by eye
  without frames from a take.
  (5) Limits: 5 marks a picture (`MarkSidecar.MaxMarksShown`; a card keeps its
  3); the phrase is matched by `MarkSidecar.Normalise` (no case, spaces as one,
  curly quotes straight) against the FIRST sentence that contains it; not in
  the side slot (refused with a warning). A mark lands the way its picture was
  opened (`TagCut.MediaEntersOnCut`; the card's `Animated`). The `Marks_*`
  self-tests hold all of it.
- **The pointer — `{Point:"phrase"}` / `{Point:x,y[,Circle]}` … `{Point:End}`**
  (`Stage/PointerMath` pure, `Stage/PicturePointer`, `StageTags.ParsePoints`,
  `MediaPresentationSystem.Point.cs`; the evidence-editing brief's step 2): one
  arrow or ring at one spot of the picture or clip that is up — the media slot
  (full frame or side slot, image or clip) or the `{BigImage}` that is up
  (`ContentZoneController.ActiveBigImage` first). It is the marks' sibling and
  uses their mapping: a CHILD of the display, its spot found each frame by
  `PictureToDisplay` (a place is percent of the WHOLE picture; a phrase is a
  sentence of the picture's marks file — no file, no phrase: the warning says
  to give the place in percent). To keep:
  (1) **It is made only when a `{Point}` lands**, and a picture's route is
  planned only when the script has one (`pointMarkers != null`) or the picture
  has a marks file — a script without either takes none of these paths.
  (2) **The look is the creator's pick from a sheet (2026-12-05)**: the large
  arrow (260 px, 45°), the small ring (100 px radius); a white edge and a soft
  shadow (`CardLook.Ink(white)` / `CardLook.Shadow`: an ink edge and no shadow
  in the paint look); the colour is `ContentCardUIBuilder.AccentColor` — the
  cards' accent, VIOLET on the Violet Doodles backdrop. The creator was shown
  coral beside it and did not choose: it is one line to change, ask first.
  (3) **Where the arrow goes** (`PointerMath`): at a place, from the side with
  more room (from below only when it would leave the display above); at a
  phrase, at the END of its first line from the upper right — a line of text
  ends at the column's margin, and from the left the arrow lies on the words
  before the phrase (seen on the sheet). The tip stops `TipGap` short: it
  never covers what it points at. The side is chosen ONCE, when it lands — not
  per frame, or it would flip sides as a page scrolls.
  (4) **It joins the route like a mark** (`RouteStops(…, pointsAhead, …)`,
  `PointsAhead`) and, like a mark, waits for its spot to be in view while the
  page still travels. A `{Point}` written on its picture's own word fires
  before the picture is up: the tracker holds it `PointWaitsForPictureSeconds`.
  (5) **On a clip it marks a place on the frame, not a thing** — a moving clip
  slides its subject out from under it (PhoneOpen: ~45 px a second); the guide
  tells writers to take it away within a second or two.
  (6) The tag: `KnownMarkers`, `_ALL_MARKERS`, an explicit branch in both
  `StampMarker`s (the time last: `{Point:62,40,Circle,T=…}`), no `D=` slot, no
  `,Cut` (it takes its cut from its picture — not in `TagCut`'s families). The
  runtime regexes read the place's two numbers BEFORE the stamp; the stamp is
  `TagBeats.StampPattern`'s as ever. `{PointCard}` is still the emotion. The
  `Point_*` self-tests hold it; the Python side is checked by running
  `_stamp_marker` on the same table.
- **The fact sheet — `{Facts:"Title","Label=Value;…","source",duration|Start[,Left|,Right]}` … `{Facts:End}`**
  (`ContentCards/FactsMath` pure, `ContentCards/FactsCard`; the evidence-editing
  brief's step 3): a SIDE card (not in `IsFeatureCard`, so opposite Mugs, hidden
  at Center, wide and centred while he is off, through the wide fit) — a title
  over an accent rule, two to five rows (label regular on the left, value bold
  on the right, on one baseline, a hairline between rows), the source beneath.
  The rows field is read as `GraphMath.Parse` reads a Graph's (`;`, then the
  FIRST `=`), but a value is text, never a number: nothing counts up, nothing is
  formatted. To keep:
  (1) **The look is the creator's pick from a sheet (2026-12-05, "A, ruled")**:
  type grows as rows drop — value 84 / 68 / 56 / 48 and label 48 / 44 / 42 / 40
  reference px for 2 / 3 / 4 / 5 rows (`FactsMath.ValuePx` …). Show a sheet
  before changing a size, the rule or the row treatment.
  (2) **One value size per sheet.** It comes down to the five-row size until
  every label and value share a line; a pair that still doesn't fit wraps (the
  value inside 66 % of the width, the label in the rest), and only more than two
  lines shrinks the type further, to its floors (40 / 36), with a warning in the
  card's report. The brief said "wraps, then shrinks": the creator was shown
  this order with the sheet and picked the sheet.
  (3) **The five-row group is 593 reference px and must stay under ~607** — the
  most the WIDE slot holds at the smallest scale its fit may use (inner height
  641 px at 1.053). In the wide slot the height is `FitWide`'s to answer; the
  card shrinks its own type for height only where no smaller scale will come
  (`heightIsMine`: the side card, or the wide fit at its floor) — both at once
  gave a card that was neither the sheet's size nor the fit's.
  (4) **The hairline is opaque paper with 16 % ink in it**
  (`Color.Lerp(paper, ink, HairlineInk)`), not a see-through line: the take
  blends in linear space, where a see-through dark line comes out paler than the
  sheet (the marks' lesson). Through `CardLook.Ink` it is solid ink in the paint
  look, and the rule is `AccentColor`.
  (5) **No animation of its own** — the card's entrance is its only motion, so
  it overrides neither `Show` nor `Hide`; a cut and Hand-drawn come from the
  base class.
  (6) Registered in: `ContentCardType.Facts` (the END of the enum), the parser
  (strip pattern, both End lists, `FactsRegex`, `ExtractFacts`), the
  controller's factory and `s_LoggedShown`, `CardEntryAnimator.IsLaterSideCard`
  (it slides like a Stat), `TagSfxPlayer` (a Stat's sound), `KnownMarkers` /
  `_ALL_MARKERS`, the End list and the card list of both `StampMarker`s,
  `UnstampDuration`, `TagCut.CardFamilies` / `_CUT_FAMILIES`, the `CutTags`
  table, the guide. The `Facts_*` self-tests hold it; the Python side is checked
  by running `_stamp_marker`.
- **The standing chapter label — main menu *Show chapter titles*: Off / Title /
  Title + label** (`Chapters/ChapterTitles` pure, `ChapterTitleController`; the
  evidence-editing brief's step 4). No tag: with *Title + label* a chapter's
  title does not leave — the SAME block (capitals + pips), scaled down and at
  part strength, stands in the top left corner until the next chapter's title
  takes its place. *Title* is the default and renders every take as before. To
  keep:
  (1) **Two stored values, not three in one.** `AutoAvatarGen.ShowChapterTitles`
  stays 0 / 1 — every build asks `== 1`, so a 2 in it would read as Off — and
  `AutoAvatarGen.ChapterLabel` (1 = label) rides beside it
  (`ChapterTitles.ModeOf` / `PrefsFor`; the row cycles `CurrentMode`). Read once
  in `ChapterTitleController.Create`.
  (2) **The look is the creator's pick from a sheet (2026-12-06)**: top left,
  4 % in from both edges, capitals 2.2 % of the frame's height (the title's are
  3 %), 60 % strength (`LabelInset` / `LabelCapShare` / `LabelStrength`). The
  sheet was composed in LINEAR space, so its 60 % is what `CanvasGroup.alpha`
  0.6 gives on a take. Show a sheet before changing any of the three.
  (3) **How a title becomes the label.** At the LEFT it shrinks into the corner
  beside it over 0.5 s, in place of its fade-out (`SettlesInPlace`,
  `BeginSettle`). From the centre or the right it would sweep across the top of
  the frame — Mugs's moves were found "too hyper" at that speed — so that title
  fades out as it always did (frame for frame the title of *Title* mode) and
  the label fades in at the corner after it (`StartLabel`); so does the label of
  a title that was hidden early or found no spot.
  (4) **It is not an event.** `IsShowing` — what `CaptionOverlay.FrameBare`
  asks through `IsChapterTitleShowing` — is the TITLE's time only: a settling
  title counts for the 0.3 s its fade-out would have taken, so it is 3.05 s
  with a label and without. `NextDue` is untouched. Do not add the label to
  `FrameBare`, `NextCaptionStop` or `NextCameraStop`.
  (5) **Off the frame AT ONCE under anything that takes it, back over 0.3 s**
  (`LabelBlockers`, `LabelClock`): the brief's list — `{Black}`, a transition
  (`IsBusy`), a full-screen card, full-frame media (`IsMediaFullFrame`, an X
  post too), the `{Zoom:ExtremeIn}` close-up — plus what the frames asked for:
  a close stance (his head is in that corner), the `{Echo}` line, a `{Pop}` and
  a handover (the label would stand bright on a softened or dimmed frame), and
  what stands in the corner (`LabelObstacle`: Mugs's outline, a held image —
  NOT the side card: it sits under the band, and the bounding box of a card
  tilting in crossed the corner for two frames, so the label blinked). It is
  stepped in `LateUpdate`, after every tracker of the frame, so the thing that
  takes the frame is never drawn under it. Two more rules came from the first
  take's log: **it comes back only onto a frame that stays free for 2 s**
  (`LabelMayShow`, `MediaPresentationSystem.NextFrameTaker` — every scripted
  thing of the list above, read from the parsed markers; between a clipping run
  and a clip 0.9 s apart it blinked in and out), and **it ends when the next
  chapter's opening starts** (`ChapterEnd`: that transition's start, or the
  Timestamp when there is none — it flashed up for 0.2 s between the
  transition's reveal and the next title). A title at the left settles only
  onto a frame that stays free (`settleRefused`: else it fades as always). A
  new frame-taker must join `LabelBlockers` AND `NextFrameTaker`; step 5's end
  screen is the next one.
  (6) **The corner is asked every frame for the length of the video, so the
  check makes no garbage**: Mugs's renderers are looked up once a second and
  each sprite's outline is measured once (`CachedOutlineWorld` —
  `Sprite.vertices` copies the mesh on every call). The title's own
  `Obstacles()` allocates and runs for 3 s a chapter; don't call it from the
  label.
  (7) The result JSON has `chapterLabel{enabled, shownSeconds}`
  (`ChapterTitles.LabelReport`; seconds at half strength or more). No label in
  Hand-drawn (no title there). The `Label_*` self-tests hold it.
- **The end screen — `{EndScreen:15}`, the script's last tag** (`Stage/EndScreenMath`
  pure, `StageTags.ParseEndScreen`, `Stage/EndScreenOverlay`,
  `MediaPresentationSystem.EndScreen.cs`; the evidence-editing brief's step 5): a
  closing layout held N seconds (5–20, clamped) after the voice, with empty
  framed slots for what YouTube lays over a video's last seconds. To keep:
  (1) **It starts when the VOICE has run to its end, not on its stamp**
  (`TrackEndScreen`: a voice that played to within 0.5 s of its clip's length —
  the recorder's stop-and-restart of the first Play() never trips it). On that
  frame `ShowEndScreen` ends whatever is up — the list a transition's cover
  clears, but in the open, every call a cut — cuts Mugs to
  `EndScreenMath.Stance` (CloseLeft, the stage's own always-cut path, the
  emotion he has) and shows the overlay. Nothing moves after that but his idle
  sway: `IdleDrift`'s `Bare`, `CaptionOverlay.FrameBare` and the chapter label
  (`LabelBlockers.EndScreen`) all ask `IsEndScreenShowing`, and
  `NextCameraStop` / `NextFrameTaker` list `EndScreenTime`.
  (2) **The layout is the creator's pick from a sheet (2026-12-06, "(b) Close,
  one video")**: one video element 806 × 454 px at (859, 178) and the round one
  298 px at (1113, 666) on a 1920 × 1080 frame, WATCH NEXT over them in the
  chapter title's type — stored as shares of the frame; a slot is its element
  plus a 10 px frame. YouTube publishes no element sizes: these are what
  creators measure, and the creator checks them in Studio. Show a sheet before
  changing one.
  (3) **A take grows by exactly the tag's seconds.** `HasActiveTrailingVisual`
  has `EndScreenHoldsTheTake` (N + `EndTailSeconds`) and `TakeLoudness.InTail`
  is extended by the same N, so the take is voice + N + its 2 s tail; the
  layout stays up to the last frame. 20 + 2 s is inside the recorder's 30 s cap
  on a trailing hold (`CrossPlatformRecorder`, not to be touched).
  (4) **The tag is parsed FIRST in `ProcessScriptWithMedia`**, before
  `BeginFolderPreload` and `TakeLoudness.Begin`: the bed is planned and the mix
  measured before any other parser runs, and both read
  `EndScreenPlan.Seconds` (0 = none). The bed is planned for voice + N; after
  the voice the playlist carries on and the end fade's "seconds since the last
  word" is shifted by N (`EndScreenMath.SinceLastWordForFade`) — in
  `BackgroundMusicPlayer.UpdateFolderPlayback` AND in `TakeLoudness.MeasureMix`
  (N more seconds of mix, the same shift passed as `MixSlice`'s last word), so
  what is measured is still what plays. **With 0 every one of those
  expressions is, to the bit, what it was** (`EndScreen_BedFadesAtItsEnd`);
  `TakeLoudnessMath` and `ListenerGain` are untouched. The bed does NOT rise
  once the voice has stopped: that would be a second envelope in `BedVolume`,
  inside the loudness chain — left alone, the creator was told. Single-track /
  preset music (modes 2 / 3) still stops when the voice ends.
  (5) **It is not a ContentCard**: no entry slide, tilt or idle float — the
  slots must sit where `endScreen.slots` says for as long as YouTube's elements
  lie on them. `FitToFrame` measures the frame once, at `Show` (a mirrored
  canvas flips the layout's own X, as the chapter title does).
  (6) **The look goes through `CardLook`**: `Paper(shade)`, `Ink(paper)`,
  `CastsShadows`, and two questions added for it — `Corner(14)` and `Line(6)`
  (`VideoStyleProfile.OutlineOr`, in `Style_ClassicIsPassThrough`). The round
  slot is round in every style. `EndScreenSprites` draws fill, frame and shadow
  from one distance function, because `StyleSpriteFactory`'s shadow clamps its
  radius at 64 and has no ring.
  (7) The tag: `KnownMarkers`, `_ALL_MARKERS`, an explicit branch in both
  `StampMarker`s (`{EndScreen:15,T=…}`, the seconds as written, no `D=`). Its
  parser enforces "last": tags after it are dropped with a warning, words after
  it stay (they are in the voice) with another. The result JSON has
  `endScreen{start, seconds, slots[{kind, x, y, w, h}]}` (null without one).
  The `EndScreen_*` self-tests hold it; the Python side is checked by running
  `_stamp_marker`.
- **`{Position:Off,Cut}` waits for a picture that will cover him**
  (`CoverIsComing` / `StepCoveredExit`, `MediaPresentationSystem.Stage.cs`).
  Cut on the tag he vanished two frames before the clip had started to ease
  in — the creator saw him blink out of an empty stage. With an image or clip
  that FILLS the frame (not an X post) written within `CoverBeatSeconds` of
  the tag, `currentPosition` is Off at once (the stage is wide, the media
  goes full frame) but the transform is left where it is until the media's
  entry has landed (`mediaEntrySequence` done, alpha 1), then `PlacePresenter`
  — or after `CoveredExitMaxSeconds`, a `{Black}`, a transition, or any other
  `{Position:…}` (`FinishCoveredExit` runs first in `MoveOnStage`). Only from
  Left / Right / Center at his own sorting order (a peek, a lean and a
  handover are drawn in FRONT of the media), never under a transition's cover
  (`underTransitionCover`). A smooth `{Position:Off}` still slides out.
- **Cards wait for an arrival, never for him leaving** (`StageMath.CardsWaitFor`),
  and `ShowMedia` waits ≤3 frames while `StageChangeIsDue()` — the media
  tracker runs before the position tracker, so media written under a
  `{Position:Off}` would otherwise land in the side slot and be dismissed.
- **A peek is drawn at sorting 30500**: in front of the card zones (30000),
  behind the feature zone (31000). His pop-up uses the same order while he
  rises, so a wide card closing on that beat fades behind him, not over him. `NameOverlay` 30600, `PopOverlay` 31300
  (under captions 31400, Echo 31500, black 32000).
- **His screen time is measured, not inferred**: `StageMeter` steps on voice
  time; `Covered` (black, `,bigCenter` headline, Clipping) is not on screen.
  The take logs `[Stage] Mugs on screen 41.2 % of 312.4 s (off 6 times)` and
  the result JSON carries `mugsOnScreenShare`, `mugsPeekShare` and `stage{}`.
  Off with nothing on screen for >3 s is the one fault it warns about.
- **Runs are sized once, read ahead** (`ContentZoneController.AnticipateRun`):
  a logo grid, a wide timeline and a clipping pile know their whole run when
  they open, so nothing re-flows on a beat (an item lands once — the opener's
  catch-up and the tracker can both reach it). `{Mark}`, `{BigMedia:Strike}`
  and `{…:End}` act on the card that is up and pass a `{Pop}`; a NEW card waits
  behind it, and then so does everything written after that card (order kept).
- **A baked stamp is `TagBeats.StampPattern`, not any `T=digit`.** A `{Graph}`
  label like `ChatGPT=400M` would otherwise be shifted onto the take's clock.
  `SegmentSequencer._TPattern` is that same pattern (the join's indices rely
  on it); it matches the identical 5,746 stamps in the 272 real timed files.
- **The Versus sign is one keyword list in six places.** ≠ is the default;
  `Vs|Equals|Greater|Less|Plus|Or|Arrow|Approx|Times` is spelled out in
  `VersusTypography.SignKeywordPattern` (the card parser's two regexes use it
  or repeat it), in `TtsScriptProcessor` (`KnownMarkers` and `StampMarker`'s
  keyword list) and in `elevenlabs_tts_processor.py` (`_ALL_MARKERS` and
  `_stamp_marker`). A sign added to one and not the others is a tag that is
  recognised but not stamped, or stamped but not parsed. `Versus_Signs` holds
  the C# sites together and `Versus_SignsOnTheBadge` checks each glyph is in
  the card font; the Python side is checked by running `_stamp_marker`.
- **A new tag still needs all of**: runtime parser, `KnownMarkers`,
  `_ALL_MARKERS`, both `StampMarker`s, `TagOnlyRetimer.UnstampDuration` when
  it has a `D=` slot, the guide — `Tier4_*` in the self-tests is the template.
  A new card / picture / overlay family also takes `,Cut`: add it to
  `TagCut`'s families and `_CUT_FAMILIES`, end its marker patterns with
  `CutWord` / `_CUT`, and add it to the `CutTags` table (`Cut_*`).

## Video style (Classic / Hand-drawn)

A whole video is made in one **Video style**: *Classic* (the look of every
video so far, and the default) or *Hand-drawn*. Chosen in the main menu
(*Video style*, the first row of the Look card; PlayerPref
`AutoAvatarGen.VideoStyle`, 0 / absent = Classic, 1 = Hand-drawn), or for one
automated run with `--auto-style classic|handdrawn` (`generate_video.py
--style`), which is held in memory (`VideoStyle.RunOverride`) and never
written to the pref; any other word fails the run at stage `setup`. No tag and
no keyword names a style — the same script works in both. The result JSON
reports `videoStyle`.

- **One profile, asked — never `if (handDrawn)`.** `Style/VideoStyle.cs`
  (pure): the take's `VideoStyleProfile` (`VideoStyle.Active`) answers what
  the systems ask — `Motion(seconds)`, `PositionCuts(cut)`, … **Classic
  answers every question with what the code did before the question
  existed** (a number comes back unchanged, a switch keeps its value);
  `Style_ClassicIsPassThrough` holds that. Something new that differs by
  style is a new question on the profile whose Classic answer is the old
  constant — and a line in that test.
- **Read once per take, before the scene loads**: `VideoStyle.BeginTake()` in
  `RecordingSession.Begin()`. Not in `BeginStageRun`, where Side move is read:
  the presenter's shadow, the card animator and the backdrop are built while
  the recording scene loads, before any script is parsed. `BeginStageRun`
  logs it; nothing re-reads the pref during a take.
- The menu row is built at runtime like Side move (`MainMenuController.Stage.cs`)
  and sits in the Look card, which had room for exactly one more row
  (measured: 768 of 784 px with it; the Sound card's column would need 829).
- **Hand-drawn is cuts only — by going down the paths a cut already took.**
  `PositionCuts(tagOverride)` in `MediaPresentationSystem` replaces every
  `hardCutOverride ?? useHardCuts`, so `,Smooth` cuts, `ArrivalLeads` leads
  nothing (a cut is never led), nothing waits for him to land and the stage
  takes `PlacePresenter`, the branch `,Cut` always took. The camera:
  `StartZoomEase` sets the framing on the frame when `!CameraEases` (steps,
  Out, the `,D=` release, the way back under a big card); a Pullback holds
  still. Emotions are forced to `Cut` in `TrackEmotionsByTime`; idle sway and
  `IdleDrift.Begin` are gated. `{Image:}`/`{Video:}` take the media run's cut
  branch in `ShowDisplayOnStage`; no push-in; a scroll goes through
  `MediaMotionMath.PageDownProgress` (same page at the same moments, in jumps
  of ≤ 0.8 frame). **`{Transition}` is deliberately left as it is** (the
  creator, 2026-11-27: transitions won't be used in Hand-drawn scripts) — so
  `ScreenTransitionController.TotalSecondsFor`, which `SegmentSequencer` sizes
  a section break's silence with, is untouched and the audio is the same in
  both styles.
- **A card learns the style only through `ContentCard`**: `Animated`,
  `Anim(seconds)` (every animator duration already comes through it),
  `Settled(age)` (an entrance that has started is over: age → 1e6) and
  `HideOnCut()`. The rule the creator chose (2026-11-27) is **one tag, one
  frame**: everything a tag shows is there at once (staggers collapse — timed
  BigText lines, Graph bars, the Versus sign), while things written as
  separate tags still land on their own words. A new card animation must read
  its age through `Settled` and its lengths through `Anim`, and a `Hide`
  override must start with `if (HideOnCut()) return;` — `HideOnCut` calls
  `OnHideComplete` before it returns, which is safe because all three callers
  in `ContentZoneController` set the callback first and do nothing after
  `Hide` (the queue then swaps cards on one frame instead of leaving a bare
  frame between them). Pure helpers carry a flag instead of asking the global:
  `ClippingTypography.Pile.Animated`, `DimEnvelope(peak, fadeIn, fadeOut)`.
  The wide Quote's type-on is not motion in this sense: it keeps following
  its own menu switch.
- **One tag can take the cut on its own: `,Cut` as its LAST word**
  (`Style/TagCut.cs`, pure; the creator, 2026-12-02: cuts live in the
  script, tag by tag, in Classic). A card, `{Image:}` / `{Video:}`,
  `{Name:}` or `{Pop:}` written `…,Cut}` is shown as Hand-drawn shows it —
  whole on its frame, gone on the frame it ends — and nothing else changes,
  never *when*. It goes down Hand-drawn's own paths, never a second
  implementation: `ContentCard.Animated` / `Anim` / `Settled` / `HideOnCut` /
  `NewDimEnvelope` / `PlaysMotionSounds` are per card (`!cut &&
  VideoStyle.Active.CardsAnimate`); `ContentZoneController` calls `SetCut`
  before `Initialize`; the four dimmed cards rebuild their envelope in
  `OnCutChanged` (it is built in BuildUI, before the cut is known);
  `MoveToZone` never travels for a cut card. Media: `TagCut.MediaEntersOnCut`
  / `PicturePushesIn` / `PageScrollsInSteps` in `ShowDisplayOnStage` — a
  plain `,Cut` picture holds still and pages down, `,Push,Cut` (Image /
  BigImage) keeps Classic's push-in and smooth scroll. Over a cut card or
  picture (`,Over`) the dim goes on its frame (`handoverUnderCut`,
  `HandoverUnderCutAway` — StepHandover runs in Update, before the trackers,
  and on the first take left one frame of dim over nothing) and an image
  doesn't fade behind him. A cut card is DRAWN on the frame the tracker makes
  it, before its first Update: the four dimmed cards put their layer up in
  `Show` (`if (IsCut) ApplyDim()`) — on the first take the Versus and the
  BigText came one frame without their dim. Hand-drawn has the same one-frame
  gap (its full-screen cards' first frame) and was left as it renders. Name: `LabelMotion`; Pop: `runCut`, from the
  run's FIRST phrase — every run takes its opener's cut; a `,Cut` on a later
  item, an End or a `{Mark}` is accepted and changes nothing.
  **How old scripts are kept:** each runtime parser first takes the trailing
  words off its own families (`TagCut.TakeCards` / `TakeMedia` / `TakeNames`
  / `TakePops`, remembered by the tag's start index), so every regex sees the
  text it always saw; both stampers peel them (`TagCut.SplitTail` /
  `_split_cut_tail`), stamp the bare tag as ever and put them back last;
  `KnownMarkers` / `_ALL_MARKERS` take an optional `CutWord` / `_CUT` at each
  card's end (a two-line card would otherwise be read aloud);
  `UnstampDuration` needs nothing (the words ride in the tag's tail).
  `{BigMedia:Strike,Cut}` is still a strike of the logo called Cut. A new
  card family must join `TagCut.CardFamilies` and `_CUT_FAMILIES`. The
  `Cut_*` self-tests hold all of it; `VideoStyleProfile` is untouched.
- **The sounds of a move are not heard in Hand-drawn** (`PlaysMotionSounds`:
  the stage's whoosh / pop, a Stat's count clicks). A tag's own sound (card
  in, BigText line — once per frame when several lines land together —,
  clipping paper) plays in both styles.
- **Hand-drawn's look is the *paint look*, and a card asks for it through
  `CardLook`** (`ContentCards/CardLook.cs`): `Paper(c)`, `Ink(c)`,
  `Accent(c)`, `Highlight(c)`, `Shadow(c)`, `Shape(radius)`, `Outline(box)`,
  `LayerClear` / `LayerAlpha(a)` / `OnLayer(c)`, `Page(card)`, `Textured`.
  Each takes Classic's own value and gives it back unchanged in Classic, so
  the card code reads as it always did. In the paint look: white opaque fill,
  a 4 px black outline (a Sliced Image with `fillCenter` off over
  `StyleSpriteFactory.GetOutline` — a child of the fill, or, where a header
  strip would cover it, of the card), square corners, no shadow, no grain /
  wear / pattern / vignette, one accent (Paint's red; the slate second
  colour, "up" arrows and the grey stamp become ink, every other stamp the
  accent), highlighters the accent at 35 %. What the override slots of a
  visuals preset already carry is set through them instead, after the preset
  (`VisualsRuntimeApplier.ApplyVideoStyleLook`, recording scene only): ink
  text, BigText without outline / shadow / plate, the big headline on a flat
  page, and the style's font. A new colour, shape or shadow in a card goes
  through `CardLook`, with Classic's value as the argument.
- **Full-screen cards sit on the opaque page**, not on a dim: the four that
  dimmed the scene (BigText, Versus, wide Timeline, Graph) through
  `LayerClear` + `NewDimEnvelope` (peak 1), BigMedia and BigImage through
  `CardLook.Page`, the big headline through its Look, Clipping through its
  backdrop, `{Pop}` through its softening. (The brief named six; the wide
  Timeline, Graph and Pop dim the scene today and were added.) Mugs is then
  hidden: `ActiveCardCoversPresenter` counts every feature card as covering
  him (`CardLook.LayerCovers`), so `mugsOnScreenShare` reads lower in
  Hand-drawn. `{Position:…,Over}` dims nothing (`HandoverDims`).
- **The flat page** replaces the backdrop in Normal mode only (a green or
  alpha plate still wins): `BackgroundModeManager.TogglePagePlate` builds
  `VideoStylePage` beside the green-screen plate — the same kind of object,
  for the same reason — and switches none of the four rigs on.
  `BackgroundStyleManager.ResolveActiveBackground` returns null, so a
  `{Mood}` changes nothing and is still logged in `moods[]`.
- **The automatic layer is off through the switches' own gates**:
  `CaptionOverlay.Create`, `EchoOverlay.Create` (their reports say
  `enabled:false`) and `ChapterTitleController.Create`. `{Echo}` is still
  parsed and stripped. **`TrackTimestampsByTime` asks nothing**: the
  `{Timestamp}` markers are logged in every style (YouTube chapters).
- **Screenshots**: no media shadow (`ShadowColor`'s alpha is 0); an article
  or X post gets a 3 px outline (`SetMediaOutline`), and a full-frame article
  is a sheet at 90 % of the frame (`ArticleFrameShare`) so the outline shows
  — it then no longer "fills the frame" (`MediaFillsTheFrame`), so a
  `{Position:Off}` written with it is not held for it.
- **Hand-drawn's own fields** (Settings ▸ *Hand-drawn style*, built in
  `MainMenuController.HandDrawn.cs`): `AutoAvatarGen.HandDrawn.PageColor`
  and `.Accent` ("#RRGGBB", default #FBF9F4 / #ED1C24), `.FontFile` (a
  .ttf / .otf; `Style/VideoStyleFont` builds a dynamic TMP asset with the
  cards' own fonts as its fallback table, so ≠ ≈ → × still render — and
  points its weight table at itself: TMP looks a bold or italic character up
  in the weight table's typeface, then in the FALLBACKS, before the font's
  own glyphs, so without that every bold label came out in Inter) and
  `.PresenterFolder`. Read in `BeginTake`; they do nothing in Classic.
- **The style's presenter folder** holds one image per emotion name
  (`Neutral.png`, `Smirk.png`, …; any case; .png / .jpg / .jpeg). The rules
  are `Style/StylePresenter.Resolve` (pure): not set, not there, no images
  or no `Neutral` → the current presenter; an emotion without an image shows
  the folder's Neutral and is named in ONE warning; an image for a new name
  becomes an emotion. `VisualsRuntimeApplier.ApplyStylePresenter` loads them
  after the preset's and hands them to
  `HybridAvatarSystem.ReplaceEmotionSprites`, which — unlike
  `ApplyEmotionOverrides` — keeps the baseline height, so a drawing of any
  pixel size stands as tall as the current presenter. No `PresenterShadow`
  is added where nothing casts a shadow.
- **`Drawings/`** is the seventh media subfolder (`drawingsSubfolder`,
  created with the others; `generate_media_library.py` and
  `organize_media.py` mirror it). It is searched LAST of the image folders —
  a name that resolved before the folder existed resolves to the same file.
  Both styles. In Hand-drawn a drawing at full frame is shown WHOLE
  (`ShownWholeAsDrawing` → `MediaMotionMath.ContainSize`, fitted inside the
  frame, never cropped; a screenshot name keeps its own rules); in Classic
  it is a photo on the old paths. **`VideoStyle.Active` is Classic
  outside a take** (`EndTake` when the menu loads): the menus are never
  restyled.

## Hard-won constraints (do not undo)

- **MainMenu scene is hand-tweaked** — never re-bake/regenerate the menu
  hierarchies from editor tools; edit the scene/controllers directly.
  `UITheme.cs` restyles buttons at runtime.
- **The Evereal capture rig must survive the scene swap** back to the menu —
  destroying/deactivating it at hand-off silently produces an audio-less mp4
  plus an orphan wav. `RecordingSession` owns this dance; don't "simplify" it.
- **uNvEncoder is D3D11-only** — `CrossPlatformRecorder.ConfigureVideoCapture`
  guards against the NVIDIA encoder under D3D12 (access violation). Don't
  bypass the guard.
- Recorder configuration happens in `StartRecordingWithAudio`, not `Awake`
  (the component's Awake never fires in the recording flow).
- **eleven_v3's synthesis alignment lies** — measured ±1.3s mid-segment and 2s
  short at a tail, which cut real speech ahead of transitions. Timing is
  defended in three layers: a forced-alignment pass in `TtsGenerationJob`
  (needs the API key's `forced_alignment` permission or it falls back), a
  tail-mismatch re-render check, and `SegmentSequencer.correctTimingFromAudio`
  (measures real speech spans/pauses from the decoded clips). Don't remove any
  of them.
- **The voice model is a setting, and a take's timing follows its generation,
  never the setting.** `Tts/VoiceModel`: PlayerPref `AutoAvatarGen.TtsModel`
  (absent = `eleven_v4`) and `AutoAvatarGen.TtsStability` (v4 only, 0–1, default
  0.5, never snapped; v3 stays 0.0 through `SnapStability`). A null
  `Config.ModelId` / `ChunkedOptions.Stability` means "the setting", resolved
  once in `TtsGenerationJob.Run()`. The v4 request is hand-written JSON with
  `stability` + `similarity_boost` only (v4 has no Style / Speed, and nothing
  else was tested); the v3 request is still JsonUtility's four fields, byte for
  byte (pinned in `Voice_RequestJsonFollowsTheModel`), and the render manifest
  records only what was sent. Everything that TIMES a take asks
  `VoiceTiming.For(VoiceModel.OfGeneration(folder))` — the `model` in that
  generation's `render_manifest.json`, none = v3 — so a v3 generation is
  re-timed and re-recorded with v3's numbers on any build (a dry-run replay
  re-slices with the cached take's model too). Tag-only updates make no TTS
  call and read no voice setting.
- **eleven_v4 packs a break's pause into the sentence's last word** (the
  2026-11-17 lab takes; three of them are the fixtures in
  `Editor/TestData/VoiceLab~`). The newline and cue characters start at the
  END of the silence, a break is 0.25–0.5 s where v3 left 0.6–0.9 s, and a
  section break gets no more than a line break. Four rules answer that, all in
  `VoiceTiming.V4`, none reached by a v3 generation:
  (1) *the cut* — the alignment's gap is a 0–30 ms sliver hard against the next
  word (on the two v4 fixtures the v3 rule needed its "drifted" rescue at 19 of
  46 breaks and once cut outside silence), so
  `AudioSlicer.Options.CutMidSilence` cuts in the middle of the longest silence
  touching [the section's last word's start, the next section's start]; with
  no such silence the old path runs, fallback included.
  (2) *the pause floor* is 0.20 s (the shortest v4 break measured 0.26 s by the
  engine's −35 dBFS rule; quiet runs inside words stay under 0.20 s).
  (3) *one beat, one frame* — an own-line tag is stamped on the next word's
  onset already, so the snap rarely fires and the join had nothing to start
  from: stacked tags came out more than a frame apart at 12 of 46 breaks.
  `TagBeats.Resolve(…, firstTagSetsBeat)`: the run's first tag sets the beat;
  a snap later in the run still wins and then pulls the EARLIER tags of the
  run onto its onset — the one place a tag moves later, v4 only.
  (4) *captions* — a sentence-final word's end time is the silence's end, so
  `CaptionBuilder.EndWordsAtPauses` ends it where its measured pause begins
  (else a tag that opens a `{Pause}` gap is "due before the words are said"
  and the phrase is skipped).
  Forced alignment has never run on this account (every `render_manifest.json`
  says `synthesis`), so these rules read v4's synthesis alignment directly.
  The `Voice_*` self-tests hold all four on the real takes.
- **The voice is generated in 2 long takes, not one per section** — v3 re-rolls
  its vocal character on every generation, so a request per section produced an
  audible "different person" jolt at each seam, and request stitching
  (`previous_request_ids`) isn't available for v3. `TtsChunkAssembler` joins
  sections into chunks and records each section's exact character range;
  `AudioSlicer` cuts the take back apart on those offsets. Never re-find a
  section by searching the chunk text — carry the offsets. Chunk B opens with
  the tail of chunk A (overlap-and-trim) so the model reads into it from the
  same context; that audio is generated, then discarded.
- **The character alignment now decides where audio is CUT**, not just when
  markers fire — a drifted alignment would sever a word. `AudioSlicer.FindBoundary`
  treats the alignment as a proposal and the audio as the authority: if the
  proposed gap holds no silence it hunts for the nearest real pause. Keep that
  fallback.
- **`{Pause:N}` is laid into audio that already exists — never requested.**
  Per section, `PauseInserter` finds the gap in the decoded samples (the tag's
  `T=` only says where to look: on the 2026-11-01 Binance take v3's synthesis
  alignment was 1–2 s off mid-section while `rescale` stayed off), widens it to
  *at least* N (never N on top of a natural gap), pins the tags in that gap to
  its edges (written above → fire as it opens; below → as it closes — own-line
  tags otherwise all land on the next word's onset) and moves later `T=` along
  inside `ShiftTimestamps`. It never splices into sound: no silence near the
  tag → nothing inserted + a severe `[Pause]` log line. Section-edge pauses
  widen the gap between sections through `PauseInserter.SizeBoundary`, which is
  the old sizing exactly when there are none. Don't make it splice at a raw
  alignment time.
- **Loudness is matched per chunk, never per section** — a two-pass `loudnorm`
  in *linear* mode, so it is one uniform gain. Normalising sections individually
  (or letting loudnorm fall back to dynamic mode) flattens the quiet beats the
  script writes deliberately.
- **The take's −14 LUFS gain is a `ListenerGain` filter on the AudioListener's
  object, and it must sit BEFORE Evereal's `AudioRecorder` there** (both are
  `OnAudioFilterRead` filters; order = component order). Evereal appends its
  recorder at `StartCapture`, so `TakeLoudness` adds the filter before the take;
  `ListenerGain` checks the order once the recorder exists and logs an error
  (`gainInFile: false`) if it isn't. AudioSource.volume can't boost and there is
  no AudioMixer — don't move the gain onto the clips' samples. While *Sound
  effects* is on the same filter (added even at gain 1) bends samples past
  −1 dBFS softly toward 0 dBFS: the gain keeps voice + bed under it, so it only
  ever touches an effect landing on a loud syllable (`sfxCeilingSamples`).
- **The idle camera drift (`Motion/IdleDrift`) borrows the camera between
  events.** It eases back to the exact rest framing before every marker
  `MediaPresentationSystem.NextCameraStop` lists (zooms, media, black,
  transitions, cards), and `ApplyZoom` calls `IdleDrift.Settle` before it reads
  the camera, so zoom steps keep their size. A new tag that moves the camera or
  lands on the frame must be added to `NextCameraStop`; a zoom that ever finds
  the drift not home is counted in the result JSON's `idleDrift.snaps`.
- **Captions take their times through SegmentSequencer, never on their own.**
  `word_timestamps/<slug>_words.json` only lends times to the script's own
  words (`Captions/CaptionBuilder`); each section's times go through the exact
  mapping its `T=` stamps get in `BuildCombined` (measured-span rescale, pause
  snap, `{Pause}` silence, section offset). Change one, change both (the
  same-beat join below moves tags only, never words — it only makes the T=
  fallback spans start on the real onset) — and keep
  the plausibility verdict: v3's alignment collapses words to a few ms
  ("money under my mattress." in 25 ms), so a phrase only highlights word by
  word when every word passes, else it shows whole or on the `T=` span. The
  verdict reads each word's start AFTER the pause snap (v3 starts the word
  after a breath inside the measured pause; judging the raw start sent 23 of
  48 phrases of the 2026-11-09 test to the guess), and a `T=`-span guess is
  kept between its script neighbours — it never cuts a timed phrase short.
- **Tags written on one beat fire on one frame.** A run = tags with no spoken
  word between them (adjacent lines or one line; `[stage directions]` don't
  break it). Own-line tags are each stamped at their own whitespace character,
  and v3 spreads those across the silence: on the 2026-11-10 Cybertruck take
  `{Shrug,Cut}` got 67.088 and the `{Zoom:ExtremeOut}` below it 67.487, the snap
  put Shrug on the onset (67.36) and the swap fired 4 frames before the cut.
  `SegmentSequencer.ShiftTimestamps` resolves a section's T= together through
  `Tts/TagBeats`: once a tag of a run snaps to a pause's end, later tags of the
  run past that onset are pulled back onto it — never pushed later, at most
  `PauseSnapMaxSeconds`, not past another measured pause, never in a run holding
  a `{Pause}` (PauseInserter's pins win), and nothing joins where the rescale
  end-zone rule stopped the snap. Words aren't tags, so captions don't move.
  `HybridAvatarSystem.ShareExtremeZoomCutFrames` backs it up: an emotion within
  `extremeZoomCutWindow` of an ExtremeIn/Out takes the cut's time.
- **Captions are decided per phrase, never per frame** (`Captions/CaptionRules`,
  pure). A phrase starts only within 0.2 s of its first word, only when
  `MediaPresentationSystem.NextCaptionStop` (NextCameraStop + chapter titles,
  Echo, smooth `{Position}` glides) is past its last word (`SpokenEnd`), after
  0.4 s of bare frame (a card's 0.3 s fade-out + 3 frames); once up it stays to
  its End, and anything unannounced hides it for good. Late = skipped whole,
  never shown halfway — the old 1.2 s per-frame gate popped phrases in mid-line
  and let cards cut them off after 0.1 s. A new thing that clears captions must
  be in `FrameBare` AND `NextCaptionStop`. The result JSON's captions block
  reports `skippedLate`, `skippedAhead`, `interrupted` (should be 0) and
  `shortestShownSeconds`.
- Section files are **mp3** because `ScriptFileReader`/`SegmentSequencer` load
  them; both now pick `AudioType` from the extension, so the no-ffmpeg WAV
  fallback also plays. `MugsTech ▸ TTS ▸ Run Pipeline Self-Tests` covers the
  splitter, the offsets and the overlap offline (no key, no credits).
