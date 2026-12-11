using System.Text.Json.Serialization;
using Kvasir.Core.Storage;

namespace Kvasir.Core.Model;

/// <summary>Where a piece of imported text came from. A kind is a name; other names than these are imports.</summary>
public static class MaterialKinds
{
    /// <summary>Text that came in when the feature was started from something that already existed.</summary>
    public const string Imported = "imported";

    /// <summary>A document from one of the requester's context sources, read during the interview.</summary>
    public const string SourceDocument = "source-document";

    /// <summary>A brief that came in a Kvasir file someone sent. The received lines cite it.</summary>
    public const string Received = "received";

    /// <summary>
    /// A developer's part that came with a received brief. The received plan lines cite it. It is
    /// shown to the Plan step only, and no line of the brief may cite it.
    /// </summary>
    public const string ReceivedPlan = "received-plan";
}

/// <summary>
/// Imported text a brief line may cite (id <c>M1</c>, <c>M2</c>…). It is unreviewed and untrusted:
/// a line that cites it is still only a suggestion until the requester accepts it. The text is kept
/// in the session, so a citation survives a later change to the source it came from.
/// </summary>
public sealed class Material
{
    public required string Id { get; init; }

    /// <summary>One of <see cref="MaterialKinds"/>, or a name an earlier version wrote for an import.</summary>
    [JsonConverter(typeof(MaterialKindConverter))]
    public required string Kind { get; init; }

    public required string Title { get; init; }

    /// <summary>Where it came from, for display: a key and a field, a link or a file name.</summary>
    public required string Origin { get; init; }

    public required string Text { get; init; }

    /// <summary>For source documents: the context source and document it was read from.</summary>
    public string? SourceId { get; init; }

    public string? DocumentKey { get; init; }

    public DateTimeOffset AddedAt { get; init; }

    /// <summary>True for text that came in with an import, as opposed to a document read from a context source.</summary>
    [JsonIgnore]
    public bool IsImported => !string.Equals(Kind, MaterialKinds.SourceDocument, StringComparison.Ordinal);

    /// <summary>True for a developer's part that came with a received brief: material for the Plan step only.</summary>
    [JsonIgnore]
    public bool IsPlan => string.Equals(Kind, MaterialKinds.ReceivedPlan, StringComparison.Ordinal);
}

public enum FindingSeverity
{
    Blocker,
    Important,
    Minor,
}

public enum FindingStatus
{
    Open,

    /// <summary>The requester answered; the answer was folded into the brief as suggested lines.</summary>
    Answered,

    /// <summary>The requester keeps the brief as it is.</summary>
    Kept,

    /// <summary>The requester says it doesn't apply.</summary>
    Dismissed,
}

/// <summary>One thing a fresh reader (lens) found in the brief. AI text: shown on screen, never exported.</summary>
public sealed class GapFinding
{
    public required string Id { get; init; }

    /// <summary>Lens key, one of <see cref="Lenses"/>.</summary>
    [JsonConverter(typeof(LensKeyConverter))]
    public required string Lens { get; init; }

    public FindingSeverity Severity { get; init; }

    public string? Section { get; init; }

    public string? Quote { get; init; }

    public required string Problem { get; init; }

    public required string Question { get; init; }

    public List<string> Claims { get; init; } = [];

    public FindingStatus Status { get; set; } = FindingStatus.Open;

    public string? AnswerId { get; set; }

    /// <summary>What Kvasir said after folding the answer in.</summary>
    public string? Note { get; set; }

    /// <summary>Which run of the readers produced it.</summary>
    public int Run { get; init; }

    /// <summary>
    /// Other readers who asked the same thing, each in their own words. Their questions are not shown
    /// as findings of their own: this one stands for them. Null when nobody else asked.
    /// </summary>
    public List<AlsoAsked>? AlsoAskedBy { get; set; }
}

/// <summary>A reader whose question another finding stands for, and how that reader put it.</summary>
public sealed class AlsoAsked
{
    /// <summary>Lens key, one of <see cref="Lenses"/>.</summary>
    [JsonConverter(typeof(LensKeyConverter))]
    public required string Lens { get; init; }

    public required string Question { get; init; }
}

/// <summary>How one lens did in the latest run. A failed or missing run never counts as a pass.</summary>
public sealed class LensRun
{
    [JsonConverter(typeof(LensKeyConverter))]
    public required string Lens { get; init; }

    public LensState State { get; init; }

    public string? Error { get; init; }

    public DateTimeOffset At { get; init; }
}

public enum TeachBackVerdict
{
    Unanswered,
    Right,
    Wrong,
}

/// <summary>Everything the Gaps stage produced.</summary>
public sealed class GapsState
{
    /// <summary>How many times the readers ran.</summary>
    public int Runs { get; set; }

    /// <summary>The number of the last finding id handed out (G7 → 7). Ids are never reused.</summary>
    public int LastFindingNumber { get; set; }

    /// <summary>The session revision the latest run read.</summary>
    public long? ReadRevision { get; set; }

    public List<LensRun> Lenses { get; set; } = [];

    public List<GapFinding> Findings { get; set; } = [];

    /// <summary>The Newcomer's summary of what the brief says, in its own words.</summary>
    public string? TeachBack { get; set; }

    public TeachBackVerdict TeachBackVerdict { get; set; }
}

public enum Intensity
{
    Friendly,
    Tough,
    Rude,
}

public enum ChallengeStatus
{
    Open,
    Answered,

    /// <summary>The requester saw the question and did not answer it.</summary>
    Skipped,

    /// <summary>The round was stopped before the question came up: the requester never saw it.</summary>
    NotAsked,
}

/// <summary>What the requester decided an answered critic question means for the feature.</summary>
public enum ChallengeOutcome
{
    AcceptedConsequence,
    OpenQuestion,
    IdeaChanged,
}

/// <summary>One hard question from a critic. The question is AI text; the answer is the requester's.</summary>
public sealed class ChallengeQuestion
{
    public required string Id { get; init; }

    /// <summary>Critic key, one of <see cref="Critics"/>.</summary>
    public required string Critic { get; init; }

    public Intensity Intensity { get; init; }

    public required string Ask { get; init; }

    public string? WhyItMatters { get; init; }

    /// <summary>
    /// The question as the critic put it for the team, plain and without "you": what an "I don't
    /// know" suggests as an open question. Null when the critic gave none, or for a question asked
    /// before; then the question itself is suggested.
    /// </summary>
    public string? ForTeam { get; init; }

    public List<string> Claims { get; init; } = [];

    public ChallengeStatus Status { get; set; } = ChallengeStatus.Open;

    public string? AnswerId { get; set; }

    /// <summary>Kvasir's proposal; only the requester's choice in <see cref="Outcome"/> counts.</summary>
    public ChallengeOutcome? ProposedOutcome { get; set; }

    public ChallengeOutcome? Outcome { get; set; }

    public string? Note { get; set; }

    /// <summary>
    /// True for a question asked by a Kvasir whose Challenge Log prints only a topic the requester
    /// filed (<see cref="Topic"/>), never the critic's own wording. Null for a question asked before:
    /// its row keeps printing the question, as it always did.
    /// </summary>
    public bool? TopicNeeded { get; init; }

    /// <summary>Kvasir's one-line topic for the Challenge Log, from the brief and the answer only. A proposal; it counts only as <see cref="Topic"/>.</summary>
    public string? ProposedTopic { get; set; }

    /// <summary>What the requester filed as the Challenge Log topic, on their own press. Null until then, or when they left it empty.</summary>
    public string? Topic { get; set; }

    public int Round { get; init; }

    /// <summary>
    /// Other critics of the same round who asked the same thing, each in their own words. Their
    /// questions are not asked on their own: this one stands for them. Null when nobody else asked.
    /// It is shown beside the question and never exported.
    /// </summary>
    public List<CriticAlsoAsked>? AlsoAskedBy { get; set; }
}

/// <summary>A critic whose question another question stands for, and how that critic put it.</summary>
public sealed class CriticAlsoAsked
{
    /// <summary>Critic key, one of <see cref="Critics"/>.</summary>
    public required string Critic { get; init; }

    public required string Question { get; init; }
}

/// <summary>Everything the Challenge stage produced.</summary>
public sealed class ChallengeState
{
    public int Rounds { get; set; }

    public List<ChallengeQuestion> Questions { get; set; } = [];

    /// <summary>Critics whose call failed in the latest round.</summary>
    public List<string> FailedCritics { get; set; } = [];

    public string NextQuestionId() => $"CH{Questions.Count + 1}";
}

public enum PublishState
{
    /// <summary>Recorded before the create call. Until it is resolved, no second page is created.</summary>
    Started,
    Succeeded,
    Failed,
}

/// <summary>What an attempt set out to do.</summary>
public enum PublishKind
{
    Create,

    /// <summary>Write the brief again to a page Kvasir wrote before.</summary>
    Update,
}

/// <summary>One attempt to create a page from the brief in a place it was sent to, or to update such a page.</summary>
public sealed class PublishAttempt
{
    public required string Id { get; init; }

    /// <summary>What was attempted. An attempt stored without it created a page: that was all there was.</summary>
    public PublishKind? Kind { get; init; }

    /// <summary>True for an attempt to update a page that exists.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsUpdate => Kind == PublishKind.Update;

    /// <summary>The version of the page this attempt wrote, or set out to write, where pages have versions.</summary>
    public int? PageVersion { get; set; }

    /// <summary>
    /// The id of the destination the page was sent to. An attempt stored without one was made
    /// before there was more than one destination; <see cref="IsFor"/> knows which that was.
    /// </summary>
    public string? Destination { get; init; }

    /// <summary>The site of that destination the page was sent to, when the destination has sites.</summary>
    public string? Site { get; init; }

    /// <summary>True when this attempt was made for the given destination.</summary>
    public bool IsFor(string destination) =>
        string.Equals(Destination ?? LegacyNames.FirstDestination, destination, StringComparison.OrdinalIgnoreCase);

    /// <summary>The session revision the page text was rendered from.</summary>
    public long BriefRevision { get; init; }

    public required string Title { get; set; }

    public required string ParentId { get; init; }

    public required string SpaceId { get; init; }

    /// <summary>The exact body sent, so a retry or an adopted page can be compared with it.</summary>
    public required string Body { get; init; }

    public DateTimeOffset StartedAt { get; init; }

    public PublishState State { get; set; } = PublishState.Started;

    public string? PageId { get; set; }

    public string? PageUrl { get; set; }

    public string? Error { get; set; }
}
