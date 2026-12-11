using Kvasir.Integrations;
using Kvasir.Web.Services;
using static Kvasir.Web.Text.Ui;

namespace Kvasir.Web.Modules.GitHub;

/// <summary>
/// The user's connection to GitHub: a token in their browser, nothing else. GitHub means
/// github.com; there is no site to choose. The token is read for one call at a time.
/// </summary>
public sealed class GitHubConnection(IUserSecrets secrets) : IToolConnection
{
    public const string ModuleId = "github";

    public string Id => ModuleId;

    public string Name => "GitHub";

    public string Summary => T["Pick up an issue or pull request by its link, and read files from github.com as context."];

    public Type Panel => typeof(GitHubConnectionPanel);

    /// <summary>Connected means a token is saved in this browser.</summary>
    public async Task<ConnectionStatus> StatusAsync(CancellationToken cancellationToken)
    {
        var token = await secrets.GetAsync(GitHubSettings.TokenSecret, cancellationToken).ConfigureAwait(false);
        return token switch
        {
            { Unreadable: true } => new ConnectionStatus(true, T["Your saved GitHub token can't be read any more. Enter it again to read from GitHub."]),
            { Value: null } => new ConnectionStatus(false),
            _ => new ConnectionStatus(true),
        };
    }

    /// <summary>The token for one call, or why there isn't one.</summary>
    public async Task<Connection<GitHubCredential>> CredentialAsync(CancellationToken cancellationToken)
    {
        var token = await secrets.GetAsync(GitHubSettings.TokenSecret, cancellationToken).ConfigureAwait(false);
        return token switch
        {
            { Unreadable: true } => new(null, T["Your saved GitHub token can't be read any more. Open Settings and enter it again."]),
            { Value: null } => new(null, T["GitHub isn't connected yet. Open Settings and enter a GitHub token."]),
            _ => new(new GitHubCredential(token.Value), null),
        };
    }
}
