using Kvasir.Core.Context;
using Kvasir.Integrations;
using static Kvasir.Web.Text.Ui;

namespace Kvasir.Web.Services;

/// <summary>Reads the text of an uploaded .txt, .md, .docx or .pdf file. Built in: it needs no tool.</summary>
public sealed class FileContextProvider : IUploadContextProvider
{
    public string Accept { get; } = string.Join(',', DocumentTextExtractor.SupportedExtensions);

    public async Task<FetchOutcome> ReadAsync(string fileName, Stream content, long maxBytes, int maxChars, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(fileName);
        ArgumentNullException.ThrowIfNull(content);
        try
        {
            var extracted = await DocumentTextExtractor
                .ExtractAsync(fileName, content, new DocumentLimits(maxBytes, maxChars), cancellationToken).ConfigureAwait(false);
            return string.IsNullOrWhiteSpace(extracted.Text)
                ? FetchOutcome.Failed(T.Format("Kvasir found no text in {0}. A scanned document has pictures of text, which Kvasir can't read.", fileName))
                : new FetchOutcome([new FetchedDocument(fileName, fileName, extracted.Text, extracted.Truncated)]);
        }
        catch (IntegrationException ex)
        {
            return FetchOutcome.Failed(ex.Message);
        }
    }
}
