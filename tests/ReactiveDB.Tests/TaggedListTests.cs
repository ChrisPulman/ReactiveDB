// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks recursive tagged union promotion through collection payloads.</summary>
public sealed class TaggedListTests
{
    /// <summary>Promotes list and array union payloads before duplicate elimination.</summary>
    /// <param name="suffix">Collection dimension.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("[]")]
    [Arguments("[2]")]
    public async Task UnionCollectionPayloadWidens(string suffix)
    {
        var query = $"SELECT CAST(UNION_VALUE(items := [1,NULL]) AS UNION(items INTEGER{suffix}, other VARCHAR)) AS v "
            + $"UNION SELECT CAST(UNION_VALUE(items := [1,NULL]) AS UNION(items BIGINT{suffix}, other VARCHAR)) AS v";
        var db = new Database();
        var select = $"SELECT UNION_TAG(v) AS tag, UNION_EXTRACT(v,'items')[1] AS first, UNION_EXTRACT(v,'items')[2] AS missing FROM ({query}) t";
        var rows = await db.Current.QuerySql(select, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["tag"]).IsEqualTo("items");
        await Assert.That(rows[0]["first"]).IsEqualTo((object)1L);
        await Assert.That(rows[0]["missing"]).IsNull();
        var schema = await db.Current.QuerySql($"DESCRIBE SELECT v FROM ({query}) t", CancellationToken.None).SingleAsync();
        await Assert.That(schema["column_type"]).IsEqualTo($"UNION(items BIGINT{suffix}, other VARCHAR)");
    }

    /// <summary>Promotes tagged values inside lists and retains null collection elements.</summary>
    /// <param name="operation">Set operation.</param>
    /// <param name="count">Expected multiplicity.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("UNION", 1)]
    [Arguments("UNION ALL", 2)]
    [Arguments("INTERSECT", 1)]
    [Arguments("EXCEPT", 0)]
    public async Task CollectionsOfTaggedValuesWiden(string operation, int count)
    {
        var query = "SELECT CAST([UNION_VALUE(n := 1),NULL] AS UNION(n INTEGER, other VARCHAR)[]) AS v "
            + $"{operation} SELECT CAST([UNION_VALUE(n := 1),NULL] AS UNION(n BIGINT, other VARCHAR)[]) AS v";
        var db = new Database();
        var rows = await db.Current.QuerySql($"SELECT UNION_EXTRACT(v[1],'n') AS first, v[2] AS missing FROM ({query}) t", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(count);
        foreach (var row in rows)
        {
            await Assert.That(row["first"]).IsEqualTo((object)1L);
            await Assert.That(row["missing"]).IsNull();
        }
    }
}
