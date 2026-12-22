// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks inverse trigonometry for wide numeric SQL operands.</summary>
public sealed class NumericInverseTrigTests
{
    /// <summary>Large positive operand beyond signed 128-bit range.</summary>
    private const string WideValue = "340282366920938463463374607431768211455";

    /// <summary>Checks inverse endpoints, wide conversion and typed null propagation.</summary>
    /// <param name="type">Wide SQL numeric type.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("UHUGEINT")]
    [Arguments("BIGNUM")]
    public async Task EndpointsAndNulls(string type)
    {
        await GroupingAssertions.CheckAsync(
            $"SELECT asin(0::{type}),asin(1::{type}),acos(0::{type}),acos(1::{type}),atan(0::{type}),atan(1::{type})",
            [[Math.Asin(0D), Math.Asin(1D), Math.Acos(0D), Math.Acos(1D), Math.Atan(0D), Math.Atan(1D)]]);
        await GroupingAssertions.CheckAsync(
            $"SELECT asin(NULL::{type}),acos(NULL::{type}),atan(NULL::{type}),atan2(NULL::{type},1::{type}),atan2(1::{type},NULL::{type})",
            [[null, null, null, null, null]]);
        var wide = double.Parse(WideValue, System.Globalization.CultureInfo.InvariantCulture);
        await GroupingAssertions.CheckAsync(
            $"SELECT atan('{WideValue}'::{type}),atan2('{WideValue}'::{type},1::{type}),atan2(1::{type},'{WideValue}'::{type})",
            [[Math.Atan(wide), Math.Atan2(wide, 1D), Math.Atan2(1D, wide)]]);
    }

    /// <summary>Checks signed quadrants and asymmetric arguments in y,x order.</summary>
    /// <param name="y">Vertical coordinate.</param>
    /// <param name="x">Horizontal coordinate.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(1, 2)]
    [Arguments(1, -2)]
    [Arguments(-1, -2)]
    [Arguments(-1, 2)]
    [Arguments(0, -1)]
    [Arguments(1, 0)]
    [Arguments(-1, 0)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Quadrants(int y, int x) =>
        GroupingAssertions.CheckAsync($"SELECT atan2({y}::BIGNUM,{x}::BIGNUM)", [[Math.Atan2(y, x)]]);

    /// <summary>Checks the negative endpoints and negative wide atan input.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NegativeBigNumbers()
    {
        var wide = double.Parse(WideValue, System.Globalization.CultureInfo.InvariantCulture);
        await GroupingAssertions.CheckAsync(
            $"SELECT asin(-1::BIGNUM),acos(-1::BIGNUM),atan('-{WideValue}'::BIGNUM)",
            [[Math.Asin(-1D), Math.Acos(-1D), Math.Atan(-wide)]]);
    }

    /// <summary>Rejects out-of-domain wide inverse arguments.</summary>
    /// <param name="function">Inverse function.</param>
    /// <param name="literal">Typed argument outside the unit interval.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("asin", "2::UHUGEINT")]
    [Arguments("acos", "2::UHUGEINT")]
    [Arguments("asin", "2::BIGNUM")]
    [Arguments("acos", "-2::BIGNUM")]
    public async Task InvalidDomain(string function, string literal) =>
        await Assert.That(async () => await new Database().Current.QuerySql($"SELECT {function}({literal})", CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
}
