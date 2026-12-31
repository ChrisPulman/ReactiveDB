// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.Tests;

/// <summary>Compares grouping of special floating-point values by hash and in key order (TYPES-09).</summary>
public sealed class FloatingGroupingAcceptanceTests
{
    /// <summary>Plan value of a query that stays on the row engine.</summary>
    private const string RowPlan = "none";

    /// <summary>Groups in key order, as key bits, row count and smallest row number.</summary>
    private const string Ordered = "-Infinity:2:3|-0:3:4|1.5:1:9|Infinity:1:2|NaN:3:1|null:2:6";

    /// <summary>Hash grouping returns groups in the order of their first row. Ordered grouping returns the same groups in key order.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task HashAndOrderedGroupingAgree()
    {
        const string grouped = "SELECT d, COUNT(*) AS n, MIN(id) AS first FROM readings GROUP BY d";
        const string hashed = "NaN:3:1|Infinity:1:2|-Infinity:2:3|-0:3:4|null:2:6|1.5:1:9";
        const string descending = "NaN:3:1|Infinity:1:2|1.5:1:9|-0:3:4|-Infinity:2:3|null:2:6";
        var database = await CreateAsync();
        await CheckAsync(database, grouped, SqlVectorizedFixture.Grouped, hashed);
        await CheckAsync(database, $"{grouped} ORDER BY d", SqlVectorizedFixture.Grouped, Ordered);
        await CheckAsync(database, $"{grouped} ORDER BY d DESC", SqlVectorizedFixture.Grouped, descending);
    }

    /// <summary>Grouping that writes its input to disk returns the same groups as grouping in memory.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BudgetedGroupingAgrees()
    {
        const string sql = "SELECT d, COUNT(*) AS n, MIN(id) AS first FROM readings GROUP BY d ORDER BY d";
        var database = await CreateAsync();
        _ = await database.ExecuteSqlAsync("SET query_memory_bytes = 1048576", CancellationToken.None);
        await CheckAsync(database, sql, RowPlan, Ordered);
        var written = await SqlVectorizedFixture.PlanAsync(database, $"EXPLAIN ANALYZE {sql}", "spill_bytes_written");
        await Assert.That(long.Parse((string)written!, CultureInfo.InvariantCulture)).IsGreaterThan(0L);
    }

    /// <summary>Duplicate elimination by hash and in key order keeps the same representatives.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DistinctValuesAgree()
    {
        var database = await CreateAsync();
        await CheckAsync(database, "SELECT DISTINCT d FROM readings", "scan, distinct, projection", "NaN|Infinity|-Infinity|-0|null|1.5");
        await CheckAsync(database, "SELECT DISTINCT d FROM readings ORDER BY d", "scan, distinct, sort, projection", "-Infinity|-0|1.5|Infinity|NaN|null");
    }

    /// <summary>Partitions count the same groups and keep the sign of each zero.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PartitionsAgree()
    {
        const string expected = "NaN:3:1|Infinity:1:2|-Infinity:2:3|-0:3:4|0:3:5|null:2:6|NaN:3:7|null:2:8|1.5:1:9|-Infinity:2:10|NaN:3:11|-0:3:12";
        await CheckAsync(await CreateAsync(), "SELECT d, COUNT(*) OVER (PARTITION BY d) AS n, id FROM readings ORDER BY id", RowPlan, expected);
    }

    /// <summary>Creates repeated special values, including NaN values with different bits.</summary>
    /// <returns>Database with the readings.</returns>
    private static async Task<Database> CreateAsync()
    {
        var database = new Database();
        var token = CancellationToken.None;
        _ = await database.ExecuteSqlAsync("CREATE TABLE readings (id INTEGER PRIMARY KEY, d DOUBLE)", token);
        const long payload = 0x7FF8_0000_0000_1234;
        double?[] values =
        [
            double.NaN, double.PositiveInfinity, double.NegativeInfinity, double.NegativeZero, 0.0, null,
            BitConverter.Int64BitsToDouble(payload), null, 1.5, double.NegativeInfinity, -double.NaN, double.NegativeZero,
        ];
        var insert = SqlParameters.Prepare("INSERT INTO readings VALUES (?, ?)");
        for (var index = 0; index < values.Length; index++)
        {
            _ = await insert.Bind(index + 1, values[index]).ExecuteAsync(database, token);
        }

        return database;
    }

    /// <summary>Checks the plan and the exact rows with row, scalar-batch and vector-batch execution.</summary>
    /// <param name="database">Source database.</param>
    /// <param name="sql">Query.</param>
    /// <param name="plan">Expected plan.</param>
    /// <param name="expected">Expected rows.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task CheckAsync(Database database, string sql, string plan, string expected)
    {
        await Assert.That(await SqlVectorizedFixture.PlanAsync(database, $"EXPLAIN {sql}", SqlVectorizedFixture.Vectorized)).IsEqualTo((object)plan);
        _ = await SqlVectorizedFixture.AssertEquivalentAsync(database, sql, plan);
        var rows = await database.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(Render(rows)).IsEqualTo(expected);
    }

    /// <summary>Joins the cells of each row in projection order.</summary>
    /// <param name="rows">Result rows.</param>
    /// <returns>Exact text.</returns>
    private static string Render(IReadOnlyDictionary<string, object?>[] rows)
    {
        var text = new System.Text.StringBuilder();
        foreach (var row in rows)
        {
            var cell = text.Length == 0 ? string.Empty : "|";
            foreach (var value in row.Values)
            {
                _ = text.Append(cell).Append(Describe(value));
                cell = ":";
            }
        }

        return text.ToString();
    }

    /// <summary>Writes a value so that the two zeros differ.</summary>
    /// <param name="value">Projected value.</param>
    /// <returns>Exact text.</returns>
    private static string Describe(object? value) => Convert.ToString(value ?? "null", CultureInfo.InvariantCulture)!;
}
