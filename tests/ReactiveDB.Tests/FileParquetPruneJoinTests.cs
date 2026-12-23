// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks pruning isolation for joins of local Parquet relations.</summary>
public sealed class FileParquetPruneJoinTests
{
    /// <summary>Rows in each physical row group.</summary>
    private const int GroupSize = 1;

    /// <summary>Number of row groups per file.</summary>
    private const int GroupsPerFile = 4;

    /// <summary>Number of matches for the left-side predicate.</summary>
    private const int LeftMatches = 2;

    /// <summary>Expected number of row-group observations across both inputs.</summary>
    private const int Observations = 8;

    /// <summary>File query byte allowance.</summary>
    private const int ByteAllowance = 1_048_576;

    /// <summary>Second row identifier.</summary>
    private const int Second = 2;

    /// <summary>Third row identifier.</summary>
    private const int Third = 3;

    /// <summary>Fourth row identifier.</summary>
    private const int Fourth = 4;

    /// <summary>First fixture value.</summary>
    private const int Low = 10;

    /// <summary>Filtered fixture value.</summary>
    private const int Match = 20;

    /// <summary>Other left-side fixture value.</summary>
    private const int High = 30;

    /// <summary>First mismatching right-side value.</summary>
    private const int RightFirst = 99;

    /// <summary>Second mismatching right-side value.</summary>
    private const int RightSecond = 98;

    /// <summary>Identifier column name.</summary>
    private const string Id = "id";

    /// <summary>Left-side projection name.</summary>
    private const string LeftValue = "left_value";

    /// <summary>Right-side projection name.</summary>
    private const string RightValue = "right_value";

    /// <summary>A predicate on either alias cannot filter the other Parquet input.</summary>
    /// <param name="leftPredicate">Whether the filter applies to the left input.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task JoinedSourcesDoNotSharePredicates(bool leftPredicate)
    {
        using var root = new TransferRoot();
        await WriteAsync(root.Combine("left.parquet"), true);
        await WriteAsync(root.Combine("right.parquet"), false);
        var predicate = leftPredicate ? "l.x = 20" : "r.x = 20";
        var sql = "SELECT l.id AS id, l.x AS left_value, r.x AS right_value "
            + "FROM read_parquet('left.parquet') l JOIN parquet_scan('right.parquet') r ON l.id = r.id "
            + $"WHERE {predicate} ORDER BY l.id";
        var visits = new List<(int Index, bool Skipped)>();
        var scan = new ParquetScanOptions { RowGroupVisited = (index, skipped) => visits.Add((index, skipped)) };
        var options = new FileQueryOptions(ByteAllowance) { ParquetScan = scan };
        var actual = await root.Database.QueryFilesSqlAsync(sql, options, CancellationToken.None).ToArrayAsync();
        await Assert.That(visits.Count).IsEqualTo(Observations);
        for (var i = 0; i < visits.Count; i++)
        {
            await Assert.That(visits[i]).IsEqualTo((i % GroupsPerFile, false));
        }

        if (leftPredicate)
        {
            await Assert.That(actual.Length).IsEqualTo(LeftMatches);
            await Assert.That(actual[0][Id]).IsEqualTo(Second);
            await Assert.That(actual[0][RightValue]).IsEqualTo(RightFirst);
            await Assert.That(actual[1][Id]).IsEqualTo(Third);
            await Assert.That(actual[1][RightValue]).IsEqualTo(RightSecond);
        }
        else
        {
            await Assert.That(actual.Length).IsEqualTo(1);
            await Assert.That(actual[0][Id]).IsEqualTo(Fourth);
            await Assert.That(actual[0][LeftValue]).IsEqualTo(High);
        }

        visits.Clear();
        Action<int, bool> observe = (index, skipped) => visits.Add((index, skipped));
        var full = new ParquetScanOptions { EnableRowGroupPruning = false, RowGroupVisited = observe };
        var fullOptions = new FileQueryOptions(ByteAllowance) { ParquetScan = full };
        var reference = await root.Database.QueryFilesSqlAsync(sql, fullOptions, CancellationToken.None).ToArrayAsync();
        await Assert.That(reference.Length).IsEqualTo(actual.Length);
        for (var i = 0; i < actual.Length; i++)
        {
            await Assert.That(actual[i][Id]).IsEqualTo(reference[i][Id]);
            await Assert.That(actual[i][LeftValue]).IsEqualTo(reference[i][LeftValue]);
            await Assert.That(actual[i][RightValue]).IsEqualTo(reference[i][RightValue]);
        }

        await Assert.That(visits.Count).IsEqualTo(Observations);
        foreach (var visit in visits)
        {
            await Assert.That(visit.Skipped).IsFalse();
        }
    }

    /// <summary>Writes one-row groups with different values for the same identifiers.</summary>
    /// <param name="path">Fixture file path.</param>
    /// <param name="left">Whether to write left-side values.</param>
    /// <returns>Write completion.</returns>
    private static async Task WriteAsync(string path, bool left)
    {
        (int Id, int Value)[] values = left
            ? [(1, Low), (Second, Match), (Third, Match), (Fourth, High)]
            : [(1, High), (Second, RightFirst), (Third, RightSecond), (Fourth, Match)];
        var rows = new IReadOnlyDictionary<string, object?>[values.Length];
        for (var i = 0; i < values.Length; i++)
        {
            rows[i] = new Dictionary<string, object?> { [Id] = values[i].Id, ["x"] = values[i].Value };
        }

        var schema = new Dictionary<string, Type> { [Id] = typeof(int), ["x"] = typeof(int) };
        await using var stream = File.Create(path);
        _ = await Parquet.WriteAsync(rows.ToAsyncEnumerable(), schema, stream, new ParquetWriteOptions { RowGroupSize = GroupSize }, CancellationToken.None);
    }
}
