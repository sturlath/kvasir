using FakeItEasy;
using Kvasir.Core.Settings;
using Kvasir.Integrations;
using Kvasir.Web.Modules;
using Kvasir.Web.Modules.Aha;
using Kvasir.Web.Modules.Confluence;
using Kvasir.Web.Services;
using Kvasir.Web.Tests.Support;
using Shouldly;

namespace Kvasir.Web.Tests;

/// <summary>What each tool reads to tell whether the user connected it, and what it says when something is missing.</summary>
public sealed class ToolConnectionTests
{
    private readonly InMemorySettingsStore _settings = new();
    private readonly IUserSecrets _secrets = A.Fake<IUserSecrets>();
    private readonly AhaConnection _aha;
    private readonly ConfluenceConnection _confluence;

    public ToolConnectionTests()
    {
        _settings.Current.Set(AhaSettings.SiteKey, "https://Acme.aha.io/products");
        _settings.Current.Set(ConfluenceSettings.SiteKey, "acme.atlassian.net");
        _settings.Current.Set(ConfluenceSettings.EmailKey, "  requester@example.com ");
        A.CallTo(() => _secrets.GetAsync(A<string>._, A<CancellationToken>._)).Returns(new SecretRead(null));
        _aha = new AhaConnection(_settings, _secrets);
        _confluence = new ConfluenceConnection(_settings, _secrets);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private void SecretIs(string name, SecretRead read) =>
        A.CallTo(() => _secrets.GetAsync(name, A<CancellationToken>._)).Returns(read);

    // ---- Nothing saved

    [Fact]
    public async Task With_nothing_saved_no_tool_is_connected_and_no_secret_is_read()
    {
        var empty = new InMemorySettingsStore();
        IToolConnection[] connections = [new AhaConnection(empty, _secrets), new ConfluenceConnection(empty, _secrets)];

        foreach (var connection in connections)
        {
            (await connection.StatusAsync(Ct)).ShouldBe(new ConnectionStatus(false));
        }

        A.CallTo(_secrets).MustNotHaveHappened();
        empty.Saves.ShouldBe(0);
    }

    [Fact]
    public void Each_tool_has_its_own_id_and_a_sentence_about_what_connecting_it_gives()
    {
        IToolConnection[] connections = [_aha, _confluence];

        connections.Select(c => c.Id).ShouldBe(["aha", "confluence"]);
        connections.Select(c => c.Name).ShouldBe(["Aha", "Confluence"]);
        connections.ShouldAllBe(c => c.Summary.EndsWith('.') && c.Summary.Contains(c.Name, StringComparison.Ordinal));
        connections.ShouldAllBe(c => typeof(ConnectionPanelBase).IsAssignableFrom(c.Panel));
    }

    // ---- Aha

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("acme.example.com")]
    [InlineData("http://acme.aha.io")]
    public async Task Aha_without_a_usable_account_name_is_not_connected_and_no_secret_is_read(string? site)
    {
        _settings.Current.Set(AhaSettings.SiteKey, site);
        SecretIs(AhaSettings.ApiKeySecret, new SecretRead("test-aha-key"));

        var connection = await _aha.CredentialAsync(Ct);

        connection.Credential.ShouldBeNull();
        connection.Problem.ShouldBe("Aha isn't connected yet. Open Settings and enter your Aha account name and API key.");
        (await _aha.SiteAsync(Ct)).ShouldBeNull();
        (await _aha.StatusAsync(Ct)).Connected.ShouldBeFalse();
        A.CallTo(_secrets).MustNotHaveHappened();
    }

    [Fact]
    public async Task Aha_with_an_account_name_but_no_key_is_connected_for_copying_and_says_importing_is_off()
    {
        (await _aha.SiteAsync(Ct)).ShouldBe("acme");
        var status = await _aha.StatusAsync(Ct);
        status.Connected.ShouldBeTrue();
        status.Note.ShouldBe("No API key is saved, so importing from Aha is off.");

        var connection = await _aha.CredentialAsync(Ct);
        connection.Credential.ShouldBeNull();
        connection.Problem.ShouldBe("There is no Aha API key in this browser. Open Settings and enter it.");
    }

    [Fact]
    public async Task Aha_with_a_key_that_can_no_longer_be_read_asks_for_it_again()
    {
        SecretIs(AhaSettings.ApiKeySecret, new SecretRead(null, Unreadable: true));

        var connection = await _aha.CredentialAsync(Ct);

        connection.Credential.ShouldBeNull();
        connection.Problem.ShouldBe("Your saved Aha API key can't be read any more. Open Settings and enter it again.");
        var status = await _aha.StatusAsync(Ct);
        status.Connected.ShouldBeTrue();
        status.Note.ShouldNotBeNull().ShouldContain("can't be read any more");
    }

    [Fact]
    public async Task Aha_with_everything_in_place_gives_the_bare_site_name_and_the_key()
    {
        SecretIs(AhaSettings.ApiKeySecret, new SecretRead("test-aha-key"));
        SecretIs(ConfluenceSettings.ApiTokenSecret, new SecretRead("test-confluence-token"));

        var connection = await _aha.CredentialAsync(Ct);

        connection.Problem.ShouldBeNull();
        connection.Credential.ShouldBe(new AhaCredential("acme", "test-aha-key"));
        (await _aha.StatusAsync(Ct)).ShouldBe(new ConnectionStatus(true));
    }

    // ---- Confluence

    [Theory]
    [InlineData(null, "requester@example.com")]
    [InlineData("acme.example.com", "requester@example.com")]
    [InlineData("acme.aha.io", "requester@example.com")]
    [InlineData("acme", null)]
    [InlineData("acme", "   ")]
    public async Task Confluence_without_a_site_or_an_email_is_not_connected_and_no_secret_is_read(string? site, string? email)
    {
        _settings.Current.Set(ConfluenceSettings.SiteKey, site);
        _settings.Current.Set(ConfluenceSettings.EmailKey, email);
        SecretIs(ConfluenceSettings.ApiTokenSecret, new SecretRead("test-confluence-token"));

        var connection = await _confluence.CredentialAsync(Ct);

        connection.Credential.ShouldBeNull();
        connection.Problem.ShouldBe("Confluence isn't connected yet. Open Settings and enter your Confluence site, email and API token.");
        (await _confluence.HasSiteAsync(Ct)).ShouldBeFalse();
        (await _confluence.StatusAsync(Ct)).ShouldBe(new ConnectionStatus(false));
        A.CallTo(_secrets).MustNotHaveHappened();
    }

    [Fact]
    public async Task Confluence_without_a_token_in_the_browser_says_so()
    {
        SecretIs(AhaSettings.ApiKeySecret, new SecretRead("test-aha-key"));

        var connection = await _confluence.CredentialAsync(Ct);

        connection.Credential.ShouldBeNull();
        connection.Problem.ShouldBe("There is no Confluence API token in this browser. Open Settings and enter it.");
        (await _confluence.HasSiteAsync(Ct)).ShouldBeTrue();
        var status = await _confluence.StatusAsync(Ct);
        status.Connected.ShouldBeFalse();
        status.Note.ShouldBe("There is no API token in this browser. Enter it to finish connecting.");
    }

    [Fact]
    public async Task Confluence_with_a_token_that_can_no_longer_be_read_asks_for_it_again()
    {
        SecretIs(ConfluenceSettings.ApiTokenSecret, new SecretRead(null, Unreadable: true));

        var connection = await _confluence.CredentialAsync(Ct);

        connection.Credential.ShouldBeNull();
        connection.Problem.ShouldBe("Your saved Confluence API token can't be read any more. Open Settings and enter it again.");
        var status = await _confluence.StatusAsync(Ct);
        status.Connected.ShouldBeFalse();
        status.Note.ShouldBe("Your saved API token can't be read any more. Enter it again.");
    }

    [Fact]
    public async Task Confluence_with_everything_in_place_gives_the_site_the_trimmed_email_and_the_token()
    {
        SecretIs(AhaSettings.ApiKeySecret, new SecretRead("test-aha-key"));
        SecretIs(ConfluenceSettings.ApiTokenSecret, new SecretRead("test-confluence-token"));

        var connection = await _confluence.CredentialAsync(Ct);

        connection.Problem.ShouldBeNull();
        connection.Credential.ShouldBe(new ConfluenceCredential("acme", "requester@example.com", "test-confluence-token"));
        (await _confluence.StatusAsync(Ct)).ShouldBe(new ConnectionStatus(true));
    }

    // ---- What was saved before tools became modules

    [Fact]
    public async Task Settings_saved_by_an_earlier_version_still_connect_both_tools()
    {
        const string stored = """
            {
              "provider": "claude-code",
              "ahaSite": "example",
              "confluenceSite": "example",
              "confluenceEmail": "requester@example.com",
              "planningParent": "https://example.atlassian.net/wiki/spaces/OPS/folder/123456"
            }
            """;
        var earlier = new InMemorySettingsStore(System.Text.Json.JsonSerializer.Deserialize<KvasirSettings>(stored, Kvasir.Core.Storage.SessionJson.Options));
        SecretIs("aha-api-key", new SecretRead("test-aha-key"));
        SecretIs("confluence-api-token", new SecretRead("test-confluence-token"));

        (await new AhaConnection(earlier, _secrets).CredentialAsync(Ct)).Credential
            .ShouldBe(new AhaCredential("example", "test-aha-key"));
        (await new ConfluenceConnection(earlier, _secrets).CredentialAsync(Ct)).Credential
            .ShouldBe(new ConfluenceCredential("example", "requester@example.com", "test-confluence-token"));
        ConfluenceSettings.Parent(earlier.Current).ShouldBe("https://example.atlassian.net/wiki/spaces/OPS/folder/123456");
    }
}
