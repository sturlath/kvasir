using Kvasir.Core.Brief;
using Kvasir.Core.Settings;

namespace Kvasir.Core.Publish;

/// <summary>
/// A Markdown file made from the brief. On the user's own computer it is rewritten in the feature's
/// folder on every save; in the Export step it can be read, copied and downloaded. It is built
/// from a <see cref="ConfirmedBrief"/> only.
/// </summary>
public interface IBriefFile
{
    /// <summary>A plain file name ending in <c>.md</c>, such as <c>planning-page.md</c>. It never changes.</summary>
    string FileName { get; }

    /// <summary>What the file is, for the screen.</summary>
    string Title { get; }

    /// <summary>One sentence: what the file is for.</summary>
    string Description { get; }

    /// <summary>True when the user wants this file.</summary>
    bool IsOn(KvasirSettings settings);

    /// <summary>
    /// True when this brief has what the file is for. A file that does not apply is not written
    /// and not offered, and one that was written before is removed.
    /// </summary>
    bool AppliesTo(ConfirmedBrief brief) => true;

    MarkdownDocument Build(ConfirmedBrief brief);
}

/// <summary><c>brief.md</c>: the working brief with its sources.</summary>
public sealed class BriefFile : IBriefFile
{
    public string FileName => BriefMarkdownRenderer.FileName;

    public string Title => "Brief";

    public string Description => "The confirmed lines with their sources, the challenge log and the technical notes.";

    public bool IsOn(KvasirSettings settings) => true;

    public MarkdownDocument Build(ConfirmedBrief brief) => BriefMarkdownRenderer.Build(brief);
}

/// <summary><c>planning-page.md</c>: the brief laid out for the team that plans the work.</summary>
public sealed class PlanningPageFile : IBriefFile
{
    public string FileName => PlanningPage.FileName;

    public string Title => "Planning page";

    public string Description => "The brief laid out for the team that plans the work, without source tags. Paste it into any wiki or planning tool.";

    public bool IsOn(KvasirSettings settings) => true;

    public MarkdownDocument Build(ConfirmedBrief brief) => PlanningPage.Build(brief);
}

/// <summary>The rules every brief file's name keeps.</summary>
public static class BriefFileNames
{
    /// <summary>
    /// True for a plain file name ending in <c>.md</c>: no folder, no "..", nothing Windows
    /// refuses, and not the feature's own <c>session.json</c>.
    /// </summary>
    public static bool IsValid(string? name) =>
        !string.IsNullOrWhiteSpace(name)
        && name.EndsWith(".md", StringComparison.OrdinalIgnoreCase)
        && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0
        && name.IndexOfAny(['/', '\\', ':']) < 0
        && !name.Contains("..", StringComparison.Ordinal)
        && name.Trim() == name;
}
