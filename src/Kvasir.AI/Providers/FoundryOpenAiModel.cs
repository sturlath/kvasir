using System.ClientModel;
using System.Net;
using System.Text.RegularExpressions;
using Azure.AI.OpenAI;
using Azure.Core;
using Azure.Identity;
using Kvasir.AI.Models;
using Kvasir.Core.Settings;
using OpenAI.Chat;

namespace Kvasir.AI.Providers;

/// <summary>
/// A GPT model on Azure AI Foundry, through the Azure OpenAI chat API. One call per turn with the
/// whole transcript and no tools, so the model can only return text. The credential decides who
/// is calling: the user's own Azure CLI login locally, the app's own identity when hosted.
/// </summary>
public sealed partial class FoundryOpenAiModel(Uri endpoint, string deployment, TokenCredential credential, TimeSpan timeout) : IKvasirModel
{
    public ProviderKind Kind => ProviderKind.Foundry;

    public string DisplayName => $"Azure AI Foundry ({deployment})";

    public Uri Endpoint { get; } = endpoint;

    public TimeSpan Timeout { get; } = timeout;

    /// <summary>Local mode: the resource and deployment from Settings, signed in with 'az login'.</summary>
    public static FoundryOpenAiModel FromSettings(KvasirSettings settings, TimeSpan timeout)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (string.IsNullOrWhiteSpace(settings.FoundryResource) || string.IsNullOrWhiteSpace(settings.FoundryDeployment))
        {
            throw new KvasirModelException(ModelFailure.NotConfigured, "Azure AI Foundry needs a resource name and a deployment name.");
        }

        return new FoundryOpenAiModel(
            EndpointFor(settings.FoundryResource),
            settings.FoundryDeployment.Trim(),
            new AzureCliCredential(FoundryModel.BuildCredentialOptions(settings.FoundryTenantId)),
            timeout);
    }

    /// <summary>The address of a Foundry resource, built from its name only; a pasted link is not accepted.</summary>
    public static Uri EndpointFor(string resource)
    {
        var name = (resource ?? "").Trim().ToLowerInvariant();
        if (!ResourceNameRegex().IsMatch(name))
        {
            throw new KvasirModelException(ModelFailure.NotConfigured,
                "The Foundry resource name isn't valid. Enter only the name: the first part of the resource's address.");
        }

        return new Uri($"https://{name}.cognitiveservices.azure.com/");
    }

    public async Task<ModelReply> CompleteAsync(ModelRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(Timeout);

        ChatCompletion completion;
        try
        {
            var client = new AzureOpenAIClient(Endpoint, credential, new AzureOpenAIClientOptions { NetworkTimeout = Timeout });
            var chat = client.GetChatClient(deployment);
            ClientResult<ChatCompletion> result = await chat.CompleteChatAsync(BuildMessages(request), BuildOptions(request), timeoutCts.Token).ConfigureAwait(false);
            completion = result.Value;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is ClientResultException or AuthenticationFailedException or HttpRequestException
                                       or OperationCanceledException or TimeoutException or ArgumentException)
        {
            throw Classify(ex, Endpoint.Host, deployment, Timeout);
        }

        if (completion.FinishReason == ChatFinishReason.ContentFilter)
        {
            throw new KvasirModelException(ModelFailure.Refused, "The model declined to answer. Try rephrasing your last answer.");
        }

        var text = string.Concat(completion.Content.Where(p => p.Kind == ChatMessageContentPartKind.Text).Select(p => p.Text));
        if (string.IsNullOrWhiteSpace(text))
        {
            throw new KvasirModelException(ModelFailure.Failed,
                completion.FinishReason == ChatFinishReason.Length
                    ? "Azure AI Foundry ran out of room before it wrote a reply. Try again."
                    : "Azure AI Foundry sent an empty reply.");
        }

        return completion.Usage is { } usage
            ? new ModelReply(text, usage.InputTokenCount, usage.OutputTokenCount)
            : new ModelReply(text);
    }

    /// <summary>The whole transcript as chat messages. No tools are offered.</summary>
    internal static List<ChatMessage> BuildMessages(ModelRequest request)
    {
        var messages = new List<ChatMessage> { ChatMessage.CreateSystemMessage(request.SystemPrompt) };
        foreach (var turn in request.Turns)
        {
            messages.Add(turn.Role == ModelRole.User
                ? ChatMessage.CreateUserMessage(turn.Text)
                : ChatMessage.CreateAssistantMessage(turn.Text));
        }

        return messages;
    }

    /// <summary>
    /// No output cap and no temperature: the GPT deployments here are reasoning models, which count
    /// their thinking against a cap and reject a temperature. A JSON reply is enforced when asked for.
    /// </summary>
    internal static ChatCompletionOptions BuildOptions(ModelRequest request)
    {
        var options = new ChatCompletionOptions();
        if (request.JsonReply)
        {
            options.ResponseFormat = ChatResponseFormat.CreateJsonObjectFormat();
        }

        return options;
    }

    /// <summary>Turns a Foundry, Azure sign-in or network failure into something the Settings screen can explain.</summary>
    internal static KvasirModelException Classify(Exception ex, string resource, string deployment, TimeSpan timeout)
    {
        ArgumentNullException.ThrowIfNull(ex);
        for (var e = ex; e is not null; e = e.InnerException)
        {
            switch (e)
            {
                case CredentialUnavailableException:
                case AuthenticationFailedException:
                    return NotSignedIn(resource, ex);
                case ClientResultException { Status: 401 or 403 }:
                    return NotSignedIn(resource, ex);
                case ClientResultException { Status: 400 } bad when bad.Message.Contains("content", StringComparison.OrdinalIgnoreCase)
                                                                   && bad.Message.Contains("filter", StringComparison.OrdinalIgnoreCase):
                    return new KvasirModelException(ModelFailure.Refused, "The model declined to answer. Try rephrasing your last answer.", ex);
                case ClientResultException { Status: > 0 } api:
                    return FoundryModel.FromStatus((HttpStatusCode)api.Status, resource, deployment, timeout, ex);
                case TimeoutException or OperationCanceledException:
                    return new KvasirModelException(ModelFailure.Timeout, $"Azure AI Foundry didn't answer within {timeout.TotalSeconds:0} seconds.", ex);
                case HttpRequestException { HttpRequestError: HttpRequestError.NameResolutionError }:
                    return new KvasirModelException(ModelFailure.NotConfigured,
                        $"Kvasir couldn't find the Azure AI Foundry resource '{resource}'. Check the resource name and your network.", ex);
            }
        }

        var message = ex.Message.Trim();
        return new KvasirModelException(ModelFailure.Failed, $"Azure AI Foundry failed: {(message.Length > 300 ? message[..300] + "…" : message)}", ex);
    }

    private static KvasirModelException NotSignedIn(string resource, Exception? inner) =>
        new(ModelFailure.NotSignedIn,
            $"Azure AI Foundry didn't accept the sign-in. The account needs the 'Cognitive Services OpenAI User' role on '{resource}'. " +
            "On your own computer, run 'az login' in a terminal first.", inner);

    [GeneratedRegex(@"^[a-z0-9][a-z0-9-]{0,62}[a-z0-9]\z")]
    private static partial Regex ResourceNameRegex();
}
