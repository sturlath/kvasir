using Kvasir.Core.Context;
using Kvasir.Integrations;

namespace Kvasir.Web.Modules.GitLab;

/// <summary>
/// GitLab (gitlab.com), as a module: a connection in Settings, reading an issue or merge request by
/// its link when a feature is picked up, and files, folders and issues as context. It only reads.
/// The client that calls GitLab is in <c>Kvasir.Integrations/GitLab</c>.
/// </summary>
public static class GitLabModule
{
    public static KvasirModule Definition { get; } = new(
        GitLabConnection.ModuleId,
        "GitLab",
        [@"gitlab\.com", @"\bGitLab\b", @"\bGitLab(?=[A-Z])"],
        Register);

    private static void Register(IServiceCollection services)
    {
        services.AddToolClient<IGitLabClient, GitLabClient>();
        services.AddScoped<GitLabConnection>();
        services.AddScoped<IToolConnection>(sp => sp.GetRequiredService<GitLabConnection>());
        services.AddScoped<GitLabImport>();
        services.AddScoped<IIdeaImport>(sp => sp.GetRequiredService<GitLabImport>());
        services.AddScoped<ILinkContextProvider, GitLabContextProvider>();
    }
}
