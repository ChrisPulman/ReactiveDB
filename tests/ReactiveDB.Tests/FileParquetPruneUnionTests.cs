// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks conservative pruning across union-by-name schema changes.</summary>
public sealed class FileParquetPruneUnionTests
{
    /// <summary>Physical integer predicate column.</summary>
    private const string Id = "id";

    /// <summary>Text column used to identify source rows.</summary>
    private const string Tag = "tag";

    /// <summary>Other integer column in the file with a missing ID.</summary>
    private const string Other = "other";

    /// <summary>Matching ID in the second row group of each compatible file.</summary>
    private const int Match = 42;

    /// <summary>Byte limit for whole-file functions.</summary>
    private const int FileLimit = 16_384;

    /// <summary>Different physical schemas read every group and preserve union-by-name results.</summary>
    /// <param name="function">Parquet table function name.</param>
    /// <param name="missing">Whether the second file lacks the predicate column.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("read_parquet", false)]
    [Arguments("parquet_scan", false)]
    [Arguments("read_parquet", true)]
    [Arguments("parquet_scan", true)]
    public async Task DifferentColumns_DisablePruning(string function, bool missing)
    {
        using var root = new TransferRoot();
        await WriteAsync(root.Combine("a.parquet"), false, false);
        await WriteAsync(root.Combine("b.parquet"), true, missing);
        List<string> visits = [];
        var scan = new ParquetScanOptions { RowGroupVisited = (group, skipped) => visits.Add($"{group}:{(skipped ? 'S' : 'R')}") };
        var options = new FileQueryOptions(FileLimit) { ParquetScan = scan };
        var sql = $"SELECT id, tag FROM {function}(['a.parquet','b.parquet'], union_by_name=true) WHERE id = 42 ORDER BY tag";
        var rows = await root.Database.QueryFilesSqlAsync(sql, options, CancellationToken.None).ToArrayAsync();
        var baselineOptions = new FileQueryOptions(FileLimit) { ParquetScan = new ParquetScanOptions { EnableRowGroupPruning = false } };
        var baseline = await root.Database.QueryFilesSqlAsync(sql, baselineOptions, CancellationToken.None).ToArrayAsync();
        const int pair = 2;
        var expectedRows = missing ? 1 : pair;
        await Assert.That(rows.Length).IsEqualTo(expectedRows);
        await Assert.That(baseline.Length).IsEqualTo(expectedRows);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index][Id]).IsEqualTo(Match);
            await Assert.That(rows[index][Id]).IsEqualTo(baseline[index][Id]);
            await Assert.That(rows[index][Tag]).IsEqualTo(baseline[index][Tag]);
        }

        await Assert.That(rows[0][Tag]).IsEqualTo("a42");
        if (!missing)
        {
            await Assert.That(rows[1][Tag]).IsEqualTo("b42");
        }

        await Assert.That(string.Join(',', visits)).IsEqualTo("0:R,1:R,0:R,1:R");
        if (missing)
        {
            var nullSql = $"SELECT id, tag FROM {function}(['a.parquet','b.parquet'], union_by_name=true) WHERE id IS NULL ORDER BY tag";
            var padded = await root.Database.QueryFilesSqlAsync(nullSql, baselineOptions, CancellationToken.None).ToArrayAsync();
            await Assert.That(padded.Length).IsEqualTo(pair);
            await Assert.That(padded[0][Id]).IsNull();
            await Assert.That(padded[0][Tag]).IsEqualTo("b1");
            await Assert.That(padded[1][Id]).IsNull();
            await Assert.That(padded[1][Tag]).IsEqualTo("b42");
        }
    }

    /// <summary>Writes two single-row groups with either reordered or absent columns.</summary>
    /// <param name="path">Destination path.</param>
    /// <param name="second">Whether this is the second source file.</param>
    /// <param name="missing">Whether the second file omits ID.</param>
    /// <returns>Test completion.</returns>
    private static async Task WriteAsync(string path, bool second, bool missing)
    {
        var numberName = second && missing ? Other : Id;
        var schema = second
            ? new Dictionary<string, Type> { [Tag] = typeof(string), [numberName] = typeof(int) }
            : new Dictionary<string, Type> { [numberName] = typeof(int), [Tag] = typeof(string) };
        var prefix = second ? "b" : "a";
        IReadOnlyDictionary<string, object?>[] rows =
        [
            new Dictionary<string, object?> { [numberName] = 1, [Tag] = $"{prefix}1" },
            new Dictionary<string, object?> { [numberName] = Match, [Tag] = $"{prefix}42" },
        ];
        await using var stream = File.Create(path);
        _ = await Parquet.WriteAsync(rows.ToAsyncEnumerable(), schema, stream, new ParquetWriteOptions { RowGroupSize = 1 }, CancellationToken.None);
    }
}
