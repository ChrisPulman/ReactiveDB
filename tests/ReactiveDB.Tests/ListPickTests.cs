// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;
using System.Globalization;

namespace ReactiveDB.Tests;

/// <summary>Checks positional and Boolean list selection.</summary>
public sealed class ListPickTests
{
    /// <summary>Checks a mapped Boolean array and an extra true position.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task TypedMask()
    {
        var columns = new Dictionary<string, Func<int, object?>> { ["mask"] = static _ => new[] { false, true, true } };
        var row = await Enumerable.Range(0, 1).ToAsyncEnumerable().QuerySql(
            "SELECT list_where(['a','b'],mask) AS picked FROM data",
            columns,
            CancellationToken.None).SingleAsync();
        var actual = (IList)row["picked"]!;
        await Assert.That(actual[0]).IsEqualTo("b");
        await Assert.That(actual[1]).IsNull();
    }

    /// <summary>Checks order, duplicates, missing values and mask lengths.</summary>
    /// <param name="expression">SQL expression.</param>
    /// <param name="expected">Comma separated expected values.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("list_select([10,20,NULL,40],[4,2,2,3,0,-1,5])", "40,20,20,NULL,NULL,NULL,NULL")]
    [Arguments("array_select(['a','b'],[2,1])", "b,a")]
    [Arguments("list_select([],[1,-1])", "NULL,NULL")]
    [Arguments("list_select([1],[])", "")]
    [Arguments("list_select([1],[9223372036854775807,-9223372036854775808])", "NULL,NULL")]
    [Arguments("list_where([10,20,30],[TRUE,FALSE,TRUE])", "10,30")]
    [Arguments("array_where([10,NULL],[TRUE,TRUE,TRUE,FALSE])", "10,NULL,NULL")]
    [Arguments("list_where([10,20,30],[FALSE,TRUE])", "20")]
    [Arguments("list_where([],[TRUE,FALSE,TRUE])", "NULL,NULL")]
    [Arguments("list_where([1],[])", "")]
    [Arguments("list_where([1],[FALSE])", "")]
    public async Task Selects(string expression, string expected)
    {
        var rows = await new Database().Current.QuerySql($"SELECT {expression} AS picked", CancellationToken.None).ToArrayAsync();
        var actual = (IList)rows[0]["picked"]!;
        var values = expected.Length == 0 ? [] : expected.Split(',');
        await Assert.That(actual.Count).IsEqualTo(values.Length);
        await Assert.That(actual.IsReadOnly).IsTrue();
        for (var i = 0; i < values.Length; i++)
        {
            await Assert.That(Convert.ToString(actual[i], CultureInfo.InvariantCulture) ?? string.Empty).IsEqualTo(values[i] == "NULL" ? string.Empty : values[i]);
        }
    }

    /// <summary>Checks null list propagation.</summary>
    /// <param name="expression">Expression.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("list_select(NULL,[NULL])")]
    [Arguments("array_select([1],NULL)")]
    [Arguments("list_where(NULL,[NULL])")]
    [Arguments("array_where([1],NULL)")]
    public async Task NullLists(string expression)
    {
        var rows = await new Database().Current.QuerySql($"SELECT {expression} AS missing", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows[0]["missing"]).IsNull();
    }

    /// <summary>Rejects invalid selection operands.</summary>
    /// <param name="expression">Expression.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("list_select([1],[NULL])")]
    [Arguments("list_select([],[1,NULL])")]
    [Arguments("list_where([1],[FALSE,NULL])")]
    [Arguments("array_where([],[NULL])")]
    [Arguments("list_where([1],[1])")]
    [Arguments("list_select(1,[1])")]
    [Arguments("list_select([1],1)")]
    [Arguments("list_where(1,[TRUE])")]
    [Arguments("list_where([1],TRUE)")]
    [Arguments("list_select([1])")]
    [Arguments("array_select([1],[1],1)")]
    [Arguments("list_where()")]
    [Arguments("array_where([1],[TRUE],1)")]
    public async Task InvalidOperands(string expression) =>
        await Assert.That(async () => await new Database().Current.QuerySql($"SELECT {expression}", CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
}
