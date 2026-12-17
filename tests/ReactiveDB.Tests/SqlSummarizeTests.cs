// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks relation summaries and their composable query forms.</summary>
public sealed class SqlSummarizeTests
{
    /// <summary>Distinct numeric values.</summary>
    private const long Unique = 3;

    /// <summary>Fixture row count.</summary>
    private const long Total = 4;

    /// <summary>Temporal sample size.</summary>
    private const long Pair = 2;

    /// <summary>One missing value in four.</summary>
    private const decimal Quarter = 25M;

    /// <summary>Entirely missing column.</summary>
    private const decimal All = 100M;

    /// <summary>Table profile statement.</summary>
    private const string Summary = "SUMMARIZE measurements";

    /// <summary>Distinct estimate field.</summary>
    private const string Cardinality = "approx_unique";

    /// <summary>Total row count field.</summary>
    private const string Count = "count";

    /// <summary>Null percentage field.</summary>
    private const string Missing = "null_percentage";

    /// <summary>Numeric fixture declaration.</summary>
    private const string Create = "CREATE TABLE measurements (value INT, label TEXT)";

    /// <summary>Numeric fixture values, including one missing observation.</summary>
    private const string Insert = "INSERT INTO measurements VALUES (1, 'a'), (3, 'b'), (5, 'b'), (NULL, NULL)";

    /// <summary>Checks statistics, result types, and all supported relation spellings.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NumericSummary()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync(Create, token);
        _ = await db.ExecuteSqlAsync(Insert, token);
        string[] statements =
        [
            Summary,
            "SUMMARIZE SELECT * FROM measurements",
            "SUMMARIZE FROM measurements",
            "SUMMARIZE WITH source AS (SELECT * FROM measurements) SELECT * FROM source",
        ];
        foreach (var sql in statements)
        {
            var rows = await db.Current.QuerySql(sql, token).ToArrayAsync(token);
            const int columns = 2;
            await Assert.That(rows.Length).IsEqualTo(columns);
            var row = rows[0];
            await Assert.That(row["column_name"]).IsEqualTo("value");
            await Assert.That(row["column_type"]).IsEqualTo("INTEGER");
            await Assert.That(row["min"]).IsEqualTo("1");
            await Assert.That(row["max"]).IsEqualTo("5");
            await Assert.That(row["avg"]).IsEqualTo("3");
            await Assert.That(row["std"]).IsEqualTo("2");
            await Assert.That(row[Cardinality]).IsEqualTo(Unique);
            await Assert.That(row[Count]).IsEqualTo(Total);
            await Assert.That(row[Missing]).IsEqualTo(Quarter);
            const string quartiles = "SELECT approx_quantile(value, 0.25) AS a, approx_quantile(value, 0.5) AS b, approx_quantile(value, 0.75) AS c FROM measurements";
            var expected = await db.Current.QuerySql(quartiles, token).SingleAsync(token);
            await Assert.That(row["q25"]).IsEqualTo(Convert.ToString(expected["a"], System.Globalization.CultureInfo.InvariantCulture));
            await Assert.That(row["q50"]).IsEqualTo(Convert.ToString(expected["b"], System.Globalization.CultureInfo.InvariantCulture));
            await Assert.That(row["q75"]).IsEqualTo(Convert.ToString(expected["c"], System.Globalization.CultureInfo.InvariantCulture));
            await Assert.That(rows[1]["min"]).IsEqualTo("a");
            await Assert.That(rows[1]["max"]).IsEqualTo("b");
            await Assert.That(rows[1]["avg"]).IsNull();
            await Assert.That(rows[1]["std"]).IsNull();
            await Assert.That(rows[1]["q50"]).IsNull();
        }

        var projected = await db.Current.QuerySql("SELECT s.column_name FROM (SUMMARIZE measurements) s WHERE s.column_name = 'value'", token).SingleAsync(token);
        await Assert.That(projected["column_name"]).IsEqualTo("value");
    }

    /// <summary>Retains declared fields on empty input and handles all-null data.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptyAndNullSummary()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync(Create, token);
        var empty = await db.Current.QuerySql(Summary, token).ToArrayAsync(token);
        const int columns = 2;
        await Assert.That(empty.Length).IsEqualTo(columns);
        foreach (var row in empty)
        {
            await Assert.That(row[Count]).IsEqualTo(0L);
            await Assert.That(row[Cardinality]).IsEqualTo(0L);
            await Assert.That(row[Missing]).IsNull();
            foreach (var key in new[] { "min", "max", "avg", "std", "q25", "q50", "q75" })
            {
                await Assert.That(row[key]).IsNull();
            }
        }

        _ = await db.ExecuteSqlAsync("INSERT INTO measurements VALUES (NULL, NULL)", token);
        var missing = await db.Current.QuerySql(Summary, token).ToArrayAsync(token);
        foreach (var row in missing)
        {
            await Assert.That(row[Count]).IsEqualTo(1L);
            await Assert.That(row[Cardinality]).IsEqualTo(0L);
            await Assert.That(row[Missing]).IsEqualTo(All);
            await Assert.That(row["avg"]).IsNull();
            await Assert.That(row["std"]).IsNull();
        }
    }

    /// <summary>Calculates averages for date, time, and timestamp columns.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TemporalSummary()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE moments (d DATE, t TIME, stamp TIMESTAMP)", token);
        const string insertMoments = "INSERT INTO moments VALUES (DATE '2026-01-01', TIME '10:00:00', TIMESTAMP '2026-01-01 10:00:00'), "
            + "(DATE '2026-01-03', TIME '12:00:00', TIMESTAMP '2026-01-03 10:00:00')";
        _ = await db.ExecuteSqlAsync(insertMoments, token);
        var rows = await db.Current.QuerySql("SUMMARIZE moments", token).ToArrayAsync(token);
        const int fields = 3;
        await Assert.That(rows.Length).IsEqualTo(fields);
        const int last = 2;
        await Assert.That(rows[0]["avg"]).IsEqualTo("2026-01-02 00:00:00");
        await Assert.That(rows[1]["avg"]).IsEqualTo("11:00:00");
        await Assert.That(rows[last]["avg"]).IsEqualTo("2026-01-02 10:00:00");
        foreach (var row in rows)
        {
            await Assert.That(row["avg"]).IsNotNull();
            await Assert.That(row["min"]).IsNotNull();
            await Assert.That(row["max"]).IsNotNull();
            await Assert.That(row[Count]).IsEqualTo(Pair);
            await Assert.That(row[Missing]).IsEqualTo(0M);
        }
    }

    /// <summary>Rejects incomplete statements and trailing relation tokens.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MalformedSummary()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync(Create, token);
        foreach (var sql in new[] { "SUMMARIZE", "SUMMARIZE FROM", "SUMMARIZE measurements extra garbage", "SUMMARIZE SELECT" })
        {
            await Assert.That(async () => await db.Current.QuerySql(sql, token).ToArrayAsync(token)).Throws<FormatException>();
        }
    }
}
