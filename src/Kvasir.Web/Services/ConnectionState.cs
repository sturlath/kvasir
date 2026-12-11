namespace Kvasir.Web.Services;

/// <summary>What the Settings page shows for one connection: whether a secret is saved, and the last check.</summary>
public sealed class ConnectionState
{
    /// <summary>A secret is stored in this browser.</summary>
    public bool Saved { get; set; }

    public bool Checking { get; private set; }

    public bool Ok { get; private set; }

    public string? Message { get; private set; }

    public void Start()
    {
        Checking = true;
        Message = null;
    }

    public void Set(bool ok, string message)
    {
        Checking = false;
        Ok = ok;
        Message = message;
    }
}
