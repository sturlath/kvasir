using Kvasir.Integrations;
using Kvasir.Web.Services;
using static Kvasir.Web.Text.Ui;

namespace Kvasir.Web.Modules.GitLab;

/// <summary>
/// The user's connection to GitLab: a token in their browser, nothing else. GitLab means
/// gitlab.com; there is no site to choose. The token is read for one call at a time.
/// </summary>
public sealed class GitLabConnection(IUserSecrets secrets) : IToolConnection
{
    public const string ModuleId = "gitlab";

    public string Id => ModuleId;

    public string Name => "GitLab";

    public string Summary => T["Pick up an issue or merge request by its link, and read files from gitlab.com as context."];

    public Type Panel => typeof(GitLabConnectionPanel);

    /// <summary>Connected means a token is saved in this browser.</summary>
    public async Task<ConnectionStatus> StatusAsync(CancellationToken cancellationToken)
    {
        var token = await secrets.GetAsync(GitLabSettings.TokenSecret, cancellationToken).ConfigureAwait(false);
        return token switch
        {
            { Unreadable: true } => new ConnectionStatus(true, T["Your saved GitLab token can't be read any more. Enter it again to read from GitLab."]),
            { Value: null } => new ConnectionStatus(false),
            _ => new ConnectionStatus(true),
        };
    }

    /// <summary>The token for one call, or why there isn't one.</summary>
    public async Task<Connection<GitLabCredential>> CredentialAsync(CancellationToken cancellationToken)
    {
        var token = await secrets.GetAsync(GitLabSettings.TokenSecret, cancellationToken).ConfigureAwait(false);
        return token switch
        {
            { Unreadable: true } => new(null, T["Your saved GitLab token can't be read any more. Open Settings and enter it again."]),
            { Value: null } => new(null, T["GitLab isn't connected yet. Open Settings and enter a GitLab token."]),
            _ => new(new GitLabCredential(token.Value), null),
        };
    }
}
