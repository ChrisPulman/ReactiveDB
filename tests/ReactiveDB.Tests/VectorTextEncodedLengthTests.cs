// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks UTF8 byte and bit length predicates across SQL execution engines.</summary>
public sealed class VectorTextEncodedLengthTests
{
    /// <summary>Two encoded lengths match.</summary>
    private const long Two = 2;

    /// <summary>Three encoded lengths match.</summary>
    private const long Three = 3;

    /// <summary>All non-null values match.</summary>
    private const long Five = 5;

    /// <summary>Compares encoded lengths to signed bounds in both operand orders and intervals.</summary>
    /// <param name="predicate">Text measure predicate.</param>
    /// <param name="count">Independent expected count.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("STRLEN(s) = 7", 1L)]
    [Arguments("7 = STRLEN(s)", 1L)]
    [Arguments("STRLEN(s) <> 2", 4L)]
    [Arguments("2 != STRLEN(s)", 4L)]
    [Arguments("STRLEN(s) < 2", Two)]
    [Arguments("2 > STRLEN(s)", Two)]
    [Arguments("STRLEN(s) <= 2", Three)]
    [Arguments("2 >= STRLEN(s)", Three)]
    [Arguments("STRLEN(s) > -1", Five)]
    [Arguments("-1 < STRLEN(s)", Five)]
    [Arguments("STRLEN(s) >= 4", Two)]
    [Arguments("4 <= STRLEN(s)", Two)]
    [Arguments("STRLEN(s) = -1", 0L)]
    [Arguments("STRLEN(s) BETWEEN 2 AND 4", Two)]
    [Arguments("STRLEN(s) NOT BETWEEN 2 AND 4", Three)]
    [Arguments("STRLEN(s) BETWEEN 4 AND 2", 0L)]
    [Arguments("BIT_LENGTH(s) = 56", 1L)]
    [Arguments("56 = BIT_LENGTH(s)", 1L)]
    [Arguments("BIT_LENGTH(s) BETWEEN 8 AND 32", Three)]
    [Arguments("BIT_LENGTH(s) NOT BETWEEN 8 AND 32", Two)]
    [Arguments("BIT_LENGTH(s) > -9223372036854775808", Five)]
    [Arguments("-9223372036854775808 < BIT_LENGTH(s)", Five)]
    [Arguments("BIT_LENGTH(s) <= 9223372036854775807", Five)]
    [Arguments("9223372036854775807 >= BIT_LENGTH(s)", Five)]
    [Arguments("STRLEN(s) BETWEEN -9223372036854775808 AND 9223372036854775807", Five)]
    public async Task EncodedLengthMatchesScalarPaths(string predicate, long count)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE t(s VARCHAR)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("INSERT INTO t VALUES (''),('a'),('é'),('😀'),('aé😀'),(NULL)", CancellationToken.None);
        var where = await SqlVectorizedFixture.AssertEquivalentAsync(
            database,
            $"SELECT COUNT(*) AS n FROM t WHERE {predicate}",
            SqlVectorizedFixture.FilteredAggregate);
        var filter = await SqlVectorizedFixture.AssertEquivalentAsync(
            database,
            $"SELECT COUNT(*) FILTER (WHERE {predicate}) AS n FROM t",
            SqlVectorizedFixture.LocalAggregate);
        await Assert.That(where.StartsWith('!')).IsFalse();
        await Assert.That(filter.StartsWith('!')).IsFalse();
        await Assert.That(where).IsEqualTo($"n=Int64:{count};\n");
        await Assert.That(filter).IsEqualTo(where);
    }
}
