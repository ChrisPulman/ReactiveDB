// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises array constructors and shape retention through query plans.</summary>
public sealed class ArrayValueTests
{
    /// <summary>SQL type label.</summary>
    private const string Label = "column_type";

    /// <summary>Checks array indexing and common numeric conversions.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Constructor()
    {
        const int two = 2;
        const string sql = "SELECT array_value(1,2)[1], array_value(NULL,1)[1], array_value(NULL)[1], "
            + "array_value(1,2::BIGINT)[1], array_value(1,2::DOUBLE)[1], array_value(1::REAL,2)[2], "
            + "array_value(1,2::REAL)[1], array_value(1::DOUBLE,2)[2], array_value(1,2.5)[1], "
            + "array_value(array_value(1,2),array_value(2,1))[2][2]";
        await GroupingAssertions.CheckAsync(sql, [[1, null, null, 1L, 1D, (float)two, 1F, (double)two, 1M, 1]]);
    }

    /// <summary>Checks inferred dimensions and subsequent writes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Dimensions()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE points AS SELECT array_value(1,2) AS pair, array_value(array_value(1,2)) AS matrix, [1,2] AS items", token);
        var rows = await db.Current.QuerySql("DESCRIBE points", token).ToArrayAsync(token);
        await Assert.That(rows[0][Label]).IsEqualTo("INTEGER[2]");
        await Assert.That(rows[1][Label]).IsEqualTo("INTEGER[2][1]");
        await Assert.That(rows[2][Label]).IsEqualTo("INTEGER[]");
        var before = db.Current;
        await Assert.That(async () => await db.ExecuteSqlAsync("INSERT INTO points VALUES ([1],[[1,2]],[])", token)).Throws<FormatException>();
        await Assert.That(db.Current).IsSameReferenceAs(before);
    }

    /// <summary>Retains explicit declarations for typed nulls and empty projections.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Declarations()
    {
        var db = new Database();
        var token = CancellationToken.None;
        const string query = "SELECT CAST(NULL AS INTEGER [ 3 ]) AS a, TRY_CAST(NULL AS DECIMAL(8,2)[2][]) AS b";
        _ = await db.ExecuteSqlAsync($"CREATE TABLE empty_points AS {query} WHERE FALSE", token);
        foreach (var sql in new[] { "DESCRIBE empty_points", $"DESCRIBE {query}" })
        {
            var rows = await db.Current.QuerySql(sql, token).ToArrayAsync(token);
            await Assert.That(rows[0][Label]).IsEqualTo("INTEGER[3]");
            await Assert.That(rows[1][Label]).IsEqualTo("DECIMAL(8,2)[2][]");
        }
    }

    /// <summary>Inconsistent child dimensions produce a variable inner list.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UnequalDimensions()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE ragged AS SELECT [array_value(1,2),array_value(1)] AS items", token);
        var row = await db.Current.QuerySql("DESCRIBE ragged", token).SingleAsync(token);
        await Assert.That(row[Label]).IsEqualTo("INTEGER[][]");
    }

    /// <summary>Rejects an empty constructor.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Empty() =>
        await Assert.That(static async () => await new Database().Current.QuerySql("SELECT array_value()", CancellationToken.None).SingleAsync()).Throws<FormatException>();
}
