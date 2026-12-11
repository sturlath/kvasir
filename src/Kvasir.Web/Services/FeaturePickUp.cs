using Kvasir.Web.Modules;
using static Kvasir.Web.Text.Ui;

namespace Kvasir.Web.Services;

/// <summary>
/// Reads what a user gave to pick up an existing feature: a link one of their connected tools
/// can read, a link to a public web page, or the feature's text. Either way, all of
/// it becomes material for the interviewer, and nothing of it is a brief line yet.
/// </summary>
public static class FeaturePickUp
{
    public const int MaxPastedChars = 20_000;
    internal const int MaxTitleChars = 80;

    public const string PastedTitle = "Pasted text";
    public const string PastedOrigin = "Pasted by you";
    public const string PastedWhat = "text you pasted";

    public const string UnknownLink = "Kvasir can't read that link. Paste the feature's text instead.";

    /// <summary>What Kvasir says about a link to a tool the user hasn't connected. The tool is named only because they pasted its link.</summary>
    public static string NotConnected(string tool) =>
        T.Format("That is a link to {0}. Connect {0} in Settings to read it, or paste the feature's text.", tool);

    /// <summary>
    /// Reads what the user gave: a link or the feature's text.
    /// <list type="bullet">
    /// <item>A link a connected tool can read is read by that tool.</item>
    /// <item>A link on the site of a tool that isn't connected is not read: the user is told to connect it.</item>
    /// <item>Any other https link is read as a public web page, when that is switched on.</item>
    /// <item>Anything else is pasted text.</item>
    /// </list>
    /// Nothing is requested except by the reader that takes the link.
    /// </summary>
    /// <param name="input">What the user pasted.</param>
    /// <param name="imports">Every reader, tools first and the public web page reader last.</param>
    /// <param name="available">The ids of the readers this user can read with now.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    public static async Task<IdeaRead> ReadAsync(string? input, IEnumerable<IIdeaImport> imports, IReadOnlySet<string> available, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(imports);
        ArgumentNullException.ThrowIfNull(available);
        var text = (input ?? "").Trim();
        if (text.Length == 0)
        {
            return IdeaRead.Failed(T["Paste a link to the feature, or its text."]);
        }

        var oneLine = !text.Contains('\n', StringComparison.Ordinal);
        var tools = imports.Where(i => i.Id != WebPageImport.ImportId).ToList();
        if (oneLine && tools.Find(i => available.Contains(i.Id) && i.Recognises(text)) is { } reader)
        {
            return await reader.ReadAsync(text, cancellationToken).ConfigureAwait(false);
        }

        if (oneLine && IdeaLinks.IsLink(text))
        {
            if (tools.Find(i => i.IsOnSite(text)) is { } owner)
            {
                // The tool's own words for a link it can't read, or how to connect it. Never read as a web page.
                return available.Contains(owner.Id)
                    ? await owner.ReadAsync(text, cancellationToken).ConfigureAwait(false)
                    : IdeaRead.Failed(NotConnected(owner.Name));
            }

            if (imports.FirstOrDefault(i => i.Id == WebPageImport.ImportId && available.Contains(i.Id)) is { } web)
            {
                return await web.ReadAsync(text, cancellationToken).ConfigureAwait(false);
            }
        }

        if (oneLine && IsLink(text))
        {
            return IdeaRead.Failed(UnknownLink);
        }

        return new IdeaRead(Pasted(text), null);
    }

    /// <summary>The words for a link given where the feature's text goes.</summary>
    public const string LinkAsText = "That is a link. Put it in the link field above to read it, or paste the feature's text here.";

    /// <summary>
    /// Reads what was given as the feature's text. It is taken as text, whatever it looks like: no
    /// tool and no web page is read, not even for a key a tool knows. A lone link holds no text of
    /// the feature, so it is sent to the link field instead.
    /// </summary>
    public static IdeaRead ReadText(string? input)
    {
        var text = (input ?? "").Trim();
        if (text.Length == 0)
        {
            return IdeaRead.Failed(T["Paste the feature's text."]);
        }

        return !text.Contains('\n', StringComparison.Ordinal) && IsLink(text)
            ? IdeaRead.Failed(LinkAsText)
            : new IdeaRead(Pasted(text), null);
    }

    /// <summary>Pasted text as an idea: one material, and a title from its first line that the user can change.</summary>
    public static ImportedIdea Pasted(string text)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        var trimmed = text.Trim();
        if (trimmed.Length > MaxPastedChars)
        {
            trimmed = trimmed[..MaxPastedChars];
        }

        return new ImportedIdea(TitleFrom(trimmed), PastedWhat, [new ImportedText(PastedTitle, PastedOrigin, trimmed)]);
    }

    /// <summary>The first line, without Markdown heading marks, cut at a word to fit a title.</summary>
    internal static string TitleFrom(string text)
    {
        var first = text.Split('\n', 2)[0].Trim().TrimStart('#', '*', '-', ' ').Trim();
        if (first.Length <= MaxTitleChars)
        {
            return first.Length == 0 ? T["Picked-up feature"] : first;
        }

        var cut = first.LastIndexOf(' ', MaxTitleChars);
        return (cut > 20 ? first[..cut] : first[..MaxTitleChars]).TrimEnd(',', ';', ':', '.', ' ') + "…";
    }

    private static bool IsLink(string text) =>
        text.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
        || text.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
        || text.StartsWith("www.", StringComparison.OrdinalIgnoreCase);
}

/// <summary>What the user chose when picking up a feature: what was read, with their title and role, and the context it reads.</summary>
/// <param name="Idea">What was read, with the approved title and who checks it.</param>
/// <param name="SourceIds">The context sources the feature reads; empty for none.</param>
public sealed record PickUpChoice(ImportedIdea Idea, IReadOnlyList<string> SourceIds);
