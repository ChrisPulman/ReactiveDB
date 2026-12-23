// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks ordinal text predicates whose operands are columns.</summary>
public sealed class VectorTextColumnsTests
{
    /// <summary>Plan for a filtered projection.</summary>
    private const string FilterProjection = "scan, filter, projection";

    /// <summary>Column comparisons respect ordinal matching, nulls, and negation.</summary>
    /// <param name="predicate">The text predicate under test.</param>
    /// <param name="expected">Expected identifiers in scan order.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("STARTS_WITH(s, p)", "id=Int32:0;\nid=Int32:4;\nid=Int32:5;\nid=Int32:9;\n")]
    [Arguments("PREFIX(s, p)", "id=Int32:0;\nid=Int32:4;\nid=Int32:5;\nid=Int32:9;\n")]
    [Arguments("ENDS_WITH(s, p)", "id=Int32:1;\nid=Int32:4;\nid=Int32:5;\nid=Int32:9;\n")]
    [Arguments("SUFFIX(s, p)", "id=Int32:1;\nid=Int32:4;\nid=Int32:5;\nid=Int32:9;\n")]
    [Arguments("CONTAINS(s, p)", "id=Int32:0;\nid=Int32:1;\nid=Int32:2;\nid=Int32:4;\nid=Int32:5;\nid=Int32:9;\n")]
    [Arguments("NOT STARTS_WITH(s, p)", "id=Int32:1;\nid=Int32:2;\nid=Int32:3;\n")]
    [Arguments("NOT ENDS_WITH(s, p)", "id=Int32:0;\nid=Int32:2;\nid=Int32:3;\n")]
    [Arguments("NOT CONTAINS(s, p)", "id=Int32:3;\n")]
    [Arguments("STARTS_WITH(s, s)", "id=Int32:0;\nid=Int32:1;\nid=Int32:2;\nid=Int32:3;\nid=Int32:4;\nid=Int32:5;\nid=Int32:7;\nid=Int32:9;\n")]
    [Arguments("ENDS_WITH(s, s)", "id=Int32:0;\nid=Int32:1;\nid=Int32:2;\nid=Int32:3;\nid=Int32:4;\nid=Int32:5;\nid=Int32:7;\nid=Int32:9;\n")]
    [Arguments("CONTAINS(s, s)", "id=Int32:0;\nid=Int32:1;\nid=Int32:2;\nid=Int32:3;\nid=Int32:4;\nid=Int32:5;\nid=Int32:7;\nid=Int32:9;\n")]
    [Arguments("NOT CONTAINS(s, s)", "")]
    public async Task ColumnPredicates(string predicate, string expected)
    {
        var database = await CreateAsync();
        var actual = await SqlVectorizedFixture.AssertEquivalentAsync(database, $"SELECT id FROM t WHERE {predicate}", FilterProjection);
        await Assert.That(actual).IsEqualTo(expected);
    }

    /// <summary>Aggregate-local masks independently honor both nullable operands.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task AggregateFiltersUseColumnOperands()
    {
        var database = await CreateAsync();
        const string sql = "SELECT COUNT(*) FILTER (WHERE PREFIX(s, p)) AS a, "
            + "COUNT(*) FILTER (WHERE SUFFIX(s, p)) AS b, "
            + "COUNT(*) FILTER (WHERE CONTAINS(s, p)) AS c, "
            + "COUNT(*) FILTER (WHERE NOT CONTAINS(s, p)) AS d FROM t";
        var actual = await SqlVectorizedFixture.AssertEquivalentAsync(database, sql, SqlVectorizedFixture.LocalAggregate);
        await Assert.That(actual).IsEqualTo("a=Int64:4;b=Int64:4;c=Int64:6;d=Int64:1;\n");
    }

    /// <summary>Creates matching, nonmatching, empty, case-distinct, and nullable operands.</summary>
    /// <returns>The input database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE t (id INTEGER, s VARCHAR, p VARCHAR)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync(
            "INSERT INTO t VALUES (0,'alphabet','alpha'),(1,'alphabet','bet'),(2,'alphabet','pha'),"
            + "(3,'Alpha','alpha'),(4,'abc',''),(5,'',''),(6,NULL,'a'),(7,'abc',NULL),"
            + "(8,NULL,NULL),(9,'abc','abc')", CancellationToken.None);
        return database;
    }
}
