// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks lossless opt-in Avro nanosecond timestamp carriers and annotation fallback.</summary>
public sealed class AvroLogicalNanosTests
{
    /// <summary>Single record field name.</summary>
    private const string Field = "value";

    /// <summary>Raw timestamp boundaries and sub-tick values.</summary>
    private static readonly long[] Values = [long.MinValue, -1, 0, 1, long.MaxValue];

    /// <summary>Reads independent physical longs and writes the exact raw values back.</summary>
    /// <param name="logical">Nanosecond timestamp annotation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("timestamp-nanos")]
    [Arguments("local-timestamp-nanos")]
    public async Task PreservesFullLongDomain(string logical)
    {
        var schema = Schema("long", logical);
        foreach (var value in Values)
        {
            await using var physical = new MemoryStream();
            await AvroFile.WriteAsync(physical, schema, Records(value));
            physical.Position = 0;
            var decoded = await AvroFile.ReadLogicalAsync(physical, CancellationToken.None).SingleAsync();
            await Assert.That(decoded[Field]).IsEqualTo(new AvroNanoseconds(value));
            await using var encoded = new MemoryStream();
            await AvroFile.WriteLogicalAsync(encoded, schema, Records(new AvroNanoseconds(value)), AvroCodec.None, 1, CancellationToken.None);
            encoded.Position = 0;
            var raw = await AvroFile.ReadAsync(encoded).SingleAsync();
            await Assert.That(raw[Field]).IsEqualTo(value);
        }
    }

    /// <summary>Requires the logical nanosecond carrier instead of interchangeable temporal or numeric values.</summary>
    /// <param name="logical">Timestamp annotation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("timestamp-nanos")]
    [Arguments("local-timestamp-nanos")]
    public async Task RejectsInvalidWrites(string logical)
    {
        object?[] invalid = [0L, 0, DateTime.UnixEpoch, DateTimeOffset.UnixEpoch, null];
        foreach (var value in invalid)
        {
            await using var output = new MemoryStream();
            await Assert.That(async () => await AvroFile.WriteLogicalAsync(
                output,
                Schema("long", logical),
                Records(value),
                AvroCodec.None,
                1,
                CancellationToken.None)).Throws<InvalidDataException>();
        }
    }

    /// <summary>Invalid physical timestamp types and unknown annotations retain physical values.</summary>
    /// <param name="logical">Ignored annotation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("timestamp-millis")]
    [Arguments("timestamp-micros")]
    [Arguments("timestamp-nanos")]
    [Arguments("local-timestamp-millis")]
    [Arguments("local-timestamp-micros")]
    [Arguments("local-timestamp-nanos")]
    [Arguments("future-timestamp")]
    public async Task InvalidAnnotationFallsBackToPhysical(string logical)
    {
        var schema = Schema("int", logical);
        await using var output = new MemoryStream();
        await AvroFile.WriteLogicalAsync(output, schema, Records(1), AvroCodec.None, 1, CancellationToken.None);
        output.Position = 0;
        var decoded = await AvroFile.ReadLogicalAsync(output, CancellationToken.None).SingleAsync();
        await Assert.That(decoded[Field]).IsEqualTo(1);
        output.Position = 0;
        var physical = await AvroFile.ReadAsync(output).SingleAsync();
        await Assert.That(physical[Field]).IsEqualTo(1);
    }

    /// <summary>Creates a record containing the annotated physical field.</summary>
    /// <param name="physical">Physical primitive.</param>
    /// <param name="logical">Logical annotation.</param>
    /// <returns>Schema JSON.</returns>
    private static string Schema(string physical, string logical) =>
        $"{{\"type\":\"record\",\"name\":\"Row\",\"fields\":[{{\"name\":\"value\",\"type\":{{\"type\":\"{physical}\",\"logicalType\":\"{logical}\"}}}}]}}";

    /// <summary>Provides a single asynchronous record.</summary>
    /// <param name="value">Field value.</param>
    /// <returns>Record sequence.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Records(object? value)
    {
        await Task.CompletedTask;
        yield return new Dictionary<string, object?> { [Field] = value };
    }
}
