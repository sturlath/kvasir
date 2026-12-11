namespace Kvasir.Web.Modules;

/// <summary>
/// Where the requester's part ends and someone else takes the brief on, in a tool of their own.
/// A module that offers it gets a card at the top of the Export step and an end marker on the
/// step rail. The card hands over one brief file, so the Files tab leaves that file out. Nothing
/// is sent: the requester copies or downloads the file, and the card records that they did.
/// </summary>
public interface IExportHandover
{
    /// <summary>A short id, stored with the handover. It never changes.</summary>
    string Id { get; }

    /// <summary>Who takes the brief on, for the step rail, such as "Developers".</summary>
    string TakenOnBy { get; }

    /// <summary>The brief file the card hands over.</summary>
    string FileName { get; }

    /// <summary>The card. It derives from <see cref="ExportTabBase"/>.</summary>
    Type Card { get; }

    /// <summary>True when the user switched the handover on. Reads settings only; sends nothing.</summary>
    Task<bool> IsAvailableAsync(CancellationToken cancellationToken);
}

/// <summary>Finds the handovers the user switched on.</summary>
public static class ExportHandovers
{
    /// <summary>The handovers that are on. One that can't say whether it is on is left out.</summary>
    public static async Task<IReadOnlyList<IExportHandover>> AvailableAsync(IEnumerable<IExportHandover> handovers, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(handovers);
        var on = new List<IExportHandover>();
        foreach (var handover in handovers)
        {
            try
            {
                if (await handover.IsAvailableAsync(cancellationToken).ConfigureAwait(false))
                {
                    on.Add(handover);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                // Left out: the Export step still works without it.
            }
        }

        return on;
    }
}
