namespace Kvasir.Web.Modules.Confluence;

/// <summary>The developers' design on a Confluence page of its own, under the feature's page.</summary>
public sealed class ConfluenceDesignShare(ConfluenceConnection connection) : IDesignShare
{
    public string Id => ConfluenceConnection.ModuleId;

    public Type Panel => typeof(ConfluenceDesignTab);

    public async Task<bool> IsAvailableAsync(CancellationToken cancellationToken) =>
        (await connection.CredentialAsync(cancellationToken).ConfigureAwait(false)).Credential is not null;
}
