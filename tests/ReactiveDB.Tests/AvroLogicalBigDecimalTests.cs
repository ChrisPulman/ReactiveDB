// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB.Tests;

/// <summary>Checks Apache Avro big-decimal logical payloads against independent bytes.</summary>
public sealed class AvroLogicalBigDecimalTests
{
    /// <summary>Single big-decimal field schema.</summary>
    private const string Schema = """{"type":"record","name":"Row","fields":[{"name":"value","type":{"type":"bytes","logicalType":"big-decimal"}}]}""";

    /// <summary>Result field name.</summary>
    private const string ValueColumn = "value";

    /// <summary>Single record block capacity.</summary>
    private const int BlockRecords = 1;

    /// <summary>Reads independent payloads and writes the same signed integer and scale encoding.</summary>
    /// <param name="hex">Inner bytes payload in Apache Avro's big-decimal representation.</param>
    /// <param name="unscaled">Expected signed unscaled integer.</param>
    /// <param name="scale">Expected scale.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("04008004", 128, 2)]
    [Arguments("04FF7F03", -129, -2)]
    [Arguments("020000", 0, 0)]
    [Arguments("02018001", 1, 64)]
    [Arguments("02FF8101", -1, -65)]
    public async Task IndependentWireVectors(string hex, int unscaled, int scale)
    {
        var expected = new AvroDecimal(new BigInteger(unscaled), scale);
        await using var physical = new MemoryStream();
        await AvroFile.WriteAsync(physical, Schema, Rows(Convert.FromHexString(hex)), cancellationToken: CancellationToken.None);
        physical.Position = 0;
        var logical = await AvroFile.ReadLogicalAsync(physical, CancellationToken.None).SingleAsync();
        await Assert.That(logical[ValueColumn]).IsEqualTo(expected);

        await using var written = new MemoryStream();
        await AvroFile.WriteLogicalAsync(written, Schema, Rows(expected), AvroCodec.None, BlockRecords, CancellationToken.None);
        written.Position = 0;
        var raw = await AvroFile.ReadAsync(written, CancellationToken.None).SingleAsync();
        await Assert.That(Convert.ToHexString((byte[])raw[ValueColumn]!)).IsEqualTo(hex);
    }

    /// <summary>Rejects truncated, empty and trailing big-decimal payloads.</summary>
    /// <param name="hex">Invalid inner bytes payload.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("")]
    [Arguments("00")]
    [Arguments("0400")]
    [Arguments("020080")]
    [Arguments("02000000")]
    public async Task InvalidPayloadsFail(string hex)
    {
        await using var stream = new MemoryStream();
        await AvroFile.WriteAsync(stream, Schema, Rows(Convert.FromHexString(hex)), cancellationToken: CancellationToken.None);
        stream.Position = 0;
        await Assert.That(async () => await AvroFile.ReadLogicalAsync(stream, CancellationToken.None).ToArrayAsync()).Throws<InvalidDataException>();
    }

    /// <summary>Logical writes require the exact declared CLR value representation.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task WritesRejectPhysicalAndWrongLogicalValues()
    {
        foreach (var value in new object?[] { new byte[] { 0 }, 1M, "1", null })
        {
            await using var stream = new MemoryStream();
            await Assert.That(async () => await AvroFile.WriteLogicalAsync(
                stream,
                Schema,
                Rows(value),
                AvroCodec.None,
                BlockRecords,
                CancellationToken.None)).Throws<InvalidDataException>();
        }
    }

    /// <summary>A big-decimal annotation on an incompatible physical type falls back to that type.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task IncompatibleAnnotationUsesPhysicalString()
    {
        const string incompatible = """{"type":"record","name":"Row","fields":[{"name":"value","type":{"type":"string","logicalType":"big-decimal"}}]}""";
        await using var stream = new MemoryStream();
        await AvroFile.WriteLogicalAsync(stream, incompatible, Rows("unchanged"), AvroCodec.None, BlockRecords, CancellationToken.None);
        stream.Position = 0;
        var row = await AvroFile.ReadLogicalAsync(stream, CancellationToken.None).SingleAsync();
        await Assert.That(row[ValueColumn]).IsEqualTo("unchanged");
    }

    /// <summary>Supplies one record without changing its CLR representation.</summary>
    /// <param name="value">Field value.</param>
    /// <returns>Record stream.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Rows(object? value)
    {
        await Task.CompletedTask;
        yield return new Dictionary<string, object?> { [ValueColumn] = value };
    }
}
