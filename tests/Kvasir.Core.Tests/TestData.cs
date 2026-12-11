using Kvasir.Core.Model;

namespace Kvasir.Core.Tests;

internal sealed class ManualClock(DateTimeOffset start) : TimeProvider
{
    private DateTimeOffset _now = start;

    public override DateTimeOffset GetUtcNow() => _now;

    public void Advance(TimeSpan by) => _now += by;
}

internal static class TestData
{
    public static readonly DateTimeOffset Start = new(2026, 11, 7, 9, 0, 0, TimeSpan.Zero);

    public static FeatureSession NewSession(string title = "Piece data in registration") => new()
    {
        Id = "f1",
        Slug = "piece-data",
        Title = title,
        CreatedAt = Start,
        UpdatedAt = Start,
    };

    public static Answer AddAnswer(this FeatureSession session, string text, bool inPlan = false)
    {
        var answer = new Answer { Id = session.NextAnswerId(), Kind = AnswerKind.Answer, Text = text, At = Start, InPlan = inPlan };
        session.Answers.Add(answer);
        return answer;
    }
}
