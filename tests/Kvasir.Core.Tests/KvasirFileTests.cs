using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Kvasir.Core.Brief;
using Kvasir.Core.Model;
using Kvasir.Core.Sharing;
using Shouldly;

namespace Kvasir.Core.Tests;

/// <summary>
/// The file one person sends another: a text to read, and a block of data Kvasir reads back. Only
/// the data is read, and nothing is taken from a file that is damaged, cut off or holds something
/// this version has no place for.
/// </summary>
public sealed class KvasirFileTests
{
    internal static readonly DateTimeOffset SentAt = new(2026, 11, 7, 14, 30, 0, TimeSpan.Zero);

    internal static SentBrief Sent(FeatureSession session, string sender = "Dana Sender") =>
        SentBrief.From(ConfirmedBrief.From(session), new SendStamp(sender, SentAt, session.Id, session.Revision));

    internal static string Write(SentBrief brief)
    {
        KvasirFile.TryWrite(brief, out var text, out var error).ShouldBeTrue(error);
        return text;
    }

    private static SentBrief Full() => Sent(new RenderedFilesTests().FullSession());

    /// <summary>A data block with a checksum that fits, around any JSON: what a file from another version could hold.</summary>
    internal static string Block(string json, int version = KvasirFile.Format)
    {
        var bytes = Encoding.UTF8.GetBytes(json);
        var payload = SHA256.HashData(bytes).Concat(bytes).ToArray();
        return $"Some text.\n\n{KvasirFile.BeginMark} v{version}\n{Convert.ToBase64String(payload)}\n{KvasirFile.EndMark}\n";
    }

    private static string Data(string file)
    {
        var read = KvasirFile.TryRead(file);
        read.Ok.ShouldBeTrue(read.Error);
        return JsonSerializer.Serialize(read.Brief);
    }

    [Fact]
    public void A_file_reads_back_as_it_was_written()
    {
        var sent = Full();

        var read = KvasirFile.TryRead(Write(sent));

        read.Error.ShouldBeNull();
        read.Checksum.ShouldNotBeNull().Length.ShouldBe(64);
        JsonSerializer.Serialize(read.Brief).ShouldBe(JsonSerializer.Serialize(sent));
        read.Brief!.Sender.ShouldBe("Dana Sender");
        read.Brief.Lines(BriefSection.OpenQuestions)[0].WhoMightKnow.ShouldBe("Site lead | IT");
    }

    // ---- the block alone, for a place that shows the brief in its own way

    private static string BlockOf(SentBrief brief)
    {
        KvasirFile.TryWriteBlock(brief, out var block, out var error).ShouldBeTrue(error);
        return block;
    }

    [Fact]
    public void The_block_alone_is_the_marks_and_base64_and_reads_back_as_the_file_does()
    {
        var sent = Full();

        var block = BlockOf(sent);

        block.ShouldStartWith($"{KvasirFile.BeginMark} v{KvasirFile.Format}\n");
        block.ShouldEndWith($"\n{KvasirFile.EndMark}");
        block.ShouldAllBe(c => char.IsAsciiLetterOrDigit(c) || c == '+' || c == '/' || c == '=' || c == '-' || c == ' ' || c == '\n');
        var read = KvasirFile.TryReadBlock(block);
        read.Error.ShouldBeNull();
        JsonSerializer.Serialize(read.Brief).ShouldBe(JsonSerializer.Serialize(sent));
        read.Checksum.ShouldBe(KvasirFile.TryRead(Write(sent)).Checksum, "the file holds this same block");
        Write(sent).ReplaceLineEndings("\n").ShouldContain(block);
    }

    [Fact]
    public void A_block_is_read_out_of_a_text_far_longer_than_a_file_may_be()
    {
        var sent = Full();
        var page = "<p>" + new string('x', KvasirFile.MaxBytes * 2) + "</p><![CDATA[" + BlockOf(sent) + "]]><p>after</p>";

        var read = KvasirFile.TryReadBlock(page);

        read.Error.ShouldBeNull();
        read.NoBlock.ShouldBeFalse();
        read.Brief!.Title.ShouldBe(sent.Title);
        KvasirFile.TryRead(page).Ok.ShouldBeFalse("a file that large is still refused");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    [InlineData("<p>A page someone wrote by hand.</p>")]
    public void A_text_without_a_block_says_so_and_a_damaged_block_is_another_thing(string? text)
    {
        var none = KvasirFile.TryReadBlock(text);
        none.Ok.ShouldBeFalse();
        none.NoBlock.ShouldBeTrue();

        var block = BlockOf(Full());
        var damaged = KvasirFile.TryReadBlock(block.Remove(block.Length / 2, 4));
        damaged.Ok.ShouldBeFalse();
        damaged.NoBlock.ShouldBeFalse();

        KvasirFile.TryRead("Just a note.").NoBlock.ShouldBeTrue();
    }

    [Fact]
    public void A_block_larger_than_the_limit_is_not_read()
    {
        var huge = $"{KvasirFile.BeginMark} v{KvasirFile.Format}\n{new string('A', KvasirFile.MaxBlockChars + 1)}\n{KvasirFile.EndMark}";

        var read = KvasirFile.TryReadBlock(huge);

        read.Ok.ShouldBeFalse();
        read.Error.ShouldNotBeNull().ShouldContain("too large");
    }

    [Fact]
    public void A_brief_that_can_not_be_sent_gets_no_block_either()
    {
        var session = new RenderedFilesTests().FullSession();
        session.Title = new string('t', SentBrief.MaxTitleChars + 1);

        KvasirFile.TryWriteBlock(Sent(session), out var block, out var error).ShouldBeFalse();

        block.ShouldBeEmpty();
        error.ShouldNotBeNull().ShouldContain("title is too long");
    }

    [Fact]
    public void The_file_is_unchanged() =>
        RenderedFilesTests.Golden("kvasir-file.md", Write(Full()));

    [Fact]
    public void The_readable_part_is_written_from_the_data_and_never_read()
    {
        var sent = Full();
        var file = Write(sent);

        file.ShouldStartWith(SentBriefDocument.Build(sent).ToMarkdown());
        file.ShouldContain("Fewer parcels go back to the carrier.");

        // Someone edits the text a person reads. What Kvasir takes is still the data as it was made.
        var edited = file.Replace("Fewer parcels go back to the carrier.", "Every parcel is free.", StringComparison.Ordinal);
        edited.ShouldNotBe(file);
        Data(edited).ShouldBe(JsonSerializer.Serialize(sent));
        Data(edited).ShouldNotContain("Every parcel is free.");
    }

    [Fact]
    public void A_hard_wrapped_or_quoted_block_still_reads()
    {
        var sent = Full();
        var file = Write(sent).ReplaceLineEndings("\n");

        // As a mail program quotes it: a mark before every line, the code fence gone, long lines broken.
        var quoted = string.Join("\r\n", file.Replace("```text\n", "", StringComparison.Ordinal).Replace("```", "", StringComparison.Ordinal)
            .Split('\n')
            .SelectMany(line => line.Chunk(40).Select(part => new string(part)).DefaultIfEmpty(""))
            .Select(line => "> " + line));

        Data(quoted).ShouldBe(JsonSerializer.Serialize(sent));
    }

    [Fact]
    public void A_damaged_data_block_is_refused()
    {
        var file = Write(Full());
        var at = file.IndexOf(KvasirFile.BeginMark, StringComparison.Ordinal) + 200;
        var damaged = file[..at] + (file[at] == 'A' ? 'B' : 'A') + file[(at + 1)..];

        var read = KvasirFile.TryRead(damaged);

        read.Ok.ShouldBeFalse();
        read.Brief.ShouldBeNull();
        read.Error.ShouldBe("The data in this file was changed or damaged after it was made. Ask the sender to send it again.");
    }

    [Fact]
    public void A_cut_off_file_is_refused()
    {
        var file = Write(Full());

        var read = KvasirFile.TryRead(file[..(file.IndexOf(KvasirFile.EndMark, StringComparison.Ordinal) - 30)]);

        read.Ok.ShouldBeFalse();
        read.Error.ShouldBe("The file is cut off: its end is missing. Ask the sender to send it again.");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    [InlineData("# Just a page\n\nSomeone wrote this by hand.")]
    public void Text_that_is_not_a_Kvasir_file_is_refused(string? text)
    {
        var read = KvasirFile.TryRead(text);

        read.Ok.ShouldBeFalse();
        read.Error.ShouldNotBeNullOrWhiteSpace();
    }

    [Theory]
    [InlineData("v١")]
    [InlineData("v١٢")]
    [InlineData("vv1")]
    [InlineData("")]
    public void A_version_mark_that_is_not_a_plain_number_is_refused_and_is_not_a_crash(string mark)
    {
        var file = Write(Full()).Replace($"{KvasirFile.BeginMark} v{KvasirFile.Format}", $"{KvasirFile.BeginMark} {mark}", StringComparison.Ordinal);

        var read = KvasirFile.TryRead(file);

        read.Ok.ShouldBeFalse();
        read.Error.ShouldBe("The data in this file was changed or damaged after it was made. Ask the sender to send it again.");
    }

    [Fact]
    public void A_file_from_a_newer_Kvasir_is_refused_in_plain_words()
    {
        var file = Write(Full()).Replace($"{KvasirFile.BeginMark} v{KvasirFile.Format}", $"{KvasirFile.BeginMark} v{KvasirFile.Format + 1}", StringComparison.Ordinal);

        var read = KvasirFile.TryRead(file);

        read.Ok.ShouldBeFalse();
        read.Error.ShouldBe("This file was made by a newer Kvasir. Update Kvasir to open it.");
    }

    [Fact]
    public void A_brief_too_large_for_one_file_is_not_written_and_a_text_that_large_is_not_read()
    {
        var session = new RenderedFilesTests().FullSession();
        new BriefEditor(new ManualClock(TestData.Start)).Confirmed(session, BriefSection.Goals, new string('g', KvasirFile.MaxBytes));

        KvasirFile.TryWrite(Sent(session), out var text, out var error).ShouldBeFalse("Kvasir never hands out a file it would refuse to open");
        text.ShouldBeEmpty();
        error.ShouldNotBeNull().ShouldContain("too large to send as one file");

        KvasirFile.TryRead(new string('x', KvasirFile.MaxBytes + 1)).Error.ShouldNotBeNull().ShouldContain("too large");
    }

    [Fact]
    public void A_long_line_travels_whole()
    {
        var session = new RenderedFilesTests().FullSession();
        var longLine = string.Join(' ', Enumerable.Repeat("The depot keeps every parcel for seven days.", 400));
        new BriefEditor(new ManualClock(TestData.Start)).Confirmed(session, BriefSection.ProblemAndContext, longLine);

        var read = KvasirFile.TryRead(Write(Sent(session)));

        read.Brief.ShouldNotBeNull().Lines(BriefSection.ProblemAndContext).ShouldContain(l => l.Text == longLine, "nothing is cut short");
    }

    [Fact]
    public void The_file_holds_no_unconfirmed_line_and_nothing_but_the_brief()
    {
        var session = new RenderedFilesTests().FullSession();
        session.Conversation.Add(new ConversationTurn { Role = TurnRole.Requester, Text = "CONVERSATION-ONLY words." });
        session.AddAnswer("ANSWER-ONLY words.");
        session.Materials.Add(new Material { Id = "M1", Kind = MaterialKinds.Imported, Title = "Old page", Origin = "pasted", Text = "MATERIAL-ONLY words." });
        session.Gaps.Findings.Add(new GapFinding { Id = "G1", Lens = Lenses.Scope, Problem = "FINDING-ONLY problem.", Question = "FINDING-ONLY question?" });
        session.SetExtra("moduleValue", "MODULE-ONLY value");

        var file = Write(Sent(session));
        var data = Data(file);

        foreach (var text in new[] { file, data })
        {
            text.ShouldNotContain("A suggestion nobody accepted.");
            text.ShouldNotContain("An alternative nobody named.");
            text.ShouldNotContain("A rejected goal.");
            text.ShouldNotContain("CONVERSATION-ONLY");
            text.ShouldNotContain("ANSWER-ONLY");
            text.ShouldNotContain("MATERIAL-ONLY");
            text.ShouldNotContain("FINDING-ONLY");
            text.ShouldNotContain("MODULE-ONLY");
            text.ShouldNotContain(session.ContextSourceIds[0], Case.Sensitive, "which sources the sender reads is the sender's");
        }

        data.ShouldContain("Fewer parcels go back to the carrier.");
        data.ShouldContain("Touches the message provider.");
    }

    [Theory]
    [InlineData("an unknown value", "\"hops\":[]", "\"hops\":[],\"somethingNew\":1")]
    [InlineData("an unknown section", "\"section\":\"goals\"", "\"section\":\"plan\"")]
    [InlineData("the header as a section", "\"section\":\"goals\"", "\"section\":\"header\"")]
    [InlineData("a section twice", "\"section\":\"goals\"", "\"section\":\"summary\"")]
    [InlineData("an unknown detail", "\"field\":\"requested-by\"", "\"field\":\"budget\"")]
    [InlineData("a section in other letters", "\"section\":\"goals\"", "\"section\":\"GOALS\"")]
    [InlineData("a detail in other letters", "\"field\":\"requested-by\"", "\"field\":\"Requested-By\"")]
    [InlineData("an unknown outcome", "\"outcome\":\"accepted-consequence\"", "\"outcome\":\"won\"")]
    [InlineData("an outcome as a number", "\"outcome\":\"accepted-consequence\"", "\"outcome\":1")]
    [InlineData("no title", "\"title\":\"Piece data in registration\"", "\"title\":\"  \"")]
    [InlineData("a title that is missing", "\"title\":\"Piece data in registration\",", "")]
    [InlineData("no sender", "\"sender\":\"Dana Sender\"", "\"sender\":null")]
    [InlineData("a line that is nothing", "{\"key\":\"B8\",\"text\":\"Fewer parcels go back to the carrier.\",\"testerPassed\":false}", "null")]
    [InlineData("a line with no text", "\"text\":\"Fewer parcels go back to the carrier.\"", "\"text\":\"\"")]
    [InlineData("sections that are nothing", "\"hops\":[]", "\"hops\":null")]
    [InlineData("a format this version does not know", "\"format\":4", "\"format\":7")]
    [InlineData("another format than the mark over the block says", "\"format\":4", "\"format\":3")]
    public void Data_this_version_has_no_place_for_is_refused_whole_even_with_a_checksum_that_fits(string what, string from, string to)
    {
        var camel = PayloadJson(Write(Full()));
        camel.ShouldContain(from, Case.Sensitive, $"the test for {what} must change something");

        var read = KvasirFile.TryRead(Block(camel.Replace(from, to, StringComparison.Ordinal)));

        read.Ok.ShouldBeFalse(what);
        read.Brief.ShouldBeNull();
        read.Error.ShouldNotBeNullOrWhiteSpace();
        KvasirFile.TryRead(Block(camel)).Ok.ShouldBeTrue("the same data unchanged reads");
    }

    /// <summary>The JSON inside a file's data block, as it was written.</summary>
    internal static string PayloadJson(string file)
    {
        var start = file.IndexOf(KvasirFile.BeginMark, StringComparison.Ordinal);
        var body = file[start..file.IndexOf(KvasirFile.EndMark, StringComparison.Ordinal)];
        var base64 = new string([.. body[(body.IndexOf('\n') + 1)..].Where(c => char.IsAsciiLetterOrDigit(c) || c is '+' or '/' or '=')]);
        return Encoding.UTF8.GetString(Convert.FromBase64String(base64).AsSpan(32));
    }
}
