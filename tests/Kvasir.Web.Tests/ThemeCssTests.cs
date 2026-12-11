using System.Text.RegularExpressions;
using Shouldly;

namespace Kvasir.Web.Tests;

/// <summary>
/// The colours are named once for light and twice for dark: once for someone who chose dark, once
/// for a computer that asks for dark when nothing was chosen. CSS can't say the dark set once, so
/// this test keeps the two the same, and makes sure no colour is named for light only.
/// </summary>
public sealed class ThemeCssTests
{
    private static readonly string Css = File.ReadAllText(Path.Combine(RepoRoot(), "src", "Kvasir.Web", "wwwroot", "app.css"));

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

    /// <summary>The declarations of the first rule with this selector, by name.</summary>
    private static Dictionary<string, string> Rule(string selector)
    {
        var start = Css.IndexOf(selector + " {", StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(0, $"app.css has no rule '{selector}'");
        var open = Css.IndexOf('{', start);
        var close = Css.IndexOf('}', open);
        return Regex.Matches(Css[(open + 1)..close], @"(?<name>[a-z-]+)\s*:\s*(?<value>[^;]+);", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(5))
            .ToDictionary(m => m.Groups["name"].Value, m => m.Groups["value"].Value.Trim(), StringComparer.Ordinal);
    }

    [Fact]
    public void Dark_by_choice_and_dark_by_the_computer_are_the_same_colours()
    {
        var chosen = Rule(""":root[data-theme="dark"]""");
        var system = Rule(""":root:not([data-theme="light"])""");

        chosen.ShouldNotBeEmpty();
        system.OrderBy(d => d.Key, StringComparer.Ordinal).ShouldBe(chosen.OrderBy(d => d.Key, StringComparer.Ordinal));
        chosen["color-scheme"].ShouldBe("dark");
    }

    [Fact]
    public void Every_colour_named_for_light_is_named_for_dark()
    {
        var light = Rule(":root");
        var dark = Rule(""":root[data-theme="dark"]""");

        light["color-scheme"].ShouldBe("light");
        var colours = light.Keys.Where(name => name.StartsWith("--", StringComparison.Ordinal) && name != "--radius").ToList();
        colours.ShouldNotBeEmpty();
        colours.Where(name => !dark.ContainsKey(name)).ShouldBeEmpty();
    }

    [Fact]
    public void The_computers_dark_applies_only_when_light_was_not_chosen()
    {
        var media = Css.IndexOf("@media (prefers-color-scheme: dark)", StringComparison.Ordinal);
        media.ShouldBeGreaterThanOrEqualTo(0);
        var block = Css[media..Css.IndexOf('}', Css.IndexOf("color-scheme: dark", media, StringComparison.Ordinal))];

        block.ShouldContain(""":root:not([data-theme="light"])""");
        Regex.IsMatch(block, @":root\s*\{", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(5))
            .ShouldBeFalse("a bare :root here would turn a chosen light page dark");
    }

    [Fact]
    public void No_colour_is_written_outside_the_three_sets()
    {
        // After the last set, every colour is a variable, so both looks reach every part of the page.
        var media = Css.IndexOf("@media (prefers-color-scheme: dark)", StringComparison.Ordinal);
        var rest = Css[Css.IndexOf("* { box-sizing", media, StringComparison.Ordinal)..];

        Regex.Matches(rest, @"#[0-9a-fA-F]{3,8}\b|\brgba?\(", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(5))
            .Select(m => m.Value).ShouldBeEmpty();
    }
}
