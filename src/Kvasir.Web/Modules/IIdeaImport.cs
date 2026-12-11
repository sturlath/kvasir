using Kvasir.Core.Model;
using Kvasir.Core.Sharing;
using Kvasir.Integrations;

namespace Kvasir.Web.Modules;

/// <summary>One piece of text that comes in with an import.</summary>
/// <param name="Title">What the text is, such as the name of the field it came from.</param>
/// <param name="Origin">Where it came from, for display.</param>
public sealed record ImportedText(string Title, string Origin, string? Text);

/// <summary>
/// What was read to start a feature from: a feature in a tool, or text the user pasted. All of it
/// is material: text the interviewer may cite in a suggestion. None of it becomes a brief line
/// until the person checking it accepts that suggestion.
/// </summary>
/// <param name="Title">The feature's title, as the user approved it before creating the feature.</param>
/// <param name="What">What was read, in words for the user, such as a key and the tool's name.</param>
/// <param name="Texts">The texts that were read.</param>
/// <param name="Link">A link to the thing that was read. It follows from what the user pasted, so it is recorded as theirs.</param>
/// <param name="ModuleData">Values the module wants kept with the feature, by name.</param>
/// <param name="PickedUpBy">Who checks the feature: the person who asked for it, or a reviewer.</param>
public sealed record ImportedIdea(
    string Title,
    string What,
    IReadOnlyList<ImportedText> Texts,
    string? Link = null,
    IReadOnlyDictionary<string, string>? ModuleData = null,
    PickedUpRole? PickedUpBy = null);

/// <summary>
/// A brief Kvasir itself wrote, read back from its own data in the place a link points at. It is
/// offered like a Kvasir file: the user takes it as it is or goes through it again, and it becomes
/// a feature only on that press.
/// </summary>
/// <param name="Brief">The brief as the data holds it.</param>
/// <param name="Checksum">The checksum of that data.</param>
/// <param name="What">What was read, in words for the user.</param>
/// <param name="ModuleData">Values the module wants kept with the feature, by name.</param>
/// <param name="OnlyReview">True when the text around the data was changed by hand: the brief can then only be gone through again.</param>
/// <param name="Note">What the user should know before choosing, or null.</param>
/// <param name="Texts">Text that comes along as material when the brief is gone through again. Never the developer's part.</param>
public sealed record ReceivedOffer(
    SentBrief Brief,
    string Checksum,
    string What,
    IReadOnlyDictionary<string, string>? ModuleData = null,
    bool OnlyReview = false,
    string? Note = null,
    IReadOnlyList<ImportedText>? Texts = null);

/// <summary>A feature that was read from a link, ready to show before it is created, or why it couldn't be read.</summary>
public sealed record IdeaRead(ImportedIdea? Idea, string? Problem)
{
    /// <summary>Set, with no idea and no problem, when what was read is a brief Kvasir wrote.</summary>
    public ReceivedOffer? Offer { get; init; }

    public static IdeaRead Failed(string problem) => new(null, problem);
}

/// <summary>
/// A tool Kvasir can pick up an existing feature from, by a link the user pastes. Optional: an idea
/// starts in Kvasir, and pasted text needs no tool. A pasted link is never requested: the module
/// takes an id out of it, refuses a link on another site than the one the user connected, and
/// builds its own request from the connected site and that id.
/// </summary>
public interface IIdeaImport
{
    string Id { get; }

    string Name { get; }

    /// <summary>True when the user connected the tool well enough to read from it. Reads settings and the browser; sends nothing.</summary>
    Task<bool> IsAvailableAsync(CancellationToken cancellationToken);

    /// <summary>True when the pasted text is a link (or key) this tool can read. Sends nothing.</summary>
    bool Recognises(string input);

    /// <summary>
    /// True when the link is on this tool's site, whether or not it is something the tool can read.
    /// Such a link is the tool's to explain, and is never read as a public web page. Sends nothing.
    /// </summary>
    bool IsOnSite(string input) => Recognises(input);

    /// <summary>Reads the feature the link points at. The title of the idea is the tool's own; the user may change it before creating the feature.</summary>
    Task<IdeaRead> ReadAsync(string input, CancellationToken cancellationToken);

    /// <summary>
    /// Set when a brief someone shared through this tool can be opened from it: it is then offered
    /// next to a file, by name, whether or not the tool is connected yet. Null otherwise.
    /// </summary>
    ShareChoice? Choice => null;
}

/// <summary>Tells a pasted link from pasted text.</summary>
public static class IdeaLinks
{
    /// <summary>True for one line that starts with http:// or https://.</summary>
    public static bool IsLink(string? input)
    {
        var text = input?.Trim() ?? "";
        return !text.Contains('\n', StringComparison.Ordinal)
               && (text.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || text.StartsWith("http://", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// The lower-case host of a pasted link, or null when it is no link. Only used to tell whose site
    /// a link is on, whatever its path holds; a request is never built from it.
    /// </summary>
    public static string? HostOf(string? input) =>
        IsLink(input) && Uri.TryCreate(input!.Trim(), UriKind.Absolute, out var uri) && uri.IdnHost.Length > 0
            ? uri.IdnHost.ToLowerInvariant()
            : null;

    /// <summary>True for a link on a site under the tool's host suffix, such as <c>acme.example.com</c> for <c>example.com</c>.</summary>
    public static bool IsOnSuffix(string? input, SiteSuffix suffix)
    {
        ArgumentNullException.ThrowIfNull(suffix);
        return HostOf(input) is { } host && host.EndsWith("." + suffix.Value, StringComparison.Ordinal);
    }
}
