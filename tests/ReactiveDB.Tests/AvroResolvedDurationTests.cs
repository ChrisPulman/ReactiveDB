// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks reader-side Avro duration resolution.</summary>
public sealed class AvroResolvedDurationTests
{
    /// <summary>Unannotated twelve-byte writer fixed schema.</summary>
    private const string Physical = """{"type":"fixed","name":"Duration","size":12}""";

    /// <summary>Duration reader fixed schema.</summary>
    private const string Logical = """{"type":"fixed","name":"Duration","size":12,"logicalType":"duration"}""";

    /// <summary>Independent little-endian month, day and millisecond bytes.</summary>
    private const string Hex = "0102030405060708090A0B0C";

    /// <summary>Expected month component.</summary>
    private const uint Months = 0x04030201;

    /// <summary>Expected day component.</summary>
    private const uint Days = 0x08070605;

    /// <summary>Expected millisecond component.</summary>
    private const uint Milliseconds = 0x0c0b0a09;

    /// <summary>The reader annotation decodes physical fixed bytes regardless of the writer annotation.</summary>
    /// <param name="annotated">Whether the writer also declares duration.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ResolvesFixedDuration(bool annotated)
    {
        var result = await AvroLogicalResolutionFixture.ValueAsync(annotated ? Logical : Physical, Logical, Convert.FromHexString(Hex));
        await Assert.That(result).IsEqualTo(new AvroDuration(Months, Days, Milliseconds));
    }

    /// <summary>Converts a reader-only fixed default to the logical duration value.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ResolvesFixedDurationDefault()
    {
        const string json = "\"\\u0001\\u0002\\u0003\\u0004\\u0005\\u0006\\u0007\\u0008\\u0009\\u000a\\u000b\\u000c\"";
        var result = await AvroLogicalResolutionFixture.DefaultAsync(Logical, json);
        await Assert.That(result).IsEqualTo(new AvroDuration(Months, Days, Milliseconds));
    }

    /// <summary>Fixed size mismatches fail even when the reader requests a duration annotation.</summary>
    /// <param name="writerSize">Writer fixed byte count.</param>
    /// <param name="readerSize">Reader fixed byte count.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(11, 12)]
    [Arguments(12, 11)]
    public async Task RejectsFixedSizeMismatch(int writerSize, int readerSize)
    {
        var writer = $$"""{"type":"fixed","name":"Duration","size":{{writerSize}}}""";
        var reader = $$"""{"type":"fixed","name":"Duration","size":{{readerSize}},"logicalType":"duration"}""";
        await Assert.That(async () => await AvroLogicalResolutionFixture.ValueAsync(writer, reader, new byte[writerSize])).Throws<InvalidDataException>();
    }
}
