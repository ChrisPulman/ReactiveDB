// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises SQL binary geometry bindings.</summary>
public sealed class SqlSpatialBinaryTests
{
    /// <summary>Point (1, 2) in little-endian WKB.</summary>
    private const string PointHex = "0101000000000000000000F03F0000000000000040";

    /// <summary>Point (1, 2) in big-endian WKB.</summary>
    private const string BigEndianPointHex = "00000000013FF00000000000004000000000000000";

    /// <summary>Binary geometry constructor name.</summary>
    private const string FromWkb = "ST_GEOMFROMWKB";

    /// <summary>Reads both byte orders and emits the known little-endian representation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BinaryGeometry_RoundTripsKnownPoint()
    {
        foreach (var hex in new[] { PointHex, BigEndianPointHex })
        {
            var bytes = Convert.FromHexString(hex);
            foreach (var input in new object[] { bytes, new Blob(bytes) })
            {
                var parse = SqlSpatialBinary.Bind<int>(FromWkb, [_ => input])!;
                var geometry = parse(0);
                foreach (var name in new[] { "ST_ASWKB", "ST_ASBINARY" })
                {
                    var write = SqlSpatialBinary.Bind<int>(name, [_ => geometry])!;
                    var blob = (Blob)write(0)!;
                    await Assert.That(Convert.ToHexString(blob.Bytes)).IsEqualTo(PointHex);
                }
            }
        }
    }

    /// <summary>Rejects malformed input, wrong types, and incorrect arity.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BinaryGeometry_ValidatesOperands()
    {
        await Assert.That(SqlSpatialBinary.Bind<int>("OTHER", [])).IsNull();
        foreach (var name in new[] { "ST_ASWKB", "ST_ASBINARY", FromWkb })
        {
            await Assert.That(() => SqlSpatialBinary.Bind<int>(name, [])).Throws<FormatException>();
            await Assert.That(() => SqlSpatialBinary.Bind<int>(name, [static _ => null, static _ => null])).Throws<FormatException>();
            await Assert.That(SqlSpatialBinary.Bind<int>(name, [static _ => null])!(0)).IsNull();
            await Assert.That(() => SqlSpatialBinary.Bind<int>(name, [static _ => "bad"])!(0)).Throws<FormatException>();
        }

        await Assert.That(static () => SqlSpatialBinary.Bind<int>(FromWkb, [static _ => new byte[] { 1 }])!(0)).Throws<FormatException>();
    }
}
