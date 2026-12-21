// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks exact temporal variant categories, storage, and comparison.</summary>
public sealed class SqlVariantTemporalTests
{
    /// <summary>Rejects unsupported temporal tags during encoding.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InvalidTags()
    {
        await Assert.That(static () => SqlVariantTemporal.Encode(1)).Throws<FormatException>();
        await Assert.That(static () => Variant.Create(new SqlExtendedTemporal(0, (SqlTemporalUnit)(-1)))).Throws<FormatException>();
        var key = new System.Buffers.ArrayBufferWriter<byte>();
        SqlVariantTimeKey.Write(key, new SqlExtendedTemporal(0, SqlTemporalUnit.Nanosecond));
        await Assert.That(key.WrittenCount > 0).IsTrue();
    }

    /// <summary>Renders the full nanosecond suffix and UTC indicator.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NanosecondText()
    {
        var variant = Variant.Create(new NanosecondTimestamp(1, true));
        await Assert.That(variant.ToString()).IsEqualTo("1970-01-01 00:00:00.000000001+00:00");
    }

    /// <summary>All extended units retain their exact unit and count, including infinities.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExtendedTemporalRoundTrips()
    {
        (SqlTemporalUnit Unit, string Category)[] units =
        [
            (SqlTemporalUnit.Date, "DATE"),
            (SqlTemporalUnit.Second, "TIMESTAMP_S"),
            (SqlTemporalUnit.Millisecond, "TIMESTAMP_MS"),
            (SqlTemporalUnit.Microsecond, "TIMESTAMP"),
            (SqlTemporalUnit.Nanosecond, "TIMESTAMP_NS"),
            (SqlTemporalUnit.Instant, "TIMESTAMPTZ"),
        ];
        long[] counts = [long.MinValue, long.MinValue + 1, -1, 0, 1, long.MaxValue - 1, long.MaxValue];
        foreach (var (unit, category) in units)
        {
            foreach (var count in counts)
            {
                var value = new SqlExtendedTemporal(count, unit);
                var variant = Variant.Create(value);
                await Assert.That(variant.Type).IsEqualTo(category);
                await Assert.That(variant.Value).IsEqualTo(value);
                var decoded = SqlVariantLeaf.Decode(category, SqlVariantLeaf.Encode(value));
                await Assert.That(decoded).IsEqualTo(value);
                await Assert.That(decoded.GetType()).IsEqualTo(typeof(SqlExtendedTemporal));
                var restored = Variant.Create(decoded);
                await Assert.That(restored.Equals(variant)).IsTrue();
                await Assert.That(restored.GetHashCode()).IsEqualTo(variant.GetHashCode());
            }
        }
    }

    /// <summary>Preserves full nanosecond precision and the UTC flag across storage.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NanosecondTimestampRoundTrips()
    {
        Int128[] counts = [Int128.MinValue, (Int128)long.MinValue - 1, -1, 0, 1, (Int128)long.MaxValue + 1, Int128.MaxValue];
        foreach (var adjusted in new[] { false, true })
        {
            foreach (var count in counts)
            {
                var value = new NanosecondTimestamp(count, adjusted);
                var variant = Variant.Create(value);
                var category = adjusted ? "TIMESTAMPTZ_NS" : "TIMESTAMP_NS";
                await Assert.That(variant.Type).IsEqualTo(category);
                var decoded = SqlVariantLeaf.Decode(category, SqlVariantLeaf.Encode(value));
                await Assert.That(decoded).IsEqualTo(value);
                await Assert.That(decoded.GetType()).IsEqualTo(typeof(NanosecondTimestamp));
                await Assert.That(Variant.Create(decoded).GetHashCode()).IsEqualTo(variant.GetHashCode());
            }
        }
    }

    /// <summary>Rejects malformed, mismatched, and unsupported temporal payloads.</summary>
    /// <param name="category">Stored logical type.</param>
    /// <param name="payload">Invalid encoded value.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("DATE", "e:1:0")]
    [Arguments("TIMESTAMP_S", "e:0:0")]
    [Arguments("TIMESTAMP_MS", "e:9:0")]
    [Arguments("TIMESTAMP_NS", "e:4:bad")]
    [Arguments("TIMESTAMP_NS", "e:4:0:extra")]
    [Arguments("TIMESTAMPTZ_NS", "n:bad")]
    [Arguments("TIMESTAMP", "e:3:")]
    [Arguments("TIMESTAMPTZ", "e:-1:0")]
    [Arguments("DATE", "e:0:0:extra")]
    public async Task InvalidPayloadThrows(string category, string payload) =>
        await Assert.That(() => SqlVariantLeaf.Decode(category, payload)).Throws<FormatException>();

    /// <summary>Equivalent values in a shared category compare and hash identically.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TemporalOrderingAndHashAreConsistent()
    {
        object[] left =
        [
            new SqlExtendedTemporal(0, SqlTemporalUnit.Date),
            new SqlExtendedTemporal(0, SqlTemporalUnit.Microsecond),
            new SqlExtendedTemporal(0, SqlTemporalUnit.Instant),
            new SqlExtendedTemporal(1, SqlTemporalUnit.Nanosecond),
        ];
        object[] equal =
        [
            DateOnly.FromDateTime(DateTime.UnixEpoch),
            DateTime.UnixEpoch,
            DateTimeOffset.UnixEpoch,
            new NanosecondTimestamp(1, false),
        ];
        for (var index = 0; index < left.Length; index++)
        {
            var a = Variant.Create(left[index]);
            var b = Variant.Create(equal[index]);
            await Assert.That(a.Equals(b)).IsTrue();
            await Assert.That(a.GetHashCode()).IsEqualTo(b.GetHashCode());
            await Assert.That(SqlVariantOrder.Compare(a.Value, b.Value)).IsEqualTo(0);
        }

        var negativeInfinity = new SqlExtendedTemporal(long.MinValue, SqlTemporalUnit.Microsecond);
        var finite = new SqlExtendedTemporal(0, SqlTemporalUnit.Microsecond);
        var positiveInfinity = new SqlExtendedTemporal(long.MaxValue, SqlTemporalUnit.Microsecond);
        await Assert.That(SqlVariantOrder.Compare(negativeInfinity, finite)).IsLessThan(0);
        await Assert.That(SqlVariantOrder.Compare(finite, positiveInfinity)).IsLessThan(0);
        await Assert.That(SqlVariantOrder.Compare(new NanosecondTimestamp(-1, true), new NanosecondTimestamp(1, true))).IsLessThan(0);
    }
}
