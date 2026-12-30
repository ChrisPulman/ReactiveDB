// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB.Tests;

/// <summary>Checks MATH-17 carrier selection before and after evaluating the same expressions.</summary>
public sealed class WideBitCarrierMatrixTests
{
    /// <summary>Combines mixed-domain bitwise promotion with left-operand shift typing.</summary>
    /// <param name="operand">Right operand and shift count declaration.</param>
    /// <param name="promoted">Expected binary result declaration.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("TINYINT", "BIGNUM")]
    [Arguments("SMALLINT", "BIGNUM")]
    [Arguments("INTEGER", "BIGNUM")]
    [Arguments("BIGINT", "BIGNUM")]
    [Arguments("HUGEINT", "BIGNUM")]
    [Arguments("UTINYINT", "UHUGEINT")]
    [Arguments("USMALLINT", "UHUGEINT")]
    [Arguments("UINTEGER", "UHUGEINT")]
    [Arguments("UBIGINT", "UHUGEINT")]
    [Arguments("UHUGEINT", "UHUGEINT")]
    [Arguments("BIGNUM", "BIGNUM")]
    public async Task MixedProjection(string operand, string promoted)
    {
        const string projection = "SELECT u & n AS masked, n | u AS combined, xor(u,n) AS toggled, u >> n AS shifted, b >> n AS extended, b & n AS low FROM inputs";
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync($"CREATE TABLE inputs(u UHUGEINT, b BIGNUM, n {operand})", token);
        _ = await db.ExecuteSqlAsync($"CREATE TABLE empty_result AS {projection}", token);
        const string schema = "SELECT string_agg(type, ',' ORDER BY cid) AS types FROM pragma_table_info('empty_result')";
        var declaration = await db.Current.QuerySql(schema, token).SingleAsync();
        await Assert.That(declaration["types"]).IsEqualTo($"{promoted},{promoted},{promoted},UHUGEINT,BIGNUM,BIGNUM");
        _ = await db.ExecuteSqlAsync("INSERT INTO inputs VALUES ('340282366920938463463374607431768211455', -1, 1)", token);
        var row = await db.Current.QuerySql(projection, token).SingleAsync();
        var unsigned = promoted == "UHUGEINT";
        var mask = unsigned ? (object)UInt128.One : BigInteger.One;
        var all = unsigned ? (object)UInt128.MaxValue : (BigInteger)UInt128.MaxValue;
        var toggled = unsigned ? (object)(UInt128.MaxValue - 1) : (BigInteger)UInt128.MaxValue - 1;
        await Assert.That(row["masked"]).IsEqualTo(mask);
        await Assert.That(row["combined"]).IsEqualTo(all);
        await Assert.That(row["toggled"]).IsEqualTo(toggled);
        await Assert.That(row["shifted"]).IsEqualTo(UInt128.MaxValue >> 1);
        await Assert.That(row["extended"]).IsEqualTo(BigInteger.MinusOne);
        await Assert.That(row["low"]).IsEqualTo(BigInteger.One);
    }
}
