// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text.Json;

namespace ReactiveDB;

/// <summary>Encodes and validates format generation 3 (<c>RDBRX003</c>) files carrying a checkpoint image.</summary>
internal static class CheckpointPageFile
{
    /// <summary>Physical page size.</summary>
    internal const int PageSize = 16_384;

    /// <summary>Major format generation.</summary>
    internal const ushort MajorFormat = 3;

    /// <summary>Required reader and writer feature: the catalog root is an overflow-value chain holding a checkpoint image.</summary>
    internal const ulong CheckpointImageFeature = 1;

    /// <summary>Required feature for independently allocated checkpoint records.</summary>
    internal const ulong AllocatedPagesFeature = 4;

    /// <summary>All-ones null page reference.</summary>
    internal const ulong NullReference = ulong.MaxValue;

    /// <summary>First data page identifier.</summary>
    internal const ulong FirstDataPage = 2;

    /// <summary>Superblock field offset.</summary>
    internal const int MajorOffset = 8;

    /// <summary>Superblock field offset.</summary>
    internal const int PageSizeOffset = 12;

    /// <summary>Superblock field offset.</summary>
    internal const int IdentityOffset = 16;

    /// <summary>Encoded identity length.</summary>
    internal const int GuidSize = 16;

    /// <summary>Superblock field offset.</summary>
    internal const int GenerationOffset = 32;

    /// <summary>Superblock field offset.</summary>
    internal const int SequenceOffset = 40;

    /// <summary>Superblock field offset.</summary>
    internal const int CommitOffset = 48;

    /// <summary>Superblock field offset.</summary>
    internal const int CatalogOffset = 64;

    /// <summary>Superblock field offset.</summary>
    internal const int AllocationOffset = 72;

    /// <summary>Superblock field offset.</summary>
    internal const int ReclamationOffset = 80;

    /// <summary>Superblock field offset.</summary>
    internal const int WalBoundaryOffset = 88;

    /// <summary>Superblock field offset.</summary>
    internal const int ReaderFeaturesOffset = 96;

    /// <summary>Superblock field offset.</summary>
    internal const int WriterFeaturesOffset = 104;

    /// <summary>Superblock field offset.</summary>
    internal const int PageCountOffset = 112;

    /// <summary>Superblock field offset.</summary>
    internal const int ReservedOffset = 120;

    /// <summary>Superblock field offset.</summary>
    internal const int SuperblockDigestOffset = 128;

    /// <summary>Bytes defined by the superblock layout.</summary>
    internal const int SuperblockSize = 160;

    /// <summary>Minimum JSON image elements: tag, commit sequence and commit identity.</summary>
    private const int ImageHeaderElements = 3;

    /// <summary>JSON image commit identity element.</summary>
    private const int ImageCommitElement = 2;

    /// <summary>Recognizes the generation 3 file magic.</summary>
    /// <param name="prefix">Initial file bytes.</param>
    /// <returns>Whether the file begins with <c>RDBRX003</c>.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool IsFormat3(ReadOnlySpan<byte> prefix) => prefix.SequenceEqual("RDBRX003"u8);

    /// <summary>Recognizes a generation 3 file whose slot zero is torn or absent by a checksum-valid slot one.</summary>
    /// <param name="stream">Opened file; restored to position zero.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Whether slot one carries the magic and a valid superblock digest.</returns>
    /// <remarks>Legacy JSON payloads cannot contain the raw zero bytes of a superblock, so a valid digest is not a false classification.</remarks>
    internal static async ValueTask<bool> HasSecondarySuperblockAsync(Stream stream, CancellationToken cancellationToken)
    {
        if (stream.Length < (long)FirstDataPage * PageSize)
        {
            return false;
        }

        var slot = new byte[PageSize];
        stream.Position = PageSize;
        await stream.ReadExactlyAsync(slot, cancellationToken).ConfigureAwait(false);
        stream.Position = 0;
        return IsFormat3(slot.AsSpan(0, MajorOffset)) && HasDigest(slot, SuperblockDigestOffset);
    }

    /// <summary>Writes data pages, then the active superblock and an empty inactive slot, to an unpublished destination.</summary>
    /// <param name="path">Destination path.</param>
    /// <param name="payload">Serialized checkpoint image.</param>
    /// <param name="sequence">Checkpoint commit sequence.</param>
    /// <param name="commit">Checkpoint commit identity.</param>
    /// <param name="identity">Database identity carried by the owning instance.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Completion of write-through output.</returns>
    /// <exception cref="ArgumentException">The image is empty.</exception>
    internal static async ValueTask WriteAsync(string path, ReadOnlyMemory<byte> payload, long sequence, Guid commit, Guid identity, CancellationToken cancellationToken)
    {
        if (payload.IsEmpty)
        {
            throw new ArgumentException("A checkpoint image is required.", nameof(payload));
        }

        var dataPages = CheckpointPageChain.DataPages(payload.Length);
        var digest = await JournalRecoveryWork.HashAsync(payload, cancellationToken).ConfigureAwait(false);
        await using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, PageSize, FileOptions.Asynchronous | FileOptions.SequentialScan | FileOptions.WriteThrough);
        var page = new byte[PageSize];
        stream.Position = checked((long)FirstDataPage * PageSize);
        for (var index = 0L; index < dataPages; index++)
        {
            CheckpointPageChain.Encode(page, payload.Span, index, dataPages, digest);
            await stream.WriteAsync(page, cancellationToken).ConfigureAwait(false);
        }

        EncodeSuperblock(page, new(sequence, commit, identity, CheckpointPageChain.InitialGeneration, 0), (ulong)dataPages + FirstDataPage, FirstDataPage, NullReference);
        stream.Position = 0;
        await stream.WriteAsync(page, cancellationToken).ConfigureAwait(false);
        Array.Clear(page);
        await stream.WriteAsync(page, cancellationToken).ConfigureAwait(false);
        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Creates the allocated format in an unpublished sibling file.</summary>
    /// <param name="path">Staging path.</param>
    /// <param name="payload">Checkpoint image.</param>
    /// <param name="sequence">Checkpoint commit sequence.</param>
    /// <param name="commit">Checkpoint commit identity.</param>
    /// <param name="identity">Database identity.</param>
    /// <param name="token">Cancels before publication.</param>
    /// <returns>Completion of staging.</returns>
    internal static async ValueTask CreateAllocatedAsync(string path, ReadOnlyMemory<byte> payload, long sequence, Guid commit, Guid identity, CancellationToken token)
    {
        await using var stream = OpenAllocated(path, FileMode.CreateNew);
        await AllocatedCheckpoint.PublishAsync(stream, payload, new(sequence, commit, identity, CheckpointPageChain.InitialGeneration, 0), null, token).ConfigureAwait(false);
    }

    /// <summary>Updates an allocated file under exclusive checkpoint ownership.</summary>
    /// <param name="path">Current database path.</param>
    /// <param name="payload">Checkpoint image.</param>
    /// <param name="sequence">Checkpoint commit sequence.</param>
    /// <param name="commit">Checkpoint commit identity.</param>
    /// <param name="identity">Database identity.</param>
    /// <param name="publishing">Runs after the data barrier, immediately before the superblock write starts; may throw to abandon publication.</param>
    /// <param name="token">Cancels before publication.</param>
    /// <returns>Safe WAL prune boundary, or null if the current layout needs replacement.</returns>
    internal static async ValueTask<long?> UpdateAllocatedAsync(string path, ReadOnlyMemory<byte> payload, long sequence, Guid commit, Guid identity, Action publishing, CancellationToken token)
    {
        await using var stream = OpenAllocated(path, FileMode.Open);
        var prefix = new byte[MajorOffset];
        await stream.ReadExactlyAsync(prefix, token).ConfigureAwait(false);
        if (!IsFormat3(prefix) && (CheckpointPages.IsPaged(prefix) || !await HasSecondarySuperblockAsync(stream, token).ConfigureAwait(false)))
        {
            return null;
        }

        var (active, prior, slot) = await ReadRootsAsync(stream, token).ConfigureAwait(false);
        if (!IsAllocated(active))
        {
            return null;
        }

        var checkpoint = await AllocatedCheckpoint.ReadAsync(stream, active, prior, token, forPublication: true).ConfigureAwait(false);
        var boundary = (long)AllocatedCheckpointPage.Read(active, SequenceOffset);
        if (sequence <= boundary)
        {
            // A sole surviving slot might be a fallback, so keep its WAL until another slot is published.
            return prior is null ? 0 : (long)AllocatedCheckpointPage.Read(prior, SequenceOffset);
        }

        var generation = checked(AllocatedCheckpointPage.Read(active, GenerationOffset) + 1);
        await AllocatedCheckpoint.PublishAsync(stream, payload, new(sequence, commit, identity, generation, 1 - slot), checkpoint, token, publishing: publishing).ConfigureAwait(false);
        return boundary;
    }

    /// <summary>Selects the active superblock, validates its overflow chain and returns the verified checkpoint document.</summary>
    /// <param name="stream">Opened file positioned at zero.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Owned JSON document whose commit sequence and identity match the superblock.</returns>
    /// <exception cref="InvalidDataException">Invalid framing, integrity or unsupported format features.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static ValueTask<JsonDocument> ReadAsync(Stream stream, CancellationToken cancellationToken) => ReadAsync(stream, null, cancellationToken);

    /// <summary>Selects the active superblock, validates its overflow chain and returns the verified checkpoint document.</summary>
    /// <param name="stream">Opened file positioned at zero.</param>
    /// <param name="identity">Receives the selected superblock database identity only after the image is verified.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Owned JSON document whose commit sequence and identity match the superblock.</returns>
    /// <exception cref="InvalidDataException">Invalid framing, integrity or unsupported format features.</exception>
    internal static async ValueTask<JsonDocument> ReadAsync(Stream stream, StrongBox<Guid>? identity, CancellationToken cancellationToken)
    {
        var length = stream.Length;
        if (length < ((long)FirstDataPage + 1) * PageSize)
        {
            throw new InvalidDataException("Invalid RDBRX003 file length.");
        }

        var count = (ulong)(length / PageSize);
        var (superblock, prior, _) = await ReadRootsAsync(stream, cancellationToken).ConfigureAwait(false);
        var generation = BinaryPrimitives.ReadUInt64LittleEndian(superblock.AsSpan(GenerationOffset));
        ReadOnlyMemory<byte> payload;
        if (IsAllocated(superblock))
        {
            var checkpoint = await AllocatedCheckpoint.ReadAsync(stream, superblock, prior, cancellationToken).ConfigureAwait(false);
            payload = checkpoint.TakePayload();
        }
        else
        {
            if (length % PageSize != 0)
            {
                throw new InvalidDataException("Invalid RDBRX003 file length.");
            }

            var chain = new CheckpointPageChain(BinaryPrimitives.ReadUInt64LittleEndian(superblock.AsSpan(CatalogOffset)), count, generation);
            payload = await chain.ReadAsync(stream, cancellationToken).ConfigureAwait(false);
        }

        var document = await JournalRecoveryWork.ParseAsync(payload, cancellationToken).ConfigureAwait(false);
        if (!Matches(document.RootElement, BinaryPrimitives.ReadUInt64LittleEndian(superblock.AsSpan(SequenceOffset)), new(superblock.AsSpan(CommitOffset, GuidSize))))
        {
            document.Dispose();
            throw new InvalidDataException("RDBRX003 superblock does not match its checkpoint image.");
        }

        if (identity is not null)
        {
            identity.Value = new(superblock.AsSpan(IdentityOffset, GuidSize));
        }

        return document;
    }

    /// <summary>Reads both root slots, returning the selected slot and any valid predecessor.</summary>
    /// <param name="stream">Checkpoint file.</param>
    /// <param name="token">Cancels the reads.</param>
    /// <returns>Active root, optional predecessor, and active slot index.</returns>
    internal static async ValueTask<(byte[] Active, byte[]? Prior, int Slot)> ReadRootsAsync(Stream stream, CancellationToken token)
    {
        var first = new byte[PageSize];
        var second = new byte[PageSize];
        stream.Position = 0;
        await stream.ReadExactlyAsync(first, token).ConfigureAwait(false);
        await stream.ReadExactlyAsync(second, token).ConfigureAwait(false);
        var count = (ulong)(stream.Length / PageSize);
        var active = Select(first, second, count);
        var slot = ReferenceEquals(active, first) ? 0 : 1;
        var other = slot == 0 ? second : first;
        return (active, IsSuperblock(other, count) ? other : null, slot);
    }

    /// <summary>Recognizes the allocated checkpoint profile in a validated root.</summary>
    /// <param name="page">Superblock.</param>
    /// <returns>Whether allocated records are required.</returns>
    internal static bool IsAllocated(byte[] page) => BinaryPrimitives.ReadUInt64LittleEndian(page.AsSpan(ReaderFeaturesOffset)) == AllocatedPagesFeature;

    /// <summary>Selects the highest valid superblock generation.</summary>
    /// <param name="first">Slot zero.</param>
    /// <param name="second">Slot one.</param>
    /// <param name="count">Physical page count.</param>
    /// <returns>The selected slot.</returns>
    /// <exception cref="InvalidDataException">No slot is valid, generations are ambiguous or a slot is unsupported.</exception>
    internal static byte[] Select(byte[] first, byte[] second, ulong count)
    {
        var generation = IsSuperblock(first, count) ? BinaryPrimitives.ReadUInt64LittleEndian(first.AsSpan(GenerationOffset)) : 0;
        var other = IsSuperblock(second, count) ? BinaryPrimitives.ReadUInt64LittleEndian(second.AsSpan(GenerationOffset)) : 0;
        if (generation == other)
        {
            throw new InvalidDataException(generation == 0 ? "No valid RDBRX003 superblock." : "Ambiguous RDBRX003 superblock generation.");
        }

        return generation > other ? first : second;
    }

    /// <summary>Validates a superblock slot.</summary>
    /// <param name="page">Slot bytes.</param>
    /// <param name="count">Physical page count.</param>
    /// <returns>Whether the slot holds a checksum-valid supported superblock; torn or empty slots return false.</returns>
    /// <exception cref="InvalidDataException">A checksum-valid superblock is unsupported or inconsistent.</exception>
    /// <exception cref="DatabaseKeyException">The file is an encrypted checkpoint.</exception>
    internal static bool IsSuperblock(byte[] page, ulong count)
    {
        if (!IsFormat3(page.AsSpan(0, MajorOffset)) || !HasDigest(page, SuperblockDigestOffset))
        {
            return false;
        }

        if (ProtectedHead.IsProtected(page))
        {
            throw DatabaseKeyException.Required();
        }

        if (!IsSupported(page))
        {
            throw new InvalidDataException("Unsupported RDBRX003 format version, page size or required feature.");
        }

        if (!HasRoots(page, count) || !HasZeroPadding(page))
        {
            throw new InvalidDataException("Inconsistent RDBRX003 superblock.");
        }

        return true;
    }

    /// <summary>Checks a SHA-256 digest computed with its own bytes zeroed.</summary>
    /// <param name="page">Page bytes; restored before return.</param>
    /// <param name="offset">Digest offset.</param>
    /// <returns>Whether the digest matches.</returns>
    internal static bool HasDigest(byte[] page, int offset)
    {
        Span<byte> stored = stackalloc byte[SHA256.HashSizeInBytes];
        Span<byte> actual = stackalloc byte[SHA256.HashSizeInBytes];
        var field = page.AsSpan(offset, SHA256.HashSizeInBytes);
        field.CopyTo(stored);
        field.Clear();
        _ = SHA256.HashData(page, actual);
        stored.CopyTo(field);
        return CryptographicOperations.FixedTimeEquals(actual, stored);
    }

    /// <summary>Encodes either supported checkpoint profile.</summary>
    /// <param name="page">Destination page.</param>
    /// <param name="publication">Commit and root metadata.</param>
    /// <param name="count">Declared page count.</param>
    /// <param name="catalog">Catalog root.</param>
    /// <param name="allocation">Allocation map root, or null for image checkpoints.</param>
    internal static void EncodeSuperblock(byte[] page, AllocatedCheckpoint.Publication publication, ulong count, ulong catalog, ulong allocation)
    {
        Array.Clear(page);
        "RDBRX003"u8.CopyTo(page);
        BinaryPrimitives.WriteUInt16LittleEndian(page.AsSpan(MajorOffset), MajorFormat);
        BinaryPrimitives.WriteUInt32LittleEndian(page.AsSpan(PageSizeOffset), PageSize);
        _ = publication.Identity.TryWriteBytes(page.AsSpan(IdentityOffset));
        BinaryPrimitives.WriteUInt64LittleEndian(page.AsSpan(GenerationOffset), publication.Generation);
        BinaryPrimitives.WriteUInt64LittleEndian(page.AsSpan(SequenceOffset), (ulong)publication.Sequence);
        _ = publication.Commit.TryWriteBytes(page.AsSpan(CommitOffset));
        BinaryPrimitives.WriteUInt64LittleEndian(page.AsSpan(CatalogOffset), catalog);
        BinaryPrimitives.WriteUInt64LittleEndian(page.AsSpan(AllocationOffset), allocation);
        BinaryPrimitives.WriteUInt64LittleEndian(page.AsSpan(ReclamationOffset), NullReference);
        BinaryPrimitives.WriteUInt64LittleEndian(page.AsSpan(WalBoundaryOffset), (ulong)publication.Sequence);
        var feature = allocation == NullReference ? CheckpointImageFeature : AllocatedPagesFeature;
        BinaryPrimitives.WriteUInt64LittleEndian(page.AsSpan(ReaderFeaturesOffset), feature);
        BinaryPrimitives.WriteUInt64LittleEndian(page.AsSpan(WriterFeaturesOffset), feature);
        BinaryPrimitives.WriteUInt64LittleEndian(page.AsSpan(PageCountOffset), count);
        _ = SHA256.HashData(page, page.AsSpan(SuperblockDigestOffset, SHA256.HashSizeInBytes));
    }

    /// <summary>Checks version, geometry and feature negotiation.</summary>
    /// <param name="page">Superblock bytes.</param>
    /// <returns>Whether this reader supports the superblock.</returns>
    private static bool IsSupported(byte[] page) => BinaryPrimitives.ReadUInt16LittleEndian(page.AsSpan(MajorOffset)) == MajorFormat
        && BinaryPrimitives.ReadUInt16LittleEndian(page.AsSpan(MajorOffset + sizeof(ushort))) == 0
        && BinaryPrimitives.ReadUInt32LittleEndian(page.AsSpan(PageSizeOffset)) == PageSize
        && (IsAllocated(page)
            ? BinaryPrimitives.ReadUInt64LittleEndian(page.AsSpan(WriterFeaturesOffset)) == AllocatedPagesFeature
            : BinaryPrimitives.ReadUInt64LittleEndian(page.AsSpan(ReaderFeaturesOffset)) == CheckpointImageFeature
                && (BinaryPrimitives.ReadUInt64LittleEndian(page.AsSpan(WriterFeaturesOffset)) & ~CheckpointImageFeature) == 0);

    /// <summary>Checks generation, commit boundary and root references.</summary>
    /// <param name="page">Superblock bytes.</param>
    /// <param name="count">Physical page count.</param>
    /// <returns>Whether the fields are consistent.</returns>
    private static bool HasRoots(byte[] page, ulong count)
    {
        var sequence = BinaryPrimitives.ReadUInt64LittleEndian(page.AsSpan(SequenceOffset));
        var root = BinaryPrimitives.ReadUInt64LittleEndian(page.AsSpan(CatalogOffset));
        var declared = BinaryPrimitives.ReadUInt64LittleEndian(page.AsSpan(PageCountOffset));
        return BinaryPrimitives.ReadUInt64LittleEndian(page.AsSpan(GenerationOffset)) != 0
            && sequence is > 0 and <= long.MaxValue
            && BinaryPrimitives.ReadUInt64LittleEndian(page.AsSpan(WalBoundaryOffset)) == sequence
            && root >= FirstDataPage && root < declared
            && BinaryPrimitives.ReadUInt64LittleEndian(page.AsSpan(ReclamationOffset)) == NullReference
            && HasAllocationRoot(page, count, declared);
    }

    /// <summary>Validates the profile-specific allocation root and file length.</summary>
    /// <param name="page">Superblock bytes.</param>
    /// <param name="count">Physical page count.</param>
    /// <param name="declared">Published page count.</param>
    /// <returns>Whether the geometry and references are valid.</returns>
    private static bool HasAllocationRoot(byte[] page, ulong count, ulong declared)
    {
        var allocation = BinaryPrimitives.ReadUInt64LittleEndian(page.AsSpan(AllocationOffset));
        return IsAllocated(page)
            ? declared <= count && allocation >= FirstDataPage && allocation < declared
            : declared == count && allocation == NullReference;
    }

    /// <summary>Checks reserved and unused bytes.</summary>
    /// <param name="page">Superblock bytes.</param>
    /// <returns>Whether every reserved byte is zero.</returns>
    private static bool HasZeroPadding(byte[] page) => !page.AsSpan(ReservedOffset, sizeof(ulong)).ContainsAnyExcept((byte)0)
        && !page.AsSpan(SuperblockSize).ContainsAnyExcept((byte)0);

    /// <summary>Checks that the image header names the superblock commit.</summary>
    /// <param name="image">JSON root.</param>
    /// <param name="sequence">Superblock commit sequence.</param>
    /// <param name="commit">Superblock commit identity.</param>
    /// <returns>Whether the image matches.</returns>
    private static bool Matches(JsonElement image, ulong sequence, Guid commit) => image.ValueKind == JsonValueKind.Array
        && image.GetArrayLength() >= ImageHeaderElements
        && image[1].ValueKind == JsonValueKind.Number
        && image[1].TryGetUInt64(out var version) && version == sequence
        && image[ImageCommitElement].ValueKind == JsonValueKind.String
        && image[ImageCommitElement].TryGetGuid(out var identity) && identity == commit;

    /// <summary>Opens a checkpoint with no managed write buffering.</summary>
    /// <param name="path">File path.</param>
    /// <param name="mode">Open or create.</param>
    /// <returns>Exclusive write-through stream.</returns>
    private static FileStream OpenAllocated(string path, FileMode mode) =>
        new(path, mode, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.Asynchronous | FileOptions.WriteThrough);
}
