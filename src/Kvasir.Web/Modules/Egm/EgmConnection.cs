using Kvasir.Core.Publish.Egm;
using Kvasir.Core.Settings;
using static Kvasir.Web.Text.Ui;

namespace Kvasir.Web.Modules.Egm;

/// <summary>
/// The EGM row under Connections. There is nothing to connect to: EGM is a plugin developers run in
/// their coding agent. The row only switches the concept brief file on or off, and sends nothing.
/// </summary>
public sealed class EgmConnection(IUserSettingsStore settings) : IToolConnection
{
    public const string ModuleId = "egm";

    public string Id => ModuleId;

    public string Name => "Elephant-Goldfish Model (EGM)";

    public string Summary => T["Hand the finished brief to developers who draft and review their design with EGM."];

    public Type Panel => typeof(EgmConnectionPanel);

    public string OpenLabel => T["Set up"];

    public async Task<ConnectionStatus> StatusAsync(CancellationToken cancellationToken)
    {
        var current = await settings.LoadAsync(cancellationToken).ConfigureAwait(false);
        return EgmSettings.FileOn(current)
            ? new ConnectionStatus(true, Label: T.Format("On: {0} is kept with each feature", EgmConceptBrief.FileName))
            : new ConnectionStatus(false, Label: T["Off"]);
    }
}
