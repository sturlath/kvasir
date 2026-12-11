using System.Text.Json;
using Kvasir.Core.Brief;
using Kvasir.Core.Model;
using Kvasir.Core.Storage;
using Shouldly;

namespace Kvasir.Core.Tests;

public sealed class SessionJsonTests
{
    /// <summary>A session.json as schema 1 wrote it: no materials, sources, gaps, challenge or publish data.</summary>
    private const string Schema1 =
        """
        {
          "schemaVersion": 1,
          "id": "0d5c8a0e6b7f4b0c9a3f1e2d3c4b5a69",
          "slug": "piece-data",
          "title": "Piece data in registration",
          "stage": "interview",
          "revision": 7,
          "createdAt": "2026-11-07T09:00:00+00:00",
          "updatedAt": "2026-11-07T09:30:00+00:00",
          "notesDate": "2026-11-07",
          "conversation": [
            { "role": "kvasir", "text": "Tell me about the idea.", "at": "2026-11-07T09:00:00+00:00" },
            { "role": "requester", "text": "Operators type weights from paper.", "answerId": "A1", "at": "2026-11-07T09:01:00+00:00" }
          ],
          "answers": [
            { "id": "A1", "kind": "answer", "question": "Tell me about the idea.", "text": "Operators type weights from paper.", "stage": "idea", "at": "2026-11-07T09:01:00+00:00" }
          ],
          "items": [
            {
              "id": "B1",
              "section": "problem-and-context",
              "text": "Operators re-key piece weights from paper.",
              "sourceIds": [ "A1" ],
              "status": "confirmed",
              "origin": "ai-suggestion",
              "revision": 1,
              "confirmedRevision": 1,
              "tester": { "state": "not-run", "forRevision": 0, "keptDespiteFlag": false },
              "updatedAt": "2026-11-07T09:02:00+00:00"
            },
            {
              "id": "B2",
              "section": "header",
              "field": "requested-by",
              "text": "Quality manager",
              "sourceIds": [ "A1" ],
              "status": "suggested",
              "origin": "ai-suggestion",
              "revision": 1,
              "tester": { "state": "not-run", "forRevision": 0, "keptDespiteFlag": false },
              "updatedAt": "2026-11-07T09:02:00+00:00"
            }
          ],
          "readyForGaps": true
        }
        """;

    [Fact]
    public void The_developers_design_is_written_and_read_back_and_needs_no_newer_schema()
    {
        var session = SessionJson.Deserialize(Schema1);
        session.Design = new ReturnedDesign { Name = "pickup.md", Text = "# Design\nLine two.", AddedAt = DateTimeOffset.UnixEpoch, CheckedBrief = "abc" };

        var again = SessionJson.Deserialize(SessionJson.Serialize(session));

        again.Design.ShouldNotBeNull().Text.ShouldBe("# Design\nLine two.");
        again.Design.Name.ShouldBe("pickup.md");
        again.Design.CheckedBrief.ShouldBe("abc");
        session.SchemaToWrite.ShouldBe(FeatureSession.CurrentSchemaVersion, "an earlier version keeps an unknown value as it is");
    }

    [Fact]
    public void A_schema_1_session_loads_with_the_new_data_empty()
    {
        var session = SessionJson.Deserialize(Schema1);
        session.Design.ShouldBeNull();

        session.Materials.ShouldBeEmpty();
        session.ContextSourceIds.ShouldBeEmpty();
        session.CitedNotes.ShouldBeNull();
        session.CitesNotes.ShouldBeFalse();
        session.ImportedFrom.ShouldBeNull();
        session.HasImportedText.ShouldBeFalse();
        session.Gaps.ShouldNotBeNull();
        session.Gaps.Runs.ShouldBe(0);
        session.Gaps.Lenses.ShouldBeEmpty();
        session.Gaps.Findings.ShouldBeEmpty();
        session.Gaps.TeachBackVerdict.ShouldBe(TeachBackVerdict.Unanswered);
        session.Challenge.ShouldNotBeNull();
        session.Challenge.Rounds.ShouldBe(0);
        session.Challenge.Questions.ShouldBeEmpty();
        session.Challenge.FailedCritics.ShouldBeEmpty();
        session.PublishAttempts.ShouldBeEmpty();
        session.Published.ShouldBeNull();
    }

    [Fact]
    public void A_schema_1_session_keeps_what_it_had()
    {
        var session = SessionJson.Deserialize(Schema1);

        session.Title.ShouldBe("Piece data in registration");
        session.Stage.ShouldBe(Stage.Interview);
        session.Revision.ShouldBe(7);
        session.NotesDate.ShouldBe("2026-11-07");
        session.ReadyForGaps.ShouldBeTrue();
        session.Conversation.Count.ShouldBe(2);
        session.Answers.Single().Text.ShouldBe("Operators type weights from paper.");
        session.Confirmed(BriefSection.ProblemAndContext).Single().Text.ShouldBe("Operators re-key piece weights from paper.");
        session.FindItem("B2")!.Status.ShouldBe(ItemStatus.Suggested);
        session.Header(HeaderField.RequestedBy).ShouldBeNull("a suggested header value stays unconfirmed across the upgrade");
    }

    [Fact]
    public void A_schema_1_session_is_upgraded_to_the_current_schema()
    {
        var session = SessionJson.Deserialize(Schema1);

        session.SchemaVersion.ShouldBe(FeatureSession.CurrentSchemaVersion);
        using var written = JsonDocument.Parse(SessionJson.Serialize(session));
        written.RootElement.GetProperty("schemaVersion").GetInt32().ShouldBe(FeatureSession.CurrentSchemaVersion);
        written.RootElement.GetProperty("materials").GetArrayLength().ShouldBe(0);
        written.RootElement.TryGetProperty("citedNotes", out _).ShouldBeFalse("a feature that cites no note keeps no list of them");
    }

    [Fact]
    public void An_upgraded_schema_1_session_renders_the_same_confirmed_brief()
    {
        var session = SessionJson.Deserialize(Schema1);

        var brief = BriefMarkdownRenderer.Render(session);

        brief.ShouldContain("- Operators re-key piece weights from paper.");
        brief.ShouldNotContain("Quality manager");
    }

    [Fact]
    public void Explicit_nulls_for_the_new_lists_do_not_crash()
    {
        var json = Schema1.Replace(
            "\"readyForGaps\": true",
            """
            "readyForGaps": true,
            "materials": null,
            "contextSourceIds": null,
            "gaps": null,
            "challenge": null,
            "publishAttempts": null
            """,
            StringComparison.Ordinal);

        var session = SessionJson.Deserialize(json);

        session.Materials.ShouldBeEmpty();
        session.ContextSourceIds.ShouldBeEmpty();
        session.Gaps.Lenses.ShouldBeEmpty();
        session.Gaps.Findings.ShouldBeEmpty();
        session.Challenge.Questions.ShouldBeEmpty();
        session.Challenge.FailedCritics.ShouldBeEmpty();
        session.PublishAttempts.ShouldBeEmpty();
        session.Published.ShouldBeNull();
        Should.NotThrow(() => ConfirmedBrief.From(session));
        Should.NotThrow(() => SessionJson.Serialize(session));
    }

    [Fact]
    public void Explicit_nulls_inside_the_gaps_and_challenge_data_do_not_crash()
    {
        var json = Schema1.Replace(
            "\"readyForGaps\": true",
            """
            "readyForGaps": true,
            "gaps": { "runs": 2, "lenses": null, "findings": null },
            "challenge": { "rounds": 1, "questions": null, "failedCritics": null }
            """,
            StringComparison.Ordinal);

        var session = SessionJson.Deserialize(json);

        session.Gaps.Runs.ShouldBe(2);
        session.Gaps.Lenses.ShouldBeEmpty();
        session.Gaps.Findings.ShouldBeEmpty();
        session.Challenge.Rounds.ShouldBe(1);
        session.Challenge.Questions.ShouldBeEmpty();
        session.Challenge.FailedCritics.ShouldBeEmpty();
        session.Challenge.NextQuestionId().ShouldBe("CH1");
    }

    [Fact]
    public void Materials_gaps_challenge_and_publish_data_survive_a_round_trip()
    {
        var session = TestData.NewSession();
        session.ImportedFrom = "APP-123 from another tool";
        session.SetExtra("toolKey", "APP-123");
        session.NotesDate = "2026-11-07";
        session.CitedNotes =
        [
            new CitedNote
            {
                Id = "OV-005", Title = "A note", Status = "planned", Text = "### OV-005 A note\n- Status: planned\n\nText.",
                Source = "Handbook: overview.md", At = TestData.Start,
            },
        ];
        session.ContextSourceIds = ["0123456789abcdef0123456789abcdef"];
        session.Materials.Add(new Material
        {
            Id = "M1",
            Kind = MaterialKinds.Imported,
            Title = "Description",
            Origin = "APP-123 description",
            Text = "Operators want piece weights in registration.",
            AddedAt = TestData.Start,
        });
        session.Materials.Add(new Material
        {
            Id = "M2",
            Kind = MaterialKinds.SourceDocument,
            Title = "Site handbook",
            Origin = "Handbook: handbook.docx",
            Text = "Scales report every five minutes.",
            SourceId = "0123456789abcdef0123456789abcdef",
            DocumentKey = "D3",
            AddedAt = TestData.Start,
        });
        var answer = session.AddAnswer("Only the two sites in Iceland.");
        session.Gaps.Runs = 2;
        session.Gaps.ReadRevision = 5;
        session.Gaps.TeachBack = "I would build a weights column.";
        session.Gaps.TeachBackVerdict = TeachBackVerdict.Right;
        session.Gaps.Lenses.Add(new LensRun { Lens = Lenses.Scope, State = LensState.Flagged, At = TestData.Start });
        session.Gaps.Lenses.Add(new LensRun { Lens = Lenses.Tester, State = LensState.Failed, Error = "Timed out.", At = TestData.Start });
        session.Gaps.Findings.Add(new GapFinding
        {
            Id = "G1",
            Lens = Lenses.Scope,
            Severity = FindingSeverity.Important,
            Section = "Scope: Goals",
            Quote = "every site",
            Problem = "The goal covers every site.",
            Question = "Which sites are in the first version?",
            Claims = ["OV-005"],
            Status = FindingStatus.Answered,
            AnswerId = answer.Id,
            Note = "Noted.",
            Run = 2,
        });
        session.Challenge.Rounds = 1;
        session.Challenge.FailedCritics = [Critics.Finance];
        var question = session.AddChallenge(Critics.SkepticalDeveloper, "Why not a saved query?", "It can't show pieces.", ChallengeOutcome.AcceptedConsequence, ChallengeOutcome.OpenQuestion);
        session.PublishAttempts.Add(new PublishAttempt
        {
            Id = "3f2a9c",
            BriefRevision = 9,
            Title = "Piece data in registration",
            ParentId = "4400112233",
            SpaceId = "42",
            Body = "<p>Body</p>",
            StartedAt = TestData.Start,
            State = PublishState.Succeeded,
            PageId = "99",
            PageUrl = "https://example.atlassian.net/wiki/pages/99",
        });

        var loaded = SessionJson.Deserialize(SessionJson.Serialize(session));

        loaded.ImportedFrom.ShouldBe("APP-123 from another tool");
        loaded.Extra("toolKey").ShouldBe("APP-123");
        loaded.Extra("unknown").ShouldBeNull();
        loaded.HasImportedText.ShouldBeTrue();
        loaded.NotesDate.ShouldBe("2026-11-07");
        var cited = loaded.FindCitedNote("OV-005").ShouldNotBeNull();
        cited.Title.ShouldBe("A note");
        cited.Status.ShouldBe("planned");
        cited.Text.ShouldBe("### OV-005 A note\n- Status: planned\n\nText.");
        cited.Source.ShouldBe("Handbook: overview.md");
        cited.At.ShouldBe(TestData.Start);
        loaded.FindCitedNote("OV-006").ShouldBeNull();
        loaded.ContextSourceIds.ShouldBe(["0123456789abcdef0123456789abcdef"]);

        loaded.Materials.Count.ShouldBe(2);
        var imported = loaded.FindMaterial("M1").ShouldNotBeNull();
        imported.IsImported.ShouldBeTrue();
        imported.Kind.ShouldBe(MaterialKinds.Imported);
        imported.Text.ShouldBe("Operators want piece weights in registration.");
        var document = loaded.FindMaterial("M2").ShouldNotBeNull();
        document.Kind.ShouldBe(MaterialKinds.SourceDocument);
        document.SourceId.ShouldBe("0123456789abcdef0123456789abcdef");
        document.DocumentKey.ShouldBe("D3");
        document.Origin.ShouldBe("Handbook: handbook.docx");
        loaded.NextMaterialId().ShouldBe("M3");

        loaded.Gaps.Runs.ShouldBe(2);
        loaded.Gaps.ReadRevision.ShouldBe(5);
        loaded.Gaps.TeachBack.ShouldBe("I would build a weights column.");
        loaded.Gaps.TeachBackVerdict.ShouldBe(TeachBackVerdict.Right);
        loaded.Gaps.Lenses.Select(l => (l.Lens, l.State, l.Error)).ShouldBe(
            [(Lenses.Scope, LensState.Flagged, null), (Lenses.Tester, LensState.Failed, "Timed out.")]);
        var finding = loaded.Gaps.Findings.ShouldHaveSingleItem();
        finding.Id.ShouldBe("G1");
        finding.Lens.ShouldBe(Lenses.Scope);
        finding.Severity.ShouldBe(FindingSeverity.Important);
        finding.Section.ShouldBe("Scope: Goals");
        finding.Quote.ShouldBe("every site");
        finding.Problem.ShouldBe("The goal covers every site.");
        finding.Question.ShouldBe("Which sites are in the first version?");
        finding.Claims.ShouldBe(["OV-005"]);
        finding.Status.ShouldBe(FindingStatus.Answered);
        finding.AnswerId.ShouldBe(answer.Id);
        finding.Note.ShouldBe("Noted.");
        finding.Run.ShouldBe(2);

        loaded.Challenge.Rounds.ShouldBe(1);
        loaded.Challenge.FailedCritics.ShouldBe([Critics.Finance]);
        var loadedQuestion = loaded.Challenge.Questions.ShouldHaveSingleItem();
        loadedQuestion.Id.ShouldBe(question.Id);
        loadedQuestion.Critic.ShouldBe(Critics.SkepticalDeveloper);
        loadedQuestion.Ask.ShouldBe("Why not a saved query?");
        loadedQuestion.Status.ShouldBe(ChallengeStatus.Answered);
        loadedQuestion.AnswerId.ShouldBe(question.AnswerId);
        loadedQuestion.Outcome.ShouldBe(ChallengeOutcome.AcceptedConsequence);
        loadedQuestion.ProposedOutcome.ShouldBe(ChallengeOutcome.OpenQuestion);
        ConfirmedBrief.From(loaded).ChallengeLog.ShouldHaveSingleItem().Answer.ShouldBe("It can't show pieces.");

        var attempt = loaded.PublishAttempts.ShouldHaveSingleItem();
        attempt.Id.ShouldBe("3f2a9c");
        attempt.BriefRevision.ShouldBe(9);
        attempt.Title.ShouldBe("Piece data in registration");
        attempt.ParentId.ShouldBe("4400112233");
        attempt.SpaceId.ShouldBe("42");
        attempt.Body.ShouldBe("<p>Body</p>");
        attempt.State.ShouldBe(PublishState.Succeeded);
        attempt.PageId.ShouldBe("99");
        attempt.PageUrl.ShouldBe("https://example.atlassian.net/wiki/pages/99");
        loaded.Published.ShouldNotBeNull().PageUrl.ShouldBe("https://example.atlassian.net/wiki/pages/99");
    }

    /// <summary>
    /// A feature saved while the feature link was still a detail the interviewer could suggest: one link
    /// the requester set, and a later one the AI suggested that is still waiting.
    /// </summary>
    private const string WithStoredFeatureLinks =
        """
        {
          "schemaVersion": 2,
          "id": "5b1f0c9d2a3e4f5a8b7c6d5e4f3a2b1c",
          "slug": "piece-data",
          "title": "Piece data in registration",
          "stage": "interview",
          "revision": 4,
          "createdAt": "2026-11-07T09:00:00+00:00",
          "updatedAt": "2026-11-07T09:30:00+00:00",
          "answers": [
            { "id": "A1", "kind": "brief-edit", "question": "Added to Header", "text": "https://example.aha.io/features/APP-12", "stage": "idea", "at": "2026-11-07T09:01:00+00:00" },
            { "id": "A2", "kind": "answer", "text": "It is APP-13 in Aha now.", "stage": "interview", "at": "2026-11-07T09:05:00+00:00" }
          ],
          "items": [
            {
              "id": "B1",
              "section": "header",
              "field": "aha-link",
              "text": "https://example.aha.io/features/APP-12",
              "sourceIds": [ "A1" ],
              "status": "confirmed",
              "origin": "requester-edit",
              "revision": 1,
              "confirmedRevision": 1,
              "tester": { "state": "not-run", "forRevision": 0, "keptDespiteFlag": false },
              "updatedAt": "2026-11-07T09:01:00+00:00"
            },
            {
              "id": "B2",
              "section": "header",
              "field": "aha-link",
              "text": "https://example.aha.io/features/APP-13",
              "sourceIds": [ "A2" ],
              "status": "suggested",
              "origin": "ai-suggestion",
              "revision": 1,
              "tester": { "state": "not-run", "forRevision": 0, "keptDespiteFlag": false },
              "updatedAt": "2026-11-07T09:06:00+00:00"
            }
          ]
        }
        """;

    [Fact]
    public void Stored_feature_links_still_load_and_only_the_confirmed_one_is_exported()
    {
        var session = SessionJson.Deserialize(WithStoredFeatureLinks);

        session.Header(HeaderField.FeatureLink).ShouldBe("https://example.aha.io/features/APP-12");
        session.FindItem("B2").ShouldNotBeNull().Status.ShouldBe(ItemStatus.Suggested);

        var brief = ConfirmedBrief.From(session);
        brief.HeaderValue(HeaderField.FeatureLink).ShouldBe("https://example.aha.io/features/APP-12");
        var markdown = BriefMarkdownRenderer.Render(brief);
        markdown.ShouldContain("| **Feature link** | https://example.aha.io/features/APP-12 |");
        markdown.ShouldNotContain("APP-13");

        using var written = JsonDocument.Parse(SessionJson.Serialize(session));
        written.RootElement.GetProperty("items").EnumerateArray()
            .Select(item => item.GetProperty("field").GetString())
            .ShouldBe(["aha-link", "aha-link"]);
    }

    [Fact]
    public void A_kept_tester_flag_survives_a_round_trip()
    {
        var editor = new BriefEditor(new ManualClock(TestData.Start));
        var session = TestData.NewSession();
        var criterion = editor.Confirmed(session, BriefSection.AcceptanceCriteria, "It works well.");
        editor.RecordTester(session, criterion.Id, criterion.Revision, LensState.Flagged, "Not observable.");
        editor.KeepDespiteFlag(session, criterion.Id);

        var loaded = SessionJson.Deserialize(SessionJson.Serialize(session));

        loaded.FindItem(criterion.Id)!.Tester.ShouldBe(new LensResult(LensState.Flagged, 1, "Not observable.", KeptDespiteFlag: true));
        ConfirmedBrief.From(loaded).Lines(BriefSection.AcceptanceCriteria).Single().KeptTesterNote.ShouldBe("Not observable.");
    }

    [Fact]
    public void The_computed_published_page_and_the_store_location_are_not_written()
    {
        var session = TestData.NewSession();
        session.StoreLocation = @"C:\somewhere\features";
        session.PublishAttempts.Add(new PublishAttempt
        {
            Id = "3f2a9c",
            Title = "Piece data",
            ParentId = "1",
            SpaceId = "2",
            Body = "<p>Body</p>",
            State = PublishState.Succeeded,
            PageUrl = "https://example.atlassian.net/wiki/pages/99",
        });
        session.Published.ShouldNotBeNull();

        using var json = JsonDocument.Parse(SessionJson.Serialize(session));

        var names = json.RootElement.EnumerateObject().Select(p => p.Name).ToList();
        names.ShouldContain("publishAttempts");
        names.ShouldNotContain("published");
        names.ShouldNotContain("storeLocation");
        json.RootElement.GetProperty("publishAttempts").GetArrayLength().ShouldBe(1);
    }

    [Fact]
    public void Only_a_succeeded_attempt_counts_as_published()
    {
        var session = TestData.NewSession();
        PublishAttempt Attempt(string id, PublishState state) => new()
        {
            Id = id, Title = "T", ParentId = "1", SpaceId = "2", Body = "", State = state, PageUrl = $"https://example.atlassian.net/{id}",
        };

        session.PublishAttempts.Add(Attempt("a", PublishState.Failed));
        session.PublishAttempts.Add(Attempt("b", PublishState.Started));
        SessionJson.Deserialize(SessionJson.Serialize(session)).Published.ShouldBeNull();

        session.PublishAttempts.Add(Attempt("c", PublishState.Succeeded));
        session.PublishAttempts.Add(Attempt("d", PublishState.Failed));
        SessionJson.Deserialize(SessionJson.Serialize(session)).Published!.Id.ShouldBe("c");
    }

    [Fact]
    public void Enums_are_written_as_kebab_case_words()
    {
        var session = TestData.NewSession();
        session.Challenge.Questions.Add(new ChallengeQuestion { Id = "CH1", Critic = Critics.Finance, Ask = "?", Outcome = ChallengeOutcome.AcceptedConsequence });
        session.Materials.Add(new Material { Id = "M1", Kind = MaterialKinds.SourceDocument, Title = "t", Origin = "o", Text = "x" });

        var json = SessionJson.Serialize(session);

        json.ShouldContain("\"outcome\": \"accepted-consequence\"");
        json.ShouldContain("\"kind\": \"source-document\"");
    }

    [Theory]
    [InlineData("\"stage\": \"planning\"")]
    [InlineData("\"stage\": 5, \"items\": [{ \"id\": \"B1\", \"section\": \"how-we-build-it\", \"text\": \"x\" }]")]
    [InlineData("\"received\": { \"sender\": \"Dana Sender\", \"checksum\": \"ab\", \"mode\": \"merged\" }")]
    public void A_value_this_version_does_not_know_is_said_in_plain_words_and_is_not_a_crash(string unknown)
    {
        var json = $$"""{ "schemaVersion": 2, "id": "f1", "slug": "s", "title": "T", {{unknown}} }""";

        var ex = Should.Throw<InvalidDataException>(() => SessionJson.Deserialize(json));

        ex.Message.ShouldBe("session.json holds something this Kvasir can't read. If a newer Kvasir wrote it, update Kvasir to open it.");
    }

    [Fact]
    public void A_schema_newer_than_this_version_reads_is_refused()
    {
        var json = $$"""{ "schemaVersion": {{FeatureSession.NewestSchemaVersion + 1}}, "id": "f1", "slug": "s", "title": "T" }""";

        Should.Throw<InvalidDataException>(() => SessionJson.Deserialize(json)).Message.ShouldContain("newer Kvasir");
    }
}
