// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
namespace ReactiveDB.Tests;

/// <summary>Checks streaming repeated rows and their schemas.</summary>
public sealed class SqlRepeatRowTests
{
    /// <summary>First generated field name.</summary>
    private const string FirstColumn = "column0";

    /// <summary>Checks cardinality across filters, joins, aliases and large inputs.</summary>
    /// <param name="sql">Statement.</param>
    /// <param name="count">Expected cardinality.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("SELECT * FROM repeat_row(1, 'a', NULL, num_rows=2)", 2)]
    [Arguments("SELECT * FROM repeat_row(1, num_rows:=0)", 0)]
    [Arguments("SELECT * FROM repeat_row(1, num_rows=9223372036854775807) LIMIT 1", 1)]
    [Arguments("SELECT x FROM repeat_row(2, num_rows=2) AS t(x) WHERE x=2 ORDER BY x", 2)]
    [Arguments("SELECT a.x FROM repeat_row(2, num_rows=2) AS a(x) JOIN repeat_row(2, num_rows=2) AS b(y) ON a.x=b.y", 4)]
    [Arguments("SELECT * FROM repeat_row(1, num_rows=2) WHERE column0=0", 0)]
    public async Task Cardinality(string sql, int count)
    {
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(count);
    }

    /// <summary>Preserves typed cells, nulls and quoted function names.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task Cells()
    {
        const long expected = 7;
        var row = await new Database().Current.QuerySql("SELECT * FROM repeat_row(CAST(7 AS BIGINT), 'repeat_row(', NULL, true, num_rows=1)", CancellationToken.None).SingleAsync();
        await Assert.That(row[FirstColumn]).IsEqualTo(expected);
        await Assert.That(row["column1"]).IsEqualTo("repeat_row(");
        await Assert.That(row["column2"]).IsNull();
        await Assert.That((bool)row["column3"]!).IsTrue();
        await Assert.That(SqlRepeatRow.Rewrite("SELECT \"repeat_row\" FROM t")).IsEqualTo("SELECT \"repeat_row\" FROM t");
    }

    /// <summary>Rejects malformed arguments.</summary>
    /// <param name="sql">Invalid statement.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("SELECT * FROM repeat_row()")]
    [Arguments("SELECT * FROM repeat_row(num_rows=1)")]
    [Arguments("SELECT * FROM repeat_row(1, 2)")]
    [Arguments("SELECT * FROM repeat_row(1, num_rows=-1)")]
    [Arguments("SELECT * FROM repeat_row(1, num_rows=NULL)")]
    [Arguments("SELECT * FROM repeat_row(1, num_rows=9223372036854775808)")]
    [Arguments("SELECT repeat_row(1, num_rows=1)")]
    public async Task Invalid(string sql) => await Assert.That(() => SqlRepeatRow.Rewrite(sql)).Throws<FormatException>();

    /// <summary>Captures volatile fields once and rejects generated source column references.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task Capture()
    {
        var rows = await new Database().Current.QuerySql("SELECT * FROM repeat_row(uuid(), num_rows=2)", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows[0][FirstColumn]).IsEqualTo(rows[1][FirstColumn]);
        await Assert.That(static async () => await new Database().Current.QuerySql("SELECT * FROM repeat_row(range, num_rows=2)", CancellationToken.None).ToArrayAsync()).Throws<ArgumentException>();
        await Assert.That(static () => SqlRepeatRow.Rewrite("SELECT * FROM range(2) r(i) JOIN repeat_row(r.i, num_rows=1) t(x) ON r.i=t.x")).Throws<ArgumentException>();
        await Assert.That(static () => SqlRepeatRow.Rewrite("SELECT * FROM repeat_row(repeat_row(1, num_rows=1), num_rows=1)")).Throws<ArgumentException>();
        var count = await new Database().ExecuteSqlAsync("CREATE TABLE t AS SELECT * FROM repeat_row(42, num_rows=2)", CancellationToken.None);
        const long expected = 2;
        await Assert.That(count).IsEqualTo(expected);
    }

    /// <summary>Validates null text and observes query cancellation.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task Cancellation()
    {
        await Assert.That(static () => SqlRepeatRow.Rewrite(null!)).Throws<ArgumentNullException>();
        using var cancellation = new CancellationTokenSource();
        var rows = new Database().Current.QuerySql("SELECT * FROM repeat_row(1, num_rows=1000000)", cancellation.Token);
        await using var cursor = rows.GetAsyncEnumerator();
        await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        await cancellation.CancelAsync();
        await Assert.That(async () => await cursor.MoveNextAsync()).Throws<OperationCanceledException>();
    }

    /// <summary>Keeps field declarations when no repeated row is produced.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task EmptySchema()
    {
        var rows = await new Database().Current.QuerySql("DESCRIBE SELECT * FROM repeat_row(CAST(7 AS BIGINT), 'a', num_rows=0)", CancellationToken.None).ToArrayAsync();
        const int fields = 2;
        await Assert.That(rows.Length).IsEqualTo(fields);
        await Assert.That(rows[0]["column_name"]).IsEqualTo(FirstColumn);
        await Assert.That(rows[0]["column_type"]).IsEqualTo("BIGINT");
        await Assert.That(rows[1]["column_name"]).IsEqualTo("column1");
        await Assert.That(rows[1]["column_type"]).IsEqualTo("VARCHAR");
        await Assert.That(static () => SqlRepeatRow.Rewrite("SELECT * FROM repeat_row(1, num_rows=0")).Throws<FormatException>();
    }
}
