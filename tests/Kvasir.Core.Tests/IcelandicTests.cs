using System.Globalization;
using System.Text.Json;
using Kvasir.Core.Brief;
using Kvasir.Core.Model;
using Kvasir.Core.Publish;
using Kvasir.Core.Sharing;
using Kvasir.Core.Storage;
using Kvasir.Core.Text;
using Shouldly;

namespace Kvasir.Core.Tests;

/// <summary>
/// A brief has a language. Kvasir's own texts in every file and page made from it are in that
/// language; the requester's lines are never touched. English is what it always was.
/// </summary>
public sealed class IcelandicTests
{
    private readonly BriefEditor _editor = new(new ManualClock(TestData.Start));

    private static FeatureSession Icelandic()
    {
        var session = new RenderedFilesTests().FullSession();
        session.Language = "is";
        return session;
    }

    // ---- The texts themselves

    [Fact]
    public void English_needs_no_file_and_a_text_without_a_translation_still_reads()
    {
        var english = Texts.For(Language.English);
        var icelandic = Texts.For(Language.Icelandic);

        english["Open Questions"].ShouldBe("Open Questions");
        icelandic["Open Questions"].ShouldBe("Opnar spurningar");
        icelandic["A text nobody translated."].ShouldBe("A text nobody translated.");
        icelandic.Message(null).ShouldBe("");
        icelandic.Format("Drawing: {0}", "Leið pakkans").ShouldBe("Teikning: Leið pakkans");
        english.Format("{0} in {1} of {2} sections", 3, 2, 10).ShouldBe("3 in 2 of 10 sections");
    }

    [Theory]
    [InlineData(null, Language.English, "en")]
    [InlineData("", Language.English, "en")]
    [InlineData("en", Language.English, "en")]
    [InlineData("is", Language.Icelandic, "is")]
    [InlineData("IS", Language.Icelandic, "is")]
    [InlineData("de", Language.English, "en")]
    public void A_code_Kvasir_does_not_know_is_English(string? code, Language language, string kept)
    {
        Texts.LanguageOf(code).ShouldBe(language);
        Texts.For(code).Code.ShouldBe(kept);
        Texts.For(new CultureInfo("is-IS")).Language.ShouldBe(Language.Icelandic);
        Texts.For(CultureInfo.InvariantCulture).Language.ShouldBe(Language.English);
        Texts.IsCode("is").ShouldBeTrue();
        Texts.IsCode("IS").ShouldBeFalse();
        Texts.IsCode(null).ShouldBeFalse();
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(21, true)]
    [InlineData(101, true)]
    [InlineData(0, false)]
    [InlineData(2, false)]
    [InlineData(11, false)]
    [InlineData(111, false)]
    [InlineData(12, false)]
    public void Icelandic_counts_one_whenever_the_number_ends_in_one_but_not_in_eleven(int number, bool one)
    {
        const string One = "a Tester review of {0} acceptance criterion";
        const string Many = "a Tester review of {0} acceptance criteria";
        var icelandic = Texts.For(Language.Icelandic);

        icelandic.Count(number, One, Many).ShouldBe(icelandic.Format(one ? One : Many, number));
        Texts.For(Language.English).Count(number, One, Many).ShouldBe(string.Format(CultureInfo.InvariantCulture, number == 1 ? One : Many, number));
    }

    [Fact]
    public void A_word_with_two_meanings_is_kept_under_the_word_and_its_context()
    {
        Texts.For(Language.English).In("button", "Open").ShouldBe("Open");
        Texts.For(Language.Icelandic).In("a context nobody wrote", "Open").ShouldBe("Open");
    }

    // ---- What is written in the brief's language

    [Fact]
    public void An_Icelandic_brief_md_is_unchanged() =>
        RenderedFilesTests.Golden("brief-is.md", BriefMarkdownRenderer.Render(Icelandic()));

    [Fact]
    public void An_Icelandic_planning_page_is_unchanged() =>
        RenderedFilesTests.Golden("planning-page-is.md", PlanningPage.Build(ConfirmedBrief.From(Icelandic())).ToMarkdown());

    [Fact]
    public void An_Icelandic_developers_plan_is_unchanged()
    {
        var session = WithPlan(Icelandic());

        RenderedFilesTests.Golden("developer-plan-is.md", DeveloperPlan.Build(ConfirmedBrief.From(session)).ToMarkdown());
    }

    [Fact]
    public void The_readable_part_of_an_Icelandic_Kvasir_file_is_unchanged()
    {
        var sent = KvasirFileTests.Sent(WithPlan(Icelandic()));

        sent.Language.ShouldBe("is");
        RenderedFilesTests.Golden("kvasir-file-is.md", SentBriefDocument.Build(sent).ToMarkdown());
    }

    [Fact]
    public void An_Icelandic_page_is_unchanged()
    {
        var brief = ConfirmedBrief.From(WithPlan(Icelandic()));
        List<SentUpdate> updates =
        [
            new()
            {
                At = TestData.Start.AddDays(2),
                By = "Robin Developer",
                DorLevel = 2,
                Added = 1,
                Changed = 21,
                Removed = 1,
                Changes =
                [
                    new() { Kind = BriefChangeKind.Added, Part = "goals", Text = "Færri símtöl á afgreiðslustöðvar." },
                    new() { Kind = BriefChangeKind.Changed, Part = "acceptance", Text = "SMS og tölvupóstur.", Before = "Aðeins SMS." },
                    new() { Kind = BriefChangeKind.Removed, Part = "challenge-log", Text = "Daglegur notandi: Hver borgar?" },
                ],
            },
            new() { At = TestData.Start, By = "Dana Sender", DorLevel = 1, First = true },
        ];

        RenderedFilesTests.Golden("confluence-page-is.xml", ConfluencePageRenderer.Render(brief, "a1", updates, "KVASIR-BRIEF-BEGIN v3\nAAAA\nKVASIR-BRIEF-END"));
    }

    [Fact]
    public void No_sentence_of_Kvasirs_own_is_left_in_English_in_an_Icelandic_file()
    {
        var session = WithPlan(Icelandic());
        session.AddChallenge(Critics.Finance, "Hver borgar?", "Verslanirnar.", ChallengeOutcome.AcceptedConsequence);
        var brief = ConfirmedBrief.From(session);
        var outputs = new Dictionary<string, string>
        {
            ["brief.md"] = BriefMarkdownRenderer.Render(brief),
            ["planning-page.md"] = PlanningPage.Build(brief).ToMarkdown(),
            ["developer-plan.md"] = DeveloperPlan.Build(brief).ToMarkdown(),
            ["the Kvasir file"] = KvasirFileTests.Write(KvasirFileTests.Sent(session)),
            ["the page"] = ConfluencePageRenderer.Render(brief, "a1", [new() { At = TestData.Start, By = "Dana Sender", DorLevel = 1, First = true }], "KVASIR-BRIEF-BEGIN v3\nAAAA\nKVASIR-BRIEF-END"),
        };

        // Every text of three words or more that has an Icelandic form: if the English is in a
        // file, a place that writes it was not given the brief's language.
        var sentences = Texts.Files(typeof(Texts).Assembly)
            .SelectMany(file => file.Entries)
            .Where(entry => entry.Key != entry.Value && !entry.Key.Contains('{', StringComparison.Ordinal) && entry.Key.Split(' ').Length >= 3)
            .Select(entry => entry.Key)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        sentences.Count.ShouldBeGreaterThan(40);

        foreach (var (name, text) in outputs)
        {
            var english = sentences.Where(s => text.Contains(s, StringComparison.Ordinal)).ToList();
            english.ShouldBeEmpty($"{name} is in Icelandic but still says: {string.Join(" | ", english)}");
        }

        outputs["brief.md"].ShouldContain("## Vandamál og samhengi");
        outputs["brief.md"].ShouldContain("| Spurning | Hver gæti vitað það | Svar | Svarað þann |");
        outputs["brief.md"].ShouldContain("| Gagnrýnandi | Spurt um | Svar | Niðurstaða |");
        outputs["planning-page.md"].ShouldContain("| Gagnrýnandi | Spurt um | Svar | Niðurstaða |");
        outputs["brief.md"].ShouldContain("Fewer parcels go back to the carrier.", Case.Sensitive, "a line is the requester's and is never translated");
        outputs["the page"].ShouldContain("<h2>Uppfærslur</h2>");
        outputs["the page"].ShouldContain("<h2>Áætlun forritarans</h2>");
    }

    [Fact]
    public void The_readiness_says_what_is_missing_in_the_language_it_is_asked_in()
    {
        var session = TestData.NewSession("Seinir pakkar");
        session.Language = "is";

        ReadinessEvaluator.Evaluate(session).MissingForNextLevel.ShouldContain("vandamálið og samhengi þess");
        ReadinessEvaluator.Evaluate(session, Texts.For(Language.English)).MissingForNextLevel.ShouldContain("the problem and its context");
        ConfirmedBrief.From(session, Texts.For(Language.English)).Texts.Language.ShouldBe(Language.English);
        ConfirmedBrief.From(session).Texts.Language.ShouldBe(Language.Icelandic);
    }

    // ---- A page in Icelandic is still Kvasir's own page

    [Fact]
    public void The_parts_of_a_page_are_found_whatever_language_it_was_written_in()
    {
        var brief = ConfirmedBrief.From(WithPlan(Icelandic()));
        var body = ConfluencePageRenderer.Render(brief, "0123456789abcdef0123456789abcdef");
        var page = ConfluencePageRenderer.Render(brief, "0123456789abcdef0123456789abcdef", [new() { At = TestData.Start, By = "Dana Sender", DorLevel = 1, First = true }], "KVASIR-BRIEF-BEGIN v3\nAAAA\nKVASIR-BRIEF-END");

        ConfluencePageRenderer.AboveUpdates(page).ShouldBe(body);
        var part = ConfluencePageRenderer.BriefPart(page).ShouldNotBeNull();
        part.ShouldNotContain("Áætlun forritarans");
        part.ShouldNotContain("Lesa sein pakka af rakningarstraumnum.", Case.Sensitive, "the developer's part never comes along as the brief's text");
        body.ShouldContain("Lesa sein pakka af rakningarstraumnum.");

        // And an English page read by someone whose Kvasir is in Icelandic, which changes nothing here.
        var english = ConfirmedBrief.From(WithPlan(new RenderedFilesTests().FullSession()));
        var englishPage = ConfluencePageRenderer.Render(english, "0123456789abcdef0123456789abcdef", [new() { At = TestData.Start, By = "Dana Sender", DorLevel = 1, First = true }], "KVASIR-BRIEF-BEGIN v3\nAAAA\nKVASIR-BRIEF-END");
        ConfluencePageRenderer.BriefPart(englishPage).ShouldNotBeNull().ShouldNotContain("Developer's plan");
    }

    // ---- The language is kept and travels

    [Fact]
    public void A_feature_without_a_language_is_English_and_is_written_back_without_one()
    {
        var session = TestData.NewSession();

        using var plain = JsonDocument.Parse(SessionJson.Serialize(session));
        plain.RootElement.TryGetProperty("language", out _).ShouldBeFalse();
        ConfirmedBrief.From(session).Texts.Language.ShouldBe(Language.English);

        session.Language = "is";
        var again = SessionJson.Deserialize(SessionJson.Serialize(session));
        again.Language.ShouldBe("is");
    }

    [Fact]
    public void A_received_brief_keeps_the_language_it_was_written_in()
    {
        var sent = KvasirFileTests.Sent(Icelandic());
        var read = KvasirFile.TryRead(KvasirFileTests.Write(sent));
        read.Ok.ShouldBeTrue(read.Error);

        var session = TestData.NewSession("Seinir pakkar");
        _editor.AddReceived(session, read.Brief!, read.Checksum!, ReceivedMode.Accepted);

        session.Language.ShouldBe("is");
        BriefMarkdownRenderer.Render(session).ShouldContain("## Samantekt");

        var english = TestData.NewSession("Late parcels");
        _editor.AddReceived(english, KvasirFileTests.Sent(new RenderedFilesTests().FullSession()), "ab12", ReceivedMode.Accepted);
        english.Language.ShouldBeNull();
    }

    [Theory]
    [InlineData("de")]
    [InlineData("IS")]
    [InlineData("")]
    public void A_file_with_a_language_Kvasir_does_not_know_is_refused(string code)
    {
        var json = KvasirFileTests.PayloadJson(KvasirFileTests.Write(KvasirFileTests.Sent(Icelandic())));
        json.ShouldContain("\"language\":\"is\"");

        var read = KvasirFile.TryRead(KvasirFileTests.Block(json.Replace("\"language\":\"is\"", $"\"language\":\"{code}\"", StringComparison.Ordinal)));

        read.Ok.ShouldBeFalse();
    }

    [Fact]
    public void An_English_brief_says_nothing_about_a_language_in_its_file()
    {
        var sent = KvasirFileTests.Sent(new RenderedFilesTests().FullSession());

        sent.Language.ShouldBeNull();
        KvasirFileTests.PayloadJson(KvasirFileTests.Write(sent)).ShouldNotContain("language");
    }

    private FeatureSession WithPlan(FeatureSession session)
    {
        var sender = session;
        var receiver = TestData.NewSession(sender.Title);
        _editor.AddReceived(receiver, KvasirFileTests.Sent(sender), "ab12", ReceivedMode.Accepted);
        receiver.Plan = new PlanState();
        var said = receiver.AddAnswer("Við lesum seina pakka af rakningarstraumnum.", inPlan: true);
        var line = _editor.AddSuggestion(receiver, BriefSection.PlanApproach, null, "Lesa sein pakka af rakningarstraumnum.", [said.Id]);
        _editor.Confirm(receiver, line.Id, line.Revision);
        return receiver;
    }
}
