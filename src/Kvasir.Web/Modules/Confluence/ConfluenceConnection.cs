using Kvasir.Core.Settings;
using Kvasir.Integrations;
using Kvasir.Web.Services;
using static Kvasir.Web.Text.Ui;

namespace Kvasir.Web.Modules.Confluence;

/// <summary>
/// The user's connection to Confluence: a site and an email in their settings, an API token in
/// their browser. They are put together for one call at a time; nothing is cached.
/// </summary>
public sealed class ConfluenceConnection(IUserSettingsStore settings, IUserSecrets secrets) : IToolConnection
{
    public const string ModuleId = "confluence";

    public string Id => ModuleId;

    public string Name => "Confluence";

    public string Summary => T["Create a page from the finished brief, and use Confluence pages as context."];

    public Type Panel => typeof(ConfluenceConnectionPanel);

    /// <summary>True when a site and an email are saved. Reads the settings only.</summary>
    public async Task<bool> HasSiteAsync(CancellationToken cancellationToken)
    {
        var current = await settings.LoadAsync(cancellationToken).ConfigureAwait(false);
        return SiteNames.TryNormalize(ConfluenceSettings.Site(current), ConfluenceSite.Suffix, out _)
               && ConfluenceSettings.Email(current) is not null;
    }

    /// <summary>Connected means a site, an email and a readable token.</summary>
    public async Task<ConnectionStatus> StatusAsync(CancellationToken cancellationToken)
    {
        if (!await HasSiteAsync(cancellationToken).ConfigureAwait(false))
        {
            return new ConnectionStatus(false);
        }

        var token = await secrets.GetAsync(ConfluenceSettings.ApiTokenSecret, cancellationToken).ConfigureAwait(false);
        return token switch
        {
            { Unreadable: true } => new ConnectionStatus(false, T["Your saved API token can't be read any more. Enter it again."]),
            { Value: null } => new ConnectionStatus(false, T["There is no API token in this browser. Enter it to finish connecting."]),
            _ => new ConnectionStatus(true),
        };
    }

    /// <summary>The site, email and token for one call, or why there isn't one.</summary>
    public async Task<Connection<ConfluenceCredential>> CredentialAsync(CancellationToken cancellationToken)
    {
        var current = await settings.LoadAsync(cancellationToken).ConfigureAwait(false);
        if (!SiteNames.TryNormalize(ConfluenceSettings.Site(current), ConfluenceSite.Suffix, out var site)
            || ConfluenceSettings.Email(current) is not { } email)
        {
            return new(null, T["Confluence isn't connected yet. Open Settings and enter your Confluence site, email and API token."]);
        }

        var token = await secrets.GetAsync(ConfluenceSettings.ApiTokenSecret, cancellationToken).ConfigureAwait(false);
        return token switch
        {
            { Unreadable: true } => new(null, T["Your saved Confluence API token can't be read any more. Open Settings and enter it again."]),
            { Value: null } => new(null, T["There is no Confluence API token in this browser. Open Settings and enter it."]),
            _ => new(new ConfluenceCredential(site, email.Trim(), token.Value), null),
        };
    }
}
