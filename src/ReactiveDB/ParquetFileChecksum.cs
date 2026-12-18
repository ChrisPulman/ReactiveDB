// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Security.Cryptography;

namespace ReactiveDB;

/// <summary>Verifies FILE integrity metadata without resolving external references.</summary>
internal static class ParquetFileChecksum
{
    /// <summary>Number of hexadecimal digits in a CRC.</summary>
    private const int CrcDigits = 8;

    /// <summary>Number of hexadecimal digits in a SHA-256 digest.</summary>
    private const int ShaDigits = 64;

    /// <summary>Reflected Castagnoli polynomial.</summary>
    private const uint CastagnoliPolynomial = 0x82f63b78;

    /// <summary>Verifies a case-sensitive integrity token against the complete inline value.</summary>
    /// <param name="inline">Inline bytes, or null for an external-only reference.</param>
    /// <param name="checksum">Optional self-describing checksum token.</param>
    /// <returns>An explicit verification outcome; unsupported tokens are never verified.</returns>
    internal static ParquetFileChecksumStatus Verify(byte[]? inline, string? checksum)
    {
        if (string.IsNullOrEmpty(checksum))
        {
            return ParquetFileChecksumStatus.Absent;
        }

        var separator = checksum.IndexOf(':', StringComparison.Ordinal);
        if (separator <= 0 || separator == checksum.Length - 1)
        {
            return ParquetFileChecksumStatus.Malformed;
        }

        var algorithm = checksum.AsSpan(0, separator);
        if (algorithm.SequenceEqual("ETAG"))
        {
            return ParquetFileChecksumStatus.Opaque;
        }

        var digits = GetDigits(algorithm);
        if (digits == 0)
        {
            return ParquetFileChecksumStatus.Unsupported;
        }

        var digest = checksum.AsSpan(separator + 1);
        if (!IsDigest(digest, digits))
        {
            return ParquetFileChecksumStatus.Malformed;
        }

        if (inline is null)
        {
            return ParquetFileChecksumStatus.NoInlineData;
        }

        Span<byte> hash = stackalloc byte[SHA256.HashSizeInBytes];
        var count = Compute(inline, algorithm, hash);
        Span<char> actual = stackalloc char[ShaDigits];
        _ = Convert.TryToHexStringLower(hash[..count], actual, out var written);
        return digest.SequenceEqual(actual[..written]) ? ParquetFileChecksumStatus.Verified : ParquetFileChecksumStatus.Mismatch;
    }

    /// <summary>Gets the required digest length for supported algorithms.</summary>
    /// <param name="algorithm">Case-sensitive token name.</param>
    /// <returns>Hexadecimal length, or zero for unsupported algorithms.</returns>
    private static int GetDigits(ReadOnlySpan<char> algorithm) => algorithm switch
    {
        "SHA-256" => ShaDigits,
        "CRC32" or "CRC32C" => CrcDigits,
        _ => 0,
    };

    /// <summary>Computes a supported checksum in its specified textual encoding.</summary>
    /// <param name="inline">Inline content.</param>
    /// <param name="algorithm">Validated algorithm name.</param>
    /// <param name="destination">Digest output buffer.</param>
    /// <returns>The number of digest bytes written.</returns>
    private static int Compute(ReadOnlySpan<byte> inline, ReadOnlySpan<char> algorithm, Span<byte> destination)
    {
        if (algorithm.SequenceEqual("SHA-256"))
        {
            return SHA256.HashData(inline, destination);
        }

        var crc = algorithm.SequenceEqual("CRC32") ? ParquetGzip.Checksum(inline) : Crc32C(inline);
        BinaryPrimitives.WriteUInt32BigEndian(destination, crc);
        return sizeof(uint);
    }

    /// <summary>Validates exact lowercase hexadecimal digest syntax.</summary>
    /// <param name="digest">Digest text.</param>
    /// <param name="digits">Required number of digits.</param>
    /// <returns>Whether the digest conforms to the encoding.</returns>
    private static bool IsDigest(ReadOnlySpan<char> digest, int digits)
    {
        if (digest.Length != digits)
        {
            return false;
        }

        foreach (var character in digest)
        {
            if (character is not (>= '0' and <= '9') and not (>= 'a' and <= 'f'))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Computes a reflected CRC32C with initial and final complements.</summary>
    /// <param name="bytes">Complete referenced bytes.</param>
    /// <returns>The unsigned CRC32C value.</returns>
    private static uint Crc32C(ReadOnlySpan<byte> bytes)
    {
        var crc = uint.MaxValue;
        foreach (var value in bytes)
        {
            crc ^= value;
            for (var bit = 0; bit < CrcDigits; bit++)
            {
                crc = (crc >> 1) ^ ((crc & 1) == 0 ? 0 : CastagnoliPolynomial);
            }
        }

        return ~crc;
    }
}
