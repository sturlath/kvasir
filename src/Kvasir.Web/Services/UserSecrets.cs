using System.Security.Cryptography;
using Kvasir.Core.Storage;
using Microsoft.AspNetCore.Components.Server.ProtectedBrowserStorage;

namespace Kvasir.Web.Services;

/// <param name="Value">The secret, or null when none is stored.</param>
/// <param name="Unreadable">Something is stored but can no longer be decrypted; the user must enter it again.</param>
public sealed record SecretRead(string? Value, bool Unreadable = false);

/// <summary>
/// A user's keys and tokens for the tools they connected. Each tool owns the name of its secret. A secret
/// is handed to a client for one call and is never written to a file,
/// a database or a log on the server.
/// </summary>
public interface IUserSecrets
{
    Task<SecretRead> GetAsync(string name, CancellationToken cancellationToken);

    Task SetAsync(string name, string value, CancellationToken cancellationToken);

    Task RemoveAsync(string name, CancellationToken cancellationToken);
}

/// <summary>
/// Keeps secrets encrypted in the user's own browser (local storage). The encryption key stays on
/// the server side (ASP.NET Data Protection; on a Windows PC it is protected by the user's Windows
/// account), and the purpose includes the user id, so text copied to another user's browser can't
/// be decrypted there.
/// </summary>
public sealed class BrowserUserSecrets(ProtectedLocalStorage storage, IUserContext user) : IUserSecrets
{
    public async Task<SecretRead> GetAsync(string name, CancellationToken cancellationToken)
    {
        var purpose = await PurposeAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var result = await storage.GetAsync<string>(purpose, Key(name)).ConfigureAwait(false);
            return new SecretRead(result.Success && !string.IsNullOrWhiteSpace(result.Value) ? result.Value : null);
        }
        catch (CryptographicException)
        {
            // Written under another key ring or another user: unusable here.
            return new SecretRead(null, Unreadable: true);
        }
    }

    public async Task SetAsync(string name, string value, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        var purpose = await PurposeAsync(cancellationToken).ConfigureAwait(false);
        await storage.SetAsync(purpose, Key(name), value.Trim()).ConfigureAwait(false);
    }

    public async Task RemoveAsync(string name, CancellationToken cancellationToken) =>
        await storage.DeleteAsync(Key(name)).ConfigureAwait(false);

    internal static string Key(string name) => $"kvasir.{name}";

    private async Task<string> PurposeAsync(CancellationToken cancellationToken)
    {
        var identity = await user.GetAsync(cancellationToken).ConfigureAwait(false);
        return $"Kvasir.Secrets.v1:{identity.Id}";
    }
}
