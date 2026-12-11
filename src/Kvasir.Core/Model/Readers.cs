namespace Kvasir.Core.Model;

/// <summary>The fresh readers of the Gaps stage. Keys match the file names in <c>prompts/lenses</c>.</summary>
public static class Lenses
{
    public const string Newcomer = "newcomer";
    public const string Tester = "tester";
    public const string Scope = "scope";
    public const string Measurement = "measurement";
    /// <summary>Reads the brief against the reference notes. Only runs for a feature that has notes it can cite.</summary>
    public const string PlatformExpert = "platform-expert";
    public const string PlainWords = "plain-words";

    public static IReadOnlyList<string> All { get; } = [Newcomer, Tester, Scope, Measurement, PlainWords, PlatformExpert];

    /// <summary>Reads the brief beside the design the developers gave back. Runs only on the requester's press.</summary>
    public const string Design = "developers-design";

    /// <summary>Reads the brief beside code documents the requester picked. Runs only on the requester's press.</summary>
    public const string Code = "code";

    /// <summary>
    /// The readers that also read something besides the brief, which the requester chose for that run.
    /// They are never part of a run of all readers.
    /// </summary>
    public static IReadOnlyList<string> OnRequest { get; } = [Design, Code];

    /// <summary>
    /// The key a stored reader goes by now. The reader of the notes had another name once, ending
    /// the same way; what it found is still shown under the name it has today.
    /// </summary>
    public static string Current(string storedKey)
    {
        ArgumentNullException.ThrowIfNull(storedKey);
        return storedKey.EndsWith("-expert", StringComparison.Ordinal) ? PlatformExpert : storedKey;
    }

    public static string Name(string key) => key switch
    {
        Newcomer => "Newcomer developer",
        Tester => "Tester",
        Scope => "Scope",
        Measurement => "Measurement",
        PlainWords => "Plain words",
        PlatformExpert => "Platform expert",
        Design => "Developers' design",
        Code => "Developer with the code",
        _ => key,
    };

    /// <summary>What the reader looks for, in one line, for the requester.</summary>
    public static string Blurb(string key) => key switch
    {
        Newcomer => "A developer who wasn't in the room: is the brief understandable on its own?",
        Tester => "Can each acceptance criterion be checked?",
        Scope => "Does it fit one release, and is it clear what is left out?",
        Measurement => "Would we notice if it worked?",
        PlainWords => "Would a developer know exactly what each line means, without guessing?",
        PlatformExpert => "Does it clash with, or repeat, what your reference notes say is already there?",
        Design => "Where does the developers' design do something the brief doesn't say, or say otherwise?",
        Code => "What in the code you picked does the brief need to say?",
        _ => "",
    };
}

/// <summary>The critics of the Challenge stage. Keys match the file names in <c>prompts/critics</c>.</summary>
public static class Critics
{
    public const string SkepticalDeveloper = "skeptical-developer";
    public const string Operator = "operator-on-the-floor";
    public const string Finance = "finance-roi";
    public const string Service = "service-support";
    public const string CustomersIt = "customers-it";
    public const string Inventor = "inventor";

    public static IReadOnlyList<string> All { get; } = [SkepticalDeveloper, Operator, Finance, Service, CustomersIt, Inventor];

    public static string Name(string key) => key switch
    {
        SkepticalDeveloper => "Skeptical developer",
        Operator => "Everyday user",
        Finance => "Finance / ROI",
        Service => "Service & support",
        CustomersIt => "Customer's IT",
        Inventor => "Inventor",
        _ => key,
    };

    public static string Blurb(string key) => key switch
    {
        SkepticalDeveloper => "Has seen vague requests before. Asks what exactly you want built.",
        Operator => "Uses it every working day. Asks what changes for them.",
        Finance => "Pays for it. Asks what it is worth and how you know.",
        Service => "Gets the phone calls. Asks what breaks and who fixes it.",
        CustomersIt => "Runs the customer's systems. Asks about security, data and upgrades.",
        Inventor => "Looks for a trade-off you accepted and asks whether it has to be made at all.",
        _ => "",
    };

    public static string OutcomeName(ChallengeOutcome outcome) => outcome switch
    {
        ChallengeOutcome.AcceptedConsequence => "Accepted consequence",
        ChallengeOutcome.OpenQuestion => "Open question",
        ChallengeOutcome.IdeaChanged => "Idea changed",
        _ => outcome.ToString(),
    };
}
