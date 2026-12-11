using System.Reflection;
using Kvasir.Core.Publish;

namespace Kvasir.Web.Hosting;

/// <summary>
/// What this copy of Kvasir is: its version, the commit it was built from, and where its source
/// is. All three are set when Kvasir is built (<c>Directory.Build.props</c>), never by a user.
/// </summary>
/// <param name="Version">The version, such as <c>0.1.0</c>.</param>
/// <param name="Commit">The first characters of the commit the build was made from, when the build knew it.</param>
/// <param name="RepositoryUrl">A plain https address of the repository, or null when none was set.</param>
public sealed record AppInfo(string Version, string? Commit, string? RepositoryUrl)
{
    /// <summary>The name the build gives the repository's address in the assembly.</summary>
    public const string RepositoryKey = "RepositoryUrl";

    private const int CommitChars = 7;

    public static AppInfo From(Assembly assembly)
    {
        var informational = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        var repository = assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(m => string.Equals(m.Key, RepositoryKey, StringComparison.Ordinal))?.Value;
        return From(informational, repository);
    }

    /// <summary>Reads a version as the build writes it: the version, then <c>+</c> and the commit when it is known.</summary>
    public static AppInfo From(string? informationalVersion, string? repositoryUrl)
    {
        var text = informationalVersion?.Trim() ?? "";
        var plus = text.IndexOf('+', StringComparison.Ordinal);
        var version = plus < 0 ? text : text[..plus];
        var rest = plus < 0 ? "" : text[(plus + 1)..];

        // A commit id is hexadecimal. Anything else after the plus is some other build label, and is not shown as one.
        var hex = new string([.. rest.TakeWhile(char.IsAsciiHexDigit)]);
        var commit = hex.Length >= CommitChars && hex.Length == rest.Length ? hex[..CommitChars].ToLowerInvariant() : null;

        return new AppInfo(version.Length > 0 ? version : "unknown", commit, SafeLinks.HttpsOrNull(repositoryUrl));
    }
}
