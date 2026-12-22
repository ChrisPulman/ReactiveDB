// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks lowered LIKE escape predicates against row execution.</summary>
public sealed class SqlVectorizedEscapeTests
{
    /// <summary>Literal escapes retain wildcard, case, negation and null semantics.</summary>
    /// <param name="predicate">Predicate with a literal pattern and escape.</param>
    /// <param name="count">Expected number of selected rows.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("s LIKE 'a!%c' ESCAPE '!'", 1)]
    [Arguments("s ILIKE 'a!%c' ESCAPE '!'", 2)]
    [Arguments("s NOT LIKE 'a!%c' ESCAPE '!'", 7)]
    [Arguments("s NOT ILIKE 'a!%c' ESCAPE '!'", 6)]
    [Arguments("s LIKE 'a!_c' ESCAPE '!'", 1)]
    [Arguments("s LIKE 'a!!c' ESCAPE '!'", 1)]
    [Arguments("s LIKE 'a%c' ESCAPE ''", 6)]
    [Arguments("s LIKE 'a😀%c' ESCAPE '😀'", 1)]
    [Arguments("s LIKE 'a😀😀c' ESCAPE '😀'", 1)]
    public async Task LiteralEscapeMatchesRowEngine(string predicate, int count)
    {
        var db = await CreateAsync();
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(
            db,
            $"SELECT COUNT(*) AS c FROM t WHERE {predicate}",
            SqlVectorizedFixture.FilteredAggregate);
        await Assert.That(result).IsEqualTo($"c=Int64:{count};\n");
    }

    /// <summary>Creates values that distinguish escaped wildcards, marker characters, case and nulls.</summary>
    /// <returns>Database containing the fixture.</returns>
    private static async Task<Database> CreateAsync()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (s VARCHAR)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync(
            "INSERT INTO t VALUES ('a%c'), ('A%C'), ('a_c'), ('a!c'), ('abc'), ('a😀c'), ('axc'), (''), (NULL)",
            CancellationToken.None);
        return db;
    }
}
