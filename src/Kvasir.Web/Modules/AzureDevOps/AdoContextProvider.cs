using System.Globalization;
using Kvasir.Core.Context;
using Kvasir.Integrations;
using static Kvasir.Web.Text.Ui;

namespace Kvasir.Web.Modules.AzureDevOps;

/// <summary>
/// An Azure DevOps work item as context: the item, then each work item directly under it, one
/// document each. They are read with the user's own token from the organisation they connected,
/// only when they press Add or Refresh. The pasted link is never requested; only the organisation
/// and the number are taken out of it. Kvasir never writes to Azure DevOps.
/// </summary>
public sealed class AdoContextProvider(IAdoClient ado, AdoConnection connection) : ILinkContextProvider
{
    public const string WorkItemKind = "ado-work-item";

    public string Id => AdoConnection.ModuleId;

    public string Name => "Azure DevOps";

    public string LinkLabel => T["Link to a work item in Azure DevOps"];

    public string? ChildrenLabel => null;

    public async Task<bool> IsAvailableAsync(CancellationToken cancellationToken) =>
        (await connection.CredentialAsync(cancellationToken).ConfigureAwait(false)).Credential is not null;

    public bool Owns(string kind) => kind == WorkItemKind;

    public string KindName(string kind) => T["Azure DevOps work item"];

    public bool WithChildren(SourceItem item) => false;

    public async Task<LinkReading> ReadLinkAsync(string? link, bool withChildren, CancellationToken cancellationToken)
    {
        if (!IsOnSite(link))
        {
            return LinkReading.NotMine;
        }

        // On an Azure DevOps site, but not a work item (a repository file, a wiki page): ours to explain.
        if (!AdoLinks.TryParse(link, out var parsed))
        {
            return new LinkReading(null, T["Kvasir reads work items from Azure DevOps. Open the work item and copy the link from the address bar, or save the page as a file and upload it."]);
        }

        var connected = await connection.CredentialAsync(cancellationToken).ConfigureAwait(false);
        if (connected.Credential is not { } credential)
        {
            return new LinkReading(null, connected.Problem ?? T["Azure DevOps isn't connected yet."]);
        }

        if (!string.Equals(parsed.Organization, credential.Organization, StringComparison.Ordinal))
        {
            return new LinkReading(null, OtherOrganization(parsed.Organization, credential.Organization));
        }

        return new LinkReading(new LinkTarget(
            WorkItemKind,
            parsed.Id.ToString(CultureInfo.InvariantCulture),
            credential.Organization,
            AdoClient.WorkItemLink(credential.Organization, parsed.Id).ToString()), null);
    }

    public string? ShareLink(SourceItem item, IReadOnlyList<string> knownOrigins)
    {
        ArgumentNullException.ThrowIfNull(item);
        return Owns(item.Kind) && item.Site is { } organization && AdoOrganization.TryNormalize(organization, out _) && TryNumber(item.Reference, out var id)
            ? AdoClient.WorkItemLink(organization, id).ToString()
            : null;
    }

    public async Task<FetchOutcome> FetchAsync(
        SourceItem item, IReadOnlyList<string> knownOrigins, int maxDocuments, int maxChars, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (!Owns(item.Kind) || !TryNumber(item.Reference, out var id))
        {
            return FetchOutcome.Failed(T["Kvasir can't read this item from Azure DevOps. Remove it and add it again."]);
        }

        var limit = Math.Max(Math.Min(ContextLimits.MaxTreePages, maxDocuments), 0);
        if (limit == 0)
        {
            return FetchOutcome.Failed(T["This source has no room for more documents."]);
        }

        var connected = await connection.CredentialAsync(cancellationToken).ConfigureAwait(false);
        if (connected.Credential is not { } credential)
        {
            return FetchOutcome.Failed(connected.Problem ?? T["Azure DevOps isn't connected yet."]);
        }

        // A number means a different work item in every organisation: one added from another is not read here.
        if (item.Site is { } organization && !string.Equals(organization, credential.Organization, StringComparison.Ordinal))
        {
            return FetchOutcome.Failed(OtherOrganization(organization, credential.Organization));
        }

        try
        {
            var workItem = await ado.GetWorkItemAsync(credential, id, cancellationToken).ConfigureAwait(false);
            var all = new[] { workItem }.Concat(workItem.Children).ToList();
            var documents = all.Take(limit).Select(w => Document(w, maxChars)).ToList();
            return new FetchOutcome(
                documents,
                documents[0].Title,
                Capped: all.Count > limit,
                Site: credential.Organization,
                Link: workItem.Url.ToString());
        }
        catch (IntegrationException ex)
        {
            return FetchOutcome.Failed(ex.Message);
        }
    }

    /// <summary>One work item as plain text: its kind, number, title and state, then its texts.</summary>
    internal static FetchedDocument Document(AdoWorkItem item, int maxChars)
    {
        var number = item.Id.ToString(CultureInfo.InvariantCulture);
        var kind = string.IsNullOrWhiteSpace(item.Type) ? "Work item" : item.Type;
        var parts = new List<string> { string.IsNullOrWhiteSpace(item.State) ? $"{kind} {number}: {item.Title}" : $"{kind} {number}: {item.Title}\nState: {item.State}" };
        if (!string.IsNullOrWhiteSpace(item.DescriptionText))
        {
            parts.Add(item.DescriptionText.Trim());
        }

        if (!string.IsNullOrWhiteSpace(item.AcceptanceCriteriaText))
        {
            parts.Add($"Acceptance criteria:\n{item.AcceptanceCriteriaText.Trim()}");
        }

        var text = string.Join("\n\n", parts);
        var cut = text.Length > maxChars;
        return new FetchedDocument($"{number} {item.Title}".Trim(), item.Url.ToString(), cut ? text[..maxChars] : text, cut);
    }

    /// <summary>A stored work item number: digits only, above zero, as the link parser takes them.</summary>
    private static bool TryNumber(string? text, out int id)
    {
        id = 0;
        return text is { Length: > 0 and <= 10 } && text.All(char.IsAsciiDigit)
            && int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out id) && id > 0;
    }

    private static bool IsOnSite(string? link) =>
        IdeaLinks.HostOf(link) is { } host && (host == AdoOrganization.Host || host.EndsWith(AdoOrganization.OldHostSuffix, StringComparison.Ordinal));

    private static string OtherOrganization(string theirs, string mine) =>
        T.Format("That is in {0}, but you are connected to {1}. Kvasir only reads work items from the organisation you connected.", theirs, mine);
}
