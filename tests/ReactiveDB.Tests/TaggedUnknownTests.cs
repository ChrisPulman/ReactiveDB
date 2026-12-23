// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks unknown union members and null propagation during evaluation.</summary>
public sealed class TaggedUnknownTests
{
    /// <summary>Rejects implicit changes between tagged and untagged alternatives before branch evaluation.</summary>
    /// <param name="expression">Incompatible conditional expression.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("IF(TRUE, UNION_VALUE(a := 1), CAST('2025-01-01' AS DATE))")]
    [Arguments("IF(FALSE, CAST('2025-01-01' AS DATE), UNION_VALUE(a := 1))")]
    [Arguments("IF(TRUE, UNION_VALUE(a := 1), UNION_VALUE(a := UNION_VALUE(b := CAST('2025-01-01' AS DATE))))")]
    public async Task MixedAlternatives(string expression)
    {
        var query = $"SELECT {expression} AS item WHERE FALSE";
        await Assert.That(async () => await new Database().Current.QuerySql(query, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Unknown names on populated declared unions fail during enumeration.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UnknownConstantFailsDuringExecution()
    {
        var database = await Fixture();
        var query = database.Current.QuerySql("SELECT union_extract(choice, 'missing') AS value FROM choices WHERE id = 1", CancellationToken.None);
        await Assert.That(async () => await query.ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Dynamic inactive and unknown names remain distinct, including on a null source.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DynamicMemberAndNullSource()
    {
        var database = await Fixture();
        const string query = "SELECT union_extract(choice, member) AS value FROM choices WHERE id = ";
        var inactive = await database.Current.QuerySql($"{query}1", CancellationToken.None).SingleAsync();
        await Assert.That(inactive["value"]).IsNull();
        await Assert.That(async () => await database.Current.QuerySql($"{query}2", CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        var missingSource = await database.Current.QuerySql($"{query}3", CancellationToken.None).SingleAsync();
        await Assert.That(missingSource["value"]).IsNull();
    }

    /// <summary>An inferred single-member union still rejects an undeclared name.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UnknownInferredMember()
    {
        const string sql = "SELECT union_extract(union_value(a := 1), 'other') AS value";
        await Assert.That(static async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Creates active and null unions with dynamic member names.</summary>
    /// <returns>Fixture database.</returns>
    private static async Task<Database> Fixture()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE choices(id INTEGER, choice UNION(a INTEGER, b VARCHAR), member VARCHAR)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("INSERT INTO choices VALUES (1,union_value(a := 7),'B'), (2,union_value(a := 7),'missing'), (3,NULL,'missing')", CancellationToken.None);
        return database;
    }
}
