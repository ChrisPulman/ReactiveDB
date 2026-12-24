// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks that physical resolution ignores reader logical conversions.</summary>
public sealed class AvroResolutionIsolationTests
{
    /// <summary>Signed value used in promotion checks.</summary>
    private const int Input = -1234;

    /// <summary>Physical timestamp default.</summary>
    private const long TimestampDefault = 1234L;

    /// <summary>Physical date default.</summary>
    private const int DateDefault = 2;

    /// <summary>UUID text used as a reader default.</summary>
    private const string UuidText = "00112233-4455-6677-8899-aabbccddeeff";

    /// <summary>UTC millisecond timestamp schema.</summary>
    private const string TimestampMillis = """{"type":"long","logicalType":"timestamp-millis"}""";

    /// <summary>UTC microsecond timestamp schema.</summary>
    private const string TimestampMicros = """{"type":"long","logicalType":"timestamp-micros"}""";

    /// <summary>Local millisecond timestamp schema.</summary>
    private const string LocalMillis = """{"type":"long","logicalType":"local-timestamp-millis"}""";

    /// <summary>Local microsecond timestamp schema.</summary>
    private const string LocalMicros = """{"type":"long","logicalType":"local-timestamp-micros"}""";

    /// <summary>Writer record containing a single integer.</summary>
    private const string Writer = """
        {"type":"record","name":"Data","fields":[{"name":"id","type":"int"}]}
        """;

    /// <summary>Reader record with annotated physical defaults.</summary>
    private const string Reader = """
        {"type":"record","name":"Data","fields":[
          {"name":"id","type":"int"},
          {"name":"day","type":{"type":"int","logicalType":"date"},"default":2},
          {"name":"instant","type":{"type":"long","logicalType":"timestamp-millis"},"default":1234},
          {"name":"identifier","type":{"type":"string","logicalType":"uuid"},"default":"00112233-4455-6677-8899-aabbccddeeff"},
          {"name":"amount","type":{"type":"bytes","logicalType":"decimal","precision":4,"scale":2},"default":"A"},
          {"name":"days","type":{"type":"array","items":{"type":"int","logicalType":"date"}},"default":[1,2]}]}
        """;

    /// <summary>Integer promotion returns a long without applying a timestamp conversion.</summary>
    /// <param name="readerType">Annotated reader schema.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(TimestampMillis)]
    [Arguments(TimestampMicros)]
    [Arguments(LocalMillis)]
    [Arguments(LocalMicros)]
    public async Task PromotedTimestampStaysPhysical(string readerType)
    {
        var result = await AvroResolutionFixture.ValueAsync("\"int\"", readerType, Input);
        await Assert.That(result).IsEqualTo((long)Input);
    }

    /// <summary>Different writer and reader timestamp annotations do not change physical units.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task AnnotatedWriterAndReaderStayPhysical()
    {
        var result = await AvroResolutionFixture.ValueAsync(TimestampMicros, TimestampMillis, TimestampDefault);
        await Assert.That(result).IsEqualTo(TimestampDefault);
    }

    /// <summary>Annotated reader defaults remain their physical numeric, text, byte and array forms.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task AnnotatedDefaultsStayPhysical()
    {
        var row = await AvroResolutionFixture.ResolveAsync(Writer, Reader, new Dictionary<string, object?> { ["id"] = 1 });
        await Assert.That(row["day"]).IsEqualTo(DateDefault);
        await Assert.That(row["instant"]).IsEqualTo(TimestampDefault);
        await Assert.That(row["identifier"]).IsEqualTo(UuidText);
        await Assert.That(Convert.ToHexString((byte[])row["amount"]!)).IsEqualTo("41");
        var days = (object?[])row["days"]!;
        await Assert.That(days.Length).IsEqualTo(DateDefault);
        await Assert.That(days[0]).IsEqualTo(1);
        await Assert.That(days[1]).IsEqualTo(DateDefault);
    }

    /// <summary>Restores reader order when the two records have equal widths.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ReordersEqualWidthRows()
    {
        const string writer = """{"type":"record","name":"Row","fields":[{"name":"a","type":"int"},{"name":"b","type":"int"}]}""";
        const string reader = """{"type":"record","name":"Row","fields":[{"name":"b","type":"int"},{"name":"a","type":"long"}]}""";
        var row = new Dictionary<string, object?> { ["a"] = 0, ["b"] = 1 };
        var result = await AvroResolutionFixture.ResolveAsync(writer, reader, row);
        await Assert.That(string.Join(',', result.Keys)).IsEqualTo("b,a");
        await Assert.That(result["a"]).IsEqualTo(0L);
        await Assert.That(result["b"]).IsEqualTo(1);
    }
}
