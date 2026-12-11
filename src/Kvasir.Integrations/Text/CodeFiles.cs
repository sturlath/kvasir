namespace Kvasir.Integrations;

/// <summary>
/// The kinds of source code Kvasir reads as plain text: from an upload, or from a folder of a
/// repository. Settings and data files (.json, .yaml, .xml, .env, .config) are left out on purpose:
/// they are where keys and passwords tend to be written down.
/// </summary>
public static class CodeFiles
{
    /// <summary>File endings, lower-case with the dot.</summary>
    public static IReadOnlyList<string> Extensions { get; } =
    [
        ".cs", ".fs", ".vb", ".razor", ".cshtml",
        ".ts", ".tsx", ".js", ".jsx", ".mjs", ".vue", ".svelte",
        ".py", ".java", ".kt", ".go", ".rs", ".rb", ".php", ".swift",
        ".c", ".h", ".cpp", ".hpp",
        ".sql", ".css", ".scss",
        ".sh", ".ps1", ".proto", ".graphql",
    ];

    /// <summary>True for a file name that ends in one of <see cref="Extensions"/>.</summary>
    public static bool IsCode(string fileName)
    {
        ArgumentNullException.ThrowIfNull(fileName);
        return Extensions.Contains(Path.GetExtension(fileName).ToLowerInvariant());
    }
}
