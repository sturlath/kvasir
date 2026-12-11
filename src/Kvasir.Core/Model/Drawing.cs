using System.Globalization;

namespace Kvasir.Core.Model;

/// <summary>What a drawing shows: steps in order, or who tells whom what.</summary>
public enum DrawingKind
{
    /// <summary>Boxes joined by arrows, read from the top down.</summary>
    Flow,

    /// <summary>People and systems side by side, and the messages between them in order.</summary>
    Sequence,
}

/// <summary>The shape of a box in a flow.</summary>
public enum BoxShape
{
    Step,
    Decision,

    /// <summary>Where the flow starts or ends.</summary>
    End,
}

public sealed class DrawingBox
{
    public required string Id { get; init; }

    public required string Text { get; init; }

    public BoxShape Shape { get; init; }
}

public sealed class DrawingArrow
{
    public required string From { get; init; }

    public required string To { get; init; }

    public string? Label { get; init; }
}

public sealed class DrawingActor
{
    public required string Id { get; init; }

    public required string Name { get; init; }
}

public sealed class DrawingMessage
{
    public required string From { get; init; }

    public required string To { get; init; }

    public required string Text { get; init; }

    /// <summary>True for an answer to an earlier message. It is drawn with a dashed line.</summary>
    public bool Reply { get; init; }
}

/// <summary>What is in a drawing. A flow has boxes and arrows; a sequence has actors and messages.</summary>
public sealed class DrawingData
{
    public List<DrawingBox>? Boxes { get; init; }

    public List<DrawingArrow>? Arrows { get; init; }

    public List<DrawingActor>? Actors { get; init; }

    public List<DrawingMessage>? Messages { get; init; }
}

/// <summary>
/// A picture of lines the requester already confirmed. Kvasir suggests it and draws it; it counts
/// only once the requester accepts it. It cites the lines it shows, never an answer or a material,
/// and it holds no step those lines don't hold. A drawing of the developer's part cites plan
/// lines, and the two parts stay apart as their lines do.
/// </summary>
public sealed class Drawing
{
    public required string Id { get; init; }

    public DrawingKind Kind { get; init; }

    public required string Title { get; init; }

    /// <summary>The section the drawing is shown under.</summary>
    public BriefSection Section { get; init; }

    public required DrawingData Data { get; init; }

    /// <summary>The ids of the lines the drawing shows.</summary>
    public required List<string> SourceIds { get; init; }

    public ItemStatus Status { get; set; } = ItemStatus.Suggested;

    /// <summary>The revision each cited line had when the drawing was accepted or last kept. A line that changed since makes the drawing out of date.</summary>
    public Dictionary<string, int> SourceRevisions { get; set; } = [];

    /// <summary>True for a drawing that came with a brief someone sent.</summary>
    public bool Received { get; set; }

    public DateTimeOffset CreatedAt { get; init; }

    /// <summary>When it was last accepted, kept or put aside.</summary>
    public DateTimeOffset? UpdatedAt { get; set; }
}

/// <summary>What a drawing may hold. Checked wherever one comes in: a reply of the model, a file someone sent, a stored feature.</summary>
public static class DrawingRules
{
    public const int MaxBoxes = 24;
    public const int MaxArrows = 40;
    public const int MaxActors = 8;
    public const int MaxMessages = 30;
    public const int MaxLabelChars = 80;
    public const int MaxTitleChars = 120;

    /// <summary>The most drawings a feature keeps that are not rejected.</summary>
    public const int MaxDrawings = 20;

    /// <summary>True for a drawing's id as Kvasir writes one: <c>D</c> and a number without a leading zero, at most six digits.</summary>
    public static bool IsId(string? id) => TryNumber(id, out _);

    public static bool TryNumber(string? id, out int number)
    {
        number = 0;
        return id is { Length: >= 2 and <= 7 }
            && id[0] == 'D'
            && id[1] is >= '1' and <= '9'
            && id.AsSpan(1).IndexOfAnyExceptInRange('0', '9') < 0
            && int.TryParse(id.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out number);
    }

    /// <summary>True for the id of a box or an actor: a short word of letters, digits, hyphens and underscores.</summary>
    public static bool IsPartId(string? id) =>
        id is { Length: >= 1 and <= 20 } && id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

    /// <summary>What is wrong with a drawing, in words the model can act on, or null when it can be drawn.</summary>
    public static string? Problem(DrawingKind kind, string? title, DrawingData? data)
    {
        if (!Enum.IsDefined(kind))
        {
            return "a drawing is a flow or a sequence.";
        }

        if (!IsLabel(title, MaxTitleChars))
        {
            return $"a drawing needs a title of one line, at most {MaxTitleChars} characters.";
        }

        if (data is null)
        {
            return "the drawing holds nothing.";
        }

        return kind == DrawingKind.Flow ? FlowProblem(data) : SequenceProblem(data);
    }

    private static string? FlowProblem(DrawingData data)
    {
        if (data.Actors is { Count: > 0 } || data.Messages is { Count: > 0 })
        {
            return "a flow has boxes and arrows, not actors and messages.";
        }

        if (data.Boxes is not { Count: >= 2 and <= MaxBoxes } boxes || boxes.Exists(b => b is null))
        {
            return $"a flow needs 2 to {MaxBoxes} boxes.";
        }

        if (data.Arrows is not { Count: >= 1 and <= MaxArrows } arrows || arrows.Exists(a => a is null))
        {
            return $"a flow needs 1 to {MaxArrows} arrows.";
        }

        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var box in boxes)
        {
            if (!IsPartId(box.Id) || !ids.Add(box.Id))
            {
                return "every box needs a short id of its own (letters and digits).";
            }

            if (!IsLabel(box.Text, MaxLabelChars) || !Enum.IsDefined(box.Shape))
            {
                return $"every box needs a text of one line, at most {MaxLabelChars} characters, and a shape that is step, decision or end.";
            }
        }

        var seen = new HashSet<(string, string)>();
        foreach (var arrow in arrows)
        {
            if (arrow.From is null || arrow.To is null || !ids.Contains(arrow.From) || !ids.Contains(arrow.To))
            {
                return "every arrow joins two boxes that exist.";
            }

            if (string.Equals(arrow.From, arrow.To, StringComparison.Ordinal) || !seen.Add((arrow.From, arrow.To)))
            {
                return "an arrow joins two different boxes, and two boxes are joined once in each direction.";
            }

            if (arrow.Label is not null && !IsLabel(arrow.Label, MaxLabelChars))
            {
                return $"an arrow's label is one line, at most {MaxLabelChars} characters.";
            }
        }

        return null;
    }

    private static string? SequenceProblem(DrawingData data)
    {
        if (data.Boxes is { Count: > 0 } || data.Arrows is { Count: > 0 })
        {
            return "a sequence has actors and messages, not boxes and arrows.";
        }

        if (data.Actors is not { Count: >= 2 and <= MaxActors } actors || actors.Exists(a => a is null))
        {
            return $"a sequence needs 2 to {MaxActors} actors.";
        }

        if (data.Messages is not { Count: >= 1 and <= MaxMessages } messages || messages.Exists(m => m is null))
        {
            return $"a sequence needs 1 to {MaxMessages} messages.";
        }

        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var actor in actors)
        {
            if (!IsPartId(actor.Id) || !ids.Add(actor.Id))
            {
                return "every actor needs a short id of its own (letters and digits).";
            }

            if (!IsLabel(actor.Name, MaxLabelChars))
            {
                return $"every actor needs a name of one line, at most {MaxLabelChars} characters.";
            }
        }

        foreach (var message in messages)
        {
            if (message.From is null || message.To is null || !ids.Contains(message.From) || !ids.Contains(message.To))
            {
                return "every message goes from one actor that exists to another.";
            }

            if (!IsLabel(message.Text, MaxLabelChars))
            {
                return $"every message needs a text of one line, at most {MaxLabelChars} characters.";
            }
        }

        return null;
    }

    private static bool IsLabel(string? text, int max) =>
        !string.IsNullOrWhiteSpace(text) && text.Length <= max && !text.Any(char.IsControl) && IsXmlText(text);

    /// <summary>
    /// True when every character can be written into a picture: the picture is XML, which has no
    /// place for a few code points and for half of a pair. Such a text is refused here, where a
    /// drawing comes in, so that drawing it later can't fail.
    /// </summary>
    private static bool IsXmlText(string text)
    {
        for (var i = 0; i < text.Length; i++)
        {
            if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                i++;
            }
            else if (char.IsSurrogate(text[i]) || !System.Xml.XmlConvert.IsXmlChar(text[i]))
            {
                return false;
            }
        }

        return true;
    }
}
