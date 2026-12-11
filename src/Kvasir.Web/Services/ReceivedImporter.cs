using Kvasir.Core.Brief;
using Kvasir.Core.Model;
using Kvasir.Core.Sharing;
using Kvasir.Core.Storage;
using Kvasir.Web.Modules;
using static Kvasir.Web.Text.Ui;

namespace Kvasir.Web.Services;

/// <summary>What the person who read a Kvasir file chose to do with the brief in it.</summary>
/// <param name="Brief">The brief as it was read from the file.</param>
/// <param name="Checksum">The checksum of the file's data.</param>
/// <param name="Mode">Taken as it is, or gone through again.</param>
/// <param name="Role">Who goes through it again. Not asked when the brief is taken as it is.</param>
/// <param name="SourceIds">The context the new feature reads when it is gone through again; null for the user's usual sources.</param>
/// <param name="Offer">Set when the brief was read from a place a module knows, not from a file.</param>
public sealed record ReceiveChoice(SentBrief Brief, string Checksum, ReceivedMode Mode, PickedUpRole? Role, IReadOnlyList<string>? SourceIds, ReceivedOffer? Offer = null);

/// <summary>
/// Starts a feature from a brief that came in a Kvasir file, or that a module read back from
/// Kvasir's own data in a place Kvasir wrote, on the receiver's own button press.
/// It calls no tool and no AI. Taken as it is, the feature opens at the Export step with its lines
/// confirmed as received and locked. Gone through again, every line is a suggestion, and the
/// interviewer reads them when the feature opens.
/// </summary>
public sealed class ReceivedImporter(IFeatureStore store, FeatureStarter starter, BriefEditor editor, TimeProvider clock)
{
    public async Task<FeatureSession> OpenAsync(ReceiveChoice choice, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(choice);
        var accepted = choice.Mode == ReceivedMode.Accepted;
        if (!accepted && choice.Role is null)
        {
            throw new ArgumentException("Going through a brief again needs to know who checks it.", nameof(choice));
        }

        // Checked before anything is created, so a brief that can't be opened leaves no half-made feature behind.
        if (choice.Brief.Problem() is { } problem)
        {
            throw new BriefRuleException(problem);
        }

        if (choice.Offer is { } from)
        {
            if (accepted && from.OnlyReview)
            {
                throw new BriefRuleException(T["This brief can only be gone through again: the text around it was changed by hand."]);
            }

            if (!ReferenceEquals(from.Brief, choice.Brief) || !string.Equals(from.Checksum, choice.Checksum, StringComparison.Ordinal))
            {
                throw new ArgumentException("The choice is not for the brief that was offered.", nameof(choice));
            }

            if (from.ModuleData?.Keys.FirstOrDefault(FeatureSession.IsOwnName) is { } taken)
            {
                throw new ArgumentException($"A module cannot keep a value under '{taken}': the feature uses that name itself.", nameof(choice));
            }
        }

        // A brief taken as it is reads nothing here, so it gets no context: nothing of the receiver's
        // would stand behind a line of it.
        var session = await starter.CreateAsync(choice.Brief.Title, accepted ? [] : choice.SourceIds, cancellationToken).ConfigureAwait(false);
        editor.AddReceived(session, choice.Brief, choice.Checksum, choice.Mode);
        session.ImportedFrom = choice.Offer is { } offer ? T.Format("{0}, written with Kvasir by {1}", offer.What, choice.Brief.Sender) : What(choice.Brief.Sender);
        if (accepted)
        {
            session.Stage = Stage.Ready;
        }
        else
        {
            session.PickedUpBy = choice.Role;

            // Text that was changed by hand around the data comes along as text to cite, never as lines.
            IdeaImporter.AddTexts(session, choice.Offer?.Texts ?? [], clock.GetUtcNow());
        }

        foreach (var (name, value) in choice.Offer?.ModuleData ?? new Dictionary<string, string>())
        {
            session.SetExtra(name, value);
        }

        await store.SaveAsync(session, cancellationToken).ConfigureAwait(false);
        return session;
    }

    /// <summary>What the feature was started from, in words for the screen.</summary>
    public static string What(string sender) => T.Format("a brief {0} sent as a Kvasir file", sender);
}
