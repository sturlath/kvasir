using Kvasir.Integrations;
using Kvasir.Integrations.Web;
using Kvasir.Web.Modules;
using static Kvasir.Web.Text.Ui;

namespace Kvasir.Web.Services;

/// <summary>
/// Picks up a feature from a public web page. It needs no tool, and it only reads an https link
/// that no tool claims, once, when the user presses Read. The same guards apply as for a web page
/// added as context (<see cref="WebAddress"/>, <see cref="WebPageClient"/>). The page's text is
/// material, like pasted text.
/// </summary>
public sealed class WebPageImport(IWebPageClient pages) : IIdeaImport
{
    public const string ImportId = "web";

    public string Id => ImportId;

    public string Name => T["a web page"];

    public Task<bool> IsAvailableAsync(CancellationToken cancellationToken) => Task.FromResult(true);

    public bool Recognises(string input) => IdeaLinks.IsLink(input);

    /// <summary>The web has no site of its own: a link no tool claims is a public page.</summary>
    public bool IsOnSite(string input) => false;

    public async Task<IdeaRead> ReadAsync(string input, CancellationToken cancellationToken)
    {
        if (!WebAddress.TryNormalize(input, out var address, out var problem))
        {
            return IdeaRead.Failed(problem);
        }

        try
        {
            var page = await pages.ReadAsync(address, IdeaImporter.MaxMaterialChars, cancellationToken).ConfigureAwait(false);
            var title = string.IsNullOrWhiteSpace(page.Title) ? address.Host : page.Title.Trim();
            return new IdeaRead(
                new ImportedIdea(title, T.Format("the web page {0}", address), [new ImportedText(T["Web page"], address.ToString(), page.Text)], address.ToString()),
                null);
        }
        catch (IntegrationException ex)
        {
            return IdeaRead.Failed(ex.Message);
        }
    }
}
