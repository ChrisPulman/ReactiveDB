// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks Unicode scalar extraction and slicing of SQL text.</summary>
public sealed class BracketSliceTextTests
{
    /// <summary>Evaluates text subscripts and slices using one-based scalar positions.</summary>
    /// <param name="expression">SQL expression under test.</param>
    /// <param name="expected">Expected text or null.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("'A😀éZ'[1]", "A")]
    [Arguments("'alpha'[::2]", "apa")]
    [Arguments("'αβγδ'[:-:-1]", "δγβα")]
    [Arguments("'abcdef'[6:1:-2]", "fdb")]
    [Arguments("'A😀éZ'[2]", "😀")]
    [Arguments("'A😀éZ'[3]", "é")]
    [Arguments("'A😀éZ'[-1]", "Z")]
    [Arguments("'A😀éZ'[-3]", "😀")]
    [Arguments("'A😀éZ'[0]", null)]
    [Arguments("'A😀éZ'[5]", null)]
    [Arguments("'A😀éZ'[-5]", null)]
    [Arguments("'A😀éZ'[NULL]", null)]
    [Arguments("CAST(NULL AS VARCHAR)[1]", null)]
    [Arguments("'A😀éZ'[2:3]", "😀é")]
    [Arguments("'A😀éZ'[-3:-1]", "😀éZ")]
    [Arguments("'A😀éZ'[1:4:2]", "Aé")]
    [Arguments("'A😀éZ'[-1:1:-1]", "Zé😀A")]
    [Arguments("'A😀éZ'[3:2]", "")]
    [Arguments("'A😀éZ'[1:99]", "A😀éZ")]
    [Arguments("'A😀éZ'[NULL:2]", null)]
    [Arguments("list_extract('A😀éZ',2)", "😀")]
    [Arguments("array_extract('A😀éZ',-2)", "é")]
    [Arguments("list_element('A😀éZ',-1)", "Z")]
    [Arguments("list_extract('A😀éZ',0)", null)]
    [Arguments("array_extract('A😀éZ',5)", null)]
    [Arguments("list_element('A😀éZ',-5)", null)]
    [Arguments("list_extract(CAST(NULL AS VARCHAR),1)", null)]
    [Arguments("list_extract('A😀éZ',NULL)", null)]
    [Arguments("list_slice('A😀éZ',2,3)", "😀é")]
    [Arguments("array_slice('A😀éZ',-3,-1)", "😀éZ")]
    [Arguments("list_slice('A😀éZ',1,4,2)", "Aé")]
    [Arguments("array_slice('A😀éZ',-1,1,-1)", "Zé😀A")]
    [Arguments("list_slice('A😀éZ',3,2)", "")]
    [Arguments("array_slice('A😀éZ',-99,99)", "A😀éZ")]
    [Arguments("list_slice(CAST(NULL AS VARCHAR),1,2)", null)]
    [Arguments("array_slice('A😀éZ',NULL,2)", null)]
    public async Task TextExpressions(string expression, string? expected)
    {
        var row = await new Database().Current.QuerySql($"SELECT {expression} AS value", CancellationToken.None).SingleAsync();
        await Assert.That(row["value"]).IsEqualTo(expected);
    }

    /// <summary>A zero slice step is invalid for text.</summary>
    /// <param name="expression">SQL expression under test.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("list_slice('A😀éZ',1,4,0)")]
    [Arguments("array_slice('A😀éZ',1,4,0)")]
    [Arguments("'A😀éZ'[1:4:0]")]
    public async Task RejectsZeroStep(string expression) =>
        await Assert.That(async () => await new Database().Current.QuerySql($"SELECT {expression}", CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
}
