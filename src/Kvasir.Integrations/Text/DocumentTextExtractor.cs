using System.Globalization;
using System.Text;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;
using UglyToad.PdfPig.Exceptions;

namespace Kvasir.Integrations;

/// <summary>How much of an uploaded document Kvasir is willing to read, and for how long.</summary>
/// <param name="MaxBytes">Largest file accepted. A bigger file is refused.</param>
/// <param name="MaxChars">Most text returned. Longer text is cut and marked as truncated.</param>
/// <param name="MaxPdfPages">Most PDF pages read. Later pages are skipped and the result is marked as truncated.</param>
/// <param name="Timeout">Longest time to spend on one file. Thirty seconds when not set.</param>
public sealed record DocumentLimits(
    long MaxBytes = 10 * 1024 * 1024,
    int MaxChars = 200_000,
    int MaxPdfPages = 300,
    TimeSpan? Timeout = null);

/// <summary>The text of a document, and whether some of it was left out because of the limits.</summary>
public sealed record ExtractedDocument(string Text, bool Truncated);

/// <summary>
/// Gets the text out of an uploaded .txt, .md, .docx or .pdf file. It reads only the bytes it is
/// given: links, external relationships and remote resources inside the file are never followed.
/// </summary>
public static class DocumentTextExtractor
{
    private const long MinUnpackedDocxBytes = 16 * 1024 * 1024;
    private const long UnpackedDocxFactor = 8;

    private static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(30);

    /// <summary>How many documents may be parsed at the same time, at most half the cores.</summary>
    internal static int MaxConcurrentParses { get; } = Math.Max(2, Environment.ProcessorCount / 2);

    private static readonly SemaphoreSlim ParseSlots = new(MaxConcurrentParses, MaxConcurrentParses);

    /// <summary>The file endings that can be read, lower-case with the dot.</summary>
    public static IReadOnlyList<string> SupportedExtensions { get; } = [".txt", ".md", ".docx", ".pdf", .. CodeFiles.Extensions];

    /// <summary>
    /// Reads the stream (up to the size limit) and returns its text. The stream is not closed.
    /// Throws <see cref="IntegrationException"/> with a plain message when the file is too big,
    /// of a kind Kvasir cannot read, damaged, or takes too long.
    /// </summary>
    public static async Task<ExtractedDocument> ExtractAsync(
        string fileName,
        Stream content,
        DocumentLimits limits,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(fileName);
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(limits);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limits.MaxBytes, nameof(limits));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limits.MaxChars, nameof(limits));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limits.MaxPdfPages, nameof(limits));

        var extension = Path.GetExtension(fileName).ToLowerInvariant();
        if (!SupportedExtensions.Contains(extension))
        {
            throw new IntegrationException(
                IntegrationFailure.Failed,
                "Kvasir can't read this kind of file. Use a text, Markdown, Word, PDF or code file, or paste the text instead.");
        }

        using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutSource.CancelAfter(limits.Timeout ?? DefaultTimeout);
        var token = timeoutSource.Token;

        try
        {
            var bytes = await BufferAsync(content, limits.MaxBytes, token).ConfigureAwait(false);

            // Parsing is CPU work, so it runs off the caller's thread. The parsers check the token
            // between pages and paragraphs and stop there. WaitAsync is for a file that stalls
            // inside a single page: the caller still gets the timeout on time, but that parse
            // cannot be stopped from here and keeps its thread. So parses take a slot and hold it
            // until they have really ended. Stuck files can then use up the slots, and later
            // uploads time out waiting, but they cannot take every core of the server.
            await ParseSlots.WaitAsync(token).ConfigureAwait(false);
            var parsing = Task.Run(
                () =>
                {
                    try
                    {
                        return Extract(extension, bytes, limits, token);
                    }
                    finally
                    {
                        ParseSlots.Release();
                    }
                },
                // Not the token: a task cancelled before it starts would never give its slot back.
                // Extract checks the token as its first step instead.
                CancellationToken.None);
            return await parsing.WaitAsync(token).ConfigureAwait(false);
        }
        catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw new IntegrationException(
                IntegrationFailure.Timeout,
                "Reading this file took too long. Try a smaller file, or paste the text instead.",
                ex);
        }
    }

    private static async Task<byte[]> BufferAsync(Stream content, long maxBytes, CancellationToken cancellationToken)
    {
        // One byte more than allowed is enough to know the file is too big, without reading all of it.
        var limit = Math.Min(maxBytes, Array.MaxLength - 1);
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = await content.ReadAsync(chunk, cancellationToken).ConfigureAwait(false)) > 0)
        {
            if (buffer.Length + read > limit)
            {
                var megabytes = Math.Max(1, limit / (1024 * 1024)).ToString(CultureInfo.InvariantCulture);
                throw new IntegrationException(
                    IntegrationFailure.Failed,
                    $"This file is too big. Kvasir reads files up to {megabytes} MB. Try a smaller file, or paste the part that matters.");
            }

            buffer.Write(chunk, 0, read);
        }

        return buffer.ToArray();
    }

    private static ExtractedDocument Extract(string extension, byte[] bytes, DocumentLimits limits, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var sink = new TextSink(limits.MaxChars);
        try
        {
            switch (extension)
            {
                case ".docx":
                    ReadDocx(bytes, limits.MaxBytes, sink, cancellationToken);
                    break;
                case ".pdf":
                    ReadPdf(bytes, limits.MaxPdfPages, sink, cancellationToken);
                    break;
                default:
                    ReadText(bytes, sink, cancellationToken);
                    break;
            }
        }
        catch (PdfDocumentEncryptedException ex)
        {
            throw new IntegrationException(
                IntegrationFailure.Failed,
                "This PDF is protected with a password, so Kvasir can't read it. Save a copy without the password, or paste the text instead.",
                ex);
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not IntegrationException)
        {
            // The parsers throw many different exception types for damaged files. None of them
            // should reach the user as they are.
            throw Unreadable(ex);
        }

        return sink.ToDocument();
    }

    private static IntegrationException Unreadable(Exception? inner = null) =>
        new(
            IntegrationFailure.Failed,
            "Kvasir couldn't read this file. It may be damaged or not really the kind of file its name says. Try saving it again, or paste the text instead.",
            inner);

    private static void ReadText(byte[] bytes, TextSink sink, CancellationToken cancellationToken)
    {
        using var stream = new MemoryStream(bytes, writable: false);
        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        var chunk = new char[8192];
        int read;
        while (!sink.Truncated && (read = reader.Read(chunk, 0, chunk.Length)) > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            foreach (var c in chunk.AsSpan(0, read))
            {
                // Windows line endings become plain ones; stray NULs (a binary file with a text name) are dropped.
                if (c is not ('\r' or '\0'))
                {
                    sink.Append(c);
                }
            }
        }
    }

    private static void ReadDocx(byte[] bytes, long maxBytes, TextSink sink, CancellationToken cancellationToken)
    {
        using var stream = new MemoryStream(bytes, writable: false);
        using var document = WordprocessingDocument.Open(stream, isEditable: false);
        var body = document.MainDocumentPart ?? throw Unreadable();

        // A .docx is a zip, and a small zip can unpack into gigabytes. The unpacked text part is
        // allowed to be several times the upload limit, and no more.
        var unpackedLimit = Math.Max(MinUnpackedDocxBytes, Math.Min(maxBytes, long.MaxValue / UnpackedDocxFactor) * UnpackedDocxFactor);
        var oversized = UnpacksToMoreThan(body, unpackedLimit, cancellationToken);

        // Read the main document part as a stream of elements rather than loading it whole, so
        // reading stops as soon as the character limit is reached. Only this part is read;
        // relationships to other files or web addresses are never opened.
        using var reader = new OpenXmlPartReader(body, new OpenXmlPartReaderOptions { MaxCharactersInPart = unpackedLimit });
        try
        {
            ReadDocxElements(reader, sink, cancellationToken);
        }
        catch (Exception ex) when (oversized && ex is not OperationCanceledException)
        {
            // The reader stopped at the unpacked limit. Keep what was read before it.
            if (sink.IsEmpty)
            {
                throw new IntegrationException(
                    IntegrationFailure.Failed,
                    "This document unpacks into far more than Kvasir reads. Try a smaller file, or paste the part that matters.",
                    ex);
            }

            sink.MarkTruncated();
        }
    }

    /// <summary>Unpacks the part and counts, without keeping anything, to see whether it is past the limit.</summary>
    private static bool UnpacksToMoreThan(OpenXmlPart part, long limit, CancellationToken cancellationToken)
    {
        using var unpacked = part.GetStream(FileMode.Open, FileAccess.Read);
        var chunk = new byte[81920];
        long total = 0;
        int read;
        while ((read = unpacked.Read(chunk, 0, chunk.Length)) > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            total += read;
            if (total > limit)
            {
                return true;
            }
        }

        return false;
    }

    private static void ReadDocxElements(OpenXmlReader reader, TextSink sink, CancellationToken cancellationToken)
    {
        var rowCells = new Stack<int>();
        var cellDepth = 0;
        var elements = 0;

        while (!sink.Truncated && reader.Read())
        {
            if ((++elements & 0xFF) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            var type = reader.ElementType;
            if (reader.IsStartElement)
            {
                if (type == typeof(Text))
                {
                    sink.Append(reader.GetText());
                }
                else if (type == typeof(TabChar))
                {
                    sink.Append(' ');
                }
                else if (type == typeof(Break) || type == typeof(CarriageReturn))
                {
                    sink.Append(cellDepth > 0 ? ' ' : '\n');
                }
                else if (type == typeof(TableRow))
                {
                    rowCells.Push(0);
                }
                else if (type == typeof(TableCell))
                {
                    if (rowCells.TryPop(out var cells))
                    {
                        if (cells > 0)
                        {
                            sink.Append(" | ");
                        }

                        rowCells.Push(cells + 1);
                    }

                    cellDepth++;
                }
            }

            // Not an "else": an empty element can be reported as start and end in one step.
            if (reader.IsEndElement)
            {
                if (type == typeof(Paragraph))
                {
                    sink.Append(cellDepth > 0 ? ' ' : '\n');
                }
                else if (type == typeof(TableCell))
                {
                    cellDepth = Math.Max(0, cellDepth - 1);
                    sink.TrimTrailingSpaces();
                }
                else if (type == typeof(TableRow))
                {
                    rowCells.TryPop(out _);
                    sink.Append(cellDepth > 0 ? ' ' : '\n');
                }
            }
        }
    }

    private static void ReadPdf(byte[] bytes, int maxPages, TextSink sink, CancellationToken cancellationToken)
    {
        using var document = PdfDocument.Open(bytes);
        var pages = Math.Min(document.NumberOfPages, maxPages);
        for (var number = 1; number <= pages && !sink.Truncated; number++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var text = ContentOrderTextExtractor.GetText(document.GetPage(number));
            if (!string.IsNullOrWhiteSpace(text))
            {
                sink.Append(text.Replace("\r", string.Empty, StringComparison.Ordinal).Trim());
                sink.Append("\n\n");
            }
        }

        if (document.NumberOfPages > maxPages)
        {
            sink.MarkTruncated();
        }
    }

    /// <summary>Collects text up to the character limit and remembers whether anything was cut.</summary>
    private sealed class TextSink(int maxChars)
    {
        private readonly StringBuilder _text = new();

        public bool Truncated { get; private set; }

        public void Append(char c)
        {
            if (_text.Length < maxChars)
            {
                _text.Append(c);
            }
            else if (!char.IsWhiteSpace(c))
            {
                // Only real text counts as cut; a closing line break past the limit does not.
                Truncated = true;
            }
        }

        public void Append(string text)
        {
            var room = maxChars - _text.Length;
            if (text.Length <= room)
            {
                _text.Append(text);
                return;
            }

            _text.Append(text, 0, room);
            if (!text.AsSpan(room).IsWhiteSpace())
            {
                Truncated = true;
            }
        }

        public bool IsEmpty => _text.Length == 0;

        public void MarkTruncated() => Truncated = true;

        public void TrimTrailingSpaces()
        {
            while (_text.Length > 0 && _text[^1] == ' ')
            {
                _text.Length--;
            }
        }

        public ExtractedDocument ToDocument()
        {
            // Do not leave half of a two-part character at the cut.
            if (Truncated && _text.Length > 0 && char.IsHighSurrogate(_text[^1]))
            {
                _text.Length--;
            }

            return new ExtractedDocument(_text.ToString().Trim(), Truncated);
        }
    }
}
