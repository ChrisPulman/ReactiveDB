// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks directional rounding without losing wide numeric precision.</summary>
public sealed class WideDirectionalTests
{
    /// <summary>Integral ceiling and floor retain both the exact value and its CLR type.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CeilingAndFloorPreserveWideIntegers()
    {
        const long odd = 9_007_199_254_740_993L;
        object[] values = [odd, -odd, (ulong)odd, (Int128)odd, -(Int128)odd, Int128.MaxValue];
        var columns = new Dictionary<string, Func<object, object?>> { ["v"] = static row => row };
        foreach (var value in values)
        {
            var row = await new[] { value }.ToAsyncEnumerable().QuerySql(
                "SELECT CEIL(v) AS c, CEILING(v) AS a, FLOOR(v) AS f FROM inputs",
                columns).SingleAsync();
            foreach (var name in new[] { "c", "a", "f" })
            {
                await Assert.That(row[name]).IsEqualTo(value);
                await Assert.That(row[name]!.GetType()).IsEqualTo(value.GetType());
            }
        }
    }

    /// <summary>EVEN rounds odd values away from zero and leaves even values unchanged.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EvenPreservesWideIntegerPrecision()
    {
        const long odd = 9_007_199_254_740_993L;
        (object Value, object Expected)[] cases =
        [
            (odd, odd + 1), (-odd, -odd - 1), (odd + 1, odd + 1), (-odd - 1, -odd - 1),
            ((ulong)odd, (ulong)odd + 1), ((ulong)odd + 1, (ulong)odd + 1),
            ((Int128)odd, (Int128)odd + 1), (-(Int128)odd, -(Int128)odd - 1),
            ((Int128)odd + 1, (Int128)odd + 1), (Int128.MinValue, Int128.MinValue),
        ];
        var columns = new Dictionary<string, Func<object, object?>> { ["v"] = static row => row };
        foreach (var (value, expected) in cases)
        {
            var row = await new[] { value }.ToAsyncEnumerable().QuerySql("SELECT EVEN(v) AS e FROM inputs", columns).SingleAsync();
            await Assert.That(row["e"]).IsEqualTo(expected);
            await Assert.That(row["e"]!.GetType()).IsEqualTo(expected.GetType());
        }
    }

    /// <summary>Decimal inputs retain exact values above binary floating-point precision.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DecimalEvenRoundsAwayFromZeroExactly()
    {
        const decimal fraction = 0.1M;
        const decimal pastEven = 1.1M;
        const int offset = 3;
        const decimal odd = 9_007_199_254_740_993M;
        (decimal Value, decimal Expected)[] cases =
        [
            (odd, odd + 1), (-odd, -odd - 1), (odd + 1, odd + 1), (-odd - 1, -odd - 1),
            (odd + fraction, odd + 1), (-odd - fraction, -odd - 1),
            (odd + pastEven, odd + offset), (-odd - pastEven, -odd - offset),
        ];
        var columns = new Dictionary<string, Func<decimal, object?>> { ["v"] = static row => row };
        foreach (var (value, expected) in cases)
        {
            var row = await new[] { value }.ToAsyncEnumerable().QuerySql("SELECT EVEN(v) AS e FROM inputs", columns).SingleAsync();
            await Assert.That(row["e"]).IsEqualTo(expected);
        }
    }

    /// <summary>Rounding an odd maximum beyond its type's range throws.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EvenRejectsOverflow()
    {
        await GroupingAssertions.CheckAsync(
            "SELECT even('79228162514264337593543950335'::DECIMAL(38,0))::VARCHAR, even('-79228162514264337593543950335'::DECIMAL(38,0))::VARCHAR",
            [["79228162514264337593543950336", "-79228162514264337593543950336"]]);
        object[] maxima = [long.MaxValue, ulong.MaxValue, Int128.MaxValue];
        var columns = new Dictionary<string, Func<object, object?>> { ["v"] = static row => row };
        foreach (var value in maxima)
        {
            await Assert.That(async () => await new[] { value }.ToAsyncEnumerable().QuerySql("SELECT EVEN(v) FROM inputs", columns).SingleAsync()).Throws<OverflowException>();
        }
    }
}
