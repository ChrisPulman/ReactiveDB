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
    internal static async ValueTask<bool> HasSecondarySuperblockAsync(FileStream stream, CancellationToken cancellationToken)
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

        EncodeSuperblock(page, sequence, commit, identity, (ulong)dataPages + FirstDataPage);
        stream.Position = 0;
        await stream.WriteAsync(page, cancellationToken).ConfigureAwait(false);
        Array.Clear(page);
        await stream.WriteAsync(page, cancellationToken).ConfigureAwait(false);
        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Selects the active superblock, validates its overflow chain and returns the verified checkpoint document.</summary>
    /// <param name="stream">Opened file positioned at zero.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Owned JSON document whose commit sequence and identity match the superblock.</returns>
    /// <exception cref="InvalidDataException">Invalid framing, integrity or unsupported format features.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static ValueTask<JsonDocument> ReadAsync(FileStream stream, CancellationToken cancellationToken) => ReadAsync(stream, null, cancellationToken);

    /// <summary>Selects the active superblock, validates its overflow chain and returns the verified checkpoint document.</summary>
    /// <param name="stream">Opened file positioned at zero.</param>
    /// <param name="identity">Receives the selected superblock database identity only after the image is verified.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Owned JSON document whose commit sequence and identity match the superblock.</returns>
    /// <exception cref="InvalidDataException">Invalid framing, integrity or unsupported format features.</exception>
    internal static async ValueTask<JsonDocument> ReadAsync(FileStream stream, StrongBox<Guid>? identity, CancellationToken cancellationToken)
    {
        var length = stream.Length;
        if (length % PageSize != 0 || length <= (long)FirstDataPage * PageSize)
        {
            throw new InvalidDataException("Invalid RDBRX003 file length.");
        }

        var count = (ulong)(length / PageSize);
        var first = new byte[PageSize];
        var second = new byte[PageSize];
        await stream.ReadExactlyAsync(first, cancellationToken).ConfigureAwait(false);
        await stream.ReadExactlyAsync(second, cancellationToken).ConfigureAwait(false);
        var superblock = Select(first, second, count);
        var generation = BinaryPrimitives.ReadUInt64LittleEndian(superblock.AsSpan(GenerationOffset));
        var chain = new CheckpointPageChain(BinaryPrimitives.ReadUInt64LittleEndian(superblock.AsSpan(CatalogOffset)), count, generation);
        var payload = await chain.ReadAsync(stream, cancellationToken).ConfigureAwait(false);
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
    internal static bool IsSuperblock(byte[] page, ulong count)
    {
        if (!IsFormat3(page.AsSpan(0, MajorOffset)) || !HasDigest(page, SuperblockDigestOffset))
        {
            return false;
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

    /// <summary>Checks version, geometry and feature negotiation.</summary>
    /// <param name="page">Superblock bytes.</param>
    /// <returns>Whether this reader supports the superblock.</returns>
    private static bool IsSupported(byte[] page) => BinaryPrimitives.ReadUInt16LittleEndian(page.AsSpan(MajorOffset)) == MajorFormat
        && BinaryPrimitives.ReadUInt32LittleEndian(page.AsSpan(PageSizeOffset)) == PageSize
        && BinaryPrimitives.ReadUInt64LittleEndian(page.AsSpan(ReaderFeaturesOffset)) == CheckpointImageFeature
        && (BinaryPrimitives.ReadUInt64LittleEndian(page.AsSpan(WriterFeaturesOffset)) & ~CheckpointImageFeature) == 0;

    /// <summary>Checks generation, commit boundary and root references.</summary>
    /// <param name="page">Superblock bytes.</param>
    /// <param name="count">Physical page count.</param>
    /// <returns>Whether the fields are consistent.</returns>
    private static bool HasRoots(byte[] page, ulong count)
    {
        var sequence = BinaryPrimitives.ReadUInt64LittleEndian(page.AsSpan(SequenceOffset));
        var root = BinaryPrimitives.ReadUInt64LittleEndian(page.AsSpan(CatalogOffset));
        return BinaryPrimitives.ReadUInt64LittleEndian(page.AsSpan(GenerationOffset)) != 0
            && sequence is > 0 and <= long.MaxValue
            && BinaryPrimitives.ReadUInt64LittleEndian(page.AsSpan(WalBoundaryOffset)) == sequence
            && root >= FirstDataPage && root < count
            && BinaryPrimitives.ReadUInt64LittleEndian(page.AsSpan(AllocationOffset)) == NullReference
            && BinaryPrimitives.ReadUInt64LittleEndian(page.AsSpan(ReclamationOffset)) == NullReference
            && BinaryPrimitives.ReadUInt64LittleEndian(page.AsSpan(PageCountOffset)) == count;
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

    /// <summary>Encodes the active superblock.</summary>
    /// <param name="page">Destination page.</param>
    /// <param name="sequence">Checkpoint commit sequence.</param>
    /// <param name="commit">Checkpoint commit identity.</param>
    /// <param name="identity">Database identity.</param>
    /// <param name="count">Physical page count.</param>
    private static void EncodeSuperblock(byte[] page, long sequence, Guid commit, Guid identity, ulong count)
    {
        Array.Clear(page);
        "RDBRX003"u8.CopyTo(page);
        BinaryPrimitives.WriteUInt16LittleEndian(page.AsSpan(MajorOffset), MajorFormat);
        BinaryPrimitives.WriteUInt32LittleEndian(page.AsSpan(PageSizeOffset), PageSize);
        _ = identity.TryWriteBytes(page.AsSpan(IdentityOffset));
        BinaryPrimitives.WriteUInt64LittleEndian(page.AsSpan(GenerationOffset), CheckpointPageChain.InitialGeneration);
        BinaryPrimitives.WriteUInt64LittleEndian(page.AsSpan(SequenceOffset), (ulong)sequence);
        _ = commit.TryWriteBytes(page.AsSpan(CommitOffset));
        BinaryPrimitives.WriteUInt64LittleEndian(page.AsSpan(CatalogOffset), FirstDataPage);
        BinaryPrimitives.WriteUInt64LittleEndian(page.AsSpan(AllocationOffset), NullReference);
        BinaryPrimitives.WriteUInt64LittleEndian(page.AsSpan(ReclamationOffset), NullReference);
        BinaryPrimitives.WriteUInt64LittleEndian(page.AsSpan(WalBoundaryOffset), (ulong)sequence);
        BinaryPrimitives.WriteUInt64LittleEndian(page.AsSpan(ReaderFeaturesOffset), CheckpointImageFeature);
        BinaryPrimitives.WriteUInt64LittleEndian(page.AsSpan(WriterFeaturesOffset), CheckpointImageFeature);
        BinaryPrimitives.WriteUInt64LittleEndian(page.AsSpan(PageCountOffset), count);
        _ = SHA256.HashData(page, page.AsSpan(SuperblockDigestOffset, SHA256.HashSizeInBytes));
    }
}
