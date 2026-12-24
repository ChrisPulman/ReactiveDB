// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies dictionary encoding option validation and derived IPC settings.</summary>
public sealed class ArrowDictionaryEncodingTests
{
    /// <summary>Example column name.</summary>
    private const string ValueColumn = "value";

    /// <summary>Default per-column cardinality budget.</summary>
    private const int DefaultMaxEntries = 65_536;

    /// <summary>Largest supported per-column cardinality budget.</summary>
    private const int MaximumEntries = 16_777_216;

    /// <summary>Largest cardinality represented by signed byte indices.</summary>
    private const int ByteIndexLimit = 128;

    /// <summary>Largest cardinality represented by signed short indices.</summary>
    private const int ShortIndexLimit = 32_768;

    /// <summary>Defaults preserve the requested column and select uncompressed output.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task Constructor_DefaultOptions_PreservesDefaults()
    {
        var options = new ArrowDictionaryEncoding([ValueColumn]);

        await Assert.That(options.Columns.SequenceEqual([ValueColumn])).IsTrue();
        await Assert.That(options.MaxEntriesPerColumn).IsEqualTo(DefaultMaxEntries);
        await Assert.That(options.Compression).IsEqualTo(ArrowIpcCompression.None);
        await Assert.That(options.Codec).IsNull();
    }

    /// <summary>Snapshots input names and compares them ordinally, preserving their order.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task Constructor_MutableColumns_TakesOrdinalSnapshot()
    {
        var columns = new List<string> { ValueColumn, "Value", " " };
        var options = new ArrowDictionaryEncoding(columns);
        columns[0] = "changed";
        columns.Add("another");

        await Assert.That(options.Columns.SequenceEqual([ValueColumn, "Value", " "])).IsTrue();
    }

    /// <summary>Rejects an absent column sequence.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task Constructor_NullColumns_Throws() =>
        await Assert.That(static () => new ArrowDictionaryEncoding(null!)).Throws<ArgumentNullException>();

    /// <summary>Rejects empty sequences, null or empty names, and ordinal duplicates.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task Constructor_InvalidColumns_Throws()
    {
        await Assert.That(static () => new ArrowDictionaryEncoding([])).Throws<ArgumentException>();
        await Assert.That(static () => new ArrowDictionaryEncoding([null!])).Throws<ArgumentException>();
        await Assert.That(static () => new ArrowDictionaryEncoding([string.Empty])).Throws<ArgumentException>();
        await Assert.That(static () => new ArrowDictionaryEncoding([ValueColumn, ValueColumn])).Throws<ArgumentException>();
    }

    /// <summary>Rejects cardinality limits outside the supported inclusive range.</summary>
    /// <param name="maximum">Invalid cardinality limit.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(-1)]
    [Arguments(MaximumEntries + 1)]
    public async Task Constructor_InvalidMaximum_Throws(int maximum) =>
        await Assert.That(() => new ArrowDictionaryEncoding([ValueColumn], maximum)).Throws<ArgumentOutOfRangeException>();

    /// <summary>Selects a signed index width for each cardinality boundary.</summary>
    /// <param name="maximum">Inclusive maximum dictionary cardinality.</param>
    /// <param name="width">Expected index width in bytes.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(1, 1)]
    [Arguments(ByteIndexLimit, 1)]
    [Arguments(ByteIndexLimit + 1, 2)]
    [Arguments(ShortIndexLimit, 2)]
    [Arguments(ShortIndexLimit + 1, 4)]
    [Arguments(MaximumEntries, 4)]
    public async Task Constructor_ValidMaximum_SelectsIndexWidth(int maximum, int width)
    {
        var options = new ArrowDictionaryEncoding([ValueColumn], maximum);

        await Assert.That(options.MaxEntriesPerColumn).IsEqualTo(maximum);
        await Assert.That(options.IndexWidth).IsEqualTo(width);
    }

    /// <summary>Maps each compressed format to its IPC codec identifier.</summary>
    /// <param name="compression">Requested compression format.</param>
    /// <param name="codec">Expected IPC codec identifier.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(ArrowIpcCompression.Lz4, 0)]
    [Arguments(ArrowIpcCompression.Zstandard, 1)]
    public async Task Constructor_Compression_SelectsCodec(ArrowIpcCompression compression, int codec)
    {
        var options = new ArrowDictionaryEncoding([ValueColumn], compression: compression);

        await Assert.That(options.Compression).IsEqualTo(compression);
        await Assert.That(options.Codec).IsEqualTo((byte?)codec);
    }

    /// <summary>Rejects undefined compression values.</summary>
    /// <param name="compression">Undefined compression value.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(-1)]
    [Arguments(3)]
    public async Task Constructor_InvalidCompression_Throws(int compression) =>
        await Assert.That(() => new ArrowDictionaryEncoding([ValueColumn], compression: (ArrowIpcCompression)compression)).Throws<ArgumentOutOfRangeException>();
}
