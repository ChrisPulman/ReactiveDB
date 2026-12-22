// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks sampling attachment and empty-result schema through composed queries.</summary>
public sealed class QuerySampleTests
{
    /// <summary>Expected ColumnType in query results.</summary>
    private const string ColumnType = "column_type";

    /// <summary>Expected schema width.</summary>
    private const int Width = 2;

    /// <summary>Preserves projected names and types when sampling produces no rows.</summary>
    /// <param name="source">Source and sampling/filter clauses.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("FROM range(10) a(i) USING SAMPLE 0 ROWS")]
    [Arguments("FROM range(10) a(i) TABLESAMPLE 0 ROWS")]
    [Arguments("FROM range(0) a(i) USING SAMPLE 3 ROWS")]
    [Arguments("FROM range(10) a(i) WHERE FALSE USING SAMPLE 3 ROWS (reservoir,42)")]
    [Arguments("FROM range(10) a(i) CROSS JOIN range(2) b(j) USING SAMPLE 0 ROWS")]
    [Arguments("FROM range(10) a(i) TABLESAMPLE 0 ROWS CROSS JOIN range(2) b(j)")]
    [Arguments("FROM range(10) a(i) CROSS JOIN range(2) b(j) TABLESAMPLE 0 ROWS")]
    public async Task EmptySchema(string source)
    {
        var database = new Database();
        var sql = $"SELECT i AS sampled_id, CAST(NULL AS DECIMAL(8,2)) AS amount {source}";
        await Assert.That(await database.Current.QuerySql(sql, CancellationToken.None).AnyAsync()).IsFalse();
        var described = await database.Current.QuerySql($"DESCRIBE {sql}", CancellationToken.None).ToArrayAsync();
        await Assert.That(described.Length).IsEqualTo(Width);
        await Assert.That(described[0]["column_name"]).IsEqualTo("sampled_id");
        await Assert.That(described[0][ColumnType]).IsEqualTo("BIGINT");
        await Assert.That(described[1]["column_name"]).IsEqualTo("amount");
        await Assert.That(described[1][ColumnType]).IsEqualTo("DECIMAL(8,2)");
        _ = await database.ExecuteSqlAsync($"CREATE TABLE retained AS {sql}", CancellationToken.None);
        var retained = await database.Current.QuerySql("DESCRIBE retained", CancellationToken.None).ToArrayAsync();
        await Assert.That(retained.Length).IsEqualTo(Width);
        await Assert.That(retained[0][ColumnType]).IsEqualTo("BIGINT");
        await Assert.That(retained[1][ColumnType]).IsEqualTo("DECIMAL(8,2)");
    }

    /// <summary>Samples joined rows before WHERE rather than replenishing rejected samples.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task JoinedSamplePrecedesFilter()
    {
        const string source = "FROM range(10) a(i) CROSS JOIN range(3) b(j)";
        const string sample = "USING SAMPLE 1 ROWS (reservoir,42)";
        var snapshot = new Database().Current;
        var chosen = await snapshot.QuerySql($"SELECT i,j {source} {sample}", CancellationToken.None).SingleAsync();
        var rows = snapshot.QuerySql($"SELECT i,j {source} WHERE i <> {chosen["i"]} OR j <> {chosen["j"]} {sample}", CancellationToken.None);
        await Assert.That(await rows.AnyAsync()).IsFalse();
    }

    /// <summary>Attaches TABLESAMPLE to the chosen join input before filtering.</summary>
    /// <param name="right">Whether the sampled input is on the right.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task InputSamplePrecedesJoinFilter(bool right)
    {
        const string sample = "TABLESAMPLE reservoir(1 ROWS) REPEATABLE(42)";
        var snapshot = new Database().Current;
        var chosen = await snapshot.QuerySql($"SELECT i FROM range(10) a(i) {sample}", CancellationToken.None).SingleAsync();
        var source = right
            ? $"range(3) b(j) CROSS JOIN range(10) a(i) {sample}"
            : $"range(10) a(i) {sample} CROSS JOIN range(3) b(j)";
        var all = await snapshot.QuerySql($"SELECT i,j FROM {source}", CancellationToken.None).ToArrayAsync();
        const int copies = 3;
        await Assert.That(all.Length).IsEqualTo(copies);
        foreach (var row in all)
        {
            await Assert.That(row["i"]).IsEqualTo(chosen["i"]);
        }

        var filtered = snapshot.QuerySql($"SELECT i,j FROM {source} WHERE i <> {chosen["i"]}", CancellationToken.None);
        await Assert.That(await filtered.AnyAsync()).IsFalse();
    }
}
