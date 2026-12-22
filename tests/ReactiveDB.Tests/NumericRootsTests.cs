// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks wide integral inputs to roots and exponential functions.</summary>
public sealed class NumericRootsTests
{
    /// <summary>Exact power of two above the signed 64-bit range.</summary>
    private const string Wide = "18446744073709551616";

    /// <summary>Checks conversion to DOUBLE before mathematical evaluation.</summary>
    /// <param name="type">Wide integral SQL type.</param>
    /// <param name="operation">Mathematical function.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("BIGNUM", "sqrt")]
    [Arguments("UHUGEINT", "sqrt")]
    [Arguments("BIGNUM", "cbrt")]
    [Arguments("UHUGEINT", "cbrt")]
    [Arguments("BIGNUM", "exp")]
    [Arguments("UHUGEINT", "exp")]
    public async Task WidePositiveInputs(string type, string operation)
    {
        const double input = 18446744073709551616D;
        var expected = operation switch
        {
            "sqrt" => Math.Sqrt(input),
            "cbrt" => Math.Cbrt(input),
            _ => Math.Exp(input),
        };
        var expression = $"{operation}(CAST('{Wide}' AS {type}))";
        var row = await new Database().Current.QuerySql($"SELECT {expression} AS value, typeof({expression}) AS kind", CancellationToken.None).SingleAsync();
        await Assert.That(row["value"]).IsEqualTo(expected);
        await Assert.That(row["kind"]).IsEqualTo("DOUBLE");
    }

    /// <summary>Checks real negative cube roots and exponential underflow.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NegativeBignum()
    {
        const double input = -18446744073709551616D;
        await GroupingAssertions.CheckAsync(
            $"SELECT cbrt(CAST('-{Wide}' AS BIGNUM)), exp(CAST('-{Wide}' AS BIGNUM))",
            [[Math.Cbrt(input), Math.Exp(input)]]);
        await Assert.That(static async () => await new Database().Current.QuerySql(
            "SELECT sqrt(CAST('-18446744073709551616' AS BIGNUM))",
            CancellationToken.None).SingleAsync()).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Checks typed SQL nulls propagate through every operation.</summary>
    /// <param name="type">Wide integral SQL type.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("BIGNUM")]
    [Arguments("UHUGEINT")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task NullInputs(string type) =>
        GroupingAssertions.CheckAsync($"SELECT sqrt(NULL::{type}), cbrt(NULL::{type}), exp(NULL::{type})", [[null, null, null]]);
}
