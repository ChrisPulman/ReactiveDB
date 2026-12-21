// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks CTAS types and results for null-skipping navigation functions.</summary>
public sealed class WindowNavigationTypeTests
{
    /// <summary>Navigation projections over typed date and text columns.</summary>
    private const string Projection = "SELECT id, "
        + "lag(day, 1, DATE '2000-01-01' IGNORE NULLS) OVER w AS previous_day, "
        + "lead(day, 1, DATE '2000-01-01' IGNORE NULLS) OVER w AS next_day, "
        + "first_value(day IGNORE NULLS) OVER w AS first_day, last_value(day IGNORE NULLS) OVER w AS last_day, "
        + "nth_value(day, 2 IGNORE NULLS) OVER w AS second_day, "
        + "lag(label, 1, 'fallback' IGNORE NULLS) OVER w AS previous_label, "
        + "lead(label, 1, 'fallback' IGNORE NULLS) OVER w AS next_label, "
        + "first_value(label IGNORE NULLS) OVER w AS first_label, last_value(label IGNORE NULLS) OVER w AS last_label, "
        + "nth_value(label, 2 IGNORE NULLS) OVER w AS second_label ";

    /// <summary>Frame spanning all rows in order.</summary>
    private const string Window = " WINDOW w AS (ORDER BY id ROWS BETWEEN UNBOUNDED PRECEDING AND UNBOUNDED FOLLOWING)";

    /// <summary>Expected declarations for the CTAS columns.</summary>
    private const string ExpectedTypes = "INTEGER, DATE, DATE, DATE, DATE, DATE, VARCHAR, VARCHAR, VARCHAR, VARCHAR, VARCHAR";

    /// <summary>Fallback date year.</summary>
    private const int DefaultYear = 2000;

    /// <summary>Fallback label.</summary>
    private const string Fallback = "fallback";

    /// <summary>Previous date column.</summary>
    private const string PreviousDay = "previous_day";

    /// <summary>Next date column.</summary>
    private const string NextDay = "next_day";

    /// <summary>Previous label column.</summary>
    private const string PreviousLabel = "previous_label";

    /// <summary>Next label column.</summary>
    private const string NextLabel = "next_label";

    /// <summary>Last fixture label.</summary>
    private const string LastLabel = "b";

    /// <summary>CTAS keeps the input types even without rows or non-null values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptyAndAllNullInputsKeepDeclaredTypes()
    {
        var database = new Database();
        await database.ExecuteSqlAsync("CREATE TABLE source (id INTEGER, day DATE, label VARCHAR)", CancellationToken.None);
        await database.ExecuteSqlAsync($"CREATE TABLE empty_result AS {Projection}FROM source WHERE FALSE{Window}", CancellationToken.None);
        await Assert.That(await TypesAsync(database.Current, "empty_result")).IsEqualTo(ExpectedTypes);
        await Assert.That(await database.Current.QuerySql("SELECT * FROM empty_result", CancellationToken.None).ToArrayAsync()).IsEmpty();

        await database.ExecuteSqlAsync("INSERT INTO source VALUES (1, NULL, NULL), (2, NULL, NULL)", CancellationToken.None);
        await database.ExecuteSqlAsync($"CREATE TABLE null_result AS {Projection}FROM source{Window}", CancellationToken.None);
        await Assert.That(await TypesAsync(database.Current, "null_result")).IsEqualTo(ExpectedTypes);
        var rows = await database.Current.QuerySql("SELECT * FROM null_result ORDER BY id", CancellationToken.None).ToArrayAsync();
        const int rowCount = 2;
        await Assert.That(rows.Length).IsEqualTo(rowCount);
        foreach (var row in rows)
        {
            await Assert.That(row[PreviousDay]).IsEqualTo(new DateOnly(DefaultYear, 1, 1));
            await Assert.That(row[NextDay]).IsEqualTo(new DateOnly(DefaultYear, 1, 1));
            await Assert.That(row["first_day"]).IsNull();
            await Assert.That(row["last_day"]).IsNull();
            await Assert.That(row["second_day"]).IsNull();
            await Assert.That(row[PreviousLabel]).IsEqualTo(Fallback);
            await Assert.That(row[NextLabel]).IsEqualTo(Fallback);
            await Assert.That(row["first_label"]).IsNull();
            await Assert.That(row["last_label"]).IsNull();
            await Assert.That(row["second_label"]).IsNull();
        }
    }

    /// <summary>Non-null input and defaults retain date and text values through CTAS.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PopulatedInputPreservesNavigationValues()
    {
        var database = new Database();
        await database.ExecuteSqlAsync("CREATE TABLE source (id INTEGER, day DATE, label VARCHAR)", CancellationToken.None);
        await database.ExecuteSqlAsync("INSERT INTO source VALUES (1, DATE '2024-01-01', 'a'), (2, NULL, NULL), (3, DATE '2024-01-03', 'b')", CancellationToken.None);
        await database.ExecuteSqlAsync($"CREATE TABLE populated AS {Projection}FROM source{Window}", CancellationToken.None);
        await Assert.That(await TypesAsync(database.Current, "populated")).IsEqualTo(ExpectedTypes);
        var rows = await database.Current.QuerySql("SELECT * FROM populated ORDER BY id", CancellationToken.None).ToArrayAsync();
        const int rowCount = 3;
        const int year = 2024;
        const int thirdDay = 3;
        await Assert.That(rows.Length).IsEqualTo(rowCount);
        await Assert.That(rows[0][PreviousDay]).IsEqualTo(new DateOnly(DefaultYear, 1, 1));
        await Assert.That(rows[0][PreviousLabel]).IsEqualTo(Fallback);
        await Assert.That(rows[1][PreviousDay]).IsEqualTo(new DateOnly(year, 1, 1));
        await Assert.That(rows[1][PreviousLabel]).IsEqualTo("a");
        await Assert.That(rows[1][NextDay]).IsEqualTo(new DateOnly(year, 1, thirdDay));
        await Assert.That(rows[1][NextLabel]).IsEqualTo(LastLabel);
        await Assert.That(rows[2][NextDay]).IsEqualTo(new DateOnly(DefaultYear, 1, 1));
        await Assert.That(rows[2][NextLabel]).IsEqualTo(Fallback);
        foreach (var row in rows)
        {
            await Assert.That(row["first_day"]).IsEqualTo(new DateOnly(year, 1, 1));
            await Assert.That(row["last_day"]).IsEqualTo(new DateOnly(year, 1, thirdDay));
            await Assert.That(row["second_day"]).IsEqualTo(new DateOnly(year, 1, thirdDay));
            await Assert.That(row["first_label"]).IsEqualTo("a");
            await Assert.That(row["last_label"]).IsEqualTo(LastLabel);
            await Assert.That(row["second_label"]).IsEqualTo(LastLabel);
        }
    }

    /// <summary>Reads persisted declarations in column order.</summary>
    /// <param name="snapshot">Database snapshot.</param>
    /// <param name="table">CTAS table name.</param>
    /// <returns>Comma-separated type names.</returns>
    private static async Task<string> TypesAsync(DatabaseSnapshot snapshot, string table)
    {
        var row = await snapshot.QuerySql($"SELECT string_agg(type, ', ' ORDER BY cid) AS types FROM pragma_table_info('{table}')", CancellationToken.None).SingleAsync();
        return (string)row["types"]!;
    }
}
