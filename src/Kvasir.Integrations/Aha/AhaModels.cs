namespace Kvasir.Integrations;

/// <summary>What is needed to read from one Aha site: the site name ("acme" for acme.aha.io) and the user's API key.</summary>
public sealed record AhaCredential(string Site, string ApiKey);

/// <summary>The Aha user an API key belongs to.</summary>
public sealed record AhaUser(string Name, string? Email);

/// <summary>One requirement under an Aha feature, with its description as plain text.</summary>
public sealed record AhaRequirement(string ReferenceNum, string Name, string Text);

/// <summary>An Aha feature with its description as plain text, its web link and its requirements.</summary>
public sealed record AhaFeature(
    string ReferenceNum,
    string Name,
    string DescriptionText,
    Uri Url,
    IReadOnlyList<AhaRequirement> Requirements);

/// <summary>Reads from Aha. Kvasir never writes to Aha.</summary>
public interface IAhaClient
{
    /// <summary>Gets the user the API key belongs to. Used to check that the site name and key work.</summary>
    Task<AhaUser> GetCurrentUserAsync(AhaCredential credential, CancellationToken cancellationToken);

    /// <summary>Gets one feature by its key, for example "APP-123".</summary>
    Task<AhaFeature> GetFeatureAsync(AhaCredential credential, string key, CancellationToken cancellationToken);
}
