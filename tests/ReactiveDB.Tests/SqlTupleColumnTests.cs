// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks declared tuple columns through SQL statements.</summary>
public sealed class SqlTupleColumnTests
{
    /// <summary>First projected tuple member.</summary>
    private const string First = "first";

    /// <summary>Second projected tuple member.</summary>
    private const string Second = "second";

    /// <summary>Tuple table declaration.</summary>
    private const string Create = "CREATE TABLE tuples (id INTEGER PRIMARY KEY, pair TUPLE(INTEGER, VARCHAR))";

    /// <summary>Checks positional conversion and distinguishes a null tuple from a null member.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InsertAndExtract()
    {
        const int rowCount = 3;
        const int converted = 7;
        const int second = 9;
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync(Create, token);
        _ = await db.ExecuteSqlAsync("INSERT INTO tuples VALUES (1, ROW('7', 'first')), (2, ROW(9, NULL)), (3, NULL)", token);
        const string sql = "SELECT pair AS value, pair[1] AS first, struct_extract(pair, 2) AS second, "
            + "struct_extract_at(pair, 1) AS extracted FROM tuples ORDER BY id";
        var rows = await db.Current.QuerySql(sql, token).ToArrayAsync(token);
        await Assert.That(rows.Length).IsEqualTo(rowCount);
        await Assert.That(rows[0][First]).IsEqualTo(converted);
        await Assert.That(rows[0]["extracted"]).IsEqualTo(converted);
        await Assert.That(rows[0][Second]).IsEqualTo(First);
        await Assert.That(rows[1]["value"]).IsNotNull();
        await Assert.That(rows[1][First]).IsEqualTo(second);
        await Assert.That(rows[1][Second]).IsNull();
        await Assert.That(rows[2]["value"]).IsNull();
        await Assert.That(rows[2][First]).IsNull();
        await Assert.That(rows[2][Second]).IsNull();
        await Assert.That(rows[2]["extracted"]).IsNull();
    }

    /// <summary>Rejects malformed tuple values without changing the database.</summary>
    /// <param name="value">Invalid tuple expression.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("ROW(1)")]
    [Arguments("ROW(1, 'x', 3)")]
    [Arguments("ROW('not-an-integer', 'x')")]
    public async Task InvalidValuesAreAtomic(string value)
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync(Create, token);
        _ = await db.ExecuteSqlAsync("INSERT INTO tuples VALUES (1, ROW(7, 'kept'))", token);
        var before = db.Current;
        await Assert.That(async () => await db.ExecuteSqlAsync($"INSERT INTO tuples VALUES (2, {value})", token)).Throws<FormatException>();
        await Assert.That(db.Current).IsSameReferenceAs(before);
        var row = await db.Current.QuerySql("SELECT pair[1] AS first, pair[2] AS second FROM tuples", token).SingleAsync(token);
        const int kept = 7;
        await Assert.That(row[First]).IsEqualTo(kept);
        await Assert.That(row[Second]).IsEqualTo("kept");
    }
}
