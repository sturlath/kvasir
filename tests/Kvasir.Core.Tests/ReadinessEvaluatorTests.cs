using Kvasir.Core.Brief;
using Kvasir.Core.Model;
using Shouldly;

namespace Kvasir.Core.Tests;

public sealed class ReadinessEvaluatorTests
{
    private readonly BriefEditor _editor = new(new ManualClock(TestData.Start));

    [Fact]
    public void A_new_feature_is_DOR_0_and_names_what_is_missing()
    {
        var readiness = ReadinessEvaluator.Evaluate(TestData.NewSession());

        readiness.DorLevel.ShouldBe(0);
        readiness.MissingForNextLevel.ShouldContain(m => m.Contains("hypothesis", StringComparison.Ordinal));
        readiness.KickoffCoverage.ShouldBe(0);
    }

    [Fact]
    public void Suggested_lines_never_count()
    {
        var session = TestData.NewSession();
        var a1 = session.AddAnswer("x");
        _editor.AddSuggestion(session, BriefSection.Hypothesis, null, "We believe…", [a1.Id]);
        _editor.AddSuggestion(session, BriefSection.ProblemAndContext, null, "Problem", [a1.Id]);
        _editor.AddSuggestion(session, BriefSection.Header, HeaderField.RequestedBy, "Requester", [a1.Id]);

        ReadinessEvaluator.Evaluate(session).DorLevel.ShouldBe(0);
    }

    [Fact]
    public void DOR_1_when_title_hypothesis_problem_and_owner_are_confirmed()
    {
        var session = Dor1Session();

        ReadinessEvaluator.Evaluate(session).DorLevel.ShouldBe(1);
    }

    [Fact]
    public void DOR_2_needs_every_criterion_passed_on_its_current_revision()
    {
        var session = Dor1Session();
        _editor.AddByRequester(session, BriefSection.SolutionDirection, null, "None given. The team proposes one at kickoff.");
        var criterion = _editor.AddByRequester(session, BriefSection.AcceptanceCriteria, null, "It is done when weights show per batch.");

        ReadinessEvaluator.Evaluate(session).DorLevel.ShouldBe(1);

        _editor.RecordTester(session, criterion.Id, criterion.Revision, LensState.Passed, null);
        ReadinessEvaluator.Evaluate(session).DorLevel.ShouldBe(2);

        _editor.Edit(session, criterion.Id, "It is done when weights show per batch, same day.");
        ReadinessEvaluator.Evaluate(session).DorLevel.ShouldBe(1);
    }

    [Fact]
    public void A_failed_review_does_not_count_as_passed()
    {
        var session = Dor1Session();
        _editor.AddByRequester(session, BriefSection.SolutionDirection, null, "None given.");
        var criterion = _editor.AddByRequester(session, BriefSection.AcceptanceCriteria, null, "It is done when X.");

        _editor.RecordTester(session, criterion.Id, criterion.Revision, LensState.Failed, "timeout");

        ReadinessEvaluator.Evaluate(session).DorLevel.ShouldBe(1);
    }

    [Fact]
    public void A_flagged_criterion_counts_once_the_requester_keeps_it()
    {
        var session = Dor1Session();
        _editor.AddByRequester(session, BriefSection.SolutionDirection, null, "None given.");
        var criterion = _editor.AddByRequester(session, BriefSection.AcceptanceCriteria, null, "It works well.");
        _editor.RecordTester(session, criterion.Id, criterion.Revision, LensState.Flagged, "Not observable.");

        ReadinessEvaluator.Evaluate(session).DorLevel.ShouldBe(1);

        _editor.KeepDespiteFlag(session, criterion.Id);
        ReadinessEvaluator.Evaluate(session).DorLevel.ShouldBe(2);
        BriefMarkdownRenderer.Render(session).ShouldContain("(Tester note: Not observable.)");
    }

    private FeatureSession Dor1Session()
    {
        var session = TestData.NewSession();
        _editor.AddByRequester(session, BriefSection.Hypothesis, null, "We believe X will Y. We will know when Z.");
        _editor.AddByRequester(session, BriefSection.ProblemAndContext, null, "Operators re-key weights.");
        _editor.AddByRequester(session, BriefSection.Header, HeaderField.RequestedBy, "Requester");
        return session;
    }
}
