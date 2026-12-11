using Kvasir.Core.Brief;
using Kvasir.Core.Publish;
using Kvasir.Core.Settings;
using static Kvasir.Web.Text.Ui;

namespace Kvasir.Web.Modules.Aha;

/// <summary>
/// <c>aha-feature.md</c>: the fields of an Aha feature as a file, for a user who pastes into Aha by
/// hand. It needs no connection and sends nothing; the user switches it on in the Aha row under
/// Connections.
/// </summary>
public sealed class AhaFeatureFile : IBriefFile
{
    public string FileName => AhaTextRenderer.FileName;

    public string Title => T["Aha feature"];

    public string Description => T["The fields of an Aha feature, filled from the brief, to copy into Aha by hand."];

    public bool IsOn(KvasirSettings settings) => AhaSettings.FileOn(settings);

    public MarkdownDocument Build(ConfirmedBrief brief) => AhaTextRenderer.BuildDocument(brief);
}
