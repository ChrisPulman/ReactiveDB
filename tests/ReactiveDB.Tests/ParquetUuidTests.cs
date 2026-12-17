// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>UUID logical annotation validation and byte ordering.</summary>
public sealed class ParquetUuidTests
{
    /// <summary>Fixture wire constant.</summary>
    private const int Wire6 = 6;

    /// <summary>Fixture wire constant.</summary>
    private const int Wire7 = 7;

    /// <summary>Fixture wire constant.</summary>
    private const int Wire15 = 15;

    /// <summary>Fixture wire constant.</summary>
    private const int Wire16 = 16;

    /// <summary>Checks network ordering, high bits, repeated dictionary values and nulls.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task NetworkOrder()
    {
        var bytes = Convert.FromHexString("00112233445566778899AABBCCDDEEFF");
        object?[] values = [bytes, null, bytes, new byte[Wire16], Convert.FromHexString("FFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFF")];
        await Assert.That(Parquet.ReadUuid(Field(), Wire7, Wire16, values)).IsTrue();
        await Assert.That(values[0]).IsEqualTo(Guid.Parse("00112233-4455-6677-8899-aabbccddeeff"));
        await Assert.That(values[1]).IsNull();
        await Assert.That(values[2]).IsEqualTo(values[0]);
        await Assert.That(values[3]).IsEqualTo(Guid.Empty);
        await Assert.That(values[4]).IsEqualTo(Guid.Parse("ffffffff-ffff-ffff-ffff-ffffffffffff"));
        await Assert.That(Parquet.ReadUuid(new(), Wire7, Wire16, [])).IsFalse();
        await Assert.That(Parquet.ReadUuid(new() { [10] = new Dictionary<int, object>() }, Wire7, Wire16, [])).IsFalse();
        await Assert.That(Parquet.ReadUuid(Field(), Wire7, Wire16, [])).IsTrue();
        object?[] routed = [bytes];
        Parquet.ReadUuidOrConvert(Field(), Wire7, Wire16, routed);
        await Assert.That(routed[0]).IsEqualTo(values[0]);
    }

    /// <summary>Rejects malformed combinations and invalid decoded values.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task Invalid()
    {
        await Assert.That(static () => Parquet.ReadUuid(null!, Wire7, Wire16, [])).Throws<ArgumentNullException>();
        await Assert.That(static () => Parquet.ReadUuid(Field(), Wire7, Wire16, null!)).Throws<ArgumentNullException>();
        await Assert.That(static () => Parquet.ReadUuid(Field(), Wire6, Wire16, [])).Throws<FormatException>();
        await Assert.That(static () => Parquet.ReadUuid(Field(), Wire7, Wire15, [])).Throws<FormatException>();
        var converted = Field();
        converted[Wire6] = 0;
        await Assert.That(() => Parquet.ReadUuid(converted, Wire7, Wire16, [])).Throws<FormatException>();
        var union = Field();
        ((Dictionary<int, object>)union[10])[1] = new Dictionary<int, object>();
        await Assert.That(() => Parquet.ReadUuid(union, Wire7, Wire16, [])).Throws<FormatException>();
        var payload = Field();
        ((Dictionary<int, object>)((Dictionary<int, object>)payload[10])[14])[1] = 1;
        await Assert.That(() => Parquet.ReadUuid(payload, Wire7, Wire16, [])).Throws<FormatException>();
        await Assert.That(static () => Parquet.ReadUuid(Field(), Wire7, Wire16, [1])).Throws<FormatException>();
        await Assert.That(static () => Parquet.ReadUuid(Field(), Wire7, Wire16, [new byte[Wire15]])).Throws<FormatException>();
    }

    /// <summary>Creates a UUID logical annotation.</summary>
    /// <returns>The field metadata.</returns>
    private static Dictionary<int, object> Field() => new() { [10] = new Dictionary<int, object> { [14] = new Dictionary<int, object>() } };
}
