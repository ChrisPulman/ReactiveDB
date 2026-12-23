// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks row-specific nested-list dimensions in lateral relations.</summary>
public sealed class ListDimensionsLateralTests
{
    /// <summary>Second row identifier and generated position.</summary>
    private const int Two = 2;

    /// <summary>Third row identifier and generated position.</summary>
    private const int Three = 3;

    /// <summary>Empty-list row identifier.</summary>
    private const int EmptyId = 4;

    /// <summary>Null-list row identifier.</summary>
    private const int NullId = 5;

    /// <summary>Generates each selected dimension with ordinality restarted per outer row.</summary>
    /// <param name="outer">Whether a left join preserves empty and null inputs.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task CorrelatedDimensionsAndOrdinality(bool outer)
    {
        var database = new Database();
        var token = CancellationToken.None;
        _ = await database.ExecuteSqlAsync("CREATE TABLE t (id INTEGER, dimension INTEGER, items INTEGER[][])", token);
        _ = await database.ExecuteSqlAsync(
            "INSERT INTO t VALUES "
            + "(1,1,[[10,20,30],[40,50,60]]), (2,2,[[10,20,30],[40,50,60]]), "
            + "(3,2,[[7,8],[9,10]]), (4,1,[]), (5,1,NULL)",
            token);
        var join = outer ? "LEFT JOIN LATERAL" : "CROSS JOIN LATERAL";
        var on = outer ? " ON TRUE" : string.Empty;
        var sql = $"SELECT t.id, g.position, g.ordinal FROM t {join} generate_subscripts(t.items,t.dimension) WITH ORDINALITY g(position,ordinal){on} ORDER BY t.id,g.ordinal";
        var rows = await database.Current.QuerySql(sql, token).ToArrayAsync();
        (int Id, long? Position)[] expected = outer
            ? [(1, 1L), (1, Two), (Two, 1L), (Two, Two), (Two, Three), (Three, 1L), (Three, Two), (EmptyId, null), (NullId, null)]
            : [(1, 1L), (1, Two), (Two, 1L), (Two, Two), (Two, Three), (Three, 1L), (Three, Two)];
        await Assert.That(rows.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < expected.Length; index++)
        {
            await Assert.That(rows[index]["id"]).IsEqualTo(expected[index].Id);
            await Assert.That(rows[index]["position"]).IsEqualTo(expected[index].Position);
            await Assert.That(rows[index]["ordinal"]).IsEqualTo(expected[index].Position);
        }
    }
}
