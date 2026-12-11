using System.IO.Compression;
using System.Text;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using Shouldly;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

namespace Kvasir.Integrations.Tests;

public class DocumentTextExtractorTests
{
    private static readonly DocumentLimits Defaults = new();

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static MemoryStream Utf8(string text) => new(Encoding.UTF8.GetBytes(text));

    private static Task<ExtractedDocument> Extract(string fileName, byte[] bytes, DocumentLimits? limits = null) =>
        DocumentTextExtractor.ExtractAsync(fileName, new MemoryStream(bytes), limits ?? Defaults, Cancel);

    [Fact]
    public void Supported_extensions_are_the_four_kinds_of_document_and_code() =>
        DocumentTextExtractor.SupportedExtensions.ShouldBe([".txt", ".md", ".docx", ".pdf", .. CodeFiles.Extensions]);

    [Theory]
    [InlineData(".env")]
    [InlineData(".json")]
    [InlineData(".yaml")]
    [InlineData(".config")]
    [InlineData(".pem")]
    public void Files_where_keys_tend_to_be_written_are_not_code_kvasir_reads(string extension) =>
        CodeFiles.IsCode("settings" + extension).ShouldBeFalse();

    [Fact]
    public async Task A_code_file_is_read_as_text()
    {
        using var content = Utf8("public sealed class Pickup { }\n");

        var result = await DocumentTextExtractor.ExtractAsync("Pickup.cs", content, Defaults, Cancel);

        result.Text.ShouldBe("public sealed class Pickup { }");
    }

    // ---- text and markdown

    [Fact]
    public async Task A_text_file_is_read_as_utf8()
    {
        using var content = Utf8("Línea uno – ætti að virka\r\nLine two\n");

        var result = await DocumentTextExtractor.ExtractAsync("notes.txt", content, Defaults, Cancel);

        result.ShouldBe(new ExtractedDocument("Línea uno – ætti að virka\nLine two", Truncated: false));
    }

    [Fact]
    public async Task A_markdown_file_is_returned_as_it_is_written()
    {
        const string Markdown = "# Title\n\n- one\n- two\n\n| a | b |\n|---|---|\n| 1 | 2 |";

        var result = await Extract("C:\\Users\\someone\\Brief.MD", Encoding.UTF8.GetBytes(Markdown));

        result.Text.ShouldBe(Markdown);
        result.Truncated.ShouldBeFalse();
    }

    [Fact]
    public async Task A_byte_order_mark_is_not_part_of_the_text()
    {
        var utf8WithBom = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes("Hello")).ToArray();
        var utf16 = Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes("Halló")).ToArray();

        (await Extract("a.txt", utf8WithBom)).Text.ShouldBe("Hello");
        (await Extract("b.txt", utf16)).Text.ShouldBe("Halló");
    }

    [Fact]
    public async Task An_empty_file_gives_empty_text()
    {
        var result = await Extract("empty.txt", []);

        result.ShouldBe(new ExtractedDocument(string.Empty, Truncated: false));
    }

    // ---- limits

    [Fact]
    public async Task Text_longer_than_the_limit_is_cut_and_marked()
    {
        var result = await Extract("long.txt", Encoding.UTF8.GetBytes("abcdefghij"), new DocumentLimits(MaxChars: 4));

        result.ShouldBe(new ExtractedDocument("abcd", Truncated: true));
    }

    [Fact]
    public async Task Text_exactly_at_the_limit_is_not_marked_as_cut()
    {
        var result = await Extract("exact.txt", Encoding.UTF8.GetBytes("abcd\n"), new DocumentLimits(MaxChars: 4));

        result.ShouldBe(new ExtractedDocument("abcd", Truncated: false));
    }

    [Fact]
    public async Task A_cut_never_leaves_half_a_character()
    {
        var result = await Extract("emoji.txt", Encoding.UTF8.GetBytes("ab😀cd"), new DocumentLimits(MaxChars: 3));

        result.ShouldBe(new ExtractedDocument("ab", Truncated: true));
    }

    [Fact]
    public async Task A_file_over_the_size_limit_is_refused_with_a_plain_message()
    {
        var limits = new DocumentLimits(MaxBytes: 10);

        (await Extract("ok.txt", new byte[10].Select(_ => (byte)'a').ToArray(), limits)).Text.Length.ShouldBe(10);
        var ex = await Should.ThrowAsync<IntegrationException>(
            () => Extract("big.txt", new byte[11].Select(_ => (byte)'a').ToArray(), limits));

        ex.Failure.ShouldBe(IntegrationFailure.Failed);
        ex.Message.ShouldContain("too big");
    }

    [Fact]
    public async Task Only_one_byte_past_the_limit_is_ever_read_from_the_stream()
    {
        using var endless = new EndlessStream();

        var ex = await Should.ThrowAsync<IntegrationException>(
            () => DocumentTextExtractor.ExtractAsync("endless.txt", endless, new DocumentLimits(MaxBytes: 1000), Cancel));

        ex.Failure.ShouldBe(IntegrationFailure.Failed);
        endless.BytesRead.ShouldBeLessThan(200_000);
    }

    [Theory]
    [InlineData("report.doc")]
    [InlineData("sheet.xlsx")]
    [InlineData("page.html")]
    [InlineData("program.exe")]
    [InlineData("no-extension")]
    [InlineData("tricky.pdf.exe")]
    [InlineData("")]
    public async Task A_kind_of_file_kvasir_cannot_read_is_refused_without_reading_it(string fileName)
    {
        using var content = new EndlessStream();

        var ex = await Should.ThrowAsync<IntegrationException>(
            () => DocumentTextExtractor.ExtractAsync(fileName, content, Defaults, Cancel));

        ex.Failure.ShouldBe(IntegrationFailure.Failed);
        ex.Message.ShouldContain("Word, PDF or code file");
        content.BytesRead.ShouldBe(0);
    }

    // ---- docx

    [Fact]
    public async Task A_word_document_gives_its_paragraphs_and_tables()
    {
        var bytes = BuildDocx(
            new Paragraph(new Run(new Text("First paragraph"))),
            new Paragraph(
                new Run(new Text("Second ") { Space = SpaceProcessingModeValues.Preserve }),
                new Run(new Text("paragraph")),
                new Run(new Break(), new Text("after a line break"))),
            new Table(
                new TableRow(Cell("Name"), Cell("Value")),
                new TableRow(Cell("Limit"), Cell("10", "per day")),
                new TableRow(Cell("Empty"), Cell())),
            new Paragraph(new Run(new Text("Last paragraph"))));

        var result = await Extract("Brief.docx", bytes);

        result.Text.ShouldBe(
            "First paragraph\nSecond paragraph\nafter a line break\nName | Value\nLimit | 10 per day\nEmpty |\nLast paragraph");
        result.Truncated.ShouldBeFalse();
    }

    [Fact]
    public async Task A_word_document_is_cut_at_the_character_limit()
    {
        var bytes = BuildDocx(Enumerable.Range(0, 200).Select(i => new Paragraph(new Run(new Text($"Paragraph number {i}")))).ToArray<OpenXmlElement>());

        var result = await Extract("long.docx", bytes, new DocumentLimits(MaxChars: 50));

        result.Truncated.ShouldBeTrue();
        result.Text.Length.ShouldBeLessThanOrEqualTo(50);
        result.Text.ShouldStartWith("Paragraph number 0\nParagraph number 1\n");
    }

    [Fact]
    public async Task A_small_word_file_that_unpacks_into_a_huge_one_is_stopped()
    {
        // 20 million characters of text zip down to a few kilobytes: well under the upload
        // limit, far over what the document may unpack into (16 MB here).
        var huge = new string('a', 20_000_000);
        var limits = new DocumentLimits(MaxBytes: 1024 * 1024);
        var onlyHuge = BuildDocx(new Paragraph(new Run(new Text(huge))));
        var introThenHuge = BuildDocx(
            new Paragraph(new Run(new Text("Intro"))),
            new Paragraph(new Run(new Text(huge))));
        onlyHuge.Length.ShouldBeLessThan(1024 * 1024);

        var refused = await Should.ThrowAsync<IntegrationException>(() => Extract("bomb.docx", onlyHuge, limits));
        var partial = await Extract("bomb2.docx", introThenHuge, limits);

        refused.Failure.ShouldBe(IntegrationFailure.Failed);
        refused.Message.ShouldContain("unpacks");
        partial.ShouldBe(new ExtractedDocument("Intro", Truncated: true));
    }

    [Fact]
    public async Task A_link_to_somewhere_else_inside_a_word_document_is_text_only()
    {
        using var stream = new MemoryStream();
        using (var document = WordprocessingDocument.Create(stream, WordprocessingDocumentType.Document))
        {
            var main = document.AddMainDocumentPart();
            var link = main.AddHyperlinkRelationship(new Uri("http://169.254.169.254/latest/meta-data/"), isExternal: true);
            main.AddExternalRelationship(
                "http://schemas.openxmlformats.org/officeDocument/2006/relationships/attachedTemplate",
                new Uri("https://evil.example/template.dotm"));
            main.Document = new Document(new Body(
                new Paragraph(
                    new Run(new Text("See ") { Space = SpaceProcessingModeValues.Preserve }),
                    new Hyperlink(new Run(new Text("the metadata"))) { Id = link.Id })));
        }

        var result = await Extract("links.docx", stream.ToArray());

        result.Text.ShouldBe("See the metadata");
    }

    [Fact]
    public async Task A_damaged_word_document_is_a_clean_failure()
    {
        var notAZip = Encoding.UTF8.GetBytes("this is not a zip archive at all");
        var good = BuildDocx(new Paragraph(new Run(new Text("Hello"))));
        var cutShort = good[..(good.Length / 2)];

        foreach (var bytes in new[] { notAZip, cutShort, [] })
        {
            var ex = await Should.ThrowAsync<IntegrationException>(() => Extract("broken.docx", bytes));

            ex.Failure.ShouldBe(IntegrationFailure.Failed);
            ex.Message.ShouldContain("couldn't read this file");
        }
    }

    [Fact]
    public async Task A_zip_that_is_not_a_word_document_is_a_clean_failure()
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            await using var entry = zip.CreateEntry("readme.txt").Open();
            entry.Write(Encoding.UTF8.GetBytes("hello"));
        }

        var ex = await Should.ThrowAsync<IntegrationException>(() => Extract("renamed.docx", stream.ToArray()));

        ex.Failure.ShouldBe(IntegrationFailure.Failed);
    }

    [Fact]
    public async Task A_word_document_with_broken_xml_inside_is_a_clean_failure()
    {
        using var stream = new MemoryStream();
        stream.Write(BuildDocx(new Paragraph(new Run(new Text("Hello")))));
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
        {
            zip.GetEntry("word/document.xml").ShouldNotBeNull().Delete();
            await using var entry = zip.CreateEntry("word/document.xml").Open();
            entry.Write(Encoding.UTF8.GetBytes("<w:document xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"><w:body><w:p>"));
        }

        var ex = await Should.ThrowAsync<IntegrationException>(() => Extract("badxml.docx", stream.ToArray()));

        ex.Failure.ShouldBe(IntegrationFailure.Failed);
    }

    // ---- pdf

    [Fact]
    public async Task A_pdf_gives_the_text_of_its_pages()
    {
        var bytes = BuildPdf("Kvasir reads this page", "And this second page");

        var result = await Extract("Spec.pdf", bytes);

        result.Text.ShouldContain("Kvasir reads this page");
        result.Text.ShouldContain("And this second page");
        result.Text.IndexOf("Kvasir", StringComparison.Ordinal).ShouldBeLessThan(result.Text.IndexOf("second", StringComparison.Ordinal));
        result.Truncated.ShouldBeFalse();
    }

    [Fact]
    public async Task A_pdf_stops_at_the_page_limit_and_says_so()
    {
        var bytes = BuildPdf("Page one text", "Page two text", "Page three text");

        var result = await Extract("long.pdf", bytes, new DocumentLimits(MaxPdfPages: 2));

        result.Text.ShouldContain("Page one text");
        result.Text.ShouldContain("Page two text");
        result.Text.ShouldNotContain("Page three text");
        result.Truncated.ShouldBeTrue();
    }

    [Fact]
    public async Task A_damaged_or_empty_pdf_is_a_clean_failure()
    {
        var good = BuildPdf("Hello");
        var garbage = Encoding.ASCII.GetBytes("%PDF-1.7\nthis is not really a pdf\n%%EOF");
        var notPdf = Encoding.ASCII.GetBytes("plain text with a pdf name");

        foreach (var bytes in new[] { garbage, notPdf, [], good[..40] })
        {
            var ex = await Should.ThrowAsync<IntegrationException>(() => Extract("broken.pdf", bytes));

            ex.Failure.ShouldBe(IntegrationFailure.Failed);
            ex.Message.ShouldContain("couldn't read this file");
        }
    }

    // ---- time and cancellation

    [Fact]
    public async Task Cancelling_before_the_start_stops_at_once()
    {
        using var cancel = new CancellationTokenSource();
        await cancel.CancelAsync();
        using var content = Utf8("text");

        await Should.ThrowAsync<OperationCanceledException>(
            () => DocumentTextExtractor.ExtractAsync("a.txt", content, Defaults, cancel.Token));
    }

    [Fact]
    public async Task Cancelling_while_the_file_is_still_arriving_is_passed_on_as_a_cancellation()
    {
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Cancel);
        cancel.CancelAfter(TimeSpan.FromMilliseconds(50));
        using var content = new StalledStream();

        await Should.ThrowAsync<OperationCanceledException>(
            () => DocumentTextExtractor.ExtractAsync("slow.pdf", content, Defaults, cancel.Token));
    }

    [Fact]
    public async Task A_file_that_takes_too_long_becomes_a_timeout()
    {
        using var content = new StalledStream();
        var limits = new DocumentLimits(Timeout: TimeSpan.FromMilliseconds(50));

        var ex = await Should.ThrowAsync<IntegrationException>(
            () => DocumentTextExtractor.ExtractAsync("slow.docx", content, limits, Cancel));

        ex.Failure.ShouldBe(IntegrationFailure.Timeout);
        ex.Message.ShouldContain("too long");
    }

    [Fact]
    public async Task Parse_slots_are_given_back_whether_a_file_is_read_refused_or_cancelled()
    {
        // Many more files than there are slots, of every outcome. If any path kept its slot,
        // the later ones would wait forever and this would end in timeouts.
        var good = BuildDocx(new Paragraph(new Run(new Text("Hello"))));
        var pdf = BuildPdf("Hello");
        var broken = Encoding.UTF8.GetBytes("not a zip");
        var limits = new DocumentLimits(Timeout: TimeSpan.FromSeconds(20));

        var work = Enumerable.Range(0, DocumentTextExtractor.MaxConcurrentParses * 12).Select(async i =>
        {
            try
            {
                switch (i % 4)
                {
                    case 0:
                        return (await Extract("a.docx", good, limits)).Text;
                    case 1:
                        return (await Extract("a.pdf", pdf, limits)).Text;
                    case 2:
                        return (await Extract("a.docx", broken, limits)).Text;
                    default:
                        using (var cancelled = new CancellationTokenSource())
                        {
                            await cancelled.CancelAsync();
                            using var content = Utf8("text");
                            return (await DocumentTextExtractor.ExtractAsync("a.txt", content, limits, cancelled.Token)).Text;
                        }
                }
            }
            catch (IntegrationException ex)
            {
                return ex.Failure.ToString();
            }
            catch (OperationCanceledException)
            {
                return "cancelled";
            }
        });

        var results = await Task.WhenAll(work);

        results.ShouldNotContain(nameof(IntegrationFailure.Timeout));
        results.Count(r => r == "Hello").ShouldBe(results.Length / 2);
        results.Count(r => r == nameof(IntegrationFailure.Failed)).ShouldBe(results.Length / 4);
        results.Count(r => r == "cancelled").ShouldBe(results.Length / 4);
        (await Extract("after.txt", Encoding.UTF8.GetBytes("still works"), limits)).Text.ShouldBe("still works");
    }

    [Fact]
    public async Task The_stream_is_left_open_for_the_caller()
    {
        using var content = Utf8("text");

        await DocumentTextExtractor.ExtractAsync("a.txt", content, Defaults, Cancel);

        content.CanRead.ShouldBeTrue();
    }

    // ---- builders

    private static TableCell Cell(params string[] paragraphs) =>
        new(paragraphs.Length == 0
            ? [new Paragraph()]
            : paragraphs.Select(p => new Paragraph(new Run(new Text(p)))).ToArray<OpenXmlElement>());

    private static byte[] BuildDocx(params OpenXmlElement[] bodyContent)
    {
        using var stream = new MemoryStream();
        using (var document = WordprocessingDocument.Create(stream, WordprocessingDocumentType.Document))
        {
            var main = document.AddMainDocumentPart();
            main.Document = new Document(new Body(bodyContent));
        }

        return stream.ToArray();
    }

    private static byte[] BuildPdf(params string[] pageTexts)
    {
        using var builder = new PdfDocumentBuilder();
        // One of the 14 fonts every PDF reader knows, so no font file is needed.
        var font = builder.AddStandard14Font(Standard14Font.Helvetica);
        foreach (var text in pageTexts)
        {
            var page = builder.AddPage(UglyToad.PdfPig.Content.PageSize.A4);
            page.AddText(text, 12, new PdfPoint(50, 700), font);
        }

        return builder.Build();
    }

    /// <summary>A stream that never ends, and counts how much was taken from it.</summary>
    private sealed class EndlessStream : Stream
    {
        public long BytesRead { get; private set; }

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            Array.Fill(buffer, (byte)'a', offset, count);
            BytesRead += count;
            return count;
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    /// <summary>A stream that never delivers anything until it is cancelled.</summary>
    private sealed class StalledStream : Stream
    {
        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return 0;
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
