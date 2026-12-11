using System.Diagnostics.CodeAnalysis;
using System.Security.Claims;
using Kvasir.Core.Storage;
using Microsoft.AspNetCore.Components.Authorization;
using static Kvasir.Web.Text.Ui;

namespace Kvasir.Web.Hosting;

/// <summary>
/// The signed-in user of a hosted Kvasir. Their data is kept under their Entra object id, which
/// never changes for an account and is never reused for another.
/// </summary>
public sealed class HostedUserContext(AuthenticationStateProvider authentication) : IUserContext
{
    private const string ObjectIdClaim = "oid";
    private const string ObjectIdClaimLong = "http://schemas.microsoft.com/identity/claims/objectidentifier";

    public bool IsHosted => true;

    [SuppressMessage("Usage", "BL0013", Justification = "Nothing is kept: the state is asked for again on every call, so it can't go stale.")]
    public async ValueTask<UserIdentity> GetAsync(CancellationToken cancellationToken)
    {
        var state = await authentication.GetAuthenticationStateAsync().ConfigureAwait(false);
        return FromPrincipal(state.User);
    }

    internal static UserIdentity FromPrincipal(ClaimsPrincipal user)
    {
        ArgumentNullException.ThrowIfNull(user);
        if (user.Identity?.IsAuthenticated != true)
        {
            throw new InvalidOperationException(T["You are not signed in."]);
        }

        var id = user.FindFirst(ObjectIdClaim)?.Value ?? user.FindFirst(ObjectIdClaimLong)?.Value;
        if (string.IsNullOrWhiteSpace(id))
        {
            // Without the object id there is no safe key for this person's data; never fall back to a name.
            throw new InvalidOperationException(T["Your sign-in carries no account id, so Kvasir can't tell your data from others'."]);
        }

        var name = user.FindFirst("name")?.Value ?? user.Identity.Name ?? "Signed in";
        return new UserIdentity(id.Trim().ToLowerInvariant(), name);
    }
}
