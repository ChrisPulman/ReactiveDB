// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks the optional COPY file result.</summary>
public sealed class SqlCopyReturnFilesTests
{
    /// <summary>Path column.</summary>
    private const string FileColumn = "filename";

    /// <summary>Count column.</summary>
    private const string CountColumn = "count";

    /// <summary>Partition count.</summary>
    private const int Partitions = 2;

    /// <summary>An unpartitioned append returns the published batch path.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReturnsUnpartitionedBatch()
    {
        using var root = new TransferRoot();
        var rows = await root.Database.ExecuteReturningAsync("COPY (SELECT 1 AS id) TO 'batch' (FORMAT csv, APPEND true, RETURN_FILES true)", CancellationToken.None);
        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That(File.Exists((string)rows[0][FileColumn]!)).IsTrue();
        await Assert.That(rows[0][CountColumn]).IsEqualTo(1L);
    }

    /// <summary>Single files report their published path and data row count, including empty output.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReturnsSingleAndEmptyFiles()
    {
        using var root = new TransferRoot();
        var rows = await root.Database.ExecuteReturningAsync("COPY (SELECT 1 AS id) TO 'one.csv' (RETURN_FILES true)", CancellationToken.None);
        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That(rows[0][FileColumn]).IsEqualTo(root.Combine("one.csv"));
        await Assert.That(rows[0][CountColumn]).IsEqualTo(1L);
        await Assert.That(File.Exists((string)rows[0][FileColumn]!)).IsTrue();

        _ = await root.ExecuteAsync("CREATE TABLE empty_rows (id INTEGER)");
        rows = await root.Database.ExecuteReturningAsync("COPY empty_rows TO 'empty.csv' (RETURN_FILES true)", CancellationToken.None);
        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That(rows[0][CountColumn]).IsEqualTo(0L);
        await Assert.That(File.Exists((string)rows[0][FileColumn]!)).IsTrue();
    }

    /// <summary>Partitioned output reports only files in the current published batch.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReturnsPublishedPartitionsAndAppendBatch()
    {
        using var root = new TransferRoot();
        _ = await root.ExecuteAsync("CREATE TABLE src (id INTEGER, k VARCHAR)");
        _ = await root.ExecuteAsync("INSERT INTO src VALUES (1,'east'), (2,'east'), (3,'west')");
        var rows = await root.Database.ExecuteReturningAsync("COPY src TO 'parts' (FORMAT CSV, PARTITION_BY (k), RETURN_FILES true)", CancellationToken.None);
        await Assert.That(rows.Count).IsEqualTo(Partitions);
        long[] counts = [(long)rows[0][CountColumn]!, (long)rows[1][CountColumn]!];
        await Assert.That(counts).IsEquivalentTo([1L, (long)Partitions]);
        foreach (var row in rows)
        {
            await Assert.That(File.Exists((string)row[FileColumn]!)).IsTrue();
        }

        var appended = await root.Database.ExecuteReturningAsync("COPY src TO 'parts' (FORMAT CSV, PARTITION_BY (k), APPEND true, RETURN_FILES true)", CancellationToken.None);
        await Assert.That(appended.Count).IsEqualTo(Partitions);
        foreach (var row in appended)
        {
            var path = (string)row[FileColumn]!;
            await Assert.That(File.Exists(path)).IsTrue();
            await Assert.That(path.Contains("batch-", StringComparison.Ordinal)).IsTrue();
        }
    }

    /// <summary>Normal affected counts and omitted file results retain their original behavior.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RetainsCountAndValidatesOption()
    {
        using var root = new TransferRoot();
        await Assert.That(await root.ExecuteAsync("COPY (SELECT 1 AS id) TO 'count.csv' (RETURN_FILES true)")).IsEqualTo(1L);
        var rows = await root.Database.ExecuteReturningAsync("COPY (SELECT 1 AS id) TO 'normal.csv' (RETURN_FILES false)", CancellationToken.None);
        await Assert.That(rows.Count).IsEqualTo(0);
        await Assert.That(async () => await root.ExecuteAsync("COPY (SELECT 1 AS id) TO 'invalid.csv' (RETURN_FILES maybe)")).Throws<FormatException>();
        await Assert.That(File.Exists(root.Combine("invalid.csv"))).IsFalse();
    }
}
