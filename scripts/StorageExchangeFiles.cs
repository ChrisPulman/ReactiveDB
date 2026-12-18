// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ReactiveDB.Verification;

/// <summary>Independently decodes checkpoint and journal framing.</summary>
internal static class StorageExchangeFiles
{
    /// <summary>Physical page size.</summary>
    private const int PageSize = 4096;

    /// <summary>Page framing size.</summary>
    private const int HeaderSize = 32;

    /// <summary>Bytes covered by each page digest.</summary>
    private const int SignedSize = PageSize - SHA256.HashSizeInBytes;

    /// <summary>Maximum payload bytes per page.</summary>
    private const int Capacity = SignedSize - HeaderSize;

    /// <summary>Page format version field.</summary>
    private const int VersionOffset = 8;

    /// <summary>Page ordinal field.</summary>
    private const int IndexOffset = 12;

    /// <summary>Page count field.</summary>
    private const int CountOffset = 16;

    /// <summary>Declared payload length field.</summary>
    private const int TotalOffset = 20;

    /// <summary>Chunk length field.</summary>
    private const int LengthOffset = 28;

    /// <summary>Gets the page magic.</summary>
    private static ReadOnlySpan<byte> PageMagic => "RDBPAGE1"u8;

    /// <summary>Checks format magic, digests and the checkpoint-to-journal commit chain directly from the files.</summary>
    /// <param name="path">Checkpoint path.</param>
    /// <param name="paged">Whether RDBPAGE1 framing is expected.</param>
    /// <param name="checkpointVersion">Version reported after checkpoint publication.</param>
    /// <param name="finalVersion">Version reported after the last commit.</param>
    /// <returns>Description of the verified identity chain.</returns>
    /// <exception cref="InvalidDataException">Invalid framing, digest or commit chain.</exception>
    internal static async Task<string> InspectAsync(string path, bool paged, long checkpointVersion, long finalVersion)
    {
        var bytes = await File.ReadAllBytesAsync(path);
        if (bytes.AsSpan().StartsWith(PageMagic) != paged)
        {
            throw new InvalidDataException($"Expected a {(paged ? "RDBPAGE1" : "legacy")} checkpoint.");
        }

        using var document = JsonDocument.Parse(ReadDigested(paged ? ReadPages(bytes) : bytes));
        var checkpoint = document.RootElement;
        if (!checkpoint[0].ValueEquals("ReactiveDB/Checkpoint2") || checkpoint[1].GetInt64() != checkpointVersion)
        {
            throw new InvalidDataException("Unexpected checkpoint format tag or version.");
        }

        var first = checkpoint[2].GetGuid();
        var segments = Directory.GetFiles($"{path}.wal");
        Array.Sort(segments, StringComparer.Ordinal);
        if (segments.Length == 0 || segments.Length != finalVersion - checkpointVersion)
        {
            throw new InvalidDataException("Expected contiguous committed journal segments after the checkpoint.");
        }

        var last = first;
        for (var index = 0; index < segments.Length; index++)
        {
            last = await CheckSegmentAsync(segments[index], checkpointVersion + index + 1, last);
        }

        var magic = paged ? "RDBPAGE1 v1" : "legacy digest-prefixed";
        return $"{magic} Checkpoint2 v{checkpointVersion} {first} + {segments.Length} WAL1 segments to v{finalVersion} {last}";
    }

    /// <summary>Hashes every file below a directory into one ordered description.</summary>
    /// <param name="directory">Directory to hash.</param>
    /// <returns>Relative paths and SHA-256 values.</returns>
    internal static async Task<string> HashTreeAsync(string directory)
    {
        var files = Directory.GetFiles(directory, "*", SearchOption.AllDirectories);
        Array.Sort(files, StringComparer.Ordinal);
        var text = new StringBuilder();
        foreach (var file in files)
        {
            _ = text.Append(Path.GetRelativePath(directory, file)).Append('=').AppendLine(Convert.ToHexString(await HashFileAsync(file)));
        }

        return text.ToString();
    }

    /// <summary>Hashes one file.</summary>
    /// <param name="path">File path.</param>
    /// <returns>SHA-256 digest.</returns>
    internal static async Task<byte[]> HashFileAsync(string path)
    {
        await using var stream = File.OpenRead(path);
        return await SHA256.HashDataAsync(stream);
    }

    /// <summary>Checks one journal segment against its predecessor.</summary>
    /// <param name="path">Segment path.</param>
    /// <param name="version">Expected commit version.</param>
    /// <param name="parent">Expected parent commit identity.</param>
    /// <returns>The segment commit identity.</returns>
    /// <exception cref="InvalidDataException">Invalid framing, digest or commit chain.</exception>
    private static async Task<Guid> CheckSegmentAsync(string path, long version, Guid parent)
    {
        if (!string.Equals(Path.GetFileName(path), $"{version:D20}.wal", StringComparison.Ordinal))
        {
            throw new InvalidDataException("Unexpected journal segment name.");
        }

        using var journal = JsonDocument.Parse(ReadDigested(await File.ReadAllBytesAsync(path)));
        var entry = journal.RootElement;
        if (!entry[0].ValueEquals("ReactiveDB/WAL1") || entry[1].GetInt64() != version || entry[2].GetGuid() != parent || entry[3].GetGuid() == parent)
        {
            throw new InvalidDataException("Journal segment does not continue the committed chain.");
        }

        return entry[3].GetGuid();
    }

    /// <summary>Validates every page and reconstructs the digest-prefixed payload.</summary>
    /// <param name="bytes">Checkpoint bytes.</param>
    /// <returns>Reconstructed payload.</returns>
    /// <exception cref="InvalidDataException">Invalid framing, digest or commit chain.</exception>
    private static byte[] ReadPages(byte[] bytes)
    {
        if (bytes.Length == 0 || bytes.Length % PageSize != 0)
        {
            throw new InvalidDataException("Truncated checkpoint page.");
        }

        var count = bytes.Length / PageSize;
        var total = BinaryPrimitives.ReadInt64LittleEndian(bytes.AsSpan(TotalOffset));
        using var payload = new MemoryStream();
        for (var index = 0; index < count; index++)
        {
            var page = bytes.AsSpan(index * PageSize, PageSize);
            ValidatePage(page, index, count, total);
            payload.Write(page.Slice(HeaderSize, BinaryPrimitives.ReadInt32LittleEndian(page[LengthOffset..])));
        }

        return payload.Length == total ? payload.ToArray() : throw new InvalidDataException("Checkpoint payload length differs from its declaration.");
    }

    /// <summary>Checks page framing and its digest.</summary>
    /// <param name="page">One page.</param>
    /// <param name="index">Expected ordinal.</param>
    /// <param name="count">Physical page count.</param>
    /// <param name="total">Declared payload length.</param>
    /// <exception cref="InvalidDataException">Invalid framing, digest or commit chain.</exception>
    private static void ValidatePage(ReadOnlySpan<byte> page, int index, int count, long total)
    {
        var framed = page.StartsWith(PageMagic) && BinaryPrimitives.ReadInt32LittleEndian(page[VersionOffset..]) == 1
            && BinaryPrimitives.ReadInt32LittleEndian(page[IndexOffset..]) == index && BinaryPrimitives.ReadInt32LittleEndian(page[CountOffset..]) == count
            && BinaryPrimitives.ReadInt64LittleEndian(page[TotalOffset..]) == total;
        var length = BinaryPrimitives.ReadInt32LittleEndian(page[LengthOffset..]);
        if (!framed || length is <= 0 or > Capacity || !SHA256.HashData(page[..SignedSize]).AsSpan().SequenceEqual(page[SignedSize..]))
        {
            throw new InvalidDataException("Invalid checkpoint page framing or digest.");
        }
    }

    /// <summary>Returns the JSON body after checking its leading SHA-256 digest.</summary>
    /// <param name="framed">Digest followed by JSON.</param>
    /// <returns>JSON bytes.</returns>
    /// <exception cref="InvalidDataException">Invalid framing, digest or commit chain.</exception>
    private static byte[] ReadDigested(byte[] framed)
    {
        const int size = SHA256.HashSizeInBytes;
        if (framed.Length <= size || !SHA256.HashData(framed.AsSpan(size)).AsSpan().SequenceEqual(framed.AsSpan(0, size)))
        {
            throw new InvalidDataException("Invalid payload digest.");
        }

        return framed[size..];
    }
}
