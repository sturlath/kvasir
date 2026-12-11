using Kvasir.AI.Readers;
using Kvasir.Core.Context;
using Kvasir.Core.Model;

namespace Kvasir.AI.Gaps;

public sealed record ParsedFinding(FindingSeverity Severity, string? Section, string? Quote, string Problem, string Question, IReadOnlyList<string> Claims);

/// <summary>The Tester's verdict on one acceptance criterion, by its exact text.</summary>
public sealed record ParsedCriterion(string Text, bool Passed, string? Reason);

public sealed record ParsedTechNote(string Text, IReadOnlyList<string> Claims);

/// <summary>A fresh reader's reply, parsed. It is used only when <see cref="IsValid"/>.</summary>
public sealed record LensOutput(
    IReadOnlyList<ParsedFinding> Findings,
    string? TeachBack,
    IReadOnlyList<ParsedCriterion> Criteria,
    IReadOnlyList<ParsedTechNote> TechNotes,
    IReadOnlyList<string> Errors)
{
    public bool IsValid => Errors.Count == 0;
}

/// <summary>Parses the labelled text the lens prompts ask for (<c>prompts/lenses/_shared.md</c>).</summary>
public static class LensOutputParser
{
    public const int MaxFindings = 3;
    public const int MaxTechNotes = 5;

    private static readonly string[] Labels =
    [
        "LENS", "VERDICT", "TEACH-BACK", "CRITERION", "RESULT", "REASON",
        "Severity", "Section", "Quote", "Problem", "Question for the requester", "Question", "Claims", "TECH NOTE",
    ];

    public static LensOutput Parse(string raw, string lens)
    {
        var fields = LabelledText.Parse(raw, Labels);
        var errors = new List<string>();
        var findings = new List<ParsedFinding>();
        var criteria = new List<ParsedCriterion>();
        var notes = new List<ParsedTechNote>();
        string? teachBack = null;
        string? verdict = null;

        Dictionary<string, string>? finding = null;
        (string Text, string? Result, string? Reason)? criterion = null;

        void CloseFinding()
        {
            if (finding is null)
            {
                return;
            }

            var number = findings.Count + 1;
            var problem = finding.GetValueOrDefault("Problem");
            var question = finding.GetValueOrDefault("Question");
            if (string.IsNullOrWhiteSpace(problem) || string.IsNullOrWhiteSpace(question))
            {
                errors.Add($"Finding {number} needs a 'Problem:' and a 'Question for the requester:' line.");
            }
            else if (!TryParseSeverity(finding.GetValueOrDefault("Severity"), out var severity))
            {
                errors.Add($"Finding {number}: 'Severity:' must be blocker, important or minor.");
            }
            else if (findings.Count < MaxFindings)
            {
                var quote = finding.GetValueOrDefault("Quote") is { Length: > 0 } q ? LabelledText.Unquote(q) : null;
                findings.Add(new ParsedFinding(
                    severity,
                    string.IsNullOrWhiteSpace(finding.GetValueOrDefault("Section")) ? null : finding["Section"],
                    quote,
                    problem,
                    question,
                    ClaimText.IdsIn(finding.GetValueOrDefault("Claims"))));
            }

            finding = null;
        }

        void CloseCriterion()
        {
            if (criterion is not { } c)
            {
                return;
            }

            var passed = string.Equals(c.Result?.Trim(), "passed", StringComparison.OrdinalIgnoreCase);
            var flagged = string.Equals(c.Result?.Trim(), "flagged", StringComparison.OrdinalIgnoreCase);
            if (!passed && !flagged)
            {
                errors.Add($"Criterion \"{c.Text}\": 'RESULT:' must be passed or flagged.");
            }
            else if (flagged && string.IsNullOrWhiteSpace(c.Reason))
            {
                errors.Add($"Criterion \"{c.Text}\" is flagged but has no 'REASON:'.");
            }
            else
            {
                criteria.Add(new ParsedCriterion(c.Text, passed, flagged ? c.Reason : null));
            }

            criterion = null;
        }

        foreach (var field in fields)
        {
            switch (field.Label)
            {
                case "FINDING":
                    CloseCriterion();
                    CloseFinding();
                    finding = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    break;
                case "VERDICT":
                    verdict = field.Value.ToLowerInvariant();
                    break;
                case "TEACH-BACK":
                    teachBack = field.Value;
                    break;
                case "CRITERION":
                    CloseCriterion();
                    criterion = (LabelledText.Unquote(field.Value), null, null);
                    break;
                case "RESULT" when criterion is { } c:
                    criterion = c with { Result = field.Value };
                    break;
                case "REASON" when criterion is { } c:
                    criterion = c with { Reason = field.Value };
                    break;
                case "TECH NOTE":
                    CloseCriterion();
                    CloseFinding();
                    if (notes.Count < MaxTechNotes)
                    {
                        var claims = ClaimText.IdsIn(field.Value);
                        var text = field.Value;
                        var bracket = text.LastIndexOf('[');
                        if (bracket > 0 && text.TrimEnd().EndsWith(']'))
                        {
                            text = text[..bracket].Trim();
                        }

                        notes.Add(new ParsedTechNote(text, claims));
                    }

                    break;
                case "Question for the requester" or "Question" when finding is not null:
                    finding["Question"] = field.Value;
                    break;
                case "Severity" or "Section" or "Quote" or "Problem" or "Claims" when finding is not null:
                    finding[field.Label] = field.Value;
                    break;
            }
        }

        CloseCriterion();
        CloseFinding();

        if (verdict is null)
        {
            errors.Add("The reply has no 'VERDICT:' line.");
        }
        else if (verdict.StartsWith("findings", StringComparison.Ordinal) && findings.Count == 0 && errors.Count == 0)
        {
            errors.Add("The verdict says findings, but no 'FINDING 1' block follows.");
        }

        if (lens == Lenses.Newcomer && string.IsNullOrWhiteSpace(teachBack))
        {
            errors.Add("The reply has no 'TEACH-BACK:' line.");
        }

        return new LensOutput(findings, teachBack, criteria, notes, errors);
    }

    // Only the three words count. Enum.TryParse alone would also read "0" as blocker.
    private static bool TryParseSeverity(string? value, out FindingSeverity severity)
    {
        var word = value?.Trim().TrimEnd('.') ?? "";
        severity = default;
        return word.Length > 0 && char.IsLetter(word[0]) && Enum.TryParse(word, ignoreCase: true, out severity) && Enum.IsDefined(severity);
    }
}
