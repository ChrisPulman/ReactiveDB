// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks chained slices and quoted-key indexing coexist.</summary>
public sealed class BracketSliceNestedTests
{
    /// <summary>Expected third integer.</summary>
    private const int Three = 3;

    /// <summary>Expected fourth integer.</summary>
    private const int Four = 4;

    /// <summary>Expected fifth integer.</summary>
    private const int Five = 5;

    /// <summary>Nested and chained slices retain inclusive, one-based indexing.</summary>
    /// <param name="expression">Bracket expression.</param>
    /// <param name="expected">Expected scalar result.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("[1,2,3,4][2:4][2:3][1]", Three)]
    [Arguments("[[1,2],[3,4],[5,6]][2:3][1][2]", Four)]
    [Arguments("[[1,2],[3,4],[5,6]][2:3][2][1:2][1]", Five)]
    [Arguments("[1,2,3,4][1:4:2][2]", Three)]
    [Arguments("MAP(['a:b'],[[1,2,3]])['a:b'][2:3][2]", Three)]
    [Arguments("STRUCT_PACK(items := [1,2,3])['items'][2:3][2]", Three)]
    public async Task ChainedSlices(string expression, int expected)
    {
        var row = await new Database().Current.QuerySql($"SELECT {expression} AS result", CancellationToken.None).SingleAsync();
        await Assert.That(row["result"]).IsEqualTo(expected);
    }

    /// <summary>Colons inside quoted map keys, struct keys and strings remain literal data.</summary>
    /// <param name="expression">Quoted-key or text expression.</param>
    /// <param name="expected">Expected scalar text.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("MAP(['a:b'],['value:part'])['a:b']", "value:part")]
    [Arguments("STRUCT_PACK(\"a:b\" := 'kept')['a:b']", "kept")]
    [Arguments("MAP(['a'':b'],['escaped'])['a'':b']", "escaped")]
    [Arguments("['a:b','c:d'][1:2][2]", "c:d")]
    [Arguments("'a:b:c'[2:4]", ":b:")]
    public async Task QuotedColonsDoNotSplitBounds(string expression, string expected)
    {
        var row = await new Database().Current.QuerySql($"SELECT {expression} AS result", CancellationToken.None).SingleAsync();
        await Assert.That(row["result"]).IsEqualTo(expected);
    }
}
