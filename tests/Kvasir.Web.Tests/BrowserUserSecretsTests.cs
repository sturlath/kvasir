using Kvasir.Core.Storage;
using Kvasir.Web.Modules.Aha;
using Kvasir.Web.Modules.Confluence;
using Kvasir.Web.Services;
using Microsoft.AspNetCore.Components.Server.ProtectedBrowserStorage;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.JSInterop;
using Shouldly;

namespace Kvasir.Web.Tests;

public sealed class BrowserUserSecretsTests
{
    private const string Secret = "plain-secret-value-123";

    private readonly BrowserLocalStorage _browser = new();
    private readonly EphemeralDataProtectionProvider _keys = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private BrowserUserSecrets SecretsFor(string userId, IDataProtectionProvider? keys = null) =>
        new(new ProtectedLocalStorage(_browser, keys ?? _keys), new FixedUser(userId));

    [Fact]
    public async Task A_secret_comes_back_as_it_was_saved()
    {
        var secrets = SecretsFor("alice");

        await secrets.SetAsync(AhaSettings.ApiKeySecret, $"  {Secret} ", Ct);
        var read = await secrets.GetAsync(AhaSettings.ApiKeySecret, Ct);

        read.Value.ShouldBe(Secret);
        read.Unreadable.ShouldBeFalse();
    }

    [Fact]
    public async Task What_the_browser_holds_is_not_the_plain_secret()
    {
        await SecretsFor("alice").SetAsync(AhaSettings.ApiKeySecret, Secret, Ct);

        var stored = _browser.Items.Single();
        stored.Key.ShouldBe("kvasir.aha-api-key");
        stored.Value.ShouldNotBeNullOrWhiteSpace();
        stored.Value.ShouldNotContain(Secret);
        stored.Value.ShouldNotContain(Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(Secret)));
    }

    [Fact]
    public async Task Each_secret_has_its_own_place()
    {
        var secrets = SecretsFor("alice");
        await secrets.SetAsync(AhaSettings.ApiKeySecret, "aha-value", Ct);
        await secrets.SetAsync(ConfluenceSettings.ApiTokenSecret, "confluence-value", Ct);

        (await secrets.GetAsync(AhaSettings.ApiKeySecret, Ct)).Value.ShouldBe("aha-value");
        (await secrets.GetAsync(ConfluenceSettings.ApiTokenSecret, Ct)).Value.ShouldBe("confluence-value");
    }

    [Fact]
    public async Task Nothing_saved_reads_as_nothing_not_as_unreadable()
    {
        var read = await SecretsFor("alice").GetAsync(ConfluenceSettings.ApiTokenSecret, Ct);

        read.Value.ShouldBeNull();
        read.Unreadable.ShouldBeFalse();
    }

    [Fact]
    public async Task Another_users_stored_secret_is_unreadable_and_gives_no_value()
    {
        await SecretsFor("alice").SetAsync(AhaSettings.ApiKeySecret, Secret, Ct);

        var read = await SecretsFor("bob").GetAsync(AhaSettings.ApiKeySecret, Ct);

        read.Unreadable.ShouldBeTrue();
        read.Value.ShouldBeNull();
        (await SecretsFor("alice").GetAsync(AhaSettings.ApiKeySecret, Ct)).Value.ShouldBe(Secret);
    }

    [Fact]
    public async Task A_secret_written_under_another_key_ring_is_unreadable_and_gives_no_value()
    {
        await SecretsFor("alice").SetAsync(AhaSettings.ApiKeySecret, Secret, Ct);
        var otherKeys = new EphemeralDataProtectionProvider();

        var read = await SecretsFor("alice", otherKeys).GetAsync(AhaSettings.ApiKeySecret, Ct);

        read.Unreadable.ShouldBeTrue();
        read.Value.ShouldBeNull();
    }

    [Fact]
    public async Task Removing_a_secret_deletes_it_from_the_browser()
    {
        var secrets = SecretsFor("alice");
        await secrets.SetAsync(AhaSettings.ApiKeySecret, Secret, Ct);
        await secrets.SetAsync(ConfluenceSettings.ApiTokenSecret, "confluence-value", Ct);

        await secrets.RemoveAsync(AhaSettings.ApiKeySecret, Ct);

        _browser.Items.Keys.ShouldBe(["kvasir.confluence-api-token"]);
        var read = await secrets.GetAsync(AhaSettings.ApiKeySecret, Ct);
        read.Value.ShouldBeNull();
        read.Unreadable.ShouldBeFalse();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task An_empty_secret_is_refused_and_nothing_is_stored(string value)
    {
        await Should.ThrowAsync<ArgumentException>(() => SecretsFor("alice").SetAsync(AhaSettings.ApiKeySecret, value, Ct));

        _browser.Items.ShouldBeEmpty();
    }

    private sealed class FixedUser(string id) : IUserContext
    {
        public bool IsHosted => true;

        public ValueTask<UserIdentity> GetAsync(CancellationToken cancellationToken) => ValueTask.FromResult(new UserIdentity(id, id));
    }

    /// <summary>The browser's localStorage, as far as <see cref="ProtectedLocalStorage"/> uses it.</summary>
    private sealed class BrowserLocalStorage : IJSRuntime
    {
        public Dictionary<string, string> Items { get; } = [];

        [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "BL0016", Justification = "This is the fake browser itself, passing the call on to its other overload.")]
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) => InvokeAsync<TValue>(identifier, CancellationToken.None, args);

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args)
        {
            var key = (string)args![0]!;
            object? result = null;
            switch (identifier)
            {
                case "localStorage.setItem":
                    Items[key] = (string)args[1]!;
                    break;
                case "localStorage.getItem":
                    result = Items.GetValueOrDefault(key);
                    break;
                case "localStorage.removeItem":
                    Items.Remove(key);
                    break;
                default:
                    throw new NotSupportedException($"The fake browser has no '{identifier}'.");
            }

            return ValueTask.FromResult((TValue)result!);
        }
    }
}
