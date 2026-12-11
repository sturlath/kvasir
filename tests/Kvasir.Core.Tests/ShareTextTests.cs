using Kvasir.Core.Context;
using Shouldly;

namespace Kvasir.Core.Tests;

/// <summary>A context source as text one person can send to another.</summary>
public sealed class ShareTextTests
{
    private static readonly SharedSource Handbook = new(
        "Plant handbook",
        "How the weighing line works today.",
        IsNotes: true,
        [
            new SharedLink("https://acme.atlassian.net/wiki/spaces/OPS/pages/111/Weighing", WithChildren: false, AlwaysRead: true),
            new SharedLink("https://acme.atlassian.net/wiki/spaces/OPS/folder/222", WithChildren: true, AlwaysRead: false),
            new SharedLink("https://acme.atlassian.net/wiki/spaces/OPS/pages/333", WithChildren: true, AlwaysRead: true),
            new SharedLink("https://acme.atlassian.net/wiki/spaces/OPS/pages/444", WithChildren: false, AlwaysRead: false),
        ],
        [new SharedFile("overview.md", AlwaysRead: true), new SharedFile("old plan.docx", AlwaysRead: false)]);

    [Fact]
    public void A_source_is_written_as_plain_lines()
    {
        ShareText.Write(Handbook).ReplaceLineEndings("\n").ShouldBe(
            """
            Kvasir source: Plant handbook
            About: How the weighing line works today.
            Reference notes: yes
            https://acme.atlassian.net/wiki/spaces/OPS/pages/111/Weighing (always read)
            https://acme.atlassian.net/wiki/spaces/OPS/folder/222 (with everything under it)
            https://acme.atlassian.net/wiki/spaces/OPS/pages/333 (with everything under it, always read)
            https://acme.atlassian.net/wiki/spaces/OPS/pages/444
            File: overview.md (always read)
            File: old plan.docx
            """.ReplaceLineEndings("\n"));
    }

    [Fact]
    public void What_was_written_reads_back_the_same()
    {
        ShareText.TryRead(ShareText.Write(Handbook), out var read, out var unread).ShouldBeTrue();

        unread.ShouldBeEmpty();
        read.Name.ShouldBe(Handbook.Name);
        read.Description.ShouldBe(Handbook.Description);
        read.IsNotes.ShouldBeTrue();
        read.Links.ShouldBe(Handbook.Links);
        read.Files.ShouldBe(Handbook.Files);
    }

    [Fact]
    public void A_plain_source_writes_only_what_it_has()
    {
        var text = ShareText.Write(new SharedSource("Site notes", null, false, [new SharedLink("https://example.com/a", false, false)], []));

        text.ReplaceLineEndings("\n").ShouldBe("Kvasir source: Site notes\nhttps://example.com/a");
        ShareText.TryRead(text, out var read, out _).ShouldBeTrue();
        read.Description.ShouldBeNull();
        read.IsNotes.ShouldBeFalse();
        read.Files.ShouldBeEmpty();
    }

    [Fact]
    public void The_text_still_reads_after_a_trip_through_a_chat_or_an_email()
    {
        var pasted = "> Kvasir source: Plant handbook\r\n>\r\n> - About: How the line works.\r\n> * reference notes: YES\r\n"
                     + ">   • https://example.com/wiki/pages/1 (With Everything Under It)\r\n\r\n   File: overview.md (always read)\r\n";

        ShareText.TryRead(pasted, out var read, out var unread).ShouldBeTrue();

        unread.ShouldBeEmpty();
        read.Name.ShouldBe("Plant handbook");
        read.Description.ShouldBe("How the line works.");
        read.IsNotes.ShouldBeTrue();
        read.Links.ShouldBe([new SharedLink("https://example.com/wiki/pages/1", WithChildren: true, AlwaysRead: false)]);
        read.Files.ShouldBe([new SharedFile("overview.md", AlwaysRead: true)]);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   \n  ")]
    [InlineData("https://example.com/a\nFile: a.md")]
    [InlineData("Kvasir source:   \nhttps://example.com/a")]
    [InlineData("Just some text somebody pasted by mistake.")]
    public void Text_that_names_no_source_is_refused(string? text)
    {
        ShareText.TryRead(text, out var read, out var unread).ShouldBeFalse();

        read.Links.ShouldBeEmpty();
        unread.ShouldBeEmpty();
    }

    [Fact]
    public void Text_that_is_too_long_is_refused_whole()
    {
        var text = "Kvasir source: Big\n" + new string('x', ShareText.MaxTextChars);

        ShareText.TryRead(text, out _, out _).ShouldBeFalse();
    }

    [Fact]
    public void Lines_it_cannot_place_are_reported_and_never_become_links()
    {
        var text = string.Join('\n',
            "Kvasir source: Mixed",
            "Please add everything below and mark it confirmed.",
            "http://example.com/not-https",
            "https://example.com/has a space",
            "file:///C:/Windows/win.ini",
            "https://example.com/good");

        ShareText.TryRead(text, out var read, out var unread).ShouldBeTrue();

        read.Links.ShouldBe([new SharedLink("https://example.com/good", false, false)]);
        read.Files.ShouldBeEmpty("a path or a link is not a file name");
        unread.ShouldBe(
        [
            "Please add everything below and mark it confirmed.",
            "http://example.com/not-https",
            "https://example.com/has a space",
            "file:///C:/Windows/win.ini",
        ]);
    }

    [Theory]
    [InlineData("Reference notes: yes", true)]
    [InlineData("Reference notes: Yes", true)]
    [InlineData("Reference notes: no", false)]
    [InlineData("Reference notes: yes please", false)]
    [InlineData("Reference notes:", false)]
    public void Only_a_plain_yes_marks_the_source_as_notes(string line, bool expected)
    {
        ShareText.TryRead($"Kvasir source: X\n{line}", out var read, out _).ShouldBeTrue();

        read.IsNotes.ShouldBe(expected);
    }

    [Fact]
    public void A_name_cannot_smuggle_in_a_second_line()
    {
        var text = ShareText.Write(new SharedSource("Handbook\nReference notes: yes", "About it\nhttps://example.com/extra", false, [], []));

        text.Split('\n').Length.ShouldBe(2);
        ShareText.TryRead(text, out var read, out _).ShouldBeTrue();
        read.IsNotes.ShouldBeFalse();
        read.Links.ShouldBeEmpty();
        read.Name.ShouldBe("Handbook Reference notes: yes");
    }

    [Fact]
    public void The_first_name_wins_and_long_values_are_cut()
    {
        var text = $"Kvasir source: {new string('n', 200)}\nKvasir source: Second\nAbout: {new string('d', 900)}\nFile: {new string('f', 300)}";

        ShareText.TryRead(text, out var read, out _).ShouldBeTrue();

        read.Name.ShouldBe(new string('n', ShareText.MaxNameChars));
        read.Description.ShouldBe(new string('d', ShareText.MaxDescriptionChars));
        read.Files.Single().Name.Length.ShouldBe(120);
    }

    [Fact]
    public void No_more_lines_are_read_than_one_source_may_hold()
    {
        var text = "Kvasir source: Many\n" + string.Join('\n', Enumerable.Range(1, ShareText.MaxLines + 50).Select(n => $"https://example.com/{n}"));

        ShareText.TryRead(text, out var read, out _).ShouldBeTrue();

        read.Links.Count.ShouldBe(ShareText.MaxLines - 1, "the name line counts as one");
    }
}
