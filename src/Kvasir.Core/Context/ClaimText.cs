using System.Text;
using System.Text.RegularExpressions;

namespace Kvasir.Core.Context;

/// <summary>One note with an id, as it stands in a document of reference notes.</summary>
/// <param name="Id">The id a line cites, such as <c>OV-012</c>.</param>
/// <param name="Title">What follows the id on its line. May be empty.</param>
/// <param name="Status">The word after <c>Status:</c>, in lower case, such as <c>current</c> or <c>planned</c>.</param>
/// <param name="Text">The note as written, from its id line to the next note or heading. Cut when very long.</param>
public sealed record NoteClaim(string Id, string Title, string Status, string Text);

/// <summary>
/// Finds the notes with ids in a document. A note starts on a line that begins with an id (two to
/// five capital letters, a hyphen, three digits; a markdown heading mark in front is fine) and
/// has a <c>Status:</c> line among the lines right after it. An id anywhere else is only a
/// mention. This works the same for a markdown file and for the plain text Kvasir keeps of a
/// page, a Word file or a PDF, where the heading marks are gone.
/// </summary>
public static partial class ClaimText
{
    /// <summary>How many lines with text after the id line may come before the status line.</summary>
    internal const int StatusWithinLines = 4;

    /// <summary>The most text kept for one note.</summary>
    public const int MaxNoteChars = 2_000;

    private const string IdPattern = @"[A-Z]{2,5}-\d{3}";

    /// <summary>True when the whole value is one note id.</summary>
    public static bool IsId(string? value) => value is not null && WholeIdRegex().IsMatch(value);

    /// <summary>The note ids mentioned anywhere in a value, each once, in the order they appear.</summary>
    public static List<string> IdsIn(string? value) =>
        value is null ? [] : [.. AnyIdRegex().Matches(value).Select(m => m.Value).Distinct(StringComparer.Ordinal)];

    /// <summary>
    /// The notes with ids in a document, in the order they stand. An id that is defined twice comes
    /// back twice; whoever reads the result decides what that means.
    /// </summary>
    public static IReadOnlyList<NoteClaim> Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return [];
        }

        var lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        var starts = new List<(int Line, string Id, string Title, string Status)>();
        for (var i = 0; i < lines.Length; i++)
        {
            if (IdLineRegex().Match(lines[i]) is { Success: true } idLine && StatusAfter(lines, i) is { } status)
            {
                starts.Add((i, idLine.Groups["id"].Value, CleanTitle(idLine.Groups["title"].Value), status));
            }
        }

        var notes = new List<NoteClaim>(starts.Count);
        for (var n = 0; n < starts.Count; n++)
        {
            var (line, id, title, status) = starts[n];
            var end = n + 1 < starts.Count ? starts[n + 1].Line : lines.Length;
            for (var i = line + 1; i < end; i++)
            {
                // A heading that is not itself a note closes the note above it.
                if (HeadingRegex().IsMatch(lines[i]))
                {
                    end = i;
                    break;
                }
            }

            notes.Add(new NoteClaim(id, title, status, Join(lines, line, end)));
        }

        return notes;
    }

    private static string? StatusAfter(string[] lines, int idLine)
    {
        var seen = 0;
        for (var i = idLine + 1; i < lines.Length && seen < StatusWithinLines; i++)
        {
            if (string.IsNullOrWhiteSpace(lines[i]))
            {
                continue;
            }

            if (StatusLineRegex().Match(lines[i]) is { Success: true } status)
            {
                return status.Groups["status"].Value.ToLowerInvariant();
            }

            // The next id line or heading belongs to something else.
            if (IdLineRegex().IsMatch(lines[i]) || HeadingRegex().IsMatch(lines[i]))
            {
                return null;
            }

            seen++;
        }

        return null;
    }

    private static string CleanTitle(string title) =>
        title.Trim().TrimStart(':', '.', '-', '–', '—').Trim().Trim('*', '#', '_').Trim();

    private static string Join(string[] lines, int from, int to)
    {
        while (to > from + 1 && string.IsNullOrWhiteSpace(lines[to - 1]))
        {
            to--;
        }

        var sb = new StringBuilder();
        for (var i = from; i < to; i++)
        {
            if (sb.Length > 0)
            {
                sb.Append('\n');
            }

            sb.Append(lines[i].TrimEnd());
        }

        return sb.Length <= MaxNoteChars ? sb.ToString() : string.Concat(sb.ToString().AsSpan(0, MaxNoteChars), "…");
    }

    [GeneratedRegex(@"^" + IdPattern + @"\z")]
    private static partial Regex WholeIdRegex();

    [GeneratedRegex(@"\b" + IdPattern + @"\b")]
    private static partial Regex AnyIdRegex();

    // "### OV-012 Title", "OV-012: Title", "**OV-012** Title" or just "OV-012".
    [GeneratedRegex(@"^\s*(?:#{1,6}\s+)?(?:\*\*|__)?(?<id>" + IdPattern + @")\b(?:\*\*|__)?(?<title>.*)$")]
    private static partial Regex IdLineRegex();

    // "- Status: current", "Status: planned", "* **Status:** draft".
    [GeneratedRegex(@"^\s*(?:[-*•]\s*)?(?:\*\*|__)?Status(?:\*\*|__)?\s*:\s*(?:\*\*|__)?\s*(?<status>[A-Za-z]+)", RegexOptions.IgnoreCase)]
    private static partial Regex StatusLineRegex();

    [GeneratedRegex(@"^\s*#{1,6}\s")]
    private static partial Regex HeadingRegex();
}
