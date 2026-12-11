using Kvasir.Core.Storage;
using Shouldly;

namespace Kvasir.Core.Tests;

/// <summary>
/// A file that was just written can be held for a moment by a virus scanner, the search indexer
/// or a sync client. The write waits and tries the move again, and never leaves a temp file.
/// </summary>
public sealed class AtomicFileTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "kvasir-tests", Guid.NewGuid().ToString("N"));
    private readonly string _path;
    private readonly List<TimeSpan> _waits = [];

    public AtomicFileTests()
    {
        Directory.CreateDirectory(_folder);
        _path = Path.Combine(_folder, "session.json");
    }

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    private string[] FilesLeft() => [.. Directory.GetFiles(_folder).Select(Path.GetFileName).Order(StringComparer.Ordinal)!];

    private Task Wait(TimeSpan time, CancellationToken cancellationToken)
    {
        _waits.Add(time);
        return Task.CompletedTask;
    }

    /// <summary>A move that fails the first <paramref name="failures"/> times, then really moves.</summary>
    private static Action<string, string> FailingFirst(int failures, Func<Exception> error)
    {
        var calls = 0;
        return (temp, path) =>
        {
            if (calls++ < failures)
            {
                throw error();
            }

            File.Move(temp, path, overwrite: true);
        };
    }

    [Fact]
    public async Task The_text_is_written_and_no_temp_file_is_left()
    {
        await AtomicFile.WriteAsync(_path, "first", TestContext.Current.CancellationToken);
        await AtomicFile.WriteAsync(_path, "second ð", TestContext.Current.CancellationToken);

        (await File.ReadAllTextAsync(_path, TestContext.Current.CancellationToken)).ShouldBe("second ð");
        (await File.ReadAllBytesAsync(_path, TestContext.Current.CancellationToken))[0].ShouldBe((byte)'s', "no byte order mark");
        FilesLeft().ShouldBe(["session.json"]);
    }

    [Fact]
    public async Task A_move_that_is_refused_twice_is_tried_again_after_a_short_wait()
    {
        await AtomicFile.WriteAsync(_path, "old", TestContext.Current.CancellationToken);

        await AtomicFile.WriteAsync(
            _path, "new", FailingFirst(2, () => new UnauthorizedAccessException("Access to the path is denied.")), Wait, TestContext.Current.CancellationToken);

        (await File.ReadAllTextAsync(_path, TestContext.Current.CancellationToken)).ShouldBe("new");
        _waits.ShouldBe([AtomicFile.Waits[0], AtomicFile.Waits[1]]);
        FilesLeft().ShouldBe(["session.json"]);
    }

    [Fact]
    public async Task A_sharing_error_is_tried_again_too()
    {
        await AtomicFile.WriteAsync(
            _path, "new", FailingFirst(1, () => new IOException("The process cannot access the file because it is being used by another process.")), Wait, TestContext.Current.CancellationToken);

        (await File.ReadAllTextAsync(_path, TestContext.Current.CancellationToken)).ShouldBe("new");
        _waits.Count.ShouldBe(1);
    }

    [Fact]
    public async Task When_the_move_keeps_failing_the_error_is_thrown_the_old_file_stays_and_no_temp_file_is_left()
    {
        await AtomicFile.WriteAsync(_path, "old", TestContext.Current.CancellationToken);
        var tries = 0;

        var error = await Should.ThrowAsync<UnauthorizedAccessException>(() => AtomicFile.WriteAsync(
            _path,
            "new",
            (_, _) =>
            {
                tries++;
                throw new UnauthorizedAccessException("Access to the path is denied.");
            },
            Wait,
            TestContext.Current.CancellationToken));

        error.Message.ShouldBe("Access to the path is denied.");
        tries.ShouldBe(AtomicFile.Waits.Count + 1);
        _waits.ShouldBe(AtomicFile.Waits);
        (await File.ReadAllTextAsync(_path, TestContext.Current.CancellationToken)).ShouldBe("old");
        FilesLeft().ShouldBe(["session.json"]);
    }

    [Fact]
    public async Task A_failure_that_cannot_pass_is_not_tried_again()
    {
        var tries = 0;

        await Should.ThrowAsync<DirectoryNotFoundException>(() => AtomicFile.WriteAsync(
            _path,
            "new",
            (_, _) =>
            {
                tries++;
                throw new DirectoryNotFoundException("The folder is gone.");
            },
            Wait,
            TestContext.Current.CancellationToken));

        tries.ShouldBe(1);
        _waits.ShouldBeEmpty();
        FilesLeft().ShouldBeEmpty();
    }

    [Fact]
    public async Task Stopping_while_it_waits_ends_the_write_and_leaves_no_temp_file()
    {
        await AtomicFile.WriteAsync(_path, "old", TestContext.Current.CancellationToken);
        using var stop = new CancellationTokenSource();

        await Should.ThrowAsync<OperationCanceledException>(() => AtomicFile.WriteAsync(
            _path,
            "new",
            (_, _) => throw new UnauthorizedAccessException("Access to the path is denied."),
            async (_, cancellationToken) =>
            {
                await stop.CancelAsync();
                cancellationToken.ThrowIfCancellationRequested();
            },
            stop.Token));

        (await File.ReadAllTextAsync(_path, TestContext.Current.CancellationToken)).ShouldBe("old");
        FilesLeft().ShouldBe(["session.json"]);
    }

    [Fact]
    public void The_write_for_callers_that_cannot_await_tries_again_as_well()
    {
        AtomicFile.Write(_path, "old");

        AtomicFile.Write(_path, "new", FailingFirst(3, () => new UnauthorizedAccessException("Access to the path is denied.")), _waits.Add);

        File.ReadAllText(_path).ShouldBe("new");
        _waits.ShouldBe(AtomicFile.Waits.Take(3));
        FilesLeft().ShouldBe(["session.json"]);
    }

    [Fact]
    public void The_write_for_callers_that_cannot_await_gives_up_cleanly()
    {
        AtomicFile.Write(_path, "old");

        Should.Throw<IOException>(() => AtomicFile.Write(_path, "new", (_, _) => throw new IOException("Held by another process."), _waits.Add));

        _waits.ShouldBe(AtomicFile.Waits);
        File.ReadAllText(_path).ShouldBe("old");
        FilesLeft().ShouldBe(["session.json"]);
    }

    [Fact]
    public void The_waits_add_up_to_about_half_a_second()
    {
        var total = TimeSpan.FromTicks(AtomicFile.Waits.Sum(w => w.Ticks));

        total.ShouldBeGreaterThan(TimeSpan.FromMilliseconds(300));
        total.ShouldBeLessThan(TimeSpan.FromSeconds(1));
    }
}
