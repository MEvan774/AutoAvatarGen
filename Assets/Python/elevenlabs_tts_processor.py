"""
AutoAvatarGen — ElevenLabs TTS Pre-Processor  (v2 — Segmented)
===============================================================
LEGACY TTS PATH (noted 2026-11-17). The app voices scripts itself now:
Assets/Scripts/Tts (ChunkedTtsGenerationJob) renders the voice as two long
takes on eleven_v4 (or eleven_v3, the TTS panel's Voice row) and slices them.
This script still sends ONE REQUEST PER SECTION to the model in VOICE_CONFIG
(eleven_multilingual_v2) with v3-era voice settings, and knows nothing of the
per-model rules in Tts/VoiceModel.cs. Don't use it to voice a video.

What IS still maintained here: the marker tables and the stamper
(_ALL_MARKERS, _stamp_marker). They are kept byte for byte in step with
TtsScriptProcessor.cs — a new tag still goes in both (see CLAUDE.md).

Takes a Script.txt with ## SECTION NAME headings, splits it into segments,
sends each segment to ElevenLabs separately, and outputs per-segment files.

When the script has 2+ segments, outputs get a numeric prefix (01_, 02_, …)
so Unity can sort them into the correct playback order and stitch them
back-to-back.  A manifest.json is always emitted so Unity knows each
segment's leading/trailing silence (from word-level ElevenLabs timing)
and can trim it to produce seamless inter-segment pacing.

  output/
    manifest.json             ← order + speech_start/end per segment
    01_COLD_OPEN.mp3          ← audio per segment (prefix only if 2+ segments)
    01_COLD_OPEN_timed.txt    ← script with T= timestamps baked in
    02_SETUP.mp3
    02_SETUP_timed.txt
    ...
    word_timestamps/
      01_COLD_OPEN_words.json ← debug: word-level alignment data

What gets STRIPPED before TTS (never read aloud):
  - ## SECTION HEADERS
  - {Emotion}        ANY bare one-word tag — {Neutral} {Concerned} {Smirk} {Sip}
                     {SmugSip} … matched by shape, not by a fixed name list, so
                     adding a sprite to the avatar's emotion array is all it
                     takes for a new emotion to work. Also {Emotion,Style}.
  - {Timestamp:...}  e.g. {Timestamp:"Cold Open"}  (YouTube chapter marker — non-spoken, non-visual)
  - {Echo:...}       e.g. {Echo:"NO KEY LEAKED?","LEAKED",3}  (the thumbnail's headline on screen from frame 0; one per script)
  - {Position:...}   e.g. {Position:Left,Cut}
  - {Zoom:...}       e.g. {Zoom:In}
  - {Transition:...} e.g. {Transition:Wipe} {Transition:Iris,1.2}  (whole-screen scene transition; optional duration scale)
  - {Mood:...}       e.g. {Mood:Tense}  (background mood crossfade: Calm/Energetic/Tense/Playful/Minimal)
  - {Black:...}      e.g. {Black:3}  /  {Black:Start} ... {Black:End}  (fullscreen black panel: timed, or held until the End tag)
  - {Pause:...}      e.g. {Pause:0.8}  (a beat of at least N seconds — Unity widens the gap in the audio at playback; nothing is sent)
  - {EndScreen:...}  e.g. {EndScreen:15}  (the script's last tag — a closing layout held N seconds after the voice has ended)
  - {Image:...}      e.g. {Image:file,5}  {Image:file,5,Right}  (optional ,Left/,Right side)
  - {Video:...}      e.g. {Video:clip,0}  {Video:clip,Right}    (optional ,Left/,Right side)
  - {Headline:...}   content cards
  - {Excerpt:...}
  - {Quote:...}
  - {Stat:...}
  - {Logo:...}
  - {BRoll:...}
  - {BigMedia:...}  e.g. {BigMedia:logo_name,4}              (single logo, centered)
                       {BigMedia:logo1+logo2+logo3,4}        (up to 4 logos, pop in one by one)
  - {BigText:...}   e.g. {BigText:100M Users,4}              (single big centered line)
                       {BigText:100M Users+$50B Revenue,4}   (up to 4 lines, slide up one by one)
  - [stage directions]  e.g. [pause] [deadpan] [sips coffee]
  - anything else in {...} on a single line — safety net so an unknown or
    mistyped tag is dropped rather than read out loud in the finished video

Usage:
  python elevenlabs_tts_processor.py
  python elevenlabs_tts_processor.py --script MyScript.txt
  python elevenlabs_tts_processor.py --script MyScript.txt --out_dir ./output
  python elevenlabs_tts_processor.py --script MyScript.txt --dry_run
  python elevenlabs_tts_processor.py --script MyScript.txt --segment "COLD OPEN"
"""

import re
import json
import sys
import os
import base64
import argparse
import requests

# ==============================================================================
#  CONFIGURE YOUR VOICE HERE — edit once, never touch again
# ==============================================================================

# Read from the environment — never write a key into this file: it is tracked
# in git. (A key that was once committed here must be revoked at ElevenLabs;
# removing the line does not remove it from the repository's history.)
ELEVENLABS_API_KEY = os.environ.get("ELEVENLABS_API_KEY", "YOUR_API_KEY_HERE")

VOICE_CONFIG = {
    "voice_id":          "3jR9BuQAOPMWUjWpi0ll",    # from elevenlabs.io/app/voice-lab
    "model_id":          "eleven_multilingual_v2", # or "eleven_turbo_v2_5" for speed
    "stability":         0.50,   # 0.0-1.0  | lower = more expressive (v3: 0.5 = Natural)
    "similarity_boost":  0.80,   # 0.0-1.0  | higher = truer to cloned voice
    "style":             0.35,   # 0.0-1.0  | 0 = neutral, 1 = very dramatic
    "use_speaker_boost": True,   # enhances voice clarity
}

# ==============================================================================
#  MARKER PATTERNS — everything that must be stripped before sending to TTS
# ==============================================================================

# Transition-style modifier an emotion tag may carry: {Smirk,Blink}.
# BlinkHeavy comes before Blink so the longer keyword wins the alternation.
# Kept in lockstep with HybridAvatarSystem.ParseScriptWithTimeMarkers.
_STYLE_ALT = r'Cut|BlinkHeavy|Blink|SquashStretch|Crossfade|Shake|Grow|Shrink'

# An emotion tag is ANY bare one-word curly tag — {Neutral}, {Smirk}, {Sip},
# {SmugSip}, whatever the avatar's emotion array happens to hold. Matching the
# SHAPE rather than a fixed list of names is what makes new emotions free: drop
# a sprite into the array, write {NewName} in the script, and it is stripped
# here and stamped with a T= with no edit to this file. (The tag has no colon,
# so it can never collide with {Position:…} / {Mood:…} / card tags — those are
# tried as later alternatives.)
_EMOTION = rf'\{{[A-Za-z]\w*(?:,(?:{_STYLE_ALT}))?\}}'

# ",Cut" as a card / overlay tag's LAST word: the tag is shown on a cut.
# ",Push,Cut" on a BigImage (and {Image:} / {Video:}, whose pattern takes any
# words): it cuts in and keeps its own motion. Optional at the very end of each
# pattern, so a tag without them matches exactly as before. Lockstep with
# TtsScriptProcessor.cs (CutWord / PictureCutWords) and Style/TagCut.cs.
_CUT = r'(?:,\s*Cut)?'
_PICTURE_CUT = r'(?:(?:,\s*Push)?,\s*Cut)?'

# The families that take it, and one tag's inside split into the tag without
# its trailing words and those words (TagCut.SplitTail).
_CUT_FAMILIES = (r'Headline|Excerpt|Quote|Stat|Logo|BRoll|Compare|Versus|Document|Timeline|Map|Graph|Facts|'
                 r'Clipping|Mark|BigMedia|BigText|BigImage|Image|Video|Name|Pop')
_CUT_TAIL = re.compile(r'^(' + _CUT_FAMILIES + r'):((?:[^{}"\n]|"[^"]*")+?)(,\s*Push)?(,\s*Cut)$', re.DOTALL)


def _split_cut_tail(inner: str):
    """(bare inside, trailing words) for a tag ending in ,Cut / ,Push,Cut — else None."""
    if not inner.endswith('Cut'):
        return None
    m = _CUT_TAIL.match(inner)
    if not m:
        return None
    if m.group(1) == 'BigMedia' and m.group(2) == 'Strike' and not m.group(3):
        return None   # {BigMedia:Strike,Cut} strikes the logo called "Cut", as it always did
    return f"{m.group(1)}:{m.group(2)}", (m.group(3) or '') + m.group(4)


_ALL_MARKERS = re.compile(
    _EMOTION                                                # emotion states — ANY bare {Word} / {Word,Style}
    + (r'|\{Timestamp:"[^"]*"\}'                            # YouTube chapter markers (never voiced/shown)
       r'|\{Echo:"[^"]*","[^"]*",\d+(?:\.\d+)?\}'             # {Echo:"HEADLINE","accent word",seconds} — the thumbnail headline from frame 0; lockstep with TtsScriptProcessor.cs
       r'|\{Position:\w+(?:,\w+)?\}'                        # position markers
       r'|\{Zoom:\w+(?:,(?:Cut|D=\d+(?:\.\d+)?))*\}'        # zoom markers (+optional Cut / D=)
       r'|\{Transition:\w+(?:,\d+(?:\.\d+)?)?\}'            # whole-screen transitions (+optional scale)
       r'|\{Mood:\w+\}'                                     # background mood crossfade
       r'|\{Black:(?:\d+(?:\.\d+)?|Start|On|In|End|Stop|Out|Off)\}'  # black panel markers (timed, or Start/End held pair)
       r'|\{Pause:(?:\d+(?:\.\d+)?|\.\d+)\}'                # {Pause:0.8} — a beat in the voice, laid in by Unity at playback; lockstep with TtsScriptProcessor.cs
       r'|\{EndScreen:(?:\d+(?:\.\d+)?|\.\d+)\}'            # {EndScreen:15} — the script's last tag: a closing layout for N seconds once the voice has ended; lockstep with TtsScriptProcessor.cs
       r'|\{(?:Image|Video):[^}]+\}'                        # media markers
       # Side cards: the duration slot also accepts the "Start" keyword — the
       # held pair form ({Quote:...,Start}…{Quote:End}), mirroring
       # {Black:Start}…{Black:End}. The bare {Tag:End} closing edge is its own
       # alternative below the BRoll line. Lockstep with TtsScriptProcessor.cs.
       r'|\{Headline:"[^"]*","[^"]*",(?:\d+(?:\.\d+)?|Start)(?:,\s*(?:bigCenter|Left|Right))?' + _CUT + r'\}'  # headline cards (+optional bigCenter / side)
       r'|\{Excerpt:"[^"]*","[^"]*","[^"]*",(?:\d+(?:\.\d+)?|Start)(?:,\s*(?:Left|Right))?' + _CUT + r'\}'   # excerpt cards (+optional side)
       r'|\{Quote:"[^"]*","[^"]*","[^"]*",(?:\d+(?:\.\d+)?|Start)(?:,\s*Photo=[^,}]+)?(?:,\s*(?:Left|Right))?' + _CUT + r'\}'     # quote cards (+optional ,Photo=image_name portrait, +optional side); lockstep with TtsScriptProcessor.cs
       r'|\{Stat:"[^"]*","[^"]*","[^"]*",(?:\d+(?:\.\d+)?|Start)(?:,\s*(?:Win|Loss|NoArrow|Left|Right)){0,2}' + _CUT + r'\}'  # stat cards (+optional arrow keyword and/or side, either order)
       r'|\{Logo:[^,}]+,(?:\d+(?:\.\d+)?|Start)(?:,\s*(?:Left|Right))?' + _CUT + r'\}'                       # logo cards (+optional side)
       r'|\{BRoll:[^,}]+,(?:\d+(?:\.\d+)?|Start)(?:,\s*(?:Left|Right))?' + _CUT + r'\}'                      # broll cards (+optional side)
       r'|\{Compare:"[^"]*","[^"]*","[^"]*","[^"]*","[^"]*",(?:\d+(?:\.\d+)?|Start)(?:,\s*(?:Left|Right))?' + _CUT + r'\}'  # compare cards: value A, label A, value B, label B, source (+optional side); lockstep with TtsScriptProcessor.cs
       r'|\{Versus:"[^"]*","[^"]*","[^"]*","[^"]*",(?:\d+(?:\.\d+)?|Start)(?:,\s*(?:Vs|Equals|Greater|Less|Plus|Or|Arrow|Approx|Times))?' + _CUT + r'\}'  # versus cards: left label, left text, right label, right text (+optional ,Vs); lockstep with TtsScriptProcessor.cs
       r'|\{Document:"[^"]*","[^"]*","[^"]*",(?:\d+(?:\.\d+)?|Start)(?:,\s*(?:Allegation|Filing|Ruling|Report))?(?:,\s*(?:Left|Right))?' + _CUT + r'\}'  # document cards: passage, phrase, source (+optional stamp, +optional side); lockstep with TtsScriptProcessor.cs
       r'|\{Timeline:"[^"]*","[^"]*"(?:,\s*(?:Left|Right|Wide))?' + _CUT + r'\}'  # timeline nodes: date, event (+optional side — or ,Wide for the full-screen horizontal one — on the first); no duration; lockstep with TtsScriptProcessor.cs
       r'|\{Timeline:Span,"[^"]*"' + _CUT + r'\}'                         # the wide timeline's closing bracket and label
       r'|\{Map:"[^"]*","[^"]*","[^"]*","[^"]*",(?:\d+(?:\.\d+)?|Start)(?:,\s*(?:Left|Right))?' + _CUT + r'\}'  # map cards: region, countries (ISO codes joined with +), caption, source (+optional side); lockstep with TtsScriptProcessor.cs
       r'|\{(?:Headline|Excerpt|Quote|Stat|Logo|BRoll|Compare|Versus|Document|Timeline|Map|Name|Graph|Facts|Clipping|Pop):End' + _CUT + r'\}' # held pair closing edge ({Tag:...,Start}…{Tag:End})
       r'|\{Name:"[^"]*","[^"]*",(?:\d+(?:\.\d+)?|Start)' + _CUT + r'\}'  # {Name:"name","role",duration|Start} — a name label over a full-frame photo or clip; lockstep with TtsScriptProcessor.cs
       r'|\{Graph:"[^"]*","[^"]*","[^"]*",(?:\d+(?:\.\d+)?|Start)(?:,\s*(?:Bars|Line|Share))?(?:,\s*Cropped)?' + _CUT + r'\}'  # {Graph:"title","label=value;…","source",duration|Start[,Bars|,Line|,Share][,Cropped]}
       r'|\{Facts:"[^"]*","[^"]*","[^"]*",(?:\d+(?:\.\d+)?|Start)(?:,\s*(?:Left|Right))?' + _CUT + r'\}'  # {Facts:"title","label=value;…","source",duration|Start[,Left|,Right]} — the fact sheet; lockstep with TtsScriptProcessor.cs
       r'|\{Clipping:"[^"]*","[^"]*","[^"]*"' + _CUT + r'\}'              # one sheet of a press-clipping run (no duration)
       r'|\{Mark:"[^"]*"' + _CUT + r'\}'                                  # {Mark:"phrase"} — the open text card's highlighter moves on
       r'|\{Pop:"[^"]*"' + _CUT + r'\}'                                   # {Pop:"phrase"} — one spoken phrase at a time, centre screen
       r'|\{Point:(?:"[^"]*"|\d+(?:\.\d+)?,\s*\d+(?:\.\d+)?)(?:,\s*Circle)?\}'  # {Point:"phrase"[,Circle]} / {Point:x,y[,Circle]} — an arrow or a ring at one spot of the picture that is up; lockstep with TtsScriptProcessor.cs
       r'|\{Point:End\}'                                                # …and what takes it away
       r'|\{BigMedia:[^,}]+(?:,\d+(?:\.\d+)?)?' + _CUT + r'\}'           # big-media feature cards — duration OPTIONAL (the line-by-line logo run {BigMedia:name}…{BigMedia:End}); lockstep with TtsScriptProcessor.cs
       r'|\{BigMedia:Strike,[^,}]+' + _CUT + r'\}'                        # {BigMedia:Strike,name} — crosses out a logo of the open run
       r'|\{BigText:[^,}]+(?:,\d+(?:\.\d+)?)?' + _CUT + r'\}'            # big-text cards — duration OPTIONAL (persistent {BigText:LINE}…{BigText:End} flow); lockstep with TtsScriptProcessor.cs
       r'|\{BigImage:[^,}]+,\d+(?:\.\d+)?(?:,\s*Scroll)?' + _PICTURE_CUT + r'\}' # big-image article cards (+optional ,Scroll)
       r'|\[[^\]]*\]'                                       # [stage directions] (any chars, incl. commas)
       # SAFETY NET — last alternative, so every pattern above still wins first.
       # Anything else wrapped in {...} on a single line is a tag we don't know
       # (new syntax, a typo, a mis-capitalised keyword). Strip it rather than
       # let it reach ElevenLabs, which would read the tag out loud in the
       # finished video. Bounded to one line so an unclosed brace in prose can
       # swallow at most the rest of that line.
       r'|\{[^{}\n]*\}')
)

# Section header line:  ## COLD OPEN  /  ## SETUP  etc.
_SECTION_HEADER = re.compile(r'^##\s+(.+)$', re.MULTILINE)


# ==============================================================================
#  STEP 0 — Split script into named segments on ## headings
# ==============================================================================

def split_into_segments(raw_script: str) -> list:
    """
    Splits raw_script at every ## HEADING line.
    Returns list of dicts: { 'name', 'slug', 'raw' }
    Text before the first heading is discarded (usually empty).
    """
    # Normalise line endings BEFORE anything else. Script.txt is written on
    # Windows, so it is CRLF throughout — and nothing downstream ever removed the
    # '\r'. It survived the tag strip (only ' ' and the ends were normalised) and
    # went to ElevenLabs inside the clean text as a literal control character.
    # The API echoes every character back in its alignment, so each '\r' came
    # back as its own timing entry, which _group_chars_into_words then turned
    # into a bogus '\r' word — and a line-final word like 'YouTube.\r' swallowed
    # whatever duration the API gave that '\r', which is how a 19-second stall
    # ended up recorded as part of one word. Doing this first keeps char_index,
    # clean_index and the rebuilt _timed.txt all in one coordinate space.
    raw_script = _normalise_line_endings(raw_script)

    segments = []
    headers  = list(_SECTION_HEADER.finditer(raw_script))

    if not headers:
        # No headings — treat whole script as one segment
        segments.append({'name': 'FULL', 'slug': 'FULL', 'raw': raw_script.strip()})
        return segments

    for i, header in enumerate(headers):
        name          = header.group(1).strip()
        slug          = _make_slug(name)
        content_start = header.end()
        content_end   = headers[i + 1].start() if i + 1 < len(headers) else len(raw_script)
        raw_content   = raw_script[content_start:content_end].strip()
        segments.append({'name': name, 'slug': slug, 'raw': raw_content})

    return segments


def _normalise_line_endings(s: str) -> str:
    """CRLF / lone-CR -> LF. The TTS text must never carry a '\\r' (see
    split_into_segments), and LF-only keeps every index consistent."""
    return (s or '').replace('\r\n', '\n').replace('\r', '\n')


def _make_slug(name: str) -> str:
    """'COLD OPEN' -> 'COLD_OPEN',  'Story 1 - Lead' -> 'STORY_1_LEAD'"""
    slug = name.upper()
    slug = re.sub(r'[^\w\s]', '', slug)
    slug = re.sub(r'\s+', '_', slug.strip())
    return slug


# ==============================================================================
#  STEP 1 — Extract markers from a single segment
# ==============================================================================

def extract_markers(raw_segment: str) -> tuple:
    """
    Finds every Unity marker in the raw segment and records:
      'marker'      : original marker text  e.g. {Position:Left,Cut}
      'char_index'  : index in RAW segment string
      'clean_index' : index in the FINAL clean string

    Returns (markers_list, clean_text_for_tts)

    'clean_index' indexes the exact string sent to ElevenLabs and later fed to
    _build_char_time_map. Collapsing double spaces and stripping the ends happen
    after the markers come out, so every index is carried through that
    normalisation (_normalise_clean) rather than measured before it. Measuring
    before it left every marker a couple of characters high: char_times is only
    populated at word STARTS, so a marker that should have landed exactly on a
    word instead probed forward and fired a whole word late — most visibly on a
    section-opening {Transition:...}, which covered the screen after the first
    word had already been spoken.

    Mirror of TtsScriptProcessor.ExtractMarkers / NormaliseCleanText.
    """
    markers = []
    parts   = []
    length  = 0          # running length of the marker-stripped text
    cursor  = 0

    for match in _ALL_MARKERS.finditer(raw_segment):
        chunk = raw_segment[cursor:match.start()]
        parts.append(chunk)
        length += len(chunk)
        markers.append({
            'marker':      match.group(),
            'char_index':  match.start(),
            'clean_index': length,        # remapped by _normalise_clean
        })
        cursor = match.end()

    parts.append(raw_segment[cursor:])
    return markers, _normalise_clean(''.join(parts), markers)


def _normalise_clean(raw_clean: str, markers: list) -> str:
    """
    Applies `re.sub(r'  +', ' ', s).strip()` to the marker-stripped text while
    rewriting every marker's 'clean_index' onto the result, so marker positions
    and the text we send to ElevenLabs stay in one coordinate space.
    """
    out   = []
    # raw-clean index -> collapsed index (one extra slot for end-of-string).
    index_map = [0] * (len(raw_clean) + 1)
    out_len   = 0

    i = 0
    while i < len(raw_clean):
        if raw_clean[i] == ' ':
            # A run of spaces collapses to one (a run of 1 is a no-op, matching
            # the `  +` pattern). Every index inside the run points at that
            # single surviving space.
            run = i
            while run < len(raw_clean) and raw_clean[run] == ' ':
                run += 1
            for k in range(i, run):
                index_map[k] = out_len
            out.append(' ')
            out_len += 1
            i = run
            continue

        index_map[i] = out_len
        out.append(raw_clean[i])
        out_len += 1
        i += 1

    index_map[len(raw_clean)] = out_len

    # Strip, and slide the indices along with it.
    collapsed = ''.join(out)
    start, end = 0, len(collapsed)
    while start < end and collapsed[start].isspace():
        start += 1
    while end > start and collapsed[end - 1].isspace():
        end -= 1

    clean = collapsed[start:end]
    for marker in markers:
        marker['clean_index'] = min(max(0, index_map[marker['clean_index']] - start),
                                    len(clean))
    return clean


# ==============================================================================
#  STEP 2 — Call ElevenLabs with-timestamps endpoint
# ==============================================================================

def call_elevenlabs(clean_text: str, config: dict, api_key: str) -> tuple:
    """
    Returns (mp3_bytes, word_timestamps)
    word_timestamps: [{'word': str, 'start': float, 'end': float}, ...]
    """
    url = (f"https://api.elevenlabs.io/v1/text-to-speech"
           f"/{config['voice_id']}/with-timestamps")

    headers = {
        "xi-api-key":   api_key,
        "Content-Type": "application/json",
        "Accept":       "application/json",
    }

    payload = {
        "text":     clean_text,
        "model_id": config["model_id"],
        "voice_settings": {
            "stability":         config["stability"],
            "similarity_boost":  config["similarity_boost"],
            "style":             config["style"],
            "use_speaker_boost": config["use_speaker_boost"],
        },
    }

    print("    -> Sending to ElevenLabs...")
    response = requests.post(url, headers=headers, json=payload)

    if response.status_code != 200:
        print(f"\n  [ERROR] ElevenLabs API returned {response.status_code}")
        try:
            err = response.json()
            msg = err.get('detail', {}).get('message', response.text)
            print(f"          {msg}")
        except Exception:
            print(f"          {response.text[:300]}")
        sys.exit(1)

    data        = response.json()
    audio_bytes = base64.b64decode(data["audio_base64"])

    alignment  = data.get("alignment", {})
    chars      = alignment.get("characters", [])
    char_start = alignment.get("character_start_times_seconds", [])
    char_end   = alignment.get("character_end_times_seconds", [])

    word_timestamps = _group_chars_into_words(chars, char_start, char_end)
    print(f"    OK {len(audio_bytes)//1024} KB audio  |  {len(word_timestamps)} words timestamped")

    stall = _describe_alignment_stall(word_timestamps)
    if stall:
        print(f"    [WARNING] {stall}")

    return audio_bytes, word_timestamps


# A spoken word is never this long. When one is, ElevenLabs stalled mid-render:
# the audio keeps going (it is NOT silence — the stretch measures the same
# loudness as speech) but the alignment attributes the whole thing to a single
# word, so the narration and every T= after it stop describing the same
# timeline. It's intermittent — the same segment re-renders fine — so the only
# defence is to say so loudly. Mirror of TtsGenerationJob.DescribeAlignmentStall.
_STALL_WORD_SECONDS = 3.0

# How many times to re-render a stalled segment. Each retry costs characters,
# hence the small cap. Mirror of TtsGenerationJob.Config.MaxStallRetries.
MAX_STALL_RETRIES = 2


def _describe_alignment_stall(words: list):
    if not words:
        return None

    worst = max(words, key=lambda w: w['end'] - w['start'])
    span  = worst['end'] - worst['start']
    if span < _STALL_WORD_SECONDS:
        return None

    # Plain ASCII dash: this goes to a Windows console that mangles em dashes.
    return (f"ElevenLabs stalled - {worst['word']!r} spans {span:.1f}s "
            f"({worst['start']:.1f}s -> {worst['end']:.1f}s). Cards and emotions "
            f"after that point will not match the narration. Re-render this script.")


# The synthesis alignment is unreliable even when it doesn't stall (measured
# +/-1.3s mid-segment and ~2s short at the tail on a real generation), so word
# times are re-measured on the ACTUAL audio via /v1/forced-alignment when the
# API key allows it. Mirror of ElevenLabsClient.GetForcedAlignment /
# TtsGenerationJob's forced-alignment pass.
_FORCED_ALIGNMENT_UNAVAILABLE = False


def _forced_alignment(audio_bytes: bytes, clean_text: str, api_key: str):
    """Word times measured on the rendered audio, or None when unavailable."""
    global _FORCED_ALIGNMENT_UNAVAILABLE
    if _FORCED_ALIGNMENT_UNAVAILABLE:
        return None

    try:
        response = requests.post(
            "https://api.elevenlabs.io/v1/forced-alignment",
            headers={"xi-api-key": api_key},
            files={"file": ("segment.mp3", audio_bytes, "audio/mpeg")},
            data={"text": clean_text},
            timeout=120)
    except Exception as e:
        print(f"    [WARNING] forced alignment request failed ({e}) - "
              f"using synthesis alignment.")
        return None

    if response.status_code != 200:
        if "missing_permissions" in response.text:
            _FORCED_ALIGNMENT_UNAVAILABLE = True
            print("    [WARNING] forced alignment unavailable: the API key lacks the "
                  "'forced_alignment' permission (ElevenLabs dashboard -> API Keys). "
                  "Using the less accurate synthesis alignment.")
        else:
            print(f"    [WARNING] forced alignment returned {response.status_code} - "
                  f"using synthesis alignment.")
        return None

    words = [
        {"word": w["text"].strip(), "start": w["start"], "end": w["end"]}
        for w in response.json().get("words", [])
        if w.get("text", "").strip()
    ]
    return words or None


# How much longer the audio may run past the alignment's last word before the
# alignment is declared wrong (the tail truncation that made the stitcher cut a
# section's last words ahead of a transition). Only meaningful for the synthesis
# alignment - forced alignment measures the audio itself. The TTS endpoint's
# default output is mp3_44100_128 (constant 128kbps), so byte length is a +/-1%
# duration estimate. Mirror of TtsGenerationJob.DescribeTailMismatch.
_TAIL_MISMATCH_SECONDS = 1.5


def _describe_tail_mismatch(audio_bytes: bytes, words: list):
    if not audio_bytes or not words:
        return None
    estimated = len(audio_bytes) * 8.0 / 128000.0
    if estimated < 5.0:
        return None
    overrun = estimated - words[-1]['end']
    if overrun <= _TAIL_MISMATCH_SECONDS:
        return None
    return (f"alignment ends {overrun:.1f}s before the audio does (last word at "
            f"{words[-1]['end']:.1f}s, audio ~{estimated:.1f}s). Markers after the "
            f"drift point will not match the narration.")


def _group_chars_into_words(chars, starts, ends) -> list:
    words, current_word, current_start = [], [], None

    for i, ch in enumerate(chars):
        # '\r' is a separator too. We no longer send one (split_into_segments
        # normalises line endings), but treating it as part of a word is what let
        # a stray carriage return attach a multi-second stall to the end of the
        # word in front of it — so keep the guard for any '\r' the API returns.
        if ch in (' ', '\n', '\t', '\r'):
            if current_word:
                words.append({
                    'word':  ''.join(current_word),
                    'start': current_start,
                    'end':   ends[i - 1] if i > 0 else 0.0,
                })
                current_word, current_start = [], None
        else:
            if current_start is None:
                current_start = starts[i]
            current_word.append(ch)

    if current_word:
        words.append({
            'word':  ''.join(current_word),
            'start': current_start,
            'end':   ends[-1] if ends else 0.0,
        })
    return words


# ==============================================================================
#  STEP 3 — Map each marker's clean_index to an exact timestamp
# ==============================================================================

def map_markers_to_timestamps(markers: list, word_timestamps: list, clean_script: str) -> list:
    char_times     = _build_char_time_map(clean_script, word_timestamps)
    total_duration = word_timestamps[-1]['end'] if word_timestamps else 0.0
    timed = []

    for m in markers:
        idx = min(m['clean_index'], len(char_times) - 1)
        t   = None
        for probe in range(idx, len(char_times)):
            if char_times[probe] is not None:
                t = char_times[probe]
                break
        timed.append({**m, 'trigger_time': round(t if t is not None else total_duration, 3)})

    return timed


def _build_char_time_map(clean_script: str, word_timestamps: list) -> list:
    char_times = [None] * len(clean_script)
    script_pos = 0

    for w in word_timestamps:
        word_text = w['word']
        idx = clean_script.find(word_text, script_pos)
        if idx == -1:
            stripped = re.sub(r'[^\w]', '', word_text)
            for p in range(script_pos, len(clean_script)):
                window = re.sub(r'[^\w]', '', clean_script[p:p + len(word_text) + 2])
                if window.startswith(stripped):
                    idx = p
                    break
        if idx != -1:
            char_times[idx] = w['start']
            script_pos = idx + 1

    return char_times


# ==============================================================================
#  STEP 4 — Rebuild segment script with T= timestamps baked in
# ==============================================================================

def rebuild_timed_script(raw_segment: str, timed_markers: list) -> str:
    """Injects T= into every marker, working backwards so positions stay valid."""
    sorted_markers = sorted(timed_markers, key=lambda m: m['char_index'], reverse=True)
    script = raw_segment

    for m in sorted_markers:
        original    = m['marker']
        replacement = _stamp_marker(original, m['trigger_time'])
        script = (script[:m['char_index']]
                  + replacement
                  + script[m['char_index'] + len(original):])
    return script


def _stamp_marker(marker: str, t: float) -> str:
    ts    = f"T={t:.3f}"
    inner = marker[1:-1]

    # [stage direction]
    if marker.startswith('['):
        return f"[{inner},{ts}]"

    # ",Cut" (or ",Push,Cut") as the last word of a card, picture or overlay tag:
    # stamp the tag as it is without them, then put them back last. A tag without
    # them never gets here. (Emotions, {Position:} and {Zoom:} carry their own
    # ",Cut" in their own grammar and are stamped below as ever.)
    # Lockstep with TtsScriptProcessor.StampMarker.
    cut_tail = _split_cut_tail(inner)
    if cut_tail:
        stamped = _stamp_marker('{' + cut_tail[0] + '}', t)
        return stamped[:-1] + cut_tail[1] + '}'

    # {Timestamp:"Label"} — pure timeline/chapter marker; never voiced or shown.
    # Just append the timestamp: {Timestamp:"Label"} -> {Timestamp:"Label",T=X.XXX}
    if inner.startswith('Timestamp:'):
        return f"{{{inner},{ts}}}"

    # {Echo:"HEADLINE","accent",3} -> {Echo:"HEADLINE","accent",T=X.XXX,D=3}
    # (the card layout). Lockstep with TtsScriptProcessor.cs.
    m_echo = re.match(r'^Echo:("[^"]*","[^"]*"),(\d+(?:\.\d+)?)$', inner)
    if m_echo:
        return f"{{Echo:{m_echo.group(1)},{ts},D={m_echo.group(2)}}}"

    # {Emotion} / {Emotion,Style} — any bare one-word tag, matching _EMOTION.
    # Unity reads {Smirk,T=12.480} and {Smirk,Blink,T=12.480} equally well.
    if re.match(rf'^[A-Za-z]\w*(?:,(?:{_STYLE_ALT}))?$', inner):
        return f"{{{inner},{ts}}}"

    # {Zoom:In}
    if inner.startswith('Zoom:'):
        return f"{{{inner},{ts}}}"

    # {Position:Left,Cut}
    if inner.startswith('Position:'):
        return f"{{{inner},{ts}}}"

    # {Transition:Wipe}  /  {Transition:Iris,1.2}
    if inner.startswith('Transition:'):
        return f"{{{inner},{ts}}}"

    # {Mood:Tense}
    if inner.startswith('Mood:'):
        return f"{{{inner},{ts}}}"

    # {Black:3}  →  {Black:D=3,T=X.XXX}
    m_black = re.match(r'^Black:(\d+(?:\.\d+)?)$', inner)
    if m_black:
        return f"{{Black:D={m_black.group(1)},{ts}}}"

    # {Black:Start} / {Black:End} — the held pair form; the keyword is
    # preserved verbatim so the runtime parser sees which edge it is.
    m_black_kw = re.match(r'^Black:(Start|On|In|End|Stop|Out|Off)$', inner, re.IGNORECASE)
    if m_black_kw:
        return f"{{Black:{m_black_kw.group(1)},{ts}}}"

    # {Pause:0.8}  →  {Pause:0.8,T=X.XXX} — the authored seconds stay put, only the
    # time is appended (no D= slot). Unity's SegmentSequencer reads it to find the
    # gap and lays the silence in; it never reaches playback.
    if inner.startswith('Pause:'):
        return f"{{{inner},{ts}}}"

    # {EndScreen:15}  →  {EndScreen:15,T=X.XXX} — like {Pause}: the authored seconds
    # stay, only the time is appended (no D= slot). Lockstep with TtsScriptProcessor.cs.
    if inner.startswith('EndScreen:'):
        return f"{{{inner},{ts}}}"

    # {Point:"phrase"} / {Point:62,40,Circle} / {Point:End} — the pointer: only
    # the time is appended, last. Lockstep with TtsScriptProcessor.cs.
    if inner.startswith('Point:'):
        return f"{{{inner},{ts}}}"

    # {Headline:End} / {Quote:End} / {Logo:End} / … — the held pair's closing
    # edge ({Tag:...,Start}…{Tag:End}); keep the keyword verbatim (like
    # {Black:End}) so the runtime parser sees the close.
    if re.match(r'^(?:Headline|Excerpt|Quote|Stat|Logo|BRoll|Compare|Versus|Document|Timeline|Map|Name|Graph|Facts|Clipping|Pop):End$', inner):
        return f"{{{inner},{ts}}}"

    # {Clipping:"headline","phrase","source"} / {Mark:"phrase"} / {Pop:"phrase"}
    # — line-by-line tags with no duration: only the time is appended.
    # Lockstep with TtsScriptProcessor.cs.
    if inner.startswith(('Clipping:', 'Mark:', 'Pop:')):
        return f"{{{inner},{ts}}}"

    # {Timeline:Span,"text"} — the wide timeline's closing bracket; time only.
    if re.match(r'^Timeline:Span,"[^"]*"$', inner):
        return f"{{{inner},{ts}}}"

    # {Image:file,5}  /  {Video:file,0}  /  {Image:file,Start} held pair
    # Both may carry a trailing ",Left"/",Right" side modifier (the screen side
    # the media rests on); preserve it after D= so the runtime parser still
    # sees the side. "Start" in the duration slot is the held pair form
    # ({Image:name,Start}…{Image:End}) — the keyword is preserved verbatim,
    # like {Black:Start}.
    # An image may also carry ",Scroll" between the duration and the side —
    # kept verbatim too.
    m_media = re.match(r'^(Image|Video):([^,}]+)(?:,(\d+(?:\.\d+)?|Start))?((?:,\s*Scroll)?)(?:,\s*(Left|Right))?$', inner)
    if m_media:
        side = m_media.group(4) + (f",{m_media.group(5)}" if m_media.group(5) else '')
        if m_media.group(3) == 'Start':
            return f"{{{m_media.group(1)}:{m_media.group(2)},{ts},Start{side}}}"
        dur = m_media.group(3) or '0'
        return f"{{{m_media.group(1)}:{m_media.group(2)},{ts},D={dur}{side}}}"

    # {Logo:name,5}  /  {BRoll:name,4} — may carry a trailing ",Left"/",Right"
    # side modifier; preserve it after D= so the runtime parser still sees the
    # side. "Start" in the duration slot is the held pair form
    # ({Logo:name,Start}…{Logo:End}) and stamps D=0 — the same persistent
    # marker the duration-less BigText flow uses.
    m_lb = re.match(r'^(Logo|BRoll):([^,}]+),(\d+(?:\.\d+)?|Start)(?:,\s*(Left|Right))?$', inner)
    if m_lb:
        side = f",{m_lb.group(4)}" if m_lb.group(4) else ''
        dur = '0' if m_lb.group(3) == 'Start' else m_lb.group(3)
        return f"{{{m_lb.group(1)}:{m_lb.group(2)},{ts},D={dur}{side}}}"

    # {BigMedia:name,5}  /  {BigText:line,5}  /  {BigImage:name,5}
    # Fullscreen feature cards — timed only, no held pair form.
    m_big = re.match(r'^(BigMedia|BigText|BigImage):([^,}]+),(\d+(?:\.\d+)?)((?:,\s*(?:Left|Right|Scroll))?)$', inner)
    if m_big:
        return f"{{{m_big.group(1)}:{m_big.group(2)},{ts},D={m_big.group(3)}{m_big.group(4)}}}"

    # {BigMedia:Strike,name} — crosses out a logo of the open logo run: time only.
    if re.match(r'^BigMedia:Strike,([^,}]+)$', inner):
        return f"{{{inner},{ts}}}"

    # {BigMedia:name} — a duration-less logo of a line-by-line run (or
    # {BigMedia:End}). D=0, exactly like {BigText:LINE}.
    m_bm = re.match(r'^BigMedia:([^,}]+)$', inner)
    if m_bm:
        return f"{{BigMedia:{m_bm.group(1)},{ts},D=0}}"

    # {BigText:LINE} — duration-less persistent line (or {BigText:End}).
    # D=0 marks the persistent flow for the runtime parser.
    m_bt = re.match(r'^BigText:([^,}]+)$', inner)
    if m_bt:
        return f"{{BigText:{m_bt.group(1)},{ts},D=0}}"

    # {Timeline:"date","event"[,Left|,Right]} — a line-by-line node like
    # {BigText:LINE}: D=0 (held), its side kept after it. Lockstep with
    # TtsScriptProcessor.cs.
    m_tl = re.match(r'^Timeline:("[^"]*","[^"]*")((?:,\s*(?:Left|Right|Wide))?)$', inner)
    if m_tl:
        return f"{{Timeline:{m_tl.group(1)},{ts},D=0{m_tl.group(2)}}}"

    # Content cards: Headline / Excerpt / Quote / Stat
    # Preserve an optional trailing modifier after D= — ",bigCenter" (Headline →
    # centered feature card) or ",Left"/",Right" (the side a side card flies in
    # from) — so the runtime parser still sees it. Stat may carry an arrow
    # keyword (",Win"/",Loss"/",NoArrow") AND a side, so the whole modifier tail
    # (up to two, commas included) is kept verbatim. "Start" in the duration slot
    # is the held pair form ({Quote:...,Start}…{Quote:End}) and stamps D=0 —
    # the same persistent marker the duration-less BigText flow uses.
    # Lockstep with TtsScriptProcessor.cs.
    m_card = re.match(r'^(Headline|Excerpt|Quote|Stat|Compare|Versus|Document|Map|Name|Graph|Facts):(.*),(\d+(?:\.\d+)?|Start)((?:,\s*(?:bigCenter|Win|Loss|NoArrow|Left|Right|Vs|Equals|Greater|Less|Plus|Or|Arrow|Approx|Times|Allegation|Filing|Ruling|Report|Bars|Line|Share|Cropped|Photo=[^,}"]+)){0,2})$',
                      inner, re.DOTALL)
    if m_card:
        suffix = m_card.group(4)
        dur = '0' if m_card.group(3) == 'Start' else m_card.group(3)
        return f"{{{m_card.group(1)}:{m_card.group(2)},{ts},D={dur}{suffix}}}"

    # Fallback
    return f"{{{inner},{ts}}}"


# ==============================================================================
#  PROCESS ONE SEGMENT
# ==============================================================================

def process_segment(segment: dict, out_dir: str, api_key: str,
                    config: dict, dry_run: bool = False) -> dict:
    slug = segment['slug']
    name = segment['name']
    raw  = segment['raw']

    print(f"\n  [{slug}]  ## {name}")
    print(f"  {'─' * 55}")

    # Step 1
    markers, clean = extract_markers(raw)
    print(f"    Markers : {len(markers)}   Clean chars : {len(clean)}")

    if dry_run:
        print(f"    {'IDX':<4} {'CLEAN POS':>9}  MARKER")
        for i, m in enumerate(markers):
            print(f"    {i:<4} {m['clean_index']:>9}  {m['marker'][:60]}")
        return {'slug': slug, 'name': name, 'dry_run': True}

    # Step 2 — re-render while the alignment comes back stalled. eleven_v3
    # occasionally keeps generating audio its own alignment doesn't describe, and
    # it's non-deterministic, so the same text usually comes back clean on a
    # second attempt. Each render is followed by a forced-alignment pass that
    # measures word times on the ACTUAL audio; without it (key permission) the
    # synthesis alignment is kept and cross-checked against the audio length.
    # Mirror of the retry loop in TtsGenerationJob.Run.
    for attempt in range(1, MAX_STALL_RETRIES + 2):
        audio_bytes, word_ts = call_elevenlabs(clean, config, api_key)

        fa_words = _forced_alignment(audio_bytes, clean, api_key)
        if fa_words:
            word_ts = fa_words
            print(f"    Timings from forced alignment ({len(word_ts)} words, "
                  f"measured on the audio).")

        problem = _describe_alignment_stall(word_ts)
        if not problem and not fa_words:
            problem = _describe_tail_mismatch(audio_bytes, word_ts)
        if not problem:
            break
        if attempt <= MAX_STALL_RETRIES:
            print(f"    [WARNING] {problem}")
            print(f"    [WARNING] re-rendering ({attempt}/{MAX_STALL_RETRIES})...")
        else:
            print(f"    [WARNING] {slug}: {problem}")
            print(f"    [WARNING] still bad after {MAX_STALL_RETRIES} retries - "
                  f"re-run before recording.")

    # Step 3
    timed_markers = map_markers_to_timestamps(markers, word_ts, clean)

    # Step 4
    timed_script = rebuild_timed_script(raw, timed_markers)

    # Write outputs
    words_dir   = os.path.join(out_dir, "word_timestamps")
    os.makedirs(words_dir, exist_ok=True)

    audio_path  = os.path.join(out_dir,  f"{slug}.mp3")
    script_path = os.path.join(out_dir,  f"{slug}_timed.txt")
    words_path  = os.path.join(words_dir, f"{slug}_words.json")

    with open(audio_path,  'wb')                  as f: f.write(audio_bytes)
    with open(script_path, 'w', encoding='utf-8') as f: f.write(timed_script)
    with open(words_path,  'w', encoding='utf-8') as f: json.dump(word_ts, f, indent=2)

    duration     = word_ts[-1]['end']   if word_ts else 0.0
    speech_start = word_ts[0]['start']  if word_ts else 0.0
    speech_end   = word_ts[-1]['end']   if word_ts else 0.0

    print(f"\n    Timestamp map:")
    print(f"    {'MARKER':<52} {'TIME':>8}")
    print(f"    {'─'*52} {'─'*8}")
    for m in timed_markers:
        print(f"    {m['marker'][:52]:<52} {m['trigger_time']:>7.3f}s")

    print(f"\n    -> {slug}.mp3          ({duration:.1f}s, speech {speech_start:.2f}s–{speech_end:.2f}s)")
    print(f"    -> {slug}_timed.txt")

    return {
        'slug':         slug,
        'name':         name,
        'duration':     duration,
        'speech_start': speech_start,
        'speech_end':   speech_end,
        'audio':        audio_path,
        'script':       script_path,
        'n_markers':    len(timed_markers),
    }


# ==============================================================================
#  MAIN
# ==============================================================================

def main():
    parser = argparse.ArgumentParser(
        description="AutoAvatarGen ElevenLabs TTS Pre-Processor — Segmented v2")
    script_dir = os.path.dirname(os.path.abspath(__file__))
    default_script = os.path.join(script_dir, 'script', 'Script.txt')
    parser.add_argument('--script',  default=default_script,
                        help='Path to input Script.txt  (default: <this_dir>/script/Script.txt)')
    parser.add_argument('--out_dir', default='./output',
                        help='Output folder  (default: ./output)')
    parser.add_argument('--dry_run', action='store_true',
                        help='Parse only — no ElevenLabs API call')
    parser.add_argument('--segment', default=None, metavar='NAME',
                        help='Process only one segment, e.g. --segment "COLD OPEN"')
    args = parser.parse_args()

    # Validate config
    if not args.dry_run:
        if ELEVENLABS_API_KEY == "YOUR_API_KEY_HERE":
            print("[ERROR] Set the ELEVENLABS_API_KEY environment variable.")
            sys.exit(1)
        if VOICE_CONFIG["voice_id"] == "YOUR_VOICE_ID_HERE":
            print("[ERROR] Set voice_id in VOICE_CONFIG at the top of this script.")
            sys.exit(1)

    # Read script
    if not os.path.exists(args.script):
        print(f"[ERROR] Script not found: {args.script}")
        sys.exit(1)

    with open(args.script, 'r', encoding='utf-8') as f:
        raw_script = f.read()

    print(f"\n AutoAvatarGen — ElevenLabs TTS Pre-Processor  (Segmented v2)")
    print(f" ──────────────────────────────────────────────────────────────")
    print(f" Input  : {args.script}")
    print(f" Output : {args.out_dir}/")
    if args.dry_run:
        print(f" Mode   : DRY RUN (no API calls)")

    # Split into segments
    all_segments = split_into_segments(raw_script)

    print(f"\n Segments found: {len(all_segments)}")
    for s in all_segments:
        n = len(_ALL_MARKERS.findall(s['raw']))
        clean_len = len(_ALL_MARKERS.sub('', s['raw']).strip())
        print(f"   ## {s['name']:<30}  slug={s['slug']:<20}  {n} markers  {clean_len} chars")

    # Filter to one segment if --segment flag used
    segments = all_segments
    if args.segment:
        target = _make_slug(args.segment)
        segments = [s for s in all_segments if s['slug'] == target]
        if not segments:
            available = [s['name'] for s in all_segments]
            print(f"\n[ERROR] Segment '{args.segment}' not found.")
            print(f"        Available: {available}")
            sys.exit(1)

    # When processing multiple segments, prefix each slug with a zero-padded
    # order number so Unity can pick them up in the right playback order.
    # Single-segment runs keep the original slug for backwards compatibility.
    if len(segments) > 1:
        width = max(2, len(str(len(segments))))
        for i, s in enumerate(segments):
            s['order'] = i + 1
            s['slug']  = f"{i + 1:0{width}d}_{s['slug']}"
    else:
        segments[0]['order'] = 1

    # Process
    os.makedirs(args.out_dir, exist_ok=True)
    results = []

    print(f"\n{'=' * 60}")
    for seg in segments:
        result = process_segment(
            segment = seg,
            out_dir = args.out_dir,
            api_key = ELEVENLABS_API_KEY,
            config  = VOICE_CONFIG,
            dry_run = args.dry_run,
        )
        result['order'] = seg.get('order', len(results) + 1)
        results.append(result)

    # Write manifest.json — Unity reads this to know the playback order and
    # each segment's leading/trailing silence (for seamless stitching).
    if not args.dry_run:
        manifest = {
            "segments": [
                {
                    "order":        r['order'],
                    "slug":         r['slug'],
                    "name":         r['name'],
                    "audio_file":   f"{r['slug']}.mp3",
                    "script_file":  f"{r['slug']}_timed.txt",
                    "duration":     round(r.get('duration', 0.0),     3),
                    "speech_start": round(r.get('speech_start', 0.0), 3),
                    "speech_end":   round(r.get('speech_end', 0.0),   3),
                }
                for r in results
            ]
        }
        manifest_path = os.path.join(args.out_dir, 'manifest.json')
        with open(manifest_path, 'w', encoding='utf-8') as f:
            json.dump(manifest, f, indent=2)

    # Summary
    print(f"\n{'=' * 60}")
    if args.dry_run:
        print(f"  Dry run complete — {len(results)} segment(s) parsed, no API calls made.")
        print(f"\n  Run without --dry_run to generate audio.")
    else:
        total_dur     = sum(r.get('duration', 0) for r in results)
        total_markers = sum(r.get('n_markers', 0) for r in results)

        print(f"  DONE — {len(results)} segment(s)")
        print(f"  {'─'*64}")
        print(f"  {'#':>2}  {'SEGMENT':<28} {'DURATION':>10}  {'SPEECH':>12}  {'MARKERS':>8}")
        print(f"  {'─'*2}  {'─'*28} {'─'*10}  {'─'*12}  {'─'*8}")
        for r in results:
            sp_rng = f"{r.get('speech_start',0):.2f}–{r.get('speech_end',0):.2f}"
            print(f"  {r.get('order','?'):>2}  {r['name']:<28} {r.get('duration',0):>9.1f}s"
                  f"  {sp_rng:>12}  {r.get('n_markers',0):>8}")
        print(f"  {'─'*2}  {'─'*28} {'─'*10}  {'─'*12}  {'─'*8}")
        print(f"      {'TOTAL':<28} {total_dur:>9.1f}s  {'':>12}  {total_markers:>8}")
        print(f"\n  -> {os.path.join(args.out_dir, 'manifest.json')}")
        print(f"\n  Unity picks up segments automatically from {args.out_dir}/")
        print(f"  (reads manifest.json, stitches audio back-to-back with")
        print(f"   leading/trailing silence trimmed per word timestamps).")
    print()


if __name__ == "__main__":
    main()
