// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Security.Cryptography;

namespace ReactiveDB.Tests;

/// <summary>Validates opt-in page framing and recovery.</summary>
public sealed class PagedCheckpointTests
{
    /// <summary>Page framing test constant.</summary>
    private const int PayloadLength = 9000;

    /// <summary>Page framing test constant.</summary>
    private const int Cases = 12;

    /// <summary>Page framing test constant.</summary>
    private const int IndexOffset = 12;

    /// <summary>Page framing test constant.</summary>
    private const int VersionOffset = 8;

    /// <summary>Page framing test constant.</summary>
    private const int DigestSize = 32;

    /// <summary>Page framing test constant.</summary>
    private const int CountOffset = 16;

    /// <summary>Page framing test constant.</summary>
    private const int PageSize = 4096;

    /// <summary>Page framing test constant.</summary>
    private const int SignedSize = 4064;

    /// <summary>Page framing test constant.</summary>
    private const int TotalOffset = 20;

    /// <summary>Page framing test constant.</summary>
    private const int LengthOffset = 28;

    /// <summary>Damage case selector.</summary>
    private const int Damage2 = 2;

    /// <summary>Damage case selector.</summary>
    private const int Damage9 = 9;

    /// <summary>Damage case selector.</summary>
    private const int Damage10 = 10;

    /// <summary>Initial row count.</summary>
    private const int InitialRows = 3000;

    /// <summary>Additional row value.</summary>
    private const int AdditionalRow = 4000;

    /// <summary>Recovered row count.</summary>
    private const int RecoveredRows = InitialRows + 1;

    /// <summary>Checks page round trips and malformed frames.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task CodecRoundTripsAndRejectsDamage()
    {
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        File.Delete(path);
        try
        {
            var payload = new byte[PayloadLength];
            RandomNumberGenerator.Fill(payload);
            await CheckpointPages.WriteAsync(path, payload, CancellationToken.None);
            var original = await File.ReadAllBytesAsync(path);
            await using (var stream = File.OpenRead(path))
            {
                await Assert.That((await CheckpointPages.ReadAsync(stream, CancellationToken.None)).Span.SequenceEqual(payload)).IsTrue();
            }

            File.Delete(path);
            var other = (byte[])payload.Clone();
            other[PageSize] ^= 1;
            await CheckpointPages.WriteAsync(path, other, CancellationToken.None);
            var mixed = await File.ReadAllBytesAsync(path);
            original.AsSpan(PageSize, PageSize).CopyTo(mixed.AsSpan(PageSize));
            await File.WriteAllBytesAsync(path, mixed);
            await using (var stream = File.OpenRead(path))
            {
                await Assert.ThrowsAsync<InvalidDataException>(async () => _ = await CheckpointPages.ReadAsync(stream, CancellationToken.None));
            }

            File.Delete(path);
            await CheckpointPages.WriteAsync(path, ReadOnlyMemory<byte>.Empty, CancellationToken.None);
            await using (var stream = File.OpenRead(path))
            {
                await Assert.ThrowsAsync<InvalidDataException>(async () => _ = await CheckpointPages.ReadAsync(stream, CancellationToken.None));
            }

            await File.WriteAllBytesAsync(path, []);
            await using (var stream = File.OpenRead(path))
            {
                await Assert.ThrowsAsync<InvalidDataException>(async () => _ = await CheckpointPages.ReadAsync(stream, CancellationToken.None));
            }

            await RejectDamageAsync(path, original, payload.Length);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Checks empty, canceled, paged and legacy checkpoints with later journal commits.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task CheckpointRecoversUpdates()
    {
        var directory = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        _ = Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "pages.dbrx");
        var table = new TableDefinition<int, int>("rows", static row => row);
        var schema = new DatabaseSchema().Register(table, StorageJsonContext.Default.Int32Array);
        try
        {
            await using (var database = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None))
            {
                await database.CheckpointPagedAsync(CancellationToken.None);
                await Assert.ThrowsAsync<OperationCanceledException>(async () => await database.CheckpointPagedAsync(new(true)));
                _ = await database.WriteAsync(async (transaction, token) => _ = await transaction.Create(table).InsertAsync(Enumerable.Range(0, InitialRows), token), CancellationToken.None);
                await database.CheckpointPagedAsync(CancellationToken.None);
                _ = await database.WriteAsync(async (transaction, token) => _ = await transaction.Open(table).InsertAsync([AdditionalRow], token), CancellationToken.None);
            }

            await using (var database = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None))
            {
                await Assert.That(database.Current.Open(table).Current.Rows.Count).IsEqualTo(RecoveredRows);
                await database.CheckpointAsync(CancellationToken.None);
            }

            await using var legacy = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None);
            await Assert.That(legacy.Current.Open(table).Current.Rows.Count).IsEqualTo(RecoveredRows);
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    /// <summary>Checks independently damaged frames.</summary>
    /// <param name="path">Test path.</param>
    /// <param name="original">Valid frame bytes.</param>
    /// <param name="payloadLength">JSON length.</param>
    /// <returns>Completion.</returns>
    private static async Task RejectDamageAsync(string path, byte[] original, int payloadLength)
    {
        for (var kind = 0; kind < Cases; kind++)
        {
            var bytes = (byte[])original.Clone();
            if (kind == 0)
            {
                Array.Resize(ref bytes, bytes.Length - 1);
            }
            else
            {
                Action<byte[]>[] corruptions =
                [
                    static frame => frame[PageSize] ^= 1,
                    static frame => frame[VersionOffset] = Damage2,
                    static frame => frame[IndexOffset] = 1,
                    static frame => frame[CountOffset] = 1,
                    static frame => BinaryPrimitives.WriteInt64LittleEndian(frame.AsSpan(TotalOffset), 0),
                    static frame => BinaryPrimitives.WriteInt64LittleEndian(frame.AsSpan(TotalOffset), (long)Array.MaxLength + 1),
                    static frame => BinaryPrimitives.WriteInt64LittleEndian(frame.AsSpan(TotalOffset), 1),
                    static frame => frame[DigestSize] ^= 1,
                    frame => BinaryPrimitives.WriteInt64LittleEndian(frame.AsSpan(PageSize + TotalOffset), payloadLength + SHA256.HashSizeInBytes - 1),
                    static frame => frame[LengthOffset] ^= 1,
                    static frame => frame.AsSpan(PageSize, PageSize).CopyTo(frame),
                ];
                corruptions[kind - 1](bytes);
            }

            if (kind is Damage9 or Damage10)
            {
                var offset = kind == Damage9 ? PageSize : 0;
                _ = SHA256.HashData(bytes.AsSpan(offset, SignedSize), bytes.AsSpan(offset + SignedSize, DigestSize));
            }

            await File.WriteAllBytesAsync(path, bytes);
            await using var damaged = File.OpenRead(path);
            await Assert.ThrowsAsync<InvalidDataException>(async () => _ = await CheckpointPages.ReadAsync(damaged, CancellationToken.None));
        }
    }
}
