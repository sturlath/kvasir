using System.Globalization;
using Kvasir.Core.Brief;
using Kvasir.Core.Model;
using Kvasir.Core.Publish;

namespace Kvasir.Core.Sharing;

/// <summary>
/// What a sent brief is about, to read before anything else: the brief's own confirmed Summary
/// lines, and facts counted from it. No text here is written by the AI for the occasion.
/// </summary>
public sealed record BriefSummary(IReadOnlyList<string> Summary, IReadOnlyList<MarkdownField> Facts)
{
    public const string NoSummary = "The brief has no summary line.";

    /// <param name="brief">The brief as it was sent.</param>
    /// <param name="withPlan">False to leave out the fact about the developer's part.</param>
    /// <param name="texts">The language to say the facts in: the brief's own when nothing is given, the screen's for a screen.</param>
    public static BriefSummary Of(SentBrief brief, bool withPlan = true, Text.Texts? texts = null)
    {
        ArgumentNullException.ThrowIfNull(brief);
        var t = texts ?? brief.Texts;

        var lines = brief.Sections.Sum(s => s.Lines.Count);
        var filled = brief.Sections.Count(s => s.Lines.Count > 0);
        var facts = new List<MarkdownField>
        {
            new(t["Sent by"], brief.Sender),
            new(t["Exported"], ConfirmedBrief.Day(brief.SentAt)),
            new(t["Readiness"], brief.Missing.Count == 0
                ? $"DOR {Number(brief.DorLevel)}"
                : t.Format("DOR {0}. Still missing: {1}", Number(brief.DorLevel), string.Join("; ", brief.Missing))),
            new(t["Confirmed lines"], t.Format("{0} in {1} of {2} sections", Number(lines), Number(filled), Number(Sections.BodySections.Count))),
            new(t["Open questions"], Number(brief.Lines(BriefSection.OpenQuestions).Count)),
            new(t["Critic questions in the Challenge Log"], Number(brief.ChallengeLog.Count)),
        };

        // Counted before the choice: accepting the brief as it is accepts its drawings with it.
        var drawings = (brief.Drawings ?? []).Count(d => withPlan || !(Sections.TryParseSection(d.Section, out var under) && Sections.IsPlan(under)));
        if (drawings > 0)
        {
            facts.Add(new(t["Drawings"], t.Format("{0}, drawn by the sender's Kvasir from lines the sender accepted", Number(drawings))));
        }

        if (brief.TechnicalNotes.Count > 0)
        {
            facts.Add(new(t["Technical notes"], t.Format("{0}, written by Kvasir from the sender's reference notes and not confirmed by anyone", Number(brief.TechnicalNotes.Count))));
        }

        if (brief.CheckedByReviewer)
        {
            facts.Add(new(t["Who confirmed it"], t[ConfirmedBrief.ReviewerNote]));
        }

        if (withPlan && brief.Plan is { } plan && brief.HasPlan)
        {
            facts.Add(new(
                t[DeveloperPlan.Heading],
                t.Format(
                    "{0} lines in {1} of {2} parts, {3} of them questions for the requester. Written by a developer, not confirmed by the requester",
                    Number(plan.Sum(s => s.Lines.Count)), Number(plan.Count(s => s.Lines.Count > 0)), Number(Sections.PlanSections.Count), Number(brief.Lines(BriefSection.PlanQuestions).Count))));
        }

        for (var i = brief.Hops.Count - 1; i >= 0; i--)
        {
            var receiver = i + 1 < brief.Hops.Count ? brief.Hops[i + 1].From : brief.Sender;
            var hop = brief.Hops[i];
            facts.Add(new(
                t["Before that"],
                t.Format("{0} received it from {1} (exported {2}) and accepted it as received on {3}", receiver, hop.From, ConfirmedBrief.Day(hop.SentAt), ConfirmedBrief.Day(hop.At))));
        }

        return new BriefSummary([.. brief.Lines(BriefSection.Summary).Select(l => l.Text)], facts);
    }

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);
}

/// <summary>
/// The part of a Kvasir file a person reads: the summary and the facts, then the whole brief. It is
/// written from the data alone. The screen that opens a file shows this same document from the data
/// it read, so what the receiver reads is what they accept.
/// </summary>
public static class SentBriefDocument
{
    public const string Intro =
        "A feature brief exported from Kvasir. To carry on from it, open this file in Kvasir: on the Features page, choose \"or open a brief someone shared\", then \"As a file\".";

    public const string SummaryHeading = "What it is about";

    public const string BriefHeading = "The brief";

    public const string NothingConfirmed = "Nothing confirmed.";

    public const string TechnicalNotesWarning =
        "Written by the sender's Kvasir from the sender's reference notes. Not confirmed by the requester or the team.";

    /// <param name="brief">The brief as it was sent.</param>
    /// <param name="withPlan">
    /// False for the brief alone, without the developer's part: what a receiver's interviewer may read.
    /// </param>
    public static MarkdownDocument Build(SentBrief brief, bool withPlan = true)
    {
        ArgumentNullException.ThrowIfNull(brief);
        var t = brief.Texts;
        var summary = BriefSummary.Of(brief, withPlan);
        var document = new MarkdownDocument().Heading(1, brief.Title).Quote(t[Intro]).Heading(2, t[SummaryHeading]);
        if (summary.Summary.Count == 0)
        {
            document.Paragraph(t[BriefSummary.NoSummary], italic: true);
        }
        else
        {
            foreach (var line in summary.Summary)
            {
                document.Paragraph(line);
            }
        }

        AddDrawings(document, brief, BriefSection.Summary);

        document.Fields([.. summary.Facts]).Heading(2, t[BriefHeading]);

        if (brief.Details.Count > 0)
        {
            document.Table(
                ["", ""],
                brief.Details.Select(d => (IReadOnlyList<string?>)[Sections.TryParseField(d.Field, out var field) ? Sections.Title(field, t) : d.Field, d.Value]),
                boldFirstColumn: true);
        }

        foreach (var section in Sections.BodySections.Where(s => s != BriefSection.Summary))
        {
            document.Heading(3, Sections.Title(section, t));
            var lines = brief.Lines(section);
            if (lines.Count == 0)
            {
                document.Paragraph(t[NothingConfirmed], italic: true);
            }
            else if (section == BriefSection.OpenQuestions)
            {
                document.Table([t["Question"], t["Who might know"]], lines.Select(l => (IReadOnlyList<string?>)[l.Text, l.WhoMightKnow]));
            }
            else
            {
                document.Bullets(lines.Select(l => l.TesterNote is null ? l.Text : t.Format("{0} (Tester note: {1})", l.Text, l.TesterNote)));
            }

            AddDrawings(document, brief, section);
        }

        if (brief.ChallengeLog.Count > 0)
        {
            document.Heading(3, t[PlanningPage.ChallengeLogHeading]).Table(
                PlanningPage.Headers(PlanningPage.ChallengeHeaders, t),
                brief.ChallengeLog.Select(a => (IReadOnlyList<string?>)[a.Critic, a.Question, a.Answer, t[Critics.OutcomeName(a.Outcome)]]));
        }

        if (brief.TechnicalNotes.Count > 0)
        {
            document.Heading(3, t[PlanningPage.TechnicalNotesHeading]).Quote(t[TechnicalNotesWarning]).Bullets(brief.TechnicalNotes.Select(n =>
                n.NoteIds.Count > 0 ? $"{n.Text} [{string.Join(", ", n.NoteIds)}]" : n.Text));
        }

        if (withPlan && brief.HasPlan)
        {
            // The developer's part is not the brief: it comes last, under its own heading and note.
            AddPlan(document.Heading(2, t[DeveloperPlan.Heading]), brief);
        }

        return document;
    }

    /// <summary>The developer's part alone, as it came with a brief: what a receiver's Plan step may read.</summary>
    public static MarkdownDocument BuildPlan(SentBrief brief)
    {
        ArgumentNullException.ThrowIfNull(brief);
        return AddPlan(new MarkdownDocument().Heading(1, brief.Texts.Format(DeveloperPlan.TitleFormat, brief.Title)), brief);
    }

    /// <summary>
    /// The drawings of a section in words. The file is one text file, so it holds no picture: the
    /// receiver's Kvasir draws each one again from the data.
    /// </summary>
    private static void AddDrawings(MarkdownDocument document, SentBrief brief, BriefSection section)
    {
        foreach (var drawing in brief.DrawingsOf(section))
        {
            document.Paragraph(drawing.OutOfDate
                    ? brief.Texts.Format("Drawing: {0} (a line it shows was changed since, so it may be out of date)", drawing.Title)
                    : brief.Texts.Format("Drawing: {0}", drawing.Title))
                .Bullets(Publish.Drawings.SvgDrawing.AsText(drawing.Kind, drawing.Data, brief.Texts));
        }
    }

    private static MarkdownDocument AddPlan(MarkdownDocument document, SentBrief brief)
    {
        var t = brief.Texts;
        document.Quote(t[DeveloperPlan.Note]);
        foreach (var section in Sections.PlanSections)
        {
            document.Heading(3, Sections.Title(section, t));
            var lines = brief.Lines(section);
            if (lines.Count == 0)
            {
                document.Paragraph(t[DeveloperPlan.NothingYet], italic: true);
            }
            else
            {
                document.Bullets(lines.Select(l => l.Text));
            }

            AddDrawings(document, brief, section);
        }

        return document;
    }
}
