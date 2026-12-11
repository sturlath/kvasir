using AngleSharp.Dom;
using Bunit;
using FakeItEasy;
using Kvasir.AI.Interview;
using Kvasir.Core.Brief;
using Kvasir.Core.Model;
using Kvasir.Core.Sharing;
using Kvasir.Web.Components.Pages;
using Kvasir.Web.Components.Shared;
using Kvasir.Web.Hosting;
using Kvasir.Web.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Kvasir.Web.Tests.Components;

/// <summary>
/// Sending a brief to someone who uses Kvasir, and opening one that was sent: the card in the
/// Export step, the panel on the board, the notice on the feature, and the locked lines in the brief.
/// </summary>
public sealed class ReceivedBriefTests : ComponentTestBase
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(5);

    private const string Goal = "Depot staff see the parcels that will arrive late today.";
    private const string Summary = "Depots learn that a parcel is late only when the customer calls. We want them to see it first.";
    private const string Suggested = "A suggestion nobody accepted.";

    private bool _wired;

    private void Wire()
    {
        if (!_wired)
        {
            H.UseModules(Context.Services);
            Context.Services.AddSingleton(new KvasirRuntime(KvasirMode.Local));
            _wired = true;
        }
    }

    /// <summary>A sender's feature with a few confirmed lines, one suggestion and an answer.</summary>
    private Task<FeatureSession> SenderAsync(bool withSummary = true) => H.NewFeatureAsync("Late parcel alerts", session =>
    {
        if (withSummary)
        {
            H.Confirm(session, BriefSection.Summary, Summary);
        }

        H.Confirm(session, BriefSection.Goals, Goal);
        H.Confirm(session, BriefSection.OpenQuestions, "Who counts the calls today?");
        H.Editor.AddByRequester(session, BriefSection.Header, HeaderField.RequestedBy, "Depot operations manager");
        H.Suggest(session, BriefSection.Goals, Suggested);
    });

    private async Task<string> FileAsync()
    {
        var sender = await SenderAsync();
        var sent = SentBrief.From(ConfirmedBrief.From(sender), new SendStamp("Dana Sender", H.Clock.GetUtcNow(), sender.Id, sender.Revision));
        KvasirFile.TryWrite(sent, out var text, out var error).ShouldBeTrue(error);
        return text;
    }

    private async Task<FeatureSession> ReceivedAsync(ReceivedMode mode, PickedUpRole? role = null)
    {
        var read = KvasirFile.TryRead(await FileAsync());
        var importer = new ReceivedImporter(H.Store, H.Starter, H.Editor, H.Clock);
        return await importer.OpenAsync(new ReceiveChoice(read.Brief!, read.Checksum!, mode, role, null), Ct);
    }

    private async Task<FeatureWorkspace> WorkspaceAsync(FeatureSession session)
    {
        var workspace = H.NewWorkspace();
        (await workspace.LoadAsync(session.Slug)).ShouldBeTrue(workspace.Error);
        return workspace;
    }

    // ---- Sending ----

    private IRenderedComponent<ExportView> Export(FeatureWorkspace workspace, List<BriefSection>? asked = null)
    {
        Wire();
        var cut = Context.Render<ExportView>(p => p
            .Add(x => x.Workspace, workspace)
            .Add(x => x.OnAskAbout, EventCallback.Factory.Create<BriefSection>(this, s => asked?.Add(s))));
        ShowFiles(cut);
        return cut;
    }

    private static IElement SendButton(IRenderedComponent<ExportView> cut, string text) =>
        cut.Find(".send-brief").QuerySelectorAll("button").Single(b => b.TextContent.Trim() == text);

    [Fact]
    public async Task The_send_card_shows_the_summary_and_the_facts_and_the_file_holds_accepted_lines_only()
    {
        H.Settings.Current.YourName = "Dana Sender";
        var workspace = await WorkspaceAsync(await SenderAsync());
        var cut = Export(workspace);

        var card = cut.Find(".send-brief");
        card.QuerySelector("h3")!.TextContent.ShouldBe("Send it to someone who uses Kvasir");
        card.QuerySelector(".send-summary")!.TextContent.ShouldBe(Summary);
        card.QuerySelector(".facts")!.TextContent.ShouldContain("Confirmed lines");
        card.QuerySelector("#your-name")!.GetAttribute("value").ShouldBe("Dana Sender");
        card.QuerySelector("code")!.TextContent.ShouldBe("late-parcel-alerts-kvasir.md");
        card.QuerySelectorAll("#ask-summary").ShouldBeEmpty();
        ShouldNameNoTool(card.TextContent, "the send card");

        await ClickAsync(SendButton(cut, "Download"));

        var download = Context.JSInterop.Invocations.Single(i => i.Identifier == "kvasir.download");
        download.Arguments[0].ShouldBe("late-parcel-alerts-kvasir.md");
        var file = download.Arguments[1].ShouldBeOfType<string>();
        file.ShouldContain(Goal);
        file.ShouldNotContain(Suggested);
        var read = KvasirFile.TryRead(file);
        read.Ok.ShouldBeTrue(read.Error);
        read.Brief!.Sender.ShouldBe("Dana Sender");
        read.Brief.Lines(BriefSection.Goals).ShouldHaveSingleItem().Text.ShouldBe(Goal);
        A.CallTo(H.Model).MustNotHaveHappened();
    }

    [Fact]
    public async Task The_send_card_asks_for_a_summary_when_there_is_none_and_still_lets_you_download()
    {
        H.Settings.Current.YourName = "Dana Sender";
        var asked = new List<BriefSection>();
        var cut = Export(await WorkspaceAsync(await SenderAsync(withSummary: false)), asked);

        var card = cut.Find(".send-brief");
        card.QuerySelector(".send-no-summary")!.TextContent.ShouldContain(BriefSummary.NoSummary);
        SendButton(cut, "Download").HasAttribute("disabled").ShouldBeFalse();

        await ClickFreshAsync(() => cut.Find(".send-brief #ask-summary"));
        asked.ShouldBe([BriefSection.Summary]);

        await ClickFreshAsync(() => SendButton(cut, "Download"));
        Context.JSInterop.Invocations.ShouldContain(i => i.Identifier == "kvasir.download");
    }

    [Fact]
    public async Task Without_a_name_nothing_is_sent_and_a_typed_name_is_remembered()
    {
        H.Settings.Current.YourName = null;
        var cut = Export(await WorkspaceAsync(await SenderAsync()));
        cut.Find("#your-name").Change("  ");

        cut.Find(".send-name-hint").TextContent.ShouldBe("Type your name, so the receiver knows who sent it.");
        SendButton(cut, "Download").HasAttribute("disabled").ShouldBeTrue();
        SendButton(cut, "Copy").HasAttribute("disabled").ShouldBeTrue();

        cut.Find("#your-name").Change("Dana Sender");

        SendButton(cut, "Download").HasAttribute("disabled").ShouldBeFalse();
        H.Settings.Current.YourName.ShouldBe("Dana Sender");
    }

    // ---- Opening ----

    private IRenderedComponent<Board> RenderBoard()
    {
        Wire();
        var cut = Context.Render<Board>();
        cut.WaitForAssertion(() => cut.Markup.ShouldNotContain("Loading…"), Patience);
        return cut;
    }

    private static IElement Choice(IRenderedComponent<Board> cut, string fieldset, string label) =>
        cut.FindAll($"{fieldset} label").Single(l => l.TextContent.Trim() == label).QuerySelector("input")!;

    [Fact]
    public async Task Reading_a_file_creates_nothing_until_a_choice_is_made_and_accepting_opens_it_at_Export_with_no_AI_call()
    {
        var file = await FileAsync();
        var before = (await H.Store.ListAsync(Ct)).Select(s => s.Slug).ToHashSet();
        var cut = RenderBoard();
        await OpenSharedFileAsync(cut);

        cut.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromText(file, "late-parcel-alerts-kvasir.md"));
        cut.WaitForAssertion(() => cut.FindAll(".receive-preview").ShouldHaveSingleItem(), Patience);

        (await H.Store.ListAsync(Ct)).Count.ShouldBe(before.Count, "reading creates nothing");
        var preview = cut.Find(".receive-preview");
        preview.QuerySelector("h3")!.TextContent.ShouldBe("Late parcel alerts");
        preview.QuerySelector(".receive-summary")!.TextContent.ShouldBe(Summary);
        preview.QuerySelector(".facts")!.TextContent.ShouldContain("Dana Sender");
        preview.TextContent.ShouldContain(Goal, Case.Sensitive, "the whole brief can be read before choosing");
        preview.TextContent.ShouldNotContain(Suggested);
        cut.FindAll("#accept-received").ShouldBeEmpty("how to take it is asked first");

        Choice(cut, ".receive-mode", "Accept it as it is").Change(true);
        await ClickAsync(cut.Find("#accept-received"));

        var summaries = await H.Store.ListAsync(Ct);
        var created = summaries.Single(s => !before.Contains(s.Slug));
        created.Stage.ShouldBe(Stage.Ready);
        Context.Services.GetRequiredService<NavigationManager>().Uri.ShouldEndWith($"features/{created.Slug}");
        var stored = await H.StoredAsync(created.Slug);
        stored.IsAcceptedAsReceived.ShouldBeTrue();
        stored.Received!.Sender.ShouldBe("Dana Sender");
        stored.Received.Checksum.ShouldBe(Kvasir.Core.Sharing.KvasirFile.TryRead(file).Checksum, "the feature keeps the checksum of the file it was opened from");
        stored.ImportedFrom.ShouldBe("a brief Dana Sender sent as a Kvasir file");
        stored.PickedUpBy.ShouldBeNull();
        stored.ContextSourceIds.ShouldBeEmpty();
        stored.Confirmed(BriefSection.Goals).ShouldHaveSingleItem().Text.ShouldBe(Goal);
        stored.Items.ShouldAllBe(i => i.Status == ItemStatus.Confirmed && stored.IsLocked(i));
        H.BriefOnDisk(created.Slug).ShouldContain(Goal);
        H.BriefOnDisk(created.Slug).ShouldContain("Received from Dana Sender as a Kvasir file exported");
        H.BriefOnDisk(created.Slug).ShouldContain("not checked again");
        InterviewEngine.NeedsFirstTurn(stored).ShouldBeFalse();
        A.CallTo(H.Model).MustNotHaveHappened();
    }

    [Fact]
    public async Task Pasted_and_gone_through_again_every_line_is_a_suggestion_and_none_is_in_the_brief()
    {
        var file = await FileAsync();
        var before = (await H.Store.ListAsync(Ct)).Select(s => s.Slug).ToHashSet();
        var cut = RenderBoard();
        await OpenSharedFileAsync(cut);

        cut.Find("#receive-input").Input(file);
        await cut.Find("form.receive-text").SubmitAsync();
        cut.WaitForAssertion(() => cut.FindAll(".receive-preview").ShouldHaveSingleItem(), Patience);

        Choice(cut, ".receive-mode", "Go through it again").Change(true);
        cut.FindAll(".new-context").ShouldBeEmpty("who checks it is asked first");
        Choice(cut, ".pick-up-role:not(.receive-mode)", "I'm checking a feature someone else asked for").Change(true);
        await CreateFeatureAsync(cut);

        var created = (await H.Store.ListAsync(Ct)).Single(s => !before.Contains(s.Slug));
        created.Stage.ShouldBe(Stage.Idea);
        var stored = await H.StoredAsync(created.Slug);
        stored.Received!.Mode.ShouldBe(ReceivedMode.Reviewed);
        stored.PickedUpBy.ShouldBe(PickedUpRole.Reviewer);
        stored.Items.ShouldNotBeEmpty();
        stored.Items.ShouldAllBe(i => i.Status == ItemStatus.Suggested && i.Origin == ItemOrigin.Import);
        H.BriefOnDisk(created.Slug).ShouldNotContain(Goal);
        H.BriefOnDisk(created.Slug).ShouldContain(ConfirmedBrief.ReviewerNote);
        InterviewEngine.NeedsFirstTurn(stored).ShouldBeFalse("the conversation has not started yet");
        A.CallTo(H.Model).MustNotHaveHappened();
    }

    [Theory]
    [InlineData("# Just a page\n\nSomeone wrote this by hand.", "This is not a Kvasir file")]
    [InlineData("KVASIR-BRIEF-BEGIN v1\nAAAA\nKVASIR-BRIEF-END", "changed or damaged")]
    public async Task Text_that_is_not_a_whole_Kvasir_file_is_refused_and_creates_nothing(string text, string says)
    {
        var cut = RenderBoard();
        await OpenSharedFileAsync(cut);

        cut.Find("#receive-input").Input(text);
        await cut.Find("form.receive-text").SubmitAsync();

        cut.Find(".receive-panel .alert-error").TextContent.ShouldContain(says);
        cut.FindAll(".receive-preview").ShouldBeEmpty();
        (await H.Store.ListAsync(Ct)).ShouldBeEmpty();
    }

    // ---- On the feature ----

    [Fact]
    public async Task Accepted_lines_have_no_buttons_and_no_line_can_be_written()
    {
        var workspace = await WorkspaceAsync(await ReceivedAsync(ReceivedMode.Accepted));

        var cut = Context.Render<BriefPanel>(p => p.Add(x => x.Workspace, workspace));

        cut.Find(".brief-received").TextContent.ShouldContain("Dana Sender");
        var line = cut.FindAll("li.brief-item.confirmed").First(l => l.TextContent.Contains(Goal, StringComparison.Ordinal));
        ButtonTexts(line).ShouldBeEmpty();
        line.QuerySelector(".locked-label")!.TextContent.ShouldBe("Accepted as received");
        cut.FindAll("button.add-line").ShouldBeEmpty();
        ButtonTexts(cut.Find(".header-fields")).ShouldBeEmpty();
        cut.FindAll("li.brief-item.suggestion").ShouldBeEmpty();
    }

    [Fact]
    public async Task A_change_that_gets_past_the_screen_is_refused_and_says_why()
    {
        var workspace = await WorkspaceAsync(await ReceivedAsync(ReceivedMode.Accepted));
        var goal = workspace.Session!.Confirmed(BriefSection.Goals).Single();

        await workspace.EditAsync(goal.Id, "Something else.");

        workspace.Error.ShouldBe(BriefEditor.AcceptedAsReceived);
        (await H.StoredAsync(workspace.Session!.Slug)).Confirmed(BriefSection.Goals).Single().Text.ShouldBe(Goal);

        await workspace.AnswerAsync("Change the goal, please.", AnswerKind.Answer);
        workspace.Error.ShouldBe(BriefEditor.AcceptedAsReceived);
        A.CallTo(H.Model).MustNotHaveHappened();
    }

    [Fact]
    public async Task The_export_gate_says_an_accepted_brief_was_not_checked_here()
    {
        var cut = Export(await WorkspaceAsync(await ReceivedAsync(ReceivedMode.Accepted)));

        var gate = cut.FindAll(".gate-list li").Select(li => li.TextContent.Trim()).ToList();
        gate.ShouldContain("Accepted as received from Dana Sender. It was not read by the fresh readers or asked by the critics here, and every export says so.");
        gate.ShouldNotContain(l => l.Contains("fresh readers haven't", StringComparison.Ordinal));
        cut.FindAll("#ask-tester").ShouldBeEmpty();

        // What is empty is still listed, without a way to the interviewer, which would refuse.
        var needs = cut.Find(".export-needs");
        needs.TextContent.ShouldContain("Alternatives Considered");
        ButtonTexts(needs).ShouldBeEmpty();
        needs.QuerySelector(".needs-locked")!.TextContent.ShouldContain("To fill these, ask Dana Sender, or choose \"Go through it again\" at the top.");
    }

    [Fact]
    public async Task Going_through_an_accepted_brief_again_asks_who_checks_it_then_unlocks_and_starts_the_check()
    {
        var workspace = await WorkspaceAsync(await ReceivedAsync(ReceivedMode.Accepted));
        var reopened = 0;
        var cut = Context.Render<ReceivedNotice>(p => p
            .Add(x => x.Workspace, workspace)
            .Add(x => x.OnReopened, EventCallback.Factory.Create(this, () => reopened++)));

        cut.Find(".received-notice").TextContent.ShouldContain("Received from Dana Sender.");
        await ClickAsync(cut.Find("#start-reopen"));
        cut.Find("#reopen-received").HasAttribute("disabled").ShouldBeTrue("who checks it is asked first");
        cut.FindAll(".pick-up-role label").Single(l => l.TextContent.Trim() == "I asked for this feature").QuerySelector("input")!.Change(true);
        await ClickAsync(cut.Find("#reopen-received"));

        reopened.ShouldBe(1);
        workspace.Error.ShouldBeNull();
        var session = workspace.Session.ShouldNotBeNull();
        session.IsAcceptedAsReceived.ShouldBeFalse();
        session.Stage.ShouldBe(Stage.Interview);
        session.PickedUpBy.ShouldBe(PickedUpRole.Author);
        session.Items.Where(i => i.Origin == ItemOrigin.Import).ShouldAllBe(i => i.Status == ItemStatus.Suggested);
        session.Conversation.ShouldHaveSingleItem().Text.ShouldBe(InterviewEngine.ImportOpening("a brief Dana Sender sent as a Kvasir file", PickedUpRole.Author));
        InterviewEngine.NeedsFirstTurn(session).ShouldBeTrue("the interviewer reads the lines next, as for a brief gone through from the start");
        H.BriefOnDisk(session.Slug).ShouldNotContain(Goal);
        H.BriefOnDisk(session.Slug).ShouldNotContain("Received from");
        cut.Find(".received-notice").TextContent.ShouldContain("You are going through it again");
        A.CallTo(H.Model).MustNotHaveHappened();
    }
}
