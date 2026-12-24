// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks conservative Bloom pruning for Boolean integer predicates.</summary>
public sealed class ParquetBloomBooleanTests
{
    /// <summary>Rows in each row group.</summary>
    private const int GroupSize = 2;

    /// <summary>Bloom bytes per column chunk.</summary>
    private const int BloomBytes = 1024;

    /// <summary>Lower signed 32-bit fixture value.</summary>
    private const int LowX = -10;

    /// <summary>Upper signed 32-bit fixture value.</summary>
    private const int HighX = 10;

    /// <summary>Lower signed 64-bit fixture value.</summary>
    private const long LowY = -100;

    /// <summary>Upper signed 64-bit fixture value.</summary>
    private const long HighY = 100;

    /// <summary>Checks matching rows and observed decisions against a full scan.</summary>
    /// <param name="predicate">SQL predicate over signed integer columns.</param>
    /// <param name="decisions">Expected skipped and read groups.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("x = 0 AND y = 0", "SRR")]
    [Arguments("x = 0 OR y = 0", "SRR")]
    [Arguments("x = 0 AND y = 100", "SSR")]
    [Arguments("x = 0 OR y = -100", "RRR")]
    [Arguments("x IN (0, 0)", "SRR")]
    [Arguments("NOT (x <> 0)", "SRR")]
    [Arguments("x NOT IN (0, 0)", "RRR")]
    [Arguments("x % 2 = 0", "RRR")]
    public async Task BooleanPredicatesMatchFullScanAsync(string predicate, string decisions)
    {
        await using var stream = await CreateAsync();
        var sql = $"SELECT x, y FROM read_parquet('input') WHERE {predicate} ORDER BY x";
        var visits = new List<(int Index, bool Skipped)>();
        Action<int, bool> observe = (index, skipped) => visits.Add((index, skipped));
        var optimized = new ParquetScanOptions { RowGroupVisited = observe };
        var actual = await stream.QueryParquetAsync(sql, null, optimized, CancellationToken.None).ToArrayAsync();
        await Assert.That(visits.Count).IsEqualTo(decisions.Length);
        for (var i = 0; i < decisions.Length; i++)
        {
            await Assert.That(visits[i]).IsEqualTo((i, decisions[i] == 'S'));
        }

        stream.Position = 0;
        visits.Clear();
        var full = new ParquetScanOptions { EnableRowGroupPruning = false, RowGroupVisited = observe };
        var expected = await stream.QueryParquetAsync(sql, null, full, CancellationToken.None).ToArrayAsync();
        await Assert.That(actual.Length).IsEqualTo(expected.Length);
        for (var i = 0; i < expected.Length; i++)
        {
            await Assert.That(actual[i]["x"]).IsEqualTo(expected[i]["x"]);
            await Assert.That(actual[i]["y"]).IsEqualTo(expected[i]["y"]);
        }

        await Assert.That(visits.Count).IsEqualTo(decisions.Length);
        foreach (var visit in visits)
        {
            await Assert.That(visit.Skipped).IsFalse();
        }
    }

    /// <summary>Confirms that the first group's absent zero is distinguishable by both written filters.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FirstGroupFiltersExcludeZeroAsync()
    {
        await using var stream = await CreateAsync();
        var x = await Parquet.ProbeBloomFiltersAsync(stream, ["x"], new byte[sizeof(int)], CancellationToken.None);
        var y = await Parquet.ProbeBloomFiltersAsync(stream, ["y"], new byte[sizeof(long)], CancellationToken.None);
        await Assert.That(x[0] is false).IsTrue();
        await Assert.That(y[0] is false).IsTrue();
        await Assert.That(x[1] is true).IsTrue();
        await Assert.That(y[1] is true).IsTrue();
    }

    /// <summary>Writes three groups with overlapping statistics but different membership.</summary>
    /// <returns>Caller-owned Parquet stream.</returns>
    private static async Task<MemoryStream> CreateAsync()
    {
        (int X, long Y)[] values = [(LowX, LowY), (HighX, HighY), (LowX, LowY), (0, 0), (0, 0), (HighX, HighY)];
        var rows = new IReadOnlyDictionary<string, object?>[values.Length];
        for (var i = 0; i < values.Length; i++)
        {
            rows[i] = new Dictionary<string, object?> { ["x"] = values[i].X, ["y"] = values[i].Y };
        }

        var schema = new Dictionary<string, Type> { ["x"] = typeof(int), ["y"] = typeof(long) };
        var stream = new MemoryStream();
        var options = new ParquetWriteOptions { RowGroupSize = GroupSize, BloomFilterBytes = BloomBytes };
        _ = await Parquet.WriteAsync(rows.ToAsyncEnumerable(), schema, stream, options, CancellationToken.None);
        stream.Position = 0;
        return stream;
    }
}
