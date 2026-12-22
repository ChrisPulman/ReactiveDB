// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks signed minimum quotient and remainder across SQL execution paths.</summary>
public sealed class BatchQuotientOverflowTests
{
    /// <summary>Rows spanning multiple batches and a partial tail.</summary>
    private const int RowCount = 4099;

    /// <summary>Expected plan for lowered arithmetic.</summary>
    private const string Projection = "scan, computed projection";

    /// <summary>Same-width division of the signed minimum by minus one overflows.</summary>
    /// <param name="type">SQL integer type.</param>
    /// <param name="minimum">Minimum value as a SQL literal.</param>
    /// <param name="plan">Expected execution plan.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("TINYINT", "-128", Projection)]
    [Arguments("SMALLINT", "-32768", Projection)]
    [Arguments("INTEGER", "-2147483648", Projection)]
    [Arguments("BIGINT", "-9223372036854775808", Projection)]
    [Arguments("HUGEINT", "'-170141183460469231731687303715884105728'", SqlVectorizedFixture.None)]
    public async Task Divide_MinimumByMinusOne_Overflows(string type, string minimum, string plan)
    {
        var database = await CreateAsync(type, minimum);
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(database, "SELECT a // b AS value FROM t", plan);
        await Assert.That(result).IsEqualTo("!OverflowException");
    }

    /// <summary>Same-width remainder of the signed minimum by minus one is zero.</summary>
    /// <param name="type">SQL integer type.</param>
    /// <param name="minimum">Minimum value as a SQL literal.</param>
    /// <param name="plan">Expected execution plan.</param>
    /// <param name="resultType">Expected CLR result type.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("TINYINT", "-128", Projection, "SByte")]
    [Arguments("SMALLINT", "-32768", Projection, "Int16")]
    [Arguments("INTEGER", "-2147483648", Projection, "Int32")]
    [Arguments("BIGINT", "-9223372036854775808", Projection, "Int64")]
    [Arguments("HUGEINT", "'-170141183460469231731687303715884105728'", SqlVectorizedFixture.None, "Int128")]
    public async Task Remainder_MinimumByMinusOne_ReturnsZero(string type, string minimum, string plan, string resultType)
    {
        var database = await CreateAsync(type, minimum);
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(database, "SELECT a % b AS value FROM t", plan);
        var expected = string.Concat(Enumerable.Repeat($"value={resultType}:0;\n", RowCount));
        await Assert.That(result).IsEqualTo(expected);
    }

    /// <summary>Creates same-width columns containing signed minimum and minus one.</summary>
    /// <param name="type">SQL integer type.</param>
    /// <param name="minimum">Minimum value as a SQL literal.</param>
    /// <returns>The populated database.</returns>
    private static async Task<Database> CreateAsync(string type, string minimum)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync($"CREATE TABLE t (a {type}, b {type})", CancellationToken.None);
        _ = await database.ExecuteSqlAsync($"INSERT INTO t SELECT {minimum}, -1 FROM range({RowCount})", CancellationToken.None);
        return database;
    }
}
