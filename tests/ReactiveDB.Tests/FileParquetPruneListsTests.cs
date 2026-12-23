// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks pruning preserves explicit file-list duplicates and repeated query execution.</summary>
public sealed class FileParquetPruneListsTests
{
    /// <summary>The selected negative value outside the INT32 range.</summary>
    private const long Target = -1_099_511_627_775;

    /// <summary>Rows per independent statistics group.</summary>
    private const int GroupRows = 2;

    /// <summary>Expected duplicate-preserving result count.</summary>
    private const int Four = 4;

    /// <summary>The physical value field.</summary>
    private const string Number = "n";

    /// <summary>The virtual input filename field.</summary>
    private const string Filename = "filename";

    /// <summary>Explicit list order and duplicates survive reversed negative INT64 predicates on every enumeration.</summary>
    /// <param name="function">Parquet reader alias.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("read_parquet")]
    [Arguments("parquet_scan")]
    public async Task RepeatedExplicitListPrunesIndependently(string function)
    {
        using var root = new TransferRoot();
        await WriteAsync(root.Combine("a.parquet"), false);
        await WriteAsync(root.Combine("b.parquet"), true);
        var decisions = new List<string>();
        var options = new FileQueryOptions(1)
        {
            ParquetScan = new ParquetScanOptions
            {
                RowGroupVisited = (index, skipped) => decisions.Add($"{index}{(skipped ? "S" : "R")}"),
            },
        };
        var sql = $"SELECT filename,n FROM {function}(['a.parquet','b.parquet','a.parquet'],filename=true) WHERE -1099511627775 = n ORDER BY filename,n";
        var query = root.Database.QueryFilesSqlAsync(sql, options, CancellationToken.None);
        var first = await query.ToArrayAsync();
        await Assert.That(string.Join(',', decisions)).IsEqualTo("0R,1S,0R,1S,0R,1S");
        decisions.Clear();
        var second = await query.ToArrayAsync();
        await Assert.That(string.Join(',', decisions)).IsEqualTo("0R,1S,0R,1S,0R,1S");
        var unpruned = new FileQueryOptions(1) { ParquetScan = new ParquetScanOptions { EnableRowGroupPruning = false } };
        var baseline = await root.Database.QueryFilesSqlAsync(sql, unpruned, CancellationToken.None).ToArrayAsync();
        await Assert.That(first.Length).IsEqualTo(Four);
        await Assert.That(second.Length).IsEqualTo(first.Length);
        await Assert.That(baseline.Length).IsEqualTo(first.Length);
        for (var index = 0; index < first.Length; index++)
        {
            await Assert.That(first[index][Number]).IsEqualTo(Target);
            await Assert.That(second[index][Number]).IsEqualTo(first[index][Number]);
            await Assert.That(baseline[index][Number]).IsEqualTo(first[index][Number]);
            await Assert.That(second[index][Filename]).IsEqualTo(first[index][Filename]);
            await Assert.That(baseline[index][Filename]).IsEqualTo(first[index][Filename]);
        }
    }

    /// <summary>Writes a matching negative group followed by a disjoint positive group.</summary>
    /// <param name="path">Owned fixture path.</param>
    /// <param name="duplicate">Whether both rows of the first group match.</param>
    /// <returns>Write completion.</returns>
    private static async Task WriteAsync(string path, bool duplicate)
    {
        await using var output = File.Create(path);
        var schema = new Dictionary<string, Type> { [Number] = typeof(long) };
        const int bloomBytes = 64;
        var options = new ParquetWriteOptions { RowGroupSize = GroupRows, BloomFilterBytes = bloomBytes };
        _ = await Parquet.WriteAsync(Rows(duplicate), schema, output, options, CancellationToken.None);
    }

    /// <summary>Produces exactly two row groups with distinct statistics ranges.</summary>
    /// <param name="duplicate">Whether the first group contains two matches.</param>
    /// <returns>The physical rows.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Rows(bool duplicate)
    {
        await Task.CompletedTask;
        yield return new Dictionary<string, object?> { [Number] = duplicate ? Target : Target - 1 };
        yield return new Dictionary<string, object?> { [Number] = Target };
        yield return new Dictionary<string, object?> { [Number] = 1L };
        const long positive = 2;
        yield return new Dictionary<string, object?> { [Number] = positive };
    }
}
