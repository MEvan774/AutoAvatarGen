using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using MugsTech.Stage;
using MugsTech.Style;
using MugsTech.Tts;
using TMPro;
using UnityEditor;
using UnityEngine;

/// <summary>
/// ",Cut" written on one card, picture or overlay tag (MugsTech.Style.TagCut):
/// that tag is shown the way a Video style without motion shows it, and
/// nothing else changes.
///
/// The Cut_* checks hold the four promises the keyword makes: it is the tag's
/// LAST word and is never spoken (both stampers keep it, last); a tag without
/// it parses exactly as before (the parsers see the very text they always
/// saw); Update Tags Only keeps it; and a cut card takes the same paths a
/// style without card motion takes, while the card next to it still eases.
/// (The CutTags table is checked against elevenlabs_tts_processor.py too:
/// both stampers must give these stamps byte for byte.)
/// </summary>
public static partial class TtsPipelineSelfTests
{
    [MenuItem("MugsTech/Stage/Run Cut Self-Tests")]
    public static void RunCut()
    {
        var log = new Log();
        RunCutGroup(log);
        log.Report();
    }

    static void RunCutGroup(Log log)
    {
        Cut_TakeIsTheLastWord(log);
        Cut_TagsAreKnownStampedAndUnstamped(log);
        Cut_NeverSpokenNeverAnEmotion(log);
        Cut_CardsParseAsWithoutIt(log);
        Cut_OverlaysParseAsWithoutIt(log);
        Cut_TagOnlyKeepsTheKeyword(log);
        Cut_PictureRules(log);
        Cut_Engine_MediaParseAsWithoutIt(log);
        Cut_Engine_OneCardCutsTheNextEases(log);
        Cut_Engine_ControllerHandsTheCardItsCut(log);
        Cut_Engine_HandoverOverACutCard(log);
        Cut_Engine_MediaAndFullscreenCards(log);
    }

    // (as written, as stamped at T=1.234) — every family that takes the keyword.
    static readonly (string tag, string stamped)[] CutTags =
    {
        (@"{Headline:""Apple sued"",""The Verge"",4,Left,Cut}",
         @"{Headline:""Apple sued"",""The Verge"",T=1.234,D=4,Left,Cut}"),
        (@"{Headline:""Apple sued"",""The Verge"",Start,bigCenter,Cut}",
         @"{Headline:""Apple sued"",""The Verge"",T=1.234,D=0,bigCenter,Cut}"),
        (@"{Excerpt:""The whole passage"",""passage"",""Source"",5,Cut}",
         @"{Excerpt:""The whole passage"",""passage"",""Source"",T=1.234,D=5,Cut}"),
        (@"{Quote:""q"",""n"",""r"",5,Photo=jensen-huang,Right,Cut}",
         @"{Quote:""q"",""n"",""r"",T=1.234,D=5,Photo=jensen-huang,Right,Cut}"),
        (@"{Stat:""$3B"",""Services"",""a year"",5,Win,Right,Cut}",
         @"{Stat:""$3B"",""Services"",""a year"",T=1.234,D=5,Win,Right,Cut}"),
        (@"{Logo:apple,4,Right,Cut}",
         @"{Logo:apple,T=1.234,D=4,Right,Cut}"),
        (@"{BRoll:store,Start,Cut}",
         @"{BRoll:store,T=1.234,D=0,Cut}"),
        (@"{Compare:""$6B"",""Binance"",""$1.5B"",""Bybit"",""FBI"",6,Cut}",
         @"{Compare:""$6B"",""Binance"",""$1.5B"",""Bybit"",""FBI"",T=1.234,D=6,Cut}"),
        (@"{Versus:""Said"",""Free"",""Did"",""Paywall"",5,Arrow,Cut}",
         @"{Versus:""Said"",""Free"",""Did"",""Paywall"",T=1.234,D=5,Arrow,Cut}"),
        (@"{Versus:""Said"",""Free"",""Did"",""Paywall"",5,Cut}",
         @"{Versus:""Said"",""Free"",""Did"",""Paywall"",T=1.234,D=5,Cut}"),
        (@"{Document:""The passage"",""passage"",""Court"",Start,Filing,Left,Cut}",
         @"{Document:""The passage"",""passage"",""Court"",T=1.234,D=0,Filing,Left,Cut}"),
        (@"{Map:""Europe"",""FR+DE"",""Where"",""Source"",5,Cut}",
         @"{Map:""Europe"",""FR+DE"",""Where"",""Source"",T=1.234,D=5,Cut}"),
        (@"{Graph:""Users"",""A=1;B=2"",""Source"",Start,Bars,Cut}",
         @"{Graph:""Users"",""A=1;B=2"",""Source"",T=1.234,D=0,Bars,Cut}"),
        (@"{Facts:""Apple One"",""Price=$21.95 a month;Renews=until you cancel"",""apple.com"",Start,Right,Cut}",
         @"{Facts:""Apple One"",""Price=$21.95 a month;Renews=until you cancel"",""apple.com"",T=1.234,D=0,Right,Cut}"),
        (@"{Facts:End,Cut}",
         @"{Facts:End,T=1.234,Cut}"),
        (@"{Timeline:""2019"",""First move"",Wide,Cut}",
         @"{Timeline:""2019"",""First move"",T=1.234,D=0,Wide,Cut}"),
        (@"{Timeline:""2020"",""Second move"",Cut}",
         @"{Timeline:""2020"",""Second move"",T=1.234,D=0,Cut}"),
        (@"{Timeline:Span,""Two weeks"",Cut}",
         @"{Timeline:Span,""Two weeks"",T=1.234,Cut}"),
        (@"{Clipping:""Headline"",""Head"",""Source"",Cut}",
         @"{Clipping:""Headline"",""Head"",""Source"",T=1.234,Cut}"),
        (@"{Mark:""under false pretenses"",Cut}",
         @"{Mark:""under false pretenses"",T=1.234,Cut}"),
        (@"{BigMedia:Google,Cut}",
         @"{BigMedia:Google,T=1.234,D=0,Cut}"),
        (@"{BigMedia:Google+Brave,4,Cut}",
         @"{BigMedia:Google+Brave,T=1.234,D=4,Cut}"),
        (@"{BigMedia:Strike,Brave,Cut}",
         @"{BigMedia:Strike,Brave,T=1.234,Cut}"),
        (@"{BigMedia:Strike,Cut}",
         @"{BigMedia:Strike,Cut,T=1.234}"),
        (@"{BigText:HELLO,Cut}",
         @"{BigText:HELLO,T=1.234,D=0,Cut}"),
        (@"{BigText:ONE+TWO,4,Cut}",
         @"{BigText:ONE+TWO,T=1.234,D=4,Cut}"),
        (@"{BigText:End,Cut}",
         @"{BigText:End,T=1.234,D=0,Cut}"),
        (@"{BigImage:page,8,Scroll,Cut}",
         @"{BigImage:page,T=1.234,D=8,Scroll,Cut}"),
        (@"{BigImage:page,8,Push,Cut}",
         @"{BigImage:page,T=1.234,D=8,Push,Cut}"),
        (@"{Image:store,4,Cut}",
         @"{Image:store,T=1.234,D=4,Cut}"),
        (@"{Image:store,Cut}",
         @"{Image:store,T=1.234,D=0,Cut}"),
        (@"{Image:page,Start,Scroll,Right,Cut}",
         @"{Image:page,T=1.234,Start,Scroll,Right,Cut}"),
        (@"{Image:store,4,Push,Cut}",
         @"{Image:store,T=1.234,D=4,Push,Cut}"),
        (@"{Image:End,Cut}",
         @"{Image:End,T=1.234,D=0,Cut}"),
        (@"{Video:clip,Cut}",
         @"{Video:clip,T=1.234,D=0,Cut}"),
        (@"{Name:""Tim Cook"",""Apple CEO"",4,Cut}",
         @"{Name:""Tim Cook"",""Apple CEO"",T=1.234,D=4,Cut}"),
        (@"{Pop:""On their device."",Cut}",
         @"{Pop:""On their device."",T=1.234,Cut}"),
        (@"{Quote:End,Cut}",
         @"{Quote:End,T=1.234,Cut}"),
        (@"{Pop:End,Cut}",
         @"{Pop:End,T=1.234,Cut}"),
    };

    // ---- The rule ----------------------------------------------------------------------

    static void Cut_TakeIsTheLastWord(Log log)
    {
        const string plain = "{Stat:\"$3B\",\"Services\",\"a year\",T=2.000,D=5,Win,Right}One {Image:store,T=3.000,D=4}two {Position:Left,Cut,T=4.000}three.";
        TagCut.Taken none = TagCut.TakeCards(plain);
        log.IsTrue(ReferenceEquals(plain, none.Script) && none.CutAt.Count == 0, "cut: a script without the keyword goes through untouched (the very same string)");

        string s = "A {Stat:\"$3B\",\"Services\",\"a year\",T=2.000,D=5,Win,Right,Cut}b {Headline:\"h\",\"s\",T=3.000,D=4}c " +
                   "{BigText:LINE,T=4.000,D=0,Cut}d {Image:store,T=5.000,D=4,Cut}e {BigMedia:Strike,Cut}f.";
        TagCut.Taken cards = TagCut.TakeCards(s);
        log.AreEqual("A {Stat:\"$3B\",\"Services\",\"a year\",T=2.000,D=5,Win,Right}b {Headline:\"h\",\"s\",T=3.000,D=4}c " +
                     "{BigText:LINE,T=4.000,D=0}d {Image:store,T=5.000,D=4,Cut}e {BigMedia:Strike,Cut}f.", cards.Script,
            "cut: the card parser takes ,Cut off its own tags only (the image keeps it for the media parser; Strike,Cut is a logo called Cut)");
        log.AreEqual(2, cards.CutAt.Count, "cut: …two card tags had it");
        log.IsTrue(cards.IsCut(cards.Script.IndexOf("{Stat:", StringComparison.Ordinal)) &&
                   cards.IsCut(cards.Script.IndexOf("{BigText:", StringComparison.Ordinal)) &&
                   !cards.IsCut(cards.Script.IndexOf("{Headline:", StringComparison.Ordinal)),
            "cut: …remembered where each one starts in the script the parser reads");

        TagCut.Taken media = TagCut.TakeMedia(cards.Script);
        log.IsTrue(media.Script.Contains("{Image:store,T=5.000,D=4}e") && media.IsCut(media.Script.IndexOf("{Image:", StringComparison.Ordinal)),
            "cut: the media parser takes the image's");

        TagCut.Taken push = TagCut.TakeMedia("{Image:store,4,Push,Cut} {Video:clip,Cut}");
        log.AreEqual("{Image:store,4} {Video:clip}", push.Script, "cut: ,Push,Cut comes off whole");
        log.IsTrue(push.KeepsMotion(0) && push.IsCut(0) && !push.KeepsMotion(push.Script.IndexOf("{Video:", StringComparison.Ordinal)),
            "cut: …and is remembered as ,Push,Cut");

        TagCut.Taken stray = TagCut.TakeCards("{Stat:\"a\",\"b\",\"c\",5,Push,Cut}");
        log.IsTrue(stray.Script == "{Stat:\"a\",\"b\",\"c\",5}" && stray.IsCut(0) && !stray.KeepsMotion(0) && stray.Warnings.Count == 1,
            "cut: ,Push on a card that has no motion to keep is taken off and warned about");

        // Not last: not the keyword (the tag stays as written — the parser then sees a malformed tag, as before).
        TagCut.Taken middle = TagCut.TakeMedia("{Image:store,Cut,4}");
        log.IsTrue(middle.CutAt.Count == 0 && middle.Script == "{Image:store,Cut,4}", "cut: ,Cut anywhere but last is not the keyword");

        // Quoted card text may hold anything, even across lines.
        string multi = "{Quote:\"line one, Cut}\nline two\",\"n\",\"r\",5,Cut}";
        TagCut.Taken q = TagCut.TakeCards(multi);
        log.AreEqual("{Quote:\"line one, Cut}\nline two\",\"n\",\"r\",5}", q.Script, "cut: a quote over two lines (with \"Cut}\" in its text) loses only its last word");

        log.IsTrue(TagCut.SplitTail("Stat:\"a\",\"b\",\"c\",5,Right,Cut", out string bare, out string words) &&
                   bare == "Stat:\"a\",\"b\",\"c\",5,Right" && words == ",Cut", "cut: the stampers' split");
        log.IsTrue(!TagCut.SplitTail("Position:Left,Cut", out _, out _), "cut: …never touches {Position:…,Cut}");
        log.IsTrue(!TagCut.SplitTail("Zoom:In,Cut", out _, out _), "cut: …nor {Zoom:…,Cut}");
        log.IsTrue(!TagCut.SplitTail("Smirk,Cut", out _, out _), "cut: …nor an emotion's ,Cut");
        log.IsTrue(!TagCut.SplitTail("BigMedia:Strike,Cut", out _, out _), "cut: …nor {BigMedia:Strike,Cut} (a logo called Cut)");
    }

    // ---- The stampers ------------------------------------------------------------------

    static void Cut_TagsAreKnownStampedAndUnstamped(Log log)
    {
        foreach (var (tag, stamped) in CutTags)
        {
            log.IsTrue(TtsScriptProcessor.IsRecognisedMarker(tag), $"cut: {tag} is a known marker");

            string raw = "Some words " + tag + " and more words.";
            var (markers, clean) = TtsScriptProcessor.ExtractMarkers(raw);
            log.AreEqual(1, markers.Count, $"cut: {tag} is one marker");
            log.AreEqual("Some words and more words.", clean, $"cut: {tag} leaves nothing in the spoken text");
            if (markers.Count != 1) continue;

            var timed = new List<TtsScriptProcessor.TimedMarker>
            {
                new TtsScriptProcessor.TimedMarker { Marker = markers[0], TriggerTime = 1.234f },
            };
            string rebuilt = TtsScriptProcessor.RebuildTimedScript(raw, timed);
            log.AreEqual("Some words " + stamped + " and more words.", rebuilt, $"cut: {tag} is stamped with the keyword kept last");

            var times = new List<float>();
            string back = TagOnlyRetimer.Unstamp(rebuilt, times);
            log.AreEqual(raw, back, $"cut: Unstamp(Stamp({tag})) gives it back as written");
            log.IsTrue(times.Count == 1 && Mathf.Abs(times[0] - 1.234f) < 1e-4f, $"cut: {tag} gives its T= back");

            // The same tag without the keyword is stamped exactly as before, and the keyword only adds itself.
            if (TagCut.SplitTail(tag.Substring(1, tag.Length - 2), out string bare, out string words))
            {
                string rawBare = "Some words {" + bare + "} and more words.";
                var (bareMarkers, _) = TtsScriptProcessor.ExtractMarkers(rawBare);
                string bareStamped = TtsScriptProcessor.RebuildTimedScript(rawBare, new List<TtsScriptProcessor.TimedMarker>
                {
                    new TtsScriptProcessor.TimedMarker { Marker = bareMarkers[0], TriggerTime = 1.234f },
                });
                string expected = bareStamped.Replace(" and more words.", "");
                expected = expected.Substring(0, expected.Length - 1) + words + "}";
                log.AreEqual("Some words " + stamped, expected, $"cut: {tag} = the tag without it, stamped as before, + \"{words}\"");
            }
        }

        // A card whose text runs over two lines is still stripped whole (the
        // one-line catch-all could not take it).
        string twoLines = "Before {Quote:\"We believe\ntransparency\",\"Sarah Mitchell\",\"VP\",5,Right,Cut} after.";
        var (m2, clean2) = TtsScriptProcessor.ExtractMarkers(twoLines);
        log.IsTrue(m2.Count == 1 && clean2 == "Before after." && TtsScriptProcessor.IsRecognisedMarker(m2[0].Text),
            "cut: a two-line quote with ,Cut is one known marker and nothing of it is spoken");
    }

    static void Cut_NeverSpokenNeverAnEmotion(Log log)
    {
        foreach (var (tag, stamped) in CutTags)
        {
            var m = HybridAvatarSystem.EmotionTagRegex.Match(stamped);
            log.IsTrue(!m.Success || m.Length != stamped.Length, $"cut: {stamped} is not an emotion");
            var m2 = HybridAvatarSystem.EmotionTagRegex.Match(tag);
            log.IsTrue(!m2.Success || m2.Length != tag.Length, $"cut: {tag} is not an emotion");
        }

        // The old ,Cut words are untouched by the new code: same marker, same stamp.
        foreach (var (tag, stamped) in new[]
        {
            (@"{Position:Center,Cut}", @"{Position:Center,Cut,T=1.234}"),
            (@"{Zoom:In,Cut,D=3}", @"{Zoom:In,Cut,D=3,T=1.234}"),
            (@"{SmugLookingAtViewer,Cut}", @"{SmugLookingAtViewer,Cut,T=1.234}"),
        })
        {
            string raw = "Some words " + tag + " and more words.";
            var (markers, clean) = TtsScriptProcessor.ExtractMarkers(raw);
            string rebuilt = TtsScriptProcessor.RebuildTimedScript(raw, new List<TtsScriptProcessor.TimedMarker>
            {
                new TtsScriptProcessor.TimedMarker { Marker = markers[0], TriggerTime = 1.234f },
            });
            log.AreEqual("Some words " + stamped + " and more words.", rebuilt, $"cut: the old {tag} is stamped as it always was");
        }
    }

    // ---- The parsers -------------------------------------------------------------------

    // Every public field of two events, but the cut's own two.
    static string EventFields(object e, params string[] skip)
    {
        var parts = new List<string>();
        foreach (FieldInfo f in e.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public).OrderBy(f => f.Name))
        {
            if (skip.Contains(f.Name)) continue;
            object v = f.GetValue(e);
            parts.Add(f.Name + "=" + (v is Array a ? string.Join("|", a.Cast<object>()) : v is float x ? x.ToString("R") : v?.ToString() ?? "null"));
        }
        return string.Join("; ", parts);
    }

    static void Cut_CardsParseAsWithoutIt(Log log)
    {
        // Every card family, authored and stamped, without the keyword and with it.
        var bodies = new List<string>();
        foreach (var (tag, stamped) in CutTags)
        {
            if (tag.StartsWith("{Image:", StringComparison.Ordinal) || tag.StartsWith("{Video:", StringComparison.Ordinal) ||
                tag.StartsWith("{Name:", StringComparison.Ordinal) || tag.StartsWith("{Pop:", StringComparison.Ordinal)) continue;
            bodies.Add(tag);
            bodies.Add(stamped);
        }
        foreach (string withCut in bodies)
        {
            if (!TagCut.HasCut(withCut)) continue;   // {BigMedia:Strike,Cut}: a logo called Cut, both ways
            TagCut.SplitTail(withCut.Substring(1, withCut.Length - 2), out string bare, out string words);
            string without = "{" + bare + "}";

            var a = ContentZoneTagParser.ParseContentTags("Words " + without + " more words.", 30f);
            var b = ContentZoneTagParser.ParseContentTags("Words " + withCut + " more words.", 30f);
            log.AreEqual(a.Item1, b.Item1, $"cut: {withCut} leaves the same clean text as without it");
            log.AreEqual(a.Item2.Count, b.Item2.Count, $"cut: {withCut} gives as many events as without it ({a.Item2.Count})");
            // (A Span alone is dropped, with a warning, both ways: it only closes a Wide timeline.)
            log.IsTrue(a.Item2.Count > 0 || withCut.Contains(":End") || withCut.Contains("Span"), $"cut: {without} is an event at all");
            for (int i = 0; i < Math.Min(a.Item2.Count, b.Item2.Count); i++)
            {
                log.AreEqual(EventFields(a.Item2[i], "cut", "keepsMotion"), EventFields(b.Item2[i], "cut", "keepsMotion"),
                    $"cut: {withCut} — the event is field for field the one without it");
                log.IsTrue(!a.Item2[i].cut && !a.Item2[i].keepsMotion, $"cut: {without} is not a cut");
                log.IsTrue(b.Item2[i].cut, $"cut: {withCut} is a cut");
                log.AreEqual(words.Contains("Push") && b.Item2[i].cardType == ContentCardType.BigImage, b.Item2[i].keepsMotion,
                    $"cut: {withCut} keeps its motion only when written ,Push,Cut on a BigImage");
            }
        }

        // A whole script: only the tags written with the keyword are cuts.
        var mixed = ContentZoneTagParser.ParseContentTags(
            "{Headline:\"A\",\"B\",T=1.000,D=3}One {BigText:LINE,T=2.000,D=0,Cut}two {BigText:NEXT,T=3.000,D=0}three {BigText:End,T=4.000,D=0}" +
            "{Stat:\"1\",\"2\",\"3\",T=5.000,D=4,Right,Cut}four.", 30f);
        log.AreEqual("False,True,False,False,True", string.Join(",", mixed.Item2.Select(e => e.cut.ToString())),
            "cut: in a mixed script exactly the two tags written with ,Cut are cuts");
    }

    static void Cut_OverlaysParseAsWithoutIt(Log log)
    {
        string names = "A {Name:\"Tim Cook\",\"Apple CEO\",T=1.000,D=4,Cut} b {Name:\"Jeff\",\"Role\",T=6.000,D=0} c {Name:End,T=9.000} d";
        string namesPlain = names.Replace(",Cut}", "}");
        var n = StageTags.ParseNames(names, 30f);
        var np = StageTags.ParseNames(namesPlain, 30f);
        log.AreEqual(np.Script, n.Script, "cut: {Name:…,Cut} leaves the same script");
        log.AreEqual(np.Markers.Count, n.Markers.Count, "cut: …as many Name markers");
        for (int i = 0; i < Math.Min(n.Markers.Count, np.Markers.Count); i++)
            log.AreEqual(EventFields(np.Markers[i], "Cut"), EventFields(n.Markers[i], "Cut"), $"cut: Name marker {i + 1} is the one without it");
        log.IsTrue(n.Markers[0].Cut && !n.Markers[1].Cut && !np.Markers[0].Cut, "cut: only the label written with ,Cut is a cut");
        log.AreEqual(0, n.Warnings.Count, "cut: …and nothing is warned about");

        string pops = "{Pop:\"First.\",T=1.000,Cut}First. {Pop:\"Second.\",T=2.000}Second. {Pop:End,T=3.000}";
        var p = StageTags.ParsePops(pops, 30f);
        var pp = StageTags.ParsePops(pops.Replace(",Cut}", "}"), 30f);
        log.AreEqual(pp.Script, p.Script, "cut: {Pop:…,Cut} leaves the same script");
        for (int i = 0; i < Math.Min(p.Markers.Count, pp.Markers.Count); i++)
            log.AreEqual(EventFields(pp.Markers[i], "Cut"), EventFields(p.Markers[i], "Cut"), $"cut: Pop marker {i + 1} is the one without it");
        log.IsTrue(p.Markers.Count == 3 && p.Markers[0].Cut && !p.Markers[1].Cut, "cut: the run's first phrase is the cut one");
    }

    // ---- Update Tags Only --------------------------------------------------------------

    static void Cut_TagOnlyKeepsTheKeyword(Log log)
    {
        const string original =
            "## THE GIFT\n" +
            "{Position:Center}\n" +
            "The button lives on their device. Three outlets reported it. One of them called it a gift.\n" +
            "{Zoom:In}\n" +
            "First. Call the trial a gift. Second. Rush past the bill. On their device.\n";
        var gen = TagGeneration(original, keepCues: false);

        string edited =
            "## THE GIFT\n" +
            "{Position:Off,Cut}\n" +
            "{Image:store,Start,Cut}\n" +
            "The button lives on their device. {Image:End}{Position:Right,Cut}" +
            "{Stat:\"3\",\"outlets\",\"press\",4,Left,Cut}Three outlets reported it. " +
            "{BigText:A GIFT,Cut}One of them called it a gift.\n" +
            "{BigText:End}\n" +
            "{Versus:\"Said\",\"A gift\",\"Did\",\"A bill\",5,Cut}\n" +
            "First. Call the trial a gift. {Image:page,4,Push,Cut}Second. Rush past the bill. {Pop:\"On their device.\",Cut}On their device.\n" +
            "{Pop:End}\n";

        var r = TagOnlyRetimer.Retime(edited, gen);
        log.IsTrue(r.Success, $"cut tag-only: a script given ,Cut on its tags is accepted ({r.Error})");
        if (!r.Success) return;
        log.AreEqual(0, r.Warnings.FindAll(w => w.Contains("isn't a tag") || w.Contains("unrecognised") || w.Contains("not recognised")).Count,
            "cut tag-only: none of them is reported as unrecognised");
        string timed = r.Sections[0].TimedScript;
        foreach (string needle in new[] { ",Start,Cut}", "{Image:End,T=", ",D=4,Left,Cut}", "{BigText:A GIFT,T=", ",D=0,Cut}",
                                          "\"A bill\",T=", ",D=5,Cut}", ",D=4,Push,Cut}", "{Pop:\"On their device.\",T=", "{Position:Off,Cut,T=" })
            log.IsTrue(timed.Contains(needle), $"cut tag-only: the rebuilt _timed.txt carries {needle}…");

        string roundTrip = TagOnlyRetimer.Unstamp(timed, null);
        log.AreEqual(TtsScriptProcessor.SplitIntoSegments(edited)[0].Raw, roundTrip, "cut tag-only: and un-stamps back to the edited script, keywords and all");

        var gen2 = new List<TagOnlyRetimer.Section>();
        for (int i = 0; i < gen.Count; i++)
            gen2.Add(new TagOnlyRetimer.Section
            {
                Slug = gen[i].Slug, Name = gen[i].Name, TimedScript = r.Sections[i].TimedScript, Spoken = gen[i].Spoken,
                StageDirectionsVoiced = gen[i].StageDirectionsVoiced, TimeAt = gen[i].TimeAt, Approximate = gen[i].Approximate,
            });
        var again = TagOnlyRetimer.Retime(edited, gen2);
        log.IsTrue(again.Success && again.ChangedCount == 0, "cut tag-only: applying it twice rewrites nothing the second time");

        // Taking the keyword off again is a tag-only edit too.
        var back = TagOnlyRetimer.Retime(edited.Replace(",Push,Cut}", "}").Replace(",Cut}", "}"), gen2);
        log.IsTrue(back.Success && !back.Sections[0].TimedScript.Contains(",Cut"),
            "cut tag-only: removing the keyword again is a tag-only edit too, and leaves none behind");
    }

    // ---- The picture's three questions -------------------------------------------------

    static void Cut_PictureRules(Log log)
    {
        VideoStyleProfile c = VideoStyle.Classic, h = VideoStyle.HandDrawn;
        foreach (bool run in new[] { false, true })
        {
            log.AreEqual(run || !c.MediaAnimates, TagCut.MediaEntersOnCut(run, false, c), $"picture: Classic without ,Cut enters as it did (run={run})");
            log.AreEqual(true, TagCut.MediaEntersOnCut(run, false, h), $"picture: Hand-drawn without ,Cut enters on a cut (run={run})");
        }
        log.IsTrue(TagCut.MediaEntersOnCut(false, true, c), "picture: Classic with ,Cut is there on its frame");
        log.AreEqual(c.MediaPushesIn, TagCut.PicturePushesIn(false, false, c), "picture: Classic without ,Cut pushes in as it did");
        log.AreEqual(c.ScrollsInSteps, TagCut.PageScrollsInSteps(false, false, c), "picture: Classic without ,Cut scrolls as it did");
        log.IsTrue(!TagCut.PicturePushesIn(true, false, c), "picture: Classic ,Cut holds still (no push-in, as Hand-drawn)");
        log.IsTrue(TagCut.PageScrollsInSteps(true, false, c), "picture: Classic ,Cut goes down a page in page-down jumps (as Hand-drawn)");
        log.IsTrue(TagCut.PicturePushesIn(true, true, c), "picture: Classic ,Push,Cut keeps Classic's push-in");
        log.IsTrue(!TagCut.PageScrollsInSteps(true, true, c), "picture: Classic ,Push,Cut keeps Classic's smooth scroll");
        foreach (bool cut in new[] { false, true })
            foreach (bool keep in new[] { false, true })
            {
                log.AreEqual(h.MediaPushesIn, TagCut.PicturePushesIn(cut, keep, h), $"picture: Hand-drawn's push-in is Hand-drawn's (cut={cut}, push={keep})");
                log.AreEqual(h.ScrollsInSteps, TagCut.PageScrollsInSteps(cut, keep, h), $"picture: Hand-drawn's scroll is Hand-drawn's (cut={cut}, push={keep})");
            }
    }

    // ---- Engine ------------------------------------------------------------------------

    // In edit mode Object.Destroy only logs "Destroy may not be called from edit
    // mode" (the controller's hide path is written for play mode, where the card
    // goes at the frame's end). Swallow exactly that line; let the rest through.
    sealed class EditModeDestroyFilter : ILogHandler
    {
        readonly ILogHandler inner;
        public EditModeDestroyFilter(ILogHandler inner) { this.inner = inner; }
        public void LogFormat(LogType logType, UnityEngine.Object context, string format, params object[] args)
        {
            string msg = args != null && args.Length > 0 ? string.Format(format, args) : format;
            if (logType == LogType.Error && msg.Contains("Destroy may not be called from edit mode")) return;
            inner?.LogFormat(logType, context, format, args);
        }
        public void LogException(Exception exception, UnityEngine.Object context) => inner?.LogException(exception, context);
    }

    static void QuietEditModeDestroy(Action body)
    {
        ILogHandler before = Debug.unityLogger.logHandler;
        Debug.unityLogger.logHandler = new EditModeDestroyFilter(before);
        try { body(); }
        finally { Debug.unityLogger.logHandler = before; }
    }

    static void Cut_Engine_MediaParseAsWithoutIt(Log log)
    {
        StageRig rig = BuildStageRig();
        try
        {
            const string withCut =
                "{Image:store,T=1.000,D=4,Cut}a {Image:page,T=6.000,Start,Scroll,Right,Cut}b {Image:End,T=9.000,D=0,Cut}c " +
                "{Video:clip,T=10.000,D=0,Cut}d {Image:shot,T=15.000,D=4,Push,Cut}e {Video:other,T=20.000,D=0}f";
            string without = withCut.Replace(",Push,Cut}", "}").Replace(",Cut}", "}");
            object pa = rig.Call("ParseMediaMarkers", without, 40f);
            object pb = rig.Call("ParseMediaMarkers", withCut, 40f);
            var a = (List<MediaMarkerData>)pa.GetType().GetField("Item2").GetValue(pa);
            var b = (List<MediaMarkerData>)pb.GetType().GetField("Item2").GetValue(pb);
            log.AreEqual((string)pa.GetType().GetField("Item1").GetValue(pa), (string)pb.GetType().GetField("Item1").GetValue(pb),
                "cut media: the clean text is the one without the keyword");
            log.AreEqual(6, b.Count, "cut media: six markers");
            for (int i = 0; i < Math.Min(a.Count, b.Count); i++)
                log.AreEqual(EventFields(a[i], "cut", "keepsMotion"), EventFields(b[i], "cut", "keepsMotion"), $"cut media: marker {i + 1} is field for field the one without it");
            log.IsTrue(b.Count == 6 && b[0].cut && b[1].cut && !b[2].cut && b[3].cut && b[4].cut && !b[5].cut,
                "cut media: the image, the held page, the clip and the pushed shot are cuts; an End is not (media always leaves on a cut)");
            log.IsTrue(b.Count == 6 && !b[0].keepsMotion && b[4].keepsMotion, "cut media: only ,Push,Cut keeps its motion");
            log.IsTrue(a.TrueForAll(m => !m.cut && !m.keepsMotion), "cut media: without the keyword nothing is a cut");
        }
        finally { UnityEngine.Object.DestroyImmediate(rig.Root); }
    }

    // In Classic, a card given its tag's ,Cut is whole on its frame and gone on
    // the frame it ends; the same card without it still eases (and a Hand-drawn
    // card without it still cuts — the style's answer, untouched).
    static void Cut_Engine_OneCardCutsTheNextEases(Log log)
    {
        using (VideoStyle.Scoped(VideoStyle.Classic))
        {
            var vf = new[] { "What they said", "Free forever", "What they did", "Paywall in March" };
            ContentCardEvent Evt() => new ContentCardEvent { cardType = ContentCardType.Versus, fields = vf, primaryText = vf[1] };

            var cut = BuildCard<VersusCard>(out GameObject cutRoot);
            try
            {
                ((RectTransform)cut.transform.parent).sizeDelta = new Vector2(1920f, 1080f);
                cut.SetCut(true);
                cut.Initialize(Evt(), null);
                cut.Show();
                log.IsTrue(cut.IsCut, "cut card: a Versus told its ,Cut knows it");
                log.AreEqual(1f, cut.PanelAlpha(0), "cut card: Classic Versus ,Cut — the left panel is there on the first frame");
                log.AreEqual(1f, cut.PanelAlpha(1), "cut card: …the right panel too (no stagger)");
                log.AreEqual(1f, cut.BadgeAlpha, "cut card: …the sign too");
                log.Near(1f, cut.Badge.localScale.x, 1e-4f, "cut card: …at its own size (no stamp)");
                // (No Advance yet: a card made by the tracker is drawn once before its first Update —
                // on the first take of step 1 that frame had the panels without the dim.)
                log.Near(cut.Dim.Peak, cut.DimAlpha, 1e-4f, "cut card: …and its dim is up on that frame, before its first Update");
                bool done = false;
                cut.OnHideComplete = () => done = true;
                cut.Hide(fast: false);
                log.IsTrue(done && cut.GetComponent<CanvasGroup>().alpha == 0f, "cut card: a Hide is over before it returns (gone on the frame it ends)");
            }
            finally { UnityEngine.Object.DestroyImmediate(cutRoot); }

            var eased = BuildCard<VersusCard>(out GameObject easedRoot);
            try
            {
                ((RectTransform)eased.transform.parent).sizeDelta = new Vector2(1920f, 1080f);
                eased.SetCut(false);
                eased.Initialize(Evt(), null);
                eased.Show();
                eased.Advance(0f);
                log.IsTrue(!eased.IsCut && eased.PanelAlpha(1) < 1f, "cut card: the same Versus without ,Cut still eases in Classic (its right panel is not in yet)");
                log.IsTrue(eased.DimAlpha < eased.Dim.Peak - 1e-3f, "cut card: …and its dim fades in");
                bool done = false;
                eased.OnHideComplete = () => done = true;
                eased.Hide(fast: false);
                log.IsTrue(!done && eased.GetComponent<CanvasGroup>().alpha > 0f, "cut card: …and fades out (its Hide is not over on the frame it starts)");
            }
            finally { UnityEngine.Object.DestroyImmediate(easedRoot); }

            var big = BuildCard<BigTextCard>(out GameObject bigRoot);
            try
            {
                ((RectTransform)big.transform.parent).sizeDelta = new Vector2(1920f, 1080f);
                big.SetCut(true);
                big.Initialize(new ContentCardEvent { cardType = ContentCardType.BigText, primaryText = "ONE+TWO+THREE", duration = 4f }, null);
                big.Show();
                Transform lines = big.transform.Find("Lines");
                int active = 0;
                bool whole = true;
                for (int i = 0; i < lines.childCount; i++)
                {
                    Transform line = lines.GetChild(i);
                    if (!line.gameObject.activeSelf) continue;
                    active++;
                    CanvasGroup g = line.GetComponent<CanvasGroup>();
                    whole &= Mathf.Abs(line.localScale.x - 1f) < 1e-4f && (g == null || g.alpha >= 0.999f);
                }
                log.IsTrue(active == 3 && whole, "cut card: Classic BigText ,Cut — all three lines at their size on the first frame");
                log.Near(big.Dim.Peak, big.DimAlpha, 1e-4f, "cut card: …its dim is up on that frame, before its first Update");
            }
            finally { UnityEngine.Object.DestroyImmediate(bigRoot); }
        }

        using (VideoStyle.Scoped(VideoStyle.HandDrawn))
        {
            var hd = BuildCard<CompareCard>(out GameObject hdRoot);
            try
            {
                var fields = new[] { "$6B+", "Binance, 2026", "$1.5B", "Bybit, 2025", "FBI; TRM Labs" };
                hd.SetCut(false);
                hd.Initialize(new ContentCardEvent { cardType = ContentCardType.Compare, fields = fields, primaryText = fields[0] }, null);
                hd.Show();
                log.Near(1f, hd.ValueText(1).color.a, 1e-4f, "cut card: in Hand-drawn a card without ,Cut is still whole on its frame (the style's answer)");
            }
            finally { UnityEngine.Object.DestroyImmediate(hdRoot); }
        }
    }

    // The controller hands each card its tag's cut; a cut card leaving lets
    // the next one in on the same frame, an eased one still fades first.
    static void Cut_Engine_ControllerHandsTheCardItsCut(Log log)
    {
        TMP_FontAsset savedFont = VisualsRuntimeApplier.CardFontOverride;
        VisualsRuntimeApplier.CardFontOverride = null;
        ContentZoneController cz = BuildStageZone(out GameObject zoneRoot, out RectTransform sideZone);
        try
        {
            using (VideoStyle.Scoped(VideoStyle.Classic))
            {
                ContentCardEvent a = StatEvent("40%", 1f, null, 4f);
                a.cut = true;
                ContentCardEvent b = StatEvent("60%", 2f, null, 4f);
                cz.SetTimeline(new List<ContentCardEvent> { a, b }, null);

                cz.ShowCard(a);
                ContentCard first = cz.ActiveCard;
                log.IsTrue(first != null && first.IsCut, "cut zone: the Stat written ,Cut is shown as a cut card");
                log.AreEqual(1f, first != null ? first.GetComponent<CanvasGroup>().alpha : 0f, "cut zone: …opaque on the frame it opens");
                cz.ShowCard(b);
                log.IsTrue(cz.ActiveCard == first, "cut zone: the next Stat waits behind it (when nothing changes)");
                QuietEditModeDestroy(() => cz.HideCurrentCard());   // (in play mode the card is destroyed at the frame's end)
                ContentCard second = cz.ActiveCard;
                log.IsTrue(second != null && second != first && !second.IsCut, "cut zone: the cut card goes and the next card is up on that same frame");
                log.IsTrue(second != null && second.GetComponent<CanvasGroup>().alpha < 1f, "cut zone: …and the next one (no ,Cut) eases in as it always did");

                cz.HideCurrentCard();
                log.IsTrue(cz.ActiveCard == second && second.IsHiding, "cut zone: the eased card fades out as it always did");
            }
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(zoneRoot);
            VisualsRuntimeApplier.CardFontOverride = savedFont;
        }
    }

    // {Position:…,Over} in front of a card written ,Cut: when that card goes
    // on its cut, the dim under him and his top layer go on the same frame.
    static void Cut_Engine_HandoverOverACutCard(Log log)
    {
        TMP_FontAsset savedFont = VisualsRuntimeApplier.CardFontOverride;
        VisualsRuntimeApplier.CardFontOverride = null;
        StageRig rig = BuildStageRig();
        ContentZoneController cz = BuildStageZone(out GameObject zoneRoot, out RectTransform sideZone);
        try
        {
            using (VideoStyle.Scoped(VideoStyle.Classic))
            {
                cz.mediaPresentationSystem = rig.Mps;
                rig.Mps.contentZoneController = cz;
                rig.Mps.mediaCanvas = zoneRoot.GetComponent<Canvas>();
                rig.Call("MoveToPosition", CharacterPosition.Off, (bool?)true);

                foreach (bool cutCard in new[] { true, false })
                {
                    var vs = new ContentCardEvent
                    {
                        cardType = ContentCardType.Versus, triggerTime = 2f, duration = 0f, cut = cutCard,
                        fields = new[] { "Apple's rule for apps", "Removed.", "Apple's own stores", "A 40% target" },
                        primaryText = "Removed.", secondaryText = "A 40% target",
                    };
                    cz.ShowCard(vs);
                    rig.Call("MoveToPositionOver", CharacterPosition.Center, (bool?)true);
                    log.IsTrue(rig.Mps.IsHandover && rig.Mps.HandoverDimSheet != null && rig.Mps.HandoverDimSheet.Target == 1f,
                        $"cut handover: he is in front of the Versus{(cutCard ? ",Cut" : "")} and it dims");
                    rig.Mps.HandoverDimSheet.Step(1f);
                    ContentCard under = cz.ActiveCard;

                    QuietEditModeDestroy(() => cz.ShowCard(new ContentCardEvent { cardType = ContentCardType.Versus, triggerTime = 9f, dismissesCard = true }));
                    if (cutCard)
                        log.IsTrue(!rig.Mps.HandoverDimSheet.IsShowing,
                            "cut handover: its End — the dim goes with the cut card, before the next Update (on the first take it lagged a frame)");
                    rig.Call("StepHandover");
                    if (cutCard)
                    {
                        log.IsTrue(!rig.Mps.HandoverDimSheet.IsShowing, "cut handover: its End — the cut card and the dim go on the same frame");
                        if (under != null) UnityEngine.Object.DestroyImmediate(under.gameObject);   // (the frame's end, in play mode)
                        rig.Call("StepHandover");
                        log.IsTrue(!rig.Mps.IsHandover && rig.Mps.PresenterOrderNow == null,
                            "cut handover: …and he is back on his own layer at once (no fading sheet over a picture already gone)");
                    }
                    else
                    {
                        log.IsTrue(rig.Mps.HandoverDimSheet.IsShowing && rig.Mps.IsHandover, "cut handover: an eased card under him is still there (fading), and so is the dim");
                        cz.ClearForTransition();
                        rig.Call("StepHandover");
                        rig.Mps.HandoverDimSheet.Step(1f);
                        rig.Call("StepHandover");
                    }
                    rig.Call("FinishHandover", "(test reset)", true);
                    cz.ClearForTransition();
                    rig.Set("currentPosition", CharacterPosition.Center);
                    rig.Call("MoveToPosition", CharacterPosition.Off, (bool?)true);
                }
            }
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(zoneRoot);
            UnityEngine.Object.DestroyImmediate(rig.Root);
            VisualsRuntimeApplier.CardFontOverride = savedFont;
        }
    }

    // ---- The media cards and the fullscreen ones, in and out --------------------------

    // One card to try: how it opens, and what a later item of its run adds on
    // its own word (null when it has no run).
    sealed class CutCase
    {
        public string What;
        public Func<ContentCard> Build;                        // made in a 1920×1080 zone, not yet told its cut
        public Action<ContentCard> Prepare;                    // what the controller sets before Initialize
        public ContentCardEvent Event;
        public Action<ContentCard> Later;                      // a later item of the run, on its word
    }

    static IEnumerable<CutCase> MediaAndFullscreenCases()
    {
        ContentCard Make<T>() where T : ContentCard
        {
            T card = BuildCard<T>(out GameObject _);   // (its root is card.transform.root)
            ((RectTransform)card.transform.parent).sizeDelta = new Vector2(1920f, 1080f);
            return card;
        }
        var timeline = new List<(string date, string evt)> { ("Oct. 25", "Rossmann's first video"), ("Early Nov.", "Apple removes the target") };

        yield return new CutCase
        {
            What = "{BigMedia:a+b,4,Cut} (a timed row)",
            Build = Make<BigMediaCard>,
            Event = new ContentCardEvent { cardType = ContentCardType.BigMedia, primaryText = "SelfTestA+SelfTestB", duration = 4f },
        };
        yield return new CutCase
        {
            What = "{BigMedia:a,Cut} … (a logo run, a later logo and a strike)",
            Build = Make<BigMediaCard>,
            Prepare = c => ((BigMediaCard)c).AnticipatedCount = 3,
            Event = new ContentCardEvent { cardType = ContentCardType.BigMedia, primaryText = "SelfTestA", duration = 0f },
            Later = c => { var m = (BigMediaCard)c; m.AppendLogo("SelfTestB"); m.AppendLogo("SelfTestC"); m.Strike("SelfTestA"); },
        };
        yield return new CutCase
        {
            What = "{BigImage:name,4,Cut}",
            Build = Make<BigImageCard>,
            Event = new ContentCardEvent { cardType = ContentCardType.BigImage, primaryText = "SelfTestNoSuchImage", duration = 4f },
        };
        yield return new CutCase
        {
            What = "{Headline:…,bigCenter,Cut}",
            Build = Make<BigCenterCard>,
            Event = new ContentCardEvent { cardType = ContentCardType.BigCenter, primaryText = "Apple quietly drops the target", secondaryText = "MacRumors", duration = 4f },
        };
        yield return new CutCase
        {
            What = "{Clipping:…,Cut} (and a second sheet)",
            Build = Make<ClippingCard>,
            Event = new ContentCardEvent { cardType = ContentCardType.Clipping, primaryText = "Markets React Sharply", secondaryText = "React Sharply", tertiaryText = "Reuters" },
            Later = c => ((ClippingCard)c).AppendSheet("Apple Quietly Drops The Target", "Drops The Target", "MacRumors"),
        };
        yield return new CutCase
        {
            What = "{Graph:…,Bars,Cut}",
            Build = Make<GraphCard>,
            Event = new ContentCardEvent
            {
                cardType = ContentCardType.Graph, fields = new[] { "Apple Services", "Last quarter=31.6;A year earlier=28.75", "Apple quarterly results" },
                graphKind = GraphKind.Bars, primaryText = "Apple Services",
            },
        };
        yield return new CutCase
        {
            What = "{Timeline:…,Wide,Cut} (and its next node)",
            Build = Make<TimelineWideCard>,
            Prepare = c => ((TimelineWideCard)c).AnticipatedNodes = new List<(string date, string evt)>(timeline),
            Event = new ContentCardEvent { cardType = ContentCardType.TimelineWide, primaryText = timeline[0].date, secondaryText = timeline[0].evt },
            Later = c => ((TimelineWideCard)c).AppendNode(timeline[1].date, timeline[1].evt),
        };
    }

    // Every media card and every fullscreen card, written ,Cut, in Classic:
    // the frame it is made on is already its last — nothing left to slide,
    // fade, pop, count or draw, a later item of its run lands whole on its
    // word, and nothing floats — and it is gone on the frame it ends. The same
    // card without the keyword still eases in and fades out.
    static void Cut_Engine_MediaAndFullscreenCards(Log log)
    {
        TMP_FontAsset savedFont = VisualsRuntimeApplier.CardFontOverride;
        VisualsRuntimeApplier.CardFontOverride = null;
        MethodInfo Advance(ContentCard c) => c.GetType().GetMethod("Advance", BindingFlags.Instance | BindingFlags.Public, null, new[] { typeof(float) }, null);
        void Step(ContentCard c, int frames)
        {
            MethodInfo adv = Advance(c);
            for (int f = 0; f < frames && adv != null; f++) adv.Invoke(c, new object[] { 1f / 30f });
        }
        try
        {
            using (VideoStyle.Scoped(VideoStyle.Classic))
            {
                foreach (CutCase k in MediaAndFullscreenCases())
                {
                    foreach (bool cut in new[] { true, false })
                    {
                        ContentCard card = k.Build();
                        GameObject root = card.transform.root.gameObject;
                        try
                        {
                            card.SetCut(cut);
                            k.Prepare?.Invoke(card);
                            ContentCard opened = card;
                            WarningsFrom(() => opened.Initialize(k.Event, null));   // (the BigImage's missing file is an expected warning)
                            card.Show();
                            if (k.Later != null)
                            {
                                Step(card, 15);   // half a second on, the run's next item on its word
                                WarningsFrom(() => k.Later(opened));
                            }
                            List<(string path, float v)> first = CardPose(card);
                            Step(card, 90);
                            DG.Tweening.DOTween.CompleteAll(true);
                            Step(card, 1);
                            List<(string path, float v)> later = CardPose(card);
                            string moved = FirstDifference(first, later);
                            string tag = cut ? k.What : k.What.Replace(",Cut}", "}");
                            if (cut)
                            {
                                log.IsTrue(moved == null, $"cut media/fullscreen: {tag} — its first frame is already its last" +
                                                          (moved != null ? $" (moved after it: {moved})" : ""));
                                log.AreEqual(1f, card.GetComponent<CanvasGroup>().alpha, $"cut media/fullscreen: {tag} — opaque on that frame");
                            }
                            else
                            {
                                log.IsTrue(moved != null, $"cut media/fullscreen: {tag} — without ,Cut it still eases in (its first frame is not its last)");
                            }

                            bool done = false;
                            card.OnHideComplete = () => done = true;
                            card.Hide(fast: false);
                            if (cut)
                                log.IsTrue(done && card.GetComponent<CanvasGroup>().alpha == 0f,
                                    $"cut media/fullscreen: {tag} — gone on the frame it ends (its Hide is over before it returns)");
                            else
                                log.IsTrue(!done, $"cut media/fullscreen: {tag} — without ,Cut it still eases out");
                        }
                        finally
                        {
                            DG.Tweening.DOTween.KillAll();
                            if (root != null) UnityEngine.Object.DestroyImmediate(root);
                        }
                    }
                }
            }
        }
        finally { VisualsRuntimeApplier.CardFontOverride = savedFont; }
    }

    // Everything a frame shows of a card: each object's place, size, scale,
    // turn and whether it is on; each group's alpha; each graphic's colour,
    // whether it is drawn, its fill and how many letters it shows.
    static List<(string path, float v)> CardPose(ContentCard card)
    {
        var pose = new List<(string, float)>();
        foreach (Transform t in card.GetComponentsInChildren<Transform>(true))
        {
            string p = t.name;
            for (Transform u = t.parent; u != null && u != card.transform.parent; u = u.parent) p = u.name + "/" + p;
            pose.Add((p + " on", t.gameObject.activeInHierarchy ? 1f : 0f));
            if (!t.gameObject.activeInHierarchy) continue;
            pose.Add((p + " x", t.localPosition.x));
            pose.Add((p + " y", t.localPosition.y));
            pose.Add((p + " scale x", t.localScale.x));
            pose.Add((p + " scale y", t.localScale.y));
            pose.Add((p + " turn", Mathf.DeltaAngle(0f, t.localEulerAngles.z)));
            if (t is RectTransform rt)
            {
                pose.Add((p + " width", rt.rect.width));
                pose.Add((p + " height", rt.rect.height));
            }
            if (t.TryGetComponent(out CanvasGroup g)) pose.Add((p + " alpha", g.alpha));
            if (t.TryGetComponent(out UnityEngine.UI.Graphic gr))
            {
                pose.Add((p + " drawn", gr.enabled ? 1f : 0f));
                pose.Add((p + " colour a", gr.color.a));
                pose.Add((p + " colour r", gr.color.r));
                pose.Add((p + " colour g", gr.color.g));
                pose.Add((p + " colour b", gr.color.b));
                if (gr is UnityEngine.UI.Image im) pose.Add((p + " fill", im.fillAmount));
                if (gr is TMP_Text tx) pose.Add((p + " letters", Mathf.Min(tx.maxVisibleCharacters, 100000)));
            }
        }
        return pose;
    }

    static string FirstDifference(List<(string path, float v)> a, List<(string path, float v)> b)
    {
        if (a.Count != b.Count) return $"{a.Count} values, then {b.Count}";
        for (int i = 0; i < a.Count; i++)
        {
            if (a[i].path != b[i].path) return $"{a[i].path} became {b[i].path}";
            if (Mathf.Abs(a[i].v - b[i].v) > 0.01f) return $"{a[i].path} {a[i].v:0.###} → {b[i].v:0.###}";
        }
        return null;
    }
}
