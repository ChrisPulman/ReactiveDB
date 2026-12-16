// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Validates joined write binding and rejection before mutation.</summary>
public sealed class SqlMutationBindingTests
{
    /// <summary>Target supporting nullable keys.</summary>
    private const string CreateItems = "CREATE TABLE items (id INT)";

    /// <summary>Rejects incomplete clauses even when a token could be a table alias.</summary>
    /// <param name="sql">Invalid statement.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("DELETE FROM items WHERE")]
    [Arguments("DELETE FROM items USING")]
    [Arguments("DELETE FROM items USING items x WHERE")]
    [Arguments("DELETE FROM items USING items x, items y")]
    [Arguments("DELETE FROM items WHEER")]
    [Arguments("UPDATE items SET id = 2 FROM WHERE id = 1")]
    public async Task InvalidClausePreservesData(string sql)
    {
        var token = CancellationToken.None;
        var db = new Database();
        _ = await db.ExecuteSqlAsync(CreateItems, token);
        _ = await db.ExecuteSqlAsync("INSERT INTO items VALUES (1)", token);
        await Assert.That(async () => await db.ExecuteSqlAsync(sql, token)).Throws<FormatException>();
        await Assert.That(await db.Current.QuerySql("SELECT id FROM items", token).CountAsync(token)).IsEqualTo(1);
    }

    /// <summary>Rejects an unaliased self-join.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DuplicateAliasFails()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync(CreateItems, token);
        await Assert.That(async () => await db.ExecuteSqlAsync("DELETE FROM items USING items", token)).Throws<ArgumentException>();
    }

    /// <summary>Distinguishes direct reversed keys from general predicates.</summary>
    /// <param name="predicate">Bound condition.</param>
    /// <param name="expected">Expected number of deleted rows.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("code = id", 1L)]
    [Arguments("code IS NOT DISTINCT FROM id", 2L)]
    [Arguments("s.code = 1", 3L)]
    [Arguments("id = 1", 1L)]
    [Arguments("id = id", 2L)]
    public async Task MatchesKeys(string predicate, long expected)
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync(CreateItems, token);
        _ = await db.ExecuteSqlAsync("INSERT INTO items VALUES (1), (2), (NULL)", token);
        var sql = $"DELETE FROM items USING (VALUES (1), (NULL)) AS s(code) WHERE {predicate}";
        await Assert.That(await db.ExecuteSqlAsync(sql, token)).IsEqualTo(expected);
    }

    /// <summary>Skips quoted keywords and distinct comparisons while parsing assignments.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PreservesAssignmentExpressions()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE labels (flag BOOLEAN, label TEXT)", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO labels VALUES (false, 'old')", token);
        const string sql = "UPDATE labels t SET flag = t.label IS DISTINCT FROM 'new', label = 'FROM WHERE' WHERE t.flag = false RETURNING flag, label";
        var changed = await db.ExecuteReturningAsync(sql, token);
        await Assert.That(changed[0]["flag"] is true).IsTrue();
        await Assert.That(changed[0]["label"]).IsEqualTo("FROM WHERE");
    }
}
