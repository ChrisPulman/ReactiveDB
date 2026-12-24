// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks first-representative bits for unordered distinct DOUBLE keys.</summary>
public sealed class SqlIntegerLaneDoubleSpecialTests
{
    /// <summary>Source layout with a floating-point key.</summary>
    private const string Schema = "a DOUBLE";

    /// <summary>Unordered distinct projection over the source key.</summary>
    private const string Query = "SELECT DISTINCT a FROM t";

    /// <summary>IEEE representation of negative zero.</summary>
    private const long NegativeZeroBits = long.MinValue;

    /// <summary>IEEE representation of positive zero.</summary>
    private const long PositiveZeroBits = 0;

    /// <summary>IEEE representation of a quiet NaN with one payload.</summary>
    private const long FirstNaNBits = 0x7ff8000000000001L;

    /// <summary>IEEE representation of a quiet NaN with a different payload.</summary>
    private const long SecondNaNBits = 0x7ff8000000000002L;

    /// <summary>IEEE representation of the smallest positive subnormal.</summary>
    private const long FirstSubnormalBits = 1;

    /// <summary>IEEE representation of the next positive subnormal.</summary>
    private const long SecondSubnormalBits = 2;

    /// <summary>IEEE representation of one.</summary>
    private const long OneBits = 0x3ff0000000000000L;

    /// <summary>The next representable double above one.</summary>
    private const long OneSuccessorBits = 0x3ff0000000000001L;

    /// <summary>Signed zero and NaN peers retain the first value's exact representation.</summary>
    /// <param name="reverse">Whether the alternate representations appear first.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task DistinctZeroAndNaNRetainsFirstBits(bool reverse)
    {
        var firstZero = reverse ? PositiveZeroBits : NegativeZeroBits;
        var secondZero = reverse ? NegativeZeroBits : PositiveZeroBits;
        var firstNaN = reverse ? SecondNaNBits : FirstNaNBits;

        await AssertDistinctBitsAsync([firstZero, secondZero, firstNaN, reverse ? FirstNaNBits : SecondNaNBits], [firstZero, firstNaN]);
    }

    /// <summary>Distinct subnormals remain separate from zero and each other.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task DistinctSubnormalsRetainTheirBits() =>
        AssertDistinctBitsAsync(
            [NegativeZeroBits, FirstSubnormalBits, SecondSubnormalBits, FirstSubnormalBits, PositiveZeroBits, SecondSubnormalBits],
            [NegativeZeroBits, FirstSubnormalBits, SecondSubnormalBits]);

    /// <summary>Double values that compare as decimal peers retain the first double's bits.</summary>
    /// <param name="reverse">Whether the successor is the first representative.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task DistinctDecimalPeersRetainsFirstDoubleBits(bool reverse)
    {
        var first = reverse ? OneSuccessorBits : OneBits;
        var second = reverse ? OneBits : OneSuccessorBits;
        var equal = Convert.ToDecimal(BitConverter.Int64BitsToDouble(first)) == Convert.ToDecimal(BitConverter.Int64BitsToDouble(second));
        await AssertDistinctBitsAsync([first, second], equal ? [first] : [first, second]);
    }

    /// <summary>Executes a distinct scan and compares the exact IEEE representation of every result.</summary>
    /// <param name="input">Source double representations in encounter order.</param>
    /// <param name="expected">Expected first representative for each distinct key.</param>
    /// <returns>Test completion.</returns>
    private static async Task AssertDistinctBitsAsync(long[] input, long[] expected)
    {
        var layout = new SqlLayout(Schema);
        var result = SqlExtensions.Bind(Pull(layout, input), SqlGrammar.Parse(Query), layout.Selectors, CancellationToken.None, scan: (layout, false));
        var rows = await result.Rows.ToArrayAsync();

        await Assert.That(rows.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < expected.Length; index++)
        {
            var value = (double)rows[index]["a"]!;
            await Assert.That(BitConverter.DoubleToInt64Bits(value)).IsEqualTo(expected[index]);
        }
    }

    /// <summary>Produces raw double values without SQL literal parsing or conversion.</summary>
    /// <param name="layout">Source record layout.</param>
    /// <param name="bits">IEEE representations in encounter order.</param>
    /// <returns>Source records.</returns>
    private static async IAsyncEnumerable<SqlRecord> Pull(SqlLayout layout, long[] bits)
    {
        await Task.CompletedTask;
        for (var index = 0; index < bits.Length; index++)
        {
            yield return layout.Build([BitConverter.Int64BitsToDouble(bits[index])], index);
        }
    }
}
