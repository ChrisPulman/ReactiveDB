// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;

namespace ReactiveDB.Verification;

/// <summary>Binds signed release artifacts to the unsigned artifacts validated before signing.</summary>
internal static class ReleaseProvenance
{
    /// <summary>The package signature entry that signing adds.</summary>
    internal const string SignatureEntry = ".signature.p7s";

    /// <summary>The file alignment of the Authenticode certificate table.</summary>
    private const int CertificateAlignment = 8;

    /// <summary>The checksum offset from the optional header.</summary>
    private const int ChecksumOffset = 64;

    /// <summary>The checksum size.</summary>
    private const int ChecksumSize = 4;

    /// <summary>The PE32 certificate directory entry offset from the optional header.</summary>
    private const int CertificateEntryOffset32 = 128;

    /// <summary>The PE32+ certificate directory entry offset from the optional header.</summary>
    private const int CertificateEntryOffset64 = 144;

    /// <summary>The certificate directory entry size.</summary>
    private const int CertificateEntrySize = 8;

    /// <summary>
    /// Checks that the signed symbol package is unchanged and that the signed package only adds a package signature
    /// and Authenticode signatures appended to the validated PE images.
    /// </summary>
    /// <param name="unsignedPrefix">The validated package path without the <c>.nupkg</c> or <c>.snupkg</c> extension.</param>
    /// <param name="signedPrefix">The signed package path without the <c>.nupkg</c> or <c>.snupkg</c> extension.</param>
    /// <exception cref="InvalidDataException">The signed artifacts differ from the validated artifacts.</exception>
    internal static void Verify(string unsignedPrefix, string signedPrefix)
    {
        if (!CryptographicOperations.FixedTimeEquals(File.ReadAllBytes($"{unsignedPrefix}.snupkg"), File.ReadAllBytes($"{signedPrefix}.snupkg")))
        {
            throw new InvalidDataException("The symbol package changed after release validation.");
        }

        var expected = ReadEntries($"{unsignedPrefix}.nupkg");
        var actual = ReadEntries($"{signedPrefix}.nupkg");
        if (expected.ContainsKey(SignatureEntry) || !actual.Remove(SignatureEntry))
        {
            throw new InvalidDataException("Only the signed package may contain a package signature.");
        }

        if (expected.Count != actual.Count)
        {
            throw new InvalidDataException("Package entries were added or removed after release validation.");
        }

        foreach (var (name, original) in expected)
        {
            if (!actual.TryGetValue(name, out var signed)
                || !(IsImage(name) ? IsSignedImageOf(original, signed) : CryptographicOperations.FixedTimeEquals(original, signed)))
            {
                throw new InvalidDataException($"Package entry '{name}' changed after release validation.");
            }
        }
    }

    /// <summary>
    /// Checks that a signed image only changes the checksum and certificate entry, then appends zero padding to
    /// 8 bytes and one certificate table that ends the file.
    /// </summary>
    /// <param name="original">The validated unsigned image.</param>
    /// <param name="signed">The signed image.</param>
    /// <returns>Whether the signed image is the validated image plus an Authenticode signature.</returns>
    internal static bool IsSignedImageOf(byte[] original, byte[] signed)
    {
        int checksum;
        int entry;
        DirectoryEntry table;
        try
        {
            using var reader = new PEReader(new MemoryStream(signed, writable: false));
            var headers = reader.PEHeaders;
            checksum = headers.PEHeaderStartOffset + ChecksumOffset;
            entry = headers.PEHeaderStartOffset
                + (headers.PEHeader!.Magic == PEMagic.PE32Plus ? CertificateEntryOffset64 : CertificateEntryOffset32);
            table = headers.PEHeader.CertificateTableDirectory;
        }
        catch (BadImageFormatException)
        {
            return false;
        }

        var aligned = (original.Length + CertificateAlignment - 1) & ~(CertificateAlignment - 1);
        var source = original.AsSpan();
        var target = signed.AsSpan();
        return table.Size > 0 && table.RelativeVirtualAddress == aligned && (long)aligned + table.Size == signed.Length
            && original.Length >= entry + CertificateEntrySize
            && !source.Slice(entry, CertificateEntrySize).ContainsAnyExcept((byte)0)
            && !target[original.Length..aligned].ContainsAnyExcept((byte)0)
            && source[..checksum].SequenceEqual(target[..checksum])
            && source[(checksum + ChecksumSize)..entry].SequenceEqual(target[(checksum + ChecksumSize)..entry])
            && source[(entry + CertificateEntrySize)..].SequenceEqual(target[(entry + CertificateEntrySize)..original.Length]);
    }

    /// <summary>Reads every package entry by its full name.</summary>
    /// <param name="path">The package path.</param>
    /// <returns>The uncompressed entry contents.</returns>
    /// <exception cref="InvalidDataException">The package contains duplicate entry names.</exception>
    private static Dictionary<string, byte[]> ReadEntries(string path)
    {
        using var archive = ZipFile.OpenRead(path);
        var entries = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var entry in archive.Entries)
        {
            using var source = entry.Open();
            using var content = new MemoryStream();
            source.CopyTo(content);
            if (!entries.TryAdd(entry.FullName, content.ToArray()))
            {
                throw new InvalidDataException($"Duplicate package entry '{entry.FullName}' in {Path.GetFileName(path)}.");
            }
        }

        return entries;
    }

    /// <summary>Decides from the entry name whether signing may add an Authenticode signature.</summary>
    /// <param name="name">The entry name.</param>
    /// <returns>True for <c>.dll</c> and <c>.exe</c> entries.</returns>
    private static bool IsImage(string name) =>
        name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);
}
