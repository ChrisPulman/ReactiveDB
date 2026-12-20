// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks SQL prepared statement lifecycle and handle isolation.</summary>
public sealed class SqlPreparedStatementTests
{
    /// <summary>Scalar output alias.</summary>
    private const string ValueColumn = "value";

    /// <summary>First projected alias.</summary>
    private const string FirstColumn = "first";

    /// <summary>Second projected alias.</summary>
    private const string SecondColumn = "second";

    /// <summary>Two inserted rows and the second handle's distinguishing value.</summary>
    private const int Pair = 2;

    /// <summary>Checks positional binding, repeated placeholders, and zero argument execution.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task QueriesBindTypedArguments()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("PREPARE positional AS SELECT ? AS first, ? AS second", CancellationToken.None);
        const int expected = 7;
        var positional = await db.Current.QuerySql("EXECUTE positional(7, 'text')", CancellationToken.None).ToArrayAsync();
        await Assert.That(positional[0][FirstColumn]).IsEqualTo(expected);
        await Assert.That(positional[0][SecondColumn]).IsEqualTo("text");
        _ = await db.ExecuteSqlAsync("PREPARE repeated AS SELECT $1 AS first, $1 AS second", CancellationToken.None);
        var repeated = await db.Current.QuerySql("EXECUTE repeated('same')", CancellationToken.None).ToArrayAsync();
        await Assert.That(repeated[0][FirstColumn]).IsEqualTo("same");
        await Assert.That(repeated[0][SecondColumn]).IsEqualTo("same");
        _ = await db.ExecuteSqlAsync("PREPARE constant AS SELECT 7 AS value", CancellationToken.None);
        var constant = await db.Current.QuerySql("EXECUTE constant", CancellationToken.None).ToArrayAsync();
        await Assert.That(constant[0][ValueColumn]).IsEqualTo(expected);
        await Assert.That(await db.Current.QuerySql("EXECUTE constant()", CancellationToken.None).CountAsync()).IsEqualTo(1);
    }

    /// <summary>Checks SQL writes and transaction execution use the same prepared bindings.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task WritesAndTransactions()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE prepared_data (id INTEGER PRIMARY KEY, name VARCHAR)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("PREPARE add_row AS INSERT INTO prepared_data VALUES ($1, $2)", CancellationToken.None);
        await Assert.That(await db.ExecuteSqlAsync("EXECUTE add_row(1, 'first')", CancellationToken.None)).IsEqualTo(1L);
        _ = await db.WriteAsync(
            static async (transaction, cancellationToken) =>
            {
                await Assert.That(await transaction.ExecuteSqlAsync("EXECUTE add_row(2, 'second')", cancellationToken)).IsEqualTo(1L);
                _ = await transaction.ExecuteSqlAsync("PREPARE local_query AS SELECT name FROM prepared_data WHERE id = ?", cancellationToken);
                var rows = await transaction.QuerySql("EXECUTE local_query(2)", cancellationToken).ToArrayAsync(cancellationToken);
                await Assert.That(rows[0]["name"]).IsEqualTo(SecondColumn);
                _ = await transaction.ExecuteSqlAsync("DEALLOCATE local_query", cancellationToken);
            },
            CancellationToken.None);
        await Assert.That(await db.Current.QuerySql("SELECT * FROM prepared_data", CancellationToken.None).CountAsync()).IsEqualTo(Pair);
    }

    /// <summary>Checks duplicate registration, unknown names, deallocation, and handle boundaries.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task LifecycleErrorsAndHandleIsolation()
    {
        var first = new Database();
        var second = new Database();
        _ = await first.ExecuteSqlAsync("PREPARE item AS SELECT ? AS value", CancellationToken.None);
        await Assert.That(async () => await first.ExecuteSqlAsync("PREPARE item AS SELECT 1 AS value", CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(async () => await second.Current.QuerySql("EXECUTE item(1)", CancellationToken.None).ToArrayAsync()).Throws<InvalidOperationException>();
        _ = await second.ExecuteSqlAsync("PREPARE item AS SELECT 2 AS value", CancellationToken.None);
        _ = await first.ExecuteSqlAsync("DEALLOCATE PREPARE item", CancellationToken.None);
        await Assert.That(async () => await first.Current.QuerySql("EXECUTE item(1)", CancellationToken.None).ToArrayAsync()).Throws<InvalidOperationException>();
        await Assert.That(async () => await first.ExecuteSqlAsync("DEALLOCATE item", CancellationToken.None)).Throws<InvalidOperationException>();
        var rows = await second.Current.QuerySql("EXECUTE item", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows[0][ValueColumn]).IsEqualTo(Pair);
        _ = await second.ExecuteSqlAsync("DEALLOCATE item", CancellationToken.None);
        await Assert.That(async () => await second.ExecuteSqlAsync("EXECUTE item", CancellationToken.None)).Throws<InvalidOperationException>();
    }

    /// <summary>Declared types convert values before binding and preserve nulls.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DeclaredTypes()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("PREPARE p (INTEGER, VARCHAR) AS SELECT $2 AS label, $1 AS id;", CancellationToken.None);
        var result = await db.Current.QuerySql("EXECUTE P('1', NULL);", CancellationToken.None).SingleAsync();
        await Assert.That(result["id"]).IsEqualTo(1);
        await Assert.That(result["label"]).IsNull();
        await Assert.That(async () => await db.ExecuteSqlAsync("PREPARE bad (INTEGER) AS SELECT $1, $2", CancellationToken.None)).Throws<FormatException>();
        await Assert.That(async () => await db.ExecuteSqlAsync("PREPARE bad (INTEGER) AS SELECT $item", CancellationToken.None)).Throws<FormatException>();
        await Assert.That(async () => await db.ExecuteSqlAsync("PREPARE bad", CancellationToken.None)).Throws<FormatException>();
    }

    /// <summary>Named parameters, nested expressions and retained invocations.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NamedExecution()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("SET VARIABLE x = 'a,b'", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("PREPARE labels AS SELECT $a AS first, $b AS second", CancellationToken.None);
        var rows = db.Current.QuerySql("EXECUTE labels(b := coalesce(NULL, 'second'), a := getvariable('x'))", CancellationToken.None);
        await Assert.That(() => db.Current.QuerySql("EXECUTE labels(1, 2)", CancellationToken.None)).Throws<FormatException>();
        await Assert.That(() => db.Current.QuerySql("EXECUTE labels(a := 1, a := 2)", CancellationToken.None)).Throws<FormatException>();
        _ = await db.ExecuteSqlAsync("DEALLOCATE labels", CancellationToken.None);
        var row = await rows.SingleAsync();
        await Assert.That(row[FirstColumn]).IsEqualTo("a,b");
        await Assert.That(row[SecondColumn]).IsEqualTo(SecondColumn);
    }

    /// <summary>Reads created together do not share argument slots or leak them to the caller.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ConcurrentArguments()
    {
        const int readers = 32;
        var db = new Database();
        _ = await db.ExecuteSqlAsync("PREPARE echo AS SELECT $1 AS id", CancellationToken.None);
        var queries = new Task<IReadOnlyDictionary<string, object?>>[readers];
        for (var i = 0; i < readers; i++)
        {
            queries[i] = db.Current.QuerySql($"EXECUTE echo({i})", CancellationToken.None).SingleAsync().AsTask();
        }

        var rows = await Task.WhenAll(queries);
        for (var i = 0; i < readers; i++)
        {
            await Assert.That(rows[i]["id"]).IsEqualTo(i);
        }

        await Assert.That(static () => BoundSqlParameters.Resolve("$1")).Throws<FormatException>();
    }

    /// <summary>RETURNING retains parameter values while staged mutations run.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PreparedReturning()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE items (item INTEGER)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("PREPARE put AS INSERT INTO items VALUES (?) RETURNING item", CancellationToken.None);
        var rows = await db.ExecuteReturningAsync("EXECUTE put(1)", CancellationToken.None);
        await Assert.That(rows[0]["item"]).IsEqualTo(1);
        await Assert.That(async () => await db.ExecuteSqlAsync("EXECUTE put()", CancellationToken.None)).Throws<ArgumentException>();
    }
}
