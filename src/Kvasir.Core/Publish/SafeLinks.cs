namespace Kvasir.Core.Publish;

/// <summary>Links are only ever written as links when they are plain https addresses.</summary>
public static class SafeLinks
{
    public static string? HttpsOrNull(string? value) =>
        Uri.TryCreate(value?.Trim(), UriKind.Absolute, out var uri)
        && uri.Scheme == Uri.UriSchemeHttps
        && string.IsNullOrEmpty(uri.UserInfo)
            ? uri.AbsoluteUri
            : null;
}

/// <summary>
/// A link from one place the brief went to, for the other places to show. It is built only from
/// what the requester confirmed or from a page that was really created, never from AI text.
/// </summary>
/// <param name="Label">What the link leads to, in a few words.</param>
/// <param name="Url">A plain https address.</param>
public sealed record FeatureLink(string Label, string Url);
