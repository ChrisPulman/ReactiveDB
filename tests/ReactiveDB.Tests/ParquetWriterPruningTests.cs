// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks writer-produced signed statistics against nonuniform row-group ranges.</summary>
public sealed class ParquetWriterPruningTests
{
    /// <summary>Checks column ordering, null-only metadata and independent bounds for two filter keys.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MultipleColumns()
    {
        const int size = 2;
        ParquetField[] fields = [ParquetField.Scalar("x", typeof(int)), ParquetField.Scalar("y", typeof(long))];
        IReadOnlyDictionary<string, object?>[] rows =
        [
            new Dictionary<string, object?> { ["x"] = null, ["y"] = -1L },
            new Dictionary<string, object?> { ["x"] = null, ["y"] = 0L },
            new Dictionary<string, object?> { ["x"] = 1, ["y"] = 1L },
            new Dictionary<string, object?> { ["x"] = 0, ["y"] = null },
        ];
        await using var stream = new MemoryStream();
        var settings = new ParquetWriteOptions { RowGroupSize = size };
        _ = await Parquet.WriteFieldsAsync(rows.ToAsyncEnumerable(), fields, stream, settings, CancellationToken.None);
        var columns = await Parquet.ReadColumnMetadataAsync(stream, CancellationToken.None);
        var missing = columns[0].Statistics!;
        await Assert.That(missing.NullCount).IsEqualTo((long)size);
        await Assert.That(missing.MinValue).IsNull();
        await Assert.That(missing.MaxValue).IsNull();
        var present = columns[^1].Statistics!;
        await Assert.That(present.NullCount).IsEqualTo(1L);
        await Assert.That(present.IsMaxValueExact).IsTrue();
        await Assert.That(present.IsMinValueExact).IsTrue();
        var visits = new List<bool>();
        var options = new ParquetScanOptions { RowGroupVisited = (_, skip) => visits.Add(skip) };
        const string query = "SELECT x, y FROM read_parquet('input') WHERE x = 1 AND y > 0 ORDER BY x DESC";
        var result = await stream.QueryParquetAsync(query, null, options, CancellationToken.None).SingleAsync();
        await Assert.That(result["y"]).IsEqualTo(1L);
        await Assert.That(visits.Count).IsEqualTo(size);
        await Assert.That(visits[0]).IsTrue();
        await Assert.That(visits[1]).IsFalse();
    }

    /// <summary>Checks enabled decisions and identical disabled scan results.</summary>
    /// <param name="wide">Whether to write BIGINT instead of INTEGER.</param>
    /// <param name="predicate">SQL predicate over the signed column.</param>
    /// <param name="decisions">Expected skipped/read row-group sequence.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false, "x >= 0", "SRR")]
    [Arguments(true, "x >= 0", "SRR")]
    [Arguments(false, "x < -5", "RSS")]
    [Arguments(true, "x < -5", "RSS")]
    [Arguments(false, "x = -2147483648", "RSS")]
    [Arguments(true, "x = -9223372036854775808", "RSS")]
    [Arguments(false, "x = 2147483647", "SSR")]
    [Arguments(true, "x = 9223372036854775807", "SSR")]
    public async Task SignedBounds(bool wide, string predicate, string decisions)
    {
        await using var stream = new MemoryStream();
        await WriteAsync(stream, wide);
        var visits = new List<(int Index, bool Skipped)>();
        var enabled = new ParquetScanOptions { RowGroupVisited = (index, skipped) => visits.Add((index, skipped)) };
        var sql = $"SELECT x FROM read_parquet('input') WHERE {predicate} ORDER BY x";
        var actual = await stream.QueryParquetAsync(sql, null, enabled, CancellationToken.None).ToArrayAsync();
        await Assert.That(visits.Count).IsEqualTo(decisions.Length);
        for (var index = 0; index < decisions.Length; index++)
        {
            await Assert.That(visits[index].Index).IsEqualTo(index);
            await Assert.That(visits[index].Skipped).IsEqualTo(decisions[index] == 'S');
        }

        stream.Position = 0;
        visits.Clear();
        var disabled = new ParquetScanOptions { EnableRowGroupPruning = false, RowGroupVisited = (index, skipped) => visits.Add((index, skipped)) };
        var expected = await stream.QueryParquetAsync(sql, null, disabled, CancellationToken.None).ToArrayAsync();
        await Assert.That(actual.Length).IsEqualTo(expected.Length);
        await Assert.That(actual.Length > 0).IsTrue();
        for (var index = 0; index < expected.Length; index++)
        {
            await Assert.That(actual[index]["x"]).IsEqualTo(expected[index]["x"]);
        }

        await Assert.That(visits.Count).IsEqualTo(decisions.Length);
        foreach (var visit in visits)
        {
            await Assert.That(visit.Skipped).IsFalse();
        }
    }

    /// <summary>Writes three unequal signed ranges with nulls and extreme values.</summary>
    /// <param name="stream">Output file.</param>
    /// <param name="wide">Whether to write 64-bit signed values.</param>
    /// <returns>Write completion.</returns>
    private static async Task WriteAsync(MemoryStream stream, bool wide)
    {
        const int groupSize = 3;
        const long negative = -10;
        const long smallNegative = -2;
        const long positive = 7;
        const long large = 100;
        long?[] values = [wide ? long.MinValue : int.MinValue, negative, null, smallNegative, 0, positive, large, wide ? long.MaxValue : int.MaxValue, null];
        var rows = new IReadOnlyDictionary<string, object?>[values.Length];
        for (var index = 0; index < values.Length; index++)
        {
            var value = (object?)null;
            if (values[index] is { } number)
            {
                value = wide ? (object)number : (int)number;
            }

            rows[index] = new Dictionary<string, object?> { ["x"] = value };
        }

        ParquetField[] fields = [ParquetField.Scalar("x", wide ? typeof(long) : typeof(int))];
        _ = await Parquet.WriteFieldsAsync(rows.ToAsyncEnumerable(), fields, stream, new ParquetWriteOptions { RowGroupSize = groupSize }, CancellationToken.None);
        stream.Position = 0;
    }
}
