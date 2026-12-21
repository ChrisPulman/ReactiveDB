// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;

namespace ReactiveDB.Tests;

/// <summary>Checks scalar binary keys against variant comparison.</summary>
public sealed class SqlVariantBinaryKeyTests
{
    /// <summary>Scalar keys preserve ordering and cannot prefix another distinct key.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ScalarKeysPreserveComparison()
    {
        object[][] categories =
        [
            [string.Empty, "\0", "\0a", "A", "a", "\u00ff", "\u0100", "\ud800", "\uffff"],
            [new Blob([]), new Blob([0]), new Blob([0, 0]), new Blob([1]), new Blob([byte.MaxValue])],
            [BitString.Parse(string.Empty), BitString.Parse("0"), BitString.Parse("00"), BitString.Parse("00000000"), BitString.Parse("000000000"), BitString.Parse("01"), BitString.Parse("1")],
            [false, true],
            [Guid.Empty, Guid.Parse("00000001-0000-0000-0000-000000000000"), Guid.Parse("80000000-0000-0000-0000-000000000000"), Guid.Parse("ffffffff-ffff-ffff-ffff-ffffffffffff")],
        ];
        foreach (var category in categories)
        {
            foreach (var left in category)
            {
                foreach (var right in category)
                {
                    var first = Encode(left);
                    var second = Encode(right);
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
    }

    /// <summary>Rejects foreign payloads.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InvalidDomain() =>
        await Assert.That(static () => Encode(1D)).Throws<ArgumentException>();

    /// <summary>Encodes a scalar for comparison.</summary>
    /// <param name="value">Scalar payload.</param>
    /// <returns>The key bytes.</returns>
    private static byte[] Encode(object value)
    {
        var writer = new ArrayBufferWriter<byte>();
        SqlVariantBinaryKey.Write(writer, value);
        return writer.WrittenSpan.ToArray();
    }
}
