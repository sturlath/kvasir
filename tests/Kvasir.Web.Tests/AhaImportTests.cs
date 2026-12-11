using FakeItEasy;
using Kvasir.Core.Model;
using Kvasir.Integrations;
using Kvasir.Web.Modules;
using Kvasir.Web.Modules.Aha;
using Kvasir.Web.Services;
using Kvasir.Web.Tests.Support;
using Shouldly;

namespace Kvasir.Web.Tests;

/// <summary>The Aha module's import: reading a feature, and what Kvasir starts a feature from.</summary>
public sealed class AhaImportTests : IDisposable
{
    private const string Title = "Piece weights at registration";
    private const string AhaName = "AHA-NAME weights from the scale";
    private const string AhaDescription = "AHA-DESCRIPTION operators re-key every weight.";

    private readonly KvasirHarness _h = new KvasirHarness().ConnectAha();

    public void Dispose() => _h.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private IAhaClient Aha => _h.Aha;

    private static AhaFeature Feature(int requirements = 2, string description = AhaDescription) => new(
        "APP-123",
        AhaName,
        description,
        new Uri("https://acme.aha.io/features/APP-123"),
        [.. Enumerable.Range(1, requirements).Select(i => new AhaRequirement($"APP-123-{i}", $"AHA-REQ-NAME {i}", $"AHA-REQ-TEXT {i}"))]);

    private Task<FeatureSession> CreateAsync(AhaFeature feature, string title = Title) =>
        _h.Importer.CreateAsync(AhaImport.ToIdea(feature, title), Ct);

    // ---- When the import is offered

    [Fact]
    public async Task The_import_is_offered_once_an_account_name_and_a_key_are_saved()
    {
        (await _h.AhaImport.IsAvailableAsync(Ct)).ShouldBeTrue();
        A.CallTo(Aha).MustNotHaveHappened();
    }

    [Fact]
    public async Task The_import_is_not_offered_to_someone_who_never_connected_Aha()
    {
        using var nobody = new KvasirHarness();

        (await nobody.AhaImport.IsAvailableAsync(Ct)).ShouldBeFalse();
    }

    [Fact]
    public async Task The_import_is_not_offered_without_a_key_even_though_the_export_tab_is()
    {
        using var copyOnly = new KvasirHarness().ConnectAha(withKey: false);

        (await copyOnly.AhaImport.IsAvailableAsync(Ct)).ShouldBeFalse();
        (await new AhaDestination(copyOnly.AhaConnection).IsAvailableAsync(Ct)).ShouldBeTrue();
    }

    [Fact]
    public async Task The_import_is_not_offered_when_the_saved_key_cannot_be_read()
    {
        TestSecrets.Set(_h.Secrets, AhaSettings.ApiKeySecret, new SecretRead(null, Unreadable: true));

        (await _h.AhaImport.IsAvailableAsync(Ct)).ShouldBeFalse();
    }

    // ---- Fetch

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("APP")]
    [InlineData("75")]
    [InlineData("-75")]
    [InlineData("APP-")]
    [InlineData("APP-123/../../users")]
    [InlineData("APP-123?x=1")]
    [InlineData("http://acme.aha.io/features/APP-123")]
    [InlineData("https://acme.aha.io.evil.example/features/APP-123")]
    [InlineData("https://user@acme.aha.io/features/APP-123")]
    [InlineData("https://acme.aha.io/ideas/APP-123")]
    [InlineData("https://acme.aha.io/features/APP-123%2F..")]
    public async Task What_is_not_a_feature_key_or_a_link_to_a_feature_never_reaches_Aha(string? input)
    {
        _h.AhaImport.Recognises(input ?? "").ShouldBeFalse();

        var fetch = await _h.AhaImport.FetchAsync(input, Ct);

        fetch.Feature.ShouldBeNull();
        fetch.Problem.ShouldNotBeNull().ShouldContain("doesn't look like an Aha feature");
        A.CallTo(Aha).MustNotHaveHappened();
        A.CallTo(_h.Secrets).MustNotHaveHappened();
    }

    [Theory]
    [InlineData("https://acme.aha.io/features/APP-123")]
    [InlineData("https://ACME.aha.io/features/app-123/requirements")]
    [InlineData("  https://acme.aha.io/products/APP/features/APP-123?tab=details  ")]
    public async Task A_link_to_a_feature_on_the_connected_account_is_read_by_its_key_and_never_requested(string link)
    {
        A.CallTo(() => Aha.GetFeatureAsync(A<AhaCredential>._, A<string>._, A<CancellationToken>._)).Returns(Feature());

        _h.AhaImport.Recognises(link).ShouldBeTrue();
        var read = await _h.AhaImport.ReadAsync(link, Ct);

        read.Problem.ShouldBeNull();
        read.Idea.ShouldNotBeNull().Title.ShouldBe(AhaName);
        A.CallTo(() => Aha.GetFeatureAsync(new AhaCredential("acme", KvasirHarness.AhaKey), "APP-123", A<CancellationToken>._))
            .MustHaveHappenedOnceExactly();
    }

    [Fact]
    public async Task A_link_to_another_account_is_refused_before_anything_is_sent()
    {
        var read = await _h.AhaImport.ReadAsync("https://other.aha.io/features/APP-123", Ct);

        read.Idea.ShouldBeNull();
        read.Problem.ShouldBe("That is on other.aha.io, but you are connected to acme.aha.io. Kvasir only reads features from the account you connected.");
        A.CallTo(Aha).MustNotHaveHappened();
    }

    [Fact]
    public async Task Without_an_Aha_account_name_the_problem_points_to_Settings()
    {
        _h.Settings.Current.Set(AhaSettings.SiteKey, null);

        var fetch = await _h.AhaImport.FetchAsync("APP-123", Ct);

        fetch.Feature.ShouldBeNull();
        fetch.Problem.ShouldNotBeNull().ShouldContain("Open Settings");
        A.CallTo(Aha).MustNotHaveHappened();
    }

    [Fact]
    public async Task Without_an_Aha_key_in_the_browser_the_problem_points_to_Settings()
    {
        TestSecrets.Set(_h.Secrets, AhaSettings.ApiKeySecret, new SecretRead(null));

        var fetch = await _h.AhaImport.FetchAsync("APP-123", Ct);

        fetch.Feature.ShouldBeNull();
        fetch.Problem.ShouldNotBeNull().ShouldContain("Open Settings");
        A.CallTo(Aha).MustNotHaveHappened();
    }

    [Fact]
    public async Task A_key_is_trimmed_and_upper_cased_and_read_with_the_users_own_credential()
    {
        var feature = Feature();
        A.CallTo(() => Aha.GetFeatureAsync(A<AhaCredential>._, A<string>._, A<CancellationToken>._)).Returns(feature);

        var fetch = await _h.AhaImport.FetchAsync("  app-123 ", Ct);

        fetch.Problem.ShouldBeNull();
        fetch.Feature.ShouldBeSameAs(feature);
        A.CallTo(() => Aha.GetFeatureAsync(new AhaCredential("acme", KvasirHarness.AhaKey), "APP-123", A<CancellationToken>._))
            .MustHaveHappenedOnceExactly();
    }

    [Fact]
    public async Task Reading_a_feature_creates_nothing()
    {
        A.CallTo(() => Aha.GetFeatureAsync(A<AhaCredential>._, A<string>._, A<CancellationToken>._)).Returns(Feature());

        await _h.AhaImport.FetchAsync("APP-123", Ct);

        (await _h.Store.ListAsync(Ct)).ShouldBeEmpty();
    }

    [Fact]
    public async Task What_Aha_says_went_wrong_is_returned_as_the_problem()
    {
        A.CallTo(() => Aha.GetFeatureAsync(A<AhaCredential>._, A<string>._, A<CancellationToken>._))
            .ThrowsAsync(new IntegrationException(IntegrationFailure.NotFound, "Aha couldn't find feature APP-123. Check the number, and that your Aha account can see it."));

        var fetch = await _h.AhaImport.FetchAsync("APP-123", Ct);

        fetch.Feature.ShouldBeNull();
        fetch.Problem.ShouldBe("Aha couldn't find feature APP-123. Check the number, and that your Aha account can see it.");
    }

    // ---- What is handed to Kvasir

    [Fact]
    public void An_Aha_feature_is_handed_over_as_texts_a_link_and_its_key()
    {
        var idea = AhaImport.ToIdea(Feature(), $"  {Title} ");

        idea.Title.ShouldBe(Title);
        idea.What.ShouldBe("APP-123 from Aha");
        idea.Link.ShouldBe("https://acme.aha.io/features/APP-123");
        idea.ModuleData.ShouldNotBeNull().ShouldBe(new Dictionary<string, string> { ["ahaKey"] = "APP-123" });
        idea.Texts.Select(t => (t.Title, t.Origin, t.Text)).ShouldBe(
        [
            ("Name", "Aha APP-123", AhaName),
            ("Description", "Aha APP-123", AhaDescription),
            ("Requirement: AHA-REQ-NAME 1", "Aha APP-123-1", "AHA-REQ-NAME 1\nAHA-REQ-TEXT 1"),
            ("Requirement: AHA-REQ-NAME 2", "Aha APP-123-2", "AHA-REQ-NAME 2\nAHA-REQ-TEXT 2"),
        ]);
    }

    [Fact]
    public void At_most_the_first_requirements_are_handed_over()
    {
        var idea = AhaImport.ToIdea(Feature(requirements: AhaImport.MaxRequirements + 5), Title);

        var requirements = idea.Texts.Where(t => t.Title.StartsWith("Requirement:", StringComparison.Ordinal)).ToList();
        requirements.Count.ShouldBe(AhaImport.MaxRequirements);
        requirements[^1].Origin.ShouldBe($"Aha APP-123-{AhaImport.MaxRequirements}");
    }

    [Fact]
    public void An_import_without_a_title_is_refused() =>
        Should.Throw<ArgumentException>(() => AhaImport.ToIdea(Feature(), "  "));

    // ---- The feature Kvasir starts from it

    [Fact]
    public async Task The_feature_gets_the_title_the_requester_approved_not_the_one_in_Aha()
    {
        var session = await CreateAsync(Feature());

        session.Title.ShouldBe(Title);
        var stored = await _h.StoredAsync(session.Slug);
        stored.Title.ShouldBe(Title);
        stored.Extra(AhaSettings.FeatureKeyExtra).ShouldBe("APP-123");
        stored.ImportedFrom.ShouldBe("APP-123 from Aha");
        stored.NotesDate.ShouldBeNull("the user has no reference notes");
        stored.ContextSourceIds.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_imported_feature_starts_with_the_sources_marked_for_every_new_feature()
    {
        var notes = await _h.AddNotesAsync(useForNewFeatures: true);
        await _h.AddNotesAsync(useForNewFeatures: false);

        var session = await CreateAsync(Feature());

        var stored = await _h.StoredAsync(session.Slug);
        stored.ContextSourceIds.ShouldBe([notes.Id]);
        stored.NotesDate.ShouldNotBeNull();
        stored.Materials.ShouldNotBeEmpty("the imported text is still there");
    }

    [Fact]
    public async Task The_Aha_text_is_kept_as_material_to_cite_not_as_brief_lines()
    {
        var session = await CreateAsync(Feature());

        var stored = await _h.StoredAsync(session.Slug);
        stored.Materials.Select(m => (m.Id, m.Title, m.Origin, m.Text)).ShouldBe(
        [
            ("M1", "Name", "Aha APP-123", AhaName),
            ("M2", "Description", "Aha APP-123", AhaDescription),
            ("M3", "Requirement: AHA-REQ-NAME 1", "Aha APP-123-1", "AHA-REQ-NAME 1\nAHA-REQ-TEXT 1"),
            ("M4", "Requirement: AHA-REQ-NAME 2", "Aha APP-123-2", "AHA-REQ-NAME 2\nAHA-REQ-TEXT 2"),
        ]);
        stored.Materials.ShouldAllBe(m => m.IsImported);
    }

    [Fact]
    public async Task The_only_confirmed_line_after_import_is_the_link_to_the_Aha_feature()
    {
        var session = await CreateAsync(Feature());

        var stored = await _h.StoredAsync(session.Slug);
        var link = stored.Items.Single();
        link.Section.ShouldBe(BriefSection.Header);
        link.Field.ShouldBe(HeaderField.FeatureLink);
        link.Status.ShouldBe(ItemStatus.Confirmed);
        link.Origin.ShouldBe(ItemOrigin.RequesterEdit);
        link.Text.ShouldBe("https://acme.aha.io/features/APP-123");
        stored.Header(HeaderField.FeatureLink).ShouldBe("https://acme.aha.io/features/APP-123");
    }

    [Fact]
    public async Task The_brief_on_disk_right_after_import_has_the_title_and_the_link_but_no_Aha_text()
    {
        var session = await CreateAsync(Feature());

        var brief = _h.BriefOnDisk(session.Slug);
        brief.ShouldContain(Title);
        brief.ShouldContain("https://acme.aha.io/features/APP-123");
        brief.ShouldNotContain("AHA-NAME");
        brief.ShouldNotContain("AHA-DESCRIPTION");
        brief.ShouldNotContain("AHA-REQ-NAME");
        brief.ShouldNotContain("AHA-REQ-TEXT");
    }

    [Fact]
    public async Task An_empty_Aha_field_becomes_no_material()
    {
        var session = await CreateAsync(Feature(requirements: 0, description: "  "));

        (await _h.StoredAsync(session.Slug)).Materials.Select(m => m.Title).ShouldBe(["Name"]);
    }

    [Fact]
    public async Task Creating_the_feature_never_writes_to_Aha_or_calls_the_AI()
    {
        await CreateAsync(Feature());

        A.CallTo(Aha).MustNotHaveHappened();
        A.CallTo(_h.Model).MustNotHaveHappened();
    }
}
