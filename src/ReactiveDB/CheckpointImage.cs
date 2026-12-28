// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text.Json;

namespace ReactiveDB;

/// <summary>Reads or creates the complete plaintext bytes of a checkpoint or journal segment in memory.</summary>
internal static class CheckpointImage
{
    /// <summary>Verifies an image in any plaintext format.</summary>
    /// <param name="image">Complete file contents.</param>
    /// <param name="identity">Receives a verified generation 3 database identity.</param>
    /// <param name="token">Cancels verification.</param>
    /// <returns>Owned JSON document.</returns>
    /// <exception cref="InvalidDataException">The image is corrupt or incomplete.</exception>
    internal static async ValueTask<JsonDocument> ReadAsync(ArraySegment<byte> image, StrongBox<Guid>? identity, CancellationToken token)
    {
        await using var stream = new MemoryStream(image.Array!, image.Offset, image.Count, writable: false);
        var prefix = image[..sizeof(long)];
        var paged = CheckpointPages.IsPaged(prefix);
        if (CheckpointPageFile.IsFormat3(prefix) || (!paged && await CheckpointPageFile.HasSecondarySuperblockAsync(stream, token).ConfigureAwait(false)))
        {
            return await CheckpointPageFile.ReadAsync(stream, identity, token).ConfigureAwait(false);
        }

        ReadOnlyMemory<byte> payload;
        if (paged)
        {
            payload = await CheckpointPages.ReadAsync(stream, token).ConfigureAwait(false);
        }
        else
        {
            const int size = SHA256.HashSizeInBytes;
            payload = image.AsMemory(size);
            var digest = await JournalRecoveryWork.HashAsync(payload, token).ConfigureAwait(false);
            if (!digest.AsSpan().SequenceEqual(image.AsSpan(0, size)))
            {
                throw new InvalidDataException("Incomplete or corrupt ReactiveDB checkpoint.");
            }
        }

        return await JournalRecoveryWork.ParseAsync(payload, token).ConfigureAwait(false);
    }

    /// <summary>Encodes a payload exactly as an unencrypted file would store it.</summary>
    /// <param name="payload">Serialized checkpoint or journal segment.</param>
    /// <param name="layout">Checkpoint format.</param>
    /// <param name="snapshot">Commit of the payload.</param>
    /// <param name="identity">Database identity.</param>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>Consecutive parts of the file contents.</returns>
    internal static async ValueTask<ReadOnlyMemory<byte>[]> CreateAsync(
        ReadOnlyMemory<byte> payload,
        CheckpointLayout layout,
        DatabaseSnapshot snapshot,
        Guid identity,
        CancellationToken token)
    {
        if (layout == CheckpointLayout.Format3)
        {
            var publication = new AllocatedCheckpoint.Publication(snapshot.Version, snapshot.CommitId, identity, CheckpointPageChain.InitialGeneration, 0);
            return [await CreateAllocatedAsync(payload, publication, token).ConfigureAwait(false)];
        }

        var digest = await JournalRecoveryWork.HashAsync(payload, token).ConfigureAwait(false);
        if (layout == CheckpointLayout.Legacy)
        {
            return [digest, payload];
        }

        await using var output = new MemoryStream(CheckpointPages.PageCount(payload.Length) * CheckpointPages.PageSize);
        await CheckpointPages.WriteAsync(output, payload, digest, token).ConfigureAwait(false);
        return [output.GetBuffer()];
    }

    /// <summary>Encodes a payload as an allocated checkpoint.</summary>
    /// <param name="payload">Serialized checkpoint.</param>
    /// <param name="publication">Commit and identity of the payload.</param>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>The file contents.</returns>
    private static async ValueTask<ReadOnlyMemory<byte>> CreateAllocatedAsync(ReadOnlyMemory<byte> payload, AllocatedCheckpoint.Publication publication, CancellationToken token)
    {
        await using var pages = new MemoryStream();
        await AllocatedCheckpoint.PublishAsync(pages, payload, publication, null, token).ConfigureAwait(false);
        return pages.GetBuffer().AsMemory(0, (int)pages.Length);
    }
}
