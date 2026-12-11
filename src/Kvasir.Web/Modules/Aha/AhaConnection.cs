using Kvasir.Core.Publish;
using Kvasir.Core.Settings;
using Kvasir.Integrations;
using Kvasir.Web.Services;
using static Kvasir.Web.Text.Ui;

namespace Kvasir.Web.Modules.Aha;

/// <summary>
/// The user's connection to Aha: an account name in their settings and, for importing, an API key
/// in their browser. The two are put together for one call at a time; nothing is cached.
/// </summary>
public sealed class AhaConnection(IUserSettingsStore settings, IUserSecrets secrets) : IToolConnection
{
    public const string ModuleId = "aha";

    public string Id => ModuleId;

    public string Name => "Aha";

    public string Summary => T["Pick up a feature from Aha by its link, read features as context, and copy the finished brief into Aha."];

    public Type Panel => typeof(AhaConnectionPanel);

    /// <summary>The saved account name, or null. Reads the settings only.</summary>
    public async Task<string?> SiteAsync(CancellationToken cancellationToken)
    {
        var current = await settings.LoadAsync(cancellationToken).ConfigureAwait(false);
        return SiteNames.TryNormalize(AhaSettings.Site(current), AhaSite.Suffix, out var site) ? site : null;
    }

    /// <summary>
    /// Connected means an account name is saved. The API key is only needed to import. A user who
    /// only keeps the fields as a file is not connected, and is told so.
    /// </summary>
    public async Task<ConnectionStatus> StatusAsync(CancellationToken cancellationToken)
    {
        if (await SiteAsync(cancellationToken).ConfigureAwait(false) is null)
        {
            var current = await settings.LoadAsync(cancellationToken).ConfigureAwait(false);
            return new ConnectionStatus(false, AhaSettings.FileOn(current) ? T.Format("The fields are kept as a file ({0}) with each feature.", AhaTextRenderer.FileName) : null);
        }

        var key = await secrets.GetAsync(AhaSettings.ApiKeySecret, cancellationToken).ConfigureAwait(false);
        return key switch
        {
            { Unreadable: true } => new ConnectionStatus(true, T["Your saved API key can't be read any more. Enter it again to import from Aha."]),
            { Value: null } => new ConnectionStatus(true, T["No API key is saved, so importing from Aha is off."]),
            _ => new ConnectionStatus(true),
        };
    }

    /// <summary>The account name and the API key for one call, or why there isn't one.</summary>
    public async Task<Connection<AhaCredential>> CredentialAsync(CancellationToken cancellationToken)
    {
        if (await SiteAsync(cancellationToken).ConfigureAwait(false) is not { } site)
        {
            return new(null, T["Aha isn't connected yet. Open Settings and enter your Aha account name and API key."]);
        }

        var key = await secrets.GetAsync(AhaSettings.ApiKeySecret, cancellationToken).ConfigureAwait(false);
        return key switch
        {
            { Unreadable: true } => new(null, T["Your saved Aha API key can't be read any more. Open Settings and enter it again."]),
            { Value: null } => new(null, T["There is no Aha API key in this browser. Open Settings and enter it."]),
            _ => new(new AhaCredential(site, key.Value), null),
        };
    }
}
