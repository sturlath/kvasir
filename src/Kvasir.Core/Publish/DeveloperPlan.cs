using Kvasir.Core.Brief;
using Kvasir.Core.Settings;

namespace Kvasir.Core.Publish;

/// <summary>
/// The developer's part as its own output: what a developer who received the brief accepted or
/// wrote about how to build it. It is built from a <see cref="ConfirmedBrief"/> like every output,
/// and it always says that it is the developer's and that the requester has not confirmed it.
/// </summary>
public static class DeveloperPlan
{
    public const string FileName = "developer-plan.md";

    public const string Heading = "Developer's plan";

    /// <summary>What every output says about the developer's part.</summary>
    public const string Note = "Written in Kvasir by a developer who planned from this brief. The requester has not confirmed it.";

    public const string NothingYet = "Nothing yet.";

    /// <summary>The title of the developer's part on its own: the feature's title, then what it is.</summary>
    public const string TitleFormat = "{0}: developer's plan";

    public const string SummaryHeading = "What the feature is about";

    public const string NoSummary = "The brief has no summary line.";

    /// <summary>The plan's sections in order, each with its confirmed lines.</summary>
    public static IReadOnlyList<PlanningPage.Section> Sections(ConfirmedBrief brief)
    {
        ArgumentNullException.ThrowIfNull(brief);
        return
        [
            .. Model.Sections.PlanSections.Select(section =>
                new PlanningPage.Section(Model.Sections.Title(section, brief.Texts), [.. brief.Lines(section).Select(l => l.Text)], AsList: true, brief.DrawingsOf(section))),
        ];
    }

    public static MarkdownDocument Build(ConfirmedBrief brief)
    {
        ArgumentNullException.ThrowIfNull(brief);
        var t = brief.Texts;
        var facts = new List<MarkdownField> { new(t["Brief readiness (DOR)"], PlanningPage.DorLevel(brief)) };
        if (brief.ConfirmationNote is { } confirmation)
        {
            facts.Add(new(t["The brief"], confirmation));
        }

        var document = new MarkdownDocument()
            .Heading(1, t.Format(TitleFormat, brief.Title))
            .Quote(t[Note])
            .Fields([.. facts])
            .Heading(2, t[SummaryHeading]);

        var summary = brief.Lines(Model.BriefSection.Summary);
        if (summary.Count == 0)
        {
            document.Paragraph(t[NoSummary], italic: true);
        }

        foreach (var line in summary)
        {
            document.Paragraph(line.Text);
        }

        foreach (var section in Sections(brief))
        {
            document.Heading(2, section.Heading);
            if (section.Texts.Count == 0)
            {
                document.Paragraph(t[NothingYet], italic: true);
            }
            else
            {
                document.Bullets(section.Texts);
            }

            document.Drawings(section.Drawings ?? []);
        }

        return document;
    }
}

/// <summary>The developer's part as a file. It exists only for a feature that has one.</summary>
public sealed class DeveloperPlanFile : IBriefFile
{
    public string FileName => DeveloperPlan.FileName;

    public string Title => DeveloperPlan.Heading;

    public string Description => "What the developer added: how to build it, the slices, the risks, a rough estimate and questions for the requester.";

    public bool IsOn(KvasirSettings settings) => true;

    public bool AppliesTo(ConfirmedBrief brief)
    {
        ArgumentNullException.ThrowIfNull(brief);
        return brief.HasPlan;
    }

    public MarkdownDocument Build(ConfirmedBrief brief) => DeveloperPlan.Build(brief);
}
