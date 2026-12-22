// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies concatenation of adjacent SQL string literals.</summary>
public sealed class SqlAdjacentLiteralTests
{
    /// <summary>Joins literal segments separated by whitespace containing a line break.</summary>
    /// <param name="expression">SQL literal expression.</param>
    /// <param name="expected">Expected concatenated value.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("'one'\n 'two'", "onetwo")]
    [Arguments("'one'\r 'two'", "onetwo")]
    [Arguments("'one'\r\n 'two'", "onetwo")]
    [Arguments("'one'\t\n\t'two'", "onetwo")]
    [Arguments("''\n'value'\n''", "value")]
    [Arguments("'can''t'\n' stop'", "can't stop")]
    [Arguments("'café'\n' 😀'", "café 😀")]
    [Arguments("'line\ninside'\n' end'", "line\ninside end")]
    public async Task NewlineSeparatedSegmentsConcatenate(string expression, string expected)
    {
        var row = await new Database().Current.QuerySql($"SELECT {expression} AS value", CancellationToken.None).SingleAsync();
        await Assert.That(row["value"]).IsEqualTo(expected);
    }

    /// <summary>Joins a long chain of literal segments in their original order.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task LongChainConcatenates()
    {
        const int segmentCount = 64;
        var expression = string.Join("\n", Enumerable.Repeat("'ab'", segmentCount));
        var expected = string.Concat(Enumerable.Repeat("ab", segmentCount));
        var row = await new Database().Current.QuerySql($"SELECT {expression} AS value", CancellationToken.None).SingleAsync();
        await Assert.That(row["value"]).IsEqualTo(expected);
    }

    /// <summary>Rejects adjacent literals when their separating whitespace has no line break.</summary>
    /// <param name="expression">SQL literal expression.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("'one' 'two'")]
    [Arguments("'one'\t'two'")]
    [Arguments("'one'\n 'two' 'three'")]
    public async Task SameLineSegmentsAreRejected(string expression)
    {
        var sql = $"SELECT {expression} AS value";
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }
}
