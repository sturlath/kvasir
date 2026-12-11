using FakeItEasy;
using Kvasir.AI.Challenge;
using Kvasir.AI.Gaps;
using Kvasir.AI.Interview;
using Kvasir.AI.Models;
using Kvasir.Core.Brief;
using Kvasir.Core.Context;
using Kvasir.Core.Knowledge;
using Kvasir.Core.Model;
using Kvasir.Core.Publish;
using Kvasir.Core.Settings;
using Kvasir.Core.Storage;
using Kvasir.Integrations;
using Kvasir.Integrations.Web;
using Kvasir.TestSupport;
using Kvasir.Web.Hosting;
using Kvasir.Web.Modules;
using Kvasir.Web.Modules.Aha;
using Kvasir.Web.Modules.AzureDevOps;
using Kvasir.Web.Modules.Confluence;
using Kvasir.Web.Modules.Egm;
using Kvasir.Web.Modules.GitHub;
using Kvasir.Web.Modules.GitLab;
using Kvasir.Web.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kvasir.Web.Tests.Support;

/// <summary>
/// The web services wired as the app wires them, over a fake AI model, fake tool clients, real
/// feature and source stores in a temp folder and the real prompt files next to the test binaries.
/// No tool is connected until a test says so with <see cref="ConnectAha"/> or <see cref="ConnectConfluence"/>.
/// </summary>
internal sealed class KvasirHarness : IDisposable
{
    public const string QuestionOnlyReply = """{"question":"Who uses it?","suggestions":[]}""";
    public const string ParentId = "4242";
    public const string SpaceId = "9001";
    public const string AhaKey = "test-aha-key";
    public const string ConfluenceToken = "test-confluence-token";
    public const string AdoToken = "test-ado-token";
    public const string GitHubToken = "test-github-token";
    public const string GitLabToken = "test-gitlab-token";

    public static readonly DateTimeOffset Start = new(2026, 11, 10, 9, 0, 0, TimeSpan.Zero);
    public static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    /// <summary>The brief files the app knows, as the Local mode's store gets them.</summary>
    public static IReadOnlyList<IBriefFile> BriefFiles { get; } = [new PlanningPageFile(), new DeveloperPlanFile(), new AhaFeatureFile(), new EgmConceptBriefFile()];

    private readonly FolderFeatureStore _folderStore;
    private readonly List<FeatureWorkspace> _workspaces = [];

    public KvasirHarness(Func<IFeatureStore, IFeatureStore>? decorateStore = null)
    {
        Root = Path.Combine(Path.GetTempPath(), "kvasir-web-tests", Guid.NewGuid().ToString("N"));
        FeaturesFolder = Path.Combine(Root, "features");
        // A user who already went through the first-start setup, so the Features page shows at once.
        Settings = new InMemorySettingsStore(new KvasirSettings { Welcomed = true });
        _folderStore = new FolderFeatureStore(FeaturesFolder, Clock, BriefFiles, () => Settings.Current);
        Store = decorateStore?.Invoke(_folderStore) ?? _folderStore;
        Sources = new FolderContextSourceStore(Path.Combine(Root, "sources"), Clock);
        Content = new ContentLibrary(AppContext.BaseDirectory);
        Editor = new BriefEditor(Clock);

        A.CallTo(() => Providers.CurrentAsync(A<CancellationToken>._)).Returns(Model);

        Secrets = TestSecrets.Fake();
        AhaConnection = new AhaConnection(Settings, Secrets);
        ConfluenceConnection = new ConfluenceConnection(Settings, Secrets);
        A.CallTo(() => Confluence.GetContainerAsync(A<ConfluenceCredential>._, ParentId, A<CancellationToken>._))
            .Returns(new ConfluenceContainer(ParentId, "Plans 2027", SpaceId, IsFolder: true));

        Contexts = new FeatureContextLoader(Sources);
        Engine = new InterviewEngine(Providers, Store, Sources, Contexts, Content, Editor, Clock);
        Gaps = new GapsEngine(Providers, Store, Contexts, Content, Editor, Engine, Clock);
        Challenge = new ChallengeEngine(Providers, Store, Contexts, Content, Engine, Clock);
        Pictures = new ConfluencePictures(Confluence, ConfluenceConnection, Store);
        Publisher = new ConfluencePublisher(Confluence, ConfluenceConnection, Settings, User, Store, Clock, Pictures);
        Updater = new ConfluencePageUpdater(Confluence, ConfluenceConnection, Settings, User, Store, Clock, Pictures);
        Starter = new FeatureStarter(Store, NewSourceService(), Contexts);
        Importer = new IdeaImporter(Store, Starter, Editor, Clock);
        AhaImport = new AhaImport(Aha, AhaConnection);
        AdoConnection = new AdoConnection(Settings, Secrets);
        AdoImport = new AdoImport(Ado, AdoConnection);
    }

    public string Root { get; }

    /// <summary>The one user of the tests, as a local run has one.</summary>
    public IUserContext User { get; } = new LocalUserContext();

    public ConfluencePictures Pictures { get; }

    public ConfluencePageUpdater Updater { get; }

    public string FeaturesFolder { get; }

    public ManualClock Clock { get; } = new(Start);

    public IKvasirModel Model { get; } = A.Fake<IKvasirModel>();

    public IModelProviderFactory Providers { get; } = A.Fake<IModelProviderFactory>();

    public IConfluenceClient Confluence { get; } = A.Fake<IConfluenceClient>();

    public InMemorySettingsStore Settings { get; }

    public IUserSecrets Secrets { get; }

    public AhaConnection AhaConnection { get; }

    public ConfluenceConnection ConfluenceConnection { get; }

    public IAhaClient Aha { get; } = A.Fake<IAhaClient>();

    public AhaImport AhaImport { get; }

    public IAdoClient Ado { get; } = A.Fake<IAdoClient>();

    public AdoConnection AdoConnection { get; }

    public AdoImport AdoImport { get; }

    public IGitHubClient GitHub { get; } = A.Fake<IGitHubClient>();
    public IGitLabClient GitLab { get; } = A.Fake<IGitLabClient>();

    /// <summary>The reader of public web pages. It reads nothing until a test says what a page holds.</summary>
    public IWebPageClient Web { get; } = A.Fake<IWebPageClient>();

    public IdeaImporter Importer { get; }

    public FeatureStarter Starter { get; }

    public FeatureContextLoader Contexts { get; }

    /// <summary>The store the services use: the folder store, or what the test wrapped around it.</summary>
    public IFeatureStore Store { get; }

    public FolderContextSourceStore Sources { get; }

    public ContentLibrary Content { get; }

    public BriefEditor Editor { get; }

    public InterviewEngine Engine { get; }

    public GapsEngine Gaps { get; }

    public ChallengeEngine Challenge { get; }

    public ConfluencePublisher Publisher { get; }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>The user saved an Aha account name and, unless <paramref name="withKey"/> is false, an API key.</summary>
    public KvasirHarness ConnectAha(bool withKey = true)
    {
        Settings.Current.Set(AhaSettings.SiteKey, "acme");
        TestSecrets.Set(Secrets, AhaSettings.ApiKeySecret, new SecretRead(withKey ? AhaKey : null));
        return this;
    }

    /// <summary>The user saved a Confluence site, an email, a token and where pages go.</summary>
    public KvasirHarness ConnectConfluence()
    {
        Settings.Current.Set(ConfluenceSettings.SiteKey, "acme");
        Settings.Current.Set(ConfluenceSettings.EmailKey, "requester@example.com");
        Settings.Current.Set(ConfluenceSettings.ParentKey, $"https://acme.atlassian.net/wiki/spaces/PLAN/folder/{ParentId}");
        TestSecrets.Set(Secrets, ConfluenceSettings.ApiTokenSecret, new SecretRead(ConfluenceToken));
        return this;
    }

    /// <summary>The user saved an Azure DevOps organisation and, unless <paramref name="withToken"/> is false, a token.</summary>
    public KvasirHarness ConnectAdo(bool withToken = true)
    {
        Settings.Current.Set(AdoSettings.OrganizationKey, "acme");
        TestSecrets.Set(Secrets, AdoSettings.TokenSecret, new SecretRead(withToken ? AdoToken : null));
        return this;
    }

    /// <summary>The user saved a GitHub token in this browser.</summary>
    public KvasirHarness ConnectGitHub()
    {
        TestSecrets.Set(Secrets, GitHubSettings.TokenSecret, new SecretRead(GitHubToken));
        return this;
    }

    /// <summary>The user saved a GitLab token in this browser.</summary>
    public KvasirHarness ConnectGitLab()
    {
        TestSecrets.Set(Secrets, GitLabSettings.TokenSecret, new SecretRead(GitLabToken));
        return this;
    }

    /// <summary>
    /// Registers the modules the way the app does, over this harness's stores, secrets and fake
    /// tool clients, so a page under test finds the same destinations, imports and connections.
    /// </summary>
    /// <param name="services">The services of the page under test.</param>
    /// <param name="configuration">Says which modules are off; without it every module is offered.</param>
    public void UseModules(IServiceCollection services, Microsoft.Extensions.Configuration.IConfiguration? configuration = null)
    {
        services.AddSingleton<IUserSettingsStore>(Settings);
        services.AddSingleton(Secrets);
        services.AddSingleton(Store);
        services.AddSingleton(Editor);
        services.AddSingleton<TimeProvider>(Clock);
        services.AddSingleton<IContextSourceStore>(Sources);
        services.AddScoped<IUploadContextProvider, FileContextProvider>();
        services.AddScoped<ContextSourceService>();
        services.AddScoped<FeatureContextLoader>();
        services.AddScoped<FeatureStarter>();
        services.AddScoped<SettingsChanged>();
        services.AddScoped<IExportDestination, DownloadDestination>();
        services.AddSingleton<IBriefFile, BriefFile>();
        services.AddSingleton<IBriefFile, PlanningPageFile>();
        services.AddSingleton<IBriefFile, DeveloperPlanFile>();
        services.AddScoped<IdeaImporter>();
        services.AddScoped<ReceivedImporter>();
        services.AddSingleton<IUserContext>(new LocalUserContext());
        services.AddKvasirModules(configuration);
        services.AddWebPages(configuration);

        // The fakes are registered last, so they are the clients every module gets.
        services.AddSingleton(Aha);
        services.AddSingleton(Confluence);
        services.AddSingleton(Ado);
        services.AddSingleton(GitHub);
        services.AddSingleton(GitLab);
        services.AddSingleton(Web);
    }

    /// <summary>The service behind the Context part of Settings, with the Confluence module's links and the built-in file reader.</summary>
    public ContextSourceService NewSourceService() =>
        new(Sources, [new ConfluenceContextProvider(Confluence, ConfluenceConnection, Settings)], new FileContextProvider(), Clock);

    public FeatureWorkspace NewWorkspace()
    {
        var workspace = new FeatureWorkspace(Store, Engine, Gaps, Challenge, Contexts, Editor, NullLogger<FeatureWorkspace>.Instance);
        _workspaces.Add(workspace);
        return workspace;
    }

    /// <summary>Creates a feature in the store; <paramref name="setup"/> changes it before it is saved.</summary>
    public async Task<FeatureSession> NewFeatureAsync(string title = "Piece data in registration", Action<FeatureSession>? setup = null)
    {
        var session = await _folderStore.CreateAsync(title, null, Ct);
        if (setup is not null)
        {
            setup(session);
            await _folderStore.SaveAsync(session, Ct);
        }

        return session;
    }

    /// <summary>The made-up sample notes as a reference-notes source of this user, read on every turn.</summary>
    public Task<ContextSource> AddNotesAsync(bool useForNewFeatures = false) => AddNotesCoreAsync(useForNewFeatures);

    private async Task<ContextSource> AddNotesCoreAsync(bool useForNewFeatures)
    {
        var source = await SampleNotes.AddAsync(Sources, Clock.GetUtcNow(), Ct);
        if (useForNewFeatures)
        {
            source.UseForNewFeatures = true;
            await Sources.SaveAsync(source, Ct);
        }

        return source;
    }

    /// <summary>What is on disk for a feature right now, read past any wrapper.</summary>
    public async Task<FeatureSession> StoredAsync(string slug) =>
        await _folderStore.LoadAsync(slug, Ct) ?? throw new InvalidOperationException($"Feature '{slug}' is not in the store.");

    public string BriefOnDisk(string slug) => File.ReadAllText(Path.Combine(FeaturesFolder, slug, FolderFeatureStore.BriefFileName));

    /// <summary>Adds a line the AI suggested from a requester answer. It stays unconfirmed.</summary>
    public BriefItem Suggest(FeatureSession session, BriefSection section, string text)
    {
        var answer = new Answer
        {
            Id = session.NextAnswerId(),
            Kind = AnswerKind.Answer,
            Text = "The requester's own words.",
            Stage = session.Stage,
            At = Clock.GetUtcNow(),
            InPlan = Sections.IsPlan(section),
        };
        session.Answers.Add(answer);
        return Editor.AddSuggestion(session, section, null, text, [answer.Id]);
    }

    /// <summary>Adds a line the requester wrote, which confirms it.</summary>
    public BriefItem Confirm(FeatureSession session, BriefSection section, string text) =>
        Editor.AddByRequester(session, section, null, text);

    /// <summary>The model answers each call with the next text.</summary>
    public void ModelReplies(params string[] texts)
    {
        var queue = new Queue<string>(texts);
        A.CallTo(() => Model.CompleteAsync(A<ModelRequest>._, A<CancellationToken>._))
            .ReturnsLazily((ModelRequest _, CancellationToken _) => Task.FromResult(new ModelReply(queue.Dequeue())));
    }

    /// <summary>The model's next call doesn't return until the test says so.</summary>
    /// <param name="honoursCancellation">False for a provider that ignores cancellation and answers late anyway.</param>
    public BlockedModelCall BlockModel(bool honoursCancellation)
    {
        var call = new BlockedModelCall();
        A.CallTo(() => Model.CompleteAsync(A<ModelRequest>._, A<CancellationToken>._))
            .ReturnsLazily((ModelRequest _, CancellationToken token) => call.RunAsync(honoursCancellation, token));
        return call;
    }

    public static string SuggestionReply(string text, string answerId = "A1") =>
        $$"""
          {"say":"Thanks.","question":"When did it last happen?","topic":"problem",
           "suggestions":[{"section":"problem","text":"{{text}}","sources":["{{answerId}}"]}]}
          """;

    public void Dispose()
    {
        foreach (var workspace in _workspaces)
        {
            workspace.Dispose();
        }

        _folderStore.Dispose();
        try
        {
            if (Directory.Exists(Root))
            {
                Directory.Delete(Root, recursive: true);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A temp folder left behind is not worth failing a test for.
        }
    }
}

/// <summary>One model call that the test holds open.</summary>
internal sealed class BlockedModelCall
{
    /// <summary>Completes when the model was called.</summary>
    public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Completes when the token the model was given is cancelled.</summary>
    public TaskCompletionSource Cancelled { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Set by the test to let the model answer.</summary>
    public TaskCompletionSource<ModelReply> Reply { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>The token the model was called with.</summary>
    public CancellationToken Token { get; private set; }

    public int Calls { get; private set; }

    public async Task<ModelReply> RunAsync(bool honoursCancellation, CancellationToken token)
    {
        Calls++;
        Token = token;
        using var registration = token.Register(() => Cancelled.TrySetResult());
        Started.TrySetResult();
        return honoursCancellation ? await Reply.Task.WaitAsync(token) : await Reply.Task;
    }
}

internal static class TestSecrets
{
    /// <summary>A fake secret store that holds nothing until a test puts something in it.</summary>
    public static IUserSecrets Fake()
    {
        var secrets = A.Fake<IUserSecrets>();
        A.CallTo(() => secrets.GetAsync(A<string>._, A<CancellationToken>._)).Returns(new SecretRead(null));
        return secrets;
    }

    public static void Set(IUserSecrets secrets, string name, SecretRead read) =>
        A.CallTo(() => secrets.GetAsync(name, A<CancellationToken>._)).Returns(read);
}
