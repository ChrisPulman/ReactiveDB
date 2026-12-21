// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Numerics;

namespace ReactiveDB.Tests;

/// <summary>Checks canonical exact numeric ordering keys.</summary>
public sealed class SqlVariantNumericKeyTests
{
    /// <summary>Keys preserve exact ordering across widths, scales, signs, and magnitudes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task KeysPreserveNumericOrderAndArePrefixFree()
    {
        const int radix = 10;
        const int exponent = 200;
        const int fractionalCoefficient = 123;
        const int scale = 2;
        var huge = BigInteger.Pow(radix, exponent);
        object[] values =
        [
            -huge, Int128.MinValue, long.MinValue, -1.23M, -1M, new ExactDecimal(-1, scale), 0, new ExactDecimal(0, scale),
            (sbyte)1, (byte)1, (short)1, (ushort)1, 1, 1U, 1L, 1UL, (Int128)1, (UInt128)1, BigInteger.One, 1.00M,
            new ExactDecimal(fractionalCoefficient, scale), decimal.MaxValue, UInt128.MaxValue, huge, huge + 1,
        ];
        foreach (var left in values)
        {
            foreach (var right in values)
            {
                var first = Key(left);
                var second = Key(right);
                var expected = Math.Sign(SqlVariantOrder.Compare(left, right));
                await Assert.That(Math.Sign(first.AsSpan().SequenceCompareTo(second))).IsEqualTo(expected);
                if (expected == 0)
                {
                    continue;
                }

                await Assert.That(first.AsSpan().StartsWith(second)).IsFalse();
                await Assert.That(second.AsSpan().StartsWith(first)).IsFalse();
            }
        }
    }

    /// <summary>Rejects a scalar from another domain.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InvalidDomain() =>
        await Assert.That(static () => Key(1D)).Throws<ArgumentException>();

    /// <summary>Encodes one exact value.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The encoded key.</returns>
    private static byte[] Key(object value)
    {
        var writer = new ArrayBufferWriter<byte>();
        SqlVariantNumericKey.Write(writer, value);
        return writer.WrittenSpan.ToArray();
    }
}
