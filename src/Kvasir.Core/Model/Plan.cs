namespace Kvasir.Core.Model;

/// <summary>
/// The developer's part of a feature that was received. It keeps its own conversation, so what
/// the developer and Kvasir said about the plan never mixes with what was said about the brief.
/// The plan's lines are items in <see cref="Sections.PlanSections"/>: suggested by Kvasir or
/// written by the developer, and counted only once the developer accepted them.
/// </summary>
public sealed class PlanState
{
    public List<ConversationTurn> Conversation { get; set; } = [];
}
