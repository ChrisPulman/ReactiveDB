// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks recursive structure promotion inside tagged union set results.</summary>
public sealed class TaggedStructTests
{
    /// <summary>Promoted union declaration.</summary>
    private const string Promoted = "UNION(foo STRUCT(nested STRUCT(x BIGINT, y VARCHAR)))";

    /// <summary>Expected promoted first integer.</summary>
    private const long First = 1;

    /// <summary>Expected promoted second integer.</summary>
    private const long Second = 2;

    /// <summary>Set alignment recursively promotes fields and supplies absent nested fields.</summary>
    /// <param name="reverse">Whether wider input precedes narrower input.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task NestedFieldsPromoteWithinUnionMember(bool reverse)
    {
        const string narrow = "SELECT CAST(UNION_VALUE(foo := STRUCT_PACK(nested := STRUCT_PACK(x := 1)))"
            + " AS UNION(foo STRUCT(nested STRUCT(x INTEGER)))) AS v";
        const string wide = "SELECT CAST(UNION_VALUE(foo := STRUCT_PACK(nested := STRUCT_PACK(x := CAST(2 AS BIGINT), y := 'yes')))"
            + " AS UNION(foo STRUCT(nested STRUCT(x BIGINT, y VARCHAR)))) AS v";
        var set = reverse ? $"{wide} UNION ALL {narrow}" : $"{narrow} UNION ALL {wide}";
        var sql = $"SELECT UNION_TAG(v) AS tag, TYPEOF(v) AS kind, UNION_EXTRACT(v,'foo')['nested']['x'] AS x, UNION_EXTRACT(v,'foo')['nested']['y'] AS y FROM ({set}) t ORDER BY x";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        const int count = 2;
        await Assert.That(rows.Length).IsEqualTo(count);
        await Assert.That(rows[0]["tag"]).IsEqualTo("foo");
        await Assert.That(rows[0]["kind"]).IsEqualTo(Promoted);
        await Assert.That(rows[1]["kind"]).IsEqualTo(Promoted);
        await Assert.That(rows[0]["x"]).IsEqualTo(First);
        await Assert.That(rows[0]["y"]).IsNull();
        await Assert.That(rows[1]["x"]).IsEqualTo(Second);
        await Assert.That(rows[1]["y"]).IsEqualTo("yes");
    }

    /// <summary>Distinct set operations compare values after missing fields are aligned.</summary>
    /// <param name="operation">Set operation.</param>
    /// <param name="expectedCount">Expected resulting rows.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("UNION", 1)]
    [Arguments("INTERSECT", 1)]
    [Arguments("EXCEPT", 0)]
    public async Task MissingNestedFieldMatchesExplicitNull(string operation, int expectedCount)
    {
        const string first = "SELECT CAST(UNION_VALUE(foo := STRUCT_PACK(x := 1)) AS UNION(foo STRUCT(x INTEGER))) AS v";
        const string second = "SELECT CAST(UNION_VALUE(foo := STRUCT_PACK(x := CAST(1 AS BIGINT), y := NULL))"
            + " AS UNION(foo STRUCT(x BIGINT, y VARCHAR))) AS v";
        var sql = $"SELECT UNION_EXTRACT(v,'foo')['x'] AS x FROM ({first} {operation} {second}) t";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(expectedCount);
        foreach (var row in rows)
        {
            await Assert.That(row["x"]).IsEqualTo(First);
        }
    }
}
