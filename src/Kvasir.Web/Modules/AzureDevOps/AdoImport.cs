using System.Globalization;
using Kvasir.Integrations;
using static Kvasir.Web.Text.Ui;

namespace Kvasir.Web.Modules.AzureDevOps;

/// <summary>
/// Reads an existing work item, by a link to it, to start a Kvasir feature from. What it read is
/// handed over as text to cite, never as brief lines. Kvasir only reads from Azure DevOps; it never
/// changes anything there, and it never requests the link that was pasted.
/// </summary>
public sealed class AdoImport(IAdoClient ado, AdoConnection connection) : IIdeaImport
{
    public string Id => AdoConnection.ModuleId;

    public string Name => "Azure DevOps";

    /// <summary>Reading needs the organisation and a readable token.</summary>
    public async Task<bool> IsAvailableAsync(CancellationToken cancellationToken) =>
        (await connection.CredentialAsync(cancellationToken).ConfigureAwait(false)).Credential is not null;

    public bool Recognises(string input) => AdoLinks.TryParse(input, out _);

    public bool IsOnSite(string input) =>
        IdeaLinks.HostOf(input) is { } host && (host == AdoOrganization.Host || host.EndsWith(AdoOrganization.OldHostSuffix, StringComparison.Ordinal));

    public async Task<IdeaRead> ReadAsync(string input, CancellationToken cancellationToken)
    {
        if (!AdoLinks.TryParse(input, out var link))
        {
            return IdeaRead.Failed(T["That doesn't look like a link to a work item. Open the work item in Azure DevOps and copy the link from the address bar."]);
        }

        var credential = await connection.CredentialAsync(cancellationToken).ConfigureAwait(false);
        if (credential.Credential is null)
        {
            return IdeaRead.Failed(credential.Problem!);
        }

        // A number means a different work item in every organisation, so a link to another one is refused, not read here.
        if (!string.Equals(link.Organization, credential.Credential.Organization, StringComparison.Ordinal))
        {
            return IdeaRead.Failed(
                T.Format("That is in {0}, but you are connected to {1}. Kvasir only reads work items from the organisation you connected.", link.Organization, credential.Credential.Organization));
        }

        try
        {
            var item = await ado.GetWorkItemAsync(credential.Credential, link.Id, cancellationToken).ConfigureAwait(false);
            return new IdeaRead(ToIdea(item), null);
        }
        catch (IntegrationException ex)
        {
            return IdeaRead.Failed(ex.Message);
        }
    }

    /// <summary>What Kvasir starts the feature from: the work item's texts, those of the items under it, and its link.</summary>
    public static ImportedIdea ToIdea(AdoWorkItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        var number = item.Id.ToString(CultureInfo.InvariantCulture);
        var origin = $"Azure DevOps {number}";

        var texts = new List<ImportedText>
        {
            new("Work item", origin, Heading(item)),
            new("Description", origin, item.DescriptionText),
            new("Acceptance criteria", origin, item.AcceptanceCriteriaText),
        };
        foreach (var child in item.Children)
        {
            var label = string.IsNullOrWhiteSpace(child.Type) ? "Child" : child.Type;
            texts.Add(new ImportedText(
                $"{label}: {child.Title}",
                $"Azure DevOps {child.Id.ToString(CultureInfo.InvariantCulture)}",
                string.Join("\n", new[] { Heading(child), child.DescriptionText, child.AcceptanceCriteriaText }.Where(t => !string.IsNullOrWhiteSpace(t)))));
        }

        return new ImportedIdea(
            string.IsNullOrWhiteSpace(item.Title) ? $"Work item {number}" : item.Title.Trim(),
            $"work item {number} from Azure DevOps",
            texts,
            item.Url.ToString(),
            new Dictionary<string, string> { [AdoSettings.WorkItemExtra] = number });
    }

    /// <summary>"Feature 12: title", then its state, so the check can see where the work item stands.</summary>
    private static string Heading(AdoWorkItem item)
    {
        var kind = string.IsNullOrWhiteSpace(item.Type) ? "Work item" : item.Type;
        var heading = $"{kind} {item.Id.ToString(CultureInfo.InvariantCulture)}: {item.Title}";
        return string.IsNullOrWhiteSpace(item.State) ? heading : $"{heading}\nState: {item.State}";
    }
}
