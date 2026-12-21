// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;

namespace ReactiveDB.Tests;

/// <summary>Checks exact temporal ordering key encodings.</summary>
public sealed class SqlVariantTimeKeyTests
{
    /// <summary>Checks signed nanosecond boundaries and infinity markers.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OrdersExactTemporalValues()
    {
        object[] values =
        [
            new SqlExtendedTemporal(long.MinValue, SqlTemporalUnit.Nanosecond),
            new NanosecondTimestamp(Int128.MinValue, false),
            new NanosecondTimestamp(-1, false),
            new NanosecondTimestamp(0, false),
            new NanosecondTimestamp(1, false),
            new NanosecondTimestamp(Int128.MaxValue, false),
            new SqlExtendedTemporal(long.MaxValue, SqlTemporalUnit.Nanosecond),
        ];
        for (var index = 1; index < values.Length; index++)
        {
            await Assert.That(Key(values[index - 1]).AsSpan().SequenceCompareTo(Key(values[index])) < 0).IsTrue();
        }
    }

    /// <summary>Checks equivalent representations share one payload.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NormalizesEquivalentClocks()
    {
        var epoch = Key(new NanosecondTimestamp(0, false));
        await Assert.That(epoch.AsSpan().SequenceEqual(Key(DateTime.UnixEpoch))).IsTrue();
        await Assert.That(epoch.AsSpan().SequenceEqual(Key(DateTimeOffset.UnixEpoch))).IsTrue();
        await Assert.That(epoch.AsSpan().SequenceEqual(Key(DateOnly.FromDateTime(DateTime.UnixEpoch)))).IsTrue();
        await Assert.That(Key(TimeOnly.MinValue).AsSpan().SequenceEqual(Key(TimeSpan.Zero))).IsTrue();
        const int keySize = 17;
        await Assert.That(epoch.Length).IsEqualTo(keySize);
    }

    /// <summary>Rejects foreign payloads.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InvalidDomain() =>
        await Assert.That(static () => Key(1D)).Throws<ArgumentException>();

    /// <summary>Encodes a scalar payload.</summary>
    /// <param name="value">Temporal scalar.</param>
    /// <returns>Encoded bytes.</returns>
    private static byte[] Key(object value)
    {
        var writer = new ArrayBufferWriter<byte>();
        SqlVariantTimeKey.Write(writer, value);
        return writer.WrittenSpan.ToArray();
    }
}
