using FakeItEasy;
using Kvasir.AI.Challenge;
using Kvasir.AI.Gaps;
using Kvasir.AI.Interview;
using Kvasir.AI.Models;
using Kvasir.Core.Brief;
using Kvasir.Core.Context;
using Kvasir.Core.Knowledge;
using Kvasir.Core.Model;
using Kvasir.Core.Settings;
using Kvasir.Core.Storage;
using Kvasir.TestSupport;

namespace Kvasir.AI.Tests;

/// <summary>
/// A model that answers from a script. It is safe to call from several readers at once, and it
/// keeps every request so a test can check what the model was shown.
/// </summary>
internal sealed class ScriptedModel : IKvasirModel
{
    private readonly Lock _gate = new();
    private readonly List<ModelRequest> _requests = [];
    private readonly Queue<string> _queue = new();

    public ProviderKind Kind => ProviderKind.ClaudeCode;

    public string DisplayName => "Scripted model";

    /// <summary>Answers a request. May throw <see cref="KvasirModelException"/> to act as a provider failure.</summary>
    public Func<ModelRequest, string>? Responder { get; set; }

    public IReadOnlyList<ModelRequest> Requests
    {
        get
        {
            lock (_gate)
            {
                return [.. _requests];
            }
        }
    }

    /// <summary>Queues replies for requests the <see cref="Responder"/> doesn't answer.</summary>
    public void Replies(params string[] texts)
    {
        lock (_gate)
        {
            foreach (var text in texts)
            {
                _queue.Enqueue(text);
            }
        }
    }

    public string NextQueued()
    {
        lock (_gate)
        {
            return _queue.Count > 0 ? _queue.Dequeue() : throw new InvalidOperationException("The test queued no more model replies.");
        }
    }

    public Task<ModelReply> CompleteAsync(ModelRequest request, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            _requests.Add(request);
            var text = Responder is { } responder ? responder(request) : NextQueued();
            return Task.FromResult(new ModelReply(text));
        }
    }

    public static KvasirModelException Failure(string message = "The model timed out.") => new(ModelFailure.Timeout, message);
}

/// <summary>
/// The engines wired the way the app wires them: a real feature store and context source store in
/// a temp folder, the real prompt files, the made-up sample notes as the user's reference notes,
/// and a scripted model.
/// </summary>
internal sealed class EngineHarness : IDisposable
{
    private ContextSource? _notes;

    public EngineHarness()
    {
        Root = Path.Combine(Path.GetTempPath(), "kvasir-ai-tests", Guid.NewGuid().ToString("N"));
        Store = new FolderFeatureStore(Path.Combine(Root, "features"), TimeProvider.System);
        Sources = new FolderContextSourceStore(Path.Combine(Root, "sources"), TimeProvider.System);
        A.CallTo(() => Providers.CurrentAsync(A<CancellationToken>._)).Returns(Model);
        Contexts = new FeatureContextLoader(Sources);
        Interview = new InterviewEngine(Providers, Store, Sources, Contexts, Content, Editor, TimeProvider.System);
        Gaps = new GapsEngine(Providers, Store, Contexts, Content, Editor, Interview, TimeProvider.System);
        Challenge = new ChallengeEngine(Providers, Store, Contexts, Content, Interview, TimeProvider.System);
    }

    public string Root { get; }

    public ScriptedModel Model { get; } = new();

    public IModelProviderFactory Providers { get; } = A.Fake<IModelProviderFactory>();

    public FolderFeatureStore Store { get; }

    public FolderContextSourceStore Sources { get; }

    public FeatureContextLoader Contexts { get; }

    public ContentLibrary Content { get; } = new(AppContext.BaseDirectory);

    public BriefEditor Editor { get; } = new(TimeProvider.System);

    public InterviewEngine Interview { get; }

    public GapsEngine Gaps { get; }

    public ChallengeEngine Challenge { get; }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        Store.Dispose();
        if (Directory.Exists(Root))
        {
            Directory.Delete(Root, recursive: true);
        }
    }

    /// <summary>The sample notes as a reference-notes source of this user, read on every turn. Added on first use.</summary>
    public async Task<ContextSource> NotesAsync() =>
        _notes ??= await SampleNotes.AddAsync(Sources, TimeProvider.System.GetUtcNow(), Ct);

    /// <summary>What a run on the feature would have to go on right now.</summary>
    public Task<FeatureContext> ContextAsync(FeatureSession session) => Contexts.LoadAsync(session, Ct);

    /// <summary>
    /// A stored feature with the fixed opening, as after "New feature". It uses the sample notes
    /// unless <paramref name="withNotes"/> is false.
    /// </summary>
    public async Task<FeatureSession> NewSessionAsync(string title = "Piece data", bool withNotes = true)
    {
        var session = await Store.CreateAsync(title, null, Ct);
        if (withNotes)
        {
            session.ContextSourceIds.Add((await NotesAsync()).Id);
        }

        await Interview.StartAsync(session, Ct);
        return session;
    }

    /// <summary>
    /// A stored feature at DOR 1 with a solution direction, so only the acceptance criteria stand
    /// between it and DOR 2. Every line is one the requester wrote.
    /// </summary>
    public async Task<FeatureSession> BriefedSessionAsync(bool withNotes = true)
    {
        var session = await NewSessionAsync(withNotes: withNotes);
        Confirm(session, BriefSection.Hypothesis, "We believe piece weights per batch will cut re-keying. We will know when the paper forms are gone.");
        Confirm(session, BriefSection.ProblemAndContext, "Operators re-key piece weights from paper.");
        Editor.AddByRequester(session, BriefSection.Header, HeaderField.RequestedBy, "Quality manager");
        Confirm(session, BriefSection.SolutionDirection, "None given.");
        await Store.SaveAsync(session, Ct);
        return session;
    }

    public BriefItem Confirm(FeatureSession session, BriefSection section, string text) =>
        Editor.AddByRequester(session, section, null, text);

    /// <summary>An AI suggestion resting on a requester answer; the requester has not accepted it.</summary>
    public BriefItem Suggest(FeatureSession session, BriefSection section, string text, string answerText = "Something the requester said in passing.")
    {
        var answer = new Answer { Id = session.NextAnswerId(), Kind = AnswerKind.Answer, Text = answerText, At = TimeProvider.System.GetUtcNow(), InPlan = Sections.IsPlan(section) };
        session.Answers.Add(answer);
        return Editor.AddSuggestion(session, section, null, text, [answer.Id]);
    }

    public Task<FeatureSession> StoredAsync(FeatureSession session) => StoredAsync(session.Slug);

    public async Task<FeatureSession> StoredAsync(string slug) =>
        await Store.LoadAsync(slug, Ct) ?? throw new InvalidOperationException($"Feature '{slug}' is not in the store.");

    /// <summary>What is on disk right now, read without awaiting (for use inside a model reply).</summary>
    public FeatureSession StoredNow(FeatureSession session) =>
        SessionJson.Deserialize(File.ReadAllText(Path.Combine(Root, "features", session.Slug, FolderFeatureStore.SessionFileName)));

    public Task<string> StoredBriefAsync(FeatureSession session) =>
        File.ReadAllTextAsync(Path.Combine(Root, "features", session.Slug, FolderFeatureStore.BriefFileName), Ct);

    /// <summary>The text of every line that would reach an output if the feature were published now.</summary>
    public static IReadOnlyList<string> ConfirmedTexts(FeatureSession session)
    {
        var brief = ConfirmedBrief.From(session);
        return [.. brief.Sections.Values.SelectMany(l => l).Select(l => l.Text), .. brief.Header.Values];
    }
}

internal static class ModelRequests
{
    /// <summary>Everything one request showed the model: the system prompt and every turn.</summary>
    public static string Everything(this ModelRequest request) =>
        request.SystemPrompt + "\n" + string.Join("\n", request.Turns.Select(t => t.Text));

    /// <summary>Roles must alternate, starting and ending with the user, or a provider refuses the call.</summary>
    public static bool Alternates(this ModelRequest request) => Alternates(request.Turns);

    public static bool Alternates(IReadOnlyList<ModelTurn> turns) =>
        turns.Count % 2 == 1
        && turns.Select((turn, index) => turn.Role == (index % 2 == 0 ? ModelRole.User : ModelRole.Assistant)).All(ok => ok);
}
