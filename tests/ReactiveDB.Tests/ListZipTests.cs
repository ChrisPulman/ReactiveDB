// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;

namespace ReactiveDB.Tests;

/// <summary>Checks list zip tuples and length handling.</summary>
public sealed class ListZipTests
{
    /// <summary>Expected count of two.</summary>
    private const int Two = 2;

    /// <summary>Checks bracket and function access and the public read-only tuple view.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ReadsTuple()
    {
        const string sql = "SELECT list_zip([1], ['x'])[1] AS tuple, list_zip([1], ['x'])[1][2] AS second, "
            + "struct_extract(list_zip([1], ['x'])[1], 1) AS first, list_zip([1])[1][NULL] AS missing";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        var tuple = (IReadOnlyList<object?>)row["tuple"]!;
        await Assert.That(tuple.Count).IsEqualTo(Two);
        await Assert.That(tuple[0]).IsEqualTo(1);
        using var genericCursor = tuple.GetEnumerator();
        await Assert.That(genericCursor.MoveNext()).IsTrue();
        await Assert.That(genericCursor.Current).IsEqualTo(1);
        var cursor = ((IEnumerable)tuple).GetEnumerator();
        await Assert.That(cursor.MoveNext()).IsTrue();
        await Assert.That(cursor.Current).IsEqualTo(1);
        await Assert.That(row["second"]).IsEqualTo("x");
        await Assert.That(row["first"]).IsEqualTo(1);
        await Assert.That(row["missing"]).IsNull();
    }

    /// <summary>Checks padding, truncation and positional extraction for both aliases.</summary>
    /// <param name="function">Function name.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("list_zip")]
    [Arguments("array_zip")]
    public async Task PadsAndTruncates(string function)
    {
        var sql = $"SELECT {function}([1,2], ['a'], [true,false,true]) AS padded, "
            + $"{function}([1,2], ['a'], false) AS explicit_padding, "
            + $"{function}([1,2], ['a'], true) AS truncated, "
            + $"struct_extract_at(list_extract({function}([7], ['x']), 1), 1) AS first, "
            + $"struct_extract_at(list_extract({function}([7], ['x']), 1), 2) AS second, "
            + $"struct_extract_at(list_extract({function}([1,2], ['a']), 2), 2) AS missing";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        const int three = 3;
        await Assert.That(((IList)rows[0]["padded"]!).Count).IsEqualTo(three);
        await Assert.That(((IList)rows[0]["explicit_padding"]!).Count).IsEqualTo(Two);
        await Assert.That(((IList)rows[0]["truncated"]!).Count).IsEqualTo(1);
        const int seven = 7;
        await Assert.That(rows[0]["first"]).IsEqualTo(seven);
        await Assert.That(rows[0]["second"]).IsEqualTo("x");
        await Assert.That(rows[0]["missing"]).IsNull();
    }

    /// <summary>Checks empty, single, null and nested operands.</summary>
    /// <param name="function">Function name.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("list_zip")]
    [Arguments("array_zip")]
    public async Task HandlesBoundaryValues(string function)
    {
        var sql = $"SELECT {function}([]) AS empty, {function}([1,NULL]) AS single, "
            + $"{function}(NULL, [1,2]) AS null_operand, {function}([], [1], true) AS empty_shortest, "
            + $"struct_extract_at(list_extract({function}([NULL], [1]), 1), 1) AS null_element, "
            + $"list_extract(struct_extract_at(list_extract({function}([[9]], [1]), 1), 1), 1) AS nested";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(((IList)rows[0]["empty"]!).Count).IsEqualTo(0);
        await Assert.That(((IList)rows[0]["single"]!).Count).IsEqualTo(Two);
        await Assert.That(((IList)rows[0]["null_operand"]!).Count).IsEqualTo(Two);
        await Assert.That(((IList)rows[0]["empty_shortest"]!).Count).IsEqualTo(0);
        await Assert.That(rows[0]["null_element"]).IsNull();
        const int nine = 9;
        await Assert.That(rows[0]["nested"]).IsEqualTo(nine);
    }

    /// <summary>Distinguishes explicitly typed null flags from null list operands.</summary>
    /// <param name="expression">Boolean expression.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("CAST(NULL AS BOOLEAN)")]
    [Arguments("CAST(NULL AS BOOL)")]
    [Arguments("CAST(NULL AS LOGICAL)")]
    public async Task TypedNullFlag(string expression)
    {
        var sql = $"SELECT list_zip([1], {expression})[1] AS value, list_zip([1], NULL)[1] AS pair";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(((IReadOnlyList<object?>)row["value"]!).Count).IsEqualTo(1);
        await Assert.That(((IReadOnlyList<object?>)row["pair"]!).Count).IsEqualTo(Two);
    }

    /// <summary>Checks malformed argument lists.</summary>
    /// <param name="expression">Invalid expression.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("list_zip()")]
    [Arguments("array_zip()")]
    [Arguments("list_zip(true)")]
    [Arguments("list_zip(1)")]
    [Arguments("array_zip([], 1)")]
    [Arguments("list_zip([], true, [])")]
    [Arguments("list_zip([1])[1][0]")]
    [Arguments("struct_extract(list_zip([1])[1], 2)")]
    public async Task RejectsInvalidArguments(string expression) =>
        await Assert.That(async () => await new Database().Current.QuerySql($"SELECT {expression}", CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
}
