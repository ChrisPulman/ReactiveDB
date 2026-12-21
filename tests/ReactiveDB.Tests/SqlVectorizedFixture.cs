// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Runs SQL on the row engine, the lowered scalar reference and the lowered vector kernels.</summary>
internal static class SqlVectorizedFixture
{
    /// <summary>Plan label of a global aggregate.</summary>
    internal const string Aggregate = "scan, aggregate";

    /// <summary>Plan label of a filtered global aggregate.</summary>
    internal const string FilteredAggregate = "scan, filter, aggregate";

    /// <summary>Plan label of a grouped aggregate.</summary>
    internal const string Grouped = "scan, grouped aggregate";

    /// <summary>Plan label of a filtered grouped aggregate.</summary>
    internal const string FilteredGrouped = "scan, filter, grouped aggregate";

    /// <summary>Plan label of a global aggregate with an aggregate-local filter.</summary>
    internal const string LocalAggregate = "scan, aggregate filter, aggregate";

    /// <summary>Plan label of a grouped aggregate with an aggregate-local filter.</summary>
    internal const string LocalGrouped = "scan, aggregate filter, grouped aggregate";

    /// <summary>Plan label of a filtered global aggregate with an aggregate-local filter.</summary>
    internal const string FilteredLocalAggregate = "scan, filter, aggregate filter, aggregate";

    /// <summary>Plan label of a filtered grouped aggregate with an aggregate-local filter.</summary>
    internal const string FilteredLocalGrouped = "scan, filter, aggregate filter, grouped aggregate";

    /// <summary>Plan label of a query that stays on the row engine.</summary>
    internal const string None = "none";

    /// <summary>Plan key of the lowering decision.</summary>
    internal const string Vectorized = "vectorized";

    /// <summary>Columns of the generated table: INTEGER, BIGINT and DOUBLE values, two keys, an all-null column and text.</summary>
    private const string Schema = "CREATE TABLE t (a INTEGER, b BIGINT, d DOUBLE, k INTEGER, g BIGINT, n INTEGER, s VARCHAR)";

    /// <summary>Generator with nulls, signed values, 64-bit extremes, fractions and null keys.</summary>
    private const string Generator =
        "INSERT INTO t SELECT CASE WHEN i % 11 = 0 THEN NULL ELSE (i * 37) % 101 - 50 END, "
        + "CASE WHEN i % 13 = 0 THEN NULL WHEN i % 97 = 1 THEN 9223372036854775807 WHEN i % 89 = 2 THEN -9223372036854775807 ELSE i * 1000003 - 2000000000 END, "
        + "CASE WHEN i % 7 = 0 THEN NULL ELSE (i * 1.0) / 7 - 100.125 END, "
        + "CASE WHEN i % 17 = 0 THEN NULL ELSE i % 9 END, i % 3, NULL, 'x' FROM range(";

    /// <summary>Creates the generated table.</summary>
    /// <param name="rows">Generated rows.</param>
    /// <returns>The database.</returns>
    internal static async Task<Database> CreateAsync(int rows)
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync(Schema, CancellationToken.None);
        _ = await db.ExecuteSqlAsync($"{Generator}{rows.ToString(CultureInfo.InvariantCulture)}) r(i)", CancellationToken.None);
        return db;
    }

    /// <summary>Checks that all three paths agree and that EXPLAIN reports the expected lowering.</summary>
    /// <param name="db">Database.</param>
    /// <param name="sql">SELECT statement.</param>
    /// <param name="operators">Expected EXPLAIN value.</param>
    /// <returns>The row engine's rendered result.</returns>
    internal static async Task<string> AssertEquivalentAsync(Database db, string sql, string operators)
    {
        var expected = await RunAsync(db, sql, false, VectorExecution.Vector);
        await Assert.That((sql, await RunAsync(db, sql, true, VectorExecution.Scalar))).IsEqualTo((sql, expected));
        await Assert.That((sql, await RunAsync(db, sql, true, VectorExecution.Vector))).IsEqualTo((sql, expected));
        await Assert.That((sql, await PlanAsync(db, $"EXPLAIN {sql}", Vectorized))).IsEqualTo((sql, (object?)operators));
        return expected;
    }

    /// <summary>Runs a query on one path and renders every value with its CLR type, or the exception type.</summary>
    /// <param name="db">Database.</param>
    /// <param name="sql">SELECT statement.</param>
    /// <param name="lowered">Whether binding may lower the query.</param>
    /// <param name="mode">Kernel implementation of lowered queries.</param>
    /// <returns>Rendered result.</returns>
    internal static async Task<string> RunAsync(Database db, string sql, bool lowered, VectorExecution mode)
    {
        SqlVectorization.Enabled = lowered;
        SqlVectorization.Mode = mode;
        try
        {
            return Render(await db.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync());
        }
        catch (Exception exception) when (exception is OverflowException or InvalidOperationException)
        {
            return $"!{exception.GetType().Name}";
        }
        finally
        {
            SqlVectorization.Enabled = true;
            SqlVectorization.Mode = VectorExecution.Vector;
        }
    }

    /// <summary>Reads the first value of an EXPLAIN key.</summary>
    /// <param name="db">Database.</param>
    /// <param name="sql">EXPLAIN statement.</param>
    /// <param name="key">Plan key.</param>
    /// <returns>Value, or null when absent.</returns>
    internal static async Task<object?> PlanAsync(Database db, string sql, string key)
    {
        foreach (var row in await db.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync())
        {
            if (Equals(row["explain_key"], key))
            {
                return row["explain_value"];
            }
        }

        return null;
    }

    /// <summary>Renders rows in order with value types.</summary>
    /// <param name="rows">Result rows.</param>
    /// <returns>Rendered rows.</returns>
    private static string Render(IReadOnlyDictionary<string, object?>[] rows)
    {
        var text = new StringBuilder();
        foreach (var row in rows)
        {
            foreach (var (name, value) in row)
            {
                _ = text.Append(name).Append('=').Append(value?.GetType().Name).Append(':')
                    .Append(Convert.ToString(value, CultureInfo.InvariantCulture)).Append(';');
            }

            _ = text.Append('\n');
        }

        return text.ToString();
    }
}
