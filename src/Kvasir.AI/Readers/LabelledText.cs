using System.Text.RegularExpressions;

namespace Kvasir.AI.Readers;

/// <summary>
/// Splits a reader's reply ("Label: value" lines, as the lens and critic prompts ask for) into
/// labelled fields. A line without a known label continues the field above it. Code fences and
/// bold markers around labels are tolerated, because models add them.
/// </summary>
internal static partial class LabelledText
{
    public sealed record Field(string Label, string Value);

    public static List<Field> Parse(string raw, IReadOnlyCollection<string> labels)
    {
        var fields = new List<Field>();
        if (string.IsNullOrWhiteSpace(raw))
        {
            return fields;
        }

        // Longest first, so "Question for the requester" wins over "Question".
        var ordered = labels.OrderByDescending(l => l.Length).ToList();
        string? label = null;
        var value = new List<string>();

        void Flush()
        {
            if (label is not null)
            {
                fields.Add(new Field(label, string.Join(" ", value.Where(v => v.Length > 0)).Trim()));
            }

            label = null;
            value.Clear();
        }

        foreach (var rawLine in raw.Split('\n'))
        {
            var line = rawLine.Trim().Replace("**", "", StringComparison.Ordinal).Trim();
            if (line.StartsWith("```", StringComparison.Ordinal))
            {
                continue;
            }

            // "FINDING 2" and "QUESTION 1" start a new block and carry no value.
            var block = BlockRegex().Match(line);
            if (block.Success)
            {
                Flush();
                fields.Add(new Field(block.Groups[1].Value.ToUpperInvariant(), ""));
                continue;
            }

            var matched = ordered.FirstOrDefault(l =>
                line.StartsWith(l, StringComparison.OrdinalIgnoreCase)
                && line.Length > l.Length
                && line[l.Length] == ':');
            if (matched is not null)
            {
                Flush();
                label = matched;
                value.Add(line[(matched.Length + 1)..].Trim());
                continue;
            }

            if (label is not null)
            {
                value.Add(line);
            }
        }

        Flush();
        return fields;
    }


    public static string Unquote(string value)
    {
        var trimmed = value.Trim();
        return trimmed.Length >= 2 && IsQuote(trimmed[0]) && IsQuote(trimmed[^1]) ? trimmed[1..^1].Trim() : trimmed;
    }

    private static bool IsQuote(char c) => c is '"' or '“' or '”' or '\'';

    [GeneratedRegex(@"^#{0,4}\s*(FINDING|QUESTION)\s+\d+\s*:?$", RegexOptions.IgnoreCase)]
    private static partial Regex BlockRegex();
}
