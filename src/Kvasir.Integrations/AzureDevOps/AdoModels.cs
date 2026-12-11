namespace Kvasir.Integrations;

/// <summary>What is needed to read from one Azure DevOps organisation: its name and the user's personal access token.</summary>
public sealed record AdoCredential(string Organization, string Token);

/// <summary>The Azure DevOps user a token belongs to.</summary>
public sealed record AdoUser(string Name);

/// <summary>A work item with its texts as plain text, its web link and the work items under it.</summary>
/// <param name="Children">The work items directly under it; empty for a child itself.</param>
public sealed record AdoWorkItem(
    int Id,
    string Type,
    string State,
    string Title,
    string DescriptionText,
    string AcceptanceCriteriaText,
    Uri Url,
    IReadOnlyList<AdoWorkItem> Children);

/// <summary>Reads from Azure DevOps. Kvasir never writes to Azure DevOps.</summary>
public interface IAdoClient
{
    /// <summary>Gets the user the token belongs to. Used to check that the organisation and token work.</summary>
    Task<AdoUser> GetCurrentUserAsync(AdoCredential credential, CancellationToken cancellationToken);

    /// <summary>Gets one work item by its number, with the work items directly under it.</summary>
    Task<AdoWorkItem> GetWorkItemAsync(AdoCredential credential, int id, CancellationToken cancellationToken);
}
