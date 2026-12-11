using Kvasir.Core.Brief;
using Kvasir.Core.Model;

namespace Kvasir.Core.Publish;

/// <summary>One place a destination has for text, and whether the confirmed brief fills it.</summary>
/// <param name="Target">The destination's own name for the place, such as a field or a heading on a page.</param>
/// <param name="Section">The brief section that fills it, or <see cref="BriefSection.Header"/> for a detail.</param>
/// <param name="Field">The detail that fills it; null for a body section.</param>
/// <param name="Met">True when the requester has confirmed something for it.</param>
public sealed record ExportNeed(string Target, BriefSection Section, HeaderField? Field, bool Met);

/// <summary>
/// What a destination takes from the brief. Nothing is asked for a destination during the
/// interview: its places are filled from confirmed lines, and the Export step shows the ones that
/// are still empty so the requester can go back and be asked about them. Each destination lists its
/// own places with these helpers.
/// </summary>
public static class ExportNeeds
{
    /// <summary>A place that one body section fills.</summary>
    public static ExportNeed Body(ConfirmedBrief brief, string target, BriefSection section)
    {
        ArgumentNullException.ThrowIfNull(brief);
        return new(target, section, null, brief.Lines(section).Count > 0);
    }

    /// <summary>
    /// The details a page leaves out when nobody gave them, so they are never reported as missing:
    /// a brief is plannable without them.
    /// </summary>
    public static IReadOnlyList<HeaderField> OptionalFields { get; } = [HeaderField.Industry, HeaderField.Application, HeaderField.TargetRelease];

    /// <summary>
    /// The body sections that may stay empty without anything missing: an empty Open Questions table
    /// is a fine result, and not every feature has figures.
    /// </summary>
    public static IReadOnlyList<BriefSection> OptionalSections { get; } = [BriefSection.OpenQuestions, BriefSection.Figures];

    /// <summary>
    /// The places of a destination that shows the whole brief: every detail and every body section
    /// that a plannable brief needs, under the brief's own names.
    /// </summary>
    public static IReadOnlyList<ExportNeed> WholeBrief(ConfirmedBrief brief)
    {
        ArgumentNullException.ThrowIfNull(brief);
        var needs = new List<ExportNeed>();
        foreach (var field in Sections.DetailFields.Where(f => !OptionalFields.Contains(f)))
        {
            needs.Add(new ExportNeed(Sections.Title(field), BriefSection.Header, field, brief.HeaderValue(field) is not null));
        }

        foreach (var section in Sections.BodySections.Where(s => !OptionalSections.Contains(s)))
        {
            needs.Add(Body(brief, Sections.Title(section), section));
        }

        needs.AddRange(Plan(brief));
        return needs;
    }

    /// <summary>
    /// The parts of the developer's plan, once a developer has started one. A plan nobody started is
    /// not missing, and neither is an empty list of questions for the requester.
    /// </summary>
    public static IReadOnlyList<ExportNeed> Plan(ConfirmedBrief brief)
    {
        ArgumentNullException.ThrowIfNull(brief);
        if (!brief.PlanStarted)
        {
            return [];
        }

        return [.. Sections.PlanSections.Where(s => s != BriefSection.PlanQuestions).Select(s => Body(brief, $"{DeveloperPlan.Heading}: {Sections.Title(s)}", s))];
    }
}
