namespace Kvasir.Integrations;

/// <summary>Why a call to a connected tool, or reading a document, did not work.</summary>
public enum IntegrationFailure
{
    /// <summary>The site name or credentials are missing or not valid, so nothing was sent.</summary>
    NotConfigured,

    /// <summary>The service did not accept the credentials (HTTP 401).</summary>
    Unauthorized,

    /// <summary>The account is not allowed to do this (HTTP 403).</summary>
    Forbidden,

    /// <summary>The thing asked for does not exist, or the account cannot see it (HTTP 404).</summary>
    NotFound,

    /// <summary>The service asked us to slow down (HTTP 429).</summary>
    RateLimited,

    /// <summary>The service or the work took too long.</summary>
    Timeout,

    /// <summary>The service could not be reached.</summary>
    Network,

    /// <summary>The request was stopped because it would have gone somewhere it should not.</summary>
    Blocked,

    /// <summary>Anything else: an error from the service, an answer we could not read, or bad input.</summary>
    Failed,

    /// <summary>
    /// The service refused a create because the thing already exists, for example a
    /// page with the same title in the space. Nothing was created.
    /// </summary>
    Conflict,
}

/// <summary>
/// The one error type this library throws for expected problems. The message is written for
/// business users: plain words, what went wrong and what to do. It never holds a key or token.
/// </summary>
public sealed class IntegrationException : Exception
{
    /// <summary>Creates the error with its kind, a plain message and, if there is one, the cause.</summary>
    public IntegrationException(IntegrationFailure failure, string message, Exception? innerException = null)
        : base(message, innerException)
    {
        Failure = failure;
    }

    /// <summary>The kind of problem.</summary>
    public IntegrationFailure Failure { get; }

    /// <summary>
    /// True when a write (creating a page, adding a label) may or may not have happened, for
    /// example a timeout after the request was sent. The caller should look for the result
    /// before trying again, so nothing is created twice.
    /// </summary>
    public bool OutcomeUnknown { get; init; }

    /// <summary>The HTTP status the service answered with, when the problem was its answer.</summary>
    public int? Status { get; init; }
}
