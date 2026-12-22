// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB.Tests;

/// <summary>Checks exact logical decimal bytes and fixed encodings.</summary>
public sealed class AvroLogicalDecimalTests
{
    /// <summary>Decimal scale used by the fixtures.</summary>
    private const int Scale = 2;

    /// <summary>Single record block size.</summary>
    private const int BlockSize = 1;

    /// <summary>Variable-width decimal schema.</summary>
    private const string BytesType = """{"type":"bytes","logicalType":"decimal","precision":40,"scale":2}""";

    /// <summary>Fixed decimal schema requiring sign extension.</summary>
    private const string FixedType = """{"type":"fixed","name":"D","size":20,"logicalType":"decimal","precision":40,"scale":2}""";

    /// <summary>Explicit physical value distinct from the schema default.</summary>
    private static readonly byte[] ExplicitCoefficient = [99];

    /// <summary>Checks wide positive and negative exact values using both physical encodings.</summary>
    /// <param name="fixedWidth">Whether to encode a fixed-width decimal.</param>
    /// <param name="text">Unscaled integer coefficient.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false, "1234567890123456789012345678901234567890")]
    [Arguments(false, "-1234567890123456789012345678901234567890")]
    [Arguments(true, "1234567890123456789012345678901234567890")]
    [Arguments(true, "-1")]
    public async Task RoundTripsExactCoefficient(bool fixedWidth, string text)
    {
        var coefficient = BigInteger.Parse(text, System.Globalization.CultureInfo.InvariantCulture);
        var value = new AvroDecimal(coefficient, Scale);
        await using var stream = new MemoryStream();
        await AvroFile.WriteLogicalAsync(stream, Schema(fixedWidth ? FixedType : BytesType), Rows(value), AvroCodec.None, BlockSize, CancellationToken.None);
        stream.Position = 0;
        var physical = await AvroFile.ReadAsync(stream, CancellationToken.None).SingleAsync();
        var bytes = (byte[])physical["v"]!;
        await Assert.That(new BigInteger(bytes, isUnsigned: false, isBigEndian: true)).IsEqualTo(coefficient);
        if (fixedWidth)
        {
            const int fixedSize = 20;
            await Assert.That(bytes.Length).IsEqualTo(fixedSize);
        }

        stream.Position = 0;
        var logical = await AvroFile.ReadLogicalAsync(stream, CancellationToken.None).SingleAsync();
        await Assert.That(logical["v"]).IsEqualTo((object)value);
    }

    /// <summary>Decodes independently encoded negative bytes and rejects empty or overflowing coefficients.</summary>
    /// <param name="hex">Length-prefixed physical bytes.</param>
    /// <param name="valid">Whether the coefficient fits the declared precision.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("02FF", true)]
    [Arguments("00", false)]
    [Arguments("0403E8", false)]
    [Arguments("0264", false)]
    public async Task IndependentWireVectors(string hex, bool valid)
    {
        const string field = """{"type":"bytes","logicalType":"decimal","precision":2,"scale":2}""";
        await using var stream = AvroFixture.Open(field, Convert.FromHexString(hex));
        if (valid)
        {
            var row = await AvroFile.ReadLogicalAsync(stream, CancellationToken.None).SingleAsync();
            await Assert.That(row["v"]).IsEqualTo((object)new AvroDecimal(BigInteger.MinusOne, Scale));
        }
        else
        {
            await Assert.That(async () => await AvroFile.ReadLogicalAsync(stream, CancellationToken.None).ToArrayAsync()).Throws<InvalidDataException>();
        }
    }

    /// <summary>Rejects physical CLR values, mismatched scale and precision overflow on logical writes.</summary>
    /// <param name="scenario">Invalid value scenario.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    public async Task InvalidWritesAreRejected(int scenario)
    {
        const int radix = 10;
        const int precision = 40;
        object value = scenario switch
        {
            0 => 1M,
            1 => new AvroDecimal(BigInteger.One, 0),
            _ => new AvroDecimal(BigInteger.Pow(radix, precision), Scale),
        };
        await using var stream = new MemoryStream();
        await Assert.That(async () => await AvroFile.WriteLogicalAsync(stream, Schema(BytesType), Rows(value), AvroCodec.None, BlockSize, CancellationToken.None))
            .Throws<InvalidDataException>();
    }

    /// <summary>Requires explicit writer values even with a reader default.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task WriterRequiresDeclaredDecimalField()
    {
        const string schema = """
            {"type":"record","name":"sample","fields":[{"name":"v","type":{"type":"bytes","logicalType":"decimal","precision":2,"scale":2},"default":"\u00ff"}]}
            """;
        IReadOnlyDictionary<string, object?>[] records = [new Dictionary<string, object?>()];
        await using var stream = new MemoryStream();
        await Assert.That(async () => await AvroFile.WriteLogicalAsync(stream, schema, records.ToAsyncEnumerable(), AvroCodec.None, BlockSize, CancellationToken.None))
            .Throws<InvalidDataException>();
        stream.SetLength(0);
        await AvroFile.WriteAsync(stream, schema, Rows(ExplicitCoefficient), CancellationToken.None);
        stream.Position = 0;
        var row = await AvroFile.ReadLogicalAsync(stream, CancellationToken.None).SingleAsync();
        await Assert.That(row["v"]).IsEqualTo((object)new AvroDecimal(ExplicitCoefficient[0], Scale));
    }

    /// <summary>Creates a record schema.</summary>
    /// <param name="field">Field type schema.</param>
    /// <returns>Record schema.</returns>
    private static string Schema(string field) => $$"""{"type":"record","name":"sample","fields":[{"name":"v","type":{{field}}}]}""";

    /// <summary>Creates one record.</summary>
    /// <param name="value">Field value.</param>
    /// <returns>Asynchronous records.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Rows(object value) =>
        new IReadOnlyDictionary<string, object?>[] { new Dictionary<string, object?> { ["v"] = value } }.ToAsyncEnumerable();
}
