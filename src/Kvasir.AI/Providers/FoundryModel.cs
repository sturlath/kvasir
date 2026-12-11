using System.Net;
using System.Text;
using Anthropic.Exceptions;
using Anthropic.Foundry;
using Anthropic.Models.Messages;
using Azure.Identity;
using Kvasir.AI.Models;
using Kvasir.Core.Settings;

namespace Kvasir.AI.Providers;

/// <summary>
/// Claude on Azure AI Foundry through Anthropic.Foundry, signed in with the user's own Azure CLI
/// login ('az login'). One Messages API call per turn with the whole transcript and no tools, so
/// the model can only return text.
/// </summary>
public sealed class FoundryModel(string resource, string deployment, string? tenantId, TimeSpan timeout, Azure.Core.TokenCredential? credential = null) : IKvasirModel
{
    public ProviderKind Kind => ProviderKind.Foundry;

    public string DisplayName => $"Azure AI Foundry ({deployment})";

    public string Resource { get; } = resource;

    public string? TenantId { get; } = tenantId;

    public TimeSpan Timeout { get; } = timeout;

    public static FoundryModel FromSettings(KvasirSettings settings, TimeSpan timeout)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (string.IsNullOrWhiteSpace(settings.FoundryResource) || string.IsNullOrWhiteSpace(settings.FoundryDeployment))
        {
            throw new KvasirModelException(ModelFailure.NotConfigured, "Azure AI Foundry needs a resource name and a deployment name.");
        }

        return new FoundryModel(settings.FoundryResource, settings.FoundryDeployment, settings.FoundryTenantId, timeout);
    }

    public async Task<ModelReply> CompleteAsync(ModelRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(Timeout);

        Message message;
        try
        {
            // Locally the user's own 'az login'; hosted, the identity the app was given.
            var tokens = credential ?? new AzureCliCredential(BuildCredentialOptions(TenantId));
            using var client = new AnthropicFoundryClient(new AnthropicFoundryIdentityTokenCredentials(tokens, Resource))
            {
                Timeout = Timeout,
            };
            message = await client.Messages.Create(BuildParams(deployment, request), timeoutCts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is AnthropicException or AuthenticationFailedException or HttpRequestException
                                       or OperationCanceledException or TimeoutException or ArgumentException)
        {
            throw Classify(ex, Resource, deployment, Timeout);
        }

        return ToReply(message);
    }

    internal static AzureCliCredentialOptions BuildCredentialOptions(string? tenantId) => new()
    {
        TenantId = string.IsNullOrWhiteSpace(tenantId) ? null : tenantId.Trim(),
    };

    /// <summary>The whole transcript as Messages API turns. No tools are offered.</summary>
    internal static MessageCreateParams BuildParams(string deployment, ModelRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return new MessageCreateParams
        {
            Model = deployment,
            MaxTokens = request.MaxOutputTokens,
            System = request.SystemPrompt,
            Messages = [.. request.Turns.Select(ToMessage)],
        };
    }

    internal static ModelReply ToReply(Message message)
    {
        ArgumentNullException.ThrowIfNull(message);

        var text = new StringBuilder();
        foreach (var block in message.Content)
        {
            if (block.TryPickText(out var textBlock))
            {
                text.Append(textBlock.Text);
            }
        }

        if (string.Equals(message.StopReason?.Raw(), "refusal", StringComparison.Ordinal))
        {
            throw new KvasirModelException(ModelFailure.Refused, "The model declined to answer. Try rephrasing your last answer.");
        }

        if (string.IsNullOrWhiteSpace(text.ToString()))
        {
            throw new KvasirModelException(ModelFailure.Failed, "Azure AI Foundry sent an empty reply.");
        }

        return message.Usage is { } usage
            ? new ModelReply(text.ToString(), Clamp(usage.InputTokens), Clamp(usage.OutputTokens))
            : new ModelReply(text.ToString());
    }

    /// <summary>Turns a Foundry, Azure sign-in or network failure into something the Setup screen can explain.</summary>
    internal static KvasirModelException Classify(Exception ex, string resource, string deployment, TimeSpan timeout)
    {
        ArgumentNullException.ThrowIfNull(ex);
        for (var e = ex; e is not null; e = e.InnerException)
        {
            switch (e)
            {
                case CredentialUnavailableException when e.Message.Contains("not installed", StringComparison.OrdinalIgnoreCase):
                    return new KvasirModelException(ModelFailure.NotInstalled,
                        "The Azure CLI isn't installed. Install it, run 'az login', then check again.", ex);
                case AuthenticationFailedException:
                    return NotSignedIn(resource, ex);
                case AnthropicApiException api:
                    return FromStatus(api.StatusCode, resource, deployment, timeout, ex);
                case TimeoutException or OperationCanceledException:
                    return TimedOut(timeout, ex);
                case HttpRequestException { HttpRequestError: HttpRequestError.NameResolutionError }:
                    return new KvasirModelException(ModelFailure.NotConfigured,
                        $"Kvasir couldn't find the Azure AI Foundry resource '{resource}'. Check the resource name in Settings and your network.", ex);
                case ArgumentException when e.Message.Contains("tenant", StringComparison.OrdinalIgnoreCase):
                    return new KvasirModelException(ModelFailure.NotConfigured,
                        "The tenant ID in Settings isn't valid. Fix it or leave it empty.", ex);
            }
        }

        return new KvasirModelException(ModelFailure.Failed, $"Azure AI Foundry failed: {Shorten(ex.Message)}", ex);
    }

    internal static KvasirModelException FromStatus(HttpStatusCode status, string resource, string deployment, TimeSpan timeout, Exception? inner = null) =>
        status switch
        {
            HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => NotSignedIn(resource, inner),
            HttpStatusCode.NotFound => new KvasirModelException(ModelFailure.NotConfigured,
                $"Azure AI Foundry has no deployment called '{deployment}' on '{resource}'. Check both names in Settings.", inner),
            HttpStatusCode.RequestTimeout or HttpStatusCode.GatewayTimeout => TimedOut(timeout, inner),
            HttpStatusCode.TooManyRequests => new KvasirModelException(ModelFailure.Failed,
                "Azure AI Foundry is limiting requests right now. Wait a minute and try again.", inner),
            >= HttpStatusCode.InternalServerError => new KvasirModelException(ModelFailure.Failed,
                $"Azure AI Foundry had a problem on its side (status {(int)status}). Try again in a minute.", inner),
            _ => new KvasirModelException(ModelFailure.Failed,
                $"Azure AI Foundry rejected the request (status {(int)status}): {Shorten(inner?.Message ?? "no details")}", inner),
        };

    private static MessageParam ToMessage(ModelTurn turn) =>
        turn.Role == ModelRole.User ? new UserMessageParam(turn.Text) : new AssistantMessageParam(turn.Text);

    private static KvasirModelException NotSignedIn(string resource, Exception? inner) =>
        new(ModelFailure.NotSignedIn,
            $"Azure AI Foundry didn't accept your sign-in. Run 'az login' in a terminal, and check that your account has the " +
            $"'Foundry User' or 'Cognitive Services User' role on '{resource}'.", inner);

    private static KvasirModelException TimedOut(TimeSpan timeout, Exception? inner) =>
        new(ModelFailure.Timeout, $"Azure AI Foundry didn't answer within {timeout.TotalSeconds:0} seconds.", inner);

    private static int Clamp(long value) => (int)Math.Clamp(value, 0, int.MaxValue);

    private static string Shorten(string text)
    {
        var trimmed = text.Trim();
        return trimmed.Length > 300 ? trimmed[..300] + "…" : trimmed;
    }
}
