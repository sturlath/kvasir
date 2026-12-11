using Kvasir.Core.Context;
using Kvasir.Integrations;
using static Kvasir.Web.Text.Ui;

namespace Kvasir.Web.Modules.Aha;

/// <summary>
/// An Aha feature as context: its name, description and requirements, read with the user's own API
/// key from the site they connected, only when they press Add or Refresh. The pasted link is never
/// requested; only the feature key is taken out of it. Kvasir never writes to Aha.
/// </summary>
public sealed class AhaContextProvider(IAhaClient aha, AhaConnection connection) : ILinkContextProvider
{
    public const string FeatureKind = "aha-feature";

    public string Id => AhaConnection.ModuleId;

    public string Name => "Aha";

    public string LinkLabel => T["Link to a feature in Aha"];

    public string? ChildrenLabel => null;

    public async Task<bool> IsAvailableAsync(CancellationToken cancellationToken) =>
        (await connection.CredentialAsync(cancellationToken).ConfigureAwait(false)).Credential is not null;

    public bool Owns(string kind) => kind == FeatureKind;

    public string KindName(string kind) => T["Aha feature"];

    public bool WithChildren(SourceItem item) => false;

    public async Task<LinkReading> ReadLinkAsync(string? link, bool withChildren, CancellationToken cancellationToken)
    {
        // A bare key is not a link, and a link on another site is someone else's to read.
        if (!IdeaLinks.IsLink(link) || !IdeaLinks.IsOnSuffix(link, AhaSite.Suffix))
        {
            return LinkReading.NotMine;
        }

        if (!AhaLinks.TryParse(link, out var parsed) || parsed.Site is null)
        {
            return new LinkReading(null, T["Kvasir can't find a feature in that Aha link. Open the feature in Aha and copy the address from the browser."]);
        }

        var connected = await connection.CredentialAsync(cancellationToken).ConfigureAwait(false);
        if (connected.Credential is not { } credential)
        {
            return new LinkReading(null, connected.Problem ?? T["Aha isn't connected yet."]);
        }

        if (!string.Equals(parsed.Site, credential.Site, StringComparison.Ordinal))
        {
            return new LinkReading(null, OtherSite(parsed.Site, credential.Site));
        }

        return new LinkReading(new LinkTarget(FeatureKind, parsed.Key, credential.Site, AhaClient.FeatureLink(credential.Site, parsed.Key).ToString()), null);
    }

    public string? ShareLink(SourceItem item, IReadOnlyList<string> knownOrigins)
    {
        ArgumentNullException.ThrowIfNull(item);
        return Owns(item.Kind) && item.Site is { } site && SiteNames.TryNormalize(site, AhaSite.Suffix, out _) && AhaClient.IsFeatureKey(item.Reference)
            ? AhaClient.FeatureLink(site, item.Reference).ToString()
            : null;
    }

    public async Task<FetchOutcome> FetchAsync(
        SourceItem item, IReadOnlyList<string> knownOrigins, int maxDocuments, int maxChars, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (!Owns(item.Kind) || !AhaClient.IsFeatureKey(item.Reference))
        {
            return FetchOutcome.Failed(T["Kvasir can't read this item from Aha. Remove it and add it again."]);
        }

        if (maxDocuments < 1)
        {
            return FetchOutcome.Failed(T["This source has no room for more documents."]);
        }

        var connected = await connection.CredentialAsync(cancellationToken).ConfigureAwait(false);
        if (connected.Credential is not { } credential)
        {
            return FetchOutcome.Failed(connected.Problem ?? T["Aha isn't connected yet."]);
        }

        // A key means a different feature on every site: one added from another site is not read here.
        if (item.Site is { } site && !string.Equals(site, credential.Site, StringComparison.Ordinal))
        {
            return FetchOutcome.Failed(OtherSite(site, credential.Site));
        }

        try
        {
            var feature = await aha.GetFeatureAsync(credential, item.Reference, cancellationToken).ConfigureAwait(false);
            var title = string.IsNullOrWhiteSpace(feature.Name) ? feature.ReferenceNum : $"{feature.ReferenceNum} {feature.Name}";
            var text = Text(feature);
            var cut = text.Length > maxChars;
            return new FetchOutcome(
                [new FetchedDocument(title, feature.Url.ToString(), cut ? text[..maxChars] : text, cut)],
                title,
                Site: credential.Site,
                Link: feature.Url.ToString());
        }
        catch (IntegrationException ex)
        {
            return FetchOutcome.Failed(ex.Message);
        }
    }

    /// <summary>The feature as plain text: its name, its description, then each requirement.</summary>
    internal static string Text(AhaFeature feature)
    {
        var parts = new List<string> { $"Feature {feature.ReferenceNum}: {feature.Name}" };
        if (!string.IsNullOrWhiteSpace(feature.DescriptionText))
        {
            parts.Add(feature.DescriptionText.Trim());
        }

        foreach (var requirement in feature.Requirements.Take(AhaImport.MaxRequirements))
        {
            parts.Add(string.IsNullOrWhiteSpace(requirement.Text)
                ? $"Requirement {requirement.ReferenceNum}: {requirement.Name}"
                : $"Requirement {requirement.ReferenceNum}: {requirement.Name}\n{requirement.Text.Trim()}");
        }

        return string.Join("\n\n", parts);
    }

    private static string OtherSite(string theirs, string mine) =>
        T.Format("That is on {0}.{1}, but you are connected to {2}.{1}. Kvasir only reads features from the account you connected.", theirs, AhaSite.Suffix, mine);
}
