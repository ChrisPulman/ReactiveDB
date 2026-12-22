// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies pattern predicates with unsupported bindings retain row execution.</summary>
public sealed class SqlVectorizedPatternCollationTests
{
    /// <summary>Checks executable pattern expressions agree across execution modes without lowering.</summary>
    /// <param name="predicate">Pattern predicate that requires the row engine.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("s COLLATE nocase LIKE 'X%'")]
    [Arguments("s COLLATE nocase ILIKE 'X%'")]
    [Arguments("s LIKE p")]
    [Arguments("s NOT LIKE p")]
    [Arguments("s ILIKE p")]
    [Arguments("s GLOB p")]
    [Arguments("s SIMILAR TO p")]
    [Arguments("s LIKE 'x!_%' ESCAPE e")]
    [Arguments("s ILIKE 'X!_%' ESCAPE e")]
    [Arguments("LOWER(s) LIKE 'x%'")]
    [Arguments("s LIKE LOWER(p)")]
    [Arguments("CASE WHEN k = 0 THEN s ELSE p END LIKE 'x%'")]
    public async Task UnsupportedPatternsRetainRowExecution(string predicate)
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE patterns (k INTEGER, s VARCHAR, p VARCHAR, e VARCHAR)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync(
            "INSERT INTO patterns VALUES (0, 'x_one', 'x%', '!'), (1, 'X_two', 'X%', '!'), "
            + "(2, 'other', 'other', '!'), (3, NULL, 'x%', '!'), (4, 'x_three', NULL, '!')",
            CancellationToken.None);
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(
            db,
            $"SELECT COUNT(*) AS matched FROM patterns WHERE {predicate}",
            SqlVectorizedFixture.None);
        await Assert.That(result.StartsWith('!')).IsFalse();
        await Assert.That(result).StartsWith("matched=");
    }
}
