using Kvasir.AI.Interview;
using Kvasir.Core.Model;
using static Kvasir.Web.Text.Ui;

namespace Kvasir.Web.Services;

/// <summary>The Plan step of the open feature: the developer's part of a brief that was received.</summary>
public sealed partial class FeatureWorkspace
{
    /// <summary>
    /// The part of the plan Kvasir was last asked about from the Export step. Kept in this tab only,
    /// until the developer's next answer in the Plan step.
    /// </summary>
    private BriefSection? _planFocus;

    /// <summary>The developer answers in the Plan step. Only lines of the developer's part can come of it.</summary>
    public Task PlanAnswerAsync(string text, AnswerKind kind) => RunAsync(T["thinking"], async (session, ct) =>
    {
        var focus = _planFocus is { } part ? new TurnFocus(part, Answered: true) : null;
        _planFocus = null;
        ApplyTurn(
            await engine.PlanAnswerAsync(session, text, kind, focus, ct).ConfigureAwait(false),
            (s, c) => engine.PlanNextTurnAsync(s, focus, c));
    });

    /// <summary>
    /// The developer asks, from the Export step, to be asked about a part of the plan that is still
    /// empty. Kvasir asks one question about it in the Plan step; nothing is recorded as an answer.
    /// </summary>
    public Task PlanAskAboutAsync(BriefSection section) =>
        RunAsync(T["thinking about what to ask"], (session, ct) => PlanAskAboutCoreAsync(session, section, ct));

    private async Task PlanAskAboutCoreAsync(FeatureSession session, BriefSection section, CancellationToken cancellationToken)
    {
        _planFocus = null;
        var outcome = await engine.PlanAskAboutAsync(session, section, cancellationToken).ConfigureAwait(false);
        if (outcome.Succeeded)
        {
            _planFocus = section;
        }
        else
        {
            Fail(outcome.Error ?? T["Kvasir couldn't ask about that."], (s, c) => PlanAskAboutCoreAsync(s, section, c));
        }
    }
}
