using Kvasir.Core.Publish.Egm;
using Kvasir.Core.Settings;
using static Kvasir.Web.Text.Ui;

namespace Kvasir.Web.Modules.Egm;

/// <summary>
/// The handover to developers who carry on with EGM in their coding agent: a card in the Export
/// step with the concept brief, shown while the user keeps that file with each feature.
/// </summary>
public sealed class EgmHandover(IUserSettingsStore settings) : IExportHandover
{
    public string Id => EgmConnection.ModuleId;

    public string TakenOnBy => T["Developers"];

    public string FileName => EgmConceptBrief.FileName;

    public Type Card => typeof(EgmHandoverCard);

    public async Task<bool> IsAvailableAsync(CancellationToken cancellationToken) =>
        EgmSettings.FileOn(await settings.LoadAsync(cancellationToken).ConfigureAwait(false));
}
