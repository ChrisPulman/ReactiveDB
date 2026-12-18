// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Atomic file export tests.</summary>
public sealed class ParquetExportTests
{
    /// <summary>Fixture column name.</summary>
    private const string ColumnName = "value";

    /// <summary>Existing destination contents.</summary>
    private const string PriorContents = "prior";

    /// <summary>Checks successful replacement and source failure preservation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExportPreservesDestination()
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        _ = Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "data.parquet");
        var schema = new Dictionary<string, Type> { [ColumnName] = typeof(int) };
        try
        {
            await File.WriteAllTextAsync(path, PriorContents);
            await Assert.ThrowsAsync<ArgumentNullException>(async () => await Parquet.ExportAsync(null!, schema, path, CancellationToken.None));
            await Assert.ThrowsAsync<ArgumentNullException>(async () => await Parquet.ExportAsync(Rows(false), null!, path, CancellationToken.None));
            await Assert.ThrowsAsync<ArgumentException>(async () => await Parquet.ExportAsync(Rows(false), schema, " ", CancellationToken.None));
            await Assert.ThrowsAsync<InvalidOperationException>(async () => await Parquet.ExportAsync(Rows(true), schema, path, CancellationToken.None));
            await Assert.That(await File.ReadAllTextAsync(path)).IsEqualTo(PriorContents);
            using var cancellation = new CancellationTokenSource();
            await cancellation.CancelAsync();
            await Assert.ThrowsAsync<OperationCanceledException>(async () => await Parquet.ExportAsync(Rows(false), schema, path, cancellation.Token));
            var blockedDestination = Path.Combine(directory, "blocked");
            _ = Directory.CreateDirectory(blockedDestination);
            if (OperatingSystem.IsWindows())
            {
                await Assert.ThrowsAsync<UnauthorizedAccessException>(async () => await Parquet.ExportAsync(Rows(false), schema, blockedDestination, CancellationToken.None));
            }
            else
            {
                await Assert.ThrowsAsync<IOException>(async () => await Parquet.ExportAsync(Rows(false), schema, blockedDestination, CancellationToken.None));
            }

            await Assert.That(Directory.GetFiles(directory).Length).IsEqualTo(1);
            await Assert.That(Directory.Exists(blockedDestination)).IsTrue();
            using var activeCancellation = new CancellationTokenSource();
            await Assert.ThrowsAsync<OperationCanceledException>(async () => await Parquet.ExportAsync(CancelRows(activeCancellation), schema, path, activeCancellation.Token));
            await Assert.That(await File.ReadAllTextAsync(path)).IsEqualTo(PriorContents);
            await Assert.That(Directory.GetFiles(directory).Length).IsEqualTo(1);
            await Assert.That(await Rows(false).ExportParquetAsync(schema, path, CancellationToken.None)).IsEqualTo(1L);
            await using var stream = File.OpenRead(path);
            var count = 0;
            await foreach (var row in Parquet.ReadAsync(stream, CancellationToken.None))
            {
                await Assert.That(row[ColumnName]).IsEqualTo(1);
                count++;
            }

            await Assert.That(count).IsEqualTo(1);
            await Assert.That(Directory.GetFiles(directory).Length).IsEqualTo(1);
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    /// <summary>Cancels after producing a row before publication.</summary>
    /// <param name="cancellation">The cancellation source.</param>
    /// <returns>Asynchronous rows.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> CancelRows(CancellationTokenSource cancellation)
    {
        yield return new Dictionary<string, object?> { [ColumnName] = 1 };
        await cancellation.CancelAsync();
    }

    /// <summary>Produces one row and optionally fails.</summary>
    /// <param name="fail">Whether enumeration fails.</param>
    /// <returns>Asynchronous rows.</returns>
    /// <exception cref="InvalidOperationException">The requested source failure.</exception>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Rows(bool fail)
    {
        await Task.Yield();
        yield return new Dictionary<string, object?> { [ColumnName] = 1 };
        if (fail)
        {
            throw new InvalidOperationException("Source failed.");
        }
    }
}
