using System.Xml.Linq;
using Kvasir.Core.Brief;
using Kvasir.Core.Model;
using Kvasir.Core.Publish;
using Kvasir.Core.Sharing;
using Shouldly;

namespace Kvasir.Core.Tests;

public sealed class ConfluencePageRendererTests
{
    private const string Attempt = "3f2a9c";
    private const string Macro = "<ac:structured-macro ac:name=\"html\"><ac:plain-text-body><![CDATA[<script>alert(1)</script>]]></ac:plain-text-body></ac:structured-macro>";
    private const string CellBreak = "</td><script>alert(2)</script><td>";
    private const string Fish = "🐟";

    /// <summary>The only elements Kvasir's page is made of.</summary>
    private static readonly string[] AllowedElements = ["r", "p", "sub", "table", "tbody", "tr", "th", "td", "h2", "ul", "li", "a", "em", "blockquote"];

    private readonly BriefEditor _editor = new(new ManualClock(TestData.Start));

    private static string Render(FeatureSession session) => ConfluencePageRenderer.Render(ConfirmedBrief.From(session), Attempt);

    private static XElement Parse(string body) => XDocument.Parse("<r>" + body + "</r>", LoadOptions.PreserveWhitespace).Root!;

    private static XElement Page(FeatureSession session) => Parse(Render(session));

    /// <summary>The elements between a section heading and the next heading.</summary>
    /// <summary>
    /// What stands under a heading, up to the next heading, the details table (which follows the
    /// summary) or the closing line that names what is not covered yet.
    /// </summary>
    private static List<XElement> Section(XElement page, string heading)
    {
        var details = Details(page);
        return [.. page.Elements()
            .SkipWhile(e => !(e.Name.LocalName == "h2" && e.Value == heading)).Skip(1)
            .TakeWhile(e => e.Name.LocalName != "h2" && e != details && !e.Value.StartsWith("Not covered yet: ", StringComparison.Ordinal))];
    }

    /// <summary>The details table: the first table with a Status row.</summary>
    private static XElement Details(XElement page) =>
        page.Elements("table").First(t => t.Descendants("th").Any(th => th.Value == "Status"));

    /// <summary>The value of a detail, or empty when the page has no row for it.</summary>
    private static string HeaderCell(XElement page, string name) =>
        Details(page).Descendants("tr").SingleOrDefault(tr => tr.Element("th")!.Value == name)?.Element("td")!.Value ?? "";

    [Fact]
    public void The_page_is_well_formed_and_made_of_plain_elements_only()
    {
        var page = Page(_editor.Dor2Session());

        page.Descendants().Select(e => e.Name.LocalName).Distinct().ShouldBeSubsetOf(AllowedElements);
        page.Descendants().ShouldAllBe(e => e.Name.NamespaceName.Length == 0);
        // Only the parts that hold something, in the page's order.
        string[] order =
        [
            "Summary", "Hypothesis", "Problem & Context", "In numbers", "Goals", "Non-Goals", "Acceptance Criteria / Deliverables",
            "Solution Direction (requester)", "Alternatives Considered", "Risks & Unknowns", "Challenge Log", "Open Questions",
            "Technical Notes (AI, unverified, for developers)",
        ];
        var headings = page.Elements("h2").Select(h => h.Value).ToList();
        headings.ShouldBe(order.Where(headings.Contains));
        headings.ShouldContain("Hypothesis");
        headings.ShouldNotContain("Challenge Log");
        headings.ShouldNotContain("Technical Notes (AI, unverified, for developers)");
    }

    // ---- the part that holds Kvasir's data, and a picture that was attached

    [Fact]
    public void The_data_part_is_folded_plain_text_that_reads_back()
    {
        var sent = KvasirFileTests.Sent(new RenderedFilesTests().FullSession());
        KvasirFile.TryWriteBlock(sent, out var block, out var error).ShouldBeTrue(error);

        var part = ConfluencePageRenderer.DataPart(block);

        part.ShouldStartWith("<ac:structured-macro ac:name=\"expand\"><ac:parameter ac:name=\"title\">Kvasir data.");
        part.ShouldContain("<ac:structured-macro ac:name=\"code\"><ac:plain-text-body><![CDATA[" + block + "]]></ac:plain-text-body>");
        part.Split("ac:structured-macro ac:name=").Length.ShouldBe(3, "one fold and one block of plain text, nothing else");

        // A page is read back whole, with whatever stands around the part.
        var read = KvasirFile.TryReadBlock("<p>Intro</p>" + part);
        read.Error.ShouldBeNull();
        read.Brief!.Title.ShouldBe(sent.Title);
    }

    [Theory]
    [InlineData("")]
    [InlineData("KVASIR-BRIEF-BEGIN v2\nAAAA]]><ac:structured-macro ac:name=\"html\" />\nKVASIR-BRIEF-END")]
    [InlineData("KVASIR-BRIEF-BEGIN v2\nAA&lt;AA\nKVASIR-BRIEF-END")]
    [InlineData("KVASIR-BRIEF-BEGIN v2\r\nAAAA\r\nKVASIR-BRIEF-END")]
    public void Anything_but_marks_and_base64_is_refused_as_data(string block) =>
        Should.Throw<ArgumentException>(() => ConfluencePageRenderer.DataPart(block));

    [Theory]
    [InlineData("D1-3f9a.svg", true)]
    [InlineData("kvasir_trial.png", true)]
    [InlineData("", false)]
    [InlineData(".hidden.svg", false)]
    [InlineData("a b.svg", false)]
    [InlineData("a\".svg", false)]
    [InlineData("../D1.svg", false)]
    [InlineData("D1.svg\" /><script>", false)]
    public void An_attached_picture_is_named_only_by_a_plain_file_name(string name, bool allowed)
    {
        if (allowed)
        {
            ConfluencePageRenderer.AttachedImage(name).ShouldBe($"<ac:image><ri:attachment ri:filename=\"{name}\" /></ac:image>");
        }
        else
        {
            Should.Throw<ArgumentException>(() => ConfluencePageRenderer.AttachedImage(name));
        }
    }

    [Fact]
    public void The_marker_of_the_publish_attempt_appears_exactly_once()
    {
        var body = Render(_editor.Dor2Session());
        var marker = ConfluencePageRenderer.Marker(Attempt);

        marker.ShouldBe("kvasirref3f2a9c");
        (body.Split(marker).Length - 1).ShouldBe(1);
        Parse(body).Descendants("sub").ShouldHaveSingleItem().Value.ShouldBe(marker);
    }

    [Fact]
    public void Two_attempts_get_different_markers() =>
        ConfluencePageRenderer.Marker("a1").ShouldNotBe(ConfluencePageRenderer.Marker("a2"));

    [Fact]
    public void An_attempt_id_is_required()
    {
        var brief = ConfirmedBrief.From(TestData.NewSession());

        Should.Throw<ArgumentException>(() => ConfluencePageRenderer.Render(brief, " "));
    }

    [Fact]
    public void Hostile_text_ends_up_as_text_and_never_as_an_element()
    {
        var hostile = $"{Macro} {CellBreak} Fish & chips \u0001{Fish}";
        var expected = $"{Macro} {CellBreak} Fish & chips {Fish}";
        var session = TestData.NewSession($"Title {hostile}");
        _editor.ConfirmedHeader(session, HeaderField.RequestedBy, $"Requester {hostile}");
        _editor.ConfirmedHeader(session, HeaderField.FeatureLink, $"Link {hostile}");
        _editor.Confirmed(session, BriefSection.Summary, $"Summary {hostile}");
        _editor.Confirmed(session, BriefSection.Goals, $"Goal {hostile}");
        var criterion = _editor.Confirmed(session, BriefSection.AcceptanceCriteria, $"Criterion {hostile}");
        _editor.RecordTester(session, criterion.Id, criterion.Revision, LensState.Flagged, $"Reason {hostile}");
        _editor.KeepDespiteFlag(session, criterion.Id);
        var question = _editor.Confirmed(session, BriefSection.OpenQuestions, $"Question {hostile}");
        question.WhoMightKnow = $"Who {hostile}";
        session.AddChallenge(Critics.Finance, $"Ask {hostile}", $"Answer {hostile}", ChallengeOutcome.AcceptedConsequence);
        _editor.AddSuggestion(session, BriefSection.TechnicalNotes, null, $"Note {hostile}", ["OV-019"]);

        var body = Render(session);
        var page = Parse(body);

        body.ShouldNotContain("\u0001");
        body.ShouldNotContain("<script");
        body.ShouldNotContain("<ac:");
        body.ShouldNotContain("<![CDATA[");
        page.Descendants().Select(e => e.Name.LocalName).Distinct().ShouldBeSubsetOf(AllowedElements);
        page.Descendants().ShouldNotContain(e => e.Name.LocalName == "script" || e.Name.NamespaceName.Length > 0);
        page.Descendants().SelectMany(e => e.Attributes()).ShouldBeEmpty("no link was valid, so nothing has an attribute");
        page.DescendantNodes().OfType<XCData>().ShouldBeEmpty();

        HeaderCell(page, "Requested by").ShouldBe($"Requester {expected}");
        HeaderCell(page, "Feature link").ShouldBe($"Link {expected}");
        Section(page, "Summary").Single().Value.ShouldBe($"Summary {expected}");
        Section(page, "Goals").Single().Element("li")!.Value.ShouldBe($"Goal {expected}");
        Section(page, "Acceptance Criteria / Deliverables").Single().Element("li")!.Value
            .ShouldBe($"Criterion {expected} (Tester note: Reason {expected})");
        Section(page, "Open Questions").Single().Descendants("td").Select(td => td.Value).Take(2)
            .ShouldBe([$"Question {expected}", $"Who {expected}"]);
        Section(page, "Challenge Log").Single().Descendants("td").Select(td => td.Value)
            .ShouldBe(["Finance / ROI", $"Ask {expected}", $"Answer {expected}", "Accepted consequence"]);
        Section(page, "Technical Notes (AI, unverified, for developers)").Last().Element("li")!.Value
            .ShouldBe($"Note {expected} [OV-019]");
    }

    [Fact]
    public void Characters_xml_cannot_carry_are_dropped_and_emoji_are_kept()
    {
        (string Text, string Expected)[] cases =
        [
            ("a\u0000b", "ab"),
            ("a\u0008\u000B\u000C\u001Fb", "ab"),
            ("a￾b", "ab"),
            ("tab\tstays", "tab\tstays"),
            ("a🐟b", "a🐟b"),
            ("a\uD83Db", "ab"),
            ("a\uDC1Fb", "ab"),
            ("a\uD83D", "a"),
        ];

        foreach (var (text, expected) in cases)
        {
            var session = TestData.NewSession();
            _editor.Confirmed(session, BriefSection.Summary, $"[{text}]");

            Section(Page(session), "Summary").Single().Value.ShouldBe($"[{expected}]");
        }
    }

    [Fact]
    public void An_https_feature_link_followed_by_markup_stays_one_safe_link_or_plain_text()
    {
        string[] values =
        [
            $"https://example.aha.io/features/X-1 {Macro}",
            $"https://example.aha.io/features/X-1{CellBreak}",
            "https://example.aha.io/features/X-1\" onmouseover=\"alert(1)",
            "https://example.aha.io/features/X-1\u0001\uD83D",
        ];

        foreach (var value in values)
        {
            var session = TestData.NewSession();
            _editor.ConfirmedHeader(session, HeaderField.FeatureLink, value);

            var page = Page(session);

            page.Descendants().Select(e => e.Name.LocalName).Distinct().ShouldBeSubsetOf(AllowedElements);
            var attributes = page.Descendants().SelectMany(e => e.Attributes()).ToList();
            attributes.ShouldAllBe(a => a.Name.LocalName == "href" && a.Parent!.Name.LocalName == "a");
            attributes.ShouldAllBe(a => a.Value.StartsWith("https://example.aha.io/", StringComparison.Ordinal));
            attributes.Count.ShouldBeLessThanOrEqualTo(1);
        }
    }

    [Fact]
    public void An_https_feature_link_becomes_a_link()
    {
        var session = TestData.NewSession();
        _editor.ConfirmedHeader(session, HeaderField.FeatureLink, "https://example.aha.io/features/APP-12?x=1&y=2");

        var link = Page(session).Descendants("a").ShouldHaveSingleItem();

        link.Attribute("href")!.Value.ShouldBe("https://example.aha.io/features/APP-12?x=1&y=2");
        link.Value.ShouldBe("https://example.aha.io/features/APP-12?x=1&y=2");
        link.Parent!.Name.LocalName.ShouldBe("td");
        link.Attributes().Count().ShouldBe(1);
    }

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("http://example.aha.io/features/APP-12")]
    [InlineData("https://user:secret@example.aha.io/features/APP-12")]
    [InlineData("data:text/html,<script>alert(1)</script>")]
    [InlineData("APP-12")]
    [InlineData("\" onmouseover=\"alert(1)")]
    public void Any_other_feature_link_is_shown_as_text_only(string value)
    {
        var session = TestData.NewSession();
        _editor.ConfirmedHeader(session, HeaderField.FeatureLink, value);

        var page = Page(session);

        page.Descendants("a").ShouldBeEmpty();
        page.Descendants().SelectMany(e => e.Attributes()).ShouldBeEmpty();
        HeaderCell(page, "Feature link").ShouldBe(value);
    }

    [Fact]
    public void An_unconfirmed_feature_link_is_not_on_the_page()
    {
        var session = TestData.NewSession();
        _editor.Suggested(session, BriefSection.Header, "https://example.aha.io/features/APP-12", HeaderField.FeatureLink);

        var page = Page(session);

        page.Descendants("a").ShouldBeEmpty();
        HeaderCell(page, "Feature link").ShouldBeEmpty();
    }

    [Fact]
    public void The_header_table_shows_the_DOR_level_and_the_confirmed_header_values()
    {
        var session = _editor.Dor2Session();
        _editor.ConfirmedHeader(session, HeaderField.TargetRelease, "2027.1");
        _editor.ConfirmedHeader(session, HeaderField.ProductManager, "Product manager A");
        _editor.ConfirmedHeader(session, HeaderField.Industry, "Logistics");
        _editor.ConfirmedHeader(session, HeaderField.Application, "Parcel Desk");
        _editor.ConfirmedHeader(session, HeaderField.ExpectedDelivery, "Before the season");

        var page = Page(session);

        // A detail nobody gave has no row: here, the feature link.
        Details(page).Descendants("th").Select(th => th.Value).ShouldBe(
        [
            "Target release", "Status", "DOR level", "Product Manager",
            "Requested by", "Industry", "Expected delivery", "Application",
        ]);
        HeaderCell(page, "DOR level").ShouldBe("2, missing: nothing");
        HeaderCell(page, "Target release").ShouldBe("2027.1");
        HeaderCell(page, "Status").ShouldBe("Not planned");
        HeaderCell(page, "Product Manager").ShouldBe("Product manager A");
        HeaderCell(page, "Requested by").ShouldBe("Quality manager");
        HeaderCell(page, "Industry").ShouldBe("Logistics");
        HeaderCell(page, "Application").ShouldBe("Parcel Desk");
        HeaderCell(page, "Expected delivery").ShouldBe("Before the season");
    }

    [Fact]
    public void The_DOR_cell_names_what_is_missing()
    {
        var cell = HeaderCell(Page(TestData.NewSession()), "DOR level");

        cell.ShouldStartWith("0, missing: ");
        cell.ShouldContain("a hypothesis");
        cell.ShouldContain("the problem and its context");
    }

    [Fact]
    public void Sections_with_nothing_confirmed_have_no_heading_and_are_named_once_at_the_end()
    {
        var session = TestData.NewSession();
        foreach (var section in Sections.BodySections)
        {
            _editor.Suggested(session, section, $"Suggested {section}");
        }

        var page = Page(session);

        page.Elements("h2").ShouldBeEmpty();
        page.Elements("p").Last().Value.ShouldBe(
            "Not covered yet: Summary, Hypothesis, Problem & Context, Goals, Non-Goals, Acceptance Criteria / Deliverables, " +
            "Solution Direction (requester), Alternatives Considered, Risks & Unknowns.");

        _editor.Confirmed(session, BriefSection.Goals, "A confirmed goal.");

        var after = Page(session);
        Section(after, "Goals").Single().Elements("li").Select(li => li.Value).ShouldBe(["A confirmed goal."]);
        after.Elements("p").Last().Value.ShouldNotContain(", Goals,");
        after.Descendants("em").ShouldNotContain(e => e.Value == "Not yet discussed.");
    }

    [Fact]
    public void Paragraph_sections_and_list_sections_hold_one_element_per_confirmed_line()
    {
        var session = TestData.NewSession();
        _editor.Confirmed(session, BriefSection.Summary, "First summary line.");
        _editor.Confirmed(session, BriefSection.Summary, "Second summary line.");
        _editor.Confirmed(session, BriefSection.RisksAndUnknowns, "First risk.");
        _editor.Confirmed(session, BriefSection.RisksAndUnknowns, "Second risk.");

        var page = Page(session);

        Section(page, "Summary").Select(p => (p.Name.LocalName, p.Value))
            .ShouldBe([("p", "First summary line."), ("p", "Second summary line.")]);
        Section(page, "Risks & Unknowns").Single().Elements("li").Select(li => li.Value)
            .ShouldBe(["First risk.", "Second risk."]);
    }

    [Fact]
    public void A_tester_note_is_shown_only_when_the_requester_kept_the_line()
    {
        var session = TestData.NewSession();
        var criterion = _editor.Confirmed(session, BriefSection.AcceptanceCriteria, "It works well.");
        _editor.RecordTester(session, criterion.Id, criterion.Revision, LensState.Flagged, "Not observable.");

        var flagged = Render(session);

        flagged.ShouldNotContain("Not observable.");
        flagged.ShouldNotContain("Tester note");

        _editor.KeepDespiteFlag(session, criterion.Id);

        Section(Page(session), "Acceptance Criteria / Deliverables").Single().Element("li")!.Value
            .ShouldBe("It works well. (Tester note: Not observable.)");
    }

    [Fact]
    public void Unconfirmed_lines_and_unfiled_critic_questions_are_absent()
    {
        var session = _editor.Dor2Session();
        session.AddAnswer("A raw answer nobody turned into a line.");
        foreach (var section in Sections.BodySections)
        {
            _editor.Suggested(session, section, $"Suggested {section}");
            _editor.Rejected(session, section, $"Rejected {section}");
            _editor.Superseded(session, section, $"Outdated {section}", $"Replacement {section}");
        }

        _editor.Suggested(session, BriefSection.Header, "Suggested product manager", HeaderField.ProductManager);
        var removedNote = _editor.AddSuggestion(session, BriefSection.TechnicalNotes, null, "A removed technical note.", ["OV-019"]);
        _editor.Reject(session, removedNote.Id);
        session.AddChallenge(Critics.SkepticalDeveloper, "An open critic question?");
        session.AddChallenge(Critics.Finance, "An unfiled critic question?", "An unfiled answer.", outcome: null, proposed: ChallengeOutcome.IdeaChanged);

        var body = Render(session);

        body.ShouldNotContain("Suggested");
        body.ShouldNotContain("Rejected");
        body.ShouldNotContain("Outdated");
        body.ShouldNotContain("A raw answer nobody turned into a line.");
        body.ShouldNotContain("Something the requester said.");
        body.ShouldNotContain("A removed technical note.");
        body.ShouldNotContain("critic question?");
        body.ShouldNotContain("An unfiled answer.");
        body.ShouldNotContain("Idea changed");
        body.ShouldContain("Replacement Goals");
        HeaderCell(Parse(body), "Product Manager").ShouldBeEmpty();
    }

    [Fact]
    public void Body_lines_carry_no_source_tags_and_technical_notes_keep_their_claim_ids()
    {
        var session = _editor.Dor2Session();
        _editor.AddSuggestion(session, BriefSection.TechnicalNotes, null, "Touches label templates.", ["OV-019", "GL-003"]);

        var page = Page(session);

        foreach (var answer in session.Answers)
        {
            page.Value.ShouldNotContain($"[{answer.Id}]");
        }

        var notes = Section(page, "Technical Notes (AI, unverified, for developers)");
        notes[0].Name.LocalName.ShouldBe("blockquote");
        notes[0].Value.ShouldContain("Not confirmed by the requester or the team.");
        notes[1].Elements("li").Single().Value.ShouldBe("Touches label templates. [OV-019, GL-003]");
    }

    [Fact]
    public void A_page_without_technical_notes_has_no_heading_for_them()
    {
        var page = Page(TestData.NewSession());

        page.Descendants("h2").Select(h => h.Value).ShouldNotContain("Technical Notes (AI, unverified, for developers)");
        page.Descendants("h2").Select(h => h.Value).ShouldNotContain("Challenge Log");
    }

    [Fact]
    public void The_title_has_no_line_breaks_or_control_characters()
    {
        var session = TestData.NewSession("  Piece data\r\nin registration\n\u0001for Fish & chips 🐟 ");

        ConfluencePageRenderer.Title(ConfirmedBrief.From(session)).ShouldBe("Piece data in registration for Fish & chips 🐟");
    }

    [Fact]
    public void A_capped_title_does_not_end_in_half_an_emoji()
    {
        var session = TestData.NewSession(new string('a', 199) + Fish + " and more");

        var title = ConfluencePageRenderer.Title(ConfirmedBrief.From(session));

        title.Length.ShouldBeLessThanOrEqualTo(200);
        char.IsSurrogate(title[^1]).ShouldBeFalse("a cut through an emoji leaves a character Confluence can't store");
    }

    [Fact]
    public void The_title_is_capped_at_200_characters()
    {
        var session = TestData.NewSession(new string('a', 150) + " " + new string('b', 150));

        var title = ConfluencePageRenderer.Title(ConfirmedBrief.From(session));

        title.Length.ShouldBe(200);
        title.ShouldBe(new string('a', 150) + " " + new string('b', 49));
    }

    // ---- The page's history and the whole page

    private static readonly DateTimeOffset UpdatedAt = new(2026, 11, 12, 9, 5, 0, TimeSpan.FromHours(1));

    private static List<Kvasir.Core.Sharing.SentUpdate> TwoUpdates() =>
    [
        new()
        {
            At = UpdatedAt,
            By = "Robin <Developer>",
            DorLevel = 2,
            Added = 1,
            Changed = 2,
            Removed = 1,
            Changes =
            [
                new() { Kind = Kvasir.Core.Sharing.BriefChangeKind.Added, Part = "goals", Text = "Depots get fewer calls." },
                new() { Kind = Kvasir.Core.Sharing.BriefChangeKind.Changed, Part = "scope", Text = "Text messages & e-mail.", Before = "Text messages only." },
                new() { Kind = Kvasir.Core.Sharing.BriefChangeKind.Changed, Part = "scope", Text = "Depots in the north." },
                new() { Kind = Kvasir.Core.Sharing.BriefChangeKind.Removed, Part = "challenge-log", Text = "Everyday user: <b>Who pays?</b>" },
            ],
        },
        new() { At = UpdatedAt.AddDays(-2), By = "Dana Sender", DorLevel = 1, First = true },
    ];

    [Fact]
    public void The_history_is_a_table_with_the_newest_update_first_and_every_text_escaped()
    {
        var part = ConfluencePageRenderer.UpdatesPart(TwoUpdates());

        part.ShouldStartWith("<h2>Updates</h2><table>");
        part.IndexOf("Robin", StringComparison.Ordinal).ShouldBeLessThan(part.IndexOf("Dana Sender", StringComparison.Ordinal));
        part.ShouldContain("2026-11-12 08:05 UTC");
        part.ShouldContain("Robin &lt;Developer&gt;");
        part.ShouldContain("<p>1 added, 2 changed, 1 removed.</p>");
        part.ShouldContain("<li>Added under “Scope: Goals”: Depots get fewer calls.</li>");
        part.ShouldContain("<li>Changed under “Scope”: Text messages &amp; e-mail. (it was: Text messages only.)</li>");
        part.ShouldContain("<li>Changed under “Scope”, in what goes with the line: Depots in the north.</li>");
        part.ShouldContain("<li>Removed from “Challenge Log”: Everyday user: &lt;b&gt;Who pays?&lt;/b&gt;</li>");
        part.ShouldContain("<p>First version.</p>");
        part.ShouldNotContain("<b>");
        Should.NotThrow(() => System.Xml.Linq.XElement.Parse(
            "<root xmlns:ac=\"urn:ac\">" + part + "</root>"));
    }

    [Fact]
    public void An_update_that_replaced_a_changed_page_says_so()
    {
        ConfluencePageRenderer.Counts(new() { At = UpdatedAt, By = "Dana", Replaced = true })
            .ShouldBe("No line of the brief changed. This update replaced a page that had changed since its writer last read it.");
        ConfluencePageRenderer.Counts(new() { At = UpdatedAt, By = "Dana", Replaced = true, Removed = 3 })
            .ShouldBe("3 removed. This update replaced a page that had changed since its writer last read it.");
        ConfluencePageRenderer.Counts(new() { At = UpdatedAt, By = "Dana" }).ShouldBe("Small changes, such as the order of the lines.");
    }

    [Fact]
    public void The_whole_page_is_the_brief_then_its_history_then_the_data()
    {
        var brief = ConfirmedBrief.From(new RenderedFilesTests().FullSession());
        const string Block = "KVASIR-BRIEF-BEGIN v3\nQUJD\nKVASIR-BRIEF-END";

        var page = ConfluencePageRenderer.Render(brief, "a1", TwoUpdates(), Block);

        page.ShouldStartWith(ConfluencePageRenderer.Render(brief, "a1"));
        page.ShouldEndWith(ConfluencePageRenderer.DataPart(Block));
        RenderedFilesTests.Golden("confluence-page-with-updates.xml", page);
    }

    [Fact]
    public void The_marker_of_the_first_attempt_is_read_back_from_a_page()
    {
        const string Id = "0123456789abcdef0123456789abcdef";
        var page = ConfluencePageRenderer.Render(ConfirmedBrief.From(new RenderedFilesTests().FullSession()), Id);

        ConfluencePageRenderer.MarkerId(page).ShouldBe(Id);
        ConfluencePageRenderer.MarkerId("<p>kvasirref" + Id + "0</p>").ShouldBeNull("a longer run of the same letters is another word");
        ConfluencePageRenderer.MarkerId("<p>No marker here.</p>").ShouldBeNull();
        ConfluencePageRenderer.MarkerId(null).ShouldBeNull();
    }

    [Fact]
    public void Only_what_is_above_the_history_is_the_pages_own_text()
    {
        var brief = ConfirmedBrief.From(new RenderedFilesTests().FullSession());
        var page = ConfluencePageRenderer.Render(brief, "a1", TwoUpdates(), "KVASIR-BRIEF-BEGIN v3\nQUJD\nKVASIR-BRIEF-END");

        ConfluencePageRenderer.AboveUpdates(page).ShouldBe(ConfluencePageRenderer.Render(brief, "a1"));
        ConfluencePageRenderer.AboveUpdates("<h2 local-id=\"x1\"> Updates </h2><p>below</p>").ShouldBe("");
        ConfluencePageRenderer.AboveUpdates("<p>A page with no history.</p>").ShouldBeNull();

        // A person may type a heading of the same name higher up. The last one is the history's.
        ConfluencePageRenderer.AboveUpdates("<h2>Updates</h2><p>mine</p><h2>Updates</h2><p>history</p>").ShouldBe("<h2>Updates</h2><p>mine</p>");
    }
}
