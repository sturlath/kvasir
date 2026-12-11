using System.Text;

namespace Kvasir.Core.Storage;

/// <summary>
/// Writes a file so that a reader never sees half of it: the text goes to a temp file next to the
/// target, and one move puts it in place.
/// </summary>
/// <remarks>
/// On Windows a virus scanner, the search indexer or a sync client can hold a file that was just
/// written for a moment. The move then fails with "access denied" or a sharing error. So the move
/// is tried again a few times before giving up, and the temp file is never left behind.
/// </remarks>
internal static class AtomicFile
{
    /// <summary>How long to wait before each new try. About half a second in all.</summary>
    internal static readonly IReadOnlyList<TimeSpan> Waits =
    [
        TimeSpan.FromMilliseconds(15),
        TimeSpan.FromMilliseconds(30),
        TimeSpan.FromMilliseconds(60),
        TimeSpan.FromMilliseconds(120),
        TimeSpan.FromMilliseconds(250),
    ];

    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    public static Task WriteAsync(string path, string content, CancellationToken cancellationToken) =>
        WriteAsync(path, content, Move, Task.Delay, cancellationToken);

    /// <summary>For callers that hold a lock and cannot await.</summary>
    public static void Write(string path, string content) => Write(path, content, Move, Thread.Sleep);

    internal static async Task WriteAsync(
        string path,
        string content,
        Action<string, string> move,
        Func<TimeSpan, CancellationToken, Task> wait,
        CancellationToken cancellationToken)
    {
        var temp = TempPathFor(path);
        try
        {
            await File.WriteAllTextAsync(temp, content, Utf8NoBom, cancellationToken).ConfigureAwait(false);
            for (var attempt = 0; ; attempt++)
            {
                try
                {
                    move(temp, path);
                    return;
                }
                catch (Exception ex) when (MayPass(ex) && attempt < Waits.Count)
                {
                    await wait(Waits[attempt], cancellationToken).ConfigureAwait(false);
                }
            }
        }
        catch
        {
            TryDelete(temp);
            throw;
        }
    }

    internal static void Write(string path, string content, Action<string, string> move, Action<TimeSpan> wait)
    {
        var temp = TempPathFor(path);
        try
        {
            File.WriteAllText(temp, content, Utf8NoBom);
            for (var attempt = 0; ; attempt++)
            {
                try
                {
                    move(temp, path);
                    return;
                }
                catch (Exception ex) when (MayPass(ex) && attempt < Waits.Count)
                {
                    wait(Waits[attempt]);
                }
            }
        }
        catch
        {
            TryDelete(temp);
            throw;
        }
    }

    private static string TempPathFor(string path) => $"{path}.{Guid.NewGuid():N}.tmp";

    private static void Move(string temp, string path) => File.Move(temp, path, overwrite: true);

    /// <summary>
    /// True for a failure that goes away when whoever holds the file lets go. A missing folder or
    /// a path that is too long will not fix itself, so those are not tried again.
    /// </summary>
    private static bool MayPass(Exception ex) => ex switch
    {
        UnauthorizedAccessException => true,
        FileNotFoundException or DirectoryNotFoundException or DriveNotFoundException or PathTooLongException => false,
        IOException => true,
        _ => false,
    };

    private static void TryDelete(string temp)
    {
        try
        {
            File.Delete(temp);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Whoever holds the temp file is the reason the write failed. The caller gets that error.
        }
    }
}
