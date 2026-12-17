// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks unary age uses the transaction calendar date.</summary>
public sealed class UnaryAgeTests
{
    /// <summary>Compares unary age with its explicit two-argument form.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task CalendarDate()
    {
        const string actual = "actual";
        const string expected = "expected";
        const string sql = "SELECT age(DATE '2020-02-29') AS actual, age(today(),DATE '2020-02-29') AS expected, age(NULL) AS missing";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row[actual]).IsEqualTo(row[expected]);
        await Assert.That(row["missing"]).IsNull();
        var columns = new Dictionary<string, Func<DateTime, object?>> { ["v"] = static v => v };
        var input = new[] { new DateTime(2020, 2, 29, 12, 0, 0, DateTimeKind.Utc) }.ToAsyncEnumerable();
        var mapped = await input.QuerySql("SELECT age(v) AS actual, age(today(),v) AS expected FROM inputs", columns).SingleAsync();
        await Assert.That(mapped[actual]).IsEqualTo(mapped[expected]);
        const string nested = "SELECT age(v) AS actual, age(today(),v) AS expected FROM (SELECT DATE '2020-02-29' AS v) q";
        var result = await new Database().Current.QuerySql(nested, CancellationToken.None).SingleAsync();
        await Assert.That(result[actual]).IsEqualTo(result[expected]);
    }

    /// <summary>Captures a clock for an otherwise clock-free query.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Standalone()
    {
        var query = new Database().Current.QuerySql("SELECT age(DATE '2020-02-29') AS v", CancellationToken.None);
        var first = await query.SingleAsync();
        await Assert.That(first["v"]).IsTypeOf<Interval>();
        await Assert.That((await query.SingleAsync())["v"]).IsEqualTo(first["v"]);
    }

    /// <summary>Rejects invalid arguments and arity.</summary>
    /// <param name="sql">Invalid query.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("SELECT age()")]
    [Arguments("SELECT age(1)")]
    [Arguments("SELECT age(NULL,NULL,NULL)")]
    public async Task Invalid(string sql) =>
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
}
