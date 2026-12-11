using System.Collections.Concurrent;

namespace Kvasir.Core.Knowledge;

/// <summary>
/// The repo's <c>prompts/</c> and <c>templates/</c> folders, copied next to the app. The skills and
/// the app read the same files. It holds no knowledge about anyone's platform: reference notes are
/// the user's own, and come from their context sources.
/// </summary>
public sealed class ContentLibrary
{
    private readonly ConcurrentDictionary<string, string> _cache = new(StringComparer.OrdinalIgnoreCase);

    public ContentLibrary(string root)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        Root = root;
        if (!File.Exists(Path.Combine(root, "prompts", "core-rules.md")))
        {
            throw new DirectoryNotFoundException($"Kvasir's prompt files were not found under '{root}'.");
        }
    }

    public string Root { get; }

    /// <summary>Reads a file relative to the content root, e.g. <c>prompts/core-rules.md</c>.</summary>
    public string Read(string relativePath)
    {
        return _cache.GetOrAdd(relativePath, p =>
        {
            var full = Path.GetFullPath(Path.Combine(Root, p));

            // The root with its trailing separator, so a sibling folder whose name starts the same doesn't pass.
            var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Root)) + Path.DirectorySeparatorChar;
            if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            {
                throw new ArgumentException($"'{p}' is outside the content folder.", nameof(relativePath));
            }

            return File.Exists(full) ? File.ReadAllText(full) : string.Empty;
        });
    }

    public bool Exists(string relativePath) => File.Exists(Path.Combine(Root, relativePath));
}
