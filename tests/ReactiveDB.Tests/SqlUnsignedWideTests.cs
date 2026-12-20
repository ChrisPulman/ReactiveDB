// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.Tests;

/// <summary>Exercises unsigned 128-bit values through the public SQL query surface.</summary>
public sealed class SqlUnsignedWideTests
{
    /// <summary>Largest unsigned 128-bit integer in invariant decimal notation.</summary>
    private const string Maximum = "340282366920938463463374607431768211455";

    /// <summary>First integer outside the unsigned 128-bit range.</summary>
    private const string Overflow = "340282366920938463463374607431768211456";

    /// <summary>First unsigned value outside the signed 128-bit range.</summary>
    private const string AboveSigned = "170141183460469231731687303715884105728";

    /// <summary>Checks canonical and alias casts and lossless text round trips.</summary>
    /// <returns>Completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task CastsAndRoundTrips() => GroupingAssertions.CheckAsync(
        $"SELECT CAST('{Maximum}' AS UHUGEINT), CAST('{Maximum}' AS UINT128), "
        + $"CAST(CAST('{Maximum}' AS UHUGEINT) AS VARCHAR), CAST(1 AS UHUGEINT)",
        [[UInt128.MaxValue, UInt128.MaxValue, Maximum, UInt128.One]]);

    /// <summary>Checks unsigned range errors, malformed input and null propagation.</summary>
    /// <returns>Completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task TryCastFailuresAndNulls() => GroupingAssertions.CheckAsync(
        $"SELECT TRY_CAST('{Overflow}' AS UHUGEINT), TRY_CAST(-1 AS UHUGEINT), "
        + $"TRY_CAST('bad' AS UHUGEINT), CAST(NULL AS UHUGEINT), TRY_CAST('{Maximum}'::UHUGEINT AS HUGEINT)",
        [[null, null, null, null, null]]);

    /// <summary>Checks that ordinary casts reject values outside the unsigned range.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task CastOverflow()
    {
        foreach (var value in new[] { Overflow, "-1" })
        {
            await Assert.That(async () => await new Database().Current.QuerySql(
                $"SELECT CAST('{value}' AS UHUGEINT)",
                CancellationToken.None).SingleAsync()).Throws<FormatException>();
        }
    }

    /// <summary>Checks exact comparisons across signed and unsigned boundaries.</summary>
    /// <returns>Completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task MixedComparisons() => GroupingAssertions.CheckAsync(
        $"SELECT '{AboveSigned}'::UHUGEINT > '170141183460469231731687303715884105727'::HUGEINT, "
        + $"'{Maximum}'::UHUGEINT > -1::HUGEINT, '{Maximum}'::UHUGEINT = '{Maximum}'::UHUGEINT",
        [[true, true, true]]);

    /// <summary>Checks arithmetic retains the integer bits above the signed range.</summary>
    /// <returns>Completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Arithmetic() => GroupingAssertions.CheckAsync(
        $"SELECT '{AboveSigned}'::UHUGEINT + 1::UHUGEINT, '{Maximum}'::UHUGEINT - 1::UHUGEINT",
        [[UInt128.Parse(AboveSigned, CultureInfo.InvariantCulture) + UInt128.One, UInt128.MaxValue - UInt128.One]]);

    /// <summary>Checks type inference for a UInt128 scalar emitted by a SQL function.</summary>
    /// <returns>Completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ScalarInference() => GroupingAssertions.CheckAsync(
        "SELECT typeof(md5_number('abc')), typeof(CAST(1 AS UINT128))",
        [["UHUGEINT", "UHUGEINT"]]);
}
