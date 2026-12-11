using System.Runtime.CompilerServices;
using Kvasir.Core.Brief;
using Kvasir.Core.Model;
using Kvasir.Core.Publish;
using Shouldly;

namespace Kvasir.Core.Tests;

/// <summary>
/// What the renderers write for one full brief, compared with copies frozen in <c>Golden/</c>. A
/// change to the way a file is built must not change what it holds by accident.
/// </summary>
public sealed class RenderedFilesTests
{
    private readonly BriefEditor _editor = new(new ManualClock(TestData.Start));

    [Fact]
    public void Brief_md_is_unchanged() =>
        Golden("brief.md", BriefMarkdownRenderer.Render(FullSession()));

    [Fact]
    public void Brief_md_for_readers_is_unchanged() =>
        Golden("brief-for-readers.md", BriefMarkdownRenderer.Render(FullSession(), withSourceTags: false));

    [Fact]
    public void The_confluence_page_is_unchanged() =>
        Golden("confluence-page.xml", ConfluencePageRenderer.Render(ConfirmedBrief.From(FullSession()), "a1"));

    [Fact]
    public void An_empty_brief_md_is_unchanged() =>
        Golden("brief-empty.md", BriefMarkdownRenderer.Render(TestData.NewSession()));

    /// <summary>A brief with something in every part, including text that needs escaping.</summary>
    internal FeatureSession FullSession()
    {
        var session = _editor.Dor2Session();
        session.NotesDate = "2026-11-07";
        session.ContextSourceIds = ["0123456789abcdef0123456789abcdef"];
        _editor.ConfirmedHeader(session, HeaderField.FeatureLink, "https://example.com/features/12");
        _editor.ConfirmedHeader(session, HeaderField.Application, "Parcel Desk | Lockers");
        _editor.Confirmed(session, BriefSection.Goals, "Fewer parcels go back to the carrier.");
        _editor.Confirmed(session, BriefSection.NonGoals, "No change to the courier app.");
        _editor.Confirmed(session, BriefSection.RisksAndUnknowns, "Recipients may see two texts in one day.");
        _editor.Confirmed(session, BriefSection.SolutionDirection, "Send the reminder with the pickup code.");
        var vague = _editor.Confirmed(session, BriefSection.AcceptanceCriteria, "It works well.");
        _editor.RecordTester(session, vague.Id, vague.Revision, LensState.Flagged, "Not observable.");
        _editor.KeepDespiteFlag(session, vague.Id);
        var question = _editor.Confirmed(session, BriefSection.OpenQuestions, "Scale A | scale B: which one?");
        question.WhoMightKnow = "Site lead | IT";
        _editor.Confirmed(session, BriefSection.OpenQuestions, "Who pays for the texts?");
        _editor.Confirmed(session, BriefSection.Alternatives, "Print the pickup date on the paper notice: not chosen, because recipients lose the notice.");
        _editor.Confirmed(session, BriefSection.Figures, "Parcels sent back to the carrier: about 120 a week (60 × 2 depots)");
        _editor.Suggested(session, BriefSection.Alternatives, "An alternative nobody named.");
        _editor.Suggested(session, BriefSection.Summary, "A suggestion nobody accepted.");
        _editor.Rejected(session, BriefSection.Goals, "A rejected goal.");
        session.AddChallenge(Critics.Operator, "Left | right?", "First line\nsecond | line", ChallengeOutcome.AcceptedConsequence);
        _editor.AddSuggestion(session, BriefSection.TechnicalNotes, null, "Touches the message provider.", ["IN-003"]);
        return session;
    }

    internal static void Golden(string name, string actual, [CallerFilePath] string source = "")
    {
        var path = Path.Combine(Path.GetDirectoryName(source)!, "Golden", name);
        actual = actual.ReplaceLineEndings("\n");
        if (!File.Exists(path))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, actual);
            throw new InvalidOperationException($"No frozen copy of {name} existed, so one was written to {path}. Check it, then run the test again.");
        }

        actual.ShouldBe(File.ReadAllText(path).ReplaceLineEndings("\n"));
    }
}
