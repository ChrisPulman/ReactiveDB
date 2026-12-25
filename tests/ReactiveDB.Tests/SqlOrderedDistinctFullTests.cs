// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks full ordered distinct results across input batches.</summary>
public sealed class SqlOrderedDistinctFullTests
{
    /// <summary>Plan for an ordered distinct query.</summary>
    private const string OrderedDistinct = "scan, distinct, sort, projection";

    /// <summary>Plan for a filtered ordered distinct query.</summary>
    private const string FilteredOrderedDistinct = "scan, filter, distinct, sort, projection";

    /// <summary>Checks nullable text, Boolean, and double keys in a mixed-direction full sort.</summary>
    /// <returns>The test completion task.</returns>
    [Test]
    public async Task CompoundKeysSortAfterDistinctAcrossBatches()
    {
        var database = await CreateDatabaseAsync();
        const string sql = "SELECT DISTINCT s, b, d FROM items ORDER BY s NULLS FIRST, b DESC NULLS LAST, d ASC";
        const string expected =
            "s=:;b=Boolean:True;d=Double:1.5;\n"
            + "s=:;b=:;d=:;\n"
            + "s=String:alpha;b=Boolean:True;d=Double:2.5;\n"
            + "s=String:alpha;b=Boolean:False;d=Double:-1.5;\n"
            + "s=String:beta;b=Boolean:False;d=:;\n"
            + "s=String:beta;b=:;d=Double:0.5;\n";
        var actual = await SqlVectorizedFixture.AssertEquivalentAsync(database, sql, OrderedDistinct);
        await Assert.That(actual).IsEqualTo(expected);
    }

    /// <summary>Checks filtering before distinct and a double-first full sort.</summary>
    /// <returns>The test completion task.</returns>
    [Test]
    public async Task FilteredCompoundKeysSortAfterDistinctAcrossBatches()
    {
        var database = await CreateDatabaseAsync();
        const string sql = "SELECT DISTINCT s, b, d FROM items WHERE id > 1024 ORDER BY d DESC NULLS LAST, s ASC NULLS LAST, b ASC NULLS FIRST";
        const string expected =
            "s=String:alpha;b=Boolean:True;d=Double:2.5;\n"
            + "s=:;b=Boolean:True;d=Double:1.5;\n"
            + "s=String:beta;b=:;d=Double:0.5;\n"
            + "s=String:alpha;b=Boolean:False;d=Double:-1.5;\n"
            + "s=String:beta;b=Boolean:False;d=:;\n"
            + "s=:;b=:;d=:;\n";
        var actual = await SqlVectorizedFixture.AssertEquivalentAsync(database, sql, FilteredOrderedDistinct);
        await Assert.That(actual).IsEqualTo(expected);
    }

    /// <summary>Creates repeated nullable compound keys spanning several batches.</summary>
    /// <returns>The populated database.</returns>
    private static async Task<Database> CreateDatabaseAsync()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE items (id INTEGER, s VARCHAR, b BOOLEAN, d DOUBLE)", CancellationToken.None);
        const string insert = """
            INSERT INTO items
            SELECT i,
                CASE WHEN i % 6 < 2 THEN NULL WHEN i % 6 < 4 THEN 'alpha' ELSE 'beta' END,
                CASE WHEN i % 6 = 0 OR i % 6 = 4 THEN NULL WHEN i % 6 = 1 OR i % 6 = 3 THEN TRUE ELSE FALSE END,
                CASE WHEN i % 6 = 0 OR i % 6 = 5 THEN NULL WHEN i % 6 = 1 THEN 1.5 WHEN i % 6 = 2 THEN -1.5 WHEN i % 6 = 3 THEN 2.5 ELSE 0.5 END
            FROM range(4097) r(i)
            """;
        _ = await database.ExecuteSqlAsync(insert, CancellationToken.None);
        return database;
    }
}
