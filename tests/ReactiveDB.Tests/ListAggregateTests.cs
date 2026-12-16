// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks aggregate functions over list values.</summary>
public sealed class ListAggregateTests
{
    /// <summary>Expected value two.</summary>
    private const int Two = 2;

    /// <summary>Expected value three.</summary>
    private const int Three = 3;

    /// <summary>Expected value six.</summary>
    private const int Six = 6;

    /// <summary>Aggregates numbers and preserves order for first and last.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NumericAndOrder()
    {
        const string sql = "SELECT list_sum([1,NULL,2,3]), list_avg([1,NULL,2,3]), "
            + "list_min([3,NULL,1]), list_max([3,NULL,1]), "
            + "list_first([NULL,1]), list_last([1,NULL]), list_any_value([NULL,3,1])";
        await GroupingAssertions.CheckAsync(sql, [[(decimal)Six, (decimal)Two, 1, Three, null, null, Three]]);
    }

    /// <summary>Skips null Boolean values and uses the string separator.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BooleanAndText()
    {
        const string sql = "SELECT list_bool_and([true,NULL,true]), list_bool_and([true,false]), "
            + "list_bool_or([false,NULL,true]), list_bool_or([false,false]), "
            + "list_string_agg(['a',NULL,'b']), list_aggregate(['a',NULL,'b'], 'string_agg', ';')";
        await GroupingAssertions.CheckAsync(sql, [[true, false, true, false, "a,b", "a;b"]]);
    }

    /// <summary>Resolves aggregate aliases and list results.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DynamicAliases()
    {
        const string sql = "SELECT list_aggr([1,2], 'sum'), array_aggr([1,2], 'max'), "
            + "array_aggregate([1,NULL,2], 'count'), list_aggregate([1,NULL,2], 'avg'), "
            + "list_extract(list_aggregate([1,NULL,2], 'list'), 1), "
            + "list_extract(list_aggregate([1,NULL,2], 'list'), 2), "
            + "list_extract(list_aggregate([1,NULL,2], 'list'), 3)";
        await GroupingAssertions.CheckAsync(sql, [[(decimal)Three, Two, (long)Two, (decimal)Three / Two, 1, null, Two]]);
    }

    /// <summary>Tests empty lists, null operands and lists containing only nulls.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptyAndNull()
    {
        const string sql = "SELECT list_sum([]), list_avg([NULL]), list_min(NULL), "
            + "list_first([]), list_last([]), list_any_value([NULL]), list_bool_and([]), "
            + "list_bool_or([NULL]), list_string_agg([]), list_aggregate([], 'count'), "
            + "list_aggregate(NULL, 'count'), list_aggregate(['a'], 'group_concat', NULL)";
        await GroupingAssertions.CheckAsync(sql, [[null, null, null, null, null, null, null, null, null, 0L, null, null]]);
    }

    /// <summary>Calculates products and sample and population variation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Statistics()
    {
        const string sql = "SELECT list_product([1,NULL,2,3]), list_var_pop([1,NULL,3]), "
            + "list_var_samp([1,3]), list_stddev_pop([1,3]), list_stddev_samp([1,3]), "
            + "list_var_pop([1]), list_var_samp([1]), list_stddev_samp([1]), list_product([])";
        await GroupingAssertions.CheckAsync(sql, [[(double)Six, 1D, (double)Two, 1D, Math.Sqrt(Two), 0D, null, null, null]]);
    }

    /// <summary>Evaluates each list independently and combines results in grouped queries.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Composition()
    {
        const string sql = "SELECT list_aggregate(items, op) AS result FROM (VALUES ([1,2], 'Sum'), ([3,NULL], 'max')) t(items,op)";
        await GroupingAssertions.CheckAsync(sql, [[(decimal)Three], [Three]]);
        const string grouped = "SELECT list_sum(list(i)) AS total FROM (VALUES (1),(2),(NULL)) t(i)";
        await GroupingAssertions.CheckAsync(grouped, [[(decimal)Three]]);
    }

    /// <summary>Rejects unknown aggregates and incorrect argument counts.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Invalid()
    {
        var snapshot = new Database().Current;
        foreach (var sql in new[]
        {
            "SELECT list_sum()",
            "SELECT list_aggregate([],NULL)",
            "SELECT list_aggregate([], 'sum', 1, 2)",
            "SELECT list_bool_and([1])",
            "SELECT list_sum([1], 2)",
            "SELECT list_aggregate([1])",
            "SELECT list_aggregate([1], 'unknown')",
            "SELECT list_aggregate([1], 'sum', 1)",
            "SELECT list_aggregate(1, 'sum')",
        })
        {
            await Assert.That(async () => await snapshot.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        }
    }
}
