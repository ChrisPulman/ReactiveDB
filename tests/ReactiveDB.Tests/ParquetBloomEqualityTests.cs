// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks signed equality Bloom pruning independently of row-group bounds.</summary>
public sealed class ParquetBloomEqualityTests
{
    /// <summary>Signed integer column.</summary>
    private const string IntColumn = "i";

    /// <summary>Signed long column.</summary>
    private const string LongColumn = "n";

    /// <summary>Filter allocation large enough for the two-value fixture.</summary>
    private const int BloomBytes = 1_024;

    /// <summary>Both endpoint values remain inside one row group.</summary>
    private const int GroupRows = 2;

    /// <summary>Signed fixture endpoint magnitude.</summary>
    private const int Endpoint = 10;

    /// <summary>Equality and reversed equality preserve present values and reject absent values inside bounds.</summary>
    /// <param name="predicate">Signed SQL equality.</param>
    /// <param name="skip">Expected optimized group decision.</param>
    /// <param name="count">Expected result rows.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("i = 0", true, 0)]
    [Arguments("0 = i", true, 0)]
    [Arguments("n = 0", true, 0)]
    [Arguments("0 = n", true, 0)]
    [Arguments("i = -10", false, 1)]
    [Arguments("-10 = i", false, 1)]
    [Arguments("n = -10", false, 1)]
    [Arguments("-10 = n", false, 1)]
    [Arguments("i = 10", false, 1)]
    [Arguments("n = 10", false, 1)]
    [Arguments("i = 2147483648", true, 0)]
    [Arguments("-2147483649 = i", true, 0)]
    public async Task SignedEqualityMatchesFullScan(string predicate, bool skip, int count)
    {
        await using var stream = new MemoryStream();
        var schema = new Dictionary<string, Type> { [IntColumn] = typeof(int), [LongColumn] = typeof(long) };
        await Parquet.WriteAsync(Rows(), schema, stream, new ParquetWriteOptions { RowGroupSize = GroupRows, BloomFilterBytes = BloomBytes }, CancellationToken.None);
        var decisions = new List<bool>();
        var options = new ParquetScanOptions { RowGroupVisited = (_, skipped) => decisions.Add(skipped) };
        var sql = $"SELECT i,n FROM read_parquet('input') WHERE {predicate}";
        stream.Position = 0;
        var optimized = await stream.QueryParquetAsync(sql, null, options, CancellationToken.None).ToArrayAsync();
        await Assert.That(optimized.Length).IsEqualTo(count);
        await Assert.That(decisions.Count).IsEqualTo(1);
        await Assert.That(decisions[0]).IsEqualTo(skip);
        stream.Position = 0;
        var baseline = await stream.QueryParquetAsync(sql, null, new ParquetScanOptions { EnableRowGroupPruning = false }, CancellationToken.None).ToArrayAsync();
        await Assert.That(baseline.Length).IsEqualTo(optimized.Length);
        for (var index = 0; index < baseline.Length; index++)
        {
            await Assert.That(optimized[index][IntColumn]).IsEqualTo(baseline[index][IntColumn]);
            await Assert.That(optimized[index][LongColumn]).IsEqualTo(baseline[index][LongColumn]);
        }
    }

    /// <summary>Disabling Bloom pruning retains an absent interior row group while preserving the empty answer.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DisabledBloomReportsReadGroup()
    {
        await using var stream = new MemoryStream();
        var schema = new Dictionary<string, Type> { [IntColumn] = typeof(int), [LongColumn] = typeof(long) };
        await Parquet.WriteAsync(Rows(), schema, stream, new ParquetWriteOptions { RowGroupSize = GroupRows, BloomFilterBytes = BloomBytes }, CancellationToken.None);
        var decisions = new List<bool>();
        var options = new ParquetScanOptions { EnableBloomFilterPruning = false, RowGroupVisited = (_, skipped) => decisions.Add(skipped) };
        stream.Position = 0;
        var rows = await stream.QueryParquetAsync("SELECT i FROM read_parquet('input') WHERE i = 0", null, options, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows).IsEmpty();
        await Assert.That(decisions.Count).IsEqualTo(1);
        await Assert.That(decisions[0]).IsFalse();
    }

    /// <summary>Supplies signed INT32 and INT64 endpoints with an absent value between their statistics bounds.</summary>
    /// <returns>Two-row source.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Rows()
    {
        await Task.CompletedTask;
        yield return new Dictionary<string, object?> { [IntColumn] = -Endpoint, [LongColumn] = (long)-Endpoint };
        yield return new Dictionary<string, object?> { [IntColumn] = Endpoint, [LongColumn] = (long)Endpoint };
    }
}
