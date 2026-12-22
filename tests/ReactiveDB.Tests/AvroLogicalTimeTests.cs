// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks Avro time-of-day logical types against independent physical encodings.</summary>
public sealed class AvroLogicalTimeTests
{
    /// <summary>Number of microseconds per millisecond.</summary>
    private const int MicrosPerMillisecond = 1000;

    /// <summary>Number of ticks per encoded microsecond.</summary>
    private const long TicksPerMicrosecond = TimeSpan.TicksPerMillisecond / MicrosPerMillisecond;

    /// <summary>Fixture value used for a non-boundary time.</summary>
    private const long Sample = 12_345;

    /// <summary>Maximum encoded millisecond of a day.</summary>
    private const long LastMillisecond = 86_399_999;

    /// <summary>Maximum encoded microsecond of a day.</summary>
    private const long LastMicrosecond = 86_399_999_999;

    /// <summary>Number of records per output block.</summary>
    private const int BlockRecords = 2;

    /// <summary>Zigzag encoding of the integer one.</summary>
    private const byte EncodedOne = 2;

    /// <summary>Field name used in the single-field schema.</summary>
    private const string Field = "v";

    /// <summary>Physical primitive for millisecond values.</summary>
    private const string IntType = "int";

    /// <summary>Physical primitive for microsecond values.</summary>
    private const string LongType = "long";

    /// <summary>Millisecond logical annotation.</summary>
    private const string Millis = "time-millis";

    /// <summary>Microsecond logical annotation.</summary>
    private const string Micros = "time-micros";

    /// <summary>Decodes independent zigzag bytes as TimeOnly while physical reads retain integers.</summary>
    /// <param name="physical">Underlying Avro primitive.</param>
    /// <param name="logical">Logical type annotation.</param>
    /// <param name="hex">Independent encoded integer bytes.</param>
    /// <param name="encoded">Expected physical integer.</param>
    /// <param name="ticks">Expected time-of-day ticks.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(IntType, Millis, "00", 0L, 0L)]
    [Arguments(IntType, Millis, "F2C001", Sample, Sample * TimeSpan.TicksPerMillisecond)]
    [Arguments(IntType, Millis, "FEEFB252", LastMillisecond, TimeSpan.TicksPerDay - TimeSpan.TicksPerMillisecond)]
    [Arguments(LongType, Micros, "00", 0L, 0L)]
    [Arguments(LongType, Micros, "F2C001", Sample, Sample * TicksPerMicrosecond)]
    [Arguments(LongType, Micros, "FEFFBADD8305", LastMicrosecond, TimeSpan.TicksPerDay - TicksPerMicrosecond)]
    public async Task LogicalRead_DecodesTimeAndLeavesPhysicalReadUnchanged(string physical, string logical, string hex, long encoded, long ticks)
    {
        var field = FieldSchema(physical, logical);
        await using var stream = AvroFixture.Open(field, Convert.FromHexString(hex));
        var logicalRow = await AvroFile.ReadLogicalAsync(stream, CancellationToken.None).SingleAsync();
        await Assert.That(logicalRow[Field]).IsEqualTo(TimeOnly.FromTimeSpan(TimeSpan.FromTicks(ticks)));
        stream.Position = 0;
        var physicalRow = await AvroFile.ReadAsync(stream, CancellationToken.None).SingleAsync();
        var expected = physical == IntType ? (object)(int)encoded : encoded;
        await Assert.That(physicalRow[Field]).IsEqualTo(expected);
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Rejects physical values before midnight or at and after the next midnight.</summary>
    /// <param name="physical">Underlying Avro primitive.</param>
    /// <param name="logical">Logical type annotation.</param>
    /// <param name="hex">Invalid independently encoded integer.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(IntType, Millis, "01")]
    [Arguments(IntType, Millis, "80F0B252")]
    [Arguments(LongType, Micros, "01")]
    [Arguments(LongType, Micros, "8080BBDD8305")]
    public async Task LogicalRead_OutOfRange_Throws(string physical, string logical, string hex)
    {
        await using var stream = AvroFixture.Open(FieldSchema(physical, logical), Convert.FromHexString(hex));
        await Assert.That(async () => await AvroFile.ReadLogicalAsync(stream, CancellationToken.None).ToArrayAsync()).Throws<InvalidDataException>();
    }

    /// <summary>Writes exact times whose physical integers remain readable by the ordinary API.</summary>
    /// <param name="physical">Underlying Avro primitive.</param>
    /// <param name="logical">Logical type annotation.</param>
    /// <param name="encoded">Expected encoded integer.</param>
    /// <param name="ticks">Time-of-day ticks.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(IntType, Millis, 0L, 0L)]
    [Arguments(IntType, Millis, Sample, Sample * TimeSpan.TicksPerMillisecond)]
    [Arguments(IntType, Millis, LastMillisecond, TimeSpan.TicksPerDay - TimeSpan.TicksPerMillisecond)]
    [Arguments(LongType, Micros, 0L, 0L)]
    [Arguments(LongType, Micros, Sample, Sample * TicksPerMicrosecond)]
    [Arguments(LongType, Micros, LastMicrosecond, TimeSpan.TicksPerDay - TicksPerMicrosecond)]
    public async Task LogicalWrite_UsesPhysicalUnits(string physical, string logical, long encoded, long ticks)
    {
        var value = TimeOnly.FromTimeSpan(TimeSpan.FromTicks(ticks));
        await using var stream = new MemoryStream();
        await AvroFile.WriteLogicalAsync(stream, Schema(physical, logical), Records(value), AvroCodec.None, BlockRecords, CancellationToken.None);
        await Assert.That(stream.CanWrite).IsTrue();
        stream.Position = 0;
        var raw = await AvroFile.ReadAsync(stream, CancellationToken.None).SingleAsync();
        var expected = physical == IntType ? (object)(int)encoded : encoded;
        await Assert.That(raw[Field]).IsEqualTo(expected);
        stream.Position = 0;
        var decoded = await AvroFile.ReadLogicalAsync(stream, CancellationToken.None).SingleAsync();
        await Assert.That(decoded[Field]).IsEqualTo(value);
    }

    /// <summary>Rejects a TimeOnly that would lose subunit precision.</summary>
    /// <param name="physical">Underlying Avro primitive.</param>
    /// <param name="logical">Logical type annotation.</param>
    /// <param name="ticks">Unrepresentable time-of-day ticks.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(IntType, Millis, 1L)]
    [Arguments(IntType, Millis, TimeSpan.TicksPerMillisecond - 1)]
    [Arguments(LongType, Micros, 1L)]
    [Arguments(LongType, Micros, TicksPerMicrosecond - 1)]
    public async Task LogicalWrite_LossyTime_Throws(string physical, string logical, long ticks)
    {
        await using var stream = new MemoryStream();
        var value = TimeOnly.FromTimeSpan(TimeSpan.FromTicks(ticks));
        await Assert.That(async () => await AvroFile.WriteLogicalAsync(stream, Schema(physical, logical), Records(value), AvroCodec.None, BlockRecords, CancellationToken.None))
            .Throws<InvalidDataException>();
    }

    /// <summary>Rejects non-TimeOnly values and null for non-null logical fields.</summary>
    /// <param name="physical">Underlying Avro primitive.</param>
    /// <param name="logical">Logical type annotation.</param>
    /// <param name="value">Invalid CLR value.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(IntType, Millis, 1)]
    [Arguments(IntType, Millis, "00:00:00")]
    [Arguments(IntType, Millis, null)]
    [Arguments(LongType, Micros, 1L)]
    [Arguments(LongType, Micros, "00:00:00")]
    [Arguments(LongType, Micros, null)]
    public async Task LogicalWrite_WrongClrType_Throws(string physical, string logical, object? value)
    {
        await using var stream = new MemoryStream();
        await Assert.That(async () => await AvroFile.WriteLogicalAsync(stream, Schema(physical, logical), Records(value), AvroCodec.None, BlockRecords, CancellationToken.None))
            .Throws<InvalidDataException>();
    }

    /// <summary>Ignores a logical time annotation applied to the wrong physical primitive.</summary>
    /// <param name="physical">Incompatible Avro primitive.</param>
    /// <param name="logical">Logical type annotation.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(LongType, Millis)]
    [Arguments(IntType, Micros)]
    public async Task InvalidAnnotation_RetainsPhysicalValue(string physical, string logical)
    {
        await using var stream = AvroFixture.Open(FieldSchema(physical, logical), [EncodedOne]);
        var row = await AvroFile.ReadLogicalAsync(stream, CancellationToken.None).SingleAsync();
        var expected = physical == IntType ? (object)1 : 1L;
        await Assert.That(row[Field]).IsEqualTo(expected);
    }

    /// <summary>Creates the field schema used for independent encoded inputs.</summary>
    /// <param name="physical">Underlying Avro primitive.</param>
    /// <param name="logical">Logical annotation.</param>
    /// <returns>JSON field schema.</returns>
    private static string FieldSchema(string physical, string logical) => $$"""{"type":"{{physical}}","logicalType":"{{logical}}"}""";

    /// <summary>Creates a single-field record schema.</summary>
    /// <param name="physical">Underlying Avro primitive.</param>
    /// <param name="logical">Logical annotation.</param>
    /// <returns>JSON record schema.</returns>
    private static string Schema(string physical, string logical) => $$"""{"type":"record","name":"TimeRow","fields":[{"name":"v","type":{{FieldSchema(physical, logical)}}}]}""";

    /// <summary>Produces one field value.</summary>
    /// <param name="value">Value to write.</param>
    /// <returns>A single record.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Records(object? value)
    {
        await Task.CompletedTask;
        yield return new Dictionary<string, object?> { [Field] = value };
    }
}
