namespace Kvasir.Web.Modules;

/// <summary>
/// A place a tool can put the developers' design, apart from the brief. A module that offers it
/// gets a panel under the design in the Export step, shown only once the tool is connected. The
/// panel sends only on the user's own press, and whatever it makes says that the developers wrote
/// the design, nobody checked it in Kvasir, and it is not part of the brief.
/// </summary>
public interface IDesignShare
{
    /// <summary>A short id. It never changes.</summary>
    string Id { get; }

    /// <summary>The panel. It derives from <see cref="ExportTabBase"/>.</summary>
    Type Panel { get; }

    /// <summary>True when the tool is connected. Reads settings only; sends nothing.</summary>
    Task<bool> IsAvailableAsync(CancellationToken cancellationToken);
}
