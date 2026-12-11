using Kvasir.Core.Text;

namespace Kvasir.Core.Model;

/// <summary>Names and protocol keys for brief sections and header fields.</summary>
public static class Sections
{
    private static readonly Dictionary<BriefSection, (string Key, string Title)> SectionInfo = new()
    {
        [BriefSection.Header] = ("header", "Header"),
        [BriefSection.Summary] = ("summary", "Summary"),
        [BriefSection.Hypothesis] = ("hypothesis", "Hypothesis"),
        [BriefSection.ProblemAndContext] = ("problem", "Problem & Context"),
        [BriefSection.Figures] = ("figures", "In numbers"),
        [BriefSection.Goals] = ("goals", "Scope: Goals"),
        [BriefSection.NonGoals] = ("non-goals", "Scope: Non-Goals"),
        [BriefSection.AcceptanceCriteria] = ("acceptance", "Acceptance Criteria / Deliverables"),
        [BriefSection.SolutionDirection] = ("solution", "Solution Direction (requester)"),
        [BriefSection.Alternatives] = ("alternatives", "Alternatives Considered"),
        [BriefSection.RisksAndUnknowns] = ("risks", "Risks & Unknowns"),
        [BriefSection.OpenQuestions] = ("open-questions", "Open Questions"),
        [BriefSection.TechnicalNotes] = ("technical-notes", "Technical Notes (AI, unverified, for developers)"),
        [BriefSection.PlanApproach] = ("plan-approach", "How we would build it"),
        [BriefSection.PlanSlices] = ("plan-slices", "Slices"),
        [BriefSection.PlanRisks] = ("plan-risks", "Technical risks"),
        [BriefSection.PlanEstimate] = ("plan-estimate", "Rough estimate"),
        [BriefSection.PlanQuestions] = ("plan-questions", "Questions for the requester"),
    };

    private static readonly Dictionary<HeaderField, (string Key, string Title)> FieldInfo = new()
    {
        [HeaderField.ProductManager] = ("product-manager", "Product Manager"),
        [HeaderField.RequestedBy] = ("requested-by", "Requested by"),
        [HeaderField.Industry] = ("industry", "Industry"),
        [HeaderField.Application] = ("application", "Application"),
        [HeaderField.ExpectedDelivery] = ("expected-delivery", "Expected delivery"),
        [HeaderField.TargetRelease] = ("target-release", "Target release"),
        [HeaderField.FeatureLink] = ("feature-link", "Feature link"),
    };

    /// <summary>Sections shown as the body of the brief, in order (header and notes are separate).</summary>
    public static IReadOnlyList<BriefSection> BodySections { get; } =
    [
        BriefSection.Summary,
        BriefSection.Hypothesis,
        BriefSection.ProblemAndContext,
        BriefSection.Figures,
        BriefSection.Goals,
        BriefSection.NonGoals,
        BriefSection.AcceptanceCriteria,
        BriefSection.SolutionDirection,
        BriefSection.Alternatives,
        BriefSection.RisksAndUnknowns,
        BriefSection.OpenQuestions,
    ];

    /// <summary>
    /// The developer's part, in order. It is not the brief: a developer who received the brief
    /// writes it, the brief's own files and fields leave it out, and it travels in its own file,
    /// on the page a tool creates and in a Kvasir file.
    /// </summary>
    public static IReadOnlyList<BriefSection> PlanSections { get; } =
    [
        BriefSection.PlanApproach,
        BriefSection.PlanSlices,
        BriefSection.PlanRisks,
        BriefSection.PlanEstimate,
        BriefSection.PlanQuestions,
    ];

    /// <summary>True for a section of the developer's part.</summary>
    public static bool IsPlan(BriefSection section) => PlanSections.Contains(section);

    /// <summary>
    /// The details the requester and the interviewer fill in, in the order they are shown. The feature
    /// link is not one of them: it says where a copy of the brief lives, and is set in the Export
    /// step or by an import.
    /// </summary>
    public static IReadOnlyList<HeaderField> DetailFields { get; } =
    [
        HeaderField.ProductManager,
        HeaderField.RequestedBy,
        HeaderField.Industry,
        HeaderField.Application,
        HeaderField.ExpectedDelivery,
        HeaderField.TargetRelease,
    ];

    public static string Key(BriefSection section) => SectionInfo[section].Key;

    public static string Title(BriefSection section) => SectionInfo[section].Title;

    /// <summary>The section's title in a language, for a file or a page.</summary>
    public static string Title(BriefSection section, Texts texts)
    {
        ArgumentNullException.ThrowIfNull(texts);
        return texts[Title(section)];
    }

    /// <summary>The field's title in a language, for a file or a page.</summary>
    public static string Title(HeaderField field, Texts texts)
    {
        ArgumentNullException.ThrowIfNull(texts);
        return texts[Title(field)];
    }

    public static string Key(HeaderField field) => FieldInfo[field].Key;

    public static string Title(HeaderField field) => FieldInfo[field].Title;

    public static bool TryParseSection(string? key, out BriefSection section)
    {
        foreach (var (candidate, info) in SectionInfo)
        {
            if (string.Equals(info.Key, key, StringComparison.OrdinalIgnoreCase))
            {
                section = candidate;
                return true;
            }
        }

        section = default;
        return false;
    }

    public static bool TryParseField(string? key, out HeaderField field)
    {
        foreach (var (candidate, info) in FieldInfo)
        {
            if (string.Equals(info.Key, key, StringComparison.OrdinalIgnoreCase))
            {
                field = candidate;
                return true;
            }
        }

        field = default;
        return false;
    }

    public static IEnumerable<string> AllSectionKeys => SectionInfo.Values.Select(v => v.Key);

    public static IEnumerable<string> AllFieldKeys => FieldInfo.Values.Select(v => v.Key);
}
