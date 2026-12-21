// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks adjacent literal normalization across parameter binding boundaries.</summary>
public sealed class SqlAdjacentParameterTests
{
    /// <summary>Literal fragments containing inert placeholder spellings.</summary>
    private const string Query = "SELECT '? $2'\n' @fake' AS literal, $1 AS supplied, 'left'\r\n'right' AS neighbor";

    /// <summary>Expected concatenated placeholder text.</summary>
    private const string Literal = "? $2 @fake";

    /// <summary>External text containing SQL syntax which must remain a value.</summary>
    private const string Value = "payload'; SELECT $9; -- ?";

    /// <summary>Expected independently evaluated neighboring literal.</summary>
    private const string Neighbor = "leftright";

    /// <summary>Binding preserves fragment contents and the independent external value.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ParameterApiPreservesAdjacentFragments()
    {
        var template = SqlParameters.Prepare(Query);
        var row = await template.Bind(Value).Query(new Database().Current, CancellationToken.None).SingleAsync();
        await Assert.That(row["literal"]).IsEqualTo(Literal);
        await Assert.That(row["supplied"]).IsEqualTo(Value);
        await Assert.That(row["neighbor"]).IsEqualTo(Neighbor);
    }

    /// <summary>SQL preparation preserves fragments while execution binds a separate string argument.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SqlPreparePreservesAdjacentFragments()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync($"PREPARE adjacent AS {Query}", CancellationToken.None);
        var row = await database.Current.QuerySql("EXECUTE adjacent('payload''; SELECT $9; -- ?')", CancellationToken.None).SingleAsync();
        await Assert.That(row["literal"]).IsEqualTo(Literal);
        await Assert.That(row["supplied"]).IsEqualTo(Value);
        await Assert.That(row["neighbor"]).IsEqualTo(Neighbor);
    }

    /// <summary>A parameter cannot turn into an implicitly concatenated neighboring literal.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BoundValueDoesNotBecomeAdjacentLiteral()
    {
        var template = SqlParameters.Prepare("SELECT $1\n'neighbor'");
        await Assert.That(async () => await template.Bind(Value).Query(new Database().Current, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }
}
