// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks optional Bloom pruning preserves complete nullable integer query results.</summary>
public sealed class ParquetBloomDifferentialTests
{
    /// <summary>The small row-group size including a completely null group.</summary>
    private const int GroupRows = 4;

    /// <summary>The bounded deterministic corpus size.</summary>
    private const int RowCount = 32;

    /// <summary>The Bloom bitset size per column chunk.</summary>
    private const int BloomBytes = 64;

    /// <summary>The long-column base beyond the INT32 range.</summary>
    private const long LongBase = 1_099_511_627_776;

    /// <summary>Mixed, duplicated and null integer predicates produce identical rows with every pruning mode.</summary>
    /// <param name="predicate">Bounded deterministic query predicate.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("x = 0")]
    [Arguments("0 = x")]
    [Arguments("x = 99")]
    [Arguments("x IN (-2,0,0,2,NULL)")]
    [Arguments("x IN (NULL)")]
    [Arguments("x NOT IN (1,NULL)")]
    [Arguments("NOT (x <> 1)")]
    [Arguments("y = 1099511627777")]
    [Arguments("1099511627777 = y")]
    [Arguments("y IN (1099511627774,1099511627777,1099511627777,NULL)")]
    [Arguments("x = 0 OR y = 1099511627777")]
    [Arguments("x IN (-1,1,NULL) AND y IN (1099511627775,1099511627777,NULL)")]
    [Arguments("(x = -2 OR x = 2) AND (y > 1099511627770 OR y IS NULL)")]
    [Arguments("x IS NULL OR y IS NULL")]
    [Arguments("x IS NOT NULL AND NOT (y <> 1099511627777)")]
    public async Task ResultsAgreeAcrossPruningModes(string predicate)
    {
        await using var output = new MemoryStream();
        var schema = new Dictionary<string, Type> { ["id"] = typeof(int), ["x"] = typeof(int), ["y"] = typeof(long) };
        var write = new ParquetWriteOptions { RowGroupSize = GroupRows, BloomFilterBytes = BloomBytes };
        _ = await Parquet.WriteAsync(Rows(), schema, output, write, CancellationToken.None);
        var bytes = output.ToArray();
        var baseline = await ReadAsync(bytes, predicate, false, false);
        var statistics = await ReadAsync(bytes, predicate, true, false);
        var bloom = await ReadAsync(bytes, predicate, true, true);
        await EqualAsync(statistics, baseline);
        await EqualAsync(bloom, baseline);
    }

    /// <summary>Reads an independent stream with a selected statistics and Bloom policy.</summary>
    /// <param name="bytes">Written corpus.</param>
    /// <param name="predicate">Complete SQL predicate.</param>
    /// <param name="statistics">Enables row-group statistics pruning.</param>
    /// <param name="bloom">Enables optional Bloom pruning.</param>
    /// <returns>Every selected row and its original scalar carriers.</returns>
    private static async Task<IReadOnlyDictionary<string, object?>[]> ReadAsync(byte[] bytes, string predicate, bool statistics, bool bloom)
    {
        await using var stream = new MemoryStream(bytes, false);
        var options = new ParquetScanOptions { EnableRowGroupPruning = statistics, EnableBloomFilterPruning = bloom };
        return await stream.QueryParquetAsync($"SELECT id,x,y FROM read_parquet('input') WHERE {predicate}", null, options, CancellationToken.None).ToArrayAsync();
    }

    /// <summary>Compares full ordered row contents rather than only matching counts.</summary>
    /// <param name="actual">Pruned result.</param>
    /// <param name="expected">Unpruned reference result.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task EqualAsync(IReadOnlyDictionary<string, object?>[] actual, IReadOnlyDictionary<string, object?>[] expected)
    {
        await Assert.That(actual.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < expected.Length; index++)
        {
            foreach (var field in expected[index])
            {
                await Assert.That(actual[index][field.Key]).IsEqualTo(field.Value);
            }
        }
    }

    /// <summary>Produces duplicate signed INT32 and wide INT64 values, independent nulls and an all-null first group.</summary>
    /// <returns>The bounded physical corpus.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Rows()
    {
        await Task.CompletedTask;
        const int period = 5;
        const int center = 2;
        const int nullPeriod = 3;
        for (var index = 0; index < RowCount; index++)
        {
            var value = (index % period) - center;
            var emptyGroup = index < GroupRows;
            var wide = emptyGroup || index % nullPeriod == 0 ? (long?)null : LongBase + value;
            yield return new Dictionary<string, object?> { ["id"] = index, ["x"] = emptyGroup ? null : value, ["y"] = wide };
        }
    }
}
