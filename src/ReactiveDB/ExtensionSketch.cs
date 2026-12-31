// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.IO.Hashing;
using System.Text;

namespace ReactiveDB;

/// <summary>Stores and merges the states of one sketch algorithm and refuses incompatible states.</summary>
/// <typeparam name="TState">State of the algorithm.</typeparam>
/// <remarks>
/// A stored sketch contains its name, version, hash seed, error bound and confidence, so a later release can check it without other metadata.
/// Implementations must be thread-safe when several statements use the same instance.
/// </remarks>
[System.Diagnostics.DebuggerDisplay("{Descriptor.Name}")]
public abstract class ExtensionSketch<TState>
{
    /// <summary>Bytes before the name: signature, version, seed, error bound, confidence, name length and payload length.</summary>
    private const int HeaderSize = 44;

    /// <summary>Offset of the version.</summary>
    private const int VersionOffset = 8;

    /// <summary>Offset of the hash seed.</summary>
    private const int SeedOffset = 12;

    /// <summary>Offset of the error bound.</summary>
    private const int ErrorOffset = 20;

    /// <summary>Offset of the confidence.</summary>
    private const int ConfidenceOffset = 28;

    /// <summary>Offset of the name length.</summary>
    private const int NameOffset = 36;

    /// <summary>Offset of the payload length.</summary>
    private const int PayloadOffset = 40;

    /// <summary>Size of the checksum at the end.</summary>
    private const int ChecksumSize = 8;

    /// <summary>Initializes a new instance of the <see cref="ExtensionSketch{TState}"/> class.</summary>
    /// <param name="descriptor">Merge contract.</param>
    /// <exception cref="ArgumentNullException">The descriptor is null.</exception>
    protected ExtensionSketch(ExtensionSketchDescriptor descriptor)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        Descriptor = descriptor;
    }

    /// <summary>Gets the merge contract.</summary>
    public ExtensionSketchDescriptor Descriptor { get; }

    /// <summary>Gets the first bytes of every stored sketch.</summary>
    private static ReadOnlySpan<byte> Signature => "RDBSKTC1"u8;

    /// <summary>Stores a state with its contract.</summary>
    /// <param name="state">State to store.</param>
    /// <returns>Portable bytes with a checksum.</returns>
    public byte[] Write(TState state)
    {
        var payload = Encode(state);
        var name = Descriptor.Name;
        var result = new byte[HeaderSize + name.Length + payload.Length + ChecksumSize];
        var output = result.AsSpan();
        Signature.CopyTo(output);
        BinaryPrimitives.WriteInt32LittleEndian(output[VersionOffset..], Descriptor.Version);
        BinaryPrimitives.WriteUInt64LittleEndian(output[SeedOffset..], Descriptor.HashSeed);
        BinaryPrimitives.WriteDoubleLittleEndian(output[ErrorOffset..], Descriptor.ErrorBound);
        BinaryPrimitives.WriteDoubleLittleEndian(output[ConfidenceOffset..], Descriptor.Confidence);
        BinaryPrimitives.WriteInt32LittleEndian(output[NameOffset..], name.Length);
        BinaryPrimitives.WriteInt32LittleEndian(output[PayloadOffset..], payload.Length);
        _ = Encoding.ASCII.GetBytes(name, output[HeaderSize..]);
        payload.CopyTo(output[(HeaderSize + name.Length)..]);
        BinaryPrimitives.WriteUInt64LittleEndian(output[^ChecksumSize..], XxHash64.HashToUInt64(output[..^ChecksumSize]));
        return result;
    }

    /// <summary>Restores a compatible state.</summary>
    /// <param name="stored">Bytes from <see cref="Write"/>.</param>
    /// <returns>Independent state.</returns>
    /// <exception cref="InvalidDataException">The bytes are damaged or not a sketch.</exception>
    /// <exception cref="ExtensionException">The sketch has another contract or a newer version.</exception>
    public TState Read(ReadOnlySpan<byte> stored)
    {
        if (stored.Length < HeaderSize + ChecksumSize || !stored.StartsWith(Signature)
            || BinaryPrimitives.ReadUInt64LittleEndian(stored[^ChecksumSize..]) != XxHash64.HashToUInt64(stored[..^ChecksumSize]))
        {
            throw Damaged();
        }

        var nameLength = BinaryPrimitives.ReadInt32LittleEndian(stored[NameOffset..]);
        var available = stored.Length - HeaderSize - ChecksumSize;
        if (nameLength < 0 || nameLength > available || BinaryPrimitives.ReadInt32LittleEndian(stored[PayloadOffset..]) != available - nameLength)
        {
            throw Damaged();
        }

        var version = BinaryPrimitives.ReadInt32LittleEndian(stored[VersionOffset..]);
        Require(Encoding.ASCII.GetString(stored.Slice(HeaderSize, nameLength)) == Descriptor.Name, "name");
        Require(version > 0 && version <= Descriptor.Version, "version");
        Require(BinaryPrimitives.ReadUInt64LittleEndian(stored[SeedOffset..]) == Descriptor.HashSeed, "hash seed");
        Require(SameBits(stored[ErrorOffset..], Descriptor.ErrorBound), "error bound");
        Require(SameBits(stored[ConfidenceOffset..], Descriptor.Confidence), "confidence");
        return Decode(stored[(HeaderSize + nameLength)..^ChecksumSize], version);
    }

    /// <summary>Merges two stored sketches.</summary>
    /// <param name="left">First sketch.</param>
    /// <param name="right">Second sketch.</param>
    /// <returns>Stored sketch over the rows of both inputs, in the current version.</returns>
    /// <exception cref="InvalidDataException">An input is damaged or not a sketch.</exception>
    /// <exception cref="ExtensionException">An input has another contract or a newer version.</exception>
    public byte[] Merge(ReadOnlySpan<byte> left, ReadOnlySpan<byte> right)
    {
        var first = Read(left);
        return Write(Combine(first, Read(right)));
    }

    /// <summary>Encodes a state in the current version.</summary>
    /// <param name="state">State to encode.</param>
    /// <returns>Payload.</returns>
    protected abstract byte[] Encode(TState state);

    /// <summary>Decodes a payload of this or an earlier version.</summary>
    /// <param name="payload">Payload with a valid checksum.</param>
    /// <param name="version">Version of the payload.</param>
    /// <returns>Independent state.</returns>
    protected abstract TState Decode(ReadOnlySpan<byte> payload, int version);

    /// <summary>Combines two states of the same contract.</summary>
    /// <param name="left">State that can be changed and returned.</param>
    /// <param name="right">Second state.</param>
    /// <returns>State over the rows of both inputs.</returns>
    protected abstract TState Combine(TState left, TState right);

    /// <summary>Compares a stored number exactly.</summary>
    /// <param name="stored">Bytes at the number.</param>
    /// <param name="expected">Declared number.</param>
    /// <returns>Whether both have the same bits.</returns>
    private static bool SameBits(ReadOnlySpan<byte> stored, double expected) =>
        BinaryPrimitives.ReadInt64LittleEndian(stored) == BitConverter.DoubleToInt64Bits(expected);

    /// <summary>Creates the failure for damaged bytes.</summary>
    /// <returns>Failure.</returns>
    private static InvalidDataException Damaged() => new("The bytes are damaged or are not a stored sketch.");

    /// <summary>Refuses a different contract.</summary>
    /// <param name="compatible">Whether the field is compatible.</param>
    /// <param name="field">Compared field.</param>
    /// <exception cref="ExtensionException">The field differs.</exception>
    private void Require(bool compatible, string field)
    {
        if (!compatible)
        {
            throw new ExtensionException(
                ExtensionErrorCode.SketchIncompatible,
                null,
                ExtensionPhase.Execution,
                $"The stored sketch is not compatible with '{Descriptor.Name}'. Its {field} differs.");
        }
    }
}
