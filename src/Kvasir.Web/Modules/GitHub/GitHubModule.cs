using Kvasir.Core.Context;
using Kvasir.Integrations;

namespace Kvasir.Web.Modules.GitHub;

/// <summary>
/// GitHub (github.com), as a module: a connection in Settings, reading an issue or pull request by
/// its link when a feature is picked up, and files, folders and issues as context. It only reads.
/// The client that calls GitHub is in <c>Kvasir.Integrations/GitHub</c>.
/// </summary>
public static class GitHubModule
{
    // "GitHub Copilot", one of the AI providers, is not this module, so its name is left out.
    public static KvasirModule Definition { get; } = new(
        GitHubConnection.ModuleId,
        "GitHub",
        [@"github\.com", @"\bGitHub\b(?![\s.]?Copilot)", @"\bGitHub(?=[A-Z])(?!Copilot)"],
        Register);

    private static void Register(IServiceCollection services)
    {
        services.AddToolClient<IGitHubClient, GitHubClient>();
        services.AddScoped<GitHubConnection>();
        services.AddScoped<IToolConnection>(sp => sp.GetRequiredService<GitHubConnection>());
        services.AddScoped<GitHubImport>();
        services.AddScoped<IIdeaImport>(sp => sp.GetRequiredService<GitHubImport>());
        services.AddScoped<ILinkContextProvider, GitHubContextProvider>();
    }
}
