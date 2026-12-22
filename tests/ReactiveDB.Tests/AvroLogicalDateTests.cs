// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks Avro date logical values and their physical wire representation.</summary>
public sealed class AvroLogicalDateTests
{
    /// <summary>Date field's Avro schema.</summary>
    private const string FieldSchema = """{"type":"int","logicalType":"date"}""";

    /// <summary>One-record date schema.</summary>
    private const string Schema = """{"type":"record","name":"DateRow","fields":[{"name":"v","type":{"type":"int","logicalType":"date"}}]}""";

    /// <summary>Output field name.</summary>
    private const string ValueField = "v";

    /// <summary>Length of an object container synchronization marker.</summary>
    private const int SyncLength = 16;

    /// <summary>Hexadecimal characters per encoded byte.</summary>
    private const int HexCharactersPerByte = 2;

    /// <summary>Zigzag encoding of a positive single day.</summary>
    private const byte OneDayZigzag = 2;

    /// <summary>Reads independently encoded zigzag values at, before and after the epoch and at CLR date bounds.</summary>
    /// <param name="hex">Raw Avro datum bytes.</param>
    /// <param name="days">Physical signed epoch-day count.</param>
    /// <param name="year">Expected year.</param>
    /// <param name="month">Expected month.</param>
    /// <param name="day">Expected day.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("00", 0, 1970, 1, 1)]
    [Arguments("01", -1, 1969, 12, 31)]
    [Arguments("02", 1, 1970, 1, 2)]
    [Arguments("F3E457", -719_162, 1, 1, 1)]
    [Arguments("C082E602", 2_932_896, 9999, 12, 31)]
    public async Task ReadDate_IndependentWireAndPhysicalReader(string hex, int days, int year, int month, int day)
    {
        await using var stream = AvroFixture.Open(FieldSchema, Convert.FromHexString(hex));
        var logical = await AvroFile.ReadLogicalAsync(stream, CancellationToken.None).SingleAsync();
        await Assert.That(logical[ValueField]).IsEqualTo(new DateOnly(year, month, day));

        stream.Position = 0;
        var physical = await AvroFile.ReadAsync(stream, CancellationToken.None).SingleAsync();
        await Assert.That(physical[ValueField]).IsEqualTo(days);
    }

    /// <summary>Writes dates with independent expected signed epoch-day and zigzag encodings.</summary>
    /// <param name="year">Date year.</param>
    /// <param name="month">Date month.</param>
    /// <param name="day">Date day.</param>
    /// <param name="days">Expected physical epoch-day count.</param>
    /// <param name="hex">Expected raw Avro datum bytes.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(1970, 1, 1, 0, "00")]
    [Arguments(1969, 12, 31, -1, "01")]
    [Arguments(1970, 1, 2, 1, "02")]
    [Arguments(1, 1, 1, -719_162, "F3E457")]
    [Arguments(9999, 12, 31, 2_932_896, "C082E602")]
    public async Task WriteDate_UsesPhysicalEpochDays(int year, int month, int day, int days, string hex)
    {
        var expectedDate = new DateOnly(year, month, day);
        IReadOnlyDictionary<string, object?>[] input = [new Dictionary<string, object?> { [ValueField] = expectedDate }];
        await using var stream = new MemoryStream();
        await AvroFile.WriteLogicalAsync(stream, Schema, input.ToAsyncEnumerable(), AvroCodec.None, 1, CancellationToken.None);
        var data = stream.ToArray();
        var length = hex.Length / HexCharactersPerByte;
        await Assert.That(Convert.ToHexString(data.AsSpan(data.Length - SyncLength - length, length))).IsEqualTo(hex);

        stream.Position = 0;
        var physical = await AvroFile.ReadAsync(stream, CancellationToken.None).SingleAsync();
        await Assert.That(physical[ValueField]).IsEqualTo(days);
        stream.Position = 0;
        var logical = await AvroFile.ReadLogicalAsync(stream, CancellationToken.None).SingleAsync();
        await Assert.That(logical[ValueField]).IsEqualTo(expectedDate);
    }

    /// <summary>Rejects representable Avro day counts outside the DateOnly range.</summary>
    /// <param name="hex">Raw zigzag-encoded epoch-day count.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("F5E457")]
    [Arguments("C282E602")]
    public async Task ReadDate_OutOfRangePhysicalDays_Throws(string hex)
    {
        await using var stream = AvroFixture.Open(FieldSchema, Convert.FromHexString(hex));
        await Assert.That(async () => await AvroFile.ReadLogicalAsync(stream, CancellationToken.None).ToArrayAsync()).Throws<InvalidDataException>();
    }

    /// <summary>Preserves the existing physical reader's truncated-varint failure.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadDate_TruncatedDatum_Throws()
    {
        const byte continuation = 0x80;
        await using var stream = AvroFixture.Open(FieldSchema, [continuation]);
        await Assert.That(async () => await AvroFile.ReadLogicalAsync(stream, CancellationToken.None).ToArrayAsync()).Throws<EndOfStreamException>();
    }

    /// <summary>Rejects values other than DateOnly for a non-null date field.</summary>
    /// <param name="value">Invalid logical input.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(null)]
    [Arguments(0)]
    [Arguments("1970-01-01")]
    [Arguments(true)]
    public async Task WriteDate_InvalidLogicalValue_Throws(object? value)
    {
        IReadOnlyDictionary<string, object?>[] input = [new Dictionary<string, object?> { [ValueField] = value }];
        await using var stream = new MemoryStream();
        await Assert.That(async () => await AvroFile.WriteLogicalAsync(stream, Schema, input.ToAsyncEnumerable(), AvroCodec.None, 1, CancellationToken.None))
            .Throws<InvalidDataException>();
    }

    /// <summary>Ignores a date annotation on an incompatible physical long schema.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task InvalidDateAnnotation_UsesPhysicalValue()
    {
        const string field = """{"type":"long","logicalType":"date"}""";
        await using var stream = AvroFixture.Open(field, [OneDayZigzag]);
        var row = await AvroFile.ReadLogicalAsync(stream, CancellationToken.None).SingleAsync();
        await Assert.That(row[ValueField]).IsEqualTo(1L);
    }
}
