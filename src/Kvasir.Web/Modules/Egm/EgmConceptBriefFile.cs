using Kvasir.Core.Brief;
using Kvasir.Core.Publish;
using Kvasir.Core.Publish.Egm;
using Kvasir.Core.Settings;
using static Kvasir.Web.Text.Ui;

namespace Kvasir.Web.Modules.Egm;

/// <summary>
/// <c>concepts_brief.md</c>: the confirmed brief in the shape EGM's draft step starts from. It needs
/// no connection and sends nothing; the user switches it on in the EGM row under Connections.
/// </summary>
public sealed class EgmConceptBriefFile : IBriefFile
{
    public string FileName => EgmConceptBrief.FileName;

    public string Title => T["EGM concept brief"];

    public string Description => T["The brief in the shape the Elephant-Goldfish Model starts a design document from. Developers run its draft step on this file."];

    public bool IsOn(KvasirSettings settings) => EgmSettings.FileOn(settings);

    public MarkdownDocument Build(ConfirmedBrief brief) => EgmConceptBrief.Build(brief);
}
