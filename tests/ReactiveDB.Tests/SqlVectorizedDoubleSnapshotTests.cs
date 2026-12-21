// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks independent grouped double readers over immutable database snapshots.</summary>
public sealed class SqlVectorizedDoubleSnapshotTests
{
    /// <summary>Repeated and concurrent readers retain their captured rows after subsequent writes.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task GroupedDoubleReadersRetainSnapshots()
    {
        var database = new Database();
        var token = CancellationToken.None;
        _ = await database.ExecuteSqlAsync("CREATE TABLE samples (bucket DOUBLE, value DOUBLE)", token);
        _ = await database.ExecuteSqlAsync("INSERT INTO samples VALUES (1.5, 2.5), (1.5, 2.5), (1.5, 3.5), (2.5, NULL)", token);
        var original = database.Current;
        const string sql = "SELECT bucket, COUNT(*) AS total, COUNT(DISTINCT value) AS distinct_count FROM samples GROUP BY bucket";
        var query = original.QuerySql(sql, token);
        string[] expected = ["bucket=Double:1.5;total=Int64:3;distinct_count=Int64:2;", "bucket=Double:2.5;total=Int64:1;distinct_count=Int64:0;"];
        await Assert.That(await TransferRoot.RowsAsync(original, sql)).IsEquivalentTo(expected);
        await using var first = query.GetAsyncEnumerator(token);
        await using var second = query.GetAsyncEnumerator(token);
        await Assert.That(await first.MoveNextAsync()).IsTrue();
        await Assert.That(await second.MoveNextAsync()).IsTrue();
        var firstRows = new List<Dictionary<string, object?>> { new(first.Current) };
        var secondRows = new List<Dictionary<string, object?>> { new(second.Current) };
        _ = await database.ExecuteSqlAsync("INSERT INTO samples VALUES (1.5, 4.5), (3.5, 5.5)", token);
        while (await first.MoveNextAsync())
        {
            firstRows.Add(new(first.Current));
        }

        while (await second.MoveNextAsync())
        {
            secondRows.Add(new(second.Current));
        }

        await Assert.That(firstRows.Count).IsEqualTo(expected.Length);
        await Assert.That(secondRows.Count).IsEqualTo(expected.Length);
        for (var index = 0; index < firstRows.Count; index++)
        {
            await Assert.That(firstRows[index]).IsEquivalentTo(secondRows[index]);
        }

        await Task.WhenAll(VerifyAsync(original, sql, expected), VerifyAsync(original, sql, expected));
        await Assert.That(await query.ToArrayAsync()).IsEquivalentTo(await original.QuerySql(sql, token).ToArrayAsync());
        string[] updated =
        [
            "bucket=Double:1.5;total=Int64:4;distinct_count=Int64:3;", "bucket=Double:2.5;total=Int64:1;distinct_count=Int64:0;",
            "bucket=Double:3.5;total=Int64:1;distinct_count=Int64:1;",
        ];
        await VerifyAsync(database.Current, sql, updated);
        await VerifyAsync(original, sql, expected);
    }

    /// <summary>Checks the complete grouped result for a captured snapshot.</summary>
    /// <param name="snapshot">Immutable reader snapshot.</param>
    /// <param name="sql">Grouped statement.</param>
    /// <param name="expected">Expected rows.</param>
    /// <returns>Verification completion.</returns>
    private static async Task VerifyAsync(DatabaseSnapshot snapshot, string sql, string[] expected) =>
        await Assert.That(await TransferRoot.RowsAsync(snapshot, sql)).IsEquivalentTo(expected);
}
