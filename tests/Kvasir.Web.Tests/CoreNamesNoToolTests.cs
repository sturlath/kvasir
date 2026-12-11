using System.Text.RegularExpressions;
using Kvasir.Web.Modules;
using Shouldly;

namespace Kvasir.Web.Tests;

/// <summary>
/// Kvasir works without any outside tool. A tool is a module: it lives in its own folders and
/// plugs in through the module contracts. This test reads the source and fails when a file outside
/// a module names a tool, in code, text or a comment.
/// </summary>
public sealed class CoreNamesNoToolTests
{
    /// <summary>
    /// Each tool's words, by the name of its folders. They come from the module catalog, so a new
    /// module is covered by this test as soon as it is listed there.
    /// </summary>
    private static readonly Dictionary<string, Regex[]> Tools = ModuleCatalog.All.ToDictionary(
        module => module.Name,
        module => module.Words.Select(word => new Regex(word, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(5))).ToArray(),
        StringComparer.Ordinal);

    /// <summary>Folders that belong to a tool, and the two files that may list or keep a tool's name.</summary>
    private static readonly string[] AllowedFiles = ["ModuleCatalog.cs", "LegacyNames.cs"];

    /// <summary>
    /// Files outside a module that still name a tool. It is empty and stays empty: no file may be
    /// added. It is kept so the test below fails loudly if someone tries.
    /// </summary>
    private static readonly string[] Debt = [];

    private static readonly string[] Extensions = [".cs", ".razor", ".css", ".js", ".json"];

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

    /// <summary>Every source file, as a path from the repo root with forward slashes.</summary>
    private static List<string> SourceFiles(string root) =>
    [
        .. Directory.EnumerateFiles(Path.Combine(root, "src"), "*", SearchOption.AllDirectories)
            .Select(path => Path.GetRelativePath(root, path).Replace('\\', '/'))
            .Where(path => Extensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase))
            .Where(path => !path.Contains("/bin/", StringComparison.Ordinal) && !path.Contains("/obj/", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal),
    ];

    /// <summary>True for a file inside a folder named after a tool, or one of the two allowed files.</summary>
    private static bool BelongsToAModule(string path) =>
        AllowedFiles.Contains(Path.GetFileName(path), StringComparer.Ordinal)
        || path.Split('/').SkipLast(1).Any(folder => Tools.ContainsKey(folder));

    /// <summary>The first line of the file that names a tool, as "line N: text", or null.</summary>
    private static string? FirstToolLine(string root, string path)
    {
        var number = 0;
        foreach (var line in File.ReadLines(Path.Combine(root, path)))
        {
            number++;
            if (Tools.Values.Any(words => words.Any(word => word.IsMatch(line))))
            {
                return $"line {number}: {line.Trim()}";
            }
        }

        return null;
    }

    [Fact]
    public void No_file_outside_a_module_names_a_tool()
    {
        var root = RepoRoot();

        var offenders = SourceFiles(root)
            .Where(path => !BelongsToAModule(path) && !Debt.Contains(path, StringComparer.Ordinal))
            .Select(path => (Path: path, Line: FirstToolLine(root, path)))
            .Where(hit => hit.Line is not null)
            .Select(hit => $"{hit.Path} ({hit.Line})")
            .ToList();

        offenders.ShouldBeEmpty("a tool is named outside its module. Move the code into the module, or word it without the tool's name");
    }

    [Fact]
    public void The_list_of_files_still_to_clean_only_shrinks()
    {
        var root = RepoRoot();

        var cleaned = Debt
            .Where(path => !File.Exists(Path.Combine(root, path)) || FirstToolLine(root, path) is null)
            .ToList();

        cleaned.ShouldBeEmpty("these files no longer name a tool (or are gone). Take them off the Debt list");
        Debt.ShouldBeEmpty("every file outside a module is clean now; a new one that names a tool belongs in the module");
    }

    [Fact]
    public void The_scan_really_reads_the_source()
    {
        var files = SourceFiles(RepoRoot());

        files.ShouldContain("src/Kvasir.Core/Model/FeatureSession.cs");
        files.ShouldContain("src/Kvasir.Web/Components/Pages/Board.razor");
        files.ShouldContain("src/Kvasir.Web/wwwroot/app.css");
        files.ShouldNotContain(path => path.Contains("/obj/", StringComparison.Ordinal));
        files.Count.ShouldBeGreaterThan(80);
    }

    [Theory]
    [InlineData("public string? AhaKey { get; set; }")]
    [InlineData("IAhaClient client")]
    [InlineData("\"ahaSite\"")]
    [InlineData("header/aha-link")]
    [InlineData("name.aha.io")]
    [InlineData("Copy the text to Aha.")]
    [InlineData("ConfluencePublisher publisher")]
    [InlineData("an atlassian.net site")]
    public void A_tool_name_is_found_in_the_ways_code_writes_it(string line) =>
        Tools.Values.Any(words => words.Any(word => word.IsMatch(line))).ShouldBeTrue();

    [Theory]
    [InlineData("Captain Ahab")]
    [InlineData("the Sahara")]
    [InlineData("a hat")]
    public void An_ordinary_word_is_not_taken_for_a_tool(string line) =>
        Tools.Values.Any(words => words.Any(word => word.IsMatch(line))).ShouldBeFalse();

    [Fact]
    public void Every_module_has_folders_of_its_own_and_words_to_be_found_by()
    {
        var folders = SourceFiles(RepoRoot()).SelectMany(path => path.Split('/').SkipLast(1)).ToHashSet(StringComparer.Ordinal);

        ModuleCatalog.All.ShouldNotBeEmpty();
        ModuleCatalog.All.Select(module => module.Id).ShouldBeUnique();
        foreach (var module in ModuleCatalog.All)
        {
            folders.ShouldContain(module.Name, $"the module '{module.Id}' keeps its code in folders named {module.Name}");
            module.Words.ShouldNotBeEmpty();
            Tools[module.Name].ShouldContain(word => word.IsMatch(module.Name), $"a word of '{module.Id}' must find the tool's own name");
            module.Id.ShouldBe(module.Id.ToLowerInvariant());
        }
    }
}
