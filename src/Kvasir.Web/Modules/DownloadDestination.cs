using Kvasir.Core.Brief;
using Kvasir.Core.Model;
using Kvasir.Core.Publish;
using static Kvasir.Web.Text.Ui;

namespace Kvasir.Web.Modules;

/// <summary>
/// The one place the brief can always go: Markdown files, to read here, copy or download. It needs
/// no tool and no connection. Its id stays "download", the name it had before it held more files.
/// </summary>
public sealed class DownloadDestination : IExportDestination
{
    public const string DestinationId = "download";

    public string Id => DestinationId;

    public string Name => T["Files"];

    public string TabTitle => T["Files"];

    public string Intro => T["Your brief as Markdown files. Read them here, copy them, or download them. Nothing is sent anywhere."];

    public Type Tab => typeof(DownloadTab);

    public Task<bool> IsAvailableAsync(CancellationToken cancellationToken) => Task.FromResult(true);

    /// <summary>
    /// The files hold the whole brief, so every part of it that is still empty is listed. It is advice:
    /// a file can be taken at any readiness level.
    /// </summary>
    public IReadOnlyList<ExportNeed> Needs(ConfirmedBrief brief) => ExportNeeds.WholeBrief(brief);

    public FeatureLink? Link(IReadOnlyList<PublishAttempt> succeeded) => null;
}
