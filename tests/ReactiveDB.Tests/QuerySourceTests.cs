// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks error propagation for SQL query source forms.</summary>
public sealed class QuerySourceTests
{
    /// <summary>Invalid conversions fail when evaluated in each query spelling.</summary>
    /// <param name="sql">A source form containing a failing conversion.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("SELECT CAST('bad' AS INTEGER) AS result FROM (VALUES (1)) t(a)")]
    [Arguments("FROM (VALUES (1)) t(a) SELECT CAST('bad' AS INTEGER) AS result")]
    [Arguments("FROM (VALUES (1)) t(a) WHERE CAST('bad' AS INTEGER) > a")]
    [Arguments("SELECT CAST('bad' AS INTEGER) AS result")]
    [Arguments("SELECT ARRAY(SELECT CAST(v AS INTEGER) FROM (VALUES ('1'), ('bad')) t(v)) AS items")]
    [Arguments("VALUES (CAST('bad' AS INTEGER))")]
    public async Task InvalidConversionsPropagate(string sql) =>
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();

    /// <summary>A rejected source row does not evaluate its invalid projected value.</summary>
    /// <param name="sql">Equivalent source and projection spelling.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("SELECT CAST(v AS INTEGER) AS result FROM (VALUES (1, '7'), (2, 'bad')) t(id, v) WHERE id = 1")]
    [Arguments("FROM (VALUES (1, '7'), (2, 'bad')) t(id, v) SELECT CAST(v AS INTEGER) AS result WHERE id = 1")]
    public async Task FilteringPrecedesProjection(string sql)
    {
        const int expected = 7;
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["result"]).IsEqualTo(expected);
    }
}
