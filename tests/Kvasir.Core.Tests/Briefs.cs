using Kvasir.Core.Brief;
using Kvasir.Core.Model;

namespace Kvasir.Core.Tests;

/// <summary>Builds brief lines in each state through <see cref="BriefEditor"/>, the way the app does.</summary>
internal static class Briefs
{
    /// <summary>A line the requester wrote and so confirmed.</summary>
    public static BriefItem Confirmed(this BriefEditor editor, FeatureSession session, BriefSection section, string text) =>
        editor.AddByRequester(session, section, null, text);

    public static BriefItem ConfirmedHeader(this BriefEditor editor, FeatureSession session, HeaderField field, string text) =>
        editor.AddByRequester(session, BriefSection.Header, field, text);

    /// <summary>An AI suggestion the requester has not looked at.</summary>
    public static BriefItem Suggested(this BriefEditor editor, FeatureSession session, BriefSection section, string text, HeaderField? field = null)
    {
        var answer = session.AddAnswer("Something the requester said.", inPlan: Sections.IsPlan(section));
        return editor.AddSuggestion(session, section, field, text, [answer.Id]);
    }

    public static BriefItem Rejected(this BriefEditor editor, FeatureSession session, BriefSection section, string text)
    {
        var item = editor.Suggested(session, section, text);
        editor.Reject(session, item.Id);
        return item;
    }

    /// <summary>A confirmed line that a newer confirmed line replaced. Returns the old line.</summary>
    public static BriefItem Superseded(this BriefEditor editor, FeatureSession session, BriefSection section, string oldText, string newText)
    {
        var old = editor.Confirmed(session, section, oldText);
        var answer = session.AddAnswer("A correction.");
        var replacement = editor.AddSuggestion(session, section, null, newText, [answer.Id], replaces: old.Id);
        editor.Confirm(session, replacement.Id, replacement.Revision);
        return old;
    }

    /// <summary>A critic question, optionally answered by the requester.</summary>
    public static ChallengeQuestion AddChallenge(
        this FeatureSession session,
        string critic,
        string ask,
        string? answerText = null,
        ChallengeOutcome? outcome = null,
        ChallengeOutcome? proposed = null,
        bool? topicNeeded = null,
        string? topic = null)
    {
        var question = new ChallengeQuestion
        {
            Id = session.Challenge.NextQuestionId(),
            Critic = critic,
            Ask = ask,
            Round = 1,
            ProposedOutcome = proposed,
            Outcome = outcome,
            TopicNeeded = topicNeeded,
            Topic = topic,
        };
        if (answerText is not null)
        {
            question.AnswerId = session.AddAnswer(answerText).Id;
            question.Status = ChallengeStatus.Answered;
        }

        session.Challenge.Questions.Add(question);
        return question;
    }

    /// <summary>Everything DOR 2 needs, confirmed, with the one criterion passed by the Tester.</summary>
    public static FeatureSession Dor2Session(this BriefEditor editor)
    {
        var session = TestData.NewSession();
        editor.Confirmed(session, BriefSection.Hypothesis, "We believe piece weights per batch will cut re-keying. We will know when the paper forms are gone.");
        editor.Confirmed(session, BriefSection.ProblemAndContext, "Operators re-key piece weights from paper.");
        editor.ConfirmedHeader(session, HeaderField.RequestedBy, "Quality manager");
        editor.Confirmed(session, BriefSection.SolutionDirection, "None given.");
        var criterion = editor.Confirmed(session, BriefSection.AcceptanceCriteria, "It is done when weights show per batch.");
        editor.RecordTester(session, criterion.Id, criterion.Revision, LensState.Passed, null);
        return session;
    }

    /// <summary>The text of every line of every section of a brief, technical notes included.</summary>
    public static IReadOnlyList<string> AllTexts(this ConfirmedBrief brief) =>
        [.. brief.Sections.Values.SelectMany(lines => lines).Select(l => l.Text), .. brief.TechnicalNotes.Select(n => n.Text), .. brief.Header.Values];
}
