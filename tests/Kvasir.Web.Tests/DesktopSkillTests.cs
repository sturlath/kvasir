using System.Text.RegularExpressions;
using Shouldly;

namespace Kvasir.Web.Tests;

/// <summary>
/// The Kvasir skill for the Claude app (<c>desktop-skill/</c>): a third wrapper around the same
/// prompts as the Claude Code and Copilot skills. What <c>desktop-skill/build.ps1</c> puts in the
/// zip must hold every file the skill and its prompts point at, and its front matter must be what
/// the Claude app accepts.
/// </summary>
public sealed partial class DesktopSkillTests
{
    private static readonly string Root = RepoRoot();

    private static string RepoRoot()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, "Kvasir.slnx")))
            {
                return folder.FullName;
            }
        }

        throw new InvalidOperationException($"Kvasir.slnx was not found above '{AppContext.BaseDirectory}'.");
    }

    private static string Read(string path) => File.ReadAllText(Path.Combine(Root, path));

    /// <summary>The files the build script puts in the zip, by the same rule, as paths from the repository root.</summary>
    private static List<string> Bundle()
    {
        string Relative(string full) => Path.GetRelativePath(Root, full).Replace('\\', '/');
        var files = new List<string> { "desktop-skill/SKILL.md", "docs/examples/notes/README.md" };
        files.AddRange(Directory.GetFiles(Path.Combine(Root, "prompts"), "*.md", SearchOption.AllDirectories)
            .Select(Relative)
            .Where(f => !f.StartsWith("prompts/app/", StringComparison.Ordinal) && f != "prompts/README.md"));
        files.AddRange(Directory.GetFiles(Path.Combine(Root, "templates"), "*.md", SearchOption.AllDirectories).Select(Relative));
        return files;
    }

    [Fact]
    public void The_build_script_takes_the_files_by_the_rule_this_test_checks()
    {
        var script = Read("desktop-skill/build.ps1");

        script.ShouldContain("$files = @('desktop-skill/SKILL.md', 'docs/examples/notes/README.md')");
        script.ShouldContain("$_ -notlike 'prompts/app/*' -and $_ -ne 'prompts/README.md'");
        script.ShouldContain("$folder = 'kvasir'", Case.Sensitive, "the folder in the zip has the skill's name");
    }

    [Fact]
    public void Every_file_the_skill_and_its_prompts_point_at_is_in_the_zip()
    {
        var bundle = Bundle();
        var missing = new List<string>();
        foreach (var file in bundle)
        {
            foreach (Match match in PathPattern().Matches(Read(file)))
            {
                var path = match.Value.TrimEnd('.');
                if (!bundle.Contains(path))
                {
                    missing.Add($"{file} points at {path}");
                }
            }
        }

        missing.ShouldBeEmpty();
        bundle.ShouldContain("prompts/m0/interview-session.md");
        bundle.ShouldContain("prompts/m0/challenge-session.md");
    }

    [Fact]
    public void The_front_matter_is_what_the_Claude_app_accepts()
    {
        var text = Read("desktop-skill/SKILL.md").ReplaceLineEndings("\n");
        text.ShouldStartWith("---\n");
        var front = text[4..text.IndexOf("\n---\n", 4, StringComparison.Ordinal)].Split('\n');
        var name = front.Single(l => l.StartsWith("name: ", StringComparison.Ordinal))["name: ".Length..];
        var description = front.Single(l => l.StartsWith("description: ", StringComparison.Ordinal))["description: ".Length..];

        name.ShouldBe("kvasir");
        NamePattern().IsMatch(name).ShouldBeTrue();
        name.ShouldNotContain("claude", Case.Insensitive);
        name.ShouldNotContain("anthropic", Case.Insensitive);
        description.Length.ShouldBeInRange(1, 200);
        description.ShouldNotContain("<");
    }

    [Fact]
    public void The_skill_follows_the_session_prompts_and_names_no_tool_of_another_app()
    {
        var skill = Read("desktop-skill/SKILL.md");

        skill.ShouldContain("read `prompts/m0/interview-session.md` and follow");
        skill.ShouldContain("read `prompts/m0/challenge-session.md` and follow it exactly");
        skill.ShouldNotContain("AskUserQuestion");
        skill.ShouldNotContain("ToolSearch");
        skill.ShouldNotContain("subagent_type");
    }

    [GeneratedRegex(@"\b(?:prompts|templates|docs)/[A-Za-z0-9_./-]+\.md")]
    private static partial Regex PathPattern();

    [GeneratedRegex("^[a-z0-9-]{1,64}$")]
    private static partial Regex NamePattern();
}
