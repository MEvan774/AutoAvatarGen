# AutoAvatarGen — Script Tag Reference & Authoring Guide

**Audience:** the AI (Claude / Opus 5) that writes `Script.txt`.
**Goal:** produce a script whose tags are formatted *exactly* the way the pipeline expects, so nothing breaks and every visual fires on time.

Paste this whole file to the model before asking it to write a script, or keep it as the system instruction for script generation.

> **Media tags (`Image`, `Video`, `BigImage`, `Logo`, `BigMedia`, `BRoll`) point at real files/assets by name.** The names are project-specific — they are **not** in this guide. They live in a companion file, `MEDIA_LIBRARY.md`, produced by `generate_media_library.py`. Paste that file in **alongside** this one and use only the names it lists. **If you were not given a `MEDIA_LIBRARY.md`, do not guess a media name** — a name that doesn't exist makes the card show nothing (see §4 *"Media & asset cards"*). Use a self-contained text card instead (`Headline`, `Excerpt`, `Quote`, `Stat`, `BigText` — these carry their own content and always work).

---

## 1. How the pipeline reads your script (read this first)

1. The script is split into **sections** at every `## SECTION` heading. The voice is rendered by ElevenLabs in **two long takes** (so it stays one consistent voice from start to finish), then cut back into one piece per section, and the pieces are stitched together with a short gap at each heading.
2. **Before** the text is spoken, every tag is *stripped out* by a regex. ElevenLabs only ever "reads" the plain narration — never the tags. (`[stage directions]` are the one thing sent along with it, as delivery cues — see §4.)
3. After the audio comes back, the processor finds where each tag sat in the text and bakes in a precise timestamp (`T=…`). At playback the visual fires when the narration reaches that point.

**The single most important consequence:** if a tag is even slightly malformed, the strip regex won't recognize it, the tag is **left in the text, and ElevenLabs reads it out loud as gibberish** — which also shoves every later timestamp seconds too late. Correct syntax is not cosmetic; it is what keeps the whole video in sync.

> You write tags **without** a `T=` value. The processor adds timing automatically. Never write `T=` yourself.

---

## 2. HARD RULES (break these and the video breaks)

1. **Start the file with a `## SECTION` heading.** Any text before the first heading is silently discarded.
2. **One tag per line, on its own line.** Don't put two tags on one line and don't bury a tag mid-sentence (emotion tags are one exception; the **transition line** is another — a `{Transition:…}` deliberately gathers all of a section's tags onto one line; and **duration-less `{BigText:LINE}`/`{BigText:End}` tags** sit mid-sentence on purpose, on the exact word their line belongs to — see §4; the same goes for the other tags that land **on a word**: `{Pop:"…"}`/`{Pop:End}`, `{Mark:"…"}`, a duration-less `{BigMedia:name}` or `{BigMedia:Strike,name}`, and a wide `{Timeline:…}` node or `{Timeline:Span,…}` when several fall inside one spoken line).
3. **Use straight ASCII double quotes `"` only.** Never curly/smart quotes (`“ ”`). Smart quotes break card tags.
4. **Never put a `"` *inside* a quoted card field.** The field ends at the first `"`. If you need a quote inside quoted text, rephrase or use single quotes `'`. (Commas, periods, em‑dashes `—`, `%`, `$`, `€` inside quotes are fine.)
5. **Every content card (`Headline`, `Excerpt`, `Quote`, `Stat`, `Compare`, `Facts`, `Document`, `Map`), `Logo`, `BRoll`, `BigMedia`, `BigText`, `BigImage` and `Versus` MUST carry a duration number** (`,5` = 5 seconds; decimals allowed, `,4.5`) right after its text/name fields. It's normally the **last** value — the only things that may follow it are the optional `,bigCenter` (Headline), `,Win`/`,Loss`/`,NoArrow` (Stat's arrow — see §4 *"Stat"*), `,Allegation`/`,Filing`/`,Ruling`/`,Report` (Document's stamp), `,Vs` (Versus) or `,Left`/`,Right` (side cards and the `{Image:}`/`{Video:}` media tags) modifiers. `Name` and `Graph` take a duration (or `Start`) the same way. **These never take one:** `Clipping`, `Mark` and `Pop` are always line-by-line (`{Clipping:End}` / `{Pop:End}` close a run; a `{Mark:…}` needs no End), and `BigMedia` may drop its duration to open a logo run closed by `{BigMedia:End}` (§4). **Three more exceptions:** `BigText` may drop the duration to enter its line-by-line mode (`{BigText:LINE}` … `{BigText:End}`, see §4) — then the closing `{BigText:End}` is mandatory instead. `Timeline` **never** takes a duration — its nodes are always line-by-line, closed by a mandatory `{Timeline:End}`. And every **side card** (`Headline`/`Excerpt`/`Quote`/`Stat`/`Compare`/`Facts`/`Document`/`Map`/`Logo`/`BRoll`), the **`,bigCenter` headline**, `Versus`, and `{Image:}` may write the keyword **`Start`** in the duration slot to open a **held** card/image, closed with a matching `{Tag:End}` later (`{Headline:End}` for a big headline) — see §4 *"Holding a card"*; then that End tag is mandatory instead.
6. **Unquoted names (`Logo`, `BRoll`, `BigMedia`, `BigText`, `BigImage`) must not contain commas.** The comma is a delimiter. Use `+` to join multiple items (`BigImage` is a single image — no `+`).
7. **Spell fixed keywords exactly, capitalized as shown:** emotions, `Position`, `Left/Right/Center/Off/PeekLeft/PeekRight/LeanLeft/LeanRight/CloseLeft/CloseRight/CloseCenter/CornerLeft/CornerRight`, `Zoom`, `In/Out/Reset/Pullback/ExtremeIn/ExtremeOut`, `Cut`, `Smooth`, `Over` (Position), `bigCenter`, `Win/Loss/NoArrow` (Stat arrow), `Allegation/Filing/Ruling/Report` (Document stamp), `Vs/Equals/Greater/Less/Plus/Or/Arrow/Approx/Times` (Versus sign), `Start/End` (held pairs), `Scroll` (Image/BigImage), `Photo=` (Quote), `Wide` and `Span` (Timeline), `Strike` (BigMedia), `Bars/Line/Share` and `Cropped` (Graph), `Transition`, `Wipe/Shutter/Iris`, `Mood`, `Calm/Energetic/Tense/Playful/Minimal`, and the Map regions `World/Europe/NorthAmerica/SouthAmerica/Africa/MiddleEast/Asia/Oceania`. A mis-spelled or mis-capitalized tag is still **stripped** from the narration (a catch-all removes anything in `{…}`, so it is never read aloud), but it does **nothing** — the effect is silently skipped. Emotion names must match the avatar's emotion list exactly or the expression won't change. The pointer's ring is `Circle` (`{Point:62,40,Circle}`).
8. **Side content cards only appear while the character is at `Left` or `Right`** (or at their close stances, `CloseLeft` / `CloseRight`). Moving to `Center` (or its close-up, `CloseCenter`) hides/suppresses side cards (`Headline`, `Excerpt`, `Quote`, `Stat`, `Compare`, `Document`, `Timeline`, `Map`, `Logo`, `BRoll`) — they'd overlap the centered character. Put the character on a side before showing one (see §5). **With Mugs off screen or peeking (`{Position:Off}`, `PeekLeft`, `PeekRight`) the same cards do show — centred and wide, see §4 *"Mugs off stage"*.** Only `Center` hides them. **Fullscreen feature cards (`BigText`, `BigMedia`, `BigCenter`, `BigImage`, `Versus`, `Clipping`, `Graph`, a `,Wide` Timeline) are exempt** — they render in front of everything and appear in any position, including `Center`. (`BigImage` covers only the left 3/4, so it's meant to *share* the screen — stand the presenter on the **right** with `{Position:Right}`; see §4.)
9. Keep the narration itself natural — it can contain quotes, commas, anything. The rules above apply to **tags only**.
10. **Never put a space next to the commas or quotes that separate a tag's fields.** The strip regex is exact: `{Quote:"a","b","c",5}` works, but `{Quote:"a", "b", "c", 5}` (spaces after the commas) does **not** — the tag is left in the narration and read aloud. Spaces are only allowed **inside** a quoted value (`"VP of Comms, MegaCorp"`) or inside an unquoted name/description (`{BRoll:server room,4}`). Never around the `,` between fields, and never between `"` and `"`.
11. **Every quoted field must be non-empty, and the field count must be exact.** `Mark`/`Pop`/`Timeline:Span` = 1 quoted field (and so has a `Point` at a phrase; a `Point` at a place has none: two numbers); `Headline`/`Timeline`/`Name` = 2; `Excerpt`/`Quote`/`Stat`/`Document`/`Clipping`/`Graph`/`Facts` = 3; `Versus`/`Map` = 4; `Compare` = 5. An empty field (`""`) or the wrong number of fields makes the card **silently not appear** (it's still stripped, so it's not read aloud — it just does nothing). If you don't have a value for a field, don't use that card; pick one that fits what you have.
12. **Media names must be real.** `Image` / `Video` / `BigImage` / `Logo` / `BigMedia` / `BRoll` reference an existing file or asset by name (from `MEDIA_LIBRARY.md`). An unknown name parses fine and is stripped, but the card **shows nothing** (or a bare text fallback). Never invent one. No `MEDIA_LIBRARY.md` in front of you → use a text card instead (§4 *"Media & asset cards"*). (One exception: `{Video:End}` is not a name — it's the keyword that closes a running clip, see §4 *"Video"*.)

---

## 3. Quick cheat sheet

| Tag | Syntax (what you write) | Duration required? |
|---|---|---|
| Emotion | any single-word name from the project's emotion list — `{Neutral}` `{Smirk}` `{Sip}` … | no |
| Character position | `{Position:Left}` (+ optional `,Cut` or `,Smooth`) | no |
| The close stance | `{Position:CloseLeft}` / `{Position:CloseRight}` — the same side layout shot **closer**: he is 1.6× larger, his feet under the frame, the card or picture still beside him. Always a cut | no |
| The solo close-up | `{Position:CloseCenter}` — `Center`'s layout shot **closer**: he is 1.8× larger, alone on the stage, a little left of the middle, the backdrop unchanged. Always a cut; lasts until the next `{Position:…}` | no |
| Mugs off / peeking | `{Position:Off}` (+ optional `,Cut`) — he leaves and the stage goes **wide**; `{Position:PeekLeft}` / `{Position:PeekRight}` — only his head, over the bottom edge; `{Position:LeanLeft}` / `{Position:LeanRight}` — his head and one shoulder, leaning in over a side edge; any `Left`/`Right`/`Center` brings him back | no |
| The corner bust | `{Position:CornerLeft}` / `{Position:CornerRight}` — from the belly up at a bottom corner, **in front of a full-frame photo or clip**; his hands show (a peek's rules: the stage stays wide) | no |
| The handover | `{Position:Center,Over}` (also `Left` / `Right` / a peek; `CloseLeft` / `CloseRight` / `CloseCenter` for the closer shot, on a cut, the side ones leaning in) — from off or a peek he comes up **in front of** the card or picture that has the frame, and it fades behind him at its own End | no |
| Camera zoom | `{Zoom:In}` (+ optional `,Cut` and/or `,D=seconds`) — stacks up to 3 steps; `{Zoom:Out}` releases the run | no |
| Extreme close-up (punchline) | `{Zoom:ExtremeIn}` … `{Zoom:ExtremeOut}` — **always a pair** | no (you place the out tag) |
| Black cut | timed: `{Black:3}` — or held: `{Black:Start}` … `{Black:End}` | timed: yes / held: no (you place the End tag) |
| End screen ✅ | `{EndScreen:15}` — the script's **last line**: a closing layout with room for YouTube's end-screen elements, held that many seconds after the last word | yes — its seconds, 5 to 20 |
| Scene transition | `{Transition:Wipe}` `{Transition:Iris,1.2}` (Wipe/Shutter/Iris, optional speed) | no |
| Background mood | `{Mood:Tense}` (Calm/Energetic/Tense/Playful/Minimal) | no |
| Image 📁 | `{Image:name}` or `{Image:name,4}` (+ optional `,Scroll` for a tall page, then optional `,Left`/`,Right`) — or held: `{Image:name,Start}` … `{Image:End}` | optional (default 3s) — held: you place the End tag |
| Video clip 📁 | `{Video:name}` … `{Video:End}` — **no duration, close it with the end tag** (+ optional `,Left`/`,Right` on the opening tag) | no (you place the end tag) |
| Headline card ✅ | `{Headline:"headline text","Source",5}` (+ optional `,bigCenter` **or** `,Left`/`,Right`) | yes — or `Start` … `{Headline:End}` (also with `,bigCenter`) |
| Excerpt card ✅ | `{Excerpt:"full passage","phrase to highlight","Attribution",6}` (+ optional `,Left`/`,Right`) | yes — or `Start` … `{Excerpt:End}` |
| Quote card ✅ | `{Quote:"the quote","Person Name","Role / Title",5}` (+ optional `,Photo=image_name` 📁, then optional `,Left`/`,Right`) | yes — or `Start` … `{Quote:End}` |
| Stat card ✅ | `{Stat:"2.3 billion","Label","Context line",5}` (+ optional arrow `,Win`/`,Loss`/`,NoArrow`, then optional `,Left`/`,Right`) | yes — or `Start` … `{Stat:End}` |
| Compare card ✅ | `{Compare:"$6B+","Binance","$1.5B","Bybit","Source",5}` — value A, label A, value B, label B, source (+ optional `,Left`/`,Right`) | yes — or `Start` … `{Compare:End}` |
| Fact sheet ✅ | `{Facts:"Apple One","Price=$21.95 a month;Renews=until you cancel","apple.com",6}` — title, 2–5 rows written `Label=Value` joined with `;`, source (+ optional `,Left`/`,Right`) | yes — or `Start` … `{Facts:End}` |
| Document card ✅ | `{Document:"passage","phrase to highlight","Source",6}` (+ optional stamp `,Allegation`/`,Filing`/`,Ruling`/`,Report`, then optional `,Left`/`,Right`) | yes — or `Start` … `{Document:End}` |
| Timeline card ✅ | `{Timeline:"Mar. 3","what happened"}` — one node per tag (side only on the first), ≤5, closed by `{Timeline:End}` — or full screen: `,Wide` on the first node (≤6, numbered or dated), optional `{Timeline:Span,"text"}` before the End | **no** — never a duration; always close with `{Timeline:End}` |
| Map card ✅ | `{Map:"Europe","BE+LU+NL","Caption","Source",5}` — region, ISO country codes joined with `+`, caption, source (+ optional `,Left`/`,Right`) | yes — or `Start` … `{Map:End}` |
| Logo card 🎬 | `{Logo:Google,4}` (+ optional `,Left`/`,Right`) | yes — or `Start` … `{Logo:End}` |
| B‑roll card 🎬 | `{BRoll:description,4}` (+ optional `,Left`/`,Right`) | yes — or `Start` … `{BRoll:End}` |
| Big media (fullscreen) 🎬 | `{BigMedia:Google,4}` or `{BigMedia:Google+Brave+X,4}` (≤4) — or one by one: `{BigMedia:Google}` … `{BigMedia:End}` (≤8), with `{BigMedia:Strike,Google}` to cross one out | timed: yes / one by one: no (you place the End tag) |
| Big text (fullscreen) ✅ | timed: `{BigText:ONE LINE,3}` / `{BigText:LINE 1+LINE 2,4}` (≤4) — or line-by-line: `{BigText:LINE}` … `{BigText:End}` (no durations) | timed: yes / line-by-line: no (you place the End tag) |
| Big image (article, left 3/4) 📁 | `{BigImage:name,5}` (pair with `{Position:Right}`; + optional `,Scroll`; full width while Mugs is off) | yes |
| Versus (fullscreen) ✅ | `{Versus:"They say","the claim","The record says","the evidence",5}` (+ one optional sign: `,Vs` `,Equals` `,Greater` `,Less` `,Plus` `,Or` `,Arrow` `,Approx` `,Times`) | yes — or `Start` … `{Versus:End}` |
| Clipping (fullscreen) ✅ | `{Clipping:"headline","phrase to highlight","source"}` — one per headline, each lands on the pile (≤5), closed by `{Clipping:End}` | **no** — never a duration; always close with `{Clipping:End}` |
| Graph (fullscreen) ✅ | `{Graph:"title","label=value;label=value","source",6}` (+ optional `,Bars`/`,Line`/`,Share`, then optional `,Cropped`) | yes — or `Start` … `{Graph:End}` |
| Mark (on an open text card) ✅ | `{Mark:"phrase"}` — highlights another phrase on the `Document`, `Excerpt` or `Clipping` that is up (≤3 per card) | **no** — no duration, no End |
| Mark (on a real screenshot) ✅ 📁 | `{Mark:"phrase"}` — with **no** text card open: highlights that sentence **on the picture** that has the frame (a full-frame `{Image:}` or a `{BigImage:}` that came with a marks file; ≤5 per picture). A scrolling page goes to it | **no** — no duration, no End |
| Pop (one phrase, centre screen) ✅ | `{Pop:"On their device."}` … `{Pop:End}` — each `{Pop:…}` replaces the last (≤6 words) | **no** — never a duration; always close with `{Pop:End}` |
| Pointer (an arrow or a ring on the picture that is up) ✅ | `{Point:"phrase"}` (a sentence of the picture's marks file) or `{Point:62,40}` (62 % across, 40 % down the picture); `,Circle` for a ring; `{Point:End}` takes it away | **no** — no duration; it goes with its picture |
| Name label ✅ | `{Name:"Jensen Huang","Nvidia CEO",4}` — who the picture shows | yes — or `Start` … `{Name:End}` |
| Stage direction ✅ | `[deadpan]` `[slowing down, serious]` | no |
| Pause ✅ | `{Pause:0.8}` — seconds, 0.1–3.0, on its own line | no (the value IS the length) |
| Chapter timestamp ✅ | `{Timestamp:"Cold Open"}` | no |
| Thumbnail echo ✅ | `{Echo:"NO KEY LEAKED?","LEAKED",3}` — the thumbnail's HEADLINE and accent word, **once**, on its own line under the cold open's opening tags | yes (seconds it holds) |
| Section heading ✅ | `## COLD OPEN` | n/a |
| Cut (one card or picture) | **`,Cut` as the tag's last word** on any card, `{Image:}`, `{Video:}`, `{Name:}` or `{Pop:}` — `{Stat:"…","…","…",5,Win,Right,Cut}`, `{Image:name,4,Cut}`; on a picture `,Push,Cut` cuts in and keeps the slow push-in | no (it changes how, never when) |

**Held side cards, big headlines & images:** every side card (`Headline`/`Excerpt`/`Quote`/`Stat`/`Compare`/`Facts`/`Document`/`Map`/`Logo`/`BRoll`), the `,bigCenter` headline, `Versus`, and `{Image:}` may write **`Start`** in place of its duration number; the card then stays up until its matching `{Tag:End}` — e.g. `{Quote:"…","…","…",Start}` … `{Quote:End}`, or `{Headline:"…","…",Start,bigCenter}` … `{Headline:End}`. Same in-tag/out-tag principle as `{Black:Start}`…`{Black:End}` and `{Video:name}`…`{Video:End}` — see §4 *"Holding a card"*.

**Cutting one tag:** write `,Cut` as the **last** word of a card, picture or overlay tag and that one tag is shown on a cut — whole on its word, gone on the frame it ends — while everything around it eases as usual. See §4 *"Cut a card or picture in and out"*.

**Legend — does the tag need a real asset to exist?**
- ✅ **Self-contained — always works.** The tag carries its own text; nothing external to resolve. Safe to use anytime.
- 📁 **Needs a real file on disk.** The `name` is a filename (no extension) in a media folder — `Image`/`BigImage` → any image folder under the media root (`Images/`, `CEO/`, `TwitterPosts/`, `Flags/`, `Logos/`, `Drawings/`); `Video` → `BRoll/`. The folder is never part of the name — just the file name. Use only names from `MEDIA_LIBRARY.md`.
- 🎬 **Needs a real entry in the Unity `ContentCardAssets` asset** (a *different* place from the disk folders). `Logo`/`BigMedia` → a configured company logo; `BRoll` → a configured clip description. Use only names confirmed in `MEDIA_LIBRARY.md` / Unity.

If you don't have a confirmed name for a 📁 or 🎬 tag, use a ✅ card instead — see §4 *"Media & asset cards — names must be real"*.

---

## 4. Every tag in detail

### Section headings — `## NAME`
Splits the script into sections — each one cut from the voice takes as its own piece and stitched back in order. Each section gets a short natural pause after it — and a longer one, sized to the transition, when the next section opens with a `{Transition:…}` (see below). Use them for major beats (cold open, setup, breakdown, take, closer, etc.). **The file must begin with one.**
```
## COLD OPEN
```

### Chapter timestamp — `{Timestamp:"Label"}`
A **YouTube chapter marker**. It is **not spoken**, and it changes nothing about the character, camera, mood, or cards. It records *"a chapter called Label starts here"* against the audio timeline, so the editor can copy a ready-made YouTube chapter list out of the **MugsTech ▸ Timestamps** window after a run.

**From the second chapter on, the label is also shown on screen** as a small chapter title — in capitals, with a row of dots for "part 3 of 5" — in the strip above the cards, on the side away from the character (**centred when he is at `Center`, off stage, peeking or leaning**), for about 2.5 s. It appears just after the section's opening `{Transition}` has revealed (or on the Timestamp's word when the section has none). The **first** chapter (the cold open) never shows a title. A `{Black}`, a close-up, a transition or a fullscreen card hides it. (Main menu *Show chapter titles*: **Off / Title / Title + label**, *Title* by default; Off = never shown, the chapter list is unchanged.)

**With *Title + label* the title does not leave.** When it has had its 2.5 s it settles into a small **label in the top left corner** — the same capitals and the same row of dots, smaller and fainter — and stays there for the whole chapter, until the next chapter's title takes its place, so a viewer who skips ahead can see where they are. It needs nothing from the script: no tag, no keyword. It is off the frame while something has the whole frame — a `{Black}`, a transition, a full-screen card, a full-frame picture or clip, a close-up or a close stance, the `{Echo}` line, a `{Pop}`, a handover (`,Over`) — and comes back after. It never stops a caption or a camera move. The cold open has no title, so it has no label; a chapter whose title could not show still gets its label.
- Put one on its **own line, directly under each `## SECTION` heading** (above the transition line, if the section has one), so each chapter begins where that section does.
- `Label` is free text in straight double quotes — spaces, commas, and punctuation are fine. Same quoting rule as any card field: **no `"` inside the label.** Since it's shown on screen, keep it **short** — two to four words (`"The Breakdown"`, `"Who Signed?"`); a long one is shrunk, and past that cut short on screen (the YouTube chapter list keeps the full label).
- **No duration** — it's an instant marker, not a card.
- Give the **first** section a `{Timestamp:"..."}` at the very top so its chapter lands at **0:00** (YouTube only enables chapters when the first one is 0:00).
```
## COLD OPEN
{Timestamp:"Cold Open"}
{Position:Center,Cut} {Neutral}
[deadpan] A company did a thing. It was bad. Let's talk about it.

## BREAKDOWN
{Timestamp:"The Breakdown"}
{Transition:Wipe} {Position:Left} {Serious}
[slowing down, serious] Here's what the policy change actually says.
```

### Thumbnail echo — `{Echo:"HEADLINE","accent word",seconds}`
The **thumbnail's headline, on screen for the first seconds** — so the viewer sees the exact words they clicked while the character says the first line. It slides down into the strip above the cards from the video's very first frame, holds, and slides back up. It is **not** an intro: no sound, no dim, no pause in the voice.
- **Once per script**, on its **own line right after the cold open's opening tags, before the first spoken line.** A second `{Echo}` is ignored.
- `HEADLINE` is the thumbnail's headline **exactly** (it's shown in capitals; `?` and `!` are kept). `accent word` is the thumbnail's accent word — shown in the thumbnail's red, punctuation and all. Copy both from `thumbnail.md` so they can't drift apart.
- At most **5 words**. A longer headline, or an accent word that isn't one of the headline's words, still shows — but without the red accent (and the log says why).
- `seconds` is how long it holds once it has slid in (typical: `3`).
- A side card arriving under it is fine. A full-screen moment (a `,bigCenter` headline, `BigText`, any feature card, a `{Black}`, a transition or the close-up) ends it early.
```
## COLD OPEN
{Timestamp:"Cold Open"}
{Position:Center,Cut} {Mood:Minimal} {Neutral}
{Echo:"NO KEY LEAKED?","LEAKED",3}
[deadpan] More than six billion dollars, according to the FBI.
```

### Stage directions — `[ ... ]`
A delivery cue for the narration (pacing, tone). It is **not** spoken and produces no on‑screen visual; ElevenLabs just uses it to shape the read. Any characters except `]` are allowed (commas are fine).
```
[deadpan, low and unhurried] A company did a thing. It was bad.
[a little quieter] Here's what the policy actually says.
```
These are **eleven_v4 audio tags** — they are sent to the model verbatim and consumed rather than voiced, which is why they read like directions to a performer (`[whispers]`, `[sighs]`, `[laughing]`) rather than like notes to an editor. The further a cue drifts from something a voice can *do*, the likelier the model is to read it aloud instead.

**Write them for v4.** v4 is livelier than v3 and sits higher, so each kind of line wants its own cue. A **calm** line gets a cue that is exaggerated and physical — it has to pull the voice down: `[deadpan, low and unhurried]`, `[dry, low]`, `[flat, low and slow]`. An **ordinary** line (setup, explanation, a source being read) gets its register plus the same pull in a milder form, because a bare register word comes out in v4's own default voice, which is higher and busier than Mugs: `[matter-of-fact, low and relaxed]`, `[conversational, low and relaxed]`. A **lively** line gets one short, plain cue — v4 needs no pushing: `[a little quieter]`, `[disbelief]`. Every spoken line opens with a cue; a line without one is the default voice. The full palette lives in the writer prompt (`Prompts/MugsTech_Prompt_System.md`, section *ELEVENLABS VOICE MARKERS*); use that, not a list from memory. The build voices new generations on eleven_v4 unless the TTS panel's *Voice* row is switched to eleven_v3; a generation keeps the voice it was made with, so cues are judged against the model that read them.

If a take ever speaks one, turn **Send [stage directions]** off in *MugsTech ▸ TTS ▸ Chunked Pipeline* (or `Chunked.Chunking.KeepStageDirections`) and they go back to being stripped before the request — everything else, including their `T=` timestamps, is unaffected.

### Pause — `{Pause:seconds}`
A **beat you can count on**: the gap in the voice at this point is **at least** that many seconds. Neither eleven_v4 nor eleven_v3 has a dependable pause control — a `[pause]`, an ellipsis or a dash is a suggestion the model takes or ignores per take, and SSML breaks are not supported on either — so this tag is never sent to the voice. When the take is assembled, the engine measures the silence the voice actually left there and adds **only the difference**: a take that already paused long enough is left alone (at least N, never N on top). Nothing is re-rendered and no credits are spent, so adding, moving or changing a `{Pause}` is a **tag-only edit** (*Update Tags Only*).
```
Freezing only works on coins a company controls.
{Excerpt:End}
{Smirk}
{Pause:0.8}
[tired but clearly entertained] Somewhere, I like to think, a hacker is on hold with stablecoin customer support.
```
- **Own line, directly above the line that should land after the beat.** It marks the gap between the word before it and the word after it.
- **It splits the tags around it.** Tags written **above** the pause fire as the silence begins — right after the setup's last word. Tags written **below** it fire as the silence ends, on the punchline's first word. This holds even when no silence had to be added. Above, the card closes and the smirk lands the moment the setup ends; he holds it through the beat, then speaks.
- **The extreme close-up:** put the pause **below** the cut tags, so the cut fires, his face holds in silence, then the line comes:
  ```
  You can see where this is going.
  {Excerpt:End}
  {Position:Center,Cut}
  {SmugLookingAtViewer,Cut}
  {Zoom:ExtremeIn}
  {Pause:0.7}
  [flat] Yes. One laptop.
  ```
  The same `{Pause:0.7}` placed **above** the three cut tags gives the silence on the wide frame first; the cut then lands with the line.
- **How long:** 0.5–0.8 s before a punchline; 1.0–1.5 s for a question hang or a number drop; 2.0 s only for the single biggest beat of the video. Seconds only (`0.8`, no `s`), from 0.1 to 3.0 — a value outside that is clamped and logged.
- **It can only widen a silence that is there.** If the voice ran the two sentences together (no silence at all near the tag), nothing is inserted and the render log says so — the engine never cuts into speech. A pause placed mid-sentence by mistake lands on whatever silence is nearest, or on none. Either way, move it to a real sentence break, or regenerate that section. The log also flags a pause it had to look further afield for: listen to that beat.
- **At a section edge** — after a section's last word, or before its first — it widens the gap between the two sections instead. Below an opening `{Transition}` the extra hold plays on the revealed scene, before the first word; anywhere else on the boundary it comes before the transition. Before the video's very first word or after its last it does nothing.
- **One per gap.** Two pauses between the same two words count as one (the longer wins).

### Emotions — `{Neutral}` `{Excited}` `{Serious}` `{Sad}` `{Concerned}`
Sets the avatar's facial expression. These five are the default set. Place on its own line just before the line it should color (may also appear inline, but own-line is preferred for clarity).

> **The emotion set may be customized.** When the project uses a custom line-up — via the avatar's *Use Emotion Array Override* toggle in the Unity Inspector, or emotions added in the in-app Visuals menu — the five names above no longer apply. In that case use **exactly** the list handed to you by the **"Copy Emotion Names for Claude"** button (on the HybridAvatarSystem component), and use no emotion name outside that list.

**Emotion names are open-ended — there is no list to update anywhere.** Every tool in the chain recognises an emotion by its *shape*: a single bare word in curly braces, no colon. `{Smirk}`, `{Sip}`, `{SmugSip}`, `{BothEyebrowRaised}` all work the moment a sprite of that name exists in the avatar's emotion array. Nothing else has to change — the TTS pre-processor strips the tag automatically (so ElevenLabs never reads it aloud) and stamps it with a `T=` timestamp so the expression lands on the exact word.

Optionally add a per-tag transition style — `Cut`, `Blink`, `BlinkHeavy`, `SquashStretch`, `Crossfade`, `Shake`, `Grow`, `Shrink` — to override the global one for that swap (`Grow` swells the presenter up and back to its original size over 0.9s, swapping at the peak; `Shrink` swaps instantly, then dips the presenter ~7% smaller and springs back over 0.2s). (The main menu also offers a `Hop` style for every swap; it is a menu choice only — there is no `,Hop` keyword, so don't write one.)
```
{Sip}
Let me be precise, because the lazy version of this story is wrong.
{Shocked,Cut}
It deleted a man's photographs.
```
```
{Excited}
This is the part that actually matters.
```

### Character position — `{Position:Side}` `[,Cut|,Smooth]`
Moves the character. `Left` / `Right` / `Center`.
- `Left` = character on the left, faces right toward the content zone.
- `Right` = character on the right, faces left.
- `Center` = front and center, faces camera — **and pauses/hides content cards.**
- Optional 2nd word: `Cut` (instant snap) or `Smooth` (the move). Omit to use the scene default. A third choice, `Over`, is only for coming back from off stage or a peek — see *The handover* below.
- **How he moves is a main-menu choice, not a tag: *Side move: Glide / Dash*.** `Glide` (the default) is one eased second with a mirror flip halfway. `Dash` takes 0.45 s: a short lean away, a fast start, a turn of his body where his facing changes, a small squash as he stops. `Smooth` and no 2nd word both mean "the chosen style"; there is no keyword for either, and `Cut` is the same in both.
- **The move takes about 1 second as a Glide (0.45 s as a Dash), and whatever it introduces waits for it.** That means `Smooth`, or no 2nd word (the scene default is the move). A side card (`Headline`, `Excerpt`, `Quote`, `Stat`, `Compare`, `Document`, `Timeline`, `Map`, `Logo`, `BRoll`), `{Image:}` or `{Video:}` that comes due during the glide is held until the character lands, so it appears about a second after its word (never more than about 1.25 s) — with Dash about half a second. Keep writing the `{Position:…,Smooth}` directly above the tag it introduces. A `Cut`, or a `{Position:}` that repeats the current side, holds nothing.
- **Fullscreen cards (`BigText`, `BigMedia`, `BigImage`, `Versus`, `,bigCenter` headlines) and `{…:End}` tags don't wait for a glide** — they can land while the character is still moving. The one exception: if a held side card is ahead of them in the script, they wait behind it, so the order never changes.
- **Don't close a beat within that second (half second, with Dash).** A card opened with `,Start` whose `{…:End}` is already due when the character lands is skipped, End included. The same goes for an `{Image:name,Start}` or `{Video:}` whose End or next media is already due, and the render report then lists it as "never started". Leave more than a second of narration after the move before closing what it introduced — a script must work with either style, so write for the Glide's second.
```
{Position:Left,Smooth}
{Position:Center,Cut}
```

### The close stance — `{Position:CloseLeft}` / `{Position:CloseRight}`
Two more values for `{Position:…}`: **the side layout of `Left` / `Right`, shot closer.** He is 1.6× larger at that side, facing the card, his feet under the bottom edge and his tail out of the frame — so the same card with the same Mugs is a different shot. It is how a video stops looking like one template: the picture stays, the framing changes.

- **It is a change of shot, so it always cuts.** He is there on the tag's frame, from anywhere — no glide, no pop-up, and nothing waits for him. `,Smooth` is read as `,Cut`. Leaving it for `Left` / `Right` / `Center` (or the other close stance) is a cut too.
- **The layout is the side layout.** Side cards and side `{Image:}` / `{Video:}` show opposite him exactly as at `Left` / `Right`; the stage is not wide. Write the card's `,Left` / `,Right` as you would for the plain position (`CloseRight` → the card `,Left`).
- **`Left` ↔ `CloseLeft` and `Right` ↔ `CloseRight` keep what is up** — the side card, image or clip that is open stays open. That is the main use: the card is up, and the shot cuts closer for his line about it, then back. Any other change (to the other side, to `Center`, to `Off` or a peek) ends a running `{Image:}` / `{Video:}` as it always does.
- **Use it on a line that is his, beside a card that is already up** — the reaction, the dry aside, the one word. Put it on its own line right above that line, and the plain `{Position:Left}` / `{Position:Right}` back on the line after the card's End. Hold it for a line or two; a whole section at the close stance is just a bigger Mugs.
- **Always go back to the plain side first — also when `Center` comes next.** A cut straight from a close stance to `Center` puts him behind the side card for the few frames it takes to close. Write `{Position:Left}` (his side) and then the `{Position:Center,Smooth}` on the same beat: he is back at his own size on that frame and glides to `Center` as the card closes, exactly as he did before the close shot existed.
- **A face change on the same beat cuts with it.** An emotion tag written with the close stance (or with the tag that takes him back) changes on the frame of the cut instead of animating across it. One written a line later animates as usual.
- **No zoom there.** `{Zoom:In}`, `{Zoom:Pullback}` and `{Zoom:ExtremeIn}` are ignored at a close stance, each with a warning (the shot is already the closer one, and the camera would enlarge the card beside him too). A `{Zoom:In}` run that is open when he cuts to it is released on that frame. Go back to `Left` / `Right` / `Center` before a zoom.
- **Every emotion works there**, with its usual transition — and the ones made with his hands (`PointCard`, `OpenPalmSide`, `Shrug`, `Sip`) read better at this size than anywhere else.
- **Leaving for `Off`, a peek or a lean** he slides out through his own side's edge at his size (the 0.60 s slide-out), then arrives as he would from off stage. With `,Cut`: a cut.
- **In front of what has the frame — `{Position:CloseLeft,Over}` / `{Position:CloseRight,Over}`** (also `{Position:CloseCenter,Over}`). A handover by the rules of *The handover* below — only from off stage or a small appearance, in front of the card or picture that has the frame, which dims to about 60 % and stays until its own End — but at the close stance's size, and **on the tag's frame**: he and the dim are there at once, no pop-up. The two side stances **lean 6° into the frame**, so he reads as stepping into the shot; `CloseCenter,Over` stays upright.
  - **He covers the side of the frame he stands on** — about a third of it. Over a full-frame photo or clip that is the point. Over a wide card with text, pick the side its lines don't reach (a quote is set from the left, so `CloseRight`) or use the plain `{Position:Center,Over}`.
  - **He keeps the pose, and the lean, after what was under him has gone**, until the next `{Position:…}` — so write one for the line that follows, or he speaks it leaning at the side of a bare frame. Every way out sets him upright.
  - From `Left` / `Right` / `Center`, or with nothing on the frame, `,Over` does nothing: he cuts to the plain close stance and the log warns once.
- The render report counts them: `stage.closeCount` and `stage.closeSeconds` (those seconds are on-screen time, so they are in `mugsOnScreenShare` too); the log line reads `[Stage] t=12.40s Mugs close at the right (cut, 1.60×)`.
```
{Position:Right}
{Stat:"40%","Services attach rate target","per employee, some US stores · MacRumors",Start,Left}
[matter-of-fact, level and even] Apple tracked something called a services attach rate.
{Position:CloseRight}
The target, MacRumors reports, was forty percent.
{Stat:End}
{Position:Right}
```

### The solo close-up — `{Position:CloseCenter}`
**`Center`, shot closer**: he is 1.8× larger and alone on the stage, his feet under the bottom edge, a little left of the middle with open backdrop beside him. It is for **his own lines** — the opinion, the question that ends a section — which otherwise are all spoken from the same `Center`.

- **It is a stance, not a zoom.** `{Zoom:In}` stops at 136 % and enlarges the backdrop with him; `{Zoom:ExtremeIn}` is a punchline device (his face only, every card cut away, and it must be closed). At `CloseCenter` he is large and the backdrop is not, nothing has to be closed, and it lasts until the next `{Position:…}`.
- **It always cuts**, like the side close stances: he is there on the tag's frame, from anywhere (also from off stage — no pop-up), and `,Smooth` is read as `,Cut`. Leaving it for `Center`, `Left` or `Right` is a cut; leaving for `Off`, a peek or a lean he sinks out at his size (0.60 s). `Center` ↔ `CloseCenter` keeps what is up; any other change is a new beat for a running `{Image:}` / `{Video:}`.
- **The layout is `Center`'s**: side cards are hidden and paused (a wide card that is still up when he cuts in from off stage closes behind him); full-screen cards (`BigText`, `Versus`, a `,bigCenter` headline, …) cover him as they cover `Center`.
- **No zoom there** — `{Zoom:In}`, `{Zoom:Pullback}` and `{Zoom:ExtremeIn}` are ignored with a warning, and a `{Zoom:In}` run that is open is released on the cut. For the face-only punchline go back to `{Position:Center,Cut}` and use `{Zoom:ExtremeIn}` as before.
- **No captions there.** With *Captions in gaps* on, the band would lie across his chest, his tie and his mug at this size, so captions stay off the frame while he stands at any close stance (§5 *"Captions in the gaps"*). A chapter title still shows above him when it has room.
- Counted with the side close stances in `stage.closeCount` / `stage.closeSeconds`; the log line reads `[Stage] t=94.10s Mugs close, alone (cut, 1.80×)`.
```
{Quote:End}
{Position:CloseCenter}
{ChinScratching}
[conversational, loose, off the cuff] So why would anyone press it for you?
```

### Mugs off stage — `{Position:Off}`, the peek — `{Position:PeekLeft}` / `{Position:PeekRight}` — and the lean — `{Position:LeanLeft}` / `{Position:LeanRight}`
Seven more values for `{Position:…}` (the corner bust, `CornerLeft` / `CornerRight`, is described with the peek and the lean below). They are how a video gets **evidence-first**: the card, clip or image has the whole frame while Mugs only narrates, and he comes back for the lines that are his.

- **`{Position:Off}`** — he leaves: an unhurried slide (0.60 s — slow off the mark, then away) out through the nearest edge (down, from `Center`). `{Position:Off,Cut}` removes him on the frame — except when a frame-filling `{Image:}` or `{Video:}` is written on the same beat: then he **stays until it has eased in over him** and is gone behind it, so he never blinks out of an empty stage. (An X post doesn't cover the frame, and a peek or lean is drawn in front of the picture: there the cut is on the tag.) The next `{Position:Left}` / `Right` / `Center` brings him back, **popping up from the bottom** (0.65 s: he eases up, drifts a little past his mark and settles softly) — or on the frame with `,Cut`.
- **His stage moves are calm on purpose.** Mugs is relaxed: no wind-up, no snap, no dead stop — the same feel as his one-second Glide. Don't write a script that needs him on or off in a few frames; use `,Cut` for that.
- **If the script's first `{Position:…}` is `Off`, the video opens without him** — on whatever the first card or image is.
- **While he is off (or peeking) the stage is wide:**
  - Side cards (`Headline`, `Excerpt`, `Quote`, `Stat`, `Compare`, `Facts`, `Document`, `Timeline`, `Map`, `Logo`, `BRoll`) appear **centred, about three quarters of the frame wide**, with their type scaled up as far as the card's height allows — a short quote or a headline gets big, a dense card (a Compare, a long passage) stays nearer its side size. A `,Left`/`,Right` on them is ignored **while the stage is wide** — but a card still open when he comes back to a side glides to the side its tag names (the left, when it names none), so close it before he returns or write the side opposite the one he returns to. A `Stat` on its own becomes one very large number.
  - `{Image:}` and `{Video:}` **fill the whole frame** (cropped to fit, never stretched) and a still gets a slow push-in. A **screenshot is never cropped through its text**: an `article_…` capture fills the frame with its top kept, an `x_post_…` is shown whole (a tall one scrolls) — see **Image**. `{BigImage:}` takes the full width. A `,Left`/`,Right` on them is ignored.
  - A card that is already open when he leaves or returns **glides** to its new place (0.35 s); it doesn't close.
  - Emotion tags still apply — you just don't see them until he is back, so set the face he should return with.
  - **Camera zooms are ignored** — `{Zoom:In}`, `{Zoom:Pullback}` and `{Zoom:ExtremeIn}` each log a warning and do nothing (there is no face to frame; the `ExtremeOut` of an ignored `ExtremeIn` is skipped quietly). Leaving also releases a `{Zoom:In}` run. Bring him back before a zoom.
- **He arrives on the word.** A return from off stage — a pop-up, a peek, a lean-in, with or without `,Over` — **starts early by its own duration** (0.65 s for a pop-up, 0.40 s for a peek or a lean), so he is standing there on the first word of his line, not rising through it. Only his move starts early: the tag's time is not changed, and everything else written on that beat (a card's End, a new card, his arrival face) still happens on it. An emotion written with the arrival is the face he comes up wearing. It is not done for `,Cut`, under a `{Black}`, on a `{Transition}` line, for the script's first position, or when he was already on screen (Left ↔ Right ↔ Center, and a peek or a lean that becomes a full position, move on the word). If he left too short a time before — his 0.60 s slide-out has to end first — the lead is shortened and he lands late by the difference: leave at least a second and a half between `{Position:Off}` and his return.
- **Cards don't wait for him to leave**, so write `{Position:Off}` directly above the card it makes room for; both land on the same word. They no longer wait for his pop-up when he comes back to a side either: he has landed by then (only a shortened lead makes them wait, for what is left of it). He pops up **in front of** a card that is closing on that beat, so `{Stat:End}` and `{Position:Center}` can share a line.
- **Going off or coming back ends a running `{Image:}`/`{Video:}`** (it is a new beat, like changing sides). Off ↔ peek keeps it.
- **Never leave the stage empty.** Mugs off with no card, image, clip, black or Pop on screen for more than 3 s logs a warning (and the render report counts it). If a line has nothing to show, bring him back for it.
- **`{Position:PeekLeft}` / `{Position:PeekRight}`** — only his head comes up over the bottom edge (0.40 s up, 0.35 s down again), at that side, in front of the card or picture. The stage **stays wide**. It is for **one short line of his** — an aside, a deadpan reaction — over a card that should stay up. `{Position:Off}` drops him again. **A peek and a full position are always "out, then in":** `{Position:Left}` / `Right` / `Center` after a peek makes him drop (0.35 s) and then pop up there (0.65 s) — one second in all, out of sight for a moment in between — and from a full position he slides out (0.60 s) before the peek comes up (0.40 s). That is how a peek becomes his entrance; write the `{Position:Center}` a second before the line that needs him standing there.
- **A `{Position:…}` that arrives while he is still moving on or off never makes him jump.** Caught on his way out and wanted back where he was, he comes back from where he is; wanted anywhere else, he finishes leaving first and then arrives; caught on his way in, he turns round from where he is. It works — but it reads as indecision, so leave him a second between two positions.
  - A peek sits in front of side cards, images and clips, but **behind the full-screen cards** (`BigText`, `BigMedia`, `BigImage`, `Versus`, `Graph`, `Clipping`, a `,Wide` Timeline, a `,bigCenter` headline) — don't peek over those, unless you write the peek with `,Over` (below).
- **`{Position:LeanLeft}` / `{Position:LeanRight}`** — his second small appearance: he **leans in over the left or right edge** at about mid-height — his head and one shoulder, tilted into the frame, facing its centre, the rest of him out of it. Use it where a second peek in a row would become a tic.
  - **Everything else is the peek's**: the stage stays wide, it is for one short line of his, cards never wait for it, it sits in front of side cards, images and clips and behind full-screen cards (unless written `,Over`), and its time counts as peek time in the render report (`mugsPeekShare`; `stage.leanCount` counts them).
  - He leans in in 0.40 s and is out again in 0.35 s. Like a peek it is always "out, then in": a full position (also the one on its own side), a peek, or the other lean makes him pull out first and arrive from there (a full position: 0.35 + 0.65 s).
  - He is at the side edge, beside a wide card rather than on it — so he covers none of its text. Pick the side that faces what he is talking about.
- **`{Position:CornerLeft}` / `{Position:CornerRight}`** — the **corner bust**, his third small appearance and the largest: he stands at a bottom corner **from the belly up**, facing the centre, in front of the picture — like a reporter in front of it. At a peek only his head shows, so every emotion made with his hands (`PointCard`, `Shrug`, `Sip`, `Popcorn`, `OpenPalmSide`) is lost while the evidence has the frame; here they read.
  - **Everything else is the peek's**: the stage stays wide, cards never wait for it, it sits in front of side cards, images and clips and behind full-screen cards (unless written `,Over`, which dims nothing), `{Position:Off}` drops him again, zooms are ignored, and he arrives on the word (his rise starts 0.65 s early).
  - He comes up in 0.65 s and is down again in 0.50 s — the peek's own move, given his pop-up's time because he travels nearly twice as far. With `,Cut` it cuts. Like a peek it is always "out, then in" to and from a full position, a peek, a lean and the other corner; a close stance from it is a cut.
  - **Use it over a full-frame photo or clip, on a line that is his.** He covers the lower corner of the frame — about 28 % of its width and half its height. **Not over something that is read**: over an `article_…` capture, or where he overlaps an X post or a wide card, the log warns (`{Position:CornerLeft} came up over …`) and the render report counts it in `stage.cornerTextWarnings`. Use a peek or a lean there.
  - Pick the corner the picture can spare, and the side that faces what he talks about. Its time counts as peek time (`mugsPeekShare`); `stage.cornerCount` counts them; the log line reads `[Stage] t=44.10s Mugs at the lower right corner (comes up to his belly, started 0.65 s early) — the stage is wide`.
- **The handover — `{Position:Left,Over}` / `{Position:Right,Over}` / `{Position:Center,Over}`.** Normally he comes back *after* the card has gone. With `,Over` he pops up **in front of** whatever has the frame — a full-screen card (`BigText`, `BigMedia`, `BigImage`, `Versus`, `Graph`, `Clipping`, a `,Wide` Timeline, a `,bigCenter` headline), a wide card, or a full-frame `{Image:}`/`{Video:}` — and talks to the viewer while it is still there; it then fades away behind him until it is just Mugs.
  - **Write it while he is off or peeking and the card is up**, on the line that is his. What is under him dims to about 60 % as he comes up, so he reads against it.
  - **Nothing rearranges for him**: a wide card stays wide and centred, a full-frame picture stays, `Center` hides nothing, and nothing waits for him.
  - **It ends when what is under him ends** — its own `{…:End}` or its duration. Put that End after his line. From then on his position follows its normal rules (at `Center`, side cards are hidden again).
  - **A new card, image or clip that comes due while he is in front of something closes it first**, then opens by the normal rules for where he stands.
  - **`{Position:Off}` while he is in front of something**: he leaves, and it comes back to full brightness and carries on.
  - **Zooms are ignored until it has closed** (`{Zoom:In}`, `{Zoom:Pullback}`, `{Zoom:ExtremeIn}` each log a warning): the camera would move him and not the card.
  - **A peek can take the word too** — `{Position:PeekRight,Over}` shows in front of full-screen cards, which a plain peek does not, and dims nothing.
  - With nothing on the frame, or when he is already on stage, `,Over` does nothing: he moves as he would without it and the log warns once. `,Over,Cut` is not a form — a third word is ignored with a warning. (For a handover that IS a cut, use a close stance: `{Position:CloseLeft,Over}` — §4 *"The close stance"*.) On a `{Transition:…}` line the word is ignored (the transition clears the frame).
  - The render report counts them: `stage.handovers` and `stage.overSeconds`; the log line reads `[Stage] t=12.40s Mugs back at Center (pops up over Versus)`.
```
{Position:Off}
{Versus:"Apple's rule for apps","Removed.","Apple's own stores","A 40% target",Start,Vs}
[dry] One rule for the apps. One target for the stores.
{Position:Center,Over}
Different departments, probably.
{Versus:End}
```
- The render report's `stage.ledArrivals` counts the returns that started early and `stage.shortenedLeads` those that could not take their whole lead (0 is the goal); the log line reads `[Stage] t=12.40s Mugs back at Center (pops up, started 0.65 s early)`.
- The render report (`--auto-script` result JSON) gives `mugsOnScreenShare` and `mugsPeekShare`, and `Player.log` ends with `[Stage] Mugs on screen 41.2 % of 312.4 s (off 6 times)`.
```
{Position:Off}
{Stat:"40%","Sign-up target per employee","some US Apple Stores · MacRumors",Start}
[matter-of-fact, level and even] Apple tracked something called a services attach rate.
{Position:PeekRight}
[dry] Or sixty.
{Stat:End}
{Position:Center}
[dry] So what did missing it cost you?
```

### Camera zoom — `{Zoom:Type}` `[,Cut]` `[,D=seconds]`
`In` (push in for focus/intensity — **stacks**, see below), `Out` (pull all the way back), `Reset` (instant snap to default), `Pullback` (snap wide, drift wider, jump back), `ExtremeIn`/`ExtremeOut` (hard close-up on the punchline — see below).
- `In` and `Out` are **slow eased glides (~0.7 s, ease-in-out)**, not snaps — the camera settles about a second after the word the tag sits on. Add `,Cut` when you want the snap.
- **`{Zoom:In}` stacks, up to three steps.** Each `{Zoom:In}` leans in one step further than the last — **112% → 124% → 136%** by default — gliding on from wherever the camera is. Consecutive `In` tags build a slow push across a few lines. A **fourth** `{Zoom:In}` before the run ends is ignored (logged).
- **`{Zoom:Out}` releases the whole run** — one glide from any step straight back to normal framing, never one step at a time. `{Zoom:Reset}` does the same as an instant snap. Either way the next `{Zoom:In}` starts again at step 1.
- `,Cut` = snap instead of animating — on an `In` it snaps to the next step (ignored by `Reset`/`Pullback`/`ExtremeIn`/`ExtremeOut`).
- `,D=seconds` on an `In` = **release the whole run** that long after the tag, as one glide back to normal (even if the steps were `,Cut`). Every later `{Zoom:In}` in the run restarts that countdown from its own tag; a later `,D=` replaces the length. A `{Zoom:Out}` or anything else that ends the run cancels it. For `Pullback`, `,D=` is the drift length instead.
- **What else ends a run** — no `{Zoom:Out}` needed before any of these; the next `{Zoom:In}` after them starts at step 1:
  - **Things that cover the whole frame** — the camera **snaps** back to normal hidden behind them, so nothing is seen: `{Black:N}` and `{Black:Start}`; a `{Transition:…}` (at its covered midpoint, *before* any zoom on the transition line is applied — so `{Transition:Wipe} {Zoom:In}` opens the new section at step 1, under cover); a big headline (`,bigCenter`, timed or held — the snap lands once its panel has slid fully up).
  - **Things that leave the scene visible** — the camera **glides** back (~0.7 s) as they appear: `{BigText}` (a timed one, or the **first** line of a line-by-line stack), `{BigMedia}`, `{BigImage}`, `{Versus}`, `{Graph}`, `{Clipping}` (the first sheet) and a `,Wide` `{Timeline}`. A `{Pop}` releases the run too.
  - **Mugs leaving** — `{Position:Off}`, a peek or a lean: there is no face left to lean in on (snapped under a `,Cut`, a glide otherwise).
  - **A cut to a close stance** — `{Position:CloseLeft}` / `{Position:CloseRight}` / `{Position:CloseCenter}`: the camera snaps back on the frame of the cut (the cut is the change of framing).
  - `{Zoom:ExtremeIn}` (its `ExtremeOut` comes back to **normal** framing — see below) and `{Zoom:Pullback}`.
- **No zoom while Mugs is off or peeking, or at a close stance.** `{Zoom:In}`, `{Zoom:Pullback}` and `{Zoom:ExtremeIn}` are ignored there, each with a warning (§4 *"Mugs off stage"*, *"The close stance"*, *"The solo close-up"*).
- **Release the run before a side card, `{Image:}` or `{Video:}`.** One that comes in while the camera is still leaned in is shown anyway, but it logs a warning.
```
{Zoom:In}
{Zoom:In,Cut,D=4}
{Zoom:Pullback,D=3}
{Zoom:Out}
```
A three-step push, released by `{Zoom:Out}`:
```
[deadpan] They called the outage "minor."
{Zoom:In}
[slowing down] It took down payments.
{Zoom:In}
[flat] Then logins.
{Zoom:In}
[deadpan] Then the status page that said it was minor.
{Zoom:Out}
[dry] Anyway.
```

### Extreme close-up — `{Zoom:ExtremeIn}` … `{Zoom:ExtremeOut}`
A hard punch-in to a **close-up on Mugs's face**, used to punctuate a punchline. Both edges are **jump cuts** — no push, no easing, no motion whatsoever. The frame appears, holds dead still, and is gone.

**These two tags are a pair. Every `{Zoom:ExtremeIn}` needs a `{Zoom:ExtremeOut}`.**

- **You control the length by where you put the out tag**, not with a number — exactly like `{Video:}` (§4). Put `ExtremeIn` before the line you want in close-up and `ExtremeOut` after it. Want the close-up over three sentences? Put the out tag after the third.
- **No duration value.** `,D=` is ignored on both tags; so is `,Cut` (they're always cuts).
- The camera **finds his face wherever he's standing** — `Left`, `Right` or `Center` all work, no position change needed.
- **A close-up ends a `{Zoom:In}` run.** `ExtremeOut` comes back to **normal framing**, not to the push-in — if you want to lean in again afterwards, start over with a new `{Zoom:In}` (step 1). With no run active, `ExtremeOut` restores the exact framing that was on screen before the punch. You never need a `{Zoom:Reset}` after one.
- `ExtremeIn` **instantly cuts away every card and media item on screen** (side cards, BigText/BigMedia/BigImage/`bigCenter` cards, anything queued, `{Image:}`/`{Video:}`) on the same frame as the camera snap, with no fade. They **do not come back on `ExtremeOut`**, and a later End tag for one of them (`{Stat:End}`, `{Image:End}`, `{Video:End}`…) is a harmless no-op. An End tag on the same word as `ExtremeIn` is part of that cut. Never put a card or media between `ExtremeIn` and `ExtremeOut`: it is blocked (with a warning) for as long as the close-up is held. `{Black:}` is not affected.
- An emotion tag placed on the same beat as `ExtremeIn` / `ExtremeOut` (e.g. `{Shocked}` right next to the in tag, or `{Shrug,Cut}` on its own line just above the out tag) **swaps instantly, on the cut's own frame** — the camera snap is the transition, so the global presenter animation (shrink / grow / crossfade…) is skipped for that swap. "The same beat" means no spoken word between the two tags: side by side, or on adjacent lines (a `[stage direction]` between them doesn't count). Such tags always fire together, on the next word's onset (§5), and any emotion within 0.4 s of either cut is moved onto it. Write an explicit style (`{Shocked,Shrink}`) if you really want an animation there.
- Silent by default — the missing sound is usually the joke.
- **Forget the out tag and the close-up stays up for the rest of the video.** This is the one way to really break the effect.

```
[deadpan] They shipped it on a Friday. To production. With no tests.
{Zoom:ExtremeIn}
[flat] On a Friday.
{Zoom:ExtremeOut}
[dry] Anyway.
```
Hold it across a few lines when the whole beat is the joke:
```
{Zoom:ExtremeIn}
[flat] No tests. No staging. No rollback plan.
[deadpan] Just vibes, and a production database.
{Zoom:ExtremeOut}
```
Place each tag on its own line, like any other tag (§5) — it fires as the narration reaches the next spoken word.

### Black cut — `{Black:seconds}` or `{Black:Start}` … `{Black:End}`
Hard-cuts a **fullscreen** black plane in (covering the character and all cards), then cuts out. No fade — pure jump cut. Great for dramatic beats / scene breaks. Two forms:

**Timed** — holds for `seconds`, then cuts out on its own:
```
{Black:2}
```

**Held pair (preferred when narration plays under the black)** — you can't know how long the spoken words under a black will take, so instead of guessing a number, open it with `{Black:Start}` and cut back with **`{Black:End}`** placed after the last line the black should cover — the same in-tag/out-tag principle as `{Video:name}`…`{Video:End}` and `{Zoom:ExtremeIn}`…`{Zoom:ExtremeOut}`. Both edges are jump cuts, and the cut back out lands exactly on the word where you put the End tag.
```
{Black:Start}
[flat] And for three days, nobody noticed.
[deadpan] Three. Days.
{Black:End}
```
- **Always close the pair.** Unlike `{Video:}`, nothing else ends a held black — no position change, card, or media dismisses it. An unclosed `{Black:Start}` stays black until the narration ends, where it's force-closed with a warning.
- `{Black:End}` with no black showing is harmless (like a stray `{Video:End}`).
- **A `{Black:Start}` on the script's final words can't be held** — nothing after the narration will ever close it, so it plays as a short ~2s timed cut instead. For an intentional closing black, use the timed form (`{Black:2}`).
- **A question hang — hold the black in silence with `{Pause}`.** End the covered line, put a `{Pause}` on its own line, then `{Black:End}` on its own line **below** it. The silence is exactly where the tag is, and the End tag — being below the pause — cuts back on the payoff's first word:
  ```
  {Black:Start}
  [quietly] So if no key leaked... who signed?
  {Pause:1.2}
  {Black:End}
  [genuinely baffled, voice rising] {Position:Left,Cut}{Shocked}The keys did.
  ```
  **Scripts that still use a voiced `[pause]` for this** must close the black inline instead: put `{Black:End}` at the start of the return line, after its stage direction, with the return frame's tags behind it (`[genuinely baffled, voice rising] {Black:End}{Position:Left,Cut}{Shocked}The keys did.`). The voice (v3 and v4 alike) puts the silence wherever it likes after a `[pause]`, so an own-line End can cut back early and leave the silence playing on the revealed frame. With `{Pause}` that workaround is no longer needed.

### End screen — `{EndScreen:seconds}`
A **held closing layout** for YouTube's own end-screen elements. A take normally ends two seconds after the last word — and YouTube lays its elements (the next video, the subscribe button) over a video's last seconds, where they would sit on Mugs's sign-off or on nothing. With this tag the video goes on after the last word, on a layout that has room for them.
```
Mugs out.
{EndScreen:15}
```
- **It is the script's last line** — on its own line, after the last spoken line. One per script. A tag written after it is ignored (warning); words written after it are still spoken, and the end screen starts after them (warning).
- **5 to 20 seconds** — what YouTube allows for an end screen; a number outside that is clamped (warning). It is not spoken and nothing is sent to the voice: the video is simply that much longer.
- **What shows.** When the last word has ended, whatever is still up ends on that frame (a card, a picture, a black, a zoom) and the layout is there: **Mugs at his close stance on the left**, with the emotion he had, and on the right the line WATCH NEXT over two **empty framed slots** — a 16:9 one for a video and a round one for the subscribe button. The slots hold nothing: you lay YouTube's elements over them in YouTube Studio. Where they are is in the run's result (`endScreen.slots`, each as shares of the frame).
- **Nothing else happens during it**: no captions, no chapter label, no zoom, no camera drift — only his idle sway. The music bed plays on through it and fades out at its end.
- Don't write a `{Position:…}` for it — the end screen places him — and don't leave a held card or a `{Black:Start}` open for it to clean up.
- It needs no `{Timestamp}`, and no chapter is written for it.
- Both Video styles (in Hand-drawn the slots are white boxes with the black outline).

### Scene transitions — `{Transition:Type}` `[,speed]`
A **whole-screen transition** that covers the screen, reconfigures the scene *behind* the cover, then reveals — so each one reads as a fresh section break. Three variants:

| Type | What it looks like | Total |
|---|---|---|
| `Wipe` | An orange panel, slightly skewed, sweeps left → right across the whole screen. | ~0.72s |
| `Shutter` | Two dark bars close in from the top and bottom, meet in the middle (a thin orange line on each inner edge), then retract. | ~0.68s |
| `Iris` | A dark circle grows from the center until it covers the frame, then shrinks back open on the new scene. | ~0.72s |

Optional second value = **speed scale** — `1.0` is normal, `1.2` is 20% slower, `0.8` is 20% faster:
```
{Transition:Wipe}
{Transition:Iris,1.2}
{Transition:Shutter,0.8}
```

**The key rule — put the whole scene change on the transition's own line.** Unlike every other tag, a transition *gathers the other tags sitting on its line* and applies them **at the hidden midpoint, the moment the screen is fully covered** — not when the narration reaches each one. So write the transition first, then on the **same line** put every tag for the new section: position, emotion, mood, a content card, an image/video, a zoom. The instant the screen reveals, the character is already in its new spot, the old card already swapped or cleared, the new image already up, and the camera already at its new zoom — nothing is ever seen sliding in or popping up.
```
{Transition:Wipe} {Position:Right} {Serious} {Mood:Tense}
Okay, here's the part that should actually worry them.
```
- **Position and zoom are snapped** under cover (no visible glide). **That includes `{Position:Off}`, a peek and a lean**: he is gone (or peeking) when the screen reveals, and nobody sees him leave. A full-screen card or picture for the new section goes on the same line, so the stage is not empty at the reveal.
- **No content card on the line → the content zone is cleared** under cover (any headline/card on screen disappears). **A content card on the line → it replaces** whatever was showing.
- **A transition on the first line of a section gets its own silence.** The section break plays out as: last word → a short beat → the transition → a shorter beat → the new section's first word. Nothing is ever spoken behind the cover. You don't author this and you don't write a duration for it — the gap is sized automatically from the transition's own length, so `{Transition:Iris,1.2}` gets a proportionally longer one.
- **A transition placed mid-section still plays over the narration.** Only a section-opening one (nothing spoken before it — see §5) is given silence. That's deliberate: a mid-read transition is a flourish, not a break.
- A transition fired while another is still playing is ignored, so two can't overlap.

> Place a `{Transition:…}` on the **first line of a new section** (just under the `## HEADING`). Want a *smooth* zoom that glides in over the new section instead of a snap? Put that `{Zoom:In}` on the **next** line, not the transition line — only tags on the transition's own line are applied under cover.

### Background mood — `{Mood:Variant}`
Crossfades the animated background to a new mood over ~3 seconds. Variants: `Calm`, `Energetic`, `Tense`, `Playful`, `Minimal`. Use it on a transition line (it starts crossfading at cover) or on its own line anywhere. No duration needed.
```
{Mood:Energetic}
{Transition:Iris} {Position:Center} {Mood:Calm}
```
> No-op if the scene has no background mood system wired up — safe to use either way.

### Cut a card or picture in and out — `,Cut`
Any **one** card, picture or overlay can be shown on a **cut** instead of easing in and out: write **`,Cut` as the tag's last word** — after everything else it takes (the duration or `Start`, a side, a Stat arrow, a Document stamp, a Versus sign, `,bigCenter`, `,Photo=`, `,Scroll`, `,Wide`, `,Bars`/`,Line`/`,Share`, `,Cropped`).
```
{Position:Right,Cut}
{Stat:"$31.6B","Services revenue","last quarter",5,Win,Left,Cut}
{BigText:THE BUTTON,Cut}
{Versus:"They say","Free","The bill says","$9.99 a month",5,Cut}
{Image:apple_store_front,4,Cut}
{Video:store_broll,Cut}
{BigMedia:apple+google,4,Cut}
{BigImage:article_macrumors_crackgate,6,Cut}
{Clipping:"Apple Store Subscription Sign-Up Controversy Exposed","Subscription Sign-Up","MacRumors",Cut}
{Pop:"On their device.",Cut}
```
- **What it does.** That one tag is shown the way the Hand-drawn style shows every tag (§5 *"Video style"*): the card is there **complete** on the frame its tag fires — no slide, no fade, its entrance already over (the number counted, the bars full, the line drawn, the highlight on, the stamp down, every line of the tag at once) — and **gone on the frame it ends** (its End, its time, or the next card replacing it). What belongs to the card goes with it: its dim over the scene is there and gone on those same frames; it holds still (no idle float); it doesn't glide to the wide slot when Mugs leaves, or back when he returns — it is simply in the new slot. Its own sound still plays (card in, a BigText line, a clipping's paper); a Stat's count-up clicks don't (nothing counts up).
- **Nothing else changes — and never *when*.** The look stays Classic. The tag before it, the tag after it, Mugs and the camera do exactly what they did without the keyword. A cut card written under a gliding `{Position:…}` still waits for him to land; a card waiting behind another still waits for that one to leave, and that one still fades out unless it, too, was written `,Cut` (two cut cards swap on one frame). For a whole beat to snap, write `{Position:…,Cut}` above it as well — and release a zoom run with `{Zoom:Out,Cut}` rather than `,D=`, which always glides back.
- **The opening tag only.** A held card's `{…:End}` needs nothing: the cut belongs to the card from its opening tag. A **run** takes its cut from its **first** tag — BigText line by line, logos one by one (and their `{BigMedia:Strike,…}`), Timeline nodes and their `Span`, Clipping sheets, a Pop run: every later item is simply there on its word, and a `{Mark:…}` lands the way the card it marks was opened. A `,Cut` on a later item, an End or a mark is accepted and changes nothing.
- **Pictures.** `{Image:…,Cut}` and `{Video:…,Cut}` are there on their frame, without the slide and fade, and gone on the frame they end (a picture always leaves on a cut). A cut picture **holds still**: no push-in, and a page that scrolls (an `article_…` capture, a tall `x_post_…`, a `,Scroll` page) goes down in page-down jumps. To cut in and still keep Classic's slow push-in and smooth scroll, write **`,Push,Cut`** — `{Image:apple_store_front,4,Push,Cut}`, also on `{BigImage:…}` (on a clip it changes nothing). Standing in front of a cut picture or card (`{Position:…,Over}`), Mugs's dim goes on the frame it does.
- **Where it changes nothing.** In the Hand-drawn style, where every tag already cuts. `{Position:…}`, `{Zoom:…}` and the emotions have their own `,Cut` (see their entries); `{Black}` always cuts; `{Transition}` and `{Mood}` are not changed by it.
- **Last, or it isn't the keyword.** `{Image:name,Cut,4}` is a malformed tag and shows nothing. Spell it `Cut`, capitalised, with no space.

### Media & asset cards — names must be real (read before using any 📁 or 🎬 tag)

Six tags don't carry their own content — they **look up a name** and display whatever file/asset that name points at. If the name doesn't resolve, the tag is still stripped from the narration (so it isn't read aloud) but **the card shows nothing** — a blank slot, or for `BigMedia` a plain-text fallback of the name. This silent failure is the #1 reason "a media card didn't work."

There are **two separate places** a name can resolve against, and they do **not** share names:

| Tag | Resolves against | `name` is… |
|---|---|---|
| `{Image:name}` 📁 | disk folders `Images/`, `CEO/`, `TwitterPosts/`, `Flags/`, `Logos/`, `Drawings/` (searched in that order) | an image **filename**, no extension (e.g. `privacy_headline`) |
| `{BigImage:name}` 📁 | the same image folders as `{Image:}` | an image **filename**, no extension |
| `{Video:name}` 📁 | disk folder `BRoll/` | a video **filename**, no extension |
| `{Logo:name}` 🎬 | the Unity **`ContentCardAssets`** asset (logo list) | a configured **company name** (case-insensitive) |
| `{BigMedia:name}` 🎬 | the Unity **`ContentCardAssets`** asset (logo list), then `Resources/Media/` — and, **for the one-by-one logo run only**, then the disk `Logos/` folder (case-insensitive) | a configured **company name** — in a logo run also a `Logos/` **filename** (no extension) |
| `{BRoll:description}` 🎬 | the Unity **`ContentCardAssets`** asset (clip list) | a configured **clip description** (case-insensitive) |

Rules for every 📁 / 🎬 tag:
- **Use only names that appear in `MEDIA_LIBRARY.md`.** Type them **exactly**, matching case, **without the file extension**. Don't invent names and don't reuse placeholders like `ArticleTemp` / `VideoTemp`.
- **Note the two `BRoll`s are different tags.** `{Video:name}` plays a **file** from the `BRoll/` disk folder (silently, under the narration, until its `{Video:End}` or the next beat). `{BRoll:description,4}` is a **side card** that resolves a *description* through the Unity asset. They are not interchangeable.
- **No `MEDIA_LIBRARY.md`? Don't use these tags at all.** Reach for a self-contained ✅ card instead: a `Headline`, `Stat`, `Quote`, `Excerpt`, or `BigText` conveys the same beat with text you write inline, and it always renders. A script full of working text cards beats a script with blank media slots.

---

### Image — `{Image:name}` or `{Image:name,seconds}`  📁
Shows an image in the media area. `name` is the file name (**extension omitted**) found in any of the image folders under the media root (`Images/`, `CEO/`, `TwitterPosts/`, `Flags/`, `Logos/`, `Drawings/` — the folder itself is never written in the tag) — see *"Media & asset cards"* above; use a real name from `MEDIA_LIBRARY.md`. Duration optional — defaults to **3s**.

**Choosing a side — optional `,Left` / `,Right` (last value — only a `,Cut` may follow it).** Like the side content cards, the image sits on the **left** of the screen by default and slides in from that side with the same eased overshoot entry the cards use. Append `,Left` or `,Right` as the **final** value (before an optional `,Cut`) to pick the side it rests on (and slides in from) — `,Right` mirrors the media slot to the right of the screen. Place the presenter on the opposite side (`{Position:...}`) so they don't overlap it.
```
{Image:privacy_headline,4}
{Image:privacy_headline,4,Right}
{Image:stock_chart,Right}
```

**Holding an image — `{Image:name,Start}` … `{Image:End}` (optional).** When an image should stay up for as long as some narration runs — which you can't know in seconds — swap the duration for the keyword **`Start`** and close with **`{Image:End}`** placed after the last line the image should cover. It works exactly like `{Video:name}`…`{Video:End}`: the image stays up under everything between the two tags and leaves precisely where the End tag sits in the narration. A `,Left`/`,Right` side still goes **last, on the opening tag only** (`{Image:name,Start,Right}`), never on `{Image:End}`. Like a `{Video:}`, the end tag is a safety-netted pair: an unclosed held image still ends at the next beat (a position change, a content card, the next `{Image:}`/`{Video:}`) or shortly after the narration ends. `End` is a **reserved name** here too — an image file literally called `End` can't be shown (rename it).
```
{Image:stock_chart,Start,Right}
Look at the cliff in March. That is the exact day the policy leaked, and the market never forgave them for it.
{Image:End}
```

**Full frame while Mugs is off.** With `{Position:Off}` (or a peek or a lean) in force, an `{Image:}` fills the whole frame instead of the side slot, cropped from its centre to fit, with a slow push-in. A `,Left`/`,Right` is ignored there. That is right for a photo; **a screenshot is text, and the file's name decides how it is shown** — no keyword:
- **An article capture — a name starting `article_`** — still fills the frame edge to edge. It **starts on its top** — masthead and headline — rests there for a good second, and then **scrolls down slowly** (65 px a second) until its bottom is in, where it stays. A 4:3 capture has a quarter of itself below the frame and takes about 7.5 s to show all of it; held or timed it moves at the same calm rate, so a short one simply shows less. Give an article at least 4–5 s, and hold it (`,Start` … `{Image:End}`) under the lines that read from it. (A capture no taller than the frame has nothing to scroll to: it keeps its top and pushes in a slight 2 %.)
- **An X post — a name starting `x_post_`, or any file in `TwitterPosts/`** — is shown **whole**, as large as fits, floating on the backdrop with the cards' shadow (its see-through margin is trimmed away). It grows 3 % while it is up; nothing is cropped.
- **A post too tall to read whole** (about one and a half times as tall as it is wide, or more) is shown at a **readable width — half the frame — and scrolls** slowly from its top to its bottom. Held (`{Image:x_post_name,Start}` … `{Image:End}`) it moves at a calm fixed rate and rests at the bottom: give it the lines it needs — a post twice as tall as wide takes about 10 s. Timed (`{Image:x_post_name,8}`) it reaches the bottom exactly as its time is up; **under about 6 s that is too fast to read and logs a warning** saying how long it needs.
- Everything else — peeks and leans over it, `{Position:…,Over}` in front of it, a run of images that cut — works as for any full-frame image. In the **side slot** (Mugs at `Left`/`Right`) and in `{BigImage:}` nothing changes. An explicit `,Scroll` still means the full-width page scroll below, whatever the file is called.
- **A sentence of the page can be highlighted** — `{Mark:"phrase"}` while the capture is up, when it came with a marks file. The page then goes to each marked sentence instead of scrolling from top to bottom on its own. See **Mark on a real screenshot** under *Content cards*.

**Images back to back — a run (Mugs off only).** While one full-frame image or clip is up, the next held `{Image:name,Start}` or `{Video:name}` **cuts** straight to it — no slide, no gap — so three images can follow three short sentences. Close the last one with `{Image:End}` / `{Video:End}`. Give each at least 0.6 s; one replaced sooner logs a warning.
```
{Position:Off}
{Image:store_front,Start}Open Settings. {Image:settings_page,Start}Tap your name. {Image:subscriptions_page,Start}Tap Subscriptions.
{Image:End}
```

**A tall page — optional `,Scroll`.** For a screenshot much taller than the frame (a long article, a terms page): `,Scroll` fits it to the slot's **width** and pans from its top to its bottom. It goes right after the duration or `Start`, **before** any `,Left`/`,Right`.
- Timed (`{Image:page,8,Scroll}`): it reaches the bottom exactly as its time is up.
- Held (`{Image:page,Start,Scroll}`): it moves slowly at a fixed rate and rests at the bottom until `{Image:End}`.
- An image that isn't taller than its slot at that width is shown as usual, with a warning. On a `{Video:}` the keyword is ignored (with a warning). `{BigImage:name,8,Scroll}` works the same way.
```
{Position:Off}
{Image:terms_of_service_page,Start,Scroll}
[matter-of-fact, level and even] It's in the guidelines, the rulebook every app has to follow.
{Image:End}
```

**On a cut — `,Cut` (last word).** `{Image:name,4,Cut}` is there on its frame and holds still; `{Image:name,4,Push,Cut}` cuts in and keeps the push-in. See *"Cut a card or picture in and out"* above.

### Video — `{Video:name}` … `{Video:End}`  📁
Plays a video clip file from the `BRoll/` disk folder — `name` is the **filename without extension** (a real one from `MEDIA_LIBRARY.md`). **The clip is always silent and the narration keeps playing right over it** — treat it as b-roll under the voice, not as a break in the read. (Not to be confused with the `{BRoll:description}` **side card**, which resolves a description through the Unity asset — see *"Media & asset cards"*.)

**Don't give a video a duration — you can't know one.** You have no idea how many seconds the narration under a clip will take once it's spoken, so any number you write is a guess that cuts the b-roll off mid-sentence. Instead the tags work **exactly like `{Zoom:ExtremeIn}` … `{Zoom:ExtremeOut}`**: `{Video:name}` opens the clip, and you close it with **`{Video:End}`** placed after the last line the b-roll should cover. The clip loops under everything between the two tags and cuts precisely where the end tag sits in the narration.

```
{Position:Right}
{Video:hardDriveSpinning}
He killed the process. Most of it was already gone. Twenty years of files, walking out the door while he watched.
{Video:End}
[flat] That's the whole story.
```
Here the clip runs under the three narrated sentences and ends exactly before the last line — no guessing required.

**Unlike `ExtremeOut`, the end tag is optional.** A clip with no `{Video:End}` still ends on its own at the next beat, so an unclosed video never runs away:

- the presenter **moves to a different position** (`{Position:Center}`, or the other side),
- a **content card** appears (`Stat`, `Quote`, `Headline`, `Excerpt`, `Logo`, `BRoll`, or a feature card),
- the **next `{Image:}` or `{Video:}`** fires,
- or the narration ends.

Reach for `{Video:End}` whenever none of those beats falls where you want the clip to stop — it's the only way to end b-roll **mid-read**, without moving the presenter or spending a card. `{Video:End}` where no clip is playing is harmless. `End` is a **reserved name**: a clip file literally called `End` can't be played (rename it).

A number is still accepted (`{Video:name,6}`) but it only sets a *minimum* — it can not cut a clip short, and it matters only for a clip placed on the script's final words.
```
{Video:datacenter_broll,6}
```

**Choosing a side — optional `,Left` / `,Right` (last value — only a `,Cut` may follow it — opening tag only).** Like `{Image:}` and the side cards, the clip plays on the **left** of the screen by default and slides in with the cards' eased overshoot entry. Append `,Left` or `,Right` as the **final** value of the *opening* tag to pick the side it rests on (and slides in from) — never on `{Video:End}`. Place the presenter on the opposite side so they don't overlap it.
```
{Video:hardDriveSpinning,Right}
{Video:datacenter_broll,6,Right}
```

**On a cut — `,Cut` (last word, opening tag only).** `{Video:name,Cut}` is there on its first frame, without the slide. See *"Cut a card or picture in and out"* above.

### Content cards (side panel — character must be Left/Right)

**Choosing a side — optional `,Left` / `,Right`.** Every card in this group appears on the **left** of the screen by default. Add `,Left` or `,Right` as the **final** value (right after the duration; only a `,Cut` may follow it) to choose which side it **sits on** (and slides in from); omit it to keep the default (`Left`). A `,Right` card mirrors the left layout over to the right side of the screen. This is independent of rule 8 — the character must still be at `Left`/`Right` for any side card to show at all, and the card's side does **not** move the character (place the presenter with `{Position:...}` so they don't overlap a same-side card). (For `Headline`, the side is an alternative to `,bigCenter` — a `bigCenter` headline is centered, so it takes no side.)

**On a cut — `,Cut` (last word, every card in this group).** The card is whole on its word and gone on the frame it ends — see *"Cut a card or picture in and out"* above. `{Stat:"…","…","…",5,Loss,Right,Cut}`, `{Quote:"…","…","…",Start,Cut}` … `{Quote:End}`.

**Holding a card — `Start` … `{Tag:End}` (optional, every card in this group except `Timeline`, which is always held).** When a card should stay up for as long as some narration runs — which you can't know in seconds — swap its duration number for the keyword **`Start`** and close it with the matching End tag (`{Headline:End}`, `{Excerpt:End}`, `{Quote:End}`, `{Stat:End}`, `{Logo:End}`, `{BRoll:End}`, `{Compare:End}`, `{Facts:End}`, `{Document:End}`, `{Map:End}`) placed after the last line the card should cover. Same in-tag/out-tag principle as `{Black:Start}`…`{Black:End}`, `{Video:name}`…`{Video:End}` and `{Zoom:ExtremeIn}`…`{Zoom:ExtremeOut}`: the card slides in exactly where the `Start` tag sits and leaves exactly where the End tag sits, so its timing always matches the words.
```
{Position:Left}
{Quote:"We believe transparency is at the core of everything we do.","Sarah Mitchell","VP of Communications, MegaCorp",Start}
[dry] Keep that sentence on screen while I read what they actually did.
[flat] Because the contrast is the whole story.
{Quote:End}
```
- `Start` sits **exactly where the duration number would**; an optional `,Left`/`,Right` may still follow it (`{Stat:"…","…","…",Start,Right}`), and it goes on the **opening** tag only — never on the End tag. (A `Stat` arrow or a `Document` stamp keyword sits between them: `…,Start,Loss,Right`, `…,Start,Allegation,Right`.)
- **Always close the pair, with the matching type** — `{Quote:End}` closes a Quote, not a Logo. An End tag with no matching card up is harmless. An unclosed held card is force-closed when the narration ends, with a warning — but everything that normally clears cards still applies first: a `{Transition:…}` wipes it, moving to `Center` hides it, and a later card replaces it.
- `End` is a **reserved word** for `Logo` names and `BRoll` descriptions (a company literally named "End" can't be shown).
- **Side cards and the big headline.** A `,bigCenter` headline holds the same way — see *"Holding a big headline"* under **Headline** below — and so does the fullscreen `Versus` (`…,Start` … `{Versus:End}`). The other fullscreen feature cards (`BigMedia`, `BigImage`) stay timed. (`BigText` has its own held mode — the line-by-line flow, see below; `Timeline` works the same line-by-line way.)

**Headline** — a news headline with its source. Add `,bigCenter` to promote it to a fullscreen centered card, **or** `,Left`/`,Right` to choose which side of the screen a normal side-panel headline sits on.
```
{Headline:"Tech Giant Quietly Changes Privacy Policy","The Verge",5}
{Headline:"Markets React Within the Hour","Bloomberg",5,Right}
{Headline:"40% User Growth After Privacy Backlash","Android Authority",5,bigCenter}
```
Fields: `"headline","source",duration|Start[,bigCenter|,Left|,Right]`

**Holding a big headline — `{Headline:"…","…",Start,bigCenter}` … `{Headline:End}` (preferred when narration plays under it).** You can't know how long the words under a fullscreen headline will take to say, so a number either cuts it off mid-sentence or leaves it hanging over the next beat. Put **`Start`** where the duration goes, keep `,bigCenter` after it, and close it with **`{Headline:End}`** after the last line it should cover — the same in-tag/out-tag principle as `{Black:Start}`…`{Black:End}` and `{Zoom:ExtremeIn}`…`{Zoom:ExtremeOut}`. The headline slides in exactly where the `Start` tag sits and slides out exactly where the End tag sits.
```
{Position:Center} {Serious}
{Headline:"Tech Giant Quietly Changes Privacy Policy","The Verge",Start,bigCenter}
[slowing down, serious] Read that again. Quietly. On a Friday night.
[dry] Nobody was supposed to notice.
{Headline:End}
```
- `Start` sits **exactly where the duration number would**, and `,bigCenter` stays **last** (only a `,Cut` may follow it): `"…","…",Start,bigCenter` — never `bigCenter,Start`.
- It's closed by the plain **`{Headline:End}`** — there is no `{BigCenter:End}`. Same End tag as a held side headline; don't hold a side headline and a big headline at the same time.
- It works from **any position, including `Center`** — it covers the presenter, and its `{Headline:End}` lands even while the presenter is centered.
- **Always close the pair.** An unclosed big headline is force-closed when the narration ends, with a warning — but a `{Transition:…}` or a `{Zoom:ExtremeIn}` still wipes it first (its later `{Headline:End}` is then harmless).
- A card that comes due while it's up waits behind it and slides in after `{Headline:End}` — so don't put other cards inside the pair.
- **A closing end-card on the script's final words should stay timed** (`{Headline:"…","…",5,bigCenter}`) — nothing is spoken after it to hold it open, so a held one would be force-closed as soon as it appears.

**Excerpt** — a longer quoted passage with one phrase highlighted, plus attribution. Use for document / terms-of-service / report quotes. The 2nd field must be a phrase that appears in the 1st field.
```
{Excerpt:"Users hereby grant a perpetual, royalty-free license to use submitted content for any purpose, including training AI models.","training AI models","Official Terms of Service",6}
```
Fields: `"full passage","phrase to highlight","attribution",duration[,Left|,Right]`

**Quote** — something a *person* said.
```
{Quote:"We believe transparency is at the core of everything we do.","Sarah Mitchell","VP of Communications, MegaCorp",5}
```
Fields: `"quote","person name","role/title",duration[,Left|,Right]` (note the comma inside `"VP of Communications, MegaCorp"` is fine — it's inside quotes)

**A portrait — optional `,Photo=image_name` 📁.** Adds a round photo of the speaker beside the quote. The name is an image **filename** (no extension) from the same folders as `{Image:}` — normally `CEO/`; use one from `MEDIA_LIBRARY.md`. It goes right after the duration or `Start`, **before** any `,Left`/`,Right`. A name that doesn't resolve shows the quote without a portrait (and a warning). Only use it when the photo really is the person quoted.
```
{Quote:"I was unfaithful to my wife.","Jensen Huang","Nvidia CEO, email to staff, Nov. 8",Start,Photo=jensen-huang,Right}
```
**Typed on when Mugs is off.** In the wide layout (§4 *"Mugs off stage"*) a Quote's words **type on** instead of appearing whole; the name and role are there from the first frame. A held quote spreads its words between `Start` and just before its `{Quote:End}` (never slower than 12 or faster than 30 characters a second), so hold it over the line that reads it out. A timed one types at speaking pace. **Give a typed quote a beat after the line that reads it** — put its `{Quote:End}` a sentence later (or `{Position:Peek…}` a reaction over it): the last words arrive just before the End, so a quote closed on its own last word is complete for only a moment. (The main menu's **Type quotes on** switch turns this off.)

**Stat** — a big number with a label and context, plus an **optional win/loss arrow** next to the number.
```
{Stat:"2.3 billion","Monthly Active Users","as of Q2 2025",5}
{Stat:"+40%","Revenue Growth","vs the same quarter last year",5,Win}
{Stat:"$13B","OpenAI 2024 Losses","a widening deficit",5,Loss,Right}
```
Fields: `"value","label","context",duration[,Win|,Loss|,NoArrow][,Left|,Right]`

**Choosing the arrow — optional `,Win` / `,Loss` / `,NoArrow` (right after the duration).** The arrow is **only ever what you write** — it is never guessed from the card's text, so a `-`, `+`, `↑` or `↓` inside a field changes nothing.
- `,Win` — a big **green arrow pointing up**; the number and context line turn green. Use it when the stat is good news *for the story's subject* (growth, a record, a gain).
- `,Loss` — a big **red arrow pointing down**; the number and context line turn red. Use it for a drop, a loss, a decline.
- `,NoArrow` — no arrow. **This is also what you get when you write no keyword at all**, so it's only there for when you want to be explicit.
- **Leave the arrow off for a neutral number** — a count, a date, a size, a share (`"8","Airlines Asked"`, `"0.3%","Users Who Read Full ToS"`). An arrow claims a direction; don't add one unless the stat actually went up or down.
- The keyword sits **right after the duration (or `Start`)**; if the card also takes a side, the side stays **last** (before an optional `,Cut`): `{Stat:"…","…","…",5,Loss,Right}`, `{Stat:"…","…","…",Start,Win}`. Opening tag only — never on `{Stat:End}`. **Stat only** — writing `,Win`/`,Loss` on any other card makes that card silently not appear.

**Logo** 🎬 — a single company logo. `name` must be a **company name configured in the Unity `ContentCardAssets` asset** (case-insensitive), *not* a filename — see *"Media & asset cards"*. Use a name from `MEDIA_LIBRARY.md`. No commas.
```
{Logo:Google,4}
{Logo:Brave,4,Right}
```

**B‑roll card** 🎬 — a background video clip resolved by **description**, matched against the Unity `ContentCardAssets` asset (case-insensitive), *not* the `BRoll/` disk folder. Use a description from `MEDIA_LIBRARY.md`. No commas in the description. (For a clip **file** from the `BRoll/` folder, use `{Video:...}` instead.)
```
{BRoll:server room,4}
{BRoll:trading floor,4,Left}
```

**Compare** ✅ — two numbers as proportional bars, for scale ("about four times the Bybit hack"). Two rows, A above B: each a label over a bar with its value at the bar's end; the source sits underneath. **A is the story's subject** (drawn in the accent colour), B is the reference (neutral). The bars are honest: linear from zero, the larger value fills the track, the smaller is drawn at its true ratio.
```
{Compare:"$6B+","Binance, 2026","$1.5B","Bybit, 2025","FBI; TRM Labs",5}
{Compare:"$6B+","Binance, 2026","$1.5B","Bybit, 2025","FBI; TRM Labs",Start,Right}
```
Fields: `"value A","label A","value B","label B","source",duration|Start[,Left|,Right]` — exactly **5** quoted fields.
- **Both values must be the same kind of number** so they can share one scale: both money in the same currency (`$6B+` / `$1.5B`), both percentages (`95%` / `40%`), both multiples (`4x` / `1x`), or both plain numbers. A value may carry a currency sign (`$ € £ ¥`), thousands commas (`€360,000` — fine, it's inside quotes), a magnitude `K`/`M`/`B`/`T`, and a trailing `+`.
- If a value isn't a number, or the two kinds differ (`$6B` vs `40%`, `50°C`), the card still shows — but **without bars**: both values big, side by side, with a small "vs" between them (and a warning in the log). Write comparable values when you want the bars.
- Every word shown is one of the five fields, exactly as written.

**Facts** ✅ — a **fact sheet**: one thing's few facts on one card — a product's price, date and maker; a company's three numbers. A title over **two to five rows**, each a quiet label on the left and its value, strong, on the right; the source underneath. Use it where you would otherwise fire three `Stat` cards in a row, or say a sentence of numbers nobody can hold on to.
```
{Facts:"Apple One","Price=$21.95 a month;After=the free trial;Renews=until you cancel","apple.com",6}
{Facts:"Apple One","Price=$21.95 a month;Renews=until you cancel","apple.com",Start,Right}
{Facts:End}
```
Fields: `"title","Label=Value;Label=Value;…","source",duration|Start[,Left|,Right]` — exactly **3** quoted fields.
- **The rows field** is written like a `Graph`'s data: rows joined with `;`, each `Label=Value`, split at its **first** `=`. A label is any text without `=` or `;`; a value is any text without `;`. Unlike a Graph's, a value is **never read as a number** — it is shown exactly as you wrote it (`$21.95 a month`, `until you cancel`, `March 2026`), and nothing counts up.
- **Two to five rows.** A sixth row and everything after it are dropped (a warning in the log). One row still shows, but a `Stat` says one fact better (a warning). A piece that isn't `Label=Value` is left out (a warning); a tag with no row at all is skipped.
- **Keep rows short: a label of one or two words, a value of up to four.** The type is set by the number of rows — two rows are large, five are small — and every value on the card has one size. A label and its value share a line; when one pair is too long, all the card's values come down (as far as the five-row size), then that value wraps to two lines, then the type shrinks. Past that the log warns and you should shorten the row.
- All the rows are there when the card lands — no stagger.
- It is a **side card** by every rule of this group: opposite Mugs (`,Left` / `,Right`), suppressed at `Center`, wide and centred while he is off or peeking, held with `Start` … `{Facts:End}`, `,Cut` as its last word.
- **Which card?** One number → `Stat`. Two numbers on one scale → `Compare`. A ranking, a trend or a share → `Graph`. Several *different* facts about one thing → `Facts`.
- Every word shown is one of the three fields, exactly as written.

**Document** ✅ — a filing, complaint, alert or report quoted **on paper**, so it doesn't look like a person's quote. Same first three fields as `Excerpt`, so you can switch between them: a passage, the phrase to highlight (it gets a yellow marker sweep), and the source (shown in the paper's header strip).
```
{Document:"The attacker still holds about USD 2.4 billion in assets beyond issuer reach.","beyond issuer reach","TRM Labs",5,Report}
{Document:"Plaintiffs allege the company sold user data without consent.","sold user data","Class-action complaint",Start,Allegation,Right}
```
Fields: `"passage","phrase to highlight","source",duration|Start[,Allegation|,Filing|,Ruling|,Report][,Left|,Right]`
- The phrase must appear in the passage **exactly** (same rule as `Excerpt`) — otherwise the card shows without a highlight.
- **The stamp — optional keyword, right after the duration (or `Start`).** It slams a rubber stamp onto the paper; the words are fixed by the keyword, never free text:

  | Keyword | Stamp |
  |---|---|
  | `Allegation` | **ALLEGATION** / *NOT PROVEN IN COURT*, red |
  | `Filing` | **COURT FILING**, blue |
  | `Ruling` | **RULING**, green |
  | `Report` | **REPORT**, grey |

  No keyword → no stamp. **Use `Allegation` for anything a lawsuit, complaint or regulator claims that hasn't been decided** — it puts "not proven in court" on screen for you. `Ruling` only for an actual court decision.
- If the card also takes a side, the side stays **last** (before an optional `,Cut`): `…,Start,Allegation,Right` — never `…,Right,Allegation`.

**Mark** ✅ — `{Mark:"phrase"}` moves the highlighter on. While a `Document`, `Excerpt` or `Clipping` is up, each `{Mark:…}` sweeps the marker across **another phrase of its text**, on the word where the tag sits; the earlier highlight fades to a pale tint and stays. Put it mid-sentence, right before the words that read the phrase out.
```
{Excerpt:"Apps that attempt to trick users into purchasing a subscription under false pretenses will be removed.","trick users into purchasing a subscription","App Store Review Guidelines 3.1.2(a)",Start}
[matter-of-fact, level and even] It's in the App Store guidelines.
Apps that attempt to trick users into purchasing a subscription {Mark:"under false pretenses"}under false pretenses get removed.
{Excerpt:End}
```
Fields: `"phrase"` — exactly **1** quoted field, no duration, no End tag.
- The phrase must appear in the card's passage (or the top clipping's headline) **exactly**, and must not be the phrase the card already highlights.
- **Up to 3 marks per card.** A 4th, a repeated phrase, a phrase that isn't there, or a `{Mark:…}` with no Document/Excerpt/Clipping open is ignored with a warning — nothing else changes.
- A Document's stamp moves out of the way of a marked phrase.
- **Let the card settle first.** A mark written in the card's first second waits for the card's own highlight to be drawn, so it lands a beat late — put it on a later line than the card.

**Mark on a real screenshot** ✅ 📁 — the same tag, a second target. With **no** `Document`, `Excerpt` or `Clipping` open, and a picture that has the frame — a full-frame `{Image:}` (Mugs off or peeking) or a `{BigImage:}` — `{Mark:"phrase"}` highlights that sentence **on the picture itself**, on the word where the tag sits. The viewer looks at the exact line of the real page instead of a retyped card.
```
{Position:Off}
{Image:article_macrumors_crackgate,Start}
[matter-of-fact, level and even] MacRumors had it first.
And {Mark:"Almost all of the display faults"}almost every fault sits right along the hinge.
{Image:End}
```
- **Only a picture that came with a marks file can be marked.** The engine never looks for text in a picture. A capture that can be marked has a small file beside it, `<name>.marks.json`, that lists its sentences and where their lines are. Mark only a picture whose marks file you were given, with a phrase taken from that file.
- **The phrase** is compared with the file's sentences without case, with runs of spaces as one and curly quotes as straight ones. The **first sentence that contains it** is marked — the whole sentence, every line it runs over, not just the phrase's words. Write enough of it to be unmistakable.
- **Up to 5 marks per picture.** Each new one fades the one before to a pale tint, which stays. A phrase that isn't in the file, a 6th mark, a repeat, or a picture with no marks file is ignored with a warning — nothing else changes.
- **A scrolling page goes to the mark.** An `article_…` capture, a tall X post or a `,Scroll` page that has marks written for it does **not** scroll from its top to its bottom on its own: it rests on its top, then travels to each mark in the order written — bringing its lines to about 40 % of the way down the frame, 0.3 s before the mark's word — and rests after the last one. **Write the marks top to bottom, and give the page time:** it never moves faster than 130 px a second, so a mark 500 px down the page needs about five seconds between the picture's tag and the mark. Written sooner, the highlight waits until its lines are in view (never off screen), and the log says by how much.
- **Light page or dark, the engine reads it from the picture:** a filled highlighter band on a light page; where the page is dark under the sentence (a dark-mode capture, a white headline on a coloured bar) a faint band with a line under each line of text.
- **Not in the side slot.** On a small side `{Image:}` (Mugs at `Left`/`Right`) the text is too small to read: the mark is ignored with a warning. Use `{Position:Off}` — or a `{BigImage:}`, which is large enough.
- **A `{BigImage:}` without `,Scroll` is cropped from its centre** — a sentence the crop cuts off is marked only as far as it shows (with a warning). Mark a tall page on a `{BigImage:name,12,Scroll}` or on a full-frame `{Image:}`.
- **Keep him off the line.** A peek and a corner bust sit in a lower corner in front of the picture, and `{Position:…,Over}` puts him in front of its middle: don't mark a sentence he is standing on.
- On a picture written `,Cut` (and in the Hand-drawn style) a mark is whole on its frame, and the page goes to it in page-down jumps.

**Timeline** ✅ — dated events that appear **as they're spoken**, one node per tag, stacked vertically (a line down the left of the card, each node a dot with its date and event). It works line-by-line like `{BigText:LINE}` … `{BigText:End}`: **no duration** — each tag adds one node at its spot in the narration, and **`{Timeline:End}`** closes the card.
```
{Position:Left}
{Timeline:"Mar. 3","Privacy policy quietly updated",Right}
Three weeks later, somebody actually read it.
{Timeline:"Mar. 24","A user spots the AI clause"}
And nine days after that...
{Timeline:"Apr. 2","The company apologizes"}
...came the apology.
{Timeline:End}
```
Fields: `"date","event"[,Left|,Right]` — exactly **2** quoted fields, no duration.
- **The first `{Timeline:…}` opens the card**; a `,Left`/`,Right` on it chooses the side. A side on any **later** node is ignored (with a warning).
- **Up to 5 nodes.** A 6th is ignored (with a warning). Keep each event short — it gets up to two lines.
- **Always close it with `{Timeline:End}`.** Like a held side card it is cleared early by a `{Transition:…}`, by moving to `Center`, or by an extreme close-up — after that, any further nodes are ignored and its `{Timeline:End}` is a harmless no-op.
- Like every side card it needs the presenter at `Left` or `Right` (rule 8).

**Timeline, full screen — `,Wide`.** Write `Wide` where the first node's side would go and the timeline becomes a **full-screen** card: one line across the frame, the nodes evenly spaced along it in script order, labels alternating above and below. It shows at any position and with Mugs off.
```
{Position:Off}
{Timeline:"Oct. 25","Rossmann's first video",Wide}
October twenty-fifth. Rossmann posts his first video.
{Timeline:"Early Nov.","Apple removes the target"}
Early November. Apple removes the target for its staff.
{Timeline:"Nov. 8","MacRumors confirms both"}
November eighth. {Timeline:Span,"Two weeks"}MacRumors confirms both.
{Timeline:End}
```
- **Up to 6 nodes** (the side timeline stays at 5); a 7th is ignored with a warning. `,Wide` on a later node is ignored with a warning.
- **Dated or numbered.** The first field is shown as written and never interpreted. One or two characters (`"1"`, `"2"`, `"3"`) are drawn as a **numeral inside the dot**, with the event standing alone — a "how it was done" list. Anything longer is the date label over the event.
- **`{Timeline:Span,"text"}`** (optional, once, before the End, wide only) draws a bracket under the line from the first node to the last with your text in a pill — the point of the sequence ("Two weeks"). Exactly one quoted field. In a side timeline, or given twice, it is ignored with a warning.
- The spacing is **not** computed from the dates and no other dates are drawn — say what the gap is, or put it in the Span.
- **Send Mugs off for it** (`{Position:Off}` above the first node). It is drawn over a dimmed scene, so with him on screen the labels of the nodes on his side sit on top of him and are hard to read.
- Cleared like `Versus`: by a `{Transition:…}` or an extreme close-up. Always close it with `{Timeline:End}`.
- Without `,Wide`, a timeline opened while Mugs is off is the usual vertical card, centred and wide.

**Map** ✅ — a region map with the countries you list lit up one after another, plus your caption and source underneath. For "at least eight more countries" — a list nobody can hold in their head.
```
{Map:"Europe","BE+LU+SE+IE+NL+EE+FI+PT","At least 8 more countries","AFP, Nov. 2",5}
{Map:"Asia","JP+KR+SG","Rolled out in three markets","Company announcement",Start,Right}
```
Fields: `"region","countries","caption","source",duration|Start[,Left|,Right]` — exactly **4** quoted fields.
- `region` is **one of exactly**: `World`, `Europe`, `NorthAmerica`, `SouthAmerica`, `Africa`, `MiddleEast`, `Asia`, `Oceania` (spelled and capitalized like that, no spaces).
- `countries` are **ISO 3166-1 two-letter codes** (`US`, `GB`, `DE`, `BE`, `LU` …) joined with `+` — not names. An unknown code, or one outside the region's view, is skipped (with a warning) — never guessed. Tiny countries (Luxembourg, Estonia…) still show, as a lit dot.
- **No country names are drawn on the map** — only your caption and source. If the names matter, say them, or put them in the caption.

### Feature cards (fullscreen, in front of the character)

**On a cut — `,Cut` (last word).** Every card here can be written with it — `{BigText:THE BUTTON,Cut}`, `{Versus:"…","…","…","…",5,Cut}`, `{Graph:"…","…","…",6,Bars,Cut}`, `{BigMedia:Google,Cut}` opening a logo run — and is then whole on its word, dim and all, and gone on the frame it ends. See *"Cut a card or picture in and out"* above.

**BigMedia** 🎬 — 1 to 4 logos/images shown large and centered. Each `name` resolves through the Unity `ContentCardAssets` asset (then `Resources/Media/`) — same source as `{Logo:}`, *not* the disk image folders — so use configured logo names from `MEDIA_LIBRARY.md`. Join multiple with `+` (≤4). A name that doesn't resolve is shown as plain text (its own letters), not an image.
```
{BigMedia:Google,4}
{BigMedia:Google+Brave+X,4}
```

**Logos one by one — `{BigMedia:name}` … `{BigMedia:End}` (no durations).** Like line-by-line `BigText`: each duration-less `{BigMedia:name}` lands **one logo** on its word, popping into a grid that re-centres as it grows — one row up to four, two rows from the fifth, **eight at most** (a 9th is ignored with a warning). **`{BigMedia:End}` closes the grid** and is mandatory.
```
{BigMedia:Google}Google did it. {BigMedia:Brave}Brave did it. {BigMedia:X}So did X.
{BigMedia:Strike,Brave}Brave has since backed out.
{BigMedia:End}
```
- **Names.** A run's logos resolve like the timed form's, and then also from the disk `Logos/` folder by **filename** (case doesn't matter) — so the logo files listed in `MEDIA_LIBRARY.md` work here. The timed `{BigMedia:a+b,4}` does **not** look in `Logos/`.
- **`{BigMedia:Strike,name}`** draws a red cross over that logo and dims it — "this one is out". The name must be a logo already in the grid (case doesn't matter). A strike with no run open, on a name that isn't there, or on a logo already struck is ignored with a warning. It only works inside a run, not on the timed `{BigMedia:a+b,4}`.
- Don't mix the forms in one beat: a duration-less logo that lands while a timed BigMedia is up joins it and keeps the timed lifetime.
- **Send Mugs off first.** The grid is drawn across the whole frame, in front of him — from four logos on it reaches the edges, and a logo lands on top of a presenter standing at `Left` or `Right`. Write `{Position:Off}` above the run.

**BigText** — 1 to 4 big centered text lines. No commas in the text (use `+`; each `+` starts a new stacked line). It has **two modes**:

**Line-by-line (preferred for multi-line)** — `{BigText:LINE}` … `{BigText:End}`, **no duration numbers**. Each duration-less tag lands ONE line at its exact spot in the narration: the first opens the stack, each following tag slides its line in beneath the ones on screen (the stack re-centers), and **`{BigText:End}` closes the whole stack** — the same in-tag/out-tag principle as `{Zoom:ExtremeIn}`…`{Zoom:ExtremeOut}` and `{Video:}`…`{Video:End}`. This is how you sync each line to the words being spoken. These tags may sit **mid-sentence, right on the word they belong to** (an exception to the own-line rule, like emotion tags). Up to 4 lines; `End` is a **reserved word** (never a displayable line). Always close the stack — an unclosed one is force-closed when the narration ends, with a warning.
```
Your data {BigText:YOUR DATA} goes straight into {BigText:→} their model. {BigText:THEIR MODEL}
And that should worry you. {BigText:End}
```

**Timed (one tag, fixed lifetime)** — text plus a duration; `+`-joined lines appear together on a quick internal stagger and the card hides itself after the number:
```
{BigText:ANOTHER ONE,3}
{BigText:YOUR DATA+→+THEIR MODEL,6}
```
Don't mix the modes in one beat — a duration-less line landing while a timed BigText is up joins it but keeps the timed lifetime.

**BigImage** 📁 — (*with Mugs off it takes the full width, and `,Scroll` after the duration pans a tall page top to bottom — see **Image**.*) a large website-article or headline **screenshot** that covers the **left 3/4** of the screen, leaving the right quarter open for the presenter. It fills that area edge-to-edge (cropped to fit, no distortion) and drops in from the top. `name` is an image **filename (no extension)** in the same disk image folders `{Image:}` uses — use a real one from `MEDIA_LIBRARY.md` (drop your screenshot there first). It's a feature card (not suppressed at `Center`), but it's designed to **share** the screen: put the presenter on the **right** so they stand in the open quarter beside the article, not behind it.
```
{Position:Right}
{BigImage:tesla_q3_article,6}
```

**Versus** ✅ — **two things side by side**, full screen: two panels, a large sign stamped between them. With no keyword the sign is **≠** — *the claim against the evidence*, for the beat where what someone says and what the record shows don't match. One optional last word changes the sign, and with it what the card says about the pair (see the list below).
```
{Versus:"Binance says","No private key leaked","The on-chain record says","Eleven of its own keys signed",Start}
[flat] One of those two sentences is wrong.
{Versus:End}
{Versus:"Old policy","Your data stays yours","New policy","Your data trains their model",5,Arrow}
{Versus:"Rivian R1T","410 miles","Cybertruck","320 miles",5,Greater}
```
Fields: `"left label","left text","right label","right text",duration|Start[,sign]` — exactly **4** quoted fields.
- Each panel shows its **label** small (left in slate, right in the accent colour) above its **text** in big bold type (up to 4 lines) — so keep each text a short claim, not a paragraph.
- **The sign — one optional keyword, last** (only a `,Cut` may follow it). It takes **no** `,Left`/`,Right` (the card is centred), and only one sign per card. Pick the one the sentence under the card actually says:

  | Keyword | Badge | Use it when |
  |---|---|---|
  | *(none)* | **≠** | a claim is contradicted by the record |
  | `,Vs` | **VS** | a match-up of two things |
  | `,Equals` | **=** | the two are the same thing ("new name, same product") |
  | `,Greater` | **>** | the left is more than, or beats, the right |
  | `,Less` | **<** | the left is less than, or loses to, the right |
  | `,Plus` | **+** | the two together (a bundle, a merger) |
  | `,Or` | **OR** | a choice between two |
  | `,Arrow` | **→** | the left becomes, or leads to, the right (before → after, cause → effect) |
  | `,Approx` | **≈** | about the same — the difference isn't worth the price |
  | `,Times` | **×** | a pairing or a collaboration |

  Write the panels in the order the sign reads, left to right: `"Rivian","410 miles","Cybertruck","320 miles",5,Greater` says 410 > 320. A word that isn't in the list makes the whole tag invalid (skipped, with a warning).
- A fullscreen feature card: it shows at **any position, including `Center`**, dims the scene behind it, and is wiped by a `{Transition:…}` or cut by `{Zoom:ExtremeIn}`. Hold it with `Start` … `{Versus:End}` while the narration under it plays, or give it a duration.

**Clipping** ✅ — **several headlines in a row**, as press clippings on paper: "three outlets reported it" in four seconds. Line by line, like `BigText`: each `{Clipping:…}` drops one sheet on its word — on top of the last one, slightly turned, so they read as a pile — and the marker sweeps its phrase. **`{Clipping:End}` lifts the pile away** and is mandatory.
```
{Clipping:"Apple Store Subscription Sign-Up Controversy Exposed","Subscription Sign-Up","MacRumors"}
MacRumors has the story.
{Clipping:"Apple Quietly Drops Store Sign-Up Target","Quietly Drops","9to5Mac"}
So does 9to5Mac.
{Clipping:End}
```
Fields: `"headline","phrase to highlight","source"` — exactly **3** quoted fields, no duration.
- **Only clip real headlines** — the exact published wording, and its real source. It is drawn as a press clipping; an invented one is a fabricated quote.
- The phrase must appear in the headline **exactly**, or the sheet shows without a highlight (and a warning).
- **Up to 5 per run**; a 6th is ignored with a warning. Leave each one about a second — a sheet covered less than 0.8 s after it lands logs a warning.
- It is full screen and **covers the presenter**, at any position — like a `,bigCenter` headline, which stays the device for a single headline held under narration.
- A `{Transition:…}`, a `{Black}` or an extreme close-up clears the pile early; later sheets are then ignored and the End is harmless.
- `{Mark:"…"}` works on the top sheet (see **Mark**).

**Graph** ✅ — a **full-screen chart** for what `Compare` can't hold: a ranking, a trend, a share of a whole.
```
{Graph:"Apple Services revenue","Last quarter=$31.6B;A year earlier=$28.75B","Apple quarterly results",Start,Bars}
{Graph:"Browser share","Chrome=69%;Safari=16%;Brave=1%","StatCounter, Oct. 2026",6,Share}
{Graph:"Monthly sign-ups","Jan=2.1M;Feb=2.4M;Mar=3.9M;Apr=4.0M","Company filing",Start,Line}
{Graph:End}
```
Fields: `"title","label=value;label=value;…","source",duration|Start[,Bars|,Line|,Share][,Cropped]` — exactly **3** quoted fields.
- **The data field** is points joined with `;`, each `label=value`. A label is any text without `=` or `;` (spaces and commas are fine). A value is written as in `Compare` — currency sign, thousands commas, `K/M/B/T`, `%`, `x`, a trailing `+` — and may start with `<`, `>` or `~`. **Every label and value is shown exactly as written. All values must be the same kind.**
- **`Bars`** (the default) — 2 to 6 horizontal bars, linear from zero, growing one after another. **The first point is the story's subject** (accent colour); the rest are neutral.
- **`Line`** — 3 to 12 points in script order, joined by one line that draws left to right. Every label sits under the axis; values are shown on the first and last point only. The axis starts at zero.
- **`Share`** — 2 to 5 parts of a whole, all `%`. A ring fills clockwise from twelve o'clock; whatever is left to 100 % is an unlabelled neutral segment. Parts adding up to more than 100 % are not drawn as a ring.
- **`,Cropped`** (Line only, last — only a `,Cut` may follow it) lets the axis start just under the smallest value — and then the card prints **AXIS DOES NOT START AT ZERO** on screen. Without it the axis is never cropped. On `Bars` or `Share` it is ignored with a warning.
- **If the data can't be charted** — a value that isn't a number, mixed kinds, too few or too many points — there is no chart: the points are listed as large text rows (label left, value right), with a warning. Write chartable data when you want the chart.
- Full screen, at any position; it takes **no** `,Left`/`,Right`. Wiped by a `{Transition:…}`, cut by an extreme close-up. Give a timed one at least 3 s — the bars, line or ring take up to 2 s to draw.

### Overlays — a name label, a centre-screen phrase and a pointer

**On a cut — `,Cut` (last word).** `{Name:"…","…",4,Cut}` is in its corner on its word and gone on the frame it ends; on a Pop run's **first** phrase, `{Pop:"…",Cut}`, the softening and every phrase of the run land on cuts. See *"Cut a card or picture in and out"* above.

**Name** ✅ — **who the picture shows.** A lower-third label over an image or clip: the name large, the role under it.
```
{Position:Off}
{Image:jensen-huang,Start}
{Name:"Jensen Huang","Nvidia CEO",Start}
The same day, Huang emailed his staff.
{Name:End}
{Image:End}
```
Fields: `"name","role",duration|Start` — exactly **2** quoted fields. Closed by `{Name:End}` when held.
- It sits in the lower-left corner — or the lower-right while Mugs stands (or peeks) on the left. It takes no `,Left`/`,Right`.
- Another `{Name:…}` replaces the one on screen. A `{Transition:…}`, a `{Black}` or an extreme close-up removes it.
- **It labels a picture.** Put it on the line right under the `{Image:}`/`{Video:}` it belongs to, and close it before (or with) that picture. A label over the bare background logs a warning.
- Name and role are shown exactly as written — a real person's real role.
- **Not on a `{Transition:…}` line.** A label isn't one of the tags a transition applies under its cover; write it on the line below, with its picture.

**Pop** ✅ — **one phrase at a time, centre screen.** The scene dims and the phrase lands on a bar in the middle of the frame, on its word; the next `{Pop:…}` replaces it; `{Pop:End}` clears it. For the two or three words a line turns on.
```
[flat] {Pop:"On their device."}On their device. {Pop:"Not yours."}Not yours.
[matter-of-fact, level and even] {Pop:End}To be fair, other staff say they do it by the book.
```
Fields: `"phrase"` — exactly **1** quoted field, no duration. **Always close the run with `{Pop:End}`** (an open run is closed when the narration ends, with a warning).
- Put each tag **mid-sentence, directly before the words it shows** — and `{Pop:End}` directly before the first word that should be said over the clean frame again.
- **At most six words**, shown exactly as written (it is not upper-cased for you). A longer phrase still shows, shrunk onto one line, with a warning.
- **Only words the narration says on that line**, or that are already on a card in the script — a Pop is emphasis, not a new fact.
- **Not on a `{Transition:…}` line** — a Pop isn't applied under the cover; start it on a spoken line.
- It works at any position and over an open card (the card stays, dimmed). A card that comes due during a Pop run waits and lands after `{Pop:End}` — and so does anything written after that card, so don't open cards inside a Pop run. A `{Transition:…}`, a `{Black}` or an extreme close-up ends the run; it also releases a `{Zoom:In}` run.

**Point** ✅ — **an arrow, or a ring, at the one spot of a picture that matters.** A highlight needs words to mark; a photo, a chart or a screenshot of an interface has a spot and no sentence. `{Point:…}` puts an arrow at it, on the word where the tag sits; `{Point:End}` takes it away.
```
{Position:Off}
{Image:store_receipt,Start}
[matter-of-fact, level and even] Look at the {Point:62,40}line under the total. {Point:End}It was added at the till.
{Image:End}
```
```
{Point:"phrase"}        an arrow at that sentence of the picture's marks file
{Point:62,40}           an arrow at 62 % across, 40 % down the picture
{Point:62,40,Circle}    a ring there instead of an arrow
{Point:"phrase",Circle} a ring round that sentence's lines
{Point:End}             takes it away
```
- **It acts on the picture or clip that is up** — a full-frame or side-slot `{Image:}` / `{Video:}`, or a `{BigImage:}`. With nothing up it is ignored with a warning. Write it after its picture's tag, inside the sentence, right before the word it should land on.
- **One at a time.** A new `{Point:…}` replaces the one that is up. It goes with its picture — when the picture ends or another takes the frame — so `{Point:End}` is only needed to take it away sooner.
- **The place is in percent of the WHOLE picture**, not of the part in view: `0,0` is the picture's top-left corner, `100,100` its bottom-right. A photo that fills the frame is cropped a little at its sides or its top and bottom, so a place within a few percent of an edge may be outside the frame (it is then not drawn, with a warning). No spaces: `{Point:62,40}`.
- **A phrase needs the picture's marks file** (see **Mark on a real screenshot**): the arrow goes to the end of that sentence's first line, from the upper right. On a picture without a marks file — and on every clip — give the place in percent.
- **The arrow comes from the side with more room** and stops just short of the spot, so it never covers it. A ring at a place is one size (200 px across at full frame): it marks a spot, it does not wrap a large object. A ring with a phrase goes round the phrase's lines.
- **It stays on its spot** while the picture pushes in or the page scrolls — and **a scrolling page goes to it**, as it goes to a mark: give the page the same time to get there.
- **On a clip it marks a place on the frame, not a thing.** A clip whose picture moves carries its subject away from under the arrow: point for a second or so, at the place the subject is on that word, and take it away with `{Point:End}`.
- It is drawn on in a quarter of a second; on a picture written `,Cut` (and in the Hand-drawn style) it is there on its frame. It takes no `,Cut` of its own and has no sound.
- **Not on a `{Transition:…}` line**, and don't let him cover it: a peek and a corner bust sit in front of the picture's lower corners.

---

## 5. Placement & timing

- **The end screen goes last.** `{EndScreen:N}` is the final line of the script, after the sign-off. It starts when the last word has ended — not on a word — and holds for N seconds; whatever is up then is cut away. Nothing may follow it.
- A tag fires at the moment the narration reaches **the next spoken word after the tag**. So place a tag on its own line *immediately before* the sentence (or right after the sentence whose end you're reacting to).
- **Tags with no spoken word between them are one beat and fire on the same frame**, whether they share a line or sit on adjacent lines (`[stage directions]` don't count as spoken words). `{Shrug,Cut}` on one line and `{Zoom:ExtremeOut}` on the next land together on the next word's onset. The voice's timing data spreads stacked tags across the silence before that word, so the engine lines them back up on the measured onset; it only ever pulls a tag earlier, by at most 0.9 s. A tag that should fire *later* than its neighbours needs a spoken word between them, e.g. inline in the next line (`So if buyers {Shrug}stopped…`).
- **The one exception is a `{Pause}`.** Tags written above a `{Pause}` fire as its silence begins — right after the previous word — and the tags below it fire on the next word, after the silence (§4 *"Pause"*). That split wins over the same-beat rule above.
- Typical pattern: the spoken line, then the visual that should accompany the *next* line:
```
[deadpan] A company did a thing. It was bad. Let's talk about it.
{Zoom:In}
[genuine disbelief] No — actually bad.
```
- **Side cards need a side position.** Set `{Position:Left,...}` or `{Position:Right,...}` (a close stance, `CloseLeft` / `CloseRight`, is the same side) *before* a `Headline`/`Excerpt`/`Quote`/`Stat`/`Compare`/`Facts`/`Document`/`Timeline`/`Map`/`Logo`/`BRoll` tag. While the character is `Center`, side cards are suppressed (they'd overlap the centered character).
- **Pick the side (optional).** A side card sits on the **left** of the screen by default. Append `,Left` or `,Right` as the card's **last** value (only a `,Cut` may follow it) to choose which side it rests on and slides in from (e.g. `{Quote:"…","…","…",5,Right}`, `{Logo:Brave,4,Right}`) — `,Right` mirrors it to the right side. It's independent of where the character stands, so with the presenter on the `Left` you can drop a card on the `Right`. For `Headline`, it's an alternative to `,bigCenter`. **The `{Image:}` and `{Video:}` media tags take the same modifier** (e.g. `{Image:privacy_headline,4,Right}`, `{Video:hardDriveSpinning,Right}` — on `{Video:}` it goes on the *opening* tag, never on `{Video:End}`) and enter with the same eased slide.
- **Cut closer for his line about a card.** With a side card, image or clip up and Mugs beside it, `{Position:CloseLeft}` / `{Position:CloseRight}` (his own side) above one of his lines cuts to the closer shot and leaves the card where it is; the plain `{Position:Left}` / `{Position:Right}` on the line after the card's End cuts back. It lands on the next word like any tag — below a `{Pause}`, it lands as the silence ends, on the word (§4 *"The close stance"*).
- **Cut closer for a line that is his alone.** `{Position:CloseCenter}` above an opinion or the question that ends a section gives it the solo close-up; the next `{Position:…}` (or the next section's `{Transition:…}` line with its position) ends it. Don't hold a whole section there, and don't zoom there.
- **Fullscreen feature cards work anywhere.** `BigText`/`BigMedia`/`Versus` (and a `Headline` with `,bigCenter`) render in front of everything, so they appear in any position — including `Center`. Use them for the "front and center" moments.
- **`BigImage` is the feature card that wants a side.** It isn't suppressed at `Center`, but it covers only the left 3/4 — set `{Position:Right}` so the presenter stands in the open right quarter beside the article instead of hidden behind it.
- **Evidence first: give the frame to the evidence.** On a line that reports a fact and has a card, clip, image or graph to show, write `{Position:Off}` directly above that tag — it fills the frame while Mugs narrates. Bring him back (`{Position:Center}` or a side) for the lines that are *his*: the dry, deadpan, wry asides and the questions. For **one short line of his over a card that should stay up**, use `{Position:PeekLeft}`/`{Position:PeekRight}` instead and `{Position:Off}` after it. **If a line has nothing to show, he stays on** — an empty stage is worse than Mugs. Aim for him on screen for about 40 % of a video or less. *(MugsTech's writer prompt is stricter than the engine here: while he is off, peeking or leaning it writes only full-screen cards and full-frame `{Image:}`/`{Video:}` — a side card always has him at `Left` or `Right`. The wide side-card layout described in §4 stays available in the engine.)*
- **The tags that land on a word go inside the sentence**, right before that word: `{Pop:"…"}`, `{Mark:"…"}`, `{Point:…}`, a duration-less `{BigMedia:name}` and `{BigMedia:Strike,name}`, and several images, timeline nodes or clippings that fall within one spoken line. Their End tags go right before the first word that should play over the cleared frame.
- **Transitions open a new section.** Put `{Transition:…}` on the **first line of a section** and group that section's whole scene change onto the same line (position, emotion, mood, a card, an image, a zoom). They're applied under cover — see §4. This is the one place you deliberately stack several tags on a single line. A side card grouped on a transition line still needs a `Left`/`Right` position on that same line (rule 8). Placing it there is also what earns the transition its silent gap: "first line" means **nothing spoken before it** — other tags (`{Timestamp:"…"}`, and the ones on its own line) are fine, a narration line above it is not.
- **A `{Video:}` has no duration — you end it with `{Video:End}`.** Put `{Video:name}` before the lines the b-roll should cover and `{Video:End}` after the last one; the clip loops under everything in between and cuts exactly there. The end tag is optional: an unclosed clip still ends at the next beat (a `{Position:...}` change, a content card, another `{Image:}`/`{Video:}`, or the end of the narration) — but `{Video:End}` is the only way to stop b-roll mid-read without spending one of those beats (§4).
- **`{Zoom:ExtremeIn}` has no duration either — you end it with `{Zoom:ExtremeOut}`.** Same in-tag/out-tag principle as `{Video:}`: put the in tag before the line you want in close-up and the out tag after the last line it covers. It works from any position (`Left`/`Right`/`Center`), needs no `{Zoom:Reset}` afterwards, and **must always be closed** — an unpaired `ExtremeIn` holds the close-up for the rest of the video (§4).
- **A held black works the same way.** `{Black:Start}` before the first line the black should cover, `{Black:End}` after the last one — the cut back out lands exactly on that word. **Always close it** — nothing else ends a held black; an unclosed one stays black until the narration ends (§4). For a black with no narration under it, the timed `{Black:2}` is simpler.
- **A held side card, big headline, Versus or image works the same way too.** Swap the duration for `Start` (`{Stat:"…","…","…",Start}`, `{Logo:Brave,Start,Right}`, `{Headline:"…","…",Start,bigCenter}`, `{Versus:"…","…","…","…",Start}`, `{Image:stock_chart,Start}`) and close with the matching `{Stat:End}` / `{Logo:End}` / `{Headline:End}` / `{Versus:End}` / `{Image:End}` after the last line it should cover (§4 *"Holding a card"* / *"Holding an image"*). Reach for it whenever a card should track a stretch of narration instead of guessing seconds — the entry and exit then land exactly on your words, like every other held pair.
- **`{Echo}` is the one tag that ignores the next word.** It always opens on the video's first frame, as long as it sits at the top of the cold open (above the first spoken line). Placed anywhere else it fires like any other tag — and the log warns that it belongs at the top.
- **Don't place a tag on the script's very last word and expect it to fire late** — it's fine, the recording now holds until trailing tags (e.g. an end-card `{Logo:...,8}` or final `{Black:2}`) finish their full duration.
- **A `Timeline` builds as you speak.** Put each `{Timeline:"date","event"}` on its own line right before the sentence that mentions that date, and `{Timeline:End}` after the last line the timeline should stay up for — like a line-by-line `BigText`.
- Reasonable default durations: cards 5s, excerpts and documents 6s, compare and map 5–6s, versus 5s (or held), graph 5–6s (or held), name label 3–4s (or held), big text 3–4s, logos 3–4s, black cuts 2–3s.

### Captions in the gaps (automatic, no tag)
With the main menu's **Captions in gaps** on (the default), the script's own spoken words appear in a band along the bottom whenever nothing else is on screen. There is no tag. Captions follow from where you leave the frame bare, so this is what decides when they show:
- **A caption is a phrase of 3–7 words, shown whole or not at all.** It appears on its first word and stays until just after its last (bridged to the next phrase when that follows within 0.6 s). It never pops in halfway through a line.
- **It only starts if nothing is due before its last word**: a card or its End, an `{Image:}`/`{Video:}`, a zoom, `{Black}`, a transition, a chapter title, the `{Echo}`, a `{Pop}`, a `{Name}` label, a cut to a close stance, or Mugs gliding to a new `{Position}`. (No caption either while he is leaving, popping up or peeking, while he stands at a close stance — `CloseLeft` / `CloseRight` / `CloseCenter`: the band would lie across him — or while a Pop or a name label is up.) A phrase that would be cut off is skipped, and the next one gets its turn.
- **The frame must have been bare for 0.4 s first**, so a caption never arrives in the same breath as a card leaving. A line that starts on the same word a card ends gets no caption; the next phrase does.
- **Never over a zoom.** No caption during a `{Zoom:In}` run, the glide home or an extreme close-up, and the cold open's first line never gets one.
- The upshot: a stretch with no visual for a sentence or two shows captions; a section packed with cards shows almost none. To keep a passage text-free, put a visual on it; to give it captions, leave it bare.

### Video style — Classic or Hand-drawn (a main-menu choice, no tag)
The whole video is made in one **Video style**, chosen in the app's main menu (*Video style*) or for one automated run with `--style classic|handdrawn`. **There is no tag and no keyword for it — write the script exactly the same way for both.** Everything else in this guide describes *Classic*. In *Hand-drawn* the same tags fire on the same words, but nothing moves: everything appears, changes place and leaves on a **cut**.

**Hand-drawn is what a whole video of `,Cut` looks like — in the paint look.** The cut is also yours to write **tag by tag in Classic**: `,Cut` as the last word of one card, picture or overlay (§4 *"Cut a card or picture in and out"*), next to `{Position:…,Cut}`, `{Zoom:…,Cut}` and `{Emotion,Cut}`. In a Hand-drawn video the keyword is accepted and changes nothing.

| You write | Classic | Hand-drawn |
|---|---|---|
| `{Position:…}` — with `,Smooth`, or no 2nd word | he moves there (Glide or Dash between sides; pop-up, slide-out, peek, lean) | he is simply there on the tag's frame. **`,Smooth` is read as `,Cut`.** He never starts early, and nothing waits for him to land |
| `{Position:…,Cut}` | a cut | a cut (the same) |
| `{Position:…,Over}` | he pops up in front of what has the frame | he is in front of it on the tag's frame |
| `{Zoom:In}`, `{Zoom:Out}`, a run's `,D=` release | a slow glide (~0.7 s) | a cut to that framing. A run still stacks its three steps |
| `{Zoom:Pullback}` | snaps wide, drifts wider, snaps back | snaps wide, holds still, snaps back |
| `{Zoom:Reset}`, `{Zoom:ExtremeIn}` / `ExtremeOut`, `{Black}` | cuts | cuts (the same) |
| `{Transition:…}` | covers, changes the scene, reveals | **the same as Classic — transitions are not restyled.** Leave them out of a Hand-drawn script |
| an emotion, `{Emotion,Style}` | the menu's transition, or the tag's | always a cut, whatever the tag says |
| a card | slides and fades in, plays its entrance, fades out | **one tag, one frame**: everything the tag shows is there at once — the number counted, the bars full, the line drawn, the highlight on, the stamp down — and gone on the frame it ends |
| a run (BigText line by line, logos one by one, Timeline nodes, Clipping sheets, `{Mark}`, `{BigMedia:Strike}`) | each item animates in on its word | each item is simply there on its word |
| a wide `Quote` typing on | types as it is spoken (main menu ▸ *Type quotes on*) | the same — it follows that switch |
| `{Image:}` / `{Video:}` | slides and fades in; a still pushes in slowly | on the tag's frame; no push-in |
| a page that scrolls (an `article_…` capture, a tall `x_post_…`, `,Scroll`) | glides down | goes down in **page-down cuts** — a jump of at most 0.8 of the frame's height, at the moments the glide would be that far |
| idle sway, idle camera drift | on (their switches) | off |

What Hand-drawn looks like, for the same tags:

- **The page.** One flat off-white page instead of the animated backdrop. `{Mood:…}` changes nothing (it is harmless to leave in).
- **Cards** are drawn like Paint's shape tools: a white box with a solid black outline, square corners, no shadow. One accent — red — and everything else in black: the second bar of a `Compare`, the other series of a `Graph`, older `Timeline` nodes, an up arrow on a `Stat` (a down arrow is red). A highlighter is the red, see-through.
- **Full-screen cards sit on the page**, not over a dimmed scene: `BigText`, `BigImage`, `BigMedia`, `Versus`, a `,bigCenter` headline, `Clipping`, a `,Wide` `Timeline`, `Graph` and a `{Pop}` phrase. Mugs is not seen behind them. `{Position:…,Over}` still puts him in front; nothing dims.
- **Images**: no shadow. An `article_…` capture is a sheet on the page (90 % of the frame, thin black outline) that starts on its top and pages down; an `x_post_…` is shown whole with the same outline.
- **Your own drawings** go in the media root's **`Drawings/`** folder and are shown with a plain `{Image:name}` like any other image — in both styles (`Drawings/` is searched last, so a name that also exists in an older folder still resolves there). In Hand-drawn a drawing shown full frame (Mugs `Off`, peeking or leaning) is **never cropped**: it is fitted inside the frame, on the page — a 16:9 drawing fills the frame exactly. In Classic it behaves like any photo.
- **The presenter** can have his own hand-drawn images: a folder with one image per emotion name (`Neutral.png`, `Smirk.png`, …), set in the app's Settings. The emotion tags stay the same; an emotion with no image in that folder shows `Neutral`. He casts no shadow.
- **No automatic layer**: no captions, no on-screen chapter title (so no chapter label either), no `{Echo}` (the tag is harmless). `{Timestamp:"…"}` still makes the YouTube chapters.

- **The one-second rule goes away.** *"Don't close a beat within a second of a move"* (§4 *Character position*) is about waiting for him to land. In Hand-drawn nothing waits, so a card opened on the same word as a `{Position:…}` is up on that frame.
- **Sounds**: the sound of a tag itself (a card, a BigText line, a clipping) plays in both styles. The sounds that belong to a *move* — the stage's whoosh and pop, a Stat's count-up clicks — are not heard in Hand-drawn: there is no move to carry them.
- The render report (`--auto-script` result JSON) says which style a take was made in: `"videoStyle": "classic"` or `"handdrawn"`.

---

## 6. Complete worked example

```
## COLD OPEN
{Timestamp:"Cold Open"}
{Position:Center,Cut} {Neutral}
[deadpan] A company did a thing. It was bad. Let's talk about it.
{Zoom:In}
[genuine disbelief] No — actually bad. Like, read it twice to make sure bad.

## BREAKDOWN
{Timestamp:"The Breakdown"}
{Transition:Wipe} {Position:Left} {Serious}
[slowing down, serious] Here's what the policy change actually says.
{Headline:"Tech Giant Quietly Changes Privacy Policy","The Verge",5}
[dry] Page eleven. Buried under the cookie banner.
{Excerpt:"Users hereby grant a perpetual, royalty-free license to use submitted content for any purpose, including training AI models.","any purpose","Official Terms of Service",6}
[genuine disbelief] Any purpose. They wrote that and published it.
{Stat:"0.3%","Users Who Read Full ToS","Stanford study, 2023",5}
[dry] Point three percent. The rest of us just hit "I Agree."

## TAKE
{Timestamp:"The Take"}
{Transition:Iris} {Position:Center} {Concerned} {Zoom:In} {Mood:Tense}
[tired but amused] Every few months a company quietly rewrites the rules.
{BigText:YOUR DATA+→+THEIR MODEL,6}
[slowing down, serious] That's the real transaction here.
{Zoom:Reset}
[dry] You're welcome.
```

Notes on the example:
- Starts with `## COLD OPEN` (rule 1).
- `BREAKDOWN` and `TAKE` each open with a `{Transition:…}` on the section's first line, with that section's other tags on the same line — so the `Wipe` snaps the character to `Left` + sets `Serious` under cover, and the `Iris` snaps to `Center` + `Concerned` + zoom-in + a `Tense` mood crossfade under cover. Each section reveals already reconfigured (§4).
- The `Headline`, `Excerpt`, and `Stat` cards all appear in the `BREAKDOWN` section while the character is at `Left` (rule 8) — they're on their own later lines, so they animate in a beat after the transition rather than under cover.
- The narration `…hit "I Agree."` uses quotes freely — that's fine, it's narration, not a tag field.
- `{BigText:YOUR DATA+→+THEIR MODEL,6}` is three stacked lines via `+`.
- Each section opens with a `{Timestamp:"..."}` on its own line so the run produces a clean YouTube chapter list; the cold open's sits at the very top so its chapter is `0:00`.
- No tag has a `T=`; the processor adds those.

---

## 7. Final self-check before returning a script

- [ ] File begins with `## SECTION`.
- [ ] Every `{...}` card / Logo / BRoll / BigMedia / BigImage / Versus ends in `,number` (before any modifier keywords). `BigText` too, **unless** it's the line-by-line mode — then **no** tag in the run carries a number and the run **ends with `{BigText:End}`** (count opens and Ends; a stack left open is force-closed at narration end). **Side cards** (`Headline`/`Excerpt`/`Quote`/`Stat`/`Compare`/`Document`/`Map`/`Logo`/`BRoll`) and `Versus` may instead use `,Start`, and a big headline `,Start,bigCenter` — then each has a matching same-type `{Tag:End}` later in the script (count them per type, the totals must be equal; a held big headline counts as a `Headline`).
- [ ] **Every `Timeline` run has no durations, at most 5 nodes, a `,Left`/`,Right` only on its first node, and ends with `{Timeline:End}`.**
- [ ] **A `,Wide` timeline has at most 6 nodes, `Wide` on its first node only, at most one `{Timeline:Span,"text"}` (before the End), and ends with `{Timeline:End}`.**
- [ ] **Every `{Clipping:…}` run (≤5) ends with `{Clipping:End}`, every `{Pop:…}` run with `{Pop:End}`, every duration-less `{BigMedia:name}` run (≤8) with `{BigMedia:End}`** — and none of those tags carries a duration. Every clipping is a real headline with its real source.
- [ ] **Every `{Mark:"phrase"}` sits while a `Document`, `Excerpt` or `Clipping` is up, its phrase appears in that card's text exactly, and no card gets more than 3** — or, with no such card open, while a full-frame `{Image:}` or a `{BigImage:}` **that has a marks file** is up: its phrase is in that file, no picture gets more than 5, they are written top to bottom, and the page has the seconds it needs to reach each one. Every `{BigMedia:Strike,name}` names a logo already in its open run.
- [ ] **Every `{Graph:…}` has 3 quoted fields, points written `label=value` joined with `;`, values all of one kind, and the right count for its kind** (`Bars` 2–6, `Line` 3–12, `Share` 2–5 percentages ≤ 100 %). `,Cropped` only on a `Line`, and only when the cropped axis is honest to show.
- [ ] **Every `{Name:"name","role",…}` sits right under the `{Image:}`/`{Video:}` it labels** and is closed before or with it; a `,Photo=` is the person actually quoted, from `MEDIA_LIBRARY.md`.
- [ ] **Every `{Position:Off}` has something on screen for as long as he is away** (a card, an image, a clip, a graph — never more than 3 s of bare stage), **and he is back before any `{Zoom:In}`/`{Zoom:Pullback}`/`{Zoom:ExtremeIn}`.** A peek or a lean is one short line over a side card or picture, never over a full-screen card (unless written `,Over`); don't use the same one twice in a row. A corner bust (`CornerLeft` / `CornerRight`) goes over a full-frame photo or clip only — never over an `article_…` capture, an X post or a wide card.
- [ ] **Every side close stance (`{Position:CloseLeft}` / `{Position:CloseRight}`) is on his own side, beside a card or picture that is up; `{Position:CloseCenter}` is on a line of his own with no side card wanted; and there is no `{Zoom:In}`/`{Zoom:Pullback}`/`{Zoom:ExtremeIn}` until he is back at `Left` / `Right` / `Center`** — and a `{Position:…}` after it takes him back (it is a shot for a line or two, not a place to stay).
- [ ] **Every `{Position:…,Over}` (a close stance included) is written while he is off or peeking and a card, image or clip is up, and that card's `{…:End}` (or its duration) comes after his line — and a `{Position:…}` follows a `Close…,Over` once that card has gone** — no zoom between the `,Over` and that End, and nothing after the word `Over`.
- [ ] **`Compare` values are the same kind** (same currency, both `%`, both `x`, or both plain) so the bars can be drawn; value A is the story's subject.
- [ ] **Every `{Facts:…}` has 3 quoted fields and two to five rows written `Label=Value` joined with `;`** — no `;` inside a label or a value, labels of a word or two, values of a few words; it has a duration or `Start` … `{Facts:End}`.
- [ ] **`Map` region is one of** `World`/`Europe`/`NorthAmerica`/`SouthAmerica`/`Africa`/`MiddleEast`/`Asia`/`Oceania`, and the countries are two-letter ISO codes joined with `+` (no names, no spaces).
- [ ] **Every `Document` stamp is accurate** — `,Allegation` on anything claimed but not decided, `,Ruling` only on an actual court decision; the highlight phrase appears in the passage exactly.
- [ ] **No `{Video:}` carries a duration** — each one is closed by a `{Video:End}` after the last line it covers (preferred), or ended by the next `{Position:...}`, content card, or media tag you placed after it.
- [ ] **Every `{Image:name,Start}` has a matching `{Image:End}` later in the script** (an unclosed one is ended by the next beat or the end of the narration, like a `{Video:}`).
- [ ] **Every `{Zoom:ExtremeIn}` has a matching `{Zoom:ExtremeOut}` later in the script** — count them, the totals must be equal. Neither tag carries a duration.
- [ ] **No more than three `{Zoom:In}` in a run**, and every run is released (`{Zoom:Out}`, `,D=`, or something that ends it — §4 *"Camera zoom"*) before any side card, `{Image:}` or `{Video:}`.
- [ ] **Every `{Black:Start}` has a matching `{Black:End}` later in the script** — count them, the totals must be equal. (The timed `{Black:seconds}` form needs no End tag.)
- [ ] **Every `{Pause:seconds}` is on its own line between two sentences** — never on a line with spoken words, never mid-sentence — with a value from 0.1 to 3.0, **below** the tags that should fire before the beat and **above** the ones that should fire after it.
- [ ] **Every 📁/🎬 media name (`Image` / `Video` / `BigImage` / `Logo` / `BigMedia` / `BRoll`) is a real name copied from `MEDIA_LIBRARY.md`** — exact spelling and case, no extension. Any beat without a confirmed name uses a ✅ text card (`Headline`/`Stat`/`Quote`/`Excerpt`/`BigText`) instead. No invented or placeholder names.
- [ ] **No space next to a field-separating comma or between `"` and `"`** — `"a","b","c",5`, never `"a", "b", "c", 5`.
- [ ] **Every `{Point:…}` sits while a picture or clip is up**, after that picture's own tag; a `{Point:"phrase"}` only on a picture that has a marks file, with a phrase from it; a `{Point:x,y}` is two numbers from 0 to 100, no spaces; on a clip it is taken away again with `{Point:End}` within a second or two.
- [ ] **No empty `""` fields; field counts exact** — `Mark`/`Pop`/`Timeline:Span` (and a `Point` at a phrase) have 1 quoted field, `Headline`/`Timeline`/`Name` have 2, `Excerpt`/`Quote`/`Stat`/`Document`/`Clipping`/`Graph`/`Facts` have 3, `Versus`/`Map` have 4, `Compare` has 5.
- [ ] No smart quotes anywhere; no `"` inside a quoted field.
- [ ] No commas inside `Logo` / `BRoll` / `BigMedia` / `BigText` / `BigImage` names (used `+` for multiples, ≤4; `BigImage` is a single image).
- [ ] Emotion / Position / Zoom keywords spelled exactly and capitalized.
- [ ] `Transition` / `Mood` (and their variants) spelled exactly and capitalized.
- [ ] Each `{Transition:…}` is on the first line of its section, with that section's other tags grouped onto the same line.
- [ ] Every content card is preceded by a `Left` or `Right` position (or its close stance) — or by `{Position:Off}` / a peek, where it shows centred and wide. Never `Center`.
- [ ] Any `,Left`/`,Right` entry-side modifier (side cards, `{Image:}`, `{Video:}`) is the **last** value in the tag but for an optional `,Cut` (after the duration **or** `Start`, and after a Stat arrow, a Document stamp, a `,Scroll` or a `,Photo=`), spelled exactly (capitalized), not combined with `,bigCenter`, never on `Versus`, and never on an `End` tag.
- [ ] **Every `Stat` arrow is deliberate** — `,Win` (green up) only on a real gain, `,Loss` (red down) only on a real drop, nothing (or `,NoArrow`) on a neutral number. The keyword sits right after the duration/`Start`, before any `,Left`/`,Right`, and appears on `Stat` tags only.
- [ ] **Every `,Cut` on a card, `{Image:}`, `{Video:}`, `{Name:}` or `{Pop:}` is the tag's very last word** (after the side, the arrow, the stamp, the sign, `,Scroll`, `,Photo=`, `,Wide`), spelled `Cut`; `,Push` only directly before it, and only on an `{Image:}` or `{BigImage:}`. It goes on the opening tag of a held card or a run — never needed on an `End`.
- [ ] No `T=` written by hand.
- [ ] One tag per line — except the transition line and the tags that land on a word (§2 rule 2).
- [ ] **If the script has an `{EndScreen:N}`, it is the very last line** — after the last spoken line, N between 5 and 20, nothing written after it.
- [ ] Each `## SECTION` that should be a YouTube chapter has a `{Timestamp:"..."}` on its first line, and the first section's is at the very top (so its chapter is `0:00`).
- [ ] **At most one `{Echo:"HEADLINE","accent",seconds}`**, on its own line under the cold open's opening tags, above the first spoken line — HEADLINE and accent word copied exactly from the thumbnail, ≤5 words, the accent one of those words.
