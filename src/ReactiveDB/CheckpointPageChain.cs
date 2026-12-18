// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Security.Cryptography;

using static ReactiveDB.CheckpointPageFile;

namespace ReactiveDB;

/// <summary>Encodes and follows a bounded <c>RDBXP003</c> overflow-value page chain.</summary>
internal sealed class CheckpointPageChain
{
    /// <summary>Overflow-value page kind.</summary>
    internal const ushort OverflowValueKind = 4;

    /// <summary>Overflow-value payload version.</summary>
    internal const ushort OverflowValueVersion = 1;

    /// <summary>Data page field offset.</summary>
    internal const int KindOffset = 8;

    /// <summary>Data page field offset.</summary>
    internal const int FlagsOffset = 10;

    /// <summary>Data page field offset.</summary>
    internal const int HeaderSizeOffset = 12;

    /// <summary>Data page field offset.</summary>
    internal const int PageIdOffset = 16;

    /// <summary>Data page field offset.</summary>
    internal const int IncarnationOffset = 24;

    /// <summary>Data page field offset.</summary>
    internal const int CreatedOffset = 32;

    /// <summary>Data page field offset.</summary>
    internal const int OwnerOffset = 40;

    /// <summary>Data page field offset.</summary>
    internal const int EncodedOffset = 48;

    /// <summary>Data page field offset.</summary>
    internal const int DecodedOffset = 52;

    /// <summary>Data page field offset.</summary>
    internal const int NextOffset = 56;

    /// <summary>Data page field offset.</summary>
    internal const int PageDigestOffset = 64;

    /// <summary>Data page header size.</summary>
    internal const int HeaderSize = 96;

    /// <summary>Payload bytes available after the data page header.</summary>
    internal const int PayloadCapacity = PageSize - HeaderSize;

    /// <summary>Overflow-value prefix on the first chain page: version, reserved, value length and value digest.</summary>
    internal const int FirstPrefix = 48;

    /// <summary>Overflow-value prefix on continuation pages: version and reserved.</summary>
    internal const int NextPrefix = 8;

    /// <summary>Reserved bytes following the overflow payload version.</summary>
    internal const int ReservedPrefixOffset = 2;

    /// <summary>Value length offset within the first overflow payload.</summary>
    internal const int ValueLengthOffset = 8;

    /// <summary>Value digest offset within the first overflow payload.</summary>
    internal const int ValueDigestOffset = 16;

    /// <summary>Value bytes carried by the first chain page.</summary>
    internal const int FirstCapacity = PayloadCapacity - FirstPrefix;

    /// <summary>Value bytes carried by each continuation page.</summary>
    internal const int NextCapacity = PayloadCapacity - NextPrefix;

    /// <summary>Owner identity of the checkpoint image object.</summary>
    internal const ulong ImageOwner = 1;

    /// <summary>Allocation incarnation and root generation used by a freshly written file.</summary>
    internal const ulong InitialGeneration = 1;

    /// <summary>Chain root.</summary>
    private readonly ulong _root;

    /// <summary>Physical page count.</summary>
    private readonly ulong _count;

    /// <summary>Selected root generation.</summary>
    private readonly ulong _generation;

    /// <summary>Pages already visited, for cycle detection.</summary>
    private readonly bool[] _visited;

    /// <summary>Declared value digest.</summary>
    private readonly byte[] _digest = new byte[SHA256.HashSizeInBytes];

    /// <summary>Value under reconstruction.</summary>
    private byte[] _value = [];

    /// <summary>Bytes reconstructed so far.</summary>
    private int _offset;

    /// <summary>Initializes a new instance of the <see cref="CheckpointPageChain"/> class.</summary>
    /// <param name="root">Chain root from a validated superblock.</param>
    /// <param name="count">Physical page count.</param>
    /// <param name="generation">Selected root generation.</param>
    internal CheckpointPageChain(ulong root, ulong count, ulong generation)
    {
        _root = root;
        _count = count;
        _generation = generation;
        _visited = new bool[count];
    }

    /// <summary>Counts the overflow pages required for a value.</summary>
    /// <param name="length">Value length.</param>
    /// <returns>Data page count.</returns>
    internal static long DataPages(long length) => length <= FirstCapacity ? 1 : 1 + ((length - FirstCapacity + NextCapacity - 1) / NextCapacity);

    /// <summary>Encodes one chain page.</summary>
    /// <param name="page">Destination page.</param>
    /// <param name="payload">Complete value.</param>
    /// <param name="index">Zero-based chain position.</param>
    /// <param name="dataPages">Chain length.</param>
    /// <param name="digest">Value digest.</param>
    internal static void Encode(byte[] page, ReadOnlySpan<byte> payload, long index, long dataPages, byte[] digest)
    {
        Array.Clear(page);
        var id = FirstDataPage + (ulong)index;
        var first = index == 0;
        var prefix = first ? FirstPrefix : NextPrefix;
        var offset = first ? 0 : FirstCapacity + ((index - 1) * NextCapacity);
        var length = (int)Math.Min(first ? FirstCapacity : NextCapacity, payload.Length - offset);
        var body = page.AsSpan(HeaderSize);
        BinaryPrimitives.WriteUInt16LittleEndian(body, OverflowValueVersion);
        if (first)
        {
            BinaryPrimitives.WriteUInt64LittleEndian(body[ValueLengthOffset..], (ulong)payload.Length);
            digest.CopyTo(body[ValueDigestOffset..]);
        }

        payload.Slice((int)offset, length).CopyTo(body[prefix..]);
        "RDBXP003"u8.CopyTo(page);
        BinaryPrimitives.WriteUInt16LittleEndian(page.AsSpan(KindOffset), OverflowValueKind);
        BinaryPrimitives.WriteUInt32LittleEndian(page.AsSpan(HeaderSizeOffset), HeaderSize);
        BinaryPrimitives.WriteUInt64LittleEndian(page.AsSpan(PageIdOffset), id);
        BinaryPrimitives.WriteUInt64LittleEndian(page.AsSpan(IncarnationOffset), InitialGeneration);
        BinaryPrimitives.WriteUInt64LittleEndian(page.AsSpan(CreatedOffset), InitialGeneration);
        BinaryPrimitives.WriteUInt64LittleEndian(page.AsSpan(OwnerOffset), ImageOwner);
        BinaryPrimitives.WriteUInt32LittleEndian(page.AsSpan(EncodedOffset), (uint)(prefix + length));
        BinaryPrimitives.WriteUInt32LittleEndian(page.AsSpan(DecodedOffset), (uint)(prefix + length));
        BinaryPrimitives.WriteUInt64LittleEndian(page.AsSpan(NextOffset), index + 1 < dataPages ? id + 1 : NullReference);
        _ = SHA256.HashData(page, page.AsSpan(PageDigestOffset, SHA256.HashSizeInBytes));
    }

    /// <summary>Follows the chain from its root and reconstructs the verified value.</summary>
    /// <param name="stream">Source stream.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Verified value bytes.</returns>
    /// <exception cref="InvalidDataException">Invalid chain, page or value.</exception>
    internal async ValueTask<byte[]> ReadAsync(Stream stream, CancellationToken cancellationToken)
    {
        var page = new byte[PageSize];
        var id = _root;
        do
        {
            if (id < FirstDataPage || id >= _count || _visited[id])
            {
                throw new InvalidDataException($"RDBRX003 page reference {id} is out of range or cyclic.");
            }

            _visited[id] = true;
            stream.Position = checked((long)id * PageSize);
            await stream.ReadExactlyAsync(page, cancellationToken).ConfigureAwait(false);
            id = Accept(page, id);
        }
        while (id != NullReference);

        var actual = await JournalRecoveryWork.HashAsync(_value, cancellationToken).ConfigureAwait(false);
        if (!CryptographicOperations.FixedTimeEquals(actual, _digest))
        {
            throw new InvalidDataException("Invalid RDBRX003 checkpoint image checksum.");
        }

        return _value;
    }

    /// <summary>Checks uncompressed payload bounds and zero padding.</summary>
    /// <param name="page">Page bytes.</param>
    /// <param name="encoded">Encoded payload length.</param>
    /// <param name="prefix">Minimum kind-specific prefix length.</param>
    /// <returns>Whether the lengths are valid.</returns>
    private static bool HasLength(byte[] page, uint encoded, int prefix) => encoded == BinaryPrimitives.ReadUInt32LittleEndian(page.AsSpan(DecodedOffset))
        && encoded >= prefix && encoded <= PayloadCapacity && !page.AsSpan(HeaderSize + (int)encoded).ContainsAnyExcept((byte)0);

    /// <summary>Validates one chain page and appends its value bytes.</summary>
    /// <param name="page">Page bytes.</param>
    /// <param name="id">Page identity.</param>
    /// <returns>The next page reference.</returns>
    /// <exception cref="InvalidDataException">Invalid page or chain.</exception>
    private ulong Accept(byte[] page, ulong id)
    {
        var first = id == _root;
        var prefix = first ? FirstPrefix : NextPrefix;
        var body = ValidatePage(page, id, prefix);
        if (BinaryPrimitives.ReadUInt16LittleEndian(body) != OverflowValueVersion || body[ReservedPrefixOffset..NextPrefix].ContainsAnyExcept((byte)0))
        {
            throw new InvalidDataException($"Unsupported RDBRX003 overflow payload on page {id}.");
        }

        if (first)
        {
            Begin(body, id);
        }

        var expected = Math.Min(first ? FirstCapacity : NextCapacity, _value.Length - _offset);
        if (body.Length != prefix + expected)
        {
            throw new InvalidDataException($"Invalid RDBRX003 decoded length on page {id}.");
        }

        body[prefix..].CopyTo(_value.AsSpan(_offset));
        _offset += expected;
        var next = BinaryPrimitives.ReadUInt64LittleEndian(page.AsSpan(NextOffset));
        if ((_offset == _value.Length) != (next == NullReference))
        {
            throw new InvalidDataException($"RDBRX003 overflow chain length does not match its value at page {id}.");
        }

        return next;
    }

    /// <summary>Bounds the declared value length before allocation.</summary>
    /// <param name="body">First page payload.</param>
    /// <param name="id">Page identity.</param>
    /// <exception cref="InvalidDataException">The declared length is invalid for the file.</exception>
    private void Begin(ReadOnlySpan<byte> body, ulong id)
    {
        var declared = BinaryPrimitives.ReadUInt64LittleEndian(body[ValueLengthOffset..]);
        if (declared == 0 || declared > (ulong)Array.MaxLength || (ulong)DataPages((long)declared) != _count - FirstDataPage)
        {
            throw new InvalidDataException($"Invalid RDBRX003 value length on page {id}.");
        }

        _value = new byte[(int)declared];
        body.Slice(ValueDigestOffset, SHA256.HashSizeInBytes).CopyTo(_digest);
    }

    /// <summary>Verifies a data page checksum before interpreting its header.</summary>
    /// <param name="page">Page bytes.</param>
    /// <param name="id">Expected page identity.</param>
    /// <param name="prefix">Minimum kind-specific prefix length.</param>
    /// <returns>The decoded payload span.</returns>
    /// <exception cref="InvalidDataException">Invalid or unsupported page.</exception>
    private ReadOnlySpan<byte> ValidatePage(byte[] page, ulong id, int prefix)
    {
        if (!page.AsSpan(0, KindOffset).SequenceEqual("RDBXP003"u8) || !HasDigest(page, PageDigestOffset))
        {
            throw new InvalidDataException($"Invalid RDBRX003 data page {id} magic or checksum in generation {_generation}.");
        }

        if (BinaryPrimitives.ReadUInt16LittleEndian(page.AsSpan(KindOffset)) != OverflowValueKind
            || BinaryPrimitives.ReadUInt16LittleEndian(page.AsSpan(FlagsOffset)) != 0
            || BinaryPrimitives.ReadUInt32LittleEndian(page.AsSpan(HeaderSizeOffset)) != HeaderSize)
        {
            throw new InvalidDataException($"Unsupported RDBRX003 page kind, flags or header on page {id}.");
        }

        var encoded = BinaryPrimitives.ReadUInt32LittleEndian(page.AsSpan(EncodedOffset));
        if (!HasIdentity(page, id) || !HasLength(page, encoded, prefix))
        {
            throw new InvalidDataException($"Inconsistent RDBRX003 data page {id} in generation {_generation}.");
        }

        return page.AsSpan(HeaderSize, (int)encoded);
    }

    /// <summary>Checks page identity, incarnation, generation and owner.</summary>
    /// <param name="page">Page bytes.</param>
    /// <param name="id">Expected page identity.</param>
    /// <returns>Whether the identity fields are consistent.</returns>
    private bool HasIdentity(byte[] page, ulong id)
    {
        var created = BinaryPrimitives.ReadUInt64LittleEndian(page.AsSpan(CreatedOffset));
        return BinaryPrimitives.ReadUInt64LittleEndian(page.AsSpan(PageIdOffset)) == id
            && BinaryPrimitives.ReadUInt64LittleEndian(page.AsSpan(IncarnationOffset)) != 0
            && created != 0 && created <= _generation
            && BinaryPrimitives.ReadUInt64LittleEndian(page.AsSpan(OwnerOffset)) == ImageOwner;
    }
}
