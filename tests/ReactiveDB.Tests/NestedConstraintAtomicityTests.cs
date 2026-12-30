// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks that a well-formed nested row that violates a constraint undoes the whole statement (NESTED-20).</summary>
public sealed class NestedConstraintAtomicityTests
{
    /// <summary>Values stored before the rejected statement.</summary>
    private const string Before = "id=Int32:1;a=Int32:1;b=String:one;tag=String:i;n=Int32:1;first=Int32:1;code=String:u1;";

    /// <summary>Statement whose first row is valid.</summary>
    private const string ValidRow = "INSERT INTO items VALUES (2, ROW(2, 'two'), union_value(i := 2), {'n': [2]}, 'u2')";

    /// <summary>A valid first row does not become visible when a later row violates a constraint.</summary>
    /// <param name="sql">Rejected statement.</param>
    /// <param name="message">Exact diagnostic.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments($"{ValidRow}, (1, ROW(3, 'three'), union_value(i := 3), {{'n': [3]}}, 'u3')", "Duplicate primary key.")]
    [Arguments($"{ValidRow}, (3, ROW(3, 'three'), union_value(i := 1), {{'n': [3]}}, 'u3')", "Duplicate value for UNIQUE (choice).")]
    [Arguments($"{ValidRow}, (3, ROW(3, 'three'), union_value(i := 3), {{'n': [3]}}, 'u2')", "Duplicate value for UNIQUE (code).")]
    [Arguments($"{ValidRow}, (3, NULL, union_value(i := 3), {{'n': [3]}}, 'u3')", "Column 'pair' cannot be null.")]
    [Arguments($"{ValidRow}, (3, ROW(-3, 'three'), union_value(i := 3), {{'n': [3]}}, 'u3')", "Row violates a CHECK constraint.")]
    [Arguments($"{ValidRow}, (3, ROW(3, 'three'), union_value(i := 3), {{'n': [3, 4, 5]}}, 'u3')", "Row violates a CHECK constraint.")]
    [Arguments("UPDATE items SET pair = ROW(-1, 'changed'), code = 'changed'", "Row violates a CHECK constraint.")]
    public async Task LaterViolationKeepsSnapshot(string sql, string message)
    {
        var token = CancellationToken.None;
        var database = new Database();
        _ = await database.ExecuteSqlAsync(
            "CREATE TABLE items (id INTEGER PRIMARY KEY, pair TUPLE(INTEGER, VARCHAR) NOT NULL, choice UNION(i INTEGER, s VARCHAR) UNIQUE, "
            + "rec STRUCT(n INTEGER[]), code VARCHAR UNIQUE, CHECK (pair[1] > 0), CHECK (len(rec.n) < 3))",
            token);
        _ = await database.ExecuteSqlAsync("INSERT INTO items VALUES (1, ROW(1, 'one'), union_value(i := 1), {'n': [1]}, 'u1')", token);
        var snapshot = database.Current;
        var version = snapshot.Version;

        var error = await Assert.That(async () => await database.ExecuteSqlAsync(sql, token)).Throws<InvalidOperationException>();
        await Assert.That(error!.Message).IsEqualTo(message);
        await Assert.That(database.Current).IsSameReferenceAs(snapshot);
        await Assert.That(database.Current.Version).IsEqualTo(version);
        await Assert.That(await TransferRoot.RowsAsync(
            database.Current,
            "SELECT id, pair[1] AS a, pair[2] AS b, union_tag(choice) AS tag, union_extract(choice, 'i') AS n, rec.n[1] AS first, code FROM items"))
            .IsEquivalentTo([Before]);

        // The rejected keys were not reserved, so a corrected statement can use them.
        await Assert.That(await database.ExecuteSqlAsync(ValidRow, token)).IsEqualTo(1L);
    }
}
