// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks UTC and local Avro timestamp logical conversions.</summary>
public sealed class AvroLogicalTimestampTests
{
    /// <summary>Record field name.</summary>
    private const string Value = "value";

    /// <summary>UTC millisecond annotation.</summary>
    private const string TimestampMillis = "timestamp-millis";

    /// <summary>UTC microsecond annotation.</summary>
    private const string TimestampMicros = "timestamp-micros";

    /// <summary>Local millisecond annotation.</summary>
    private const string LocalMillis = "local-timestamp-millis";

    /// <summary>Local microsecond annotation.</summary>
    private const string LocalMicros = "local-timestamp-micros";

    /// <summary>Timestamp physical type.</summary>
    private const string LongType = "long";

    /// <summary>Record count per block.</summary>
    private const int BlockSize = 1;

    /// <summary>Tick count in a microsecond.</summary>
    private const long TicksPerMicrosecond = 10;

    /// <summary>Positive test offset in encoded units.</summary>
    private const int OffsetUnits = 7;

    /// <summary>Checks boundaries and negative instants against the independent physical reader and writer.</summary>
    /// <param name="logical">Logical type annotation.</param>
    /// <param name="utc">Whether timestamps use UTC kind.</param>
    /// <param name="milliseconds">Whether the unit is milliseconds.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(TimestampMillis, true, true)]
    [Arguments(TimestampMicros, true, false)]
    [Arguments(LocalMillis, false, true)]
    [Arguments(LocalMicros, false, false)]
    public async Task LogicalAndPhysicalRoundTrip(string logical, bool utc, bool milliseconds)
    {
        var unit = milliseconds ? TimeSpan.TicksPerMillisecond : TicksPerMicrosecond;
        var kind = utc ? DateTimeKind.Utc : DateTimeKind.Unspecified;
        var epoch = DateTime.SpecifyKind(DateTime.UnixEpoch, kind);
        var maximum = new DateTime(DateTime.MaxValue.Ticks - (DateTime.MaxValue.Ticks % unit), kind);
        DateTime[] values = [new(DateTime.MinValue.Ticks, kind), epoch.AddTicks(-unit), epoch, epoch.AddTicks(unit * OffsetUnits), maximum];
        foreach (var value in values)
        {
            var encoded = (value.Ticks - DateTime.UnixEpoch.Ticks) / unit;
            await using var logicalOutput = new MemoryStream();
            await AvroFile.WriteLogicalAsync(logicalOutput, Schema(logical, LongType), Records(value), AvroCodec.None, BlockSize, CancellationToken.None);
            logicalOutput.Position = 0;
            var physical = await AvroFile.ReadAsync(logicalOutput, CancellationToken.None).SingleAsync();
            await Assert.That(physical[Value]).IsEqualTo(encoded);

            await using var physicalOutput = new MemoryStream();
            await AvroFile.WriteAsync(physicalOutput, Schema(logical, LongType), Records(encoded), CancellationToken.None);
            physicalOutput.Position = 0;
            var decoded = (DateTime)(await AvroFile.ReadLogicalAsync(physicalOutput, CancellationToken.None).SingleAsync())[Value]!;
            await Assert.That(decoded).IsEqualTo(value);
            await Assert.That(decoded.Kind).IsEqualTo(kind);
        }
    }

    /// <summary>Rejects wrong CLR types, incompatible kinds and lost sub-unit ticks on logical writes.</summary>
    /// <param name="logical">Logical type annotation.</param>
    /// <param name="utc">Whether timestamps use UTC kind.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(TimestampMillis, true)]
    [Arguments(TimestampMicros, true)]
    [Arguments(LocalMillis, false)]
    [Arguments(LocalMicros, false)]
    public async Task RejectsInvalidLogicalWrites(string logical, bool utc)
    {
        var kind = utc ? DateTimeKind.Utc : DateTimeKind.Unspecified;
        var opposite = utc ? DateTimeKind.Unspecified : DateTimeKind.Utc;
        object?[] invalid = [null, 1L, DateTimeOffset.UnixEpoch, DateTime.SpecifyKind(DateTime.UnixEpoch, opposite),
            DateTime.SpecifyKind(DateTime.UnixEpoch, DateTimeKind.Local), DateTime.SpecifyKind(DateTime.UnixEpoch, kind).AddTicks(1),
            DateTime.SpecifyKind(DateTime.UnixEpoch, kind).AddTicks(-1)];
        foreach (var value in invalid)
        {
            await using var output = new MemoryStream();
            await Assert.That(async () => await AvroFile.WriteLogicalAsync(output, Schema(logical, LongType), Records(value), AvroCodec.None, BlockSize, CancellationToken.None))
                .Throws<InvalidDataException>();
        }
    }

    /// <summary>Physical longs beyond the DateTime range remain readable physically but fail logical conversion.</summary>
    /// <param name="logical">Logical type annotation.</param>
    /// <param name="encoded">Out-of-range physical long.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(TimestampMillis, long.MinValue)]
    [Arguments(TimestampMillis, long.MaxValue)]
    [Arguments(TimestampMicros, long.MinValue)]
    [Arguments(TimestampMicros, long.MaxValue)]
    [Arguments(LocalMillis, long.MinValue)]
    [Arguments(LocalMillis, long.MaxValue)]
    [Arguments(LocalMicros, long.MinValue)]
    [Arguments(LocalMicros, long.MaxValue)]
    public async Task RejectsOutOfRangePhysicalValues(string logical, long encoded)
    {
        await using var output = new MemoryStream();
        await AvroFile.WriteAsync(output, Schema(logical, LongType), Records(encoded), CancellationToken.None);
        output.Position = 0;
        var physical = await AvroFile.ReadAsync(output, CancellationToken.None).SingleAsync();
        await Assert.That(physical[Value]).IsEqualTo(encoded);
        output.Position = 0;
        await Assert.That(async () => await AvroFile.ReadLogicalAsync(output, CancellationToken.None).ToArrayAsync()).Throws<InvalidDataException>();
    }

    /// <summary>Incorrect physical annotations fall back to their original primitive representation.</summary>
    /// <param name="logical">Timestamp annotation on an int instead of long.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(TimestampMillis)]
    [Arguments(TimestampMicros)]
    [Arguments(LocalMillis)]
    [Arguments(LocalMicros)]
    public async Task InvalidUnderlyingTypeRemainsPhysical(string logical)
    {
        await using var output = new MemoryStream();
        await AvroFile.WriteLogicalAsync(output, Schema(logical, "int"), Records(1), AvroCodec.None, BlockSize, CancellationToken.None);
        output.Position = 0;
        var row = await AvroFile.ReadLogicalAsync(output, CancellationToken.None).SingleAsync();
        await Assert.That(row[Value]).IsEqualTo(1);
    }

    /// <summary>Creates a single-field annotated record schema.</summary>
    /// <param name="logical">Logical type name.</param>
    /// <param name="physical">Physical type name.</param>
    /// <returns>Avro schema JSON.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Schema(string logical, string physical) =>
        $"{{\"type\":\"record\",\"name\":\"Row\",\"fields\":[{{\"name\":\"value\",\"type\":{{\"type\":\"{physical}\",\"logicalType\":\"{logical}\"}}}}]}}";

    /// <summary>Supplies one record.</summary>
    /// <param name="value">Field value.</param>
    /// <returns>Asynchronous input sequence.</returns>
    private static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Records(object? value)
    {
        IReadOnlyDictionary<string, object?>[] records = [new Dictionary<string, object?> { [Value] = value }];
        return records.ToAsyncEnumerable();
    }
}
