// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies general dependent table calls from specification section 09.3.</summary>
public sealed class SqlGeneralLateralTests
{
    /// <summary>Tokenization observes each preceding value and retains unmatched left rows.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task TokenizeRetainsUnmatchedRows()
    {
        const int emptyText = 2;
        const int nullText = 3;
        await GroupingAssertions.CheckAsync(
            "SELECT t.id,g.word FROM (VALUES (1,'x y'),(2,''),(3,NULL)) t(id,text) LEFT JOIN LATERAL sql_tokenize(t.text) g ON TRUE ORDER BY t.id,g.start",
            [[1, "x"], [1, "y"], [emptyText, null], [nullText, null]]);
        await GroupingAssertions.CheckAsync(
            "SELECT g.word FROM (VALUES ('a')) t(text), sql_tokenize(text) g",
            [["a"]]);
        await GroupingAssertions.CheckAsync("SELECT word FROM range(1) CROSS JOIN sql_tokenize(NULL)", []);
        await Assert.That(static async () => await new Database().Current.QuerySql(
            "SELECT * FROM (VALUES (1)) t(n) CROSS JOIN sql_tokenize(t.n,t.n) g",
            CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        await Assert.That(static async () => await new Database().Current.QuerySql(
            "SELECT * FROM (VALUES (1)) t(n) CROSS JOIN sql_tokenize(t.n) g",
            CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Registered readers are invoked independently for duplicate and unmatched left rows.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ApplicationCallsUseEachLeftRow()
    {
        const string column = "value";
        const int rowCount = 4;
        const int repeated = 2;
        var function = new ApplicationTableFunction("app_dependent", [typeof(int)], [new ApplicationTableColumn(column, typeof(int))], ReadAsync);
        var extension = new ApplicationTableExtension("dependent", "1.0.0", [function]);
        var database = new Database([], [extension]);
        _ = await database.ExecuteSqlAsync("LOAD dependent", CancellationToken.None);
        var rows = await database.Current.QuerySql(
            "SELECT t.n,g.value FROM (VALUES (0),(2),(2),(NULL)) t(n) LEFT JOIN LATERAL app_dependent(t.n) g ON TRUE ORDER BY t.n NULLS LAST",
            CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(rowCount);
        await Assert.That(rows[0][column]).IsNull();
        await Assert.That(rows[1][column]).IsEqualTo(repeated);
        await Assert.That(rows[2][column]).IsEqualTo(repeated);
        await Assert.That(rows[3][column]).IsNull();
        await Assert.That(async () => await database.Current.QuerySql(
            "SELECT * FROM (VALUES (1)) t(n) CROSS JOIN app_dependent(t.n) g(a,b)",
            CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        var bare = await database.Current.QuerySql(
            "SELECT g.result AS value FROM (VALUES (2)) t(n), app_dependent(n) g(result)",
            CancellationToken.None).SingleAsync();
        await Assert.That(bare[column]).IsEqualTo(repeated);
        await Assert.That(async () => await database.Current.QuerySql(
            "SELECT * FROM (VALUES ('bad')) t(n) CROSS JOIN app_dependent(t.n) g",
            CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        await Assert.That(async () => await database.Current.QuerySql(
            "SELECT * FROM (VALUES (1)) t(n) RIGHT JOIN LATERAL app_dependent(t.n) g ON TRUE",
            CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        await Assert.That(async () => await database.Current.QuerySql(
            "SELECT * FROM (VALUES (1)) t(n) CROSS JOIN app_dependent(t.n,1) g",
            CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Emits a row only for a positive argument.</summary>
    /// <param name="scan">Per-row arguments.</param>
    /// <param name="token">Cancellation.</param>
    /// <returns>One optional batch.</returns>
    private static async IAsyncEnumerable<IReadOnlyList<object?[]>> ReadAsync(ApplicationTableScan scan, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken token)
    {
        await Task.CompletedTask;
        token.ThrowIfCancellationRequested();
        if (scan.Arguments[0] is int value && value > 0)
        {
            yield return new object?[][] { [value] };
        }
    }
}
