using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using FakeItEasy;
using Kvasir.AI.Models;
using Kvasir.AI.Providers;
using Kvasir.AI.Readers;
using Kvasir.Core.Model;
using Kvasir.Core.Settings;
using Shouldly;

namespace Kvasir.AI.Tests;

/// <summary>
/// A live look at the check for repeated questions: the real readers and critics read a made-up
/// brief, and the test writes down every question, who asked it, which ones the check put
/// together and which one stayed. A person reads that table; the test itself only requires that
/// the runs work. It calls Claude Code with the signed-in user on this machine, so it only runs
/// when KVASIR_LIVE=1 (KVASIR_CLAUDE_MODEL picks a model). Set KVASIR_LIVE_REPORT to a folder to
/// also get the tables as files.
/// </summary>
public sealed partial class SameQuestionsLiveTests(ITestOutputHelper output) : IDisposable
{
    private const string SkipReason = "Live check of repeated questions: set KVASIR_LIVE=1 to run.";
    private static readonly TimeSpan CallTimeout = TimeSpan.FromMinutes(3);

    private readonly EngineHarness _h = new();

    public static bool Live => Environment.GetEnvironmentVariable("KVASIR_LIVE") == "1";

    public static TheoryData<string> Briefs => ["thin", "full", "vague"];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _h.Dispose();

    [Theory(Skip = SkipReason, SkipUnless = nameof(Live))]
    [MemberData(nameof(Briefs))]
    public async Task The_readers_and_critics_run_and_what_the_check_put_together_is_written_down(string brief)
    {
        var model = new RecordingModel(new ClaudeCodeModel(Environment.GetEnvironmentVariable("KVASIR_CLAUDE_MODEL"), CallTimeout));
        A.CallTo(() => _h.Providers.CurrentAsync(A<CancellationToken>._)).Returns((IKvasirModel?)model);
        var session = await BriefAsync(brief);
        var report = new StringBuilder();

        var watch = Stopwatch.StartNew();
        var gaps = await _h.Gaps.RunAsync(session, null, null, Ct);
        Describe(report, $"Gaps · {brief} brief", watch.Elapsed, model.Take(), [.. session.Gaps.Findings.Select(f => f.Question)]);

        watch.Restart();
        var challenge = await _h.Challenge.StartRoundAsync(session, [.. Critics.All], Intensity.Tough, null, Ct);
        Describe(report, $"Challenge · {brief} brief", watch.Elapsed, model.Take(), [.. session.Challenge.Questions.Select(q => q.Ask)]);

        output.WriteLine(report.ToString());
        if (Environment.GetEnvironmentVariable("KVASIR_LIVE_REPORT") is { Length: > 0 } folder)
        {
            Directory.CreateDirectory(folder);
            await File.WriteAllTextAsync(Path.Combine(folder, $"same-questions-{brief}.txt"), report.ToString(), Ct);
        }

        gaps.Succeeded.ShouldBeTrue(gaps.Error);
        challenge.Succeeded.ShouldBeTrue(challenge.Error);
    }

    /// <summary>Three made-up briefs about parcels: one with the basics only, one filled in, one with a signal nobody can count.</summary>
    private async Task<FeatureSession> BriefAsync(string brief)
    {
        var session = await _h.NewSessionAsync(
            brief switch { "thin" => "Late parcel alerts", "full" => "Parcel weight on the label", _ => "Fewer depot complaints" }, withNotes: false);
        _h.Editor.AddByRequester(session, BriefSection.Header, HeaderField.RequestedBy, "Depot operations manager");
        void Add(BriefSection section, params string[] lines)
        {
            foreach (var line in lines)
            {
                _h.Confirm(session, section, line);
            }
        }

        switch (brief)
        {
            case "thin":
                Add(BriefSection.Hypothesis, "We believe that telling a depot when a parcel will be late will cut calls from customers. We will know it worked when the depots get fewer calls.");
                Add(BriefSection.ProblemAndContext, "Depots learn that a parcel is late only when the customer calls to ask where it is.");
                Add(BriefSection.Goals, "Depot staff see a list of the parcels that will arrive late today.");
                break;
            case "full":
                Add(BriefSection.Summary, "Couriers weigh parcels by hand at pick-up and type the weight in. We want the weight from the depot scale printed on the label, for the three largest depots first.");
                Add(BriefSection.Hypothesis, "We believe that printing the scale weight on the label for couriers will end typing errors. We will know it worked when wrong-weight claims drop from about 40 a month to under 10 by June.");
                Add(BriefSection.ProblemAndContext,
                    "Couriers type the weight in by hand, about 2,000 parcels a day per depot.",
                    "A wrong weight is found only when the carrier sends a claim, weeks later.",
                    "Last month a depot paid for 43 claims.");
                Add(BriefSection.Goals, "The label shows the weight the depot scale measured.", "A depot manager sees how many labels were printed without a scale weight.");
                Add(BriefSection.NonGoals, "Not changing how carriers bill: that is their system.", "No new scales: depots use the ones they have.");
                Add(BriefSection.AcceptanceCriteria,
                    "It is done when a parcel put on the scale gets a label with that weight without anyone typing.",
                    "It is done when a parcel that was not weighed gets a label that says so.");
                Add(BriefSection.SolutionDirection, "None given. The team proposes one.");
                Add(BriefSection.Alternatives, "Living with it: the claims cost more each quarter.");
                Add(BriefSection.RisksAndUnknowns, "Two depots have scales that are more than ten years old.");
                break;
            default:
                Add(BriefSection.Hypothesis, "We believe that showing couriers the depot queue will make the depots happier. We will know it worked when complaints stop.");
                Add(BriefSection.ProblemAndContext, "Couriers arrive at a depot and wait, and nobody knows how long.", "Depot staff complain about crowded loading bays.");
                Add(BriefSection.Goals, "Couriers see how busy a depot is before they drive there.", "Depots are less crowded.");
                Add(BriefSection.AcceptanceCriteria, "It is done when the queue is shown.", "It works well on a phone.");
                break;
        }

        await _h.Store.SaveAsync(session, Ct);
        return session;
    }

    /// <summary>
    /// One run as a table. A question's reader is found by its words in that reader's reply; "kept" is
    /// what the feature holds after the run.
    /// </summary>
    private static void Describe(StringBuilder report, string title, TimeSpan took, List<RecordedCall> calls, List<string> keptAfter)
    {
        var readers = calls.Where(c => !IsCheck(c)).ToList();
        var check = calls.SingleOrDefault(IsCheck);
        report.AppendLine(CultureInfo.InvariantCulture, $"== {title}: {readers.Count} readers, {took.TotalSeconds:F0} s ==");
        foreach (var reader in readers)
        {
            report.AppendLine(CultureInfo.InvariantCulture, $"   {Name(reader)}: {reader.Took.TotalSeconds:F0} s");
        }

        if (check is null)
        {
            report.AppendLine("   The check did not run (too few questions, or one reader only).").AppendLine();
            return;
        }

        var questions = Numbered().Matches(check.Request.Turns[0].Text).Select(m => m.Groups[1].Value.Trim()).ToList();
        var groups = SameQuestions.Parse(check.Reply, questions.Count);
        // Two readers can ask in the very same words. Each kept question accounts for one of them, so
        // a second one that was dropped is not shown as kept.
        var left = keptAfter.Select(Flat).GroupBy(t => t, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
        var stayed = questions.Select(q =>
        {
            var text = Flat(q);
            if (!left.TryGetValue(text, out var count) || count == 0)
            {
                return false;
            }

            left[text] = count - 1;
            return true;
        }).ToList();
        report.AppendLine(CultureInfo.InvariantCulture, $"   The check: {check.Took.TotalSeconds:F0} s, {questions.Count} questions, reply: {Flat(check.Reply)}");
        string Line(int i) =>
            $"{(stayed[i] ? "KEPT   " : "DROPPED")} {i + 1,2}. [{string.Join("/", readers.Where(r => Flat(r.Reply).Contains(Flat(questions[i]), StringComparison.Ordinal)).Select(Name).DefaultIfEmpty("?"))}] {questions[i]}";

        for (var g = 0; g < groups.Count; g++)
        {
            report.AppendLine(CultureInfo.InvariantCulture, $"   Group {g + 1}:");
            foreach (var i in groups[g])
            {
                report.Append("      ").AppendLine(Line(i));
            }
        }

        report.AppendLine("   Asked on their own:");
        foreach (var i in Enumerable.Range(0, questions.Count).Where(i => !groups.Any(g => g.Contains(i))))
        {
            report.Append("      ").AppendLine(Line(i));
        }

        report.AppendLine();
    }

    private static bool IsCheck(RecordedCall call) => SameQuestionsScript.IsFor(call.Request);

    private static string Name(RecordedCall call) => Heading().Match(call.Request.SystemPrompt) is { Success: true } match ? match.Groups[1].Value.Trim() : "?";

    private static string Flat(string text) => Spaces().Replace(text, " ").Trim();

    [GeneratedRegex(@"^# (?:Lens|Critic): (.+)$", RegexOptions.Multiline)]
    private static partial Regex Heading();

    [GeneratedRegex(@"^\d+\. (.+)$", RegexOptions.Multiline)]
    private static partial Regex Numbered();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    private sealed record RecordedCall(ModelRequest Request, string Reply, TimeSpan Took);

    /// <summary>Passes every call on to the real model and keeps what was asked and answered.</summary>
    private sealed class RecordingModel(IKvasirModel inner) : IKvasirModel
    {
        private readonly Lock _gate = new();
        private List<RecordedCall> _calls = [];

        public ProviderKind Kind => inner.Kind;

        public string DisplayName => inner.DisplayName;

        public async Task<ModelReply> CompleteAsync(ModelRequest request, CancellationToken cancellationToken)
        {
            var watch = Stopwatch.StartNew();
            var reply = await inner.CompleteAsync(request, cancellationToken).ConfigureAwait(false);
            lock (_gate)
            {
                _calls.Add(new RecordedCall(request, reply.Text, watch.Elapsed));
            }

            return reply;
        }

        /// <summary>The calls since the last time this was asked.</summary>
        public List<RecordedCall> Take()
        {
            lock (_gate)
            {
                var calls = _calls;
                _calls = [];
                return calls;
            }
        }
    }
}
