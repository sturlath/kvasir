using Kvasir.Core.Model;
using Kvasir.Core.Text;

namespace Kvasir.Core.Brief;

/// <summary>Readiness of a brief on the team's DOR ladder, computed from confirmed content only.</summary>
public sealed record Readiness(int DorLevel, IReadOnlyList<string> MissingForNextLevel, int KickoffCoverage, IReadOnlyList<string> KickoffMissing)
{
    public const int KickoffTotal = 4;
}

/// <summary>
/// Deterministic DOR rules (see <c>templates/dor.md</c>). Never depends on the model's opinion:
/// a lens result counts only when it was made on the item's current revision.
/// </summary>
public static class ReadinessEvaluator
{
    public static Readiness Evaluate(FeatureSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        return Evaluate(session, Texts.For(session.Language));
    }

    /// <summary>
    /// The readiness with what is missing said in a given language: the brief's own for a file,
    /// the screen's for a screen.
    /// </summary>
    public static Readiness Evaluate(FeatureSession session, Texts t)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(t);

        var dor1Missing = new List<string>();
        if (string.IsNullOrWhiteSpace(session.Title))
        {
            dor1Missing.Add(t["a title"]);
        }

        if (!session.Confirmed(BriefSection.Hypothesis).Any())
        {
            dor1Missing.Add(t["a hypothesis (what we expect to happen and how we'd notice)"]);
        }

        if (!session.Confirmed(BriefSection.ProblemAndContext).Any())
        {
            dor1Missing.Add(t["the problem and its context"]);
        }

        if (session.Header(HeaderField.RequestedBy) is null && session.Header(HeaderField.ProductManager) is null)
        {
            dor1Missing.Add(t["who requested it, or the product manager"]);
        }

        var dor2Missing = new List<string>();
        var criteria = session.Confirmed(BriefSection.AcceptanceCriteria).ToList();
        if (criteria.Count == 0)
        {
            dor2Missing.Add(t["at least one acceptance criterion"]);
        }
        else
        {
            var unreviewed = criteria.Count(c => !c.Tester.AppliesTo(c) || c.Tester.State is LensState.Failed or LensState.NotRun);
            var flagged = criteria.Count(c => c.Tester.AppliesTo(c) && c.Tester.State == LensState.Flagged && !c.Tester.KeptDespiteFlag);
            if (unreviewed > 0)
            {
                dor2Missing.Add(t.Count(unreviewed, "the Tester to read {0} acceptance criterion", "the Tester to read {0} acceptance criteria"));
            }

            if (flagged > 0)
            {
                dor2Missing.Add(t.Count(flagged, "your decision on {0} acceptance criterion the Tester questioned (change it or keep it)", "your decision on {0} acceptance criteria the Tester questioned (change or keep each)"));
            }
        }

        if (!session.Confirmed(BriefSection.SolutionDirection).Any())
        {
            dor2Missing.Add(t["the solution direction, or a confirmed \"none given\""]);
        }

        var level = dor1Missing.Count > 0 ? 0 : dor2Missing.Count > 0 ? 1 : 2;
        var missing = level switch
        {
            0 => dor1Missing,
            1 => dor2Missing,
            _ => [],
        };

        var kickoff = new (BriefSection Section, string Name)[]
        {
            (BriefSection.Goals, t["goals"]),
            (BriefSection.NonGoals, t["non-goals"]),
            (BriefSection.RisksAndUnknowns, t["risks and unknowns"]),
            (BriefSection.AcceptanceCriteria, t["deliverables"]),
        };
        var kickoffMissing = kickoff.Where(k => !session.Confirmed(k.Section).Any()).Select(k => k.Name).ToList();

        return new Readiness(level, missing, Readiness.KickoffTotal - kickoffMissing.Count, kickoffMissing);
    }
}
