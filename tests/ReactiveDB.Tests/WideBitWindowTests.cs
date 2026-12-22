// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB.Tests;

/// <summary>Checks wide integer bit aggregates over moving windows.</summary>
public sealed class WideBitWindowTests
{
    /// <summary>The high bit with the lowest two bits set.</summary>
    private const string HighThree = "170141183460469231731687303715884105731";

    /// <summary>The high bit with bits zero and two set.</summary>
    private const string HighFive = "170141183460469231731687303715884105733";

    /// <summary>The high bit with bit zero set.</summary>
    private const string HighOne = "170141183460469231731687303715884105729";

    /// <summary>The high bit with the lowest three bits set.</summary>
    private const string HighSeven = "170141183460469231731687303715884105735";

    /// <summary>Checks null frames, large values and removal of values from moving frames.</summary>
    /// <param name="type">SQL integer type.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("UHUGEINT")]
    [Arguments("BIGNUM")]
    public async Task MovingFramesPreserveWideBits(string type)
    {
        var sql = "SELECT bit_and(v) OVER (ORDER BY i ROWS BETWEEN 1 PRECEDING AND CURRENT ROW), "
            + "bit_or(v) OVER (ORDER BY i ROWS BETWEEN 1 PRECEDING AND CURRENT ROW), "
            + "bit_xor(v) OVER (ORDER BY i ROWS BETWEEN 1 PRECEDING AND CURRENT ROW) "
            + $"FROM (SELECT i, CAST(v AS {type}) AS v FROM (VALUES (1,NULL),(2,'{HighThree}'),"
            + $"(3,'{HighFive}'),(4,NULL),(5,NULL)) t(i,v)) inputs ORDER BY i";

        object Value(string value) => type == "UHUGEINT" ? (object)UInt128.Parse(value) : BigInteger.Parse(value);
        var three = Value(HighThree);
        var five = Value(HighFive);
        var one = Value(HighOne);
        var seven = Value(HighSeven);
        var six = Value("6");
        await GroupingAssertions.CheckAsync(
            sql,
            [
                [null, null, null],
                [three, three, three],
                [one, seven, six],
                [five, five, five],
                [null, null, null],
            ]);
    }
}
