using Bunit;
using Kvasir.Core.Model;
using Kvasir.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Shouldly;

namespace Kvasir.Web.Tests.Components;

public sealed class TesterChipTests : ComponentTestBase
{
    private const string Reason = "It doesn't say how fast.";

    private int _kept;

    private IRenderedComponent<TesterChip> Render(LensResult tester)
    {
        var item = new BriefItem
        {
            Id = "B1",
            Section = BriefSection.AcceptanceCriteria,
            Text = "It is done when the weight shows quickly.",
            Status = ItemStatus.Confirmed,
            Revision = 2,
            Tester = tester,
        };
        return Context.Render<TesterChip>(p => p
            .Add(x => x.Item, item)
            .Add(x => x.OnKeep, EventCallback.Factory.Create(this, () => { _kept++; })));
    }

    [Fact]
    public void A_criterion_the_Tester_has_not_read_shows_as_not_reviewed()
    {
        var cut = Render(LensResult.NotRun);

        cut.Find(".chip").TextContent.ShouldBe("Not reviewed");
        cut.FindAll("button").ShouldBeEmpty();
    }

    [Fact]
    public void A_pass_shows_as_passed()
    {
        var cut = Render(new LensResult(LensState.Passed, ForRevision: 2));

        cut.Find(".chip").TextContent.ShouldBe("Tester: passed");
        cut.FindAll("button").ShouldBeEmpty();
    }

    [Fact]
    public void A_pass_for_an_earlier_wording_never_shows_as_passed()
    {
        var cut = Render(new LensResult(LensState.Passed, ForRevision: 1));

        cut.Find(".chip").TextContent.ShouldBe("Not reviewed");
    }

    [Fact]
    public void A_review_that_could_not_run_says_so()
    {
        var cut = Render(new LensResult(LensState.Failed, ForRevision: 2, "The Tester gave no verdict for this line."));

        cut.Find(".chip").TextContent.ShouldBe("Review failed to run");
        cut.Markup.ShouldNotContain("passed");
    }

    [Fact]
    public void A_flag_shows_the_Testers_note_and_offers_to_keep_the_line_as_it_is()
    {
        var cut = Render(new LensResult(LensState.Flagged, ForRevision: 2, Reason));

        cut.Find(".chip").TextContent.ShouldBe($"Tester: {Reason}");
        var keep = cut.Find("button");
        keep.TextContent.ShouldBe("Keep as is and show this note");

        keep.Click();

        _kept.ShouldBe(1);
    }

    [Fact]
    public void A_kept_flag_shows_the_note_and_no_button()
    {
        var cut = Render(new LensResult(LensState.Flagged, ForRevision: 2, Reason, KeptDespiteFlag: true));

        cut.Find(".chip").TextContent.ShouldBe($"Kept, with the Tester's note: {Reason}");
        cut.FindAll("button").ShouldBeEmpty();
    }
}
