namespace Kvasir.Web.Modules;

/// <summary>What sending the brief to a destination led to.</summary>
/// <param name="Url">The page, when one exists.</param>
/// <param name="Problem">What went wrong, or what to do next, in plain words.</param>
/// <param name="Pending">Kvasir can't yet tell whether the page was created. Nothing may be created until it can.</param>
/// <param name="HoldsEarlierText">An earlier attempt's page was found and kept; the brief has changed since.</param>
public sealed record PublishResult(string? Url, string? Problem = null, bool Pending = false, bool HoldsEarlierText = false)
{
    public bool Succeeded => Url is not null;
}
