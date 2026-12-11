using Kvasir.Integrations;
using static Kvasir.Web.Text.Ui;

namespace Kvasir.Web.Modules.Aha;

/// <summary>An Aha feature that was read, or why it couldn't be.</summary>
public sealed record AhaFetch(AhaFeature? Feature, string? Problem);

/// <summary>
/// Reads an existing Aha feature, by its key or a link to it, to start a Kvasir feature from. What
/// it read is handed over as text to cite, never as brief lines. Kvasir only reads from Aha; it
/// never changes anything there, and it never requests the link that was pasted.
/// </summary>
public sealed class AhaImport(IAhaClient aha, AhaConnection connection) : IIdeaImport
{
    internal const int MaxRequirements = 30;

    public string Id => AhaConnection.ModuleId;

    public string Name => "Aha";

    /// <summary>Importing needs the account name and a readable API key.</summary>
    public async Task<bool> IsAvailableAsync(CancellationToken cancellationToken) =>
        (await connection.CredentialAsync(cancellationToken).ConfigureAwait(false)).Credential is not null;

    public bool Recognises(string input) => AhaLinks.TryParse(input, out _);

    public bool IsOnSite(string input) => IdeaLinks.IsOnSuffix(input, AhaSite.Suffix);

    public async Task<IdeaRead> ReadAsync(string input, CancellationToken cancellationToken)
    {
        var fetch = await FetchAsync(input, cancellationToken).ConfigureAwait(false);
        return fetch.Feature is { } feature
            ? new IdeaRead(ToIdea(feature, string.IsNullOrWhiteSpace(feature.Name) ? feature.ReferenceNum : feature.Name), null)
            : IdeaRead.Failed(fetch.Problem ?? T["Kvasir couldn't read that feature from Aha."]);
    }

    /// <summary>Reads the feature a key or a link points at, from the site the user connected.</summary>
    public async Task<AhaFetch> FetchAsync(string? input, CancellationToken cancellationToken)
    {
        if (!AhaLinks.TryParse(input, out var link))
        {
            return new AhaFetch(null, T["That doesn't look like an Aha feature. Paste a link to the feature, or its key, like APP-123."]);
        }

        var credential = await connection.CredentialAsync(cancellationToken).ConfigureAwait(false);
        if (credential.Credential is null)
        {
            return new AhaFetch(null, credential.Problem);
        }

        // A key means a different feature on every site, so a link to another site is refused, not read here.
        if (link.Site is { } theirs && !string.Equals(theirs, credential.Credential.Site, StringComparison.Ordinal))
        {
            return new AhaFetch(null,
                T.Format("That is on {0}.{1}, but you are connected to {2}.{1}. Kvasir only reads features from the account you connected.", theirs, AhaSite.Suffix, credential.Credential.Site));
        }

        try
        {
            return new AhaFetch(await aha.GetFeatureAsync(credential.Credential, link.Key, cancellationToken).ConfigureAwait(false), null);
        }
        catch (IntegrationException ex)
        {
            return new AhaFetch(null, ex.Message);
        }
    }

    /// <summary>What Kvasir starts the feature from: the Aha texts, the link, and the title the requester approved.</summary>
    public static ImportedIdea ToIdea(AhaFeature feature, string title)
    {
        ArgumentNullException.ThrowIfNull(feature);
        ArgumentException.ThrowIfNullOrWhiteSpace(title);

        var texts = new List<ImportedText>
        {
            new("Name", $"Aha {feature.ReferenceNum}", feature.Name),
            new("Description", $"Aha {feature.ReferenceNum}", feature.DescriptionText),
        };
        foreach (var requirement in feature.Requirements.Take(MaxRequirements))
        {
            texts.Add(new ImportedText($"Requirement: {requirement.Name}", $"Aha {requirement.ReferenceNum}", $"{requirement.Name}\n{requirement.Text}"));
        }

        return new ImportedIdea(
            title.Trim(),
            $"{feature.ReferenceNum} from Aha",
            texts,
            feature.Url.ToString(),
            new Dictionary<string, string> { [AhaSettings.FeatureKeyExtra] = feature.ReferenceNum });
    }
}
