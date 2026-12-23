// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks tagged union keys after set-operation widening.</summary>
public sealed class TaggedKeyTests
{
    /// <summary>Integer member using the narrow declaration.</summary>
    private const string Narrow = "CAST(UNION_VALUE(i := 1) AS UNION(i INTEGER, s VARCHAR))";

    /// <summary>Equivalent member using the wide declaration.</summary>
    private const string Wide = "CAST(UNION_VALUE(i := 1) AS UNION(i BIGINT, s VARCHAR))";

    /// <summary>Active integer member with a null payload, narrow declaration.</summary>
    private const string NarrowNull = "CAST(UNION_VALUE(i := NULL) AS UNION(i INTEGER, s VARCHAR))";

    /// <summary>Active integer member with a null payload, wide declaration.</summary>
    private const string WideNull = "CAST(UNION_VALUE(i := NULL) AS UNION(i BIGINT, s VARCHAR))";

    /// <summary>Different active tag with a null payload.</summary>
    private const string OtherNull = "CAST(UNION_VALUE(s := NULL) AS UNION(i BIGINT, s VARCHAR))";

    /// <summary>SQL null union.</summary>
    private const string Missing = "CAST(NULL AS UNION(i BIGINT, s VARCHAR))";

    /// <summary>Different integer member.</summary>
    private const string Other = "CAST(UNION_VALUE(i := 2) AS UNION(i BIGINT, s VARCHAR))";

    /// <summary>Column holding the union key.</summary>
    private const string ValueColumn = "v";

    /// <summary>Marker for an active null integer member.</summary>
    private const string IntegerNull = "i-null";

    /// <summary>Expected distinct tagged and untagged values.</summary>
    private static readonly string[] ExpectedKeys = ["sql-null", IntegerNull, "s-null", "i-1", "i-2"];

    /// <summary>Retains the active tag and distinguishes active-null from SQL null in DISTINCT and grouping.</summary>
    /// <param name="grouped">Whether to group rather than select distinct.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task DistinctAndGroup_WidenedKeysRetainTags(bool grouped)
    {
        const string source = $"SELECT {Narrow} AS v UNION ALL SELECT {Wide} AS v UNION ALL SELECT {Other} AS v "
            + $"UNION ALL SELECT {NarrowNull} AS v UNION ALL SELECT {WideNull} AS v UNION ALL SELECT {OtherNull} AS v UNION ALL SELECT {Missing} AS v";
        var select = grouped ? "SELECT v, COUNT(*) AS n" : "SELECT DISTINCT v";
        var sql = $"{select} FROM ({source}) t" + (grouped ? " GROUP BY v" : string.Empty);
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        const int expectedCount = 5;
        await Assert.That(rows.Length).IsEqualTo(expectedCount);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var row in rows)
        {
            var key = row[ValueColumn] switch
            {
                null => "sql-null",
                SqlUnion.Value { Label: "i", Member: null } => IntegerNull,
                SqlUnion.Value { Label: "s", Member: null } => "s-null",
                SqlUnion.Value { Label: "i", Member: long number } => $"i-{number}",
                _ => "unexpected",
            };
            _ = seen.Add(key);
            if (!grouped)
            {
                continue;
            }

            const long two = 2;
            var count = key is "i-1" or IntegerNull ? two : 1L;
            await Assert.That(row["n"]).IsEqualTo(count);
        }

        await Assert.That(seen).IsEquivalentTo(ExpectedKeys);
    }

    /// <summary>Set operators compare widened tags and members without conflating null domains.</summary>
    /// <param name="left">Left key expression.</param>
    /// <param name="operation">Set operator.</param>
    /// <param name="right">Right key expression.</param>
    /// <param name="expected">Expected row count.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(Narrow, "INTERSECT", Wide, 1)]
    [Arguments(Narrow, "EXCEPT", Wide, 0)]
    [Arguments(NarrowNull, "INTERSECT", WideNull, 1)]
    [Arguments(NarrowNull, "INTERSECT", Missing, 0)]
    [Arguments(NarrowNull, "EXCEPT", Missing, 1)]
    [Arguments(NarrowNull, "INTERSECT", OtherNull, 0)]
    public async Task SetOperations_CompareWidenedKeys(string left, string operation, string right, int expected)
    {
        var sql = $"SELECT {left} AS v {operation} SELECT {right} AS v";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(expected);
        if (rows.Length == 0)
        {
            return;
        }

        var value = await Assert.That(rows[0][ValueColumn]).IsTypeOf<SqlUnion.Value>();
        ArgumentNullException.ThrowIfNull(value);
        await Assert.That(value.Label).IsEqualTo("i");
        if (left == Narrow)
        {
            await Assert.That(value.Member).IsEqualTo(1L);
        }
        else
        {
            await Assert.That(value.Member).IsNull();
        }
    }
}
