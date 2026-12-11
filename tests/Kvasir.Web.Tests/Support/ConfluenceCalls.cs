using FakeItEasy;
using FakeItEasy.Configuration;
using Kvasir.Integrations;

namespace Kvasir.Web.Tests.Support;

/// <summary>Short names for calls on a fake <see cref="IConfluenceClient"/>, whatever their arguments.</summary>
internal static class ConfluenceCalls
{
    public static IReturnValueArgumentValidationConfiguration<Task<ConfluencePage>> CreatePageCalls(this IConfluenceClient confluence) =>
        A.CallTo(() => confluence.CreatePageAsync(
            A<ConfluenceCredential>._, A<string>._, A<string>._, A<string>._, A<string>._, A<CancellationToken>._));

    public static IReturnValueArgumentValidationConfiguration<Task<IReadOnlyList<ConfluencePageRef>>> SearchCalls(this IConfluenceClient confluence) =>
        A.CallTo(() => confluence.SearchAsync(A<ConfluenceCredential>._, A<string>._, A<int>._, A<CancellationToken>._));

    public static IReturnValueArgumentValidationConfiguration<Task<ConfluencePage?>> GetPageCalls(this IConfluenceClient confluence) =>
        A.CallTo(() => confluence.GetPageAsync(A<ConfluenceCredential>._, A<string>._, A<CancellationToken>._));

    public static IReturnValueArgumentValidationConfiguration<Task> AddLabelCalls(this IConfluenceClient confluence) =>
        A.CallTo(() => confluence.AddLabelAsync(A<ConfluenceCredential>._, A<string>._, A<string>._, A<CancellationToken>._));

    public static Uri PageUrl(string id) => new($"https://acme.atlassian.net/wiki/spaces/PLAN/pages/{id}");

    public static IReturnValueArgumentValidationConfiguration<Task<ConfluencePage>> UpdatePageCalls(this IConfluenceClient confluence) =>
        A.CallTo(() => confluence.UpdatePageAsync(
            A<ConfluenceCredential>._, A<string>._, A<string>._, A<string>._, A<int>._, A<string?>._, A<CancellationToken>._));

    /// <summary>A page people see, as Confluence returns one.</summary>
    public static ConfluencePage Page(string id, string title, string? storageBody, int version = 1) =>
        new(id, title, KvasirHarness.SpaceId, KvasirHarness.ParentId, version, storageBody, PageUrl(id)) { Status = "current" };
}

/// <summary>What the Confluence tab does with the open feature, for tests that press its button without the page.</summary>
internal static class ConfluenceSends
{
    public static Task PublishAsync(this Kvasir.Web.Services.FeatureWorkspace workspace, Kvasir.Web.Modules.Confluence.ConfluencePublisher publisher) =>
        workspace.SendAsync(
            Kvasir.Web.Modules.Confluence.ConfluenceConnection.ModuleId,
            "creating the Confluence page",
            (session, cancellationToken) => publisher.PublishAsync(session, cancellationToken));

    public static Kvasir.Web.Modules.PublishResult? LastPublish(this Kvasir.Web.Services.FeatureWorkspace workspace) =>
        workspace.LastSend(Kvasir.Web.Modules.Confluence.ConfluenceConnection.ModuleId);
}
