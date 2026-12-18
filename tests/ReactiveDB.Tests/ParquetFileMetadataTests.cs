// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks footer metadata without decoding rows.</summary>
public sealed class ParquetFileMetadataTests
{
    /// <summary>Reads empty files while preserving stream ownership.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task ReadsEmptyFile()
    {
        await using var stream = new MemoryStream();
        await Parquet.WriteAsync(Empty(), new Dictionary<string, Type> { ["i"] = typeof(int) }, stream, default);
        var metadata = await Parquet.ReadFileMetadataAsync(stream, default);
        await Assert.That(metadata.Version).IsEqualTo(1);
        await Assert.That(metadata.RowCount).IsEqualTo(0L);
        await Assert.That(metadata.ColumnCount).IsEqualTo(1);
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Reads valid footer counts and rejects invalid variants without reading data pages.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task ValidatesFooter()
    {
        await using var valid = Fixture("1502192C5502001502001602191C191C0026020028017700");
        var result = await Parquet.ReadFileMetadataAsync(valid, default);
        await Assert.That(result.RowCount).IsEqualTo(1L);
        await Assert.That(result.RowGroupCount).IsEqualTo(1);
        await Assert.That(result.CreatedBy).IsEqualTo("w");
        await Assert.That(valid.CanRead).IsTrue();
        foreach (var footer in new[]
        {
            "168080808010192C5502001502001600190C00",
            "1500192C5502001502001600190C00",
            "1501192C5502001502001600190C00",
            "1502192C5502001502001601190C00",
            "1502192C5502001502001602190C00",
            "1502192C5502001502001602191C191C0026010000",
            "1502192C5502001502001600191C191C0026020000",
            "1502192C5502001502001602191C190C26020000",
        })
        {
            await using var invalid = Fixture(footer);
            await Assert.ThrowsAsync<FormatException>(() => Parquet.ReadFileMetadataAsync(invalid, default));
            await Assert.That(invalid.CanRead).IsTrue();
        }

        await Assert.ThrowsAsync<ArgumentNullException>(static () => Parquet.ReadFileMetadataAsync(null!, default));
        var closed = new MemoryStream();
        await closed.DisposeAsync();
        await Assert.ThrowsAsync<ArgumentException>(() => Parquet.ReadFileMetadataAsync(closed, default));
        await using var nonseekable = new System.IO.Compression.DeflateStream(valid, System.IO.Compression.CompressionMode.Decompress, true);
        await Assert.ThrowsAsync<ArgumentException>(() => Parquet.ReadFileMetadataAsync(nonseekable, default));
        await using var malformed = new MemoryStream("invalid"u8.ToArray());
        await Assert.ThrowsAsync<FormatException>(() => Parquet.ReadFileMetadataAsync(malformed, default));
        using var canceled = new CancellationTokenSource();
        await canceled.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(() => Parquet.ReadFileMetadataAsync(valid, canceled.Token));
    }

    /// <summary>Rejects a legacy footer whose file total contradicts its populated row group.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task RejectsZeroFileRowsWithPopulatedRepeatedGroup()
    {
        // Independent compact encoding: root has two children, the second is a group
        // with two repeated physical leaves; the row group has three column chunks.
        const long expectedRows = 6;
        const int expectedColumns = 3;
        const string schema = "55040015022500005504001504250400150C250400";
        await using var invalid = Fixture($"1502195C{schema}1600191C193C000000260C0000");
        await Assert.ThrowsAsync<FormatException>(() => Parquet.ReadFileMetadataAsync(invalid, default));
        await Assert.That(invalid.CanRead).IsTrue();
        await using var valid = Fixture($"1502195C{schema}160C191C193C000000260C0000");
        var metadata = await Parquet.ReadFileMetadataAsync(valid, default);
        await Assert.That(metadata.RowCount).IsEqualTo(expectedRows);
        await Assert.That(metadata.ColumnCount).IsEqualTo(expectedColumns);
    }

    /// <summary>Counts nested physical leaves independently of group elements.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task ReadsNestedSchema()
    {
        await using var stream = Fixture("1502193C5502005502001502001602191C191C0026020000");
        var metadata = await Parquet.ReadFileMetadataAsync(stream, default);
        await Assert.That(metadata.ColumnCount).IsEqualTo(1);
        foreach (var schema in new[] { "550400550200150200", "550200550000150200", "5502001502550200", "550200550400150200" })
        {
            await using var invalid = Fixture($"1502193C{schema}1600190C00");
            await Assert.ThrowsAsync<FormatException>(() => Parquet.ReadFileMetadataAsync(invalid, default));
        }
    }

    /// <summary>Rejects malformed trees and enforces the schema resource limits.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task ValidatesSchemaLimits()
    {
        const int oversizedCount = 65_537;
        const int excessiveDepth = 65;
        const int boundaryDepth = 63;
        var footers = new[]
        {
            "1502190C1600190C00",
            "1502191C5502001600190C00",
            $"150219FC818004{string.Concat(Enumerable.Repeat("150200", oversizedCount))}1600190C00",
            "1502193C5502001502001502001600190C00",
            $"150219FC42{string.Concat(Enumerable.Repeat("550200", excessiveDepth))}1502001600190C00",
            "1502192C1502001502001600190C00",
            "1502192C55020015024502001600190C00",
            "1502192C5502001501001600190C00",
            "1502192C5502001510001600190C00",
        };
        foreach (var footer in footers)
        {
            await using var invalid = Fixture(footer);
            await Assert.ThrowsAsync<FormatException>(() => Parquet.ReadFileMetadataAsync(invalid, default));
        }

        await using var boundary = Fixture($"150219FC40{string.Concat(Enumerable.Repeat("550200", boundaryDepth))}1502001600190C00");
        var metadata = await Parquet.ReadFileMetadataAsync(boundary, default);
        await Assert.That(metadata.ColumnCount).IsEqualTo(1);
    }

    /// <summary>Wraps independently encoded compact footer bytes with file markers.</summary>
    /// <param name="hex">The compact footer hexadecimal representation.</param>
    /// <returns>The caller-owned file.</returns>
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

    /// <summary>Provides an empty input.</summary>
    /// <returns>The rows.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Empty()
    {
        await Task.CompletedTask;
        yield break;
    }
}
