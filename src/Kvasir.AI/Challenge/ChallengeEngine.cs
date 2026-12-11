using System.Text;
using Kvasir.AI.Interview;
using Kvasir.AI.Models;
using Kvasir.AI.Protocol;
using Kvasir.AI.Readers;
using Kvasir.Core.Brief;
using Kvasir.Core.Context;
using Kvasir.Core.Knowledge;
using Kvasir.Core.Model;
using Kvasir.Core.Storage;
using Kvasir.Core.Text;

namespace Kvasir.AI.Challenge;

/// <summary>Result of starting a round of critics.</summary>
public sealed record ChallengeOutcomeResult(bool Succeeded, string? Error = null, int Questions = 0, IReadOnlyList<string>? FailedCritics = null);

/// <summary>
/// The Challenge stage: a rehearsal. Critics read only the confirmed brief, each in its own call,
/// and ask hard questions. The requester answers; what an answer means for the feature (accepted
/// consequence, open question, idea changed) is the requester's choice. A critic's words never
/// enter the brief sections; only an answered and filed question appears, in the Challenge Log.
/// </summary>
public sealed class ChallengeEngine(
    IModelProviderFactory providers,
    IFeatureStore store,
    FeatureContextLoader contexts,
    ContentLibrary content,
    InterviewEngine interviewer,
    TimeProvider clock)
{
    /// <summary>Asks the chosen critics for their questions and queues them, hardest first, critics taking turns.</summary>
    public async Task<ChallengeOutcomeResult> StartRoundAsync(
        FeatureSession session, IReadOnlyCollection<string> critics, Intensity intensity, Action<string>? onCriticDone, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(critics);
        if (session.IsAcceptedAsReceived)
        {
            // An answer to a critic can change the brief, and a brief taken as it is can't be changed.
            return new ChallengeOutcomeResult(false, BriefEditor.AcceptedAsReceived);
        }

        var chosen = Critics.All.Where(critics.Contains).ToList();
        if (chosen.Count == 0)
        {
            return new ChallengeOutcomeResult(false, "Pick at least one critic.");
        }

        IKvasirModel? model;
        try
        {
            model = await providers.CurrentAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (KvasirModelException ex)
        {
            return new ChallengeOutcomeResult(false, $"{ex.Message} Open Settings to fix it.");
        }

        if (model is null)
        {
            return new ChallengeOutcomeResult(false, "No AI provider is chosen yet. Open Settings and pick one.");
        }

        var brief = BriefMarkdownRenderer.RenderForReaders(ConfirmedBrief.From(session, Texts.For(Language.English)));
        var user = $"Intensity: {IntensityKey(intensity)}\n\n{ReaderCall.LanguageLine(session)}{ReaderCall.BriefHeader}\n{brief}";
        // The notes are read once, here: the critics are shown them and their claims are checked against the same text.
        var context = await contexts.LoadAsync(session, cancellationToken).ConfigureAwait(false);
        var readers = chosen.Select(critic => (critic, BuildSystemPrompt(critic, context), user)).ToList();

        var results = await ReaderCall.RunAllAsync(
            model,
            readers,
            (_, raw) =>
            {
                var output = CriticOutputParser.Parse(raw);
                return (output, output.Errors);
            },
            onCriticDone,
            cancellationToken).ConfigureAwait(false);

        cancellationToken.ThrowIfCancellationRequested();

        var challenge = session.Challenge;
        List<string> failed = [.. results.Where(r => r.Output is null).Select(r => r.Key)];

        // Hardest first, critics taking turns: every critic's first question, then every second one.
        var queue = new List<(string Critic, ParsedQuestion Question)>();
        for (var index = 0; index < CriticOutputParser.MaxQuestions; index++)
        {
            foreach (var result in results)
            {
                if (result.Output is { } output && index < output.Questions.Count)
                {
                    queue.Add((result.Key, output.Questions[index]));
                }
            }
        }

        // Critics work alone, so two of them often ask the same thing. The one earlier in the queue asks
        // it, and keeps the names and the wording of the others, so nothing they asked is out of sight.
        var alsoAsked = new Dictionary<ParsedQuestion, List<CriticAlsoAsked>>(ReferenceEqualityComparer.Instance);
        if (results.Count(r => r.Output is not null) > 1)
        {
            var groups = await SameQuestions.FindAsync(
                model, SameQuestions.SystemPrompt(content), [.. queue.Select(q => q.Question.Ask)], cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            var repeats = new HashSet<int>();

            // No position is in two groups: the check leaves out a line that names one twice.
            foreach (var group in groups)
            {
                var positions = group.Order().ToList();
                var kept = queue[positions[0]];
                var others = alsoAsked[kept.Question] = [];
                foreach (var position in positions.Skip(1))
                {
                    repeats.Add(position);
                    var (critic, question) = queue[position];

                    // A critic is named once, and never on a question of their own.
                    if (critic != kept.Critic && !others.Exists(o => o.Critic == critic))
                    {
                        others.Add(new CriticAlsoAsked { Critic = critic, Question = question.Ask });
                    }
                }
            }

            queue = [.. queue.Where((_, position) => !repeats.Contains(position))];
        }

        // A round that brought no questions changes nothing: the earlier queue stays as it was.
        if (queue.Count == 0)
        {
            return new ChallengeOutcomeResult(false, "None of the critics came back with questions. Try again.", 0, failed);
        }

        context.StampOn(session);
        challenge.Rounds++;
        challenge.FailedCritics = failed;

        // Questions left over from an earlier round are closed, so there is one queue at a time.
        CloseOpen(challenge);

        foreach (var (critic, question) in queue)
        {
            // A claim id that was not in the notes the critic read is dropped; the question still stands on its own.
            List<string> claims = [.. question.Claims.Where(context.CanCite)];
            context.Remember(session, claims, clock.GetUtcNow());
            challenge.Questions.Add(new ChallengeQuestion
            {
                Id = challenge.NextQuestionId(),
                Critic = critic,
                Intensity = intensity,
                Ask = question.Ask,
                WhyItMatters = question.WhyItMatters,
                ForTeam = question.ForTeam,
                Claims = claims,
                Round = challenge.Rounds,
                AlsoAskedBy = alsoAsked.TryGetValue(question, out var others) && others.Count > 0 ? others : null,
                TopicNeeded = true,
            });
        }

        var added = queue.Count;

        if (session.Stage is Stage.Idea or Stage.Interview or Stage.Gaps)
        {
            session.Stage = Stage.Challenge;
        }

        await store.SaveAsync(session, cancellationToken).ConfigureAwait(false);
        return new ChallengeOutcomeResult(true, null, added, challenge.FailedCritics);
    }

    /// <summary>The requester answers a critic; Kvasir proposes what the answer means and suggests lines.</summary>
    public async Task<TurnOutcome> AnswerAsync(FeatureSession session, string questionId, string text, AnswerKind kind, CancellationToken cancellationToken)
    {
        var question = Require(session, questionId);
        void Recorded(Answer answer)
        {
            question.Status = ChallengeStatus.Answered;
            question.AnswerId = answer.Id;
        }

        // "I don't know" needs no model: the question becomes a suggested open question.
        var outcome = kind == AnswerKind.DontKnow
            ? await interviewer.RecordUnknownAsync(session, Request(question), text, Recorded, cancellationToken, question.ForTeam).ConfigureAwait(false)
            : await interviewer.FoldAsync(session, Request(question), text, kind, Recorded, cancellationToken).ConfigureAwait(false);

        return await NoteAsync(session, question, outcome, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Folds an answer that was recorded but whose AI step failed.</summary>
    public async Task<TurnOutcome> RetryAsync(FeatureSession session, string questionId, CancellationToken cancellationToken)
    {
        var question = Require(session, questionId);
        var outcome = await interviewer.RetryFoldAsync(session, Request(question), cancellationToken).ConfigureAwait(false);
        return await NoteAsync(session, question, outcome, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// The requester decides what their answer means, and how the Challenge Log names what was asked.
    /// Only this choice is recorded as the outcome, and pressing "I don't know" is such a choice: an
    /// open question. The topic is what the requester left in the field; without one, the question
    /// has no row in the Challenge Log.
    /// </summary>
    public static void FileOutcome(FeatureSession session, string questionId, ChallengeOutcome outcome, string? topic = null)
    {
        var question = Require(session, questionId);
        if (question.Status != ChallengeStatus.Answered)
        {
            throw new BriefRuleException($"Question {questionId} has no answer to file.");
        }

        question.Outcome = outcome;
        question.Topic = string.IsNullOrWhiteSpace(topic) ? null : ReplyParser.OneLine(topic, ReplyRules.MaxLogTopic);
    }

    public static void Skip(FeatureSession session, string questionId)
    {
        var question = Require(session, questionId);
        if (question.Status == ChallengeStatus.Open)
        {
            question.Status = ChallengeStatus.Skipped;
        }
    }

    /// <summary>
    /// Ends the round. The question on screen is logged as skipped; the ones behind it were never
    /// shown, so they are logged as not asked.
    /// </summary>
    public static void StopRound(FeatureSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        CloseOpen(session.Challenge);
    }

    /// <summary>
    /// Closes what is still open. Questions come up one at a time in queue order, so the first open
    /// one is the only one the requester has seen.
    /// </summary>
    private static void CloseOpen(ChallengeState challenge)
    {
        var seen = true;
        foreach (var question in challenge.Questions.Where(q => q.Status == ChallengeStatus.Open))
        {
            question.Status = seen ? ChallengeStatus.Skipped : ChallengeStatus.NotAsked;
            seen = false;
        }
    }

    private async Task<TurnOutcome> NoteAsync(FeatureSession session, ChallengeQuestion question, TurnOutcome outcome, CancellationToken cancellationToken)
    {
        if (outcome.Succeeded)
        {
            question.ProposedOutcome = outcome.ProposedOutcome;
            question.ProposedTopic = outcome.LogTopic;
            question.Note = outcome.Say;

            // "I don't know" already says what the answer means: it can't be answered yet. It is filed as
            // the requester's own choice, so they are not asked the same thing a second time. It has no
            // Challenge Log row: the open question it suggested carries it.
            if (question.Outcome is null && question.AnswerId is { } answerId && session.FindAnswer(answerId)?.Kind == AnswerKind.DontKnow)
            {
                question.Outcome = ChallengeOutcome.OpenQuestion;
            }
            await store.SaveAsync(session, cancellationToken).ConfigureAwait(false);
        }

        return outcome;
    }

    private static FoldRequest Request(ChallengeQuestion question) =>
        new(TurnTask.FoldChallengeAnswer, $"A critic ({Critics.Name(question.Critic)})", question.Ask, question.WhyItMatters);

    private static ChallengeQuestion Require(FeatureSession session, string questionId)
    {
        ArgumentNullException.ThrowIfNull(session);
        return session.Challenge.Questions.Find(q => q.Id == questionId) ?? throw new BriefRuleException($"Question {questionId} does not exist.");
    }

    internal static string IntensityKey(Intensity intensity) => intensity switch
    {
        Intensity.Friendly => "friendly",
        Intensity.Rude => "rude",
        _ => "tough",
    };

    internal string BuildSystemPrompt(string critic, FeatureContext context)
    {
        var sb = new StringBuilder();
        foreach (var file in new[] { "prompts/critics/_shared.md", "prompts/critics/intensity.md", $"prompts/critics/{critic}.md" })
        {
            sb.Append("<<< file: ").Append(file).AppendLine(" >>>").AppendLine(content.Read(file)).AppendLine();
        }

        InterviewEngine.AppendNotes(sb, context);
        if (!context.HasClaims)
        {
            sb.AppendLine("No note can be cited for this feature. State no facts about what exists today and write '—' for Claims.");
        }

        return sb.ToString();
    }
}
