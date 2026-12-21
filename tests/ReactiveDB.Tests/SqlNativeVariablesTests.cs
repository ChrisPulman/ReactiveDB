// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks the native user-session variable catalog.</summary>
public sealed class SqlNativeVariablesTests
{
    /// <summary>Value column name.</summary>
    private const string Value = "value";

    /// <summary>Logical type column name.</summary>
    private const string LogicalType = "logical_type";

    /// <summary>Only explicit variables are listed, including nulls and reset values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ListsVariablesAndReset()
    {
        const int expectedCount = 3;
        const int expectedValue = 42;
        const int remainingCount = 2;
        var db = new Database();
        var token = CancellationToken.None;
        const string sql = "SELECT name, value, logical_type FROM reactivedb_variables() ORDER BY name";
        await Assert.That(await db.Current.QuerySql(sql, token).ToArrayAsync(token)).IsEmpty();
        _ = await db.ExecuteSqlAsync("SET VARIABLE amount = 42", token);
        _ = await db.ExecuteSqlAsync("SET VARIABLE label = 'hello'", token);
        _ = await db.ExecuteSqlAsync("SET VARIABLE empty = NULL", token);
        var rows = await db.Current.QuerySql(sql, token).ToArrayAsync(token);
        await Assert.That(rows.Length).IsEqualTo(expectedCount);
        await Assert.That(rows[0]["name"]).IsEqualTo("amount");
        await Assert.That(rows[0][Value]).IsEqualTo(expectedValue);
        await Assert.That(rows[0][LogicalType]).IsEqualTo("INTEGER");
        await Assert.That(rows[1]["name"]).IsEqualTo("empty");
        await Assert.That(rows[1][Value]).IsNull();
        await Assert.That(rows[1][LogicalType]).IsNull();
        await Assert.That(rows[2][Value]).IsEqualTo("hello");
        await Assert.That(rows[2][LogicalType]).IsEqualTo("VARCHAR");
        _ = await db.ExecuteSqlAsync("RESET VARIABLE amount", token);
        var remaining = await db.Current.QuerySql(sql, token).ToArrayAsync(token);
        await Assert.That(remaining.Length).IsEqualTo(remainingCount);
        await Assert.That(await new Database().Current.QuerySql(sql, token).ToArrayAsync(token)).IsEmpty();
    }

    /// <summary>Rows capture the session at transaction query creation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TransactionQueryCapturesVariables()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("SET VARIABLE answer = 1", token);
        _ = await db.WriteAsync(
            static async (transaction, cancellationToken) =>
            {
                const int updatedValue = 2;
                var query = transaction.QuerySql("SELECT value FROM reactivedb_variables() WHERE name = 'answer'", cancellationToken);
                _ = await transaction.ExecuteSqlAsync("SET VARIABLE answer = 2", cancellationToken);
                var captured = await query.SingleAsync(cancellationToken);
                await Assert.That(captured[Value]).IsEqualTo(1);
                var current = await transaction.QuerySql("SELECT value FROM reactivedb_variables() WHERE name = 'answer'", cancellationToken).SingleAsync(cancellationToken);
                await Assert.That(current[Value]).IsEqualTo(updatedValue);
            },
            token);
    }
}
