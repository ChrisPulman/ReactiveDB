// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;

namespace ReactiveDB.Tests;

/// <summary>Checks declarations retained by basic unary and binary list operations.</summary>
public sealed class CollectionBasicListTests
{
    /// <summary>Expected selected tail value.</summary>
    private const int Three = 3;

    /// <summary>Expected transformed element count.</summary>
    private const int Two = 2;

    /// <summary>Checks empty and null CTAS retain declared list, element and scalar types.</summary>
    /// <param name="expression">List operation.</param>
    /// <param name="expected">Declared SQL type.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("LIST_REVERSE(v)", "INTEGER[]")]
    [Arguments("ARRAY_REVERSE(v)", "INTEGER[]")]
    [Arguments("FLATTEN(nested)", "INTEGER[]")]
    [Arguments("LIST_SELECT(v, [1])", "INTEGER[]")]
    [Arguments("ARRAY_SELECT(v, [1])", "INTEGER[]")]
    [Arguments("LIST_WHERE(v, [TRUE])", "INTEGER[]")]
    [Arguments("ARRAY_WHERE(v, [TRUE])", "INTEGER[]")]
    [Arguments("LIST_INTERSECT(v, v)", "INTEGER[]")]
    [Arguments("ARRAY_INTERSECT(v, v)", "INTEGER[]")]
    [Arguments("LIST_EXTRACT(v, 1)", "INTEGER")]
    [Arguments("LIST_ELEMENT(v, 1)", "INTEGER")]
    [Arguments("ARRAY_EXTRACT(v, 1)", "INTEGER")]
    [Arguments("LIST_APPEND(v, 1)", "INTEGER[]")]
    [Arguments("LIST_PREPEND(1, v)", "INTEGER[]")]
    [Arguments("LIST_CONTAINS(v, 1)", "BOOLEAN")]
    [Arguments("LIST_HAS_ANY(v, v)", "BOOLEAN")]
    [Arguments("LIST_HAS_ALL(v, v)", "BOOLEAN")]
    [Arguments("LIST_POSITION(v, 1)", "INTEGER")]
    [Arguments("LIST_COUNT(v)", "INTEGER")]
    [Arguments("ARRAY_LENGTH(v)", "INTEGER")]
    public async Task TypedEmptyAndNullCtas(string expression, string expected)
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE source (v INTEGER[], nested INTEGER[][])", CancellationToken.None);
        _ = await db.ExecuteSqlAsync($"CREATE TABLE empty_result AS SELECT {expression} AS result FROM source", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO source VALUES (NULL, NULL)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync($"CREATE TABLE null_result AS SELECT {expression} AS result FROM source", CancellationToken.None);
        foreach (var table in new[] { "empty_result", "null_result" })
        {
            var column = await db.Current.QuerySql($"DESCRIBE {table}", CancellationToken.None).SingleAsync();
            await Assert.That(column["column_type"]).IsEqualTo(expected);
        }
    }

    /// <summary>Checks metadata does not alter selected, filtered, intersected or reversed values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PickFilterAndSetValuesRemainUnchanged()
    {
        var db = new Database();
        const string sql = "SELECT LIST_SELECT([1,2,3], [3,1]) AS picked, LIST_WHERE([1,2,3], [TRUE,FALSE,TRUE]) AS filtered,"
            + " LIST_INTERSECT([1,2,3], [3,1]) AS common, LIST_REVERSE([1,2,3]) AS reversed";
        var row = await db.Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        var picked = (IList)row["picked"]!;
        var filtered = (IList)row["filtered"]!;
        var common = (IList)row["common"]!;
        var reversed = (IList)row["reversed"]!;
        await Assert.That(picked.Count).IsEqualTo(Two);
        await Assert.That(picked[0]).IsEqualTo(Three);
        await Assert.That(picked[1]).IsEqualTo(1);
        await Assert.That(filtered.Count).IsEqualTo(Two);
        await Assert.That(filtered[0]).IsEqualTo(1);
        await Assert.That(filtered[1]).IsEqualTo(Three);
        await Assert.That(common.Count).IsEqualTo(Two);
        await Assert.That(common.Contains(1)).IsTrue();
        await Assert.That(common.Contains(Three)).IsTrue();
        await Assert.That(reversed[0]).IsEqualTo(Three);
    }
}
