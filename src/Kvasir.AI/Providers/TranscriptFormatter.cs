using System.Text;
using Kvasir.AI.Models;

namespace Kvasir.AI.Providers;

/// <summary>
/// Writes a transcript as one labelled prompt, for providers that take a single message per call
/// (Claude Code print mode, GitHub Copilot sessions).
/// </summary>
internal static class TranscriptFormatter
{
    internal static string Flatten(IReadOnlyList<ModelTurn> turns)
    {
        ArgumentNullException.ThrowIfNull(turns);

        var sb = new StringBuilder();
        sb.AppendLine("The conversation so far, oldest first. Your earlier replies are marked KVASIR.");
        foreach (var turn in turns)
        {
            sb.AppendLine().AppendLine(turn.Role == ModelRole.User ? "=== USER ===" : "=== KVASIR ===").AppendLine(turn.Text);
        }

        sb.AppendLine().AppendLine("=== END ===").Append("Write your next KVASIR reply now.");
        return sb.ToString();
    }
}
