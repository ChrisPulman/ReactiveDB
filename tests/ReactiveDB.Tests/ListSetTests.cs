// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;

namespace ReactiveDB.Tests;

/// <summary>Checks SQL list overlap, containment and intersection.</summary>
public sealed class ListSetTests
{
    /// <summary>Checks both containment directions, overlap and SQL null semantics.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task SetOperators()
    {
        const int second = 2;
        await GroupingAssertions.CheckAsync("SELECT list_position([1,NULL,NULL],NULL), array_position([1],9), list_has([1],9)", [[second, null, false]]);
        await GroupingAssertions.CheckAsync("SELECT [1,2] @> [2], [1,2] <@ [2], [2] <@ [1,2], [2] @> [1,2]", [[true, false, true, false]]);
        await GroupingAssertions.CheckAsync("SELECT [1,NULL] && [NULL,2], [2]&&[2], [1] @> [], [] <@ [2]", [[false, true, true, true]]);
        await GroupingAssertions.CheckAsync("SELECT NULL && [1], NULL @> [2], [3] <@ NULL", [[null, null, null]]);
        await GroupingAssertions.CheckAsync("SELECT 1 WHERE [1] <@ [1,2] AND [2,3] && [3] AND NOT ([2] @> [1])", [[1]]);
        await GroupingAssertions.CheckAsync("SELECT [[1],[2]] @> [[1]], [1,2] @> [1,1], '[a]&&[b]'", [[true, true, "[a]&&[b]"]]);
    }

    /// <summary>Checks predicates including nested and numeric equality.</summary>
    /// <param name="expression">Expression.</param>
    /// <param name="expected">Expected Boolean.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("list_has_any([1,NULL,2],[NULL,3,2])", true)]
    [Arguments("array_has_any([1],[2])", false)]
    [Arguments("list_has_any([NULL],[NULL])", false)]
    [Arguments("list_has_any([],[])", false)]
    [Arguments("list_has_any([],[1])", false)]
    [Arguments("list_has_all([],[])", true)]
    [Arguments("list_has_all([NULL,1,2],[1,3])", false)]
    [Arguments("list_has_any([NULL,1,2],[3])", false)]
    [Arguments("list_has_all([1,1,2],[2,2])", true)]
    [Arguments("list_has_all([],[NULL])", true)]
    [Arguments("list_has_all([],[1])", false)]
    [Arguments("array_has_all([1,2,NULL],[NULL,2,2])", true)]
    [Arguments("list_has_all([1,2],[2,3])", false)]
    [Arguments("list_has_any([[1,NULL],[2]],[[1,NULL]])", true)]
    [Arguments("list_has_all([[1,2]],[[2,1]])", false)]
    [Arguments("list_has_any([[1]],[[1,2]])", false)]
    [Arguments("list_has_all([1,2.0],[1.0,2::BIGINT])", true)]
    [Arguments("list_has_any(['a'],['A'])", false)]
    [Arguments("list_has(['a','b'],'b')", true)]
    [Arguments("array_has([NULL,1],2)", false)]
    [Arguments("list_has([[1,NULL]],[1,NULL])", true)]
    public async Task Predicates(string expression, bool expected)
    {
        var rows = await new Database().Current.QuerySql($"SELECT {expression} AS predicate", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows[0]["predicate"]).IsEqualTo(expected);
    }

    /// <summary>Checks NULL list and element propagation.</summary>
    /// <param name="expression">Expression.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("list_has_any(NULL,[1])")]
    [Arguments("array_has_any([1],NULL)")]
    [Arguments("list_has_all(NULL,[])")]
    [Arguments("array_has_all([],NULL)")]
    [Arguments("list_intersect(NULL,[1])")]
    [Arguments("array_intersect(NULL,NULL)")]
    [Arguments("list_has([1],NULL)")]
    [Arguments("array_has(NULL,1)")]
    [Arguments("array_position(NULL,1)")]
    [Arguments("array_position([1],NULL)")]
    public async Task Nulls(string expression)
    {
        var rows = await new Database().Current.QuerySql($"SELECT {expression} AS missing", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows[0]["missing"]).IsNull();
    }

    /// <summary>Checks intersection order, deduplication and detached output.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Intersection()
    {
        const string sql = "SELECT list_intersect([3,NULL,2,3,1],[NULL,1,2,3,3]) AS common, "
            + "array_intersect([[1,NULL],[2],[1,NULL]],[[1,NULL]]) AS nested, array_position([NULL,2,2],2.0) AS position";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        var common = (IList)rows[0]["common"]!;
        const int three = 3;
        const int two = 2;
        await Assert.That(common.Count).IsEqualTo(three);
        await Assert.That(common[0]).IsEqualTo(three);
        await Assert.That(common[1]).IsEqualTo(two);
        await Assert.That(common[2]).IsEqualTo(1);
        await Assert.That(common.IsReadOnly).IsTrue();
        var nested = (IList)rows[0]["nested"]!;
        await Assert.That(nested.Count).IsEqualTo(1);
        await Assert.That(((IList)nested[0]!)[1]).IsNull();
        await Assert.That(rows[0]["position"]).IsEqualTo(two);
    }

    /// <summary>Checks empty intersections and numeric normalization.</summary>
    /// <param name="expression">Expression.</param>
    /// <param name="count">Expected size.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("list_intersect([1],NULL)", 0)]
    [Arguments("list_intersect([],[])", 0)]
    [Arguments("list_intersect([NULL],[NULL])", 0)]
    [Arguments("list_intersect([1,2],[3,4])", 0)]
    [Arguments("list_intersect([1,1.0,2],[1::BIGINT])", 1)]
    [Arguments("array_intersect(['a','b'],['b','b'])", 1)]
    public async Task IntersectionSizes(string expression, int count)
    {
        var rows = await new Database().Current.QuerySql($"SELECT {expression} AS items", CancellationToken.None).ToArrayAsync();
        await Assert.That(((IList)rows[0]["items"]!).Count).IsEqualTo(count);
    }

    /// <summary>Rejects scalars and invalid arities.</summary>
    /// <param name="expression">Expression.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("list_has_any(1,[1])")]
    [Arguments("list_has_all([1],1)")]
    [Arguments("list_intersect(1,[1])")]
    [Arguments("array_intersect([1],1)")]
    [Arguments("list_has_any([1])")]
    [Arguments("array_has_all([1],[1],[1])")]
    [Arguments("list_intersect()")]
    [Arguments("array_has()")]
    [Arguments("array_position([1])")]
    public async Task Invalid(string expression) =>
        await Assert.That(async () => await new Database().Current.QuerySql($"SELECT {expression}", CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
}
