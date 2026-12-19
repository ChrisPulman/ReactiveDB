// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Verifies writer metadata representation, snapshots and argument validation.</summary>
public sealed class ParquetWriteMetadataTests
{
    /// <summary>Two rows or the metadata value field.</summary>
    private const int Two = 2;

    /// <summary>Three metadata entries.</summary>
    private const int Three = 3;

    /// <summary>Expected nested rows.</summary>
    private static readonly string[] NestedRows = ["{s:{x:a}}", "{s:{x:a}}"];

    /// <summary>Expected flat rows.</summary>
    private static readonly string[] FlatRows = ["{x:a}", "{x:a}"];

    /// <summary>Round trips ordered entries and inspects the wire footer independently of the metadata reader.</summary>
    /// <param name="nested">Whether to use the declared-field writer.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task RoundTrips(bool nested)
    {
        const int LongLength = 140;
        var binary = new byte[LongLength];
        Array.Fill(binary, byte.MaxValue);
        var expected = binary.AsSpan().ToArray();
        KeyValuePair<string, byte[]?>[] entries = [new("é😀", binary), new("é😀", null), new(string.Empty, [])];
        var options = new ParquetWriteOptions { Compression = ParquetCompression.Snappy, WritePageChecksums = true, DictionaryEncoding = true, KeyValueMetadata = entries };
        await using var output = new MemoryStream();
        var rows = Rows(entries, binary);
        var count = nested
            ? await Parquet.WriteFieldsAsync(rows, [ParquetField.Struct("s", [ParquetField.Scalar("x", typeof(string))])], output, options, CancellationToken.None)
            : await Parquet.WriteAsync(rows, new Dictionary<string, Type> { ["x"] = typeof(string) }, output, options, CancellationToken.None);
        await Assert.That(count).IsEqualTo((long)Two);
        await Assert.That(output.CanWrite).IsTrue();
        var bytes = output.ToArray();
        const int TrailerLength = 8;
        var offset = bytes.Length - TrailerLength - BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(bytes.Length - TrailerLength));
        var footer = ParquetCompact.Read(bytes, ref offset);
        var raw = (List<object?>)footer[5]!;
        await Assert.That(raw.Count).IsEqualTo(Three);
        var first = (Dictionary<int, object?>)raw[0]!;
        await Assert.That((byte[])first[1]!).IsEquivalentTo("é😀"u8.ToArray());
        await Assert.That((byte[])first[2]!).IsEquivalentTo(expected);
        await Assert.That(((Dictionary<int, object?>)raw[1]!).ContainsKey(Two)).IsFalse();
        var actual = await Parquet.ReadKeyValueMetadataAsync(output, CancellationToken.None);
        await Assert.That(actual[0].Key).IsEqualTo("é😀");
        await Assert.That(actual[1].Key).IsEqualTo("é😀");
        await Assert.That(actual[Two].Key).IsEqualTo(string.Empty);
        await Assert.That(actual[0].Value!).IsEquivalentTo(expected);
        await Assert.That(actual[1].Value).IsNull();
        await Assert.That(actual[Two].Value!).IsEmpty();
        var read = await Parquet.ReadAsync(output, CancellationToken.None).ToArrayAsync();
        await Assert.That(read.Length).IsEqualTo(Two);
        await Assert.That(ParquetValueText.RenderAll(read)).IsEquivalentTo(nested ? NestedRows : FlatRows);
    }

    /// <summary>Default and explicit empty metadata produce exactly the legacy output, including an empty file.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DefaultsMatchLegacy()
    {
        var schema = new Dictionary<string, Type> { ["x"] = typeof(int) };
        var rows = AsyncEnumerable.Empty<IReadOnlyDictionary<string, object?>>();
        await using var legacy = new MemoryStream();
        await using var current = new MemoryStream();
        await Parquet.WriteAsync(rows, schema, legacy, CancellationToken.None);
        await Parquet.WriteAsync(rows, schema, current, new ParquetWriteOptions(), CancellationToken.None);
        await Assert.That(current.ToArray()).IsEquivalentTo(legacy.ToArray());
        await Assert.That(await Parquet.ReadKeyValueMetadataAsync(current, CancellationToken.None)).IsEmpty();
    }

    /// <summary>Writes metadata without row groups and exercises extended compact collection lengths.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptyRowsKeepMetadata()
    {
        const int EntryCount = 16;
        var entries = new List<KeyValuePair<string, byte[]?>>();
        for (var index = 0; index < EntryCount; index++)
        {
            entries.Add(new($"key{index}", [(byte)index]));
        }

        await using var output = new MemoryStream();
        var options = new ParquetWriteOptions { KeyValueMetadata = entries };
        var count = await Parquet.WriteAsync(
            AsyncEnumerable.Empty<IReadOnlyDictionary<string, object?>>(),
            new Dictionary<string, Type> { ["x"] = typeof(int) },
            output,
            options,
            CancellationToken.None);
        await Assert.That(count).IsEqualTo(0L);
        var actual = await Parquet.ReadKeyValueMetadataAsync(output, CancellationToken.None);
        await Assert.That(actual.Count).IsEqualTo(EntryCount);
        for (var index = 0; index < actual.Count; index++)
        {
            await Assert.That(actual[index].Key).IsEqualTo($"key{index}");
            await Assert.That(actual[index].Value!).IsEquivalentTo(new[] { (byte)index });
        }
    }

    /// <summary>Invalid options fail before any output is written.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsInvalidOptions()
    {
        await using var output = new MemoryStream();
        var rows = AsyncEnumerable.Empty<IReadOnlyDictionary<string, object?>>();
        var schema = new Dictionary<string, Type> { ["x"] = typeof(int) };
        await Assert.That(async () => await Parquet.WriteAsync(rows, null!, output, new ParquetWriteOptions(), CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(async () => await Parquet.WriteAsync(rows, schema, output, null!, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(async () => await Parquet.WriteAsync(
            rows,
            schema,
            output,
            new ParquetWriteOptions { KeyValueMetadata = null! },
            CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(async () => await Parquet.WriteAsync(
            rows,
            schema,
            output,
            new ParquetWriteOptions { KeyValueMetadata = [new(null!, null)] },
            CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(async () => await Parquet.WriteAsync(
            rows,
            schema,
            output,
            new ParquetWriteOptions { KeyValueMetadata = [new("\ud800", null)] },
            CancellationToken.None)).Throws<EncoderFallbackException>();
        await Assert.That(async () => await Parquet.WriteAsync(
            rows,
            schema,
            output,
            new ParquetWriteOptions { Compression = (ParquetCompression)int.MaxValue },
            CancellationToken.None)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(async () => await Parquet.WriteAsync(rows, new Dictionary<string, Type>(), output, new ParquetWriteOptions(), CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(async () => await Parquet.WriteAsync(rows, schema, output, new ParquetWriteOptions(), new(true))).Throws<OperationCanceledException>();
        await Assert.That(output.Length).IsEqualTo(0L);
    }

    /// <summary>Rejects lengths that cannot be read by the bounded compact reader.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsExcessiveLengths()
    {
        const int ExcessiveLength = 1_048_577;
        await using var output = new MemoryStream();
        var rows = AsyncEnumerable.Empty<IReadOnlyDictionary<string, object?>>();
        var schema = new Dictionary<string, Type> { ["x"] = typeof(int) };
        await Assert.That(async () => await Parquet.WriteAsync(
            rows,
            schema,
            output,
            new ParquetWriteOptions { KeyValueMetadata = new KeyValuePair<string, byte[]?>[ExcessiveLength] },
            CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(async () => await Parquet.WriteAsync(
            rows,
            schema,
            output,
            new ParquetWriteOptions { KeyValueMetadata = [new(new string('a', ExcessiveLength), null)] },
            CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(async () => await Parquet.WriteAsync(
            rows,
            schema,
            output,
            new ParquetWriteOptions { KeyValueMetadata = [new("key", new byte[ExcessiveLength])] },
            CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(output.Length).IsEqualTo(0L);
    }

    /// <summary>Mutates caller metadata after enumeration starts to verify an independent snapshot.</summary>
    /// <param name="entries">Caller entries.</param>
    /// <param name="binary">Caller binary buffer.</param>
    /// <returns>Two repeated rows.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Rows(KeyValuePair<string, byte[]?>[] entries, byte[] binary)
    {
        await Task.CompletedTask;
        entries[0] = new("changed", null);
        binary[0] = 0;
        var row = new Dictionary<string, object?> { ["x"] = "a", ["s"] = new Dictionary<string, object?> { ["x"] = "a" } };
        yield return row;
        yield return row;
    }
}
