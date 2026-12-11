using System.Collections.Frozen;
using System.Globalization;
using System.Reflection;
using System.Text.Json;

namespace Kvasir.Core.Text;

/// <summary>The languages Kvasir has its own texts in. English is the one the code is written in.</summary>
public enum Language
{
    English,
    Icelandic,
}

/// <summary>
/// Kvasir's own texts in one language. The English text is the key: <c>t["Open questions"]</c>
/// gives the Icelandic text when there is one and the English text otherwise, so English needs no
/// file and a text that was not translated still reads. A key is always a literal on one line,
/// which is what lets a test hold that every text in the source has a translation.
/// </summary>
/// <remarks>
/// Two things follow a language: the screens follow the one the person chose for the app, and a
/// brief and every file made from it follow the brief's own (<see cref="For(string?)"/>). Neither
/// reads the thread's culture here; who asks says which language.
/// </remarks>
public sealed class Texts
{
    /// <summary>Between a text and the word that says which of two meanings it has.</summary>
    public const string ContextMark = "||";

    private static readonly Texts English = new(Language.English, FrozenDictionary<string, string>.Empty);
    private static readonly Lock Gate = new();
    private static readonly HashSet<Assembly> Loaded = [];
    private static Texts _icelandic = new(Language.Icelandic, FrozenDictionary<string, string>.Empty);

    private readonly FrozenDictionary<string, string> _entries;

    private Texts(Language language, FrozenDictionary<string, string> entries)
    {
        Language = language;
        _entries = entries;
    }

    static Texts() => Add(typeof(Texts).Assembly);

    public Language Language { get; }

    /// <summary>The two-letter code a file or a page keeps: "en" or "is".</summary>
    public string Code => CodeOf(Language);

    /// <summary>The text in this language, or the English text when there is none.</summary>
    public string this[string key]
    {
        get
        {
            ArgumentNullException.ThrowIfNull(key);
            return _entries.TryGetValue(key, out var text) ? text : key;
        }
    }

    public static Texts For(Language language) => language == Language.Icelandic ? _icelandic : English;

    /// <summary>The texts for a stored code. No code, or one Kvasir does not know, is English.</summary>
    public static Texts For(string? code) => For(LanguageOf(code));

    /// <summary>The texts for a screen culture such as "is" or "is-IS".</summary>
    public static Texts For(CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(culture);
        return For(LanguageOf(culture.TwoLetterISOLanguageName));
    }

    public static string CodeOf(Language language) => language == Language.Icelandic ? "is" : "en";

    public static Language LanguageOf(string? code) =>
        string.Equals(code, "is", StringComparison.OrdinalIgnoreCase) ? Language.Icelandic : Language.English;

    /// <summary>True for a code a feature may keep: "en" or "is", in small letters.</summary>
    public static bool IsCode(string? code) => code is "en" or "is";

    /// <summary>
    /// Reads the translations an assembly carries: every embedded file whose name ends in
    /// <c>.is.json</c>, each one object of English text to Icelandic text. Reading an assembly
    /// twice changes nothing.
    /// </summary>
    public static void Add(Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        lock (Gate)
        {
            if (!Loaded.Add(assembly))
            {
                return;
            }

            var all = new Dictionary<string, string>(_icelandic._entries, StringComparer.Ordinal);
            foreach (var (_, entries) in Files(assembly))
            {
                foreach (var (key, text) in entries)
                {
                    all.TryAdd(key, text);
                }
            }

            _icelandic = new Texts(Language.Icelandic, all.ToFrozenDictionary(StringComparer.Ordinal));
        }
    }

    /// <summary>The translation files of an assembly, by name. For the tests that check them.</summary>
    public static IReadOnlyList<(string File, IReadOnlyDictionary<string, string> Entries)> Files(Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        var files = new List<(string, IReadOnlyDictionary<string, string>)>();
        foreach (var name in assembly.GetManifestResourceNames().Where(n => n.EndsWith(".is.json", StringComparison.Ordinal)).Order(StringComparer.Ordinal))
        {
            using var stream = assembly.GetManifestResourceStream(name)!;
            var entries = JsonSerializer.Deserialize<Dictionary<string, string>>(stream)
                ?? throw new InvalidOperationException($"The translation file '{name}' is empty.");
            files.Add((name, entries));
        }

        return files;
    }

    /// <summary>The text with its values put in. Numbers and dates are written the same in every language.</summary>
    public string Format(string key, params object?[] values) =>
        string.Format(CultureInfo.InvariantCulture, this[key], values);

    /// <summary>
    /// A text that counts something: <paramref name="one"/> for one, <paramref name="many"/> for
    /// more. Both hold <c>{0}</c> for the number; further values follow from <c>{1}</c>.
    /// Icelandic uses the form for one whenever the number ends in 1, except when it ends in 11.
    /// </summary>
    public string Count(int number, string one, string many, params object?[] values)
    {
        var single = Language == Language.Icelandic
            ? Math.Abs(number) % 10 == 1 && Math.Abs(number) % 100 != 11
            : number == 1;
        return string.Format(CultureInfo.InvariantCulture, this[single ? one : many], [number, .. values]);
    }

    /// <summary>
    /// A text that needs another word in Icelandic depending on what it stands for, such as a
    /// button and a state that are the same word in English. Its translation is kept under the
    /// text and the context; English shows the text alone.
    /// </summary>
    public string In(string context, string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        return _entries.TryGetValue(key + ContextMark + context, out var text) ? text : key;
    }

    /// <summary>
    /// A text that was made somewhere else, such as a message a rule gave. It is shown in this
    /// language when it is one Kvasir has a translation for, and as it is otherwise.
    /// </summary>
    public string Message(string? message) => message is null ? string.Empty : this[message];
}
