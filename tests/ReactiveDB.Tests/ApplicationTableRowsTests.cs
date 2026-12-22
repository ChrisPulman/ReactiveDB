// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks validation and ownership of application table batches.</summary>
public sealed class ApplicationTableRowsTests
{
    /// <summary>Second distinct row value.</summary>
    private const int Second = 2;

    /// <summary>Rejects null batches, oversized batches, and malformed rows.</summary>
    /// <param name="scenario">Invalid batch scenario.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(3)]
    [Arguments(4)]
    public async Task RejectsInvalidBatches(int scenario)
    {
        const int widthScenario = 3;
        IReadOnlyList<object?[]> batch = scenario switch
        {
            0 => null!,
            1 => new object?[ApplicationTableFunction.MaximumBatchSize + 1][],
            Second => new object?[][] { null! },
            widthScenario => new object?[][] { [] },
            _ => new object?[][] { [1L] },
        };
        var function = Create((_, _) => Batch(batch));
        await Assert.That(async () => await SqlApplicationRows.Read(function, Scan(), CancellationToken.None).ToArrayAsync())
            .Throws<InvalidOperationException>();
    }

    /// <summary>Completes a scan with independently cancellable statement and consumer lifetimes.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task LinkedTokensCompleteNormally()
    {
        using var statement = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();
        var function = Create(static (_, _) => Batch([[1]]));
        var rows = await SqlApplicationRows.Read(function, Scan(), statement.Token).ToArrayAsync(consumer.Token);
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0][0]).IsEqualTo(1);
    }

    /// <summary>Allows empty batches and SQL null cells.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task EmptyBatchesAndNullCellsAreAllowed()
    {
        var empty = Create(static (_, _) => Batch([]));
        await Assert.That((await SqlApplicationRows.Read(empty, Scan(), CancellationToken.None).ToArrayAsync()).Length).IsEqualTo(0);
        var nullable = Create(static (_, _) => Batch([[null]]));
        var rows = await SqlApplicationRows.Read(nullable, Scan(), CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0][0]).IsNull();
    }

    /// <summary>Snapshots reused buffers and invokes the reader afresh for each enumeration.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ReusedBuffersAndRepeatedEnumerationAreIndependent()
    {
        var calls = 0;
        var function = Create((_, _) =>
        {
            calls++;
            return Reused();
        });
        var source = SqlApplicationRows.Read(function, Scan(), CancellationToken.None);
        var first = await source.ToArrayAsync();
        var second = await source.ToArrayAsync();
        await Assert.That(calls).IsEqualTo(Second);
        await Assert.That(first.Length).IsEqualTo(Second);
        await Assert.That(first[0][0]).IsEqualTo(1);
        await Assert.That(first[1][0]).IsEqualTo(Second);
        first[0][0] = null;
        await Assert.That(second[0][0]).IsEqualTo(1);
    }

    /// <summary>Propagates an asynchronous reader fault unchanged.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ReaderFaultIsPreserved()
    {
        var error = new IOException("reader failure");
        var function = Create((_, _) => Fault(error));
        var actual = await Assert.That(async () => await SqlApplicationRows.Read(function, Scan(), CancellationToken.None).ToArrayAsync()).Throws<IOException>();
        await Assert.That(ReferenceEquals(actual, error)).IsTrue();
    }

    /// <summary>Creates a single-column function.</summary>
    /// <param name="reader">Batch reader.</param>
    /// <returns>Registered function.</returns>
    private static ApplicationTableFunction Create(ApplicationTableReader reader) => new("app_rows", [], [new("id", typeof(int))], reader);

    /// <summary>Creates an unrestricted scan.</summary>
    /// <returns>Scan hints.</returns>
    private static ApplicationTableScan Scan() => new([], [0], [], null);

    /// <summary>Yields one batch.</summary>
    /// <param name="batch">Batch to return.</param>
    /// <returns>Batch stream.</returns>
    private static async IAsyncEnumerable<IReadOnlyList<object?[]>> Batch(IReadOnlyList<object?[]> batch)
    {
        await Task.CompletedTask;
        yield return batch;
    }

    /// <summary>Reuses one row array across batches.</summary>
    /// <returns>Batch stream.</returns>
    private static async IAsyncEnumerable<IReadOnlyList<object?[]>> Reused()
    {
        await Task.CompletedTask;
        object?[] row = [1];
        yield return new[] { row };
        row[0] = Second;
        yield return new[] { row };
    }

    /// <summary>Fails after an empty batch.</summary>
    /// <param name="error">Original reader fault.</param>
    /// <returns>Faulting stream.</returns>
    private static async IAsyncEnumerable<IReadOnlyList<object?[]>> Fault(IOException error)
    {
        await Task.CompletedTask;
        yield return Array.Empty<object?[]>();
        throw error;
    }
}
