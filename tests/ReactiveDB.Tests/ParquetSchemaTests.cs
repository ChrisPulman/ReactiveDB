// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises independent nested compact schema fixtures.</summary>
public sealed class ParquetSchemaTests
{
    /// <summary>Reads root, group and leaf paths without accessing pages.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task ReadsNestedSchema()
    {
        const int expectedCount = 3;
        const int expectedDepth = 2;
        await using var stream = Fixture("1502193C48017215020048016715020015022502180178001600190C00");
        var rows = await Parquet.ReadSchemaAsync(stream, default);
        await Assert.That(rows.Count).IsEqualTo(expectedCount);
        await Assert.That(rows[0].Name).IsEqualTo("r");
        await Assert.That(rows[2].Depth).IsEqualTo(expectedDepth);
        await Assert.That(string.Join(".", rows[2].Path)).IsEqualTo("g.x");
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Preserves optional schema fields and logical annotation identifiers.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task ReadsAnnotations()
    {
        const long fixedType = 7;
        const long width = 16;
        const int decimalType = 5;
        const long scale = 2;
        const long precision = 9;
        const long fieldId = 42;
        await using var stream = Fixture("1502192C480172150200150E15201502180178250A1504151215541C5C150415120000001600190C00");
        var rows = await Parquet.ReadSchemaAsync(stream, default);
        var leaf = rows[1];
        await Assert.That(leaf.PhysicalType).IsEqualTo(fixedType);
        await Assert.That(leaf.TypeLength).IsEqualTo(width);
        await Assert.That(leaf.Repetition).IsEqualTo(1L);
        await Assert.That(leaf.ConvertedType).IsEqualTo((long)decimalType);
        await Assert.That(leaf.Scale).IsEqualTo(scale);
        await Assert.That(leaf.Precision).IsEqualTo(precision);
        await Assert.That(leaf.FieldId).IsEqualTo(fieldId);
        await Assert.That(leaf.LogicalType).IsEqualTo(decimalType);
        await Assert.That(rows[0].PhysicalType).IsNull();
        await Assert.That(rows[0].LogicalType).IsNull();
        await Assert.That(rows[0].Path.Count).IsEqualTo(0);
        await Assert.That(rows[0].ChildCount).IsEqualTo(1L);
    }

    /// <summary>Rejects invalid inputs and honors cancellation without taking ownership.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task RejectsInvalidSchema()
    {
        await Assert.ThrowsAsync<ArgumentNullException>(static () => Parquet.ReadSchemaAsync(null!, default));
        var closed = new MemoryStream();
        await closed.DisposeAsync();
        await Assert.ThrowsAsync<ArgumentException>(() => Parquet.ReadSchemaAsync(closed, default));
        await using var valid = Fixture("1502192C4801721502001502380178001600190C00");
        await using var nonseekable = new System.IO.Compression.DeflateStream(valid, System.IO.Compression.CompressionMode.Decompress, true);
        await Assert.ThrowsAsync<ArgumentException>(() => Parquet.ReadSchemaAsync(nonseekable, default));
        using var canceled = new CancellationTokenSource();
        await canceled.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(() => Parquet.ReadSchemaAsync(valid, canceled.Token));
        foreach (var footer in new[]
        {
            "1502192C4801721504001502380178001600190C00",
            "1502192C48017215020015023801786C00001600190C00",
            "1502192C48017215020015023801786C1C001C0000001600190C00",
        })
        {
            await using var malformed = Fixture(footer);
            await Assert.ThrowsAsync<FormatException>(() => Parquet.ReadSchemaAsync(malformed, default));
            await Assert.That(malformed.CanRead).IsTrue();
        }
    }

    /// <summary>Wraps independently encoded metadata.</summary>
    /// <param name="hex">The footer.</param>
    /// <returns>The file.</returns>
    private static MemoryStream Fixture(string hex)
    {
        var footer = Convert.FromHexString(hex);
        var stream = new MemoryStream();
        stream.Write("PAR1"u8);
        stream.Write(footer);
        var size = new byte[sizeof(int)];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(size, footer.Length);
        stream.Write(size);
        stream.Write("PAR1"u8);
        return stream;
    }
}
