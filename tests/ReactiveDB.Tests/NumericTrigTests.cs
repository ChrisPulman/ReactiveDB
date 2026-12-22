// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.Tests;

/// <summary>Checks trigonometric conversion of wide SQL integer operands.</summary>
public sealed class NumericTrigTests
{
    /// <summary>Wide integers convert to double before the trigonometric operation.</summary>
    /// <param name="type">SQL input type.</param>
    /// <param name="digits">Integer literal.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("BIGNUM", "9223372036854775809")]
    [Arguments("BIGNUM", "-1234567890123456789012345678901234567890")]
    [Arguments("UHUGEINT", "9223372036854775809")]
    [Arguments("UHUGEINT", "340282366920938463463374607431768211455")]
    public async Task WideIntegerInputs(string type, string digits)
    {
        var input = double.Parse(digits, CultureInfo.InvariantCulture);
        var sql = $"SELECT sin('{digits}'::{type}) AS s, cos('{digits}'::{type}) AS c, tan('{digits}'::{type}) AS t, cot('{digits}'::{type}) AS ct";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That((double)row["s"]!).IsEqualTo(Math.Sin(input));
        await Assert.That((double)row["c"]!).IsEqualTo(Math.Cos(input));
        await Assert.That((double)row["t"]!).IsEqualTo(Math.Tan(input));
        await Assert.That((double)row["ct"]!).IsEqualTo(1 / Math.Tan(input));
    }

    /// <summary>Null wide integer operands propagate through each function.</summary>
    /// <param name="type">SQL input type.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("BIGNUM")]
    [Arguments("UHUGEINT")]
    public async Task NullInputs(string type)
    {
        var sql = $"SELECT sin(NULL::{type}) AS s, cos(NULL::{type}) AS c, tan(NULL::{type}) AS t, cot(NULL::{type}) AS ct";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["s"]).IsNull();
        await Assert.That(row["c"]).IsNull();
        await Assert.That(row["t"]).IsNull();
        await Assert.That(row["ct"]).IsNull();
    }
}
