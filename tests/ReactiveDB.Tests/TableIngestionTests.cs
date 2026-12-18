// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks incremental ingestion boundaries.</summary>
public class TableIngestionTests
{
    /// <summary>Second row.</summary>
    private const int Second = 2;

    /// <summary>Third row.</summary>
    private const int Third = 3;

    /// <summary>Checks full, partial and empty chunks.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task ProgressMatchesCommits()
    {
        var table = new Table<int, int>(static x => x);
        using var methodToken = new CancellationTokenSource();
        using var enumerationToken = new CancellationTokenSource();
        var progress = new List<IngestionProgress>();
        await foreach (var item in table.IngestAsync(Rows(1, Second, Third), Second, static x => x, methodToken.Token).WithCancellation(enumerationToken.Token))
        {
            progress.Add(item);
        }

        await Assert.That(progress.Count).IsEqualTo(Second);
        await Assert.That(progress[0]).IsEqualTo(new(1, Second, Second));
        await Assert.That(progress[1]).IsEqualTo(new(Second, 1, Third));
        await foreach (var unused in table.IngestAsync(Rows(), 1, static x => x, CancellationToken.None))
        {
            await Assert.That(unused).IsNull();
        }

        await Assert.That(table.Version).IsEqualTo(Second);
    }

    /// <summary>Checks disposal and failure preserve earlier chunks.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task FailureAndDisposalPreserveCommits()
    {
        var table = new Table<int, int>(static x => x);
        await using (var reader = table.IngestAsync(Rows(1, Second), 1, static x => x, CancellationToken.None).GetAsyncEnumerator())
        {
            await Assert.That(await reader.MoveNextAsync()).IsTrue();
        }

        await Assert.That(table.Current.Rows.Count).IsEqualTo(1);
        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
        {
            await foreach (var item in table.IngestAsync(Rows(Second, 1), 1, static x => x, CancellationToken.None))
            {
                await Assert.That(item.Total).IsEqualTo(1);
            }
        });
        await Assert.That(table.Current.Rows.Count).IsEqualTo(Second);
        using var cancellation = new CancellationTokenSource();
        await using var cancelled = table.IngestAsync(Rows(Third), 1, static x => x, cancellation.Token).GetAsyncEnumerator();
        await cancellation.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(() => cancelled.MoveNextAsync().AsTask());
    }

    /// <summary>Checks invalid arguments and null isolated rows.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task InvalidInputsFail()
    {
        var table = new Table<int, string>(static x => x.Length);
        await Assert.ThrowsAsync<ArgumentNullException>(static () =>
        {
            _ = ((Table<int, string>)null!).IngestAsync(TextRows(), 1, static x => x, CancellationToken.None);
            return Task.CompletedTask;
        });
        await Assert.ThrowsAsync<ArgumentNullException>(() =>
        {
            _ = table.IngestAsync(null!, 1, static x => x, CancellationToken.None);
            return Task.CompletedTask;
        });
        await Assert.ThrowsAsync<ArgumentNullException>(() =>
        {
            _ = table.IngestAsync(TextRows(), 1, null!, CancellationToken.None);
            return Task.CompletedTask;
        });
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
        {
            _ = table.IngestAsync(TextRows(), 0, static x => x, CancellationToken.None);
            return Task.CompletedTask;
        });
        await using var reader = table.IngestAsync(TextRows(), 1, static _ => null!, CancellationToken.None).GetAsyncEnumerator();
        await Assert.ThrowsAsync<ArgumentNullException>(() => reader.MoveNextAsync().AsTask());
    }

    /// <summary>Checks source failures dispose the source.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task SourceFailureDisposes()
    {
        var disposed = false;
        var table = new Table<int, int>(static x => x);
        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
        {
            await foreach (var progress in table.IngestAsync(Failing(), 1, static x => x, CancellationToken.None))
            {
                await Assert.That(progress.Total).IsEqualTo(1);
            }
        });
        await Assert.That(disposed).IsTrue();
        await Assert.That(table.Current.Rows.Count).IsEqualTo(1);

        async IAsyncEnumerable<int> Failing()
        {
            try
            {
                await Task.CompletedTask;
                yield return 1;
                throw new InvalidOperationException();
            }
            finally
            {
                await Task.Yield();
                disposed = true;
            }
        }
    }

    /// <summary>Produces one text row.</summary>
    /// <returns>A text row.</returns>
    private static async IAsyncEnumerable<string> TextRows()
    {
        await Task.CompletedTask;
        yield return "a";
    }

    /// <summary>Produces a finite asynchronous source.</summary>
    /// <param name="values">Values to return.</param>
    /// <returns>Input values.</returns>
    private static async IAsyncEnumerable<int> Rows(params int[] values)
    {
        await Task.CompletedTask;
        foreach (var value in values)
        {
            yield return value;
        }
    }
}
