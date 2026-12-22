// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks hyperbolic functions on extended integer inputs.</summary>
public sealed class NumericHyperbolicTests
{
    /// <summary>Converts signed BIGNUM and unsigned UHUGEINT operands to double for each function.</summary>
    /// <param name="operand">Typed SQL integer expression.</param>
    /// <param name="number">Equivalent double input.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("'0'::BIGNUM", 0D)]
    [Arguments("'1'::BIGNUM", 1D)]
    [Arguments("'-1'::BIGNUM", -1D)]
    [Arguments("'0'::UHUGEINT", 0D)]
    [Arguments("'1'::UHUGEINT", 1D)]
    public async Task FiniteValues(string operand, double number)
    {
        var sql = $"SELECT sinh({operand}), cosh({operand}), tanh({operand})";
        await GroupingAssertions.CheckAsync(sql, [[Math.Sinh(number), Math.Cosh(number), Math.Tanh(number)]]);
    }

    /// <summary>Preserves signed overflow and saturation at large extended integer magnitudes.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task LargeMagnitudes()
    {
        const string maxUnsigned = "340282366920938463463374607431768211455";
        await GroupingAssertions.CheckAsync(
            "SELECT sinh('1000'::BIGNUM), cosh('1000'::BIGNUM), tanh('1000'::BIGNUM), sinh('-1000'::BIGNUM), cosh('-1000'::BIGNUM), tanh('-1000'::BIGNUM)",
            [[double.PositiveInfinity, double.PositiveInfinity, 1D, double.NegativeInfinity, double.PositiveInfinity, -1D]]);
        await GroupingAssertions.CheckAsync(
            $"SELECT sinh('{maxUnsigned}'::UHUGEINT), cosh('{maxUnsigned}'::UHUGEINT), tanh('{maxUnsigned}'::UHUGEINT)",
            [[double.PositiveInfinity, double.PositiveInfinity, 1D]]);
    }

    /// <summary>Retains finite double results near the hyperbolic overflow boundary.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task FiniteBoundary()
    {
        const double boundary = 710;
        await GroupingAssertions.CheckAsync(
            "SELECT sinh('710'::BIGNUM), cosh('710'::UHUGEINT), tanh('-710'::BIGNUM)",
            [[Math.Sinh(boundary), Math.Cosh(boundary), Math.Tanh(-boundary)]]);
    }

    /// <summary>Propagates typed nulls for all three functions.</summary>
    /// <param name="type">Extended integer type.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("BIGNUM")]
    [Arguments("UHUGEINT")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task TypedNulls(string type) =>
        GroupingAssertions.CheckAsync($"SELECT sinh(CAST(NULL AS {type})), cosh(CAST(NULL AS {type})), tanh(CAST(NULL AS {type}))", [[null, null, null]]);
}
