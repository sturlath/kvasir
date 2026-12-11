using System.Text;

namespace Kvasir.Core.Context;

/// <summary>A link of a shared source.</summary>
public sealed record SharedLink(string Link, bool WithChildren, bool AlwaysRead);

/// <summary>An uploaded file of a shared source. Only its name is shared; the file is sent some other way.</summary>
public sealed record SharedFile(string Name, bool AlwaysRead);

/// <summary>What one person tells another about a context source, so they can build the same one.</summary>
public sealed record SharedSource(
    string Name,
    string? Description,
    bool IsNotes,
    IReadOnlyList<SharedLink> Links,
    IReadOnlyList<SharedFile> Files);

/// <summary>
/// A context source as a few lines of text to copy and paste: its name, what it is about, and one
/// link per line. It holds no document text and no key: whoever pastes it reads the links with
/// their own access. What is read back is only ever a name, a description and links to look at;
/// nothing in it is followed as an instruction.
/// </summary>
public static class ShareText
{
    public const string NamePrefix = "Kvasir source:";
    private const string AboutPrefix = "About:";
    private const string NotesPrefix = "Reference notes:";
    private const string FilePrefix = "File:";
    private const string ChildrenMark = "with everything under it";
    private const string AlwaysMark = "always read";

    public const int MaxNameChars = 80;
    public const int MaxDescriptionChars = 300;
    public const int MaxLines = 200;
    public const int MaxTextChars = 40_000;

    public static string Write(SharedSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        var sb = new StringBuilder();
        sb.Append(NamePrefix).Append(' ').AppendLine(OneLine(source.Name));
        if (!string.IsNullOrWhiteSpace(source.Description))
        {
            sb.Append(AboutPrefix).Append(' ').AppendLine(OneLine(source.Description));
        }

        if (source.IsNotes)
        {
            sb.Append(NotesPrefix).AppendLine(" yes");
        }

        foreach (var link in source.Links)
        {
            sb.Append(link.Link).AppendLine(Marks(link.WithChildren, link.AlwaysRead));
        }

        foreach (var file in source.Files)
        {
            sb.Append(FilePrefix).Append(' ').Append(OneLine(file.Name)).AppendLine(Marks(false, file.AlwaysRead));
        }

        return sb.ToString().TrimEnd();
    }

    /// <summary>
    /// Reads what <see cref="Write"/> wrote, also after it went through a chat or an email: quote
    /// marks, bullets and empty lines are skipped. Lines it can't place come back in
    /// <paramref name="unread"/>, so the user sees what was left out.
    /// </summary>
    public static bool TryRead(string? text, out SharedSource source, out IReadOnlyList<string> unread)
    {
        source = new SharedSource("", null, false, [], []);
        unread = [];
        if (string.IsNullOrWhiteSpace(text) || text.Length > MaxTextChars)
        {
            return false;
        }

        string? name = null;
        string? description = null;
        var isNotes = false;
        var links = new List<SharedLink>();
        var files = new List<SharedFile>();
        var skipped = new List<string>();
        var count = 0;
        foreach (var raw in text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
        {
            var line = raw.Trim().TrimStart('>', '-', '*', '•', ' ', '\t').Trim();
            if (line.Length == 0)
            {
                continue;
            }

            if (++count > MaxLines)
            {
                break;
            }

            if (After(line, NamePrefix) is { } value)
            {
                // The first name wins; a second one would be a second source, which one paste does not hold.
                if (value.Length > 0)
                {
                    name ??= Shorten(value, MaxNameChars);
                }
            }
            else if (After(line, AboutPrefix) is { } about)
            {
                description ??= about.Length == 0 ? null : Shorten(about, MaxDescriptionChars);
            }
            else if (After(line, NotesPrefix) is { } notes)
            {
                isNotes = notes.Equals("yes", StringComparison.OrdinalIgnoreCase);
            }
            else if (After(line, FilePrefix) is { } file)
            {
                // Only ever a name to show, so the teammate knows which file to ask for. Something
                // that reads like a path or a link is not a file name.
                var (fileName, _, always) = SplitMarks(file);
                if (fileName.Length > 0 && fileName.IndexOfAny(['/', '\\', ':']) < 0)
                {
                    files.Add(new SharedFile(Shorten(fileName, 120), always));
                }
                else
                {
                    skipped.Add(Shorten(line, 120));
                }
            }
            else if (line.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                var (link, children, always) = SplitMarks(line);
                if (!link.Contains(' ', StringComparison.Ordinal))
                {
                    links.Add(new SharedLink(link, children, always));
                }
                else
                {
                    skipped.Add(Shorten(line, 120));
                }
            }
            else
            {
                skipped.Add(Shorten(line, 120));
            }
        }

        if (string.IsNullOrWhiteSpace(name))
        {
            return false;
        }

        source = new SharedSource(name, description, isNotes, links, files);
        unread = skipped;
        return true;
    }

    private static string Marks(bool withChildren, bool alwaysRead) => (withChildren, alwaysRead) switch
    {
        (true, true) => $" ({ChildrenMark}, {AlwaysMark})",
        (true, false) => $" ({ChildrenMark})",
        (false, true) => $" ({AlwaysMark})",
        _ => "",
    };

    private static (string Value, bool WithChildren, bool AlwaysRead) SplitMarks(string line)
    {
        var open = line.LastIndexOf(" (", StringComparison.Ordinal);
        if (open < 0 || !line.EndsWith(')'))
        {
            return (line.Trim(), false, false);
        }

        var marks = line[(open + 2)..^1];
        var children = marks.Contains(ChildrenMark, StringComparison.OrdinalIgnoreCase);
        var always = marks.Contains(AlwaysMark, StringComparison.OrdinalIgnoreCase);
        return children || always ? (line[..open].Trim(), children, always) : (line.Trim(), false, false);
    }

    private static string? After(string line, string prefix) =>
        line.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? line[prefix.Length..].Trim() : null;

    private static string OneLine(string value) => value.ReplaceLineEndings(" ").Trim();

    private static string Shorten(string value, int max)
    {
        var trimmed = value.Trim();
        return trimmed.Length > max ? trimmed[..max] : trimmed;
    }
}
