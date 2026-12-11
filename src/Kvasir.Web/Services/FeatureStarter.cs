using Kvasir.Core.Context;
using Kvasir.Core.Model;
using Kvasir.Core.Storage;
using Kvasir.Core.Text;

namespace Kvasir.Web.Services;

/// <summary>
/// Creates a feature with its context sources already chosen: the ones the user picked when they
/// created it, or, when nobody asked, the ones they marked "use for every new feature". They are
/// applied once, here; changing the mark later changes no feature that already exists.
/// </summary>
public sealed class FeatureStarter(IFeatureStore store, ContextSourceService sources, FeatureContextLoader contexts)
{
    /// <summary>Creates a feature with the sources marked for every new feature.</summary>
    public Task<FeatureSession> CreateAsync(string title, CancellationToken cancellationToken) =>
        CreateAsync(title, null, cancellationToken);

    /// <summary>Creates a feature whose brief is written in the given language.</summary>
    /// <param name="title">The working title.</param>
    /// <param name="sourceIds">The sources it reads, as in <see cref="CreateAsync(string, IReadOnlyList{string}?, CancellationToken)"/>.</param>
    /// <param name="language">The brief's language code; English when null or a code Kvasir does not know.</param>
    /// <param name="cancellationToken">Cancels the creation.</param>
    public async Task<FeatureSession> CreateAsync(string title, IReadOnlyList<string>? sourceIds, string? language, CancellationToken cancellationToken)
    {
        var session = await CreateAsync(title, sourceIds, cancellationToken).ConfigureAwait(false);
        if (Texts.LanguageOf(language) != Language.English)
        {
            // Set once, here: a brief's language is chosen when the feature is made and not changed after.
            session.Language = Texts.CodeOf(Texts.LanguageOf(language));
            await store.SaveAsync(session, cancellationToken).ConfigureAwait(false);
        }

        return session;
    }

    /// <summary>Creates a feature with the sources the user chose.</summary>
    /// <param name="title">The working title.</param>
    /// <param name="sourceIds">
    /// The sources it reads, in order; empty for none. Null takes the sources marked for every new
    /// feature. An id that is not one of the user's sources any more is left out.
    /// </param>
    /// <param name="cancellationToken">Cancels the creation.</param>
    public async Task<FeatureSession> CreateAsync(string title, IReadOnlyList<string>? sourceIds, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        IReadOnlyList<string> chosen;
        if (sourceIds is null)
        {
            chosen = await sources.DefaultSourceIdsAsync(cancellationToken).ConfigureAwait(false);
        }
        else
        {
            var existing = (await sources.ListAsync(cancellationToken).ConfigureAwait(false)).Select(s => s.Id).ToHashSet(StringComparer.Ordinal);
            chosen = [.. sourceIds.Where(existing.Contains).Distinct(StringComparer.Ordinal)];
        }

        var context = await contexts.LoadAsync(chosen, cancellationToken).ConfigureAwait(false);
        var session = await store.CreateAsync(title, context.NotesDate, cancellationToken).ConfigureAwait(false);
        if (chosen.Count > 0)
        {
            session.ContextSourceIds = [.. chosen];
            await store.SaveAsync(session, cancellationToken).ConfigureAwait(false);
            await sources.MarkUsedAsync(chosen, cancellationToken).ConfigureAwait(false);
        }

        return session;
    }
}
