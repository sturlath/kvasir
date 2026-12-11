using System.Text.Json;
using System.Text.Json.Nodes;
using Kvasir.Core.Brief;
using Kvasir.Core.Context;
using Kvasir.Core.Model;
using Kvasir.Core.Settings;
using Kvasir.Core.Storage;
using Shouldly;

namespace Kvasir.Core.Tests;

/// <summary>
/// What an earlier Kvasir stored must keep loading, and saving it again must not change it: an
/// older Kvasir can then still open the file. See <see cref="StoredData"/>.
/// </summary>
public sealed class StoredDataTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "kvasir-tests", Guid.NewGuid().ToString("N"));

    public StoredDataTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private static void ShouldBeTheSameJson(string original, string written) =>
        JsonNode.DeepEquals(JsonNode.Parse(original), JsonNode.Parse(written))
            .ShouldBeTrue($"Saved again, the stored file changed. It now reads:\n{written}");

    [Fact]
    public void A_stored_feature_loads_and_is_written_back_unchanged_but_for_the_renamed_reader()
    {
        var session = SessionJson.Deserialize(StoredData.Session);

        ShouldBeTheSameJson(StoredData.SessionAsSaved, SessionJson.Serialize(session));
        ShouldBeTheSameJson(StoredData.SessionAsSaved, SessionJson.Serialize(SessionJson.Deserialize(StoredData.SessionAsSaved)));
    }

    [Fact]
    public void A_reader_that_an_earlier_version_named_after_one_platform_loads_as_the_Platform_expert()
    {
        var session = SessionJson.Deserialize(StoredData.Session);

        session.Gaps.Lenses.Select(l => l.Lens).ShouldBe([Lenses.Newcomer, Lenses.PlatformExpert]);
        session.Gaps.Findings.Single().Lens.ShouldBe(Lenses.PlatformExpert);
        Lenses.Name(session.Gaps.Findings.Single().Lens).ShouldBe("Platform expert");
    }

    [Fact]
    public void A_switch_this_version_no_longer_reads_is_kept_as_it_was_and_changes_nothing()
    {
        var session = SessionJson.Deserialize(StoredData.Session);

        var written = JsonNode.Parse(SessionJson.Serialize(session))!.AsObject();

        written["useBuiltInNotes"]!.GetValue<bool>().ShouldBeFalse();
        session.CitedNotes.ShouldBeNull("nothing is rechecked or filled in when an old feature loads");
        session.CitesNotes.ShouldBeTrue("its lines still cite the ids they cited");
    }

    [Fact]
    public void A_stored_feature_keeps_everything_it_had()
    {
        var session = SessionJson.Deserialize(StoredData.Session);

        session.Title.ShouldBe("Parcel weight on the label");
        session.Stage.ShouldBe(Stage.Ready);
        session.Revision.ShouldBe(41);
        session.Items.Count.ShouldBe(6);
        session.Materials.Select(m => m.Id).ShouldBe(["M1", "M2"]);
        session.ContextSourceIds.ShouldBe([StoredData.SourceId]);
        session.Gaps.Findings.Single().Claims.ShouldBe(["OV-012"]);
        session.Gaps.Lenses.Count.ShouldBe(2);
        session.Challenge.Questions.Single().Outcome.ShouldBe(ChallengeOutcome.AcceptedConsequence);
        session.PublishAttempts.Select(a => a.State).ShouldBe([PublishState.Failed, PublishState.Succeeded]);
        session.Published!.PageUrl.ShouldBe("https://example.atlassian.net/wiki/spaces/OPS/pages/555");
    }

    [Fact]
    public void A_stored_feature_still_gives_the_same_brief()
    {
        var session = SessionJson.Deserialize(StoredData.Session);

        var brief = BriefMarkdownRenderer.Render(session);

        brief.ShouldContain("- Couriers weigh each parcel twice. [M1]");
        brief.ShouldContain("The label shows the weight in grams.");
        brief.ShouldContain("- The label service already stores a weight. [OV-012]");
        brief.ShouldContain("| **Reference notes version** | 2026-11-07 |");
        brief.ShouldContain("https://example.aha.io/features/APP-12");
        brief.ShouldContain("2027.1");
        brief.ShouldNotContain("Who owns the label layout?", Case.Sensitive, "a suggested line stays out of the brief");
        ConfirmedBrief.From(session).TechnicalNotes.Single().Text.ShouldBe("The label service already stores a weight.");
    }

    [Fact]
    public void Stored_settings_load_and_are_written_back_unchanged()
    {
        var settings = JsonSerializer.Deserialize<KvasirSettings>(StoredData.Settings, SessionJson.Options)!;

        settings.Provider.ShouldBe(ProviderKind.ClaudeCode);
        settings.FeaturesFolder.ShouldBe(@"C:\Work\Features");
        ShouldBeTheSameJson(StoredData.Settings, JsonSerializer.Serialize(settings, SessionJson.Options));
    }

    [Fact]
    public void The_settings_file_survives_a_load_and_a_save()
    {
        var path = Path.Combine(_root, "settings.json");
        File.WriteAllText(path, StoredData.Settings);
        var store = new SettingsStore(path);

        store.Save(store.Load());

        ShouldBeTheSameJson(StoredData.Settings, File.ReadAllText(path));
        Directory.GetFiles(_root).Select(Path.GetFileName).ShouldBe(["settings.json"]);
    }

    [Fact]
    public async Task A_stored_source_loads_and_is_written_back_unchanged()
    {
        var folder = Path.Combine(_root, StoredData.SourceId);
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, "source.json");
        await File.WriteAllTextAsync(path, StoredData.Source, TestContext.Current.CancellationToken);
        var store = new FolderContextSourceStore(_root, new ManualClock(DateTimeOffset.Parse("2026-11-11T08:00:00+00:00", System.Globalization.CultureInfo.InvariantCulture)));

        var source = await store.GetAsync(StoredData.SourceId, TestContext.Current.CancellationToken);

        source.ShouldNotBeNull();
        source.Name.ShouldBe("Depot handbook");
        source.Items.Select(i => i.Reference).ShouldBe(["111", "222", "routes.pdf"]);
        source.Documents.Select(d => d.Key).ShouldBe(["D2", "D6"]);
        source.Counter.ShouldBe(6);
        (await store.ListAsync(TestContext.Current.CancellationToken)).Single().Id.ShouldBe(StoredData.SourceId);

        await store.SaveAsync(source, TestContext.Current.CancellationToken);

        ShouldBeTheSameJson(StoredData.Source, await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task When_a_source_was_last_used_is_kept_and_a_source_without_it_has_none()
    {
        var store = new FolderContextSourceStore(_root, new ManualClock(DateTimeOffset.Parse("2026-11-11T08:00:00+00:00", System.Globalization.CultureInfo.InvariantCulture)));
        var used = DateTimeOffset.Parse("2026-12-08T10:00:00+00:00", System.Globalization.CultureInfo.InvariantCulture);
        var source = new ContextSource { Id = Guid.NewGuid().ToString("N"), Name = "Research", LastUsedAt = used };

        await store.SaveAsync(source, TestContext.Current.CancellationToken);

        (await store.GetAsync(source.Id, TestContext.Current.CancellationToken)).ShouldNotBeNull().LastUsedAt.ShouldBe(used);
        StoredData.Source.ShouldNotContain("lastUsedAt");
        var folder = Path.Combine(_root, StoredData.SourceId);
        Directory.CreateDirectory(folder);
        await File.WriteAllTextAsync(Path.Combine(folder, "source.json"), StoredData.Source, TestContext.Current.CancellationToken);
        (await store.GetAsync(StoredData.SourceId, TestContext.Current.CancellationToken)).ShouldNotBeNull().LastUsedAt.ShouldBeNull();
    }

    [Fact]
    public void A_handover_is_kept_and_a_stored_feature_without_one_has_none()
    {
        StoredData.Session.ShouldNotContain("handovers");
        var session = SessionJson.Deserialize(StoredData.Session);
        session.Handovers.ShouldBeNull();
        SessionJson.Serialize(session).ShouldNotContain("handovers", Case.Insensitive, "nothing is added to a feature that was never handed over");

        var at = DateTimeOffset.Parse("2026-12-08T10:00:00+00:00", System.Globalization.CultureInfo.InvariantCulture);
        session.Handovers = [new Handover { Id = "files", At = at, Fingerprint = "ab12" }];
        var again = SessionJson.Deserialize(SessionJson.Serialize(session));

        var handover = again.Handovers.ShouldNotBeNull().ShouldHaveSingleItem();
        handover.Id.ShouldBe("files");
        handover.At.ShouldBe(at);
        handover.Fingerprint.ShouldBe("ab12");
    }

    [Fact]
    public void Who_else_asked_a_critic_question_is_kept_and_a_stored_question_without_it_has_none()
    {
        var session = SessionJson.Deserialize(StoredData.Session);
        var question = session.Challenge.Questions.Single();
        question.AlsoAskedBy.ShouldBeNull();
        SessionJson.Serialize(session).ShouldNotContain("alsoAskedBy", Case.Insensitive, "nothing is added to a question only one critic asked");

        question.AlsoAskedBy = [new CriticAlsoAsked { Critic = Critics.Finance, Question = "Who pays for the night shift?" }];
        var again = SessionJson.Deserialize(SessionJson.Serialize(session)).Challenge.Questions.Single().AlsoAskedBy.ShouldNotBeNull().ShouldHaveSingleItem();

        again.Critic.ShouldBe(Critics.Finance);
        again.Question.ShouldBe("Who pays for the night shift?");
    }

    [Fact]
    public void Who_else_asked_a_finding_is_kept_and_a_stored_finding_without_it_has_none()
    {
        StoredData.Session.ShouldNotContain("alsoAskedBy");
        var session = SessionJson.Deserialize(StoredData.Session);
        var finding = session.Gaps.Findings.Single();
        finding.AlsoAskedBy.ShouldBeNull();
        SessionJson.Serialize(session).ShouldNotContain("alsoAskedBy", Case.Insensitive, "nothing is added to a finding only one reader asked");

        finding.AlsoAskedBy = [new AlsoAsked { Lens = Lenses.Tester, Question = "Which parcels count?" }];
        var written = SessionJson.Serialize(session);
        var again = SessionJson.Deserialize(written).Gaps.Findings.Single().AlsoAskedBy.ShouldNotBeNull().ShouldHaveSingleItem();

        again.Lens.ShouldBe(Lenses.Tester);
        again.Question.ShouldBe("Which parcels count?");

        // A reader key an earlier version wrote is read the same way here as on the finding itself.
        var old = SessionJson.Deserialize(written.Replace("\"tester\"", "\"acme-expert\"", StringComparison.Ordinal));
        old.Gaps.Findings.Single().AlsoAskedBy.ShouldNotBeNull().ShouldHaveSingleItem().Lens.ShouldBe(Lenses.PlatformExpert);
    }

    [Fact]
    public void A_critic_question_that_was_never_asked_is_kept_as_that_and_a_stored_one_is_unchanged()
    {
        StoredData.Session.ShouldNotContain("not-asked");
        var session = SessionJson.Deserialize(StoredData.Session);
        session.Challenge.Questions.ShouldNotContain(q => q.Status == ChallengeStatus.NotAsked, "an earlier version logged every unanswered question as skipped");

        session.Challenge.Questions[0].Status = ChallengeStatus.NotAsked;
        var written = SessionJson.Serialize(session);

        written.ShouldContain("\"status\": \"not-asked\"");
        SessionJson.Deserialize(written).Challenge.Questions[0].Status.ShouldBe(ChallengeStatus.NotAsked);
    }

    [Fact]
    public void What_a_tool_kept_with_a_stored_feature_is_still_there_under_its_old_name()
    {
        var session = SessionJson.Deserialize(StoredData.Session);

        session.Extra("ahaKey").ShouldBe("APP-12");
        session.Extra("AhaKey").ShouldBeNull("a value kept with a feature is read by its exact name");
        session.ImportedFrom.ShouldBeNull("an earlier version did not record it");
        session.HasImportedText.ShouldBeTrue();
        session.FindMaterial("M1").ShouldNotBeNull().IsImported.ShouldBeTrue();
        session.FindMaterial("M2").ShouldNotBeNull().IsImported.ShouldBeFalse();
        session.PublishAttempts.ShouldAllBe(a => a.Destination == null && a.Site == null);
        session.PublishAttempts.ShouldAllBe(a => a.IsFor(LegacyNames.FirstDestination));
        session.PublishAttempts.ShouldNotContain(a => a.IsFor("download"));
    }

    [Fact]
    public void A_value_a_tool_adds_to_a_feature_is_saved_and_nothing_else_changes()
    {
        var session = SessionJson.Deserialize(StoredData.Session);

        session.SetExtra("someTool", "value");
        var written = JsonNode.Parse(SessionJson.Serialize(session))!.AsObject();

        written["someTool"]!.GetValue<string>().ShouldBe("value");
        written.Remove("someTool");
        ShouldBeTheSameJson(StoredData.SessionAsSaved, written.ToJsonString());
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(1, false)]
    public void A_material_kind_stored_as_a_number_loads_as_the_kind_it_stood_for(int stored, bool imported)
    {
        var json = SessionJson.Serialize(TestData.NewSession());
        var node = JsonNode.Parse(json)!.AsObject();
        node["materials"] = new JsonArray(new JsonObject
        {
            ["id"] = "M1", ["kind"] = stored, ["title"] = "t", ["origin"] = "o", ["text"] = "x",
        });

        var material = SessionJson.Deserialize(node.ToJsonString()).Materials.Single();

        material.IsImported.ShouldBe(imported);
        SessionJson.Serialize(new FeatureSession { Id = "i", Slug = "s", Title = "t", Materials = [material] })
            .ShouldContain(imported ? "\"kind\": \"aha-field\"" : "\"kind\": \"source-document\"");
    }

    [Fact]
    public void A_material_kind_that_is_neither_a_name_nor_a_known_number_is_refused()
    {
        var node = JsonNode.Parse(SessionJson.Serialize(TestData.NewSession()))!.AsObject();
        node["materials"] = new JsonArray(new JsonObject
        {
            ["id"] = "M1", ["kind"] = 7, ["title"] = "t", ["origin"] = "o", ["text"] = "x",
        });

        Should.Throw<Exception>(() => SessionJson.Deserialize(node.ToJsonString()));
    }

    [Fact]
    public void A_tools_settings_are_read_by_name_whatever_the_casing_in_the_file()
    {
        var settings = JsonSerializer.Deserialize<KvasirSettings>(StoredData.Settings, SessionJson.Options)!;

        settings.Get("ahaSite").ShouldBe("example");
        settings.Get("AhaSite").ShouldBe("example");
        settings.Get("confluenceEmail").ShouldBe("requester@example.com");
        settings.Get("planningParent").ShouldBe("https://example.atlassian.net/wiki/spaces/OPS/folder/123456");
        settings.Get("nothing").ShouldBeNull();

        var pascal = JsonSerializer.Deserialize<KvasirSettings>("""{ "AhaSite": "other", "Provider": "claude-code" }""", SessionJson.Options)!;
        pascal.Provider.ShouldBe(ProviderKind.ClaudeCode);
        pascal.Get("ahaSite").ShouldBe("other");
    }

    [Fact]
    public void Setting_a_tools_value_replaces_it_whatever_its_casing_and_blank_removes_it()
    {
        var settings = JsonSerializer.Deserialize<KvasirSettings>("""{ "AhaSite": "old", "other": 5 }""", SessionJson.Options)!;

        settings.Set("ahaSite", "new");

        settings.Get("ahaSite").ShouldBe("new");
        settings.More!.Keys.ShouldBe(["other", "ahaSite"], ignoreOrder: true);

        settings.Set("AHASITE", "  ");

        settings.Get("ahaSite").ShouldBeNull();
        settings.More!.Keys.ShouldBe(["other"]);
        settings.Get("other").ShouldBeNull("only text values are read");
        JsonSerializer.Serialize(settings, SessionJson.Options).ShouldContain("\"other\": 5");
    }

    [Fact]
    public void Settings_with_no_tool_are_written_without_any_tool_name()
    {
        var settings = new KvasirSettings { Provider = ProviderKind.ClaudeCode };
        settings.Set("someSite", null);

        var json = JsonSerializer.Serialize(settings, SessionJson.Options);

        JsonNode.Parse(json)!.AsObject().Select(p => p.Key).ShouldBe(["provider", "foundryFamily"]);
    }

    [Fact]
    public void What_a_feature_was_received_from_is_kept_apart_and_a_stored_feature_has_none_and_no_locked_line()
    {
        StoredData.Session.ShouldNotContain("\"received\":");

        var session = SessionJson.Deserialize(StoredData.Session);

        session.Received.ShouldBeNull();
        session.IsAcceptedAsReceived.ShouldBeFalse();
        session.Items.ShouldAllBe(i => !session.IsLocked(i));
        var written = SessionJson.Serialize(session);
        written.ShouldNotContain("\"received\":", Case.Insensitive, "nothing is added to a feature that started here");
        written.ShouldContain($"\"schemaVersion\": {FeatureSession.CurrentSchemaVersion}", Case.Sensitive, "a feature that uses nothing new still opens in an earlier Kvasir");
    }

    [Fact]
    public void Your_name_is_kept_and_settings_without_it_have_none()
    {
        StoredData.Settings.ShouldNotContain("yourName");

        var settings = JsonSerializer.Deserialize<KvasirSettings>(StoredData.Settings, SessionJson.Options)!;

        settings.YourName.ShouldBeNull();
        JsonSerializer.Serialize(settings, SessionJson.Options).ShouldNotContain("yourName", Case.Insensitive, "nothing is added until the user sends a brief");

        settings.YourName = "Dana Sender";
        JsonSerializer.Deserialize<KvasirSettings>(JsonSerializer.Serialize(settings, SessionJson.Options), SessionJson.Options)!.YourName.ShouldBe("Dana Sender");
        Should.Throw<ArgumentException>(() => settings.Set("yourName", "a tool's value"), "a tool cannot write over it");
    }

    [Fact]
    public void The_first_start_setup_is_remembered_and_settings_from_before_it_have_no_mark()
    {
        StoredData.Settings.ShouldNotContain("welcomed");

        var settings = JsonSerializer.Deserialize<KvasirSettings>(StoredData.Settings, SessionJson.Options)!;

        settings.Welcomed.ShouldBeNull();
        JsonSerializer.Serialize(settings, SessionJson.Options).ShouldNotContain("welcomed", Case.Insensitive, "nothing is added until the user goes through the setup");

        settings.Welcomed = true;
        JsonSerializer.Deserialize<KvasirSettings>(JsonSerializer.Serialize(settings, SessionJson.Options), SessionJson.Options)!.Welcomed.ShouldBe(true);
        Should.Throw<ArgumentException>(() => settings.Set("welcomed", "a tool's value"), "a tool cannot write over it");
    }

    // ---- Page updates

    [Fact]
    public void A_feature_that_holds_a_page_update_is_written_with_a_schema_an_earlier_Kvasir_refuses()
    {
        var session = TestData.NewSession();
        session.PublishAttempts.Add(new PublishAttempt { Id = "a1", Destination = "pages", Title = "T", ParentId = "1", SpaceId = "2", Body = "<p>x</p>", PageId = "70", PageVersion = 1, State = PublishState.Succeeded });
        SessionJson.Serialize(session).ShouldContain($"\"schemaVersion\": {FeatureSession.CurrentSchemaVersion}", Case.Sensitive, "a page that was only created changes nothing");

        session.PublishAttempts.Add(new PublishAttempt { Id = "a2", Kind = PublishKind.Update, Destination = "pages", Title = "T", ParentId = "1", SpaceId = "2", Body = "<p>y</p>", PageId = "70", PageVersion = 2 });
        var json = SessionJson.Serialize(session);

        json.ShouldContain($"\"schemaVersion\": {FeatureSession.PageUpdateSchemaVersion}");
        json.ShouldContain("\"kind\": \"update\"");
        FeatureSession.PageUpdateSchemaVersion.ShouldBeGreaterThan(FeatureSession.ReceivedSchemaVersion, "a Kvasir from before page updates would read the attempt as a create");
        var back = SessionJson.Deserialize(json);
        back.PublishAttempts[1].IsUpdate.ShouldBeTrue();
        back.PublishAttempts[1].PageVersion.ShouldBe(2);
        back.PublishAttempts[0].Kind.ShouldBeNull("an attempt stored without a kind created a page");
        SessionJson.Serialize(back).ShouldBe(json);
    }
    [Fact]
    public void How_a_brief_is_shared_is_kept_only_once_it_was_chosen()
    {
        var session = TestData.NewSession();

        using var plain = JsonDocument.Parse(SessionJson.Serialize(session));
        plain.RootElement.TryGetProperty("shareAs", out _).ShouldBeFalse("a feature from before there was a choice is written back unchanged");

        session.ShareAs = "download";
        var json = SessionJson.Serialize(session);
        var back = SessionJson.Deserialize(json);
        back.ShareAs.ShouldBe("download");
        SessionJson.Serialize(back).ShouldBe(json);
    }
}
