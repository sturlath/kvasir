using Kvasir.AI.Readers;
using Kvasir.Core.Context;

namespace Kvasir.AI.Challenge;

/// <param name="ForTeam">The question as an open question for the team, when the critic gave one.</param>
public sealed record ParsedQuestion(string Ask, string? WhyItMatters, IReadOnlyList<string> Claims, string? ForTeam = null);

/// <summary>A critic's reply, parsed. It is used only when <see cref="IsValid"/>.</summary>
public sealed record CriticOutput(IReadOnlyList<ParsedQuestion> Questions, IReadOnlyList<string> Errors)
{
    public bool IsValid => Errors.Count == 0;
}

/// <summary>Parses the labelled text the critic prompts ask for (<c>prompts/critics/_shared.md</c>).</summary>
public static class CriticOutputParser
{
    public const int MaxQuestions = 2;

    private static readonly string[] Labels = ["CRITIC", "INTENSITY", "Ask", "Why it matters", "For the team", "Claims"];

    /// <summary>The longest "For the team" line kept; a longer one is left out and the question is used.</summary>
    public const int MaxForTeam = 160;

    public static CriticOutput Parse(string raw)
    {
        var questions = new List<ParsedQuestion>();
        var errors = new List<string>();
        Dictionary<string, string>? current = null;

        void Close()
        {
            if (current is null)
            {
                return;
            }

            if (string.IsNullOrWhiteSpace(current.GetValueOrDefault("Ask")))
            {
                errors.Add($"Question {questions.Count + 1} has no 'Ask:' line.");
            }
            else if (questions.Count < MaxQuestions)
            {
                var why = current.GetValueOrDefault("Why it matters");
                var forTeam = string.Join(' ', (current.GetValueOrDefault("For the team") ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
                questions.Add(new ParsedQuestion(
                    current["Ask"],
                    string.IsNullOrWhiteSpace(why) ? null : why,
                    ClaimText.IdsIn(current.GetValueOrDefault("Claims")),
                    forTeam.Length is > 0 and <= MaxForTeam && forTeam is not ("—" or "-") ? forTeam : null));
            }

            current = null;
        }

        foreach (var field in LabelledText.Parse(raw, Labels))
        {
            if (field.Label == "QUESTION")
            {
                Close();
                current = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            }
            else if (current is not null && field.Label is "Ask" or "Why it matters" or "For the team" or "Claims")
            {
                current[field.Label] = field.Value;
            }
        }

        Close();

        if (questions.Count == 0 && errors.Count == 0)
        {
            errors.Add("The reply has no 'QUESTION 1' block with an 'Ask:' line.");
        }

        return new CriticOutput(questions, errors);
    }
}
