using System.Net;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace Kvasir.Web.Hosting;

/// <summary>
/// A fake sign-in with two made-up users, for trying hosted mode on a developer machine without
/// Entra. <see cref="KvasirHosted"/> refuses to start with it outside the Development environment.
/// It proves that users are kept apart; it proves nothing about the real sign-in.
/// </summary>
public static class DevSignIn
{
    public const string Scheme = "KvasirDev";
    public const string Cookie = "kvasir-dev-user";

    /// <summary>The made-up users and their made-up account ids.</summary>
    public static IReadOnlyDictionary<string, (string Id, string Name)> Users { get; } =
        new Dictionary<string, (string, string)>(StringComparer.OrdinalIgnoreCase)
        {
            ["alice"] = ("00000000-0000-4000-8000-00000000a11c", "Alice (dev user)"),
            ["bob"] = ("00000000-0000-4000-8000-000000000b0b", "Bob (dev user)"),
        };

    public static void MapDevSignIn(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.MapGet("/dev-signin", () =>
        {
            var links = string.Join(" ", Users.Keys.Select(u => $"<a href=\"/dev-signin/{WebUtility.HtmlEncode(u)}\">Sign in as {WebUtility.HtmlEncode(u)}</a>"));
            return Results.Content(
                $"<!DOCTYPE html><html lang=\"en\"><head><meta charset=\"utf-8\"><title>Kvasir dev sign-in</title></head>" +
                $"<body style=\"font-family:system-ui;margin:3rem\"><h1>Kvasir dev sign-in</h1>" +
                $"<p>A fake sign-in for testing hosted mode. Not available outside the Development environment.</p><p>{links}</p></body></html>",
                "text/html");
        }).AllowAnonymous();

        app.MapGet("/dev-signin/{user}", (string user, HttpContext context) =>
        {
            if (!Users.ContainsKey(user))
            {
                return Results.NotFound();
            }

            context.Response.Cookies.Append(Cookie, user.ToLowerInvariant(), new CookieOptions { HttpOnly = true, SameSite = SameSiteMode.Lax, IsEssential = true });
            return Results.Redirect("/");
        }).AllowAnonymous();
    }
}

/// <summary>Signs in whoever the dev cookie names; without it, sends the browser to the dev sign-in page.</summary>
internal sealed class DevSignInHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Cookies.TryGetValue(DevSignIn.Cookie, out var name) || name is null || !DevSignIn.Users.TryGetValue(name, out var user))
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        var identity = new ClaimsIdentity([new Claim("oid", user.Id), new Claim("name", user.Name)], DevSignIn.Scheme, "name", null);
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), DevSignIn.Scheme)));
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        Response.Redirect("/dev-signin");
        return Task.CompletedTask;
    }
}
