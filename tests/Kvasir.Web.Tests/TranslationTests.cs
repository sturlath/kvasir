using System.Reflection;
using System.Text.RegularExpressions;
using Kvasir.Core.Text;
using Shouldly;

namespace Kvasir.Web.Tests;

/// <summary>
/// Kvasir's Icelandic texts. English is the key, so a text with no entry still reads, in English.
/// These tests read the source and the translation files and fail when the two drift apart: a
/// text with no Icelandic, an entry nobody uses, one text translated two ways, or a value or a
/// tag lost in the translation.
/// </summary>
public sealed partial class TranslationTests
{
    private static readonly Assembly[] Assemblies =
    [
        typeof(Texts).Assembly,
        typeof(Kvasir.AI.Interview.InterviewEngine).Assembly,
        typeof(Kvasir.Integrations.IntegrationException).Assembly,
        typeof(Kvasir.Web.Text.Ui).Assembly,
    ];

    private const string Literal = "\"((?:[^\"\\\\\\n]|\\\\.)*)\"";
    private const string Name = "(?<![A-Za-z0-9_.])(?:t|T|Texts|texts|brief\\.Texts|Inner|language)";

    [GeneratedRegex(Name + "\\[" + Literal + "\\]")]
    private static partial Regex Lookup();

    [GeneratedRegex(Name + "\\.(?:Format|Markup)\\(\\s*" + Literal)]
    private static partial Regex Format();

    [GeneratedRegex(Name + "\\.(?:Count|MarkupCount)\\(\\s*[^,\"]+,\\s*" + Literal + ",\\s*" + Literal)]
    private static partial Regex Count();

    [GeneratedRegex(Name + "\\.In\\(" + Literal + ",\\s*" + Literal + "\\)")]
    private static partial Regex InContext();

    [GeneratedRegex("\"\\s*\\+\\s*\"")]
    private static partial Regex Joined();

    [GeneratedRegex(@"\{\d+(?::[^}]*)?\}|<[^>]+>")]
    private static partial Regex Marks();

    private static string RepoRoot()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, "Kvasir.slnx")))
            {
                return folder.FullName;
            }
        }

        throw new InvalidOperationException($"Kvasir.slnx was not found above '{AppContext.BaseDirectory}', so the source cannot be read.");
    }

    private static List<string> Files(string pattern) =>
    [
        .. Directory.EnumerateFiles(Path.Combine(RepoRoot(), "src"), pattern, SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal),
    ];

    private static string Source() => string.Join('\n', Files("*.cs").Concat(Files("*.razor")).Select(File.ReadAllText));

    private static string Unescape(string literal) => Regex.Unescape(literal);

    /// <summary>Every text key the code asks for, with the file it is in.</summary>
    private static Dictionary<string, string> KeysInCode()
    {
        var keys = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var file in Files("*.cs").Concat(Files("*.razor")))
        {
            var text = File.ReadAllText(file);
            void Add(string key) => keys.TryAdd(key, Path.GetFileName(file));
            foreach (Match m in Lookup().Matches(text))
            {
                Add(Unescape(m.Groups[1].Value));
            }

            foreach (Match m in Format().Matches(text))
            {
                Add(Unescape(m.Groups[1].Value));
            }

            foreach (Match m in Count().Matches(text))
            {
                Add(Unescape(m.Groups[1].Value));
                Add(Unescape(m.Groups[2].Value));
            }

            foreach (Match m in InContext().Matches(text))
            {
                Add(Unescape(m.Groups[2].Value) + Texts.ContextMark + Unescape(m.Groups[1].Value));
            }
        }

        return keys;
    }

    private static List<(string File, string Key, string Value)> Entries() =>
    [
        .. Assemblies.SelectMany(assembly => Texts.Files(assembly))
            .SelectMany(file => file.Entries.Select(entry => (file.File, entry.Key, entry.Value))),
    ];

    [Fact]
    public void Every_translation_file_in_the_source_is_built_into_its_assembly()
    {
        var onDisk = Files("*.is.json").Select(Path.GetFileName).Order(StringComparer.Ordinal).ToList();
        var built = Assemblies.SelectMany(assembly => Texts.Files(assembly)).Select(file => file.File).ToList();

        onDisk.Count.ShouldBeGreaterThan(50);
        built.Count.ShouldBe(onDisk.Count, "a translation file that is not embedded is never read");
        foreach (var name in onDisk)
        {
            built.ShouldContain(file => file.EndsWith("." + name, StringComparison.Ordinal), $"{name} is not in any assembly");
        }
    }

    [Fact]
    public void Every_text_the_code_asks_for_has_an_Icelandic_entry()
    {
        var entries = Entries().Select(entry => entry.Key).ToHashSet(StringComparer.Ordinal);
        var keys = KeysInCode();
        keys.Count.ShouldBeGreaterThan(500, "the search for keys found too few: has the way texts are asked for changed?");

        var missing = keys.Where(key => !entries.Contains(key.Key)).Select(key => $"{key.Value}: {key.Key}").ToList();
        missing.ShouldBeEmpty($"These texts have no Icelandic:\n{string.Join('\n', missing)}");
    }

    [Fact]
    public void Every_entry_is_for_a_text_the_code_holds()
    {
        // A const can be joined from literals over several lines; join them before looking.
        var source = Joined().Replace(Source(), "");
        var unused = Entries()
            .Select(entry => (entry.File, Text: entry.Key.Split(Texts.ContextMark)[0]))
            .Where(entry => !source.Contains(entry.Text, StringComparison.Ordinal)
                && !source.Contains(entry.Text.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal), StringComparison.Ordinal))
            .Select(entry => $"{entry.File}: {entry.Text}")
            .ToList();

        unused.ShouldBeEmpty($"No code holds these texts any more:\n{string.Join('\n', unused)}");
    }

    [Fact]
    public void A_text_has_one_translation_wherever_it_is_listed()
    {
        var twice = Entries()
            .GroupBy(entry => entry.Key, StringComparer.Ordinal)
            .Where(group => group.Select(entry => entry.Value).Distinct(StringComparer.Ordinal).Count() > 1)
            .Select(group => $"{group.Key}: {string.Join(" | ", group.Select(entry => $"{entry.Value} ({entry.File})"))}")
            .ToList();

        twice.ShouldBeEmpty($"These texts are translated in more than one way; the first file read would win:\n{string.Join('\n', twice)}");
    }

    [Fact]
    public void A_translation_keeps_every_value_and_every_tag_of_its_text()
    {
        static string MarksOf(string text) => string.Join(' ', Marks().Matches(text).Select(m => m.Value).Order(StringComparer.Ordinal));

        var lost = Entries()
            .Where(entry => MarksOf(entry.Key.Split(Texts.ContextMark)[0]) != MarksOf(entry.Value))
            .Select(entry => $"{entry.File}: {entry.Key} => {entry.Value}")
            .ToList();

        lost.ShouldBeEmpty($"These translations lost or gained a value or a tag:\n{string.Join('\n', lost)}");
    }

    [Fact]
    public void No_translation_is_empty_or_left_with_marks_of_a_draft()
    {
        var bad = Entries()
            .Where(entry => string.IsNullOrWhiteSpace(entry.Value) || entry.Value.Contains("TODO", StringComparison.Ordinal) || entry.Value.Contains('�'))
            .Select(entry => $"{entry.File}: {entry.Key}")
            .ToList();

        bad.ShouldBeEmpty();
    }
}
