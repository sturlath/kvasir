using System.Text.RegularExpressions;
using Kvasir.AI.Interview;
using Shouldly;

namespace Kvasir.AI.Tests;

/// <summary>
/// The idea, the interview and the brief name no destination tool. Aha belongs to the Export step
/// and to the optional import, so the prompts and templates read before export must not mention it.
/// </summary>
public sealed partial class PromptNeutralityTests
{
    private static readonly string[] SingleFiles =
    [
        "prompts/core-rules.md",
        "prompts/interviewer.md",
        "prompts/developer.md",
        "prompts/drafter.md",
        "prompts/app/turn-protocol.md",
        "prompts/app/plan-protocol.md",
        "prompts/m0/interview-session.md",
        "templates/brief.md",
        "templates/dor.md",
    ];

    private static readonly string[] Folders = ["prompts/lenses", "prompts/critics"];

    public static TheoryData<string> NeutralFiles()
    {
        var data = new TheoryData<string>();
        foreach (var file in SingleFiles)
        {
            data.Add(file);
        }

        foreach (var folder in Folders)
        {
            foreach (var path in Directory.EnumerateFiles(FullPath(folder), "*.md").Order(StringComparer.Ordinal))
            {
                data.Add($"{folder}/{Path.GetFileName(path)}");
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(NeutralFiles))]
    public void What_is_read_before_export_does_not_mention_Aha(string file)
    {
        var text = File.ReadAllText(FullPath(file));

        text.ShouldNotBeNullOrWhiteSpace($"{file} must exist and hold the prompt");
        var found = AhaWord().Matches(text).Select(m => LineOf(text, m.Index)).ToList();
        found.ShouldBeEmpty($"{file} names Aha");
    }

    [Fact]
    public void Every_reader_and_critic_prompt_is_checked()
    {
        var files = NeutralFiles().Select(row => row.Data).ToList();

        files.ShouldContain("prompts/lenses/tester.md");
        files.ShouldContain("prompts/critics/finance-roi.md");
    }

    [Fact]
    public void Every_reader_and_critic_has_its_prompt_file_a_name_and_a_line_for_the_requester()
    {
        foreach (var (folder, keys, name, blurb) in new[]
                 {
                     ("prompts/lenses", (IReadOnlyList<string>)[.. Kvasir.Core.Model.Lenses.All, .. Kvasir.Core.Model.Lenses.OnRequest], (Func<string, string>)Kvasir.Core.Model.Lenses.Name, (Func<string, string>)Kvasir.Core.Model.Lenses.Blurb),
                     ("prompts/critics", Kvasir.Core.Model.Critics.All, Kvasir.Core.Model.Critics.Name, Kvasir.Core.Model.Critics.Blurb),
                 })
        {
            foreach (var key in keys)
            {
                File.Exists(FullPath($"{folder}/{key}.md")).ShouldBeTrue($"{folder}/{key}.md");
                name(key).ShouldNotBe(key, $"{key} has a name for the requester");
                blurb(key).ShouldNotBeNullOrWhiteSpace($"{key} says what it looks for");
            }
        }
    }

    [Fact]
    public void The_app_opens_with_the_invitation_the_interviewer_prompt_gives()
    {
        var prompt = File.ReadAllText(FullPath("prompts/interviewer.md"));
        var quoted = prompt
            .Split('\n')
            .Select(line => line.TrimEnd('\r'))
            .SkipWhile(line => !line.StartsWith('>'))
            .TakeWhile(line => line.StartsWith('>'))
            .Select(line => line.TrimStart('>').Trim());

        Spaces().Replace(string.Join(' ', quoted), " ").Trim().ShouldBe(InterviewEngine.OpeningText);
    }

    [Fact]
    public void The_plan_step_opens_with_the_invitation_the_developer_prompt_gives()
    {
        var prompt = File.ReadAllText(FullPath("prompts/developer.md"));
        var quoted = prompt
            .Split('\n')
            .Select(line => line.TrimEnd('\r'))
            .SkipWhile(line => !line.StartsWith('>'))
            .TakeWhile(line => line.StartsWith('>'))
            .Select(line => line.TrimStart('>').Trim());

        Spaces().Replace(string.Join(' ', quoted), " ").Trim().ShouldBe(InterviewEngine.PlanOpeningText);
    }

    [Fact]
    public void The_plan_step_is_told_it_is_a_scribe_and_that_the_brief_is_read_only()
    {
        var developer = Spaces().Replace(File.ReadAllText(FullPath("prompts/developer.md")), " ");
        var protocol = Spaces().Replace(File.ReadAllText(FullPath("prompts/app/plan-protocol.md")), " ");

        developer.ShouldContain("Don't design for them.");
        developer.ShouldContain("Never suggest a line for a section of the brief, and never suggest replacing one.");
        foreach (var section in Kvasir.Core.Model.Sections.PlanSections)
        {
            developer.ShouldContain($"`{Kvasir.Core.Model.Sections.Key(section)}`");
            protocol.ShouldContain(Kvasir.Core.Model.Sections.Key(section));
        }
    }

    [Fact]
    public void The_interviewer_asks_what_can_be_counted_before_it_suggests_the_hypothesis()
    {
        var prompt = Spaces().Replace(File.ReadAllText(FullPath("prompts/interviewer.md")), " ");

        // "We will know it worked when complaints stop" was once accepted as it stood. The rule sits with
        // the topic that writes the hypothesis, and it never lets the interviewer fill in the number.
        var topic = prompt[prompt.IndexOf("**What success looks like.**", StringComparison.Ordinal)..prompt.IndexOf("**Edges of the scope.**", StringComparison.Ordinal)];
        topic.ShouldContain("Before you suggest the hypothesis line, check the signal.");
        topic.ShouldContain("what would someone count, from what to what, and by when?");
        topic.ShouldContain("never supply a number or a date yourself");
        topic.ShouldContain("record an open question");
    }

    private static string FullPath(string file) =>
        Path.Combine(AppContext.BaseDirectory, file.Replace('/', Path.DirectorySeparatorChar));

    private static string LineOf(string text, int index)
    {
        var start = text.LastIndexOf('\n', Math.Max(0, index - 1)) + 1;
        var end = text.IndexOf('\n', index);
        return text[start..(end < 0 ? text.Length : end)].Trim();
    }

    [GeneratedRegex(@"\baha\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AhaWord();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}
