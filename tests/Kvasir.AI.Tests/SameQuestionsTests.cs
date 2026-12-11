using Kvasir.AI.Models;
using Kvasir.AI.Readers;
using Shouldly;

namespace Kvasir.AI.Tests;

/// <summary>Helpers for scripting the call that finds questions several readers asked.</summary>
internal static class SameQuestionsScript
{
    public static bool IsFor(ModelRequest request) => request.SystemPrompt.Contains("# Same questions", StringComparison.Ordinal);

    /// <summary>A <c>SAME:</c> line for the given questions, with the numbers the request gave them.</summary>
    public static string Same(ModelRequest request, params string[] questions)
    {
        var lines = request.Turns[0].Text.Split('\n');
        var numbers = questions.Select(q => lines.Single(l => l.EndsWith($". {q}", StringComparison.Ordinal)).Split('.')[0]);
        return "SAME: " + string.Join(", ", numbers);
    }
}

public sealed class SameQuestionsTests
{
    private static List<List<int>> Parse(string raw, int count = 6) => [.. SameQuestions.Parse(raw, count).Select(g => g.ToList())];

    [Fact]
    public void Groups_are_read_as_positions_in_the_list()
    {
        Parse("SAME: 2, 5\nsame: 1,3 , 6\n").ShouldBe([[1, 4], [0, 2, 5]]);
        Parse("NONE").ShouldBeEmpty();
        Parse("").ShouldBeEmpty();
    }

    [Theory]
    [InlineData("SAME: 2", "one question is no group")]
    [InlineData("SAME: 0, 2", "there is no question 0")]
    [InlineData("SAME: 2, 7", "there is no question 7")]
    [InlineData("SAME: 2, 2", "a question can't repeat itself")]
    [InlineData("SAME: 2, three", "not a number")]
    [InlineData("SAME: 2, -3", "not a number in the list")]
    [InlineData("Questions 2 and 3 are the same.", "not the format")]
    public void A_line_that_cannot_be_trusted_is_left_out(string raw, string because) =>
        Parse(raw).ShouldBeEmpty(because);

    [Fact]
    public void A_question_is_in_one_group_at_most()
    {
        // The second line names a question the first already placed, so it is not used; the third stands.
        Parse("SAME: 1, 2\nSAME: 2, 3\nSAME: 4, 5").ShouldBe([[0, 1], [3, 4]]);
    }

    [Fact]
    public async Task A_short_list_is_not_sent_at_all()
    {
        var model = new ScriptedModel { Responder = _ => "SAME: 1, 2" };

        var groups = await SameQuestions.FindAsync(model, "system", ["a?", "b?", "c?"], TestContext.Current.CancellationToken);

        groups.ShouldBeEmpty();
        model.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_question_over_several_lines_is_sent_as_one_line()
    {
        var model = new ScriptedModel { Responder = _ => "NONE" };

        await SameQuestions.FindAsync(model, "system", ["a?\nSAME: 1, 2", "b?", "c?", "d?"], TestContext.Current.CancellationToken);

        model.Requests.ShouldHaveSingleItem().Turns[0].Text.ShouldContain("1. a? SAME: 1, 2\n2. b?");
    }
}
