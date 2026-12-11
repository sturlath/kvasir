using Kvasir.Core.Settings;
using Kvasir.Integrations;
using Kvasir.Web.Services;
using static Kvasir.Web.Text.Ui;

namespace Kvasir.Web.Modules.AzureDevOps;

/// <summary>
/// The user's connection to Azure DevOps: an organisation in their settings and a personal access
/// token in their browser. The two are put together for one call at a time; nothing is cached.
/// </summary>
public sealed class AdoConnection(IUserSettingsStore settings, IUserSecrets secrets) : IToolConnection
{
    public const string ModuleId = "azure-devops";

    public string Id => ModuleId;

    public string Name => "Azure DevOps";

    public string Summary => T["Pick up a work item by its link and check it with Kvasir. Read work items as context."];

    public Type Panel => typeof(AdoConnectionPanel);

    /// <summary>The saved organisation, or null. Reads the settings only.</summary>
    public async Task<string?> OrganizationAsync(CancellationToken cancellationToken)
    {
        var current = await settings.LoadAsync(cancellationToken).ConfigureAwait(false);
        return AdoOrganization.TryNormalize(AdoSettings.Organization(current), out var organization) ? organization : null;
    }

    /// <summary>Connected means an organisation is saved. Without a token, it says reading is off.</summary>
    public async Task<ConnectionStatus> StatusAsync(CancellationToken cancellationToken)
    {
        if (await OrganizationAsync(cancellationToken).ConfigureAwait(false) is null)
        {
            return new ConnectionStatus(false);
        }

        var token = await secrets.GetAsync(AdoSettings.TokenSecret, cancellationToken).ConfigureAwait(false);
        return token switch
        {
            { Unreadable: true } => new ConnectionStatus(true, T["Your saved personal access token can't be read any more. Enter it again to read work items."]),
            { Value: null } => new ConnectionStatus(true, T["No personal access token is saved, so Kvasir can't read work items."]),
            _ => new ConnectionStatus(true),
        };
    }

    /// <summary>The organisation and the token for one call, or why there isn't one.</summary>
    public async Task<Connection<AdoCredential>> CredentialAsync(CancellationToken cancellationToken)
    {
        if (await OrganizationAsync(cancellationToken).ConfigureAwait(false) is not { } organization)
        {
            return new(null, T["Azure DevOps isn't connected yet. Open Settings and enter your organisation and a personal access token."]);
        }

        var token = await secrets.GetAsync(AdoSettings.TokenSecret, cancellationToken).ConfigureAwait(false);
        return token switch
        {
            { Unreadable: true } => new(null, T["Your saved Azure DevOps token can't be read any more. Open Settings and enter it again."]),
            { Value: null } => new(null, T["There is no Azure DevOps token in this browser. Open Settings and enter it."]),
            _ => new(new AdoCredential(organization, token.Value), null),
        };
    }
}
