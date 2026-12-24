// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks nested lexicographic seek predicates combined with filters.</summary>
public sealed class LiveScanSeekNestedTests
{
    /// <summary>Quoted source relation.</summary>
    private const string Relation = "\"sch\".\"items\"";

    /// <summary>First qualified ordering key.</summary>
    private const string A = $"{Relation}.\"a\"";

    /// <summary>Second qualified ordering key.</summary>
    private const string B = $"{Relation}.\"b\"";

    /// <summary>Third qualified ordering key.</summary>
    private const string C = $"{Relation}.\"c\"";

    /// <summary>Fourth qualified ordering key.</summary>
    private const string D = $"{Relation}.\"d\"";

    /// <summary>First after-bound value.</summary>
    private const int AfterFirst = 10;

    /// <summary>Second after-bound value.</summary>
    private const int AfterSecond = 20;

    /// <summary>Third after-bound value.</summary>
    private const int AfterThird = 30;

    /// <summary>First before-bound value.</summary>
    private const int BeforeFirst = 40;

    /// <summary>Third before-bound value.</summary>
    private const int BeforeThird = 50;

    /// <summary>Non-null filter value.</summary>
    private const int FilterValue = 5;

    /// <summary>Result limit.</summary>
    private const long Limit = 7;

    /// <summary>Combines three mixed-direction keys with existing ordinary and null filters.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ThreeKeysWithBothBoundsAndFilters()
    {
        var options = new RelationalScan
        {
            Filters =
            [
                new("state", RelationalComparison.Equal, "open"),
                new("deleted", RelationalComparison.Equal, null),
                new("owner", RelationalComparison.NotEqual, DBNull.Value),
                new("score", RelationalComparison.GreaterThan, FilterValue),
            ],
            OrderBy = [new("a", false), new("b", true), new("c", false)],
            After = [AfterFirst, AfterSecond, AfterThird],
            Before = [BeforeFirst, null, BeforeThird],
            Limit = Limit,
        };
        var result = RelationalScanSql.Build(RelationalDialect.Sqlite, "items", "sch", options);
        const string sql = $"SELECT * FROM {Relation} WHERE {Relation}.\"state\" = @p0 AND {Relation}.\"deleted\" IS NULL "
            + $"AND {Relation}.\"owner\" IS NOT NULL AND {Relation}.\"score\" > @p3 "
            + $"AND ({A} > @after0 OR ({A} = @after0 AND ({B} < @after1 OR {B} IS NULL OR ({B} = @after1 AND ({C} > @after2))))) "
            + $"AND ({A} < @before0 OR {A} IS NULL OR ({A} = @before0 AND ({B} IS NOT NULL OR ({B} IS NULL AND ({C} < @before2 OR {C} IS NULL))))) "
            + $"ORDER BY {A} ASC, {B} DESC, {C} ASC LIMIT @limit";
        await Assert.That(result.Sql).IsEqualTo(sql);
        (string Name, object Value)[] parameters =
        [
            ("@p0", "open"), ("@p3", FilterValue), ("@after0", AfterFirst), ("@after1", AfterSecond),
            ("@after2", AfterThird), ("@before0", BeforeFirst), ("@before2", BeforeThird), ("@limit", Limit),
        ];
        await CheckParametersAsync(result.Parameters!, parameters);
        await Assert.That(result.Parameters!.ContainsKey("@before1")).IsFalse();
    }

    /// <summary>Combines four keys with null tuple components, including an impossible strict branch.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FourKeysRetainNullBranchesAndFilterGrouping()
    {
        const int afterSecond = 5;
        const int afterFourth = 7;
        const int beforeThird = 8;
        const long limit = 11;
        var options = new RelationalScan
        {
            Filters = [new("flag", RelationalComparison.NotEqual, null), new("kind", RelationalComparison.Equal, "keep")],
            OrderBy = [new("a", false), new("b", true), new("c", false), new("d", true)],
            After = [null, afterSecond, DBNull.Value, afterFourth],
            Before = [null, null, beforeThird, null],
            Limit = limit,
        };
        var result = RelationalScanSql.Build(RelationalDialect.Sqlite, "items", "sch", options);
        const string sql = $"SELECT * FROM {Relation} WHERE {Relation}.\"flag\" IS NOT NULL AND {Relation}.\"kind\" = @p1 "
            + $"AND ({A} IS NOT NULL OR ({A} IS NULL AND ({B} < @after1 OR {B} IS NULL "
            + $"OR ({B} = @after1 AND ({C} IS NOT NULL OR ({C} IS NULL AND ({D} < @after3 OR {D} IS NULL))))))) "
            + $"AND (1 = 0 OR ({A} IS NULL AND ({B} IS NOT NULL OR ({B} IS NULL AND "
            + $"({C} < @before2 OR {C} IS NULL OR ({C} = @before2 AND ({D} IS NOT NULL))))))) "
            + $"ORDER BY {A} ASC, {B} DESC, {C} ASC, {D} DESC LIMIT @limit";
        await Assert.That(result.Sql).IsEqualTo(sql);
        (string Name, object Value)[] parameters =
            [("@p1", "keep"), ("@after1", afterSecond), ("@after3", afterFourth), ("@before2", beforeThird), ("@limit", limit)];
        await CheckParametersAsync(result.Parameters!, parameters);
        await Assert.That(result.Parameters!.ContainsKey("@after0")).IsFalse();
        await Assert.That(result.Parameters.ContainsKey("@after2")).IsFalse();
        await Assert.That(result.Parameters.ContainsKey("@before0")).IsFalse();
        await Assert.That(result.Parameters.ContainsKey("@before1")).IsFalse();
        await Assert.That(result.Parameters.ContainsKey("@before3")).IsFalse();
    }

    /// <summary>Checks exact parameter names, insertion order and boxed values.</summary>
    /// <param name="actual">Builder parameters.</param>
    /// <param name="expected">Expected ordered entries.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckParametersAsync(IReadOnlyDictionary<string, object?> actual, (string Name, object Value)[] expected)
    {
        await Assert.That(actual.Count).IsEqualTo(expected.Length);
        var index = 0;
        foreach (var pair in actual)
        {
            await Assert.That(pair.Key).IsEqualTo(expected[index].Name);
            await Assert.That(pair.Value).IsEqualTo(expected[index].Value);
            index++;
        }
    }
}
