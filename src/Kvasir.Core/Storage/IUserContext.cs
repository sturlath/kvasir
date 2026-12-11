namespace Kvasir.Core.Storage;

/// <summary>Who is using Kvasir right now. Everything a user saves is kept under their id.</summary>
public sealed record UserIdentity(string Id, string DisplayName);

/// <summary>
/// The current user. Local mode has one fixed user (the person at the computer); hosted mode
/// reads the signed-in person's id.
/// </summary>
public interface IUserContext
{
    /// <summary>True when Kvasir runs as a shared, signed-in service.</summary>
    bool IsHosted { get; }

    ValueTask<UserIdentity> GetAsync(CancellationToken cancellationToken);
}

/// <summary>The one user of a local run.</summary>
public sealed class LocalUserContext : IUserContext
{
    public static UserIdentity User { get; } = new("local", Environment.UserName);

    public bool IsHosted => false;

    public ValueTask<UserIdentity> GetAsync(CancellationToken cancellationToken) => ValueTask.FromResult(User);
}
