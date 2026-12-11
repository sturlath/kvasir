using System.Globalization;
using Kvasir.Core.Brief;
using Kvasir.Core.Model;

namespace Kvasir.Core.Publish;

/// <summary>
/// The planning page: the brief in the shape a development team plans from
/// (<c>templates/planning-page.md</c>). Every user gets it as <c>planning-page.md</c>; a tool that
/// takes pages renders the same details and sections in its own format. Built from confirmed
/// content only, without source tags.
/// </summary>
public static class PlanningPage
{
    public const string FileName = "planning-page.md";

    public const string FileIntro =
        "This page was generated with Kvasir from an interview with the requester. Developers: please ask the requester any follow-up questions.";

    public const string NotYetDiscussed = "Not yet discussed.";

    public const string ChallengeLogHeading = "Challenge Log";

    public const string OpenQuestionsHeading = "Open Questions";

    public const string TechnicalNotesHeading = "Technical Notes (AI, unverified, for developers)";

    public const string TechnicalNotesWarning = "Written by Kvasir from the reference notes. Not confirmed by the requester or the team.";

    public const string NotCoveredYet = "Not covered yet: {0}.";

    public static IReadOnlyList<string> ChallengeHeaders { get; } = ["Critic", "Asked about", "Answer", "Outcome"];

    public static IReadOnlyList<string> QuestionHeaders { get; } = ["Question", "Who might know", "Answer", "Date Answered"];

    /// <summary>One row of the details table at the top.</summary>
    /// <param name="IsLink">The value is a link, and may be shown as one when it is a plain https address.</param>
    public sealed record Detail(string Name, string? Value, bool IsLink = false);

    /// <summary>One section of the page body, with the kept tester notes already added to their lines.</summary>
    /// <param name="Drawings">The accepted drawings shown under the section.</param>
    /// <param name="Of">The section of the brief it shows.</param>
    public sealed record Section(string Heading, IReadOnlyList<string> Texts, bool AsList, IReadOnlyList<ConfirmedDrawing>? Drawings = null, BriefSection? Of = null);

    /// <summary>
    /// The details table: status and readiness always, every other row only when it has a value. A
    /// row that says "not given" tells a reader nothing.
    /// </summary>
    public static IReadOnlyList<Detail> Details(ConfirmedBrief brief) =>
        [.. AllDetails(brief).Where(d => !string.IsNullOrWhiteSpace(d.Value))];

    private static List<Detail> AllDetails(ConfirmedBrief brief)
    {
        ArgumentNullException.ThrowIfNull(brief);
        var t = brief.Texts;
        var details = new List<Detail>
        {
            new(t["Target release"], brief.HeaderValue(HeaderField.TargetRelease)),
            new(t["Status"], t["Not planned"]),
            new(t["DOR level"], DorLevel(brief)),
        };

        // Only a feature a reviewer checked has the row, so every other page stays as it was.
        if (brief.ConfirmationNote is { } confirmation)
        {
            details.Add(new(t["Checked by"], confirmation));
        }

        details.AddRange(
        [
            new(t["Feature link"], brief.HeaderValue(HeaderField.FeatureLink), IsLink: true),
            new(t["Product Manager"], brief.HeaderValue(HeaderField.ProductManager)),
            new(t["Requested by"], brief.HeaderValue(HeaderField.RequestedBy)),
            new(t["Industry"], brief.HeaderValue(HeaderField.Industry)),
            new(t["Expected delivery"], brief.HeaderValue(HeaderField.ExpectedDelivery)),
            new(t["Application"], brief.HeaderValue(HeaderField.Application)),
        ]);
        return details;
    }

    /// <summary>
    /// The sections that have something in them, in the page's order. An empty one is left out and
    /// named once in <see cref="NotCovered"/>, so a reader isn't sent through headings with nothing under them.
    /// </summary>
    public static IReadOnlyList<Section> FilledSections(ConfirmedBrief brief) =>
        [.. BodySections(brief).Where(s => s.Texts.Count > 0 || s.Drawings is { Count: > 0 })];

    /// <summary>
    /// One line naming the sections nobody has covered yet, or null when every one is. In numbers is
    /// not among them: a feature may have no figures.
    /// </summary>
    public static string? NotCovered(ConfirmedBrief brief)
    {
        ArgumentNullException.ThrowIfNull(brief);
        var empty = BodySections(brief)
            .Where(s => s.Texts.Count == 0 && s.Drawings is not { Count: > 0 } && !(s.Of is { } of && ExportNeeds.OptionalSections.Contains(of)))
            .Select(s => s.Heading)
            .ToList();
        return empty.Count == 0 ? null : brief.Texts.Format(NotCoveredYet, string.Join(", ", empty));
    }

    public static IReadOnlyList<Section> BodySections(ConfirmedBrief brief)
    {
        ArgumentNullException.ThrowIfNull(brief);
        var t = brief.Texts;
        return
        [
            Body(brief, "Summary", BriefSection.Summary, asList: false),
            Body(brief, "Hypothesis", BriefSection.Hypothesis, asList: false),
            Body(brief, "Problem & Context", BriefSection.ProblemAndContext, asList: false),
            Body(brief, "In numbers", BriefSection.Figures, asList: true),
            Body(brief, "Goals", BriefSection.Goals, asList: true),
            Body(brief, "Non-Goals", BriefSection.NonGoals, asList: true),
            Body(brief, "Acceptance Criteria / Deliverables", BriefSection.AcceptanceCriteria, asList: true),
            Body(brief, "Solution Direction (requester)", BriefSection.SolutionDirection, asList: false),
            Body(brief, "Alternatives Considered", BriefSection.Alternatives, asList: true),
            Body(brief, "Risks & Unknowns", BriefSection.RisksAndUnknowns, asList: true),
        ];
    }

    public static IReadOnlyList<string[]> ChallengeRows(ConfirmedBrief brief)
    {
        ArgumentNullException.ThrowIfNull(brief);
        return [.. brief.ChallengeLog.Select(r => new[] { r.Critic, r.Question, r.Answer, brief.Texts[Critics.OutcomeName(r.Outcome)] })];
    }

    /// <summary>Each open question with who might know. The answer and its date are left for the team to fill in.</summary>
    public static IReadOnlyList<(string Question, string WhoMightKnow)> OpenQuestions(ConfirmedBrief brief)
    {
        ArgumentNullException.ThrowIfNull(brief);
        return [.. brief.Lines(BriefSection.OpenQuestions).Select(q => (q.Text, q.WhoMightKnow ?? ""))];
    }

    public static IReadOnlyList<string> TechnicalNotes(ConfirmedBrief brief)
    {
        ArgumentNullException.ThrowIfNull(brief);
        return [.. brief.TechnicalNotes.Select(n => n.SourceIds.Count > 0 ? $"{n.Text} [{string.Join(", ", n.SourceIds)}]" : n.Text)];
    }

    /// <summary>The readiness as the details table shows it: the DOR level, then what is missing for the next one.</summary>
    public static string DorLevel(ConfirmedBrief brief)
    {
        ArgumentNullException.ThrowIfNull(brief);
        var readiness = brief.Readiness;
        var level = readiness.DorLevel.ToString(CultureInfo.InvariantCulture);
        return readiness.MissingForNextLevel.Count == 0
            ? brief.Texts.Format("{0}, missing: nothing", level)
            : brief.Texts.Format("{0}, missing: {1}", level, string.Join("; ", readiness.MissingForNextLevel));
    }

    /// <summary>The page as a Markdown document, for <c>planning-page.md</c> and for showing it on screen.</summary>
    public static MarkdownDocument Build(ConfirmedBrief brief)
    {
        ArgumentNullException.ThrowIfNull(brief);
        var t = brief.Texts;
        var document = new MarkdownDocument()
            .Heading(1, brief.Title)
            .Paragraph(t[FileIntro]);

        // A reader starts with what it is: the summary comes before the details.
        var sections = FilledSections(brief).ToList();
        var summary = sections.Find(s => s.Of == BriefSection.Summary);
        if (summary is not null)
        {
            sections.Remove(summary);
            AddSection(document, summary);
        }

        document.Table(["", ""], Details(brief).Select(d => (IReadOnlyList<string?>)[d.Name, d.Value]), boldFirstColumn: true);

        foreach (var section in sections)
        {
            AddSection(document, section);
        }

        var rows = ChallengeRows(brief);
        if (rows.Count > 0)
        {
            document.Heading(2, t[ChallengeLogHeading])
                .Table(Headers(ChallengeHeaders, t), rows.Select(r => (IReadOnlyList<string?>)r));
        }

        var questions = OpenQuestions(brief);
        if (questions.Count > 0)
        {
            document.Heading(2, t[OpenQuestionsHeading])
                .Table(Headers(QuestionHeaders, t), questions.Select(q => (IReadOnlyList<string?>)[q.Question, q.WhoMightKnow.Length == 0 ? null : q.WhoMightKnow, null, null]));
        }

        var notes = TechnicalNotes(brief);
        if (notes.Count > 0)
        {
            document.Heading(2, t[TechnicalNotesHeading]).Quote(t[TechnicalNotesWarning]).Bullets(notes);
        }

        if (NotCovered(brief) is { } notCovered)
        {
            document.Paragraph(notCovered, italic: true);
        }

        return document;
    }

    private static void AddSection(MarkdownDocument document, Section section)
    {
        document.Heading(2, section.Heading);
        if (section.AsList)
        {
            document.Bullets(section.Texts);
        }
        else
        {
            foreach (var text in section.Texts)
            {
                document.Paragraph(text);
            }
        }

        document.Drawings(section.Drawings ?? []);
    }

    /// <summary>The confirmed lines of one section as they are shown to the team: a kept Tester note follows its line.</summary>
    public static IReadOnlyList<string> Texts(ConfirmedBrief brief, BriefSection section)
    {
        ArgumentNullException.ThrowIfNull(brief);
        return [.. brief.Lines(section).Select(l => l.KeptTesterNote is null ? l.Text : brief.Texts.Format("{0} (Tester note: {1})", l.Text, l.KeptTesterNote))];
    }

    /// <summary>The headers of a table in a language.</summary>
    public static IReadOnlyList<string> Headers(IReadOnlyList<string> headers, Text.Texts texts)
    {
        ArgumentNullException.ThrowIfNull(headers);
        ArgumentNullException.ThrowIfNull(texts);
        return [.. headers.Select(h => texts[h])];
    }

    private static Section Body(ConfirmedBrief brief, string heading, BriefSection section, bool asList) =>
        new(brief.Texts[heading], Texts(brief, section), asList, brief.DrawingsOf(section), section);
}
