using Kvasir.AI.Models;
using Kvasir.AI.Providers;
using Shouldly;

namespace Kvasir.AI.Tests.Providers;

public sealed class TranscriptFormatterTests
{
    [Fact]
    public void Turns_are_labelled_in_order_and_end_with_the_instruction()
    {
        var text = TranscriptFormatter.Flatten(
        [
            new ModelTurn(ModelRole.User, "Start the interview."),
            new ModelTurn(ModelRole.Assistant, "What problem are you solving?"),
            new ModelTurn(ModelRole.User, "[A1] Weights are typed in twice."),
        ]);

        var lines = text.ReplaceLineEndings("\n").Split('\n');
        lines[0].ShouldBe("The conversation so far, oldest first. Your earlier replies are marked KVASIR.");
        lines.Where(l => l.StartsWith("===", StringComparison.Ordinal))
            .ShouldBe(["=== USER ===", "=== KVASIR ===", "=== USER ===", "=== END ==="]);
        text.IndexOf("Start the interview.", StringComparison.Ordinal)
            .ShouldBeLessThan(text.IndexOf("What problem are you solving?", StringComparison.Ordinal));
        text.ShouldEndWith("Write your next KVASIR reply now.");
    }

    [Fact]
    public void An_empty_transcript_still_has_the_frame()
    {
        var text = TranscriptFormatter.Flatten([]);

        text.ShouldContain("=== END ===");
        text.ShouldNotContain("=== USER ===");
    }
}
