using Kvasir.AI.Interview;
using Kvasir.Core.Brief;
using Kvasir.Core.Model;
using Kvasir.Core.Publish;
using Kvasir.Core.Storage;
using Kvasir.Web.Services;
using static Kvasir.Web.Text.Ui;

namespace Kvasir.Web.Modules;

/// <summary>
/// Starts a feature from what was picked up: a feature a module read, or text the user pasted.
/// Every text is stored as material the interviewer may cite; none of it becomes a brief line
/// until the person checking it accepts a suggestion. The only things taken as theirs are the
/// title they approved and the link, which follows from what they pasted.
/// </summary>
public sealed class IdeaImporter(IFeatureStore store, FeatureStarter starter, BriefEditor editor, TimeProvider clock)
{
    internal const int MaxMaterialChars = 20_000;
    internal const int MaxTexts = 40;

    /// <summary>Creates the feature with the sources marked for every new feature.</summary>
    public Task<FeatureSession> CreateAsync(ImportedIdea idea, CancellationToken cancellationToken) =>
        CreateAsync(idea, null, cancellationToken);

    /// <summary>Creates the feature with the sources the user chose; null takes the sources marked for every new feature.</summary>
    /// <summary>
    /// Adds texts that were read to a feature as material. The model reads only the start of each
    /// material, so a long text is kept as parts it can read whole. The number of materials stays
    /// within the same limit.
    /// </summary>
    internal static void AddTexts(FeatureSession session, IEnumerable<ImportedText> texts, DateTimeOffset now)
    {
        var materials = texts
            .Where(t => !string.IsNullOrWhiteSpace(t.Text))
            .SelectMany(text =>
            {
                var trimmed = text.Text!.Trim();
                var parts = Parts(trimmed.Length > MaxMaterialChars ? trimmed[..MaxMaterialChars] : trimmed, InterviewEngine.MaxMaterialCharsInState);
                return parts.Select((part, i) => (Title: parts.Count == 1 ? text.Title : T.Format("{0} (part {1} of {2})", text.Title, i + 1, parts.Count), text.Origin, Text: part));
            })
            .Take(MaxTexts);
        foreach (var (title, origin, text) in materials)
        {
            session.Materials.Add(new Material
            {
                Id = session.NextMaterialId(),
                Kind = MaterialKinds.Imported,
                Title = title,
                Origin = origin,
                Text = text,
                AddedAt = now,
            });
        }
    }

    public async Task<FeatureSession> CreateAsync(ImportedIdea idea, IReadOnlyList<string>? sourceIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(idea);
        ArgumentException.ThrowIfNullOrWhiteSpace(idea.Title);
        if (idea.ModuleData?.Keys.FirstOrDefault(FeatureSession.IsOwnName) is { } taken)
        {
            // Checked before anything is created, so a wrong name leaves no half-made feature behind.
            throw new ArgumentException($"A module cannot keep a value under '{taken}': the feature uses that name itself.", nameof(idea));
        }

        // A feature picked up from another tool is written in the language of the screen it was picked up on.
        var session = await starter.CreateAsync(idea.Title, sourceIds, Kvasir.Web.Text.Ui.Code, cancellationToken).ConfigureAwait(false);
        session.ImportedFrom = string.IsNullOrWhiteSpace(idea.What) ? null : idea.What.Trim();
        session.PickedUpBy = idea.PickedUpBy;

        AddTexts(session, idea.Texts, clock.GetUtcNow());

        if (idea.ModuleData is not null)
        {
            foreach (var (name, value) in idea.ModuleData)
            {
                session.SetExtra(name, value);
            }
        }

        if (SafeLinks.HttpsOrNull(idea.Link) is { } link)
        {
            editor.AddByRequester(session, BriefSection.Header, HeaderField.FeatureLink, link);
        }

        await store.SaveAsync(session, cancellationToken).ConfigureAwait(false);
        return session;
    }

    /// <summary>Splits text into parts of at most <paramref name="max"/> characters, at a paragraph, a line or a word where it can.</summary>
    internal static IReadOnlyList<string> Parts(string text, int max)
    {
        var parts = new List<string>();
        var rest = text.Trim();
        while (rest.Length > max)
        {
            var window = rest[..max];
            var cut = new[] { window.LastIndexOf("\n\n", StringComparison.Ordinal), window.LastIndexOf('\n'), window.LastIndexOf(' ') }
                .FirstOrDefault(i => i > max / 2, max);
            parts.Add(rest[..cut].Trim());
            rest = rest[cut..].Trim();
        }

        if (rest.Length > 0)
        {
            parts.Add(rest);
        }

        return parts;
    }
}
