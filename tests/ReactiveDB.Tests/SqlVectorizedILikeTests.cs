// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks lowered ordinal ILIKE selection against row execution.</summary>
public sealed class SqlVectorizedILikeTests
{
    /// <summary>Checks case folding, wildcards, Unicode scalars and null input for both polarities.</summary>
    /// <param name="predicate">Text selection predicate.</param>
    /// <param name="expected">Expected rendered identifiers in input order.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("s ILIKE 'a%c'", "id=Int32:2;\nid=Int32:3;\n")]
    [Arguments("s NOT ILIKE 'a%c'", "id=Int32:4;\nid=Int32:5;\nid=Int32:6;\nid=Int32:7;\nid=Int32:8;\nid=Int32:9;\nid=Int32:10;\nid=Int32:11;\nid=Int32:12;\nid=Int32:13;\n")]
    [Arguments("s ILIKE 'éCOLE%'", "id=Int32:5;\nid=Int32:6;\n")]
    [Arguments("s ILIKE '😀%'", "id=Int32:8;\nid=Int32:9;\nid=Int32:10;\n")]
    [Arguments("s ILIKE 'é%'", "id=Int32:5;\nid=Int32:6;\n")]
    [Arguments("s NOT ILIKE 'é%'", "id=Int32:2;\nid=Int32:3;\nid=Int32:4;\nid=Int32:7;\nid=Int32:8;\nid=Int32:9;\nid=Int32:10;\nid=Int32:11;\nid=Int32:12;\nid=Int32:13;\n")]
    [Arguments("s ILIKE '😀_'", "id=Int32:8;\nid=Int32:9;\n")]
    [Arguments("s ILIKE '_'", "id=Int32:10;\n")]
    [Arguments("s ILIKE ''", "id=Int32:11;\n")]
    [Arguments("s NOT ILIKE '%'", "")]
    public async Task OrdinalPatterns(string predicate, string expected)
    {
        var database = await CreateAsync();
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(
            database,
            $"SELECT id FROM t WHERE {predicate}",
            "scan, filter, projection");
        await Assert.That(result).IsEqualTo(expected);
    }

    /// <summary>Creates mixed-case, composed and decomposed Unicode, emoji and null text.</summary>
    /// <returns>Input database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE t (id INTEGER, s VARCHAR)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync(
            "INSERT INTO t VALUES (1,NULL),(2,'AbC'),(3,'abc'),(4,'ABCD'),(5,'éCOLE'),(6,'École'),"
            + "(7,'ecole'),(8,'😀a'),(9,'😀A'),(10,'😀'),(11,''),(12,'abc😀'),(13,'école')",
            CancellationToken.None);
        return database;
    }
}
