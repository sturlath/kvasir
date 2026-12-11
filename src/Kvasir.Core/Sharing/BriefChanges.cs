using System.Globalization;
using System.Text.Json;
using Kvasir.Core.Model;

namespace Kvasir.Core.Sharing;

public enum BriefChangeKind
{
    Added,
    Changed,
    Removed,
}

/// <summary>
/// One difference between two versions of a brief, as a person reads it.
/// </summary>
/// <param name="Kind">What happened.</param>
/// <param name="Part">Where: the key of a section or of a detail, or one of the parts <see cref="BriefChanges"/> names.</param>
/// <param name="Text">The line as it is now, or as it was when it is gone.</param>
/// <param name="Before">The earlier wording, when the wording changed. Null when only a remark on the line or an answer changed.</param>
public sealed record BriefChange(BriefChangeKind Kind, string Part, string Text, string? Before = null);

/// <summary>
/// Compares two versions of a brief as it travels. Two jobs that are kept apart: whether a reader
/// would see any difference at all, and the list of differences a person reads. It names no tool,
/// and it never guesses: a line is the same line when it has the same key, or the very same text.
/// </summary>
public static class BriefChanges
{
    public const string TitlePart = "title";

    public const string ReadinessPart = "readiness";

    public const string ChallengeLogPart = "challenge-log";

    public const string DrawingsPart = "drawings";

    public static readonly string TechnicalNotesPart = Sections.Key(BriefSection.TechnicalNotes);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>What says who sent a version and when, not what the brief holds.</summary>
    private static readonly string[] NotContent = ["format", "sender", "sentAt", "featureId", "revision", "updates", "pageVersion"];

    /// <summary>How many of the newest updates keep their changes in full.</summary>
    public const int FullUpdates = 10;

    /// <summary>
    /// The history to write with the next version of a page: this update first, then the earlier
    /// ones as the page had them. <paramref name="before"/> is the data on the page now, or null
    /// when the page is new. <paramref name="replaced"/> marks an update that was written over a
    /// page that had changed. When the writer's brief did not grow from the one on the page, its
    /// lines may carry the same keys for other lines: with <paramref name="byKey"/> off they are
    /// matched by their text alone.
    /// </summary>
    public static List<SentUpdate> History(SentBrief? before, SentBrief after, DateTimeOffset at, string by, bool replaced = false, bool byKey = true)
    {
        ArgumentNullException.ThrowIfNull(after);
        ArgumentException.ThrowIfNullOrWhiteSpace(by);
        var changes = before is null ? [] : Between(before, after, byKey);
        var all = new List<SentUpdate>
        {
            new()
            {
                At = at,
                By = by,
                DorLevel = after.DorLevel,
                First = before is null,
                Replaced = replaced,
                Added = changes.Count(c => c.Kind == BriefChangeKind.Added),
                Changed = changes.Count(c => c.Kind == BriefChangeKind.Changed),
                Removed = changes.Count(c => c.Kind == BriefChangeKind.Removed),
                Changes = changes.Count == 0 ? null : [.. changes.Select(c => new SentChange { Kind = c.Kind, Part = c.Part, Text = c.Text, Before = c.Before })],
            },
        };
        all.AddRange(before?.Updates ?? []);
        return
        [
            .. all.Take(SentBrief.MaxUpdates).Select((u, i) => i < FullUpdates || u.Changes is null
                ? u
                : new SentUpdate { At = u.At, By = u.By, DorLevel = u.DorLevel, First = u.First, Replaced = u.Replaced, Added = u.Added, Changed = u.Changed, Removed = u.Removed }),
        ];
    }

    /// <summary>
    /// True when the two hold the same brief: every detail, every line in its order with its
    /// remarks, the answered questions, the technical notes, the developer's part and the
    /// readiness. Who sent it and when is not compared, nor the lines' keys. Everything else is,
    /// also what is added to a brief after this was written.
    /// </summary>
    public static bool Same(SentBrief before, SentBrief after)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        return string.Equals(Content(before), Content(after), StringComparison.Ordinal);
    }

    /// <summary>What changed from one version to the next, in the order the brief is read.</summary>
    public static IReadOnlyList<BriefChange> Between(SentBrief before, SentBrief after) => Between(before, after, byKey: true);

    /// <summary>
    /// What changed from one version to the next. With <paramref name="byKey"/> off, a line is the
    /// same line only when its text is the same: for two versions that did not grow from one another.
    /// </summary>
    public static IReadOnlyList<BriefChange> Between(SentBrief before, SentBrief after, bool byKey)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);

        var changes = new List<BriefChange>();
        if (!string.Equals(before.Title, after.Title, StringComparison.Ordinal))
        {
            changes.Add(new(BriefChangeKind.Changed, TitlePart, after.Title, before.Title));
        }

        if (before.DorLevel != after.DorLevel)
        {
            changes.Add(new(BriefChangeKind.Changed, ReadinessPart, Dor(after.DorLevel), Dor(before.DorLevel)));
        }

        foreach (var field in Enum.GetValues<HeaderField>())
        {
            var key = Sections.Key(field);
            var was = before.Details.Find(d => string.Equals(d.Field, key, StringComparison.Ordinal))?.Value;
            var now = after.Details.Find(d => string.Equals(d.Field, key, StringComparison.Ordinal))?.Value;
            if (string.Equals(was, now, StringComparison.Ordinal))
            {
                continue;
            }

            changes.Add(was is null ? new(BriefChangeKind.Added, key, now!)
                : now is null ? new(BriefChangeKind.Removed, key, was)
                : new(BriefChangeKind.Changed, key, now, was));
        }

        foreach (var section in Sections.BodySections)
        {
            Lines(changes, Sections.Key(section), before.Lines(section), after.Lines(section), byKey);
        }

        Rows(
            changes,
            ChallengeLogPart,
            [.. before.ChallengeLog.Select(a => (Row(a), $"{a.Answer}\n{a.Outcome}"))],
            [.. after.ChallengeLog.Select(a => (Row(a), $"{a.Answer}\n{a.Outcome}"))]);
        Rows(
            changes,
            TechnicalNotesPart,
            [.. before.TechnicalNotes.Select(n => (n.Text, string.Join("\n", n.NoteIds)))],
            [.. after.TechnicalNotes.Select(n => (n.Text, string.Join("\n", n.NoteIds)))]);

        foreach (var section in Sections.PlanSections)
        {
            Lines(changes, Sections.Key(section), before.Lines(section), after.Lines(section), byKey);
        }

        Rows(
            changes,
            DrawingsPart,
            [.. (before.Drawings ?? []).Select(d => (d.Title, JsonSerializer.Serialize(d, Json)))],
            [.. (after.Drawings ?? []).Select(d => (d.Title, JsonSerializer.Serialize(d, Json)))]);

        return changes;

        static string Dor(int level) => string.Create(CultureInfo.InvariantCulture, $"DOR {level}");
        static string Row(SentAnswer answer) => $"{answer.Critic}: {answer.Question}";
    }

    /// <summary>The heading a person reads for a part: a section's or a detail's title, or the part's own.</summary>
    public static string PartTitle(string part, Text.Texts? texts = null)
    {
        ArgumentNullException.ThrowIfNull(part);
        var t = texts ?? Text.Texts.For(Text.Language.English);
        return part switch
        {
            TitlePart => t["Title"],
            ReadinessPart => t["Readiness"],
            ChallengeLogPart => t["Challenge Log"],
            DrawingsPart => t["Drawings"],
            _ when Sections.TryParseSection(part, out var section) && string.Equals(part, Sections.Key(section), StringComparison.Ordinal) => Sections.Title(section, t),
            _ when Sections.TryParseField(part, out var field) && string.Equals(part, Sections.Key(field), StringComparison.Ordinal) => Sections.Title(field, t),
            _ => part,
        };
    }

    private static void Lines(List<BriefChange> changes, string part, IReadOnlyList<SentLine> before, IReadOnlyList<SentLine> after, bool byKey)
    {
        var earlier = before.ToList();
        var pairs = new (SentLine Now, SentLine? Was)[after.Count];

        // The same key is the same line, whatever it says now.
        for (var i = 0; i < after.Count; i++)
        {
            var was = byKey && after[i].Key is { } key ? earlier.Find(l => string.Equals(l.Key, key, StringComparison.Ordinal)) : null;
            pairs[i] = (after[i], was);
            if (was is not null)
            {
                earlier.Remove(was);
            }
        }

        // Then the very same text: a line from a file without keys, or one written again as it was.
        for (var i = 0; i < pairs.Length; i++)
        {
            if (pairs[i].Was is null && earlier.Find(l => string.Equals(l.Text, pairs[i].Now.Text, StringComparison.Ordinal)) is { } was)
            {
                pairs[i].Was = was;
                earlier.Remove(was);
            }
        }

        foreach (var (now, was) in pairs)
        {
            if (was is null)
            {
                changes.Add(new(BriefChangeKind.Added, part, now.Text));
            }
            else if (!string.Equals(was.Text, now.Text, StringComparison.Ordinal))
            {
                changes.Add(new(BriefChangeKind.Changed, part, now.Text, was.Text));
            }
            else if (!string.Equals(was.WhoMightKnow, now.WhoMightKnow, StringComparison.Ordinal)
                || !string.Equals(was.TesterNote, now.TesterNote, StringComparison.Ordinal)
                || was.TesterPassed != now.TesterPassed)
            {
                changes.Add(new(BriefChangeKind.Changed, part, now.Text));
            }
        }

        changes.AddRange(earlier.Select(l => new BriefChange(BriefChangeKind.Removed, part, l.Text)));
    }

    /// <summary>Rows that have no key: a row is the same row when its text is the same, and changed when what goes with it is not.</summary>
    private static void Rows(List<BriefChange> changes, string part, List<(string Text, string With)> before, List<(string Text, string With)> after)
    {
        foreach (var (text, with) in after)
        {
            var at = before.FindIndex(r => string.Equals(r.Text, text, StringComparison.Ordinal) && string.Equals(r.With, with, StringComparison.Ordinal));
            if (at < 0)
            {
                at = before.FindIndex(r => string.Equals(r.Text, text, StringComparison.Ordinal));
                changes.Add(new(at < 0 ? BriefChangeKind.Added : BriefChangeKind.Changed, part, text));
            }

            if (at >= 0)
            {
                before.RemoveAt(at);
            }
        }

        changes.AddRange(before.Select(r => new BriefChange(BriefChangeKind.Removed, part, r.Text)));
    }

    private static string Content(SentBrief brief)
    {
        var node = JsonSerializer.SerializeToNode(brief, Json)!.AsObject();
        foreach (var name in NotContent)
        {
            node.Remove(name);
        }

        // A developer's part with no line in it shows nothing, the same as none.
        if (!brief.HasPlan)
        {
            node.Remove("plan");
        }

        foreach (var part in new[] { "sections", "plan" })
        {
            foreach (var section in node[part]?.AsArray() ?? [])
            {
                foreach (var line in section?["lines"]?.AsArray() ?? [])
                {
                    line?.AsObject().Remove("key");
                }
            }
        }

        return node.ToJsonString();
    }
}
