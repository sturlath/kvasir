using System.Text.Json;
using System.Text.Json.Serialization;
using Kvasir.Core.Context;
using Kvasir.Core.Model;

namespace Kvasir.AI.Protocol;

/// <summary>One reply in the app turn protocol (<c>prompts/app/turn-protocol.md</c>).</summary>
public sealed class KvasirReply
{
    public string? Say { get; set; }

    public string? Question { get; set; }

    public string? Topic { get; set; }

    public List<SuggestionDto> Suggestions { get; set; } = [];

    public List<LookupDto> Lookups { get; set; } = [];

    /// <summary>At most one drawing of lines the requester already accepted. Most replies hold none.</summary>
    public List<DrawingDto?>? Drawings { get; set; }

    public bool ReadyForGaps { get; set; }

    /// <summary>Challenge answers only: the outcome Kvasir proposes. The requester decides.</summary>
    public string? Outcome { get; set; }

    /// <summary>Challenge answers only: a one-line topic for the Challenge Log. The requester decides.</summary>
    public string? LogTopic { get; set; }

    /// <summary>Gap answers only: ids of other open findings the answer also answers.</summary>
    public List<string?>? Settles { get; set; }

    /// <summary>Gap answers only: false when the answer does not answer the finding's question.</summary>
    public bool? Answered { get; set; }

    public bool IsLookupRound => Lookups.Count > 0;
}

public sealed class SuggestionDto
{
    public string? Section { get; set; }

    public string? Text { get; set; }

    public List<string?> Sources { get; set; } = [];

    public string? Field { get; set; }

    public string? Replaces { get; set; }

    public string? WhoMightKnow { get; set; }
}

/// <summary>A drawing as the model writes it. Nothing in it is trusted until <see cref="ReplyParser"/> has checked it.</summary>
public sealed class DrawingDto
{
    public string? Kind { get; set; }

    public string? Title { get; set; }

    public string? Section { get; set; }

    public List<string?>? Sources { get; set; }

    public List<DrawingPartDto?>? Boxes { get; set; }

    public List<DrawingPartDto?>? Arrows { get; set; }

    public List<DrawingPartDto?>? Actors { get; set; }

    public List<DrawingPartDto?>? Messages { get; set; }
}

/// <summary>A box, an arrow, an actor or a message of a drawing, as the model writes it.</summary>
public sealed class DrawingPartDto
{
    public string? Id { get; set; }

    public string? Text { get; set; }

    public string? Name { get; set; }

    public string? Shape { get; set; }

    public string? From { get; set; }

    public string? To { get; set; }

    public string? Label { get; set; }

    public bool Reply { get; set; }
}

/// <summary>A drawing that passed every check and may be added as a suggestion.</summary>
public sealed record ValidDrawing(DrawingKind Kind, string Title, BriefSection Section, DrawingData Data, IReadOnlyList<string> Sources);

public sealed class LookupDto
{
    public string? Id { get; set; }

    public string? Kind { get; set; }

    public string? Query { get; set; }
}

/// <summary>A suggestion that passed validation, ready for <see cref="Kvasir.Core.Brief.BriefEditor"/>.</summary>
public sealed record ValidSuggestion(BriefSection Section, HeaderField? Field, string Text, IReadOnlyList<string> Sources, string? Replaces, string? WhoMightKnow);

public sealed record ParseResult(
    KvasirReply? Reply, IReadOnlyList<ValidSuggestion> Suggestions, IReadOnlyList<string> Errors, ChallengeOutcome? Outcome = null, ValidDrawing? Drawing = null)
{
    public bool IsValid => Reply is not null && Errors.Count == 0;

    /// <summary>Gap answers: the other open findings the answer settles, each one allowed by <see cref="ReplyRules.Settleable"/>.</summary>
    public IReadOnlyList<string> Settles { get; init; } = [];

    /// <summary>Gap answers: false when the reply says the answer does not answer the finding's question.</summary>
    public bool AnswersQuestion { get; init; } = true;

    /// <summary>Challenge answers: Kvasir's topic for the Challenge Log, on one line, or null.</summary>
    public string? LogTopic { get; init; }
}

/// <summary>What a reply must contain for the task at hand.</summary>
/// <param name="Plan">
/// The reply is for the Plan step. It may only suggest lines of the developer's part, and each
/// must cite an answer. Every other reply may not suggest a line of that part at all.
/// </param>
public sealed record ReplyRules(bool RequireQuestion = true, bool RequireOutcome = false, bool Plan = false)
{
    /// <summary>
    /// Folding a gap answer: the ids of the open findings the answer may also settle. Null for every
    /// other task, which may not use <c>settles</c> or <c>answered</c>.
    /// </summary>
    public IReadOnlyList<string>? Settleable { get; init; }

    /// <summary>The longest Challenge Log topic, in characters. A longer one is cut at a word.</summary>
    public const int MaxLogTopic = 120;

    /// <summary>The Plan step: a question, and lines of the developer's part only.</summary>
    public static ReplyRules PlanTurn { get; } = new(Plan: true);

    public static ReplyRules Interview { get; } = new();

    /// <summary>Folding a gap answer into the brief: suggestions only, no new question needed.</summary>
    public static ReplyRules FoldGap { get; } = new(RequireQuestion: false) { Settleable = [] };

    /// <summary>Folding a challenge answer: also proposes an outcome.</summary>
    public static ReplyRules FoldChallenge { get; } = new(RequireQuestion: false, RequireOutcome: true);
}

/// <summary>
/// Parses and validates a model reply. A reply is applied only when it is complete and every
/// part of it is valid: unknown sections, fields or source ids fail the whole reply.
/// Fields the protocol doesn't define (for example a "confirmed" flag) are ignored, so a model
/// can never confirm a line.
/// </summary>
public static class ReplyParser
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        NumberHandling = JsonNumberHandling.AllowReadingFromString,
    };

    public static ParseResult Parse(string raw, FeatureSession session, FeatureContext context, ReplyRules? rules = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(context);
        rules ??= ReplyRules.Interview;

        var json = ExtractJsonObject(raw);
        if (json is null)
        {
            return new ParseResult(null, [], ["The reply was not a JSON object."]);
        }

        KvasirReply? reply;
        try
        {
            reply = JsonSerializer.Deserialize<KvasirReply>(json, Options);
        }
        catch (JsonException ex)
        {
            return new ParseResult(null, [], [$"The reply was not valid JSON: {ex.Message}"]);
        }

        if (reply is null)
        {
            return new ParseResult(null, [], ["The reply was empty."]);
        }

        var errors = new List<string>();

        // JSON can carry explicit nulls where the protocol has lists; treat them as malformed, not as a crash.
        if (reply.Suggestions is null || reply.Suggestions.Any(s => s is null))
        {
            errors.Add("'suggestions' must be a list of objects.");
        }

        if (reply.Lookups is null || reply.Lookups.Any(l => l is null))
        {
            errors.Add("'lookups' must be a list of objects.");
        }

        if (errors.Count > 0)
        {
            return new ParseResult(null, [], errors);
        }

        // Both lists were checked for null, and for null entries, above.
        List<SuggestionDto> suggestions = reply.Suggestions!;
        List<LookupDto> lookups = reply.Lookups!;
        foreach (var s in suggestions)
        {
            s.Sources ??= [];
        }

        var valid = new List<ValidSuggestion>();

        if (reply.IsLookupRound)
        {
            foreach (var lookup in lookups)
            {
                if (string.IsNullOrWhiteSpace(lookup.Id) || string.IsNullOrWhiteSpace(lookup.Kind) || string.IsNullOrWhiteSpace(lookup.Query))
                {
                    errors.Add("Every lookup needs an id, a kind and a query.");
                }
            }

            // A lookup round carries no suggestions or question; anything else in it is ignored.
            return new ParseResult(reply, [], errors);
        }

        if (rules.RequireQuestion && string.IsNullOrWhiteSpace(reply.Question))
        {
            errors.Add("The reply has no question.");
        }

        ChallengeOutcome? outcome = null;
        if (rules.RequireOutcome)
        {
            outcome = ParseOutcome(reply.Outcome);
            if (outcome is null)
            {
                errors.Add("'outcome' must be one of accepted-consequence, open-question, idea-changed.");
            }
        }

        var settles = new List<string>();
        if (rules.Settleable is null)
        {
            if (reply.Settles is { Count: > 0 } || reply.Answered is not null)
            {
                errors.Add("'settles' and 'answered' are only for the task fold-gap-answer.");
            }
        }
        else if (reply.Settles is { } named)
        {
            foreach (var id in named.Select(x => x?.Trim()).Distinct(StringComparer.Ordinal))
            {
                // Only an open finding listed in STATE: one that was kept, dismissed or answered stays as it is.
                if (id is null || !rules.Settleable.Contains(id, StringComparer.Ordinal))
                {
                    errors.Add($"'settles' names '{id}', which is not one of the other open findings in STATE.");
                }
                else
                {
                    settles.Add(id);
                }
            }
        }

        string? logTopic = null;
        if (!rules.RequireOutcome)
        {
            if (!string.IsNullOrWhiteSpace(reply.LogTopic))
            {
                errors.Add("'logTopic' is only for the task fold-challenge-answer.");
            }
        }
        else if (!string.IsNullOrWhiteSpace(reply.LogTopic))
        {
            logTopic = OneLine(reply.LogTopic, ReplyRules.MaxLogTopic);
        }

        foreach (var (s, index) in suggestions.Select((s, i) => (s, i + 1)))
        {
            var where = $"Suggestion {index}";
            if (!Sections.TryParseSection(s.Section, out var section))
            {
                errors.Add($"{where}: unknown section '{s.Section}'.");
                continue;
            }

            if (Sections.IsPlan(section) != rules.Plan)
            {
                // The brief and the developer's part are written in different steps, and neither step may write the other.
                errors.Add(rules.Plan
                    ? $"{where}: '{s.Section}' is a section of the brief, which is read-only in this step. Use a plan section."
                    : $"{where}: unknown section '{s.Section}'.");
                continue;
            }

            if (string.IsNullOrWhiteSpace(s.Text))
            {
                errors.Add($"{where}: no text.");
                continue;
            }

            HeaderField? field = null;
            if (section == BriefSection.Header)
            {
                // Only the details may be suggested. A link to another tool is the requester's to set.
                if (!Sections.TryParseField(s.Field, out var parsedField) || !Sections.DetailFields.Contains(parsedField))
                {
                    errors.Add($"{where}: unknown header field '{s.Field}'.");
                    continue;
                }

                field = parsedField;
            }

            var sources = s.Sources.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x!.Trim()).Distinct(StringComparer.Ordinal).ToList();
            if (sources.Count == 0)
            {
                errors.Add($"{where}: no sources.");
                continue;
            }

            var unknown = sources.Where(id => !IsKnownSource(id, session, context, rules.Plan)).ToList();
            if (unknown.Count > 0)
            {
                errors.Add($"{where}: unknown source ids {string.Join(", ", unknown)}.");
                continue;
            }

            if (section == BriefSection.TechnicalNotes && sources.Any(id => !context.CanCite(id)))
            {
                errors.Add($"{where}: technical notes may cite claims from the reference notes only.");
                continue;
            }

            if (rules.Plan && !sources.Exists(id => session.FindAnswer(id) is { InPlan: true }))
            {
                errors.Add($"{where}: a line of the plan must cite an answer of the developer.");
                continue;
            }

            if (s.Replaces is { } other && session.FindItem(other) is { } otherPart && Sections.IsPlan(otherPart.Section) != Sections.IsPlan(section))
            {
                errors.Add($"{where}: line '{other}' is not in this part and can't be replaced from here.");
                continue;
            }

            if (s.Replaces is { } locked && session.FindItem(locked) is { } target && session.IsLocked(target))
            {
                errors.Add($"{where}: line '{locked}' was accepted as received and can't be replaced.");
                continue;
            }

            if (s.Replaces is { } replaces && session.FindItem(replaces) is null)
            {
                errors.Add($"{where}: replaces unknown line '{replaces}'.");
                continue;
            }

            // Already in the brief: dropped silently. The same words that name who might know, where
            // the line doesn't yet, are a change to that line and come through.
            if (session.Items.Any(i => i.Section == section && i.Field == field && i.Status is ItemStatus.Confirmed or ItemStatus.Suggested
                                       && string.Equals(i.Text, s.Text.Trim(), StringComparison.OrdinalIgnoreCase)
                                       && (string.IsNullOrWhiteSpace(s.WhoMightKnow)
                                           || string.Equals(i.WhoMightKnow, s.WhoMightKnow.Trim(), StringComparison.OrdinalIgnoreCase))))
            {
                continue;
            }

            valid.Add(new ValidSuggestion(section, field, s.Text.Trim(), sources, s.Replaces, s.WhoMightKnow));
        }

        var drawing = ParseDrawing(reply.Drawings, session, rules, errors);
        var ok = errors.Count == 0;
        return new ParseResult(reply, ok ? valid : [], errors, outcome, ok ? drawing : null)
        {
            Settles = ok ? settles : [],
            AnswersQuestion = !ok || reply.Answered != false,
            LogTopic = ok ? logTopic : null,
        };
    }

    /// <summary>A text on one line, cut at a word when it is longer than <paramref name="max"/>.</summary>
    internal static string OneLine(string text, int max)
    {
        var line = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (line.Length <= max)
        {
            return line;
        }

        var cut = line.LastIndexOf(' ', max - 1);
        return (cut > max / 2 ? line[..cut] : line[..(max - 1)]).TrimEnd(',', ';', ':', '.', ' ') + "…";
    }

    /// <summary>
    /// Checks the drawing of a reply, if it has one. A drawing shows lines that are accepted, of
    /// the part this step writes, and holds only what <see cref="DrawingRules"/> allows. Anything
    /// else is an error the model is asked to repair; nothing of it is drawn.
    /// </summary>
    private static ValidDrawing? ParseDrawing(List<DrawingDto?>? drawings, FeatureSession session, ReplyRules rules, List<string> errors)
    {
        if (drawings is not { Count: > 0 })
        {
            return null;
        }

        if (drawings.Count > 1 || drawings[0] is not { } dto)
        {
            errors.Add("'drawings' holds at most one drawing.");
            return null;
        }

        if (!Sections.TryParseSection(dto.Section, out var section)
            || section is BriefSection.Header or BriefSection.TechnicalNotes
            || Sections.IsPlan(section) != rules.Plan)
        {
            errors.Add($"Drawing: '{dto.Section}' is not a section a drawing can be shown under in this step.");
            return null;
        }

        DrawingKind kind;
        switch (dto.Kind?.Trim().ToLowerInvariant())
        {
            case "flow":
                kind = DrawingKind.Flow;
                break;
            case "sequence":
                kind = DrawingKind.Sequence;
                break;
            default:
                errors.Add("Drawing: 'kind' must be flow or sequence.");
                return null;
        }

        var data = new DrawingData
        {
            Boxes = Parts(dto.Boxes)?.ConvertAll(b => new DrawingBox
            {
                Id = b.Id?.Trim() ?? "",
                Text = b.Text?.Trim() ?? "",
                Shape = b.Shape?.Trim().ToLowerInvariant() switch
                {
                    "decision" => BoxShape.Decision,
                    "end" or "start" => BoxShape.End,
                    null or "" or "step" => BoxShape.Step,
                    _ => (BoxShape)(-1),
                },
            }),
            Arrows = Parts(dto.Arrows)?.ConvertAll(a => new DrawingArrow { From = a.From?.Trim() ?? "", To = a.To?.Trim() ?? "", Label = string.IsNullOrWhiteSpace(a.Label) ? null : a.Label.Trim() }),
            Actors = Parts(dto.Actors)?.ConvertAll(a => new DrawingActor { Id = a.Id?.Trim() ?? "", Name = (a.Name ?? a.Text)?.Trim() ?? "" }),
            Messages = Parts(dto.Messages)?.ConvertAll(m => new DrawingMessage { From = m.From?.Trim() ?? "", To = m.To?.Trim() ?? "", Text = m.Text?.Trim() ?? "", Reply = m.Reply }),
        };
        if (DrawingRules.Problem(kind, dto.Title, data) is { } problem)
        {
            errors.Add("Drawing: " + problem);
            return null;
        }

        var sources = (dto.Sources ?? []).Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x!.Trim()).Distinct(StringComparer.Ordinal).ToList();
        var wrong = sources.Where(id => session.FindItem(id) is not { Status: ItemStatus.Confirmed } line
                                        || line.Section is BriefSection.Header or BriefSection.TechnicalNotes
                                        || Sections.IsPlan(line.Section) != rules.Plan).ToList();
        if (sources.Count == 0 || wrong.Count > 0)
        {
            errors.Add(sources.Count == 0
                ? "Drawing: 'sources' must name the accepted lines the drawing shows, by their line ids."
                : $"Drawing: a drawing cites accepted lines of this part by their line ids only; not {string.Join(", ", wrong)}.");
            return null;
        }

        return new ValidDrawing(kind, dto.Title!.Trim(), section, data, sources);

        // A list with an empty entry is malformed; it becomes a part that fails the rules, not a crash.
        static List<DrawingPartDto>? Parts(List<DrawingPartDto?>? parts) => parts?.ConvertAll(p => p ?? new DrawingPartDto());
    }

    /// <summary>
    /// An id a line may cite: an answer given in the part the reply is for, a piece of material, or
    /// a note that was in front of the model in this run. What the developer said in the Plan step
    /// is no source outside it, and what was said outside it is no source in it. A developer's part
    /// that came with a received brief is a source in the Plan step only.
    /// </summary>
    internal static bool IsKnownSource(string id, FeatureSession session, FeatureContext context, bool plan = false) =>
        session.FindAnswer(id) is { } answer ? answer.InPlan == plan
        : session.FindMaterial(id) is { } material ? plan || !material.IsPlan
        : context.CanCite(id);

    internal static ChallengeOutcome? ParseOutcome(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        "accepted-consequence" => ChallengeOutcome.AcceptedConsequence,
        "open-question" => ChallengeOutcome.OpenQuestion,
        "idea-changed" => ChallengeOutcome.IdeaChanged,
        _ => null,
    };

    /// <summary>Takes the outermost JSON object from a reply, tolerating a code fence or stray text.</summary>
    internal static string? ExtractJsonObject(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        var start = raw.IndexOf('{', StringComparison.Ordinal);
        if (start < 0)
        {
            return null;
        }

        var depth = 0;
        var inString = false;
        var escaped = false;
        for (var i = start; i < raw.Length; i++)
        {
            var c = raw[i];
            if (inString)
            {
                if (escaped)
                {
                    escaped = false;
                }
                else if (c == '\\')
                {
                    escaped = true;
                }
                else if (c == '"')
                {
                    inString = false;
                }

                continue;
            }

            switch (c)
            {
                case '"':
                    inString = true;
                    break;
                case '{':
                    depth++;
                    break;
                case '}':
                    depth--;
                    if (depth == 0)
                    {
                        return raw[start..(i + 1)];
                    }

                    break;
            }
        }

        return null;
    }
}
