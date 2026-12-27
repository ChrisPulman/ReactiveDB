#!/usr/bin/env dotnet
// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
#:include ReleaseProvenance.cs

#:include DirectoryCleanup.cs

using System.Buffers.Binary;
using System.IO.Compression;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using ReactiveDB.Verification;

const string manifest = "ReactiveDB.nuspec";

const string net10Library = "lib/net10.0/ReactiveDB.dll";

const string net11Library = "lib/net11.0/ReactiveDB.dll";

const string contentTypes = "[Content_Types].xml";

const string symbolEntry = "lib/net10.0/ReactiveDB.pdb";

// The overlay byte makes one image length unaligned, so signing must add zero padding.
var aligned = CreateImage();

byte[] unaligned = [.. CreateImage(), .. "!"u8];

var unsignedEntries = new Dictionary<string, byte[]>(StringComparer.Ordinal)
{
    [contentTypes] = "<Types />"u8.ToArray(),
    [manifest] = """
        <?xml version="1.0" encoding="utf-8"?>
        <package xmlns="http://schemas.microsoft.com/packaging/2013/05/nuspec.xsd"><metadata><id>ReactiveDB</id><version>1.2.3</version>
        <repository type="git" commit="0123456789abcdef0123456789abcdef01234567" /></metadata></package>
        """u8.ToArray(),
    [net10Library] = aligned,
    [net11Library] = unaligned,
};

var symbols = new Dictionary<string, byte[]>(StringComparer.Ordinal) { [symbolEntry] = "pdb"u8.ToArray() };

var root = Directory.CreateTempSubdirectory("ReactiveDB-provenance-");

try
{
    var unsignedPrefix = Path.Combine(root.FullName, "unsigned", "ReactiveDB.1.2.3");
    var signedPrefix = Path.Combine(root.FullName, "signed", "ReactiveDB.1.2.3");
    WritePackage($"{unsignedPrefix}.nupkg", unsignedEntries);
    WritePackage($"{unsignedPrefix}.snupkg", symbols);
    WritePackage($"{signedPrefix}.snupkg", symbols);

    Check(Signed(), rejected: false);

    var changedManifest = """
        <?xml version="1.0" encoding="utf-8"?>
        <package xmlns="http://schemas.microsoft.com/packaging/2013/05/nuspec.xsd"><metadata><id>ReactiveDB</id><version>1.2.3</version>
        <repository type="git" commit="1123456789abcdef0123456789abcdef01234567" /></metadata></package>
        """u8.ToArray();
    Check(Signed(manifest, changedManifest), rejected: true);
    Check(Signed(contentTypes, "<Types/>"u8.ToArray()), rejected: true);
    Check(Signed(net10Library, Sign(CreateImage())), rejected: true);
    Check(Signed(net10Library, aligned), rejected: true);
    Check(Signed(net10Library, Modify(Sign(aligned), aligned.Length - 1)), rejected: true);
    Check(Signed(net11Library, Modify(Sign(unaligned), unaligned.Length)), rejected: true);
    Check(Signed(net10Library, [.. Sign(aligned), .. "!"u8]), rejected: true);
    Check(Signed(net10Library, "MZ"u8.ToArray()), rejected: true);
    Check(Signed("lib/net10.0/Extra.dll", Sign(aligned)), rejected: true);
    Check(Without(Signed(), contentTypes), rejected: true);
    Check(Without(Signed(), ReleaseProvenance.SignatureEntry), rejected: true);

    WritePackage($"{signedPrefix}.snupkg", new(symbols) { [symbolEntry] = "PDB"u8.ToArray() });
    Check(Signed(), rejected: true);
    WritePackage($"{signedPrefix}.snupkg", symbols);

    WritePackage($"{unsignedPrefix}.nupkg", new(unsignedEntries) { [ReleaseProvenance.SignatureEntry] = "0"u8.ToArray() });
    Check(Signed(), rejected: true);

    void Check(Dictionary<string, byte[]> signedEntries, bool rejected)
    {
        WritePackage($"{signedPrefix}.nupkg", signedEntries);
        try
        {
            ReleaseProvenance.Verify(unsignedPrefix, signedPrefix);
        }
        catch (InvalidDataException) when (rejected)
        {
            return;
        }

        if (rejected)
        {
            throw new InvalidOperationException("Accepted a signed artifact that differs from the validated input.");
        }
    }
}
finally
{
    await ReactiveDB.Verification.DirectoryCleanup.DeleteAsync(root);
}

// Mirrors SafeSign: the package signature is added and every embedded image is re-added with an appended signature.
Dictionary<string, byte[]> Signed(string? name = null, byte[]? replacement = null)
{
    var entries = new Dictionary<string, byte[]>(StringComparer.Ordinal) { [ReleaseProvenance.SignatureEntry] = "0"u8.ToArray() };
    foreach (var (entry, content) in unsignedEntries)
    {
        entries[entry] = entry.EndsWith(".dll", StringComparison.Ordinal) ? Sign(content) : content;
    }

    if (name is not null)
    {
        entries[name] = replacement!;
    }

    return entries;
}

static Dictionary<string, byte[]> Without(Dictionary<string, byte[]> entries, string name)
{
    _ = entries.Remove(name);
    return entries;
}

// Writes entries in reverse order with different compression, as re-adding signed images reorders the archive.
static void WritePackage(string path, Dictionary<string, byte[]> entries)
{
    _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
    File.Delete(path);
    var ordered = new List<KeyValuePair<string, byte[]>>(entries);
    ordered.Reverse();
    using var archive = ZipFile.Open(path, ZipArchiveMode.Create);
    foreach (var (name, content) in ordered)
    {
        using var stream = archive.CreateEntry(name, CompressionLevel.SmallestSize).Open();
        stream.Write(content);
    }
}

static byte[] Modify(byte[] image, int index)
{
    var copy = image.AsSpan().ToArray();
    copy[index] ^= byte.MaxValue;
    return copy;
}

static byte[] CreateImage()
{
    var metadata = new MetadataBuilder();
    _ = metadata.AddModule(0, metadata.GetOrAddString("ReactiveDB.dll"), metadata.GetOrAddGuid(Guid.NewGuid()), default, default);
    _ = metadata.AddAssembly(metadata.GetOrAddString("ReactiveDB"), new(1, 0), default, default, default, AssemblyHashAlgorithm.Sha1);
    var image = new BlobBuilder();
    _ = new ManagedPEBuilder(PEHeaderBuilder.CreateLibraryHeader(), new MetadataRootBuilder(metadata), new BlobBuilder()).Serialize(image);
    return image.ToArray();
}

// Independent PE layout arithmetic: e_lfanew, then the 4-byte signature and 20-byte COFF header precede the optional header.
static byte[] Sign(byte[] image)
{
    const int lfanewOffset = 0x3C;
    const int optionalHeaderOffset = 24;
    const int checksumOffset = 64;
    const int pe32Entry = 128;
    const int pe32PlusEntry = 144;
    const ushort pe32Plus = 0x20B;
    const int alignmentMask = 7;
    const int tableSize = 16;
    const uint revisionAndType = 0x0002_0200;
    const uint checksum = 0x1234_5678;
    var header = BinaryPrimitives.ReadInt32LittleEndian(image.AsSpan(lfanewOffset)) + optionalHeaderOffset;
    var entry = header + (BinaryPrimitives.ReadUInt16LittleEndian(image.AsSpan(header)) == pe32Plus ? pe32PlusEntry : pe32Entry);
    var offset = (image.Length + alignmentMask) & ~alignmentMask;
    var signed = new byte[offset + tableSize];
    image.CopyTo(signed, 0);
    BinaryPrimitives.WriteUInt32LittleEndian(signed.AsSpan(header + checksumOffset), checksum);
    BinaryPrimitives.WriteInt32LittleEndian(signed.AsSpan(entry), offset);
    BinaryPrimitives.WriteInt32LittleEndian(signed.AsSpan(entry + sizeof(int)), tableSize);
    BinaryPrimitives.WriteInt32LittleEndian(signed.AsSpan(offset), tableSize);
    BinaryPrimitives.WriteUInt32LittleEndian(signed.AsSpan(offset + sizeof(int)), revisionAndType);
    return signed;
}
