// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies ordered binary file metadata.</summary>
public sealed class ParquetKeyValueMetadataTests
{
    /// <summary>The number of ordered entries in the fixture.</summary>
    private const int EntryCount = 3;

    /// <summary>Preserves duplicates and distinguishes absent, empty and binary values.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task PreservesEntries()
    {
        await using var source = Fixture("593C18016B180300FF800018016B00180018000000");
        var entries = await Parquet.ReadKeyValueMetadataAsync(source, default);
        await Assert.That(entries.Count).IsEqualTo(EntryCount);
        await Assert.That(entries[0].Key).IsEqualTo("k");
        await Assert.That(Convert.ToHexString(entries[0].Value!)).IsEqualTo("00FF80");
        await Assert.That(entries[1].Key).IsEqualTo("k");
        await Assert.That(entries[1].Value).IsNull();
        await Assert.That(entries[2].Key).IsEqualTo(string.Empty);
        await Assert.That(entries[2].Value!.Length).IsEqualTo(0);
        await Assert.That(source.CanRead).IsTrue();
        foreach (var footer in new[] { "00", "590C00" })
        {
            await using var empty = Fixture(footer);
            await Assert.That((await Parquet.ReadKeyValueMetadataAsync(empty, default)).Count).IsEqualTo(0);
        }
    }

    /// <summary>Rejects invalid streams and malformed entry fields.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task RejectsInvalidInput()
    {
        await Assert.ThrowsAsync<ArgumentNullException>(static () => Parquet.ReadKeyValueMetadataAsync(null!, default));
        var closed = new MemoryStream();
        await closed.DisposeAsync();
        await Assert.ThrowsAsync<ArgumentException>(() => Parquet.ReadKeyValueMetadataAsync(closed, default));
        await using var source = Fixture("00");
        await using var nonseekable = new System.IO.Compression.DeflateStream(source, System.IO.Compression.CompressionMode.Decompress, true);
        await Assert.ThrowsAsync<ArgumentException>(() => Parquet.ReadKeyValueMetadataAsync(nonseekable, default));
        foreach (var footer in new[] { "551000", "59150000", "591C0000", "591C15000000", "591C18016B15000000" })
        {
            await using var invalid = Fixture(footer);
            await Assert.ThrowsAsync<FormatException>(() => Parquet.ReadKeyValueMetadataAsync(invalid, default));
            await Assert.That(invalid.CanRead).IsTrue();
        }

        await using var malformed = new MemoryStream("invalid"u8.ToArray());
        await Assert.ThrowsAsync<FormatException>(() => Parquet.ReadKeyValueMetadataAsync(malformed, default));
        using var canceled = new CancellationTokenSource();
        await canceled.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(() => Parquet.ReadKeyValueMetadataAsync(source, canceled.Token));
    }

    /// <summary>Wraps an independently encoded compact footer in file markers.</summary>
    /// <param name="hex">Compact footer bytes.</param>
    /// <returns>The caller-owned stream.</returns>
    private static MemoryStream Fixture(string hex)
    {
        var footer = Convert.FromHexString(hex);
        var source = new MemoryStream();
        source.Write("PAR1"u8);
        source.Write(footer);
        var size = new byte[sizeof(int)];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(size, footer.Length);
        source.Write(size);
        source.Write("PAR1"u8);
        return source;
    }
}
