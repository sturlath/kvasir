using Kvasir.Core.Brief;
using Kvasir.Core.Model;
using Kvasir.Core.Publish;
using static Kvasir.Web.Text.Ui;

namespace Kvasir.Web.Modules.Aha;

/// <summary>
/// The brief as text for an Aha feature, one copy block per field. Kvasir never writes to Aha: the
/// user copies each block themselves, so this needs an account name but no API key.
/// </summary>
public sealed class AhaDestination(AhaConnection connection) : IExportDestination
{
    public string Id => AhaConnection.ModuleId;

    public string Name => "Aha";

    public string TabTitle => T["To Aha"];

    public string Intro =>
        T["Kvasir fills the fields of an Aha feature from your brief. Copy each block into the matching field in Aha. Kvasir never writes to Aha itself."];

    public Type Tab => typeof(AhaExportTab);

    public async Task<bool> IsAvailableAsync(CancellationToken cancellationToken) =>
        await connection.SiteAsync(cancellationToken).ConfigureAwait(false) is not null;

    public IReadOnlyList<ExportNeed> Needs(ConfirmedBrief brief) => AhaExportNeeds.For(brief);

    /// <summary>Kvasir creates nothing in Aha. The requester's own link to the feature is part of the brief itself.</summary>
    public FeatureLink? Link(IReadOnlyList<PublishAttempt> succeeded) => null;
}
