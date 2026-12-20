// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Independent nested wire fixtures.</summary>
public sealed class ParquetNestedPagesTests
{
    /// <summary>Physical integer type.</summary>
    private const string IntegerType = "INT32";

    /// <summary>Nested definition maximum.</summary>
    private const int NestedMaximum = 2;

    /// <summary>Expected physical value.</summary>
    private const int ExpectedValue = 42;

    /// <summary>Checks optional and repeated entries across pages.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ReadsNestedPages()
    {
        var page = Convert.FromHexString("1500152215222C15041500150615060000020000000302030000000306002A000000");
        var values = ParquetPages.DecodeNested(page, IntegerType, 0, 0, NestedMaximum, (1, NestedMaximum), default);
        await Assert.That(values.Repetition[1]).IsEqualTo(1U);
        await Assert.That(values.Definition[0]).IsEqualTo((uint)NestedMaximum);
        await Assert.That(values.Values[0]).IsEqualTo(ExpectedValue);
        await Assert.That(values.Values[1]).IsNull();
    }

    /// <summary>Rejects missing pairs.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsMissingPairs() =>
        await Assert.That(static () => ParquetPages.DecodeNested([], IntegerType, 0, 0, 1, (1, NestedMaximum), default)).Throws<FormatException>();

    /// <summary>Rejects invalid dimensions before parsing.</summary>
    /// <param name="type">Physical type.</param>
    /// <param name="width">Fixed width.</param>
    /// <param name="codec">Codec identifier.</param>
    /// <param name="count">Entry count.</param>
    /// <param name="repetition">Repetition maximum.</param>
    /// <param name="definition">Definition maximum.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("UNKNOWN", 0, 0, 0, 0, 0)]
    [Arguments("XXXXX", 0, 0, 0, 0, 0)]
    [Arguments("INT00", 0, 0, 0, 0, 0)]
    [Arguments("", 0, 0, 0, 0, 0)]
    [Arguments("INT33", 0, 0, 0, 0, 0)]
    [Arguments("INT65", 0, 0, 0, 0, 0)]
    [Arguments("INT97", 0, 0, 0, 0, 0)]
    [Arguments("FLOAX", 0, 0, 0, 0, 0)]
    [Arguments("DOUBLF", 0, 0, 0, 0, 0)]
    [Arguments("BOOLEAX", 0, 0, 0, 0, 0)]
    [Arguments("BYTE_ARRAX", 0, 0, 0, 0, 0)]
    [Arguments("FIXED_LEN_BYTE_ARRAX", 0, 0, 0, 0, 0)]
    [Arguments("FIXED_LEN_BYTE_ARRAY", 0, 0, 0, 0, 0)]
    [Arguments("FIXED_LEN_BYTE_ARRAY", 67_108_865, 0, 0, 0, 0)]
    [Arguments("INT32", 0, 3, 0, 0, 0)]
    [Arguments("INT32", 0, 0, -1, 0, 0)]
    [Arguments("INT32", 0, 0, 16_777_217, 0, 0)]
    [Arguments("INT32", 0, 0, 0, -1, 0)]
    [Arguments("INT32", 0, 0, 0, 2, 1)]
    [Arguments("INT32", 0, 0, 0, 1, 65)]
    public async Task RejectsDimensions(string type, int width, int codec, int count, int repetition, int definition) =>
        await Assert.That(() => ParquetPages.DecodeNested([], type, width, codec, count, (repetition, definition), default)).Throws<FormatException>();

    /// <summary>Honors cancellation even for empty input.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task Cancels()
    {
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.That(() => ParquetPages.DecodeNested([], IntegerType, 0, 0, 0, (0, 0), cancellation.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>Checks required and optional versioned page framing.</summary>
    /// <param name="hex">Independent encoded page.</param>
    /// <param name="codec">Compression identifier.</param>
    /// <param name="count">Entry count.</param>
    /// <param name="definition">Definition maximum.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("1500150815082C150215001506150600002A000000", 0, 1, 0)]
    [Arguments("1500151415142C150415001506150600000200000003012A000000", 0, 2, 1)]
    [Arguments("15061508150C5C150215001502150015001500110000040C2A000000", 1, 1, 0)]
    [Arguments("1506150815085C1502150015021500150015001200002A000000", 1, 1, 0)]
    [Arguments("1506150C150C5C15041502150415001504150012000003012A000000", 1, 2, 1)]
    [Arguments("1504150815084C1502150000002A0000001500150615062C15021510150615060000010200", 0, 1, 0)]
    public async Task ReadsVersionedPages(string hex, int codec, int count, int definition)
    {
        var result = ParquetPages.DecodeNested(Convert.FromHexString(hex), IntegerType, 0, codec, count, (0, definition), default);
        await Assert.That(result.Values.Length).IsEqualTo(count);
        await Assert.That(result.Values[0]).IsEqualTo(ExpectedValue);
    }

    /// <summary>Validates all physical types without value allocations.</summary>
    /// <param name="type">Physical type.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("BOOLEAN")]
    [Arguments("INT32")]
    [Arguments("INT64")]
    [Arguments("INT96")]
    [Arguments("FLOAT")]
    [Arguments("DOUBLE")]
    [Arguments("BYTE_ARRAY")]
    [Arguments("FIXED_LEN_BYTE_ARRAY")]
    public async Task AcceptsPhysicalTypes(string type)
    {
        var result = ParquetPages.DecodeNested([], type, 1, 0, 0, (0, 0), default);
        await Assert.That(result.Values.Length).IsEqualTo(0);
    }

    /// <summary>Rejects malformed nested wire sections.</summary>
    /// <param name="hex">Page bytes.</param>
    /// <param name="repetition">Maximum repetition.</param>
    /// <param name="definition">Maximum definition.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("1500150A150A2C150415001506150600000100000080", 0, 1)]
    [Arguments("1500150015002C15021500150615000000", 1, 1)]
    [Arguments("1500150015002C15021500150015060000", 0, 1)]
    [Arguments("1506150C150C5C15041500150415001504150012000003012A000000", 0, 1)]
    [Arguments("1506150C150C5C15041502150215001504150012000003012A000000", 0, 1)]
    [Arguments("1506150015045C1504150415041500150415001200000400", 0, 1)]
    [Arguments("15001508150815001C150215001506150600002A000000", 0, 0)]
    [Arguments("1500152015202C150415001506150600000200000004010200000004012A000000", 1, 1)]
    public async Task RejectsNestedWire(string hex, int repetition, int definition) =>
        await Assert.That(() => ParquetPages.DecodeNested(Convert.FromHexString(hex), IntegerType, 0, 0, NestedMaximum, (repetition, definition), default)).Throws<FormatException>();

    /// <summary>Preserves V1 row continuations at page boundaries.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ContinuesRows()
    {
        var first = Convert.FromHexString("1500152015202C150215001506150600000200000002000200000002012A000000");
        var second = Convert.FromHexString("1500152015202C150215001506150600000200000002010200000002012A000000");
        var result = ParquetPages.DecodeNested([.. first, .. second], IntegerType, 0, 0, NestedMaximum, (1, 1), default);
        await Assert.That(result.Repetition[1]).IsEqualTo(1U);
        await Assert.That(result.Values[1]).IsEqualTo(ExpectedValue);
    }

    /// <summary>Reads an empty page with a matching checksum.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ReadsEmptyChecksumPage()
    {
        var result = ParquetPages.DecodeNested(Convert.FromHexString("15001500150015001C15001500150615060000"), IntegerType, 0, 0, 0, (0, 0), default);
        await Assert.That(result.Values.Length).IsEqualTo(0);
    }

    /// <summary>Bounds stored page allocations as well as expanded sizes.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsOversizedStoredPage()
    {
        const int oversized = 67_108_865;
        byte[] header = [0x15, 0, 0x15, 0, 0x15, 0x82, 0x80, 0x80, 0x40, 0];
        var data = new byte[header.Length + oversized];
        header.CopyTo(data, 0);
        await Assert.That(() => ParquetPages.Decode(data, IntegerType, 0, false, 0, 0, default)).Throws<FormatException>();
        await Assert.That(() => ParquetPages.DecodeNested(data, IntegerType, 0, 0, 0, (0, 0), default)).Throws<FormatException>();
    }
}
