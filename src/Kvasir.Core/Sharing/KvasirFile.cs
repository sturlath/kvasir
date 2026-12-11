using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Kvasir.Core.Sharing;

/// <summary>What reading a Kvasir file gave: the brief and its checksum, or why it could not be read.</summary>
public sealed record KvasirFileRead(SentBrief? Brief, string? Checksum, string? Error)
{
    public bool Ok => Brief is not null;

    /// <summary>True when the text holds no block of data at all, as opposed to one that can't be read.</summary>
    public bool NoBlock { get; init; }
}

/// <summary>
/// The file one person sends another to hand a brief on: a Markdown text a person can read, and
/// under it a block of data Kvasir reads back. Only the data is ever read; the readable text is
/// written from the same data and never parsed. The data carries a checksum, which shows damage
/// and hand edits. It does not show who made the file.
/// </summary>
public static partial class KvasirFile
{
    /// <summary>The version of the data this Kvasir writes. It reads this one and every earlier one.</summary>
    public const int Format = 4;

    /// <summary>The first format that may carry the In numbers section. A file of an earlier format still reads.</summary>
    public const int FirstFormatWithFigures = 4;

    /// <summary>The first format in which every line carries its key. A file of an earlier format has none.</summary>
    public const int FirstFormatWithKeys = 3;

    /// <summary>The first format that may carry a developer's part. A file of an earlier format still reads.</summary>
    public const int FirstFormatWithPlan = 2;

    /// <summary>The largest file Kvasir writes or opens.</summary>
    public const int MaxBytes = 512 * 1024;

    /// <summary>The largest block of data Kvasir writes or reads on its own, in characters. A whole file never holds more.</summary>
    public const int MaxBlockChars = MaxBytes;

    public const string BeginMark = "KVASIR-BRIEF-BEGIN";

    public const string EndMark = "KVASIR-BRIEF-END";

    public const string DataNote =
        "The block below is for Kvasir. It holds the same brief as the text above. Leave it as it is: Kvasir checks it when someone opens this file.";

    private const int ChecksumBytes = 32;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.KebabCaseLower, allowIntegerValues: false) },
    };

    public static string FileName(string slug) => $"{slug}-kvasir.md";

    /// <summary>
    /// The file as text. It fails, with the reason in plain words, for a brief this Kvasir would
    /// refuse to open again, so nobody is given a file that can't be used.
    /// </summary>
    public static bool TryWrite(SentBrief brief, out string text, out string? error)
    {
        ArgumentNullException.ThrowIfNull(brief);
        text = "";
        if (WriteProblem(brief) is { } problem)
        {
            error = problem;
            return false;
        }

        var sb = new StringBuilder(SentBriefDocument.Build(brief).ToMarkdown());
        sb.AppendLine().AppendLine("---").AppendLine().AppendLine(brief.Texts[DataNote]).AppendLine();
        sb.AppendLine("```text");
        sb.AppendLine(Block(brief).ReplaceLineEndings());
        sb.AppendLine("```");

        var written = sb.ToString();
        var bytes = Encoding.UTF8.GetByteCount(written);
        if (bytes > MaxBytes)
        {
            error = $"This brief is too large to send as one file ({bytes / 1024} KB; the limit is {MaxBytes / 1024} KB).";
            return false;
        }

        text = written;
        error = null;
        return true;
    }

    /// <summary>
    /// The block of data alone, without the readable text: the marks, and between them the checksum
    /// and the brief. It is what a place that shows the brief in its own way keeps beside it, so
    /// Kvasir can read the brief back. Its lines end with a line feed. The same limit and the same
    /// refusals as for a file.
    /// </summary>
    public static bool TryWriteBlock(SentBrief brief, out string block, out string? error)
    {
        ArgumentNullException.ThrowIfNull(brief);
        block = "";
        if (WriteProblem(brief) is { } problem)
        {
            error = problem;
            return false;
        }

        var written = Block(brief);
        if (written.Length > MaxBlockChars)
        {
            error = $"This brief is too large to keep as data ({written.Length / 1024} KB; the limit is {MaxBlockChars / 1024} KB).";
            return false;
        }

        block = written;
        error = null;
        return true;
    }

    /// <summary>
    /// Reads a block of data out of any text that holds one, such as the body of a page. The text
    /// around the block may be as long as it likes; the block itself has the limit. Nothing but
    /// the block is read.
    /// </summary>
    public static KvasirFileRead TryReadBlock(string? text) =>
        string.IsNullOrWhiteSpace(text)
            ? Fail("There is nothing to read.") with { NoBlock = true }
            : ReadBlock(text, "There is no data for Kvasir here.");

    /// <summary>
    /// Reads a file's text, also after it went through an email or a chat: the block is found by its
    /// marker words, and every character that is not part of the data (line breaks, quote marks, a
    /// code fence) is skipped. Nothing is read from the text above the block.
    /// </summary>
    public static KvasirFileRead TryRead(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return Fail("There is nothing to read.");
        }

        if (Encoding.UTF8.GetByteCount(text) > MaxBytes)
        {
            return Fail($"This is too large to be a Kvasir file (the limit is {MaxBytes / 1024} KB).");
        }

        return ReadBlock(text, "This is not a Kvasir file: it has no block of data for Kvasir. A Kvasir file is what the Export step gives under \"Send it to someone who uses Kvasir\".");
    }

    private static string? WriteProblem(SentBrief brief) =>
        brief.Problem() is null
            ? null
            : brief.Title.Length > SentBrief.MaxTitleChars
                ? $"The title is too long to send ({brief.Title.Length} characters; the limit is {SentBrief.MaxTitleChars})."
                : "This brief can't be sent as a file: something in it has no text.";

    /// <summary>The marks with the checksum and the brief between them, as Base64 in short lines.</summary>
    private static string Block(SentBrief brief)
    {
        var json = JsonSerializer.SerializeToUtf8Bytes(brief, Json);
        var payload = new byte[ChecksumBytes + json.Length];
        SHA256.HashData(json, payload);
        json.CopyTo(payload, ChecksumBytes);

        return new StringBuilder()
            .Append(BeginMark).Append(" v").Append(Format.ToString(CultureInfo.InvariantCulture)).Append('\n')
            .Append(Convert.ToBase64String(payload, Base64FormattingOptions.InsertLineBreaks).ReplaceLineEndings("\n")).Append('\n')
            .Append(EndMark)
            .ToString();
    }

    private static KvasirFileRead ReadBlock(string text, string noBlock)
    {
        const string Damaged = "The data in this file was changed or damaged after it was made. Ask the sender to send it again.";
        var begin = text.LastIndexOf(BeginMark, StringComparison.Ordinal);
        if (begin < 0)
        {
            return Fail(noBlock) with { NoBlock = true };
        }

        var rest = text[(begin + BeginMark.Length)..];
        var version = Version().Match(rest);
        if (!version.Success)
        {
            return Fail(Damaged);
        }

        if (!int.TryParse(version.Groups[1].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out var made))
        {
            return Fail(Damaged);
        }

        if (made > Format)
        {
            return Fail("This file was made by a newer Kvasir. Update Kvasir to open it.");
        }

        var end = rest.IndexOf(EndMark, StringComparison.Ordinal);
        if (end < 0)
        {
            return Fail("The file is cut off: its end is missing. Ask the sender to send it again.");
        }

        if (end - version.Length > MaxBlockChars)
        {
            return Fail($"The data is too large for Kvasir to read (the limit is {MaxBlockChars / 1024} KB).");
        }

        var data = new StringBuilder(end);
        foreach (var c in rest.AsSpan(version.Length, end - version.Length))
        {
            if (char.IsAsciiLetterOrDigit(c) || c is '+' or '/' or '=')
            {
                data.Append(c);
            }
        }

        var payload = new byte[data.Length];
        if (!Convert.TryFromBase64String(data.ToString(), payload, out var length) || length <= ChecksumBytes)
        {
            return Fail(Damaged);
        }

        var json = payload.AsSpan(ChecksumBytes, length - ChecksumBytes);
        Span<byte> hash = stackalloc byte[ChecksumBytes];
        SHA256.HashData(json, hash);
        if (!CryptographicOperations.FixedTimeEquals(hash, payload.AsSpan(0, ChecksumBytes)))
        {
            return Fail(Damaged);
        }

        SentBrief? brief;
        try
        {
            brief = JsonSerializer.Deserialize<SentBrief>(json, Json);
        }
        catch (JsonException)
        {
            // The checksum fits, so the file is as it was made: it was made with something this
            // version has no place for. Nothing of it is used.
            return Fail("This file holds something this Kvasir can't read. If a newer Kvasir made it, update Kvasir to open it.");
        }

        if (brief is null)
        {
            return Fail(Damaged);
        }

        if (brief.Format != made)
        {
            // The mark over the block and the data under it must say the same version.
            return Fail(Damaged);
        }

        return brief.Problem() is { } problem
            ? Fail(problem)
            : new KvasirFileRead(brief, Convert.ToHexStringLower(hash), null);
    }

    private static KvasirFileRead Fail(string error) => new(null, null, error);

    [GeneratedRegex(@"^[\s>]*v([0-9]{1,4})(?![0-9])")]
    private static partial Regex Version();
}
