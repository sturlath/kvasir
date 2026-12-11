using System.Globalization;
using System.Net;
using Kvasir.Core.Text;
using Microsoft.AspNetCore.Components;

namespace Kvasir.Web.Text;

/// <summary>
/// The texts of the screens, in the language the person chose for the app. Every component reads
/// it as <c>T</c> (through <c>_Imports.razor</c>): <c>@T["Save"]</c>.
/// </summary>
public static class Ui
{
    static Ui()
    {
        Texts.Add(typeof(Ui).Assembly);
        Texts.Add(typeof(Kvasir.AI.Interview.InterviewEngine).Assembly);
        Texts.Add(typeof(Kvasir.Integrations.IntegrationException).Assembly);
    }

    /// <summary>The languages a person can choose for the screens.</summary>
    public static readonly IReadOnlyList<(string Code, string Name)> Languages = [("en", "English"), ("is", "Íslenska")];

    /// <summary>The texts for the language of the request or circuit that is running.</summary>
    public static ScreenTexts T => new(Texts.For(CultureInfo.CurrentUICulture));

    /// <summary>Kvasir's texts in the language of the screens, for a Core call that takes a language.</summary>
    public static Texts Screen => Texts.For(CultureInfo.CurrentUICulture);

    /// <summary>The code of the language the screens are in: "en" or "is".</summary>
    public static string Code => Texts.For(CultureInfo.CurrentUICulture).Code;
}

/// <summary>What a screen asks its texts for. See <see cref="Texts"/> for the rules of a key.</summary>
public readonly struct ScreenTexts(Texts texts)
{
    private Texts Inner => texts ?? Texts.For(Language.English);

    public string this[string key] => Inner[key];

    public string Format(string key, params object?[] values) => Inner.Format(key, values);

    public string Count(int number, string one, string many, params object?[] values) => Inner.Count(number, one, many, values);

    public string In(string context, string key) => Inner.In(context, key);

    public string Message(string? message) => Inner.Message(message);

    /// <summary>
    /// A sentence that holds marks such as <c>&lt;strong&gt;</c> or <c>&lt;code&gt;</c>, kept whole
    /// so it can be translated as one sentence. The sentence is Kvasir's own text; each value is
    /// written as plain text, so a value can never add a mark of its own.
    /// </summary>
    public MarkupString Markup(string key, params object?[] values) =>
        new(values.Length == 0
            ? Inner[key]
            : string.Format(CultureInfo.InvariantCulture, Inner[key], [.. values.Select(Plain)]));

    /// <summary>Like <see cref="Markup"/>, for a sentence that counts something. See <see cref="Texts.Count"/>.</summary>
    public MarkupString MarkupCount(int number, string one, string many, params object?[] values) =>
        new(Inner.Count(number, one, many, [.. values.Select(Plain)]));

    private static object? Plain(object? value) =>
        value is null ? null : WebUtility.HtmlEncode(Convert.ToString(value, CultureInfo.InvariantCulture));
}
