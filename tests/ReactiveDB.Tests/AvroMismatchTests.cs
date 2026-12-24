// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks incompatible Avro writer and reader schemas.</summary>
public sealed class AvroMismatchTests
{
    /// <summary>Writer record used to test reader-only fields.</summary>
    private const string WriterRecord = """{"type":"record","name":"Data","fields":[{"name":"v","type":"int"}]}""";

    /// <summary>Rejects incompatible primitive types and narrowing numeric conversions.</summary>
    /// <param name="writer">Writer primitive schema JSON.</param>
    /// <param name="reader">Reader primitive schema JSON.</param>
    /// <param name="value">Valid writer-side value.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("\"int\"", "\"boolean\"", 1)]
    [Arguments("\"long\"", "\"int\"", 1L)]
    [Arguments("\"double\"", "\"float\"", 1D)]
    [Arguments("\"string\"", "\"int\"", "1")]
    [Arguments("\"boolean\"", "\"long\"", true)]
    [Arguments("\"float\"", "\"int\"", 1F)]
    [Arguments("\"bytes\"", "\"long\"", new byte[] { 1 })]
    public async Task RejectsIncompatiblePrimitives(string writer, string reader, object value) =>
        await Assert.That(async () => await AvroResolutionFixture.ValueAsync(writer, reader, value)).Throws<InvalidDataException>();

    /// <summary>Rejects record names that differ despite identical field layouts.</summary>
    /// <param name="reader">Reader record schema JSON.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("""{"type":"record","name":"left.Other","fields":[{"name":"id","type":"int"}]}""")]
    [Arguments("""{"type":"record","name":"right.item","fields":[{"name":"id","type":"int"}]}""")]
    public async Task RejectsIncompatibleRecordNames(string reader)
    {
        const string writer = """{"type":"record","name":"left.Item","fields":[{"name":"id","type":"int"}]}""";
        var value = new Dictionary<string, object?> { ["id"] = 1 };
        await Assert.That(async () => await AvroResolutionFixture.ValueAsync(writer, reader, value)).Throws<InvalidDataException>();
    }

    /// <summary>Reader-only fields need defaults, including a nullable union field.</summary>
    /// <param name="reader">Reader schema with a missing required field.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("""{"type":"record","name":"Data","fields":[{"name":"v","type":"int"},{"name":"extra","type":"string"}]}""")]
    [Arguments("""{"type":"record","name":"Data","fields":[{"name":"v","type":"int"},{"name":"extra","type":["null","string"]}]}""")]
    public async Task RejectsMissingReaderDefault(string reader)
    {
        var row = new Dictionary<string, object?> { ["v"] = 1 };
        await Assert.That(async () => await AvroResolutionFixture.ResolveAsync(WriterRecord, reader, row)).Throws<InvalidDataException>();
    }

    /// <summary>Fixed types must match both unqualified name and byte length.</summary>
    /// <param name="reader">Incompatible fixed reader schema JSON.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("""{"type":"fixed","name":"left.Token","size":3}""")]
    [Arguments("""{"type":"fixed","name":"left.Other","size":2}""")]
    [Arguments("""{"type":"fixed","name":"right.token","size":2}""")]
    public async Task RejectsIncompatibleFixedTypes(string reader)
    {
        const string writer = """{"type":"fixed","name":"left.Token","size":2}""";
        var value = Convert.FromHexString("0102");
        await Assert.That(async () => await AvroResolutionFixture.ValueAsync(writer, reader, value)).Throws<InvalidDataException>();
    }
}
