// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks physical and synthetic predicates with Parquet filename and hive metadata.</summary>
public sealed class FileParquetPruneMetadataTests
{
    /// <summary>Rows per Parquet row group.</summary>
    private const int GroupSize = 2;

    /// <summary>Physical value in the second group.</summary>
    private const int SelectedValue = 42;

    /// <summary>Whole-file limit used by the SQL options.</summary>
    private const int FileLimit = 1_000_000;

    /// <summary>Physical column name.</summary>
    private const string ValueColumn = "x";

    /// <summary>Selected query rows with metadata and observed row-group decisions.</summary>
    /// <param name="predicate">SQL filter expression.</param>
    /// <param name="rowCount">Expected result count.</param>
    /// <param name="groups">Row groups in the opened files.</param>
    /// <param name="skipFirst">Whether the first group in each file is pruned.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("x = 42", 4, 4, true)]
    [Arguments("region = 'east'", 4, 2, false)]
    [Arguments("filename = 'region=east/b.parquet'", 4, 4, false)]
    [Arguments("x = 42 AND region = 'east'", 2, 2, false)]
    [Arguments("x = 42 OR filename = 'region=east/b.parquet'", 6, 4, false)]
    public async Task PhysicalAndSyntheticPredicates(string predicate, int rowCount, int groups, bool skipFirst)
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            await WriteAsync(root.FullName, "region=east", "b.parquet");
            await WriteAsync(root.FullName, "region=west", "a.parquet");
            var database = new Database { FileTransferRoot = root.FullName };
            var sql = $"SELECT x, region, filename FROM read_parquet('region=*/*.parquet', filename=true, hive_partitioning=true) WHERE {predicate}";
            var decisions = new List<(int Index, bool Skipped)>();
            var options = new FileQueryOptions(FileLimit) { ParquetScan = new ParquetScanOptions { RowGroupVisited = (index, skipped) => decisions.Add((index, skipped)) } };
            var baselineOptions = new FileQueryOptions(FileLimit) { ParquetScan = new ParquetScanOptions { EnableRowGroupPruning = false } };
            var actual = await database.QueryFilesSqlAsync(sql, options, CancellationToken.None).ToArrayAsync();
            var expected = await database.QueryFilesSqlAsync(sql, baselineOptions, CancellationToken.None).ToArrayAsync();
            await Assert.That(actual.Length).IsEqualTo(rowCount);
            await Assert.That(Render(actual)).IsEquivalentTo(Render(expected));
            foreach (var row in actual)
            {
                var region = row["region"] as string;
                await Assert.That(region is "east" or "west").IsTrue();
                await Assert.That(row["filename"]).IsEqualTo(region == "east" ? "region=east/b.parquet" : "region=west/a.parquet");
            }

            await Assert.That(decisions.Count).IsEqualTo(groups);
            for (var index = 0; index < groups; index++)
            {
                var group = index % GroupSize;
                await Assert.That(decisions[index]).IsEqualTo((group, group == 0 && skipFirst));
            }
        }
        finally
        {
            root.Delete(true);
        }
    }

    /// <summary>Writes two row groups with disjoint integer statistics.</summary>
    /// <param name="root">Granted root directory.</param>
    /// <param name="partition">Hive directory.</param>
    /// <param name="name">File name.</param>
    /// <returns>Write completion.</returns>
    private static async Task WriteAsync(string root, string partition, string name)
    {
        var directory = Directory.CreateDirectory(Path.Combine(root, partition));
        await using var stream = File.Create(Path.Combine(directory.FullName, name));
        IReadOnlyDictionary<string, object?>[] rows = [Row(1), Row(1), Row(SelectedValue), Row(SelectedValue)];
        var schema = new Dictionary<string, Type> { [ValueColumn] = typeof(int) };
        var options = new ParquetWriteOptions { RowGroupSize = GroupSize };
        _ = await Parquet.WriteAsync(rows.ToAsyncEnumerable(), schema, stream, options, CancellationToken.None);
    }

    /// <summary>Creates one physical input row.</summary>
    /// <param name="value">Integer value.</param>
    /// <returns>Row.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Dictionary<string, object?> Row(int value) => new() { [ValueColumn] = value };

    /// <summary>Renders result rows without relying on order.</summary>
    /// <param name="rows">SQL result rows.</param>
    /// <returns>Physical and synthetic values.</returns>
    private static string[] Render(IReadOnlyDictionary<string, object?>[] rows)
    {
        var values = new string[rows.Length];
        for (var index = 0; index < rows.Length; index++)
        {
            values[index] = $"{rows[index][ValueColumn]}:{rows[index]["region"]}:{rows[index]["filename"]}";
        }

        return values;
    }
}
