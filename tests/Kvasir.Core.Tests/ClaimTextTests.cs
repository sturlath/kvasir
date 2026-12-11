using Kvasir.Core.Context;
using Kvasir.TestSupport;
using Shouldly;

namespace Kvasir.Core.Tests;

/// <summary>What counts as a note with an id. The format is described in <c>docs/examples/notes/README.md</c>.</summary>
public sealed class ClaimTextTests
{
    private const string TwoNotes =
        """
        # Overview

        An introduction that mentions OV-002 in passing.

        ### OV-001 First note
        - Status: current
        - Source: the repository, README

        The text of the first note.

        ### OV-002 Second note
        - Status: Planned

        The text of the second note.

        ## Another part

        Not part of any note.
        """;

    [Fact]
    public void A_note_has_its_id_title_status_and_text()
    {
        var notes = ClaimText.Parse(TwoNotes.ReplaceLineEndings("\n"));

        notes.Select(n => n.Id).ShouldBe(["OV-001", "OV-002"]);
        notes[0].Title.ShouldBe("First note");
        notes[0].Status.ShouldBe("current");
        notes[0].Text.ShouldBe("### OV-001 First note\n- Status: current\n- Source: the repository, README\n\nThe text of the first note.");
        notes[1].Status.ShouldBe("planned", "the status is kept in lower case");
        notes[1].Text.ShouldEndWith("The text of the second note.", customMessage: "a heading that is not a note closes the note above it");
    }

    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    public void Notes_are_read_the_same_with_either_line_ending(string newline)
    {
        var notes = ClaimText.Parse(TwoNotes.ReplaceLineEndings(newline));

        notes.Select(n => (n.Id, n.Status)).ShouldBe([("OV-001", "current"), ("OV-002", "planned")]);
        notes[0].Text.ShouldNotContain("\r");
    }

    [Theory]
    [InlineData("### OV-003 A note without a status\n\nText.", "no status line")]
    [InlineData("The idea is close to OV-001, see there.\n- Status: current", "the id is not at the start of the line")]
    [InlineData("OV-004 Title\none\ntwo\nthree\nfour\nStatus: current", "the status line comes too late")]
    [InlineData("### OV-005 First\n### OV-006 Second", "the next id line is not a status")]
    [InlineData("### OV-007 Title\n## Another heading\n- Status: current", "a heading in between belongs to something else")]
    [InlineData("### ov-008 Title\n- Status: current", "ids are capital letters")]
    [InlineData("### OV-0090 Title\n- Status: current", "an id has exactly three digits")]
    public void An_id_without_its_status_line_is_only_a_mention(string text, string because) =>
        ClaimText.Parse(text).ShouldBeEmpty(because);

    [Theory]
    [InlineData("### OV-012 Title\n- Status: current\n\nText.", "Title")]
    [InlineData("OV-012 Title\nStatus: current\nText.", "Title")]
    [InlineData("OV-012: Title\nStatus: current", "Title")]
    [InlineData("**OV-012** Title\n* **Status:** current", "Title")]
    [InlineData("  OV-012\n\n\n- Status: current", "")]
    [InlineData("OV-012 Title\nOwner: someone\nSource: somewhere\nNote: more\nStatus: current", "Title")]
    public void A_note_is_found_with_or_without_markdown(string text, string title)
    {
        var note = ClaimText.Parse(text).ShouldHaveSingleItem();

        note.Id.ShouldBe("OV-012");
        note.Title.ShouldBe(title);
        note.Status.ShouldBe("current");
    }

    [Fact]
    public void An_id_defined_twice_comes_back_twice()
    {
        var notes = ClaimText.Parse("### AB-001 One\n- Status: current\n\n### AB-001 Two\n- Status: draft");

        notes.Select(n => (n.Id, n.Title, n.Status)).ShouldBe([("AB-001", "One", "current"), ("AB-001", "Two", "draft")]);
    }

    [Fact]
    public void A_very_long_note_is_cut()
    {
        var note = ClaimText.Parse("### AB-001 Long\n- Status: current\n\n" + new string('x', ClaimText.MaxNoteChars * 2)).ShouldHaveSingleItem();

        note.Text.Length.ShouldBe(ClaimText.MaxNoteChars + 1);
        note.Text.ShouldEndWith("…");
    }

    [Theory]
    [InlineData("OV-012", true)]
    [InlineData("PLAT-001", true)]
    [InlineData("ABCDE-123", true)]
    [InlineData("ov-012", false)]
    [InlineData("OV-12", false)]
    [InlineData("OV-0123", false)]
    [InlineData("A-123", false)]
    [InlineData("ABCDEF-123", false)]
    [InlineData(" OV-012", false)]
    [InlineData("OV-012\n", false)]
    [InlineData("OV-012 and more", false)]
    [InlineData("A1", false)]
    [InlineData("M2", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Only_a_whole_id_is_an_id(string? value, bool expected) =>
        ClaimText.IsId(value).ShouldBe(expected);

    [Fact]
    public void Ids_are_found_anywhere_in_a_value_once_each()
    {
        ClaimText.IdsIn("OV-012, GL-034; see PLAT-021 and OV-012.").ShouldBe(["OV-012", "GL-034", "PLAT-021"]);
        ClaimText.IdsIn("Not ids: ov-001, OV-12, X-123, ABCDEF-123, OV-0123").ShouldBeEmpty();
        ClaimText.IdsIn(null).ShouldBeEmpty();
    }

    [Fact]
    public void The_sample_notes_follow_the_format()
    {
        var overview = ClaimText.Parse(SampleNotes.Read("overview.md"));
        var glossary = ClaimText.Parse(SampleNotes.Read("glossary.md"));
        var integrations = ClaimText.Parse(SampleNotes.Read("integrations.md"));

        overview.Select(n => n.Id).ShouldBe(Enumerable.Range(1, 12).Select(n => $"OV-{n:000}"));
        glossary.Select(n => n.Id).ShouldBe(Enumerable.Range(1, 8).Select(n => $"GL-{n:000}"));
        integrations.Select(n => n.Id).ShouldBe(Enumerable.Range(1, 6).Select(n => $"IN-{n:000}"));

        var all = overview.Concat(glossary).Concat(integrations).ToList();
        all.ShouldAllBe(n => n.Title.Length > 0 && n.Text.Length > n.Title.Length);
        all.Select(n => n.Status).Distinct().ShouldBe(["current", "planned", "draft", "historical"], ignoreOrder: true);
        overview.Single(n => n.Id == SampleNotes.Current).Status.ShouldBe("current");
        overview.Single(n => n.Id == SampleNotes.Planned).Status.ShouldBe("planned");
        all.ShouldNotContain(n => n.Id == SampleNotes.Unknown);
    }
}
