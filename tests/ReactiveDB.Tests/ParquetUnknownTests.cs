// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB.Tests;

/// <summary>UNKNOWN logical annotation validation.</summary>
public sealed class ParquetUnknownTests
{
    /// <summary>Logical type field identifier.</summary>
    private const int Logical = 10;

    /// <summary>UNKNOWN union field identifier.</summary>
    private const int Unknown = 11;

    /// <summary>Repetition field identifier.</summary>
    private const int Repetition = 3;

    /// <summary>Converted type field identifier.</summary>
    private const int Converted = 6;

    /// <summary>Last physical type identifier.</summary>
    private const int LastPhysical = 7;

    /// <summary>Repeated repetition identifier.</summary>
    private const int Repeated = 2;

    /// <summary>Accepts all physical and repetition types with undefined values.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task NullValues()
    {
        for (var physical = 0; physical <= LastPhysical; physical++)
        {
            for (var repetition = 0; repetition <= Repeated; repetition++)
            {
                var field = Field(repetition);
                object?[] values = [null, null];
                await Assert.That(Parquet.ReadUnknown(field, physical, values)).IsTrue();
                Parquet.ReadUuidOrConvert(field, physical, 0, values);
                await Assert.That(values[0]).IsNull();
                await Assert.That(values[1]).IsNull();
            }
        }

        await Assert.That(Parquet.ReadUnknown(new(), 1, [])).IsFalse();
        await Assert.That(Parquet.ReadUnknown(new() { [Logical] = new Dictionary<int, object>() }, 1, [])).IsFalse();
        await Assert.That(Parquet.ReadUnknown(Field(1), 1, [])).IsTrue();
    }

    /// <summary>Rejects malformed metadata and defined values.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task Invalid()
    {
        await Assert.That(static () => Parquet.ReadUnknown(null!, 1, [])).Throws<ArgumentNullException>();
        await Assert.That(static () => Parquet.ReadUnknown(Field(1), 1, null!)).Throws<ArgumentNullException>();
        await Assert.That(static () => Parquet.ReadUnknown(Field(1), -1, [])).Throws<FormatException>();
        await Assert.That(static () => Parquet.ReadUnknown(Field(1), LastPhysical + 1, [])).Throws<FormatException>();
        await Assert.That(static () => Parquet.ReadUnknown(Field(-1), 1, [])).Throws<FormatException>();
        await Assert.That(static () => Parquet.ReadUnknown(Field(Repeated + 1), 1, [])).Throws<FormatException>();
        await Assert.That(static () => Parquet.ReadUnknown(Field(1), 1, [null, 1])).Throws<FormatException>();
        var converted = Field(1);
        converted[Converted] = 0;
        await Assert.That(() => Parquet.ReadUnknown(converted, 1, [])).Throws<FormatException>();
        var union = Field(1);
        ((Dictionary<int, object>)union[Logical])[1] = new Dictionary<int, object>();
        await Assert.That(() => Parquet.ReadUnknown(union, 1, [])).Throws<FormatException>();
        var payload = Field(1);
        ((Dictionary<int, object>)((Dictionary<int, object>)payload[Logical])[Unknown])[1] = 1;
        await Assert.That(() => Parquet.ReadUnknown(payload, 1, [])).Throws<FormatException>();
        var wrongPayload = Field(1);
        ((Dictionary<int, object>)wrongPayload[Logical])[Unknown] = 1;
        await Assert.That(() => Parquet.ReadUnknown(wrongPayload, 1, [])).Throws<FormatException>();
        await Assert.That(static () => Parquet.ReadUnknown(new() { [Logical] = 1 }, 1, [])).Throws<FormatException>();
        var missing = Field(1);
        _ = missing.Remove(Repetition);
        await Assert.That(() => Parquet.ReadUnknown(missing, 1, [])).Throws<FormatException>();
        var unsupported = Field(1);
        _ = ((Dictionary<int, object>)unsupported[Logical]).Remove(Unknown);
        ((Dictionary<int, object>)unsupported[Logical])[Unknown + LastPhysical] = new Dictionary<int, object>();
        await Assert.That(() => Parquet.ReadUuidOrConvert(unsupported, 1, 0, [])).Throws<FormatException>();
    }

    /// <summary>Reads a self-contained file with the logical annotation.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task FileRoundTrip()
    {
        const int trailerBytes = 8;
        const int annotationBytes = 4;
        await using var output = new MemoryStream();
        await Parquet.WriteAsync(Rows(), new Dictionary<string, Type> { ["x"] = typeof(int) }, output, ParquetCompression.Uncompressed, CancellationToken.None);
        var source = output.ToArray();
        var footerLength = BinaryPrimitives.ReadInt32LittleEndian(source.AsSpan(source.Length - trailerBytes));
        var footerStart = source.Length - trailerBytes - footerLength;
        ReadOnlySpan<byte> leaf = [0x15, 0x02, 0x25, 0x02, 0x18, 0x01, 0x78, 0x00];
        var relative = source.AsSpan(footerStart, footerLength).IndexOf(leaf);
        var insertion = footerStart + relative + leaf.Length - 1;
        await Assert.That(relative).IsGreaterThanOrEqualTo(0);
        var file = new byte[source.Length + annotationBytes];
        source.AsSpan(0, insertion).CopyTo(file);
        ReadOnlySpan<byte> annotation = [0x6c, 0xbc, 0x00, 0x00];
        annotation.CopyTo(file.AsSpan(insertion));
        source.AsSpan(insertion).CopyTo(file.AsSpan(insertion + annotationBytes));
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(file.Length - trailerBytes), footerLength + annotationBytes);
        await using var input = new MemoryStream(file);
        var count = 0;
        await foreach (var row in Parquet.ReadAsync(input, CancellationToken.None))
        {
            await Assert.That(row["x"]).IsNull();
            count++;
        }

        await Assert.That(count).IsEqualTo(Repeated);
    }

    /// <summary>Produces null input rows.</summary>
    /// <returns>The input rows.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Rows()
    {
        await Task.CompletedTask;
        yield return new Dictionary<string, object?> { ["x"] = null };
        yield return new Dictionary<string, object?> { ["x"] = null };
    }

    /// <summary>Creates an UNKNOWN schema field.</summary>
    /// <param name="repetition">The repetition identifier.</param>
    /// <returns>The schema metadata.</returns>
    private static Dictionary<int, object> Field(int repetition) => new() { [Repetition] = repetition, [Logical] = new Dictionary<int, object> { [Unknown] = new Dictionary<int, object>() } };
}
