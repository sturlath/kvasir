using System.Text.Json.Serialization;
using Kvasir.Core.Storage;

namespace Kvasir.Core.Model;

/// <summary>The five stages a feature walks through. The board shows one column per stage.</summary>
public enum Stage
{
    Idea,
    Interview,
    Gaps,
    Challenge,
    Ready,
}

/// <summary>Brief sections, in the order of <c>templates/brief.md</c>.</summary>
public enum BriefSection
{
    Header,
    Summary,
    Hypothesis,
    ProblemAndContext,
    Goals,
    NonGoals,
    AcceptanceCriteria,
    SolutionDirection,
    RisksAndUnknowns,
    OpenQuestions,
    TechnicalNotes,
    /// <summary>Other ways the requester or others weighed, each with why it was not chosen. Added after the others, so stored numbers keep their meaning.</summary>
    Alternatives,

    // The developer's part (Sections.PlanSections). It is written by a developer who received the
    // brief, is never part of the brief itself, and no reader, critic or readiness level looks at it.

    /// <summary>How the developer would build it, in a few lines.</summary>
    PlanApproach,

    /// <summary>The steps it could be delivered in, each one something that can be shown.</summary>
    PlanSlices,

    /// <summary>What could go wrong in the building, as the developer sees it.</summary>
    PlanRisks,

    /// <summary>The developer's rough estimate, with what it rests on.</summary>
    PlanEstimate,

    /// <summary>What the developer needs the requester, or the sender, to answer.</summary>
    PlanQuestions,

    /// <summary>
    /// The requester's figures, one per line ("In numbers"). Part of the brief, shown after Problem &amp; Context
    /// (<see cref="Sections.BodySections"/>); added last so stored numbers keep their meaning.
    /// </summary>
    Figures,
}

/// <summary>Who checks a feature that was picked up from something that already existed.</summary>
public enum PickedUpRole
{
    /// <summary>The person who asked for the feature.</summary>
    Author,

    /// <summary>Someone checking a feature another person asked for. What they confirm is theirs, not the requester's.</summary>
    Reviewer,
}

/// <summary>Header fields of the brief.</summary>
public enum HeaderField
{
    ProductManager,
    RequestedBy,
    Industry,
    Application,
    ExpectedDelivery,
    /// <summary>The release, sprint or planning period the feature is meant for. Stored under the name it had first.</summary>
    [JsonStringEnumMemberName(LegacyNames.TargetReleaseField)]
    TargetRelease,

    /// <summary>
    /// A link to this feature in another tool, where a copy of the brief lives. The requester sets it;
    /// it is never suggested. Stored under the name it had first.
    /// </summary>
    [JsonStringEnumMemberName(LegacyNames.FeatureLinkField)]
    FeatureLink,
}

/// <summary>Where a brief item is in its life. Only <see cref="Confirmed"/> items reach the outputs.</summary>
public enum ItemStatus
{
    /// <summary>Proposed by the AI, or changed since it was confirmed. Not exported.</summary>
    Suggested,

    /// <summary>The requester confirmed this exact revision.</summary>
    Confirmed,

    /// <summary>The requester rejected it. Kept for the log, never exported.</summary>
    Rejected,

    /// <summary>Replaced by a newer item the requester confirmed.</summary>
    Superseded,
}

/// <summary>Who produced the current text of an item.</summary>
public enum ItemOrigin
{
    AiSuggestion,
    RequesterEdit,
    Import,
}

/// <summary>What kind of input a requester answer is.</summary>
public enum AnswerKind
{
    Answer,
    DontKnow,
    Skip,
    BriefEdit,
}

public enum TurnRole
{
    Kvasir,
    Requester,
}

/// <summary>State of a fresh-eyes review for one revision of an item.</summary>
public enum LensState
{
    NotRun,
    Passed,
    Flagged,

    /// <summary>The review call itself failed. Never counts as passing.</summary>
    Failed,
}
