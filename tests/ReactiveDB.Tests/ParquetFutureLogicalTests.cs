// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB.Tests;

/// <summary>Future logical annotations preserve physical values and strict validation.</summary>
public sealed class ParquetFutureLogicalTests
{
    /// <summary>Binary physical identifier.</summary>
    private const int BinaryType = 6;

    /// <summary>Logical metadata identifier.</summary>
    private const int LogicalField = 10;

    /// <summary>ASCII uppercase A.</summary>
    private const byte LetterA = 65;

    /// <summary>Checks unknown annotations, legacy fallback and malformed metadata.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task FutureLogicalFallback()
    {
        var bytes = new byte[] { 255, 0 };
        object?[] values = [bytes, null];
        var field = Field();
        Parquet.ReadUuidOrConvert(field, BinaryType, 0, values);
        await Assert.That(values[0]).IsSameReferenceAs(bytes);
        await Assert.That(values[1]).IsNull();
        await Assert.That(field.ContainsKey(LogicalField)).IsTrue();
        field[6] = 0L;
        object?[] text = [new byte[] { LetterA }];
        Parquet.ReadUuidOrConvert(field, BinaryType, 0, text);
        await Assert.That(text[0]).IsEqualTo("A");
        await Assert.That(Parquet.ReadFutureLogical(new(), 1, [])).IsFalse();
        await Assert.That(Parquet.ReadFutureLogical(new() { [10] = new Dictionary<int, object>() }, 1, [])).IsFalse();
        await Assert.That(Parquet.ReadFutureLogical(new() { [10] = new Dictionary<int, object> { [14] = new Dictionary<int, object>() } }, 1, [])).IsFalse();
        await Assert.That(static () => Parquet.ReadFutureLogical(null!, 1, [])).Throws<ArgumentNullException>();
        await Assert.That(static () => Parquet.ReadFutureLogical(Field(), 1, null!)).Throws<ArgumentNullException>();
        var malformed = Field();
        ((Dictionary<int, object>)malformed[10])[2555] = 1L;
        await Assert.That(() => Parquet.ReadFutureLogical(malformed, 1, [])).Throws<FormatException>();
        var multiple = Field();
        ((Dictionary<int, object>)multiple[10])[2556] = new Dictionary<int, object>();
        await Assert.That(() => Parquet.ReadUuidOrConvert(multiple, 1, 0, [])).Throws<FormatException>();
        var uuid = new Dictionary<int, object> { [10] = new Dictionary<int, object> { [14] = new Dictionary<int, object>() } };
        await Assert.That(() => Parquet.ReadUuidOrConvert(uuid, 1, 0, [])).Throws<FormatException>();
    }

    /// <summary>Distinguishes strict, raw and legacy behavior through the public data readers.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task FutureLogicalPolicies()
    {
        await using var source = new MemoryStream(await WithFutureAnnotationAsync());
        var legacy = await Parquet.ReadAsync(source, CancellationToken.None).SingleAsync();
        await Assert.That(legacy["x"]).IsEqualTo("A");

        var raw = new ParquetReadLimits(long.MaxValue, 1, 1, long.MaxValue) { ReadUnknownLogicalTypesAsPhysical = true };
        var physical = await Parquet.ReadAsync(source, raw, CancellationToken.None).SingleAsync();
        await Assert.That(((byte[])physical["x"]!).AsSpan().SequenceEqual([LetterA])).IsTrue();

        var strict = new ParquetReadLimits(long.MaxValue, 1, 1, long.MaxValue) { ReadUnknownLogicalTypesAsPhysical = false };
        var error = await Assert.That(async () => await Parquet.ReadAsync(source, strict, CancellationToken.None).SingleAsync()).Throws<FormatException>();
        await Assert.That(error!.Message).Contains("'x'");
        const string sql = "SELECT x FROM read_parquet('input')";
        var options = new ParquetScanOptions { ReadUnknownLogicalTypesAsPhysical = true };
        var selected = await source.QueryParquetAsync(sql, strict, options, CancellationToken.None).SingleAsync();
        await Assert.That(((byte[])selected["x"]!).AsSpan().SequenceEqual([LetterA])).IsTrue();
        await Assert.That(source.CanRead).IsTrue();
    }

    /// <summary>Adds a future union member to a binary column with a legacy text annotation.</summary>
    /// <returns>A complete Parquet file.</returns>
    private static async Task<byte[]> WithFutureAnnotationAsync()
    {
        await using var output = new MemoryStream();
        IReadOnlyDictionary<string, object?>[] rows = [new Dictionary<string, object?> { ["x"] = new byte[] { LetterA } }];
        var schema = new Dictionary<string, Type> { ["x"] = typeof(byte[]) };
        await Parquet.WriteAsync(rows.ToAsyncEnumerable(), schema, output, ParquetCompression.Uncompressed, CancellationToken.None);
        var source = output.ToArray();
        const int trailerBytes = 8;
        var footerLength = BinaryPrimitives.ReadInt32LittleEndian(source.AsSpan(source.Length - trailerBytes));
        var footerStart = source.Length - trailerBytes - footerLength;
        ReadOnlySpan<byte> leaf = [0x15, 0x0c, 0x25, 0x02, 0x18, 0x01, 0x78, 0x00];
        var relative = source.AsSpan(footerStart, footerLength).IndexOf(leaf);
        var insertion = footerStart + relative + leaf.Length - 1;
        await Assert.That(relative).IsGreaterThanOrEqualTo(0);
        ReadOnlySpan<byte> annotations = [0x25, 0x00, 0x4c, 0x0c, 0x2a, 0x00, 0x00];
        var file = new byte[source.Length + annotations.Length];
        source.AsSpan(0, insertion).CopyTo(file);
        annotations.CopyTo(file.AsSpan(insertion));
        source.AsSpan(insertion).CopyTo(file.AsSpan(insertion + annotations.Length));
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(file.Length - trailerBytes), footerLength + annotations.Length);
        return file;
    }

    /// <summary>Creates a synthetic future union annotation.</summary>
    /// <returns>The schema metadata.</returns>
    private static Dictionary<int, object> Field() => new() { [10] = new Dictionary<int, object> { [2555] = new Dictionary<int, object>() } };
}
