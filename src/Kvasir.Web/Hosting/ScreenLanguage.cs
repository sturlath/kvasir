using System.Globalization;
using Kvasir.Core.Text;
using Microsoft.AspNetCore.Localization;

namespace Kvasir.Web.Hosting;

/// <summary>
/// The language of the screens: English or Icelandic, kept in a cookie in the person's browser.
/// Only the language of Kvasir's own texts follows it. Numbers and dates are written the same
/// way in both, so nothing that goes to a file, a page or the model can change with it.
/// </summary>
public static class ScreenLanguage
{
    /// <summary>Where a press on a language goes: <c>/language/is?back=/settings</c>.</summary>
    public const string Path = "/language";

    private static readonly TimeSpan Kept = TimeSpan.FromDays(365);

    public static WebApplication UseScreenLanguage(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var options = new RequestLocalizationOptions
        {
            DefaultRequestCulture = new RequestCulture("en", "en"),
            SupportedCultures = [CultureInfo.GetCultureInfo("en")],
            SupportedUICultures = [CultureInfo.GetCultureInfo("en"), CultureInfo.GetCultureInfo("is")],
            // A language word in a link changes nothing: the cookie, then what the browser asks for.
            RequestCultureProviders = [new CookieRequestCultureProvider(), new AcceptLanguageHeaderRequestCultureProvider()],
        };
        app.UseRequestLocalization(options);
        return app;
    }

    /// <summary>
    /// The one request that changes the language. It takes a code Kvasir knows and nothing else,
    /// and goes back only to a page of Kvasir's own.
    /// </summary>
    public static IEndpointConventionBuilder MapScreenLanguage(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        return app.MapGet(Path + "/{code}", (string code, string? back, HttpContext http) =>
        {
            if (Texts.IsCode(code))
            {
                http.Response.Cookies.Append(
                    CookieRequestCultureProvider.DefaultCookieName,
                    CookieRequestCultureProvider.MakeCookieValue(new RequestCulture("en", code)),
                    new CookieOptions
                    {
                        Expires = DateTimeOffset.UtcNow.Add(Kept),
                        IsEssential = true,
                        HttpOnly = true,
                        SameSite = SameSiteMode.Lax,
                        Secure = http.Request.IsHttps,
                        Path = "/",
                    });
            }

            return Results.LocalRedirect(Back(back));
        });
    }

    /// <summary>The link a language choice on a page points at.</summary>
    public static string Link(string code, string back) =>
        $"{Path}/{Uri.EscapeDataString(code)}?back={Uri.EscapeDataString(Back(back))}";

    /// <summary>A path inside Kvasir, or the front page when it is anything else.</summary>
    public static string Back(string? back) =>
        back is { Length: > 0 and <= 512 }
        && back[0] == '/'
        && (back.Length == 1 || (back[1] != '/' && back[1] != '\\'))
        && !back.Any(char.IsControl)
            ? back
            : "/";
}
