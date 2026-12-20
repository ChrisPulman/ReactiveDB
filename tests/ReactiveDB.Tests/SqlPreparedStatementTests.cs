// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using TUnit.Assertions;
using TUnit.Core;

namespace ReactiveDB.Tests;

/// <summary>Checks SQL prepared statement lifecycle and handle isolation.</summary>
public class SqlPreparedStatementTests
{
    /// <summary>Checks positional binding, repeated placeholders, and zero argument execution.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task QueriesBindTypedArguments()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("PREPARE positional AS SELECT ? AS first, ? AS second", default);
        var positional = await db.Current.QuerySql("EXECUTE positional(7, 'text')", default).ToArrayAsync();
        await Assert.That(positional[0]["first"]).IsEqualTo(7L);
        await Assert.That(positional[0]["second"]).IsEqualTo("text");
        _ = await db.ExecuteSqlAsync("PREPARE repeated AS SELECT $1 AS first, $1 AS second", default);
        var repeated = await db.Current.QuerySql("EXECUTE repeated('same')", default).ToArrayAsync();
        await Assert.That(repeated[0]["first"]).IsEqualTo("same");
        await Assert.That(repeated[0]["second"]).IsEqualTo("same");
        _ = await db.ExecuteSqlAsync("PREPARE constant AS SELECT 7 AS value", default);
        var constant = await db.Current.QuerySql("EXECUTE constant", default).ToArrayAsync();
        await Assert.That(constant[0]["value"]).IsEqualTo(7L);
        await Assert.That(await db.Current.QuerySql("EXECUTE constant()", default).CountAsync()).IsEqualTo(1);
    }

    /// <summary>Checks SQL writes and transaction execution use the same prepared bindings.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task WritesAndTransactions()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE prepared_data (id INTEGER PRIMARY KEY, name VARCHAR)", default);
        _ = await db.ExecuteSqlAsync("PREPARE add_row AS INSERT INTO prepared_data VALUES ($1, $2)", default);
        await Assert.That(await db.ExecuteSqlAsync("EXECUTE add_row(1, 'first')", default)).IsEqualTo(1L);
        _ = await db.WriteAsync(
            async (transaction, cancellationToken) =>
            {
                await Assert.That(await transaction.ExecuteSqlAsync("EXECUTE add_row(2, 'second')", cancellationToken)).IsEqualTo(1L);
                _ = await transaction.ExecuteSqlAsync("PREPARE local_query AS SELECT name FROM prepared_data WHERE id = ?", cancellationToken);
                var rows = await transaction.QuerySql("EXECUTE local_query(2)", cancellationToken).ToArrayAsync(cancellationToken);
                await Assert.That(rows[0]["name"]).IsEqualTo("second");
                _ = await transaction.ExecuteSqlAsync("DEALLOCATE local_query", cancellationToken);
            },
            default);
        await Assert.That(await db.Current.QuerySql("SELECT * FROM prepared_data", default).CountAsync()).IsEqualTo(2);
    }

    /// <summary>Checks duplicate registration, unknown names, deallocation, and handle boundaries.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task LifecycleErrorsAndHandleIsolation()
    {
        var first = new Database();
        var second = new Database();
        _ = await first.ExecuteSqlAsync("PREPARE item AS SELECT ? AS value", default);
        await Assert.That(async () => await first.ExecuteSqlAsync("PREPARE item AS SELECT 1 AS value", default)).Throws<InvalidOperationException>();
        await Assert.That(async () => await second.Current.QuerySql("EXECUTE item(1)", default).ToArrayAsync()).Throws<InvalidOperationException>();
        _ = await second.ExecuteSqlAsync("PREPARE item AS SELECT 2 AS value", default);
        _ = await first.ExecuteSqlAsync("DEALLOCATE PREPARE item", default);
        await Assert.That(async () => await first.Current.QuerySql("EXECUTE item(1)", default).ToArrayAsync()).Throws<InvalidOperationException>();
        await Assert.That(async () => await first.ExecuteSqlAsync("DEALLOCATE item", default)).Throws<InvalidOperationException>();
        var rows = await second.Current.QuerySql("EXECUTE item", default).ToArrayAsync();
        await Assert.That(rows[0]["value"]).IsEqualTo(2L);
        _ = await second.ExecuteSqlAsync("DEALLOCATE item", default);
        await Assert.That(async () => await second.ExecuteSqlAsync("EXECUTE item", default)).Throws<InvalidOperationException>();
    }
}
