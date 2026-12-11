using Kvasir.Core.Brief;
using Kvasir.Core.Model;

namespace Kvasir.Core.Publish.Egm;

/// <summary>
/// The confirmed brief as an Elephant-Goldfish Model (EGM) concept brief, <c>concepts_brief.md</c>:
/// the file EGM's draft step starts a design document from. The top-level headings are EGM's own,
/// in its order, so its draft finds what the requester already confirmed and doesn't ask the
/// developers for it again. Built from confirmed lines only; the technical notes keep their label.
/// </summary>
public static class EgmConceptBrief
{
    public const string FileName = "concepts_brief.md";

    public const string Intro =
        "Written by Kvasir from a brief the requester confirmed line by line. The requester did not design the solution; ask them about anything unclear.";

    public const string Overview = "Overview";
    public const string Analysis = "Analysis";
    public const string GoalsAndNonGoals = "Goals vs. Non-Goals";
    public const string AlternativesWeighed = "Alternatives Weighed";
    public const string KeyDecisions = "Key Decisions & Staging for Next Steps";

    private const string None = "None.";

    public static MarkdownDocument Build(ConfirmedBrief brief)
    {
        ArgumentNullException.ThrowIfNull(brief);
        var document = new MarkdownDocument().Heading(1, brief.Title);

        // Without an author, EGM's draft asks for one; an empty value would only be in its way.
        if ((brief.HeaderValue(HeaderField.RequestedBy) ?? brief.HeaderValue(HeaderField.ProductManager)) is { } author)
        {
            document.Fields(new MarkdownField("Author", author));
        }

        document.Paragraph(Intro, italic: true);
        if (brief.ConfirmationNote is { } confirmation)
        {
            document.Paragraph(confirmation, italic: true);
        }

        document.Heading(2, Overview);
        Paragraphs(document, [.. PlanningPage.Texts(brief, BriefSection.Summary), .. PlanningPage.Texts(brief, BriefSection.Hypothesis)]);

        document.Heading(2, Analysis);
        document.Heading(3, "Problem and context");
        Paragraphs(document, PlanningPage.Texts(brief, BriefSection.ProblemAndContext));
        document.Drawings(brief.DrawingsOf(BriefSection.ProblemAndContext));
        var figures = PlanningPage.Texts(brief, BriefSection.Figures);
        if (figures.Count > 0)
        {
            document.Heading(3, "In numbers").Bullets(figures);
        }

        document.Heading(3, "Acceptance criteria (from the requester)");
        List(document, PlanningPage.Texts(brief, BriefSection.AcceptanceCriteria), PlanningPage.NotYetDiscussed);
        document.Drawings(brief.DrawingsOf(BriefSection.AcceptanceCriteria));
        document.Heading(3, "Risks and unknowns");
        List(document, PlanningPage.Texts(brief, BriefSection.RisksAndUnknowns), PlanningPage.NotYetDiscussed);
        document.Heading(3, "Open questions");
        List(document, [.. PlanningPage.OpenQuestions(brief).Select(q => q.WhoMightKnow.Length == 0 ? q.Question : $"{q.Question} (who might know: {q.WhoMightKnow})")], None);
        // What changed the idea is listed once, under Key Decisions, where the design looks for it.
        document.Heading(3, "Challenge log");
        List(document, [.. brief.ChallengeLog.Where(r => r.Outcome != ChallengeOutcome.IdeaChanged).Select(Row)], None);
        document.Heading(3, PlanningPage.TechnicalNotesHeading).Quote(PlanningPage.TechnicalNotesWarning);
        List(document, PlanningPage.TechnicalNotes(brief), None);

        document.Heading(2, GoalsAndNonGoals);
        document.Heading(3, "In-Scope Goals");
        List(document, PlanningPage.Texts(brief, BriefSection.Goals), PlanningPage.NotYetDiscussed);
        document.Drawings(brief.DrawingsOf(BriefSection.Goals));
        document.Heading(3, "Out-of-Scope Non-Goals");
        List(document, PlanningPage.Texts(brief, BriefSection.NonGoals), PlanningPage.NotYetDiscussed);

        // Left out when nothing is confirmed, so EGM's draft asks instead of reading an empty section.
        var alternatives = PlanningPage.Texts(brief, BriefSection.Alternatives);
        if (alternatives.Count > 0)
        {
            document.Heading(2, AlternativesWeighed).Bullets(alternatives);
        }

        document.Heading(2, KeyDecisions);
        document.Heading(3, "The requester's picture of the solution");
        Paragraphs(document, PlanningPage.Texts(brief, BriefSection.SolutionDirection));
        document.Drawings(brief.DrawingsOf(BriefSection.SolutionDirection));
        var changed = brief.ChallengeLog.Where(r => r.Outcome == ChallengeOutcome.IdeaChanged).Select(Row).ToList();
        if (changed.Count > 0)
        {
            document.Heading(3, "Changed during the challenge").Bullets(changed);
        }

        document.Heading(3, "Readiness and timing");
        // DOR says the brief can be planned from; the open questions say what the design still has to wait for.
        var timing = new List<MarkdownField>
        {
            new("DOR level", PlanningPage.DorLevel(brief)),
            new("Open questions", PlanningPage.OpenQuestions(brief).Count.ToString(System.Globalization.CultureInfo.InvariantCulture)),
        };
        foreach (var (name, field) in new[] { ("Target release", HeaderField.TargetRelease), ("Expected delivery", HeaderField.ExpectedDelivery) })
        {
            if (brief.HeaderValue(field) is { } value)
            {
                timing.Add(new MarkdownField(name, value));
            }
        }

        document.Fields([.. timing]);
        return document;
    }

    /// <summary>One answered critic question on one line: an answer may hold line breaks, and a list item may not.</summary>
    private static string Row(ChallengeLogRow row) =>
        $"{row.Critic} asked about: {row.Question} Answer: {row.Answer} Outcome: {Critics.OutcomeName(row.Outcome)}.".ReplaceLineEndings(" ");

    private static void Paragraphs(MarkdownDocument document, IReadOnlyList<string> texts)
    {
        if (texts.Count == 0)
        {
            document.Paragraph(PlanningPage.NotYetDiscussed, italic: true);
            return;
        }

        foreach (var text in texts)
        {
            document.Paragraph(text);
        }
    }

    private static void List(MarkdownDocument document, IReadOnlyList<string> items, string whenEmpty)
    {
        if (items.Count == 0)
        {
            document.Paragraph(whenEmpty, italic: true);
        }
        else
        {
            document.Bullets(items);
        }
    }
}
