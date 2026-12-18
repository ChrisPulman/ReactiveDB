// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Inspects file Bloom filters without decoding data pages.</summary>
public static partial class Parquet
{
    /// <summary>Column metadata field containing the filter offset.</summary>
    private const int BloomOffsetField = 14;

    /// <summary>Column metadata field containing the serialized filter length.</summary>
    private const int BloomLengthField = 15;

    /// <summary>Maximum accepted compact header size.</summary>
    private const int BloomHeaderLimit = 1024;

    /// <summary>Maximum accepted bitset size.</summary>
    private const int BloomBitsetLimit = 134_217_728;

    /// <summary>Split block size.</summary>
    private const int BloomBlockBytes = 32;

    /// <summary>Inspects matching column filters in every row group, retaining null for absent filters.</summary>
    /// <param name="source">Readable seekable stream, left open.</param>
    /// <param name="schemaPath">Exact ordered path components.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>One owned filter per matching column chunk; null means no filter.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException">The stream or path is invalid.</exception>
    /// <exception cref="FormatException">Filter metadata or bytes are malformed or unsupported.</exception>
    public static async Task<IReadOnlyList<ParquetBloomFilter?>> ReadBloomFiltersAsync(Stream source, IReadOnlyList<string> schemaPath, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(schemaPath);
        if (!source.CanRead || !source.CanSeek || schemaPath.Count == 0)
        {
            throw new ArgumentException("A readable seekable stream and nonempty schema path are required.");
        }

        foreach (var component in schemaPath)
        {
            ArgumentException.ThrowIfNullOrEmpty(component);
        }

        var (metadata, footerStart) = await ReadFooterAsync(source, cancellationToken).ConfigureAwait(false);
        var results = new List<ParquetBloomFilter?>();
        foreach (var group in ReadList(metadata, ReadValue4))
        {
            cancellationToken.ThrowIfCancellationRequested();
            foreach (var column in ReadList(ReadStruct(group), 1))
            {
                var chunk = ReadStruct(column);
                var detail = ReadStruct(chunk.GetValueOrDefault(ReadValue3));
                if (BloomPathMatches(ReadList(detail, ReadValue3), schemaPath))
                {
                    results.Add(await ReadOptionalBloomAsync(source, chunk, detail, footerStart, cancellationToken).ConfigureAwait(false));
                }
            }
        }

        return results.AsReadOnly();
    }

    /// <summary>Probes matching filters, returning null when a filter is absent.</summary>
    /// <param name="source">Readable seekable caller stream.</param>
    /// <param name="schemaPath">Exact schema path components.</param>
    /// <param name="physicalValue">Raw physical value bytes, excluding length prefixes.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Null for absent filters, false for exclusion, true for possible membership.</returns>
    /// <exception cref="ArgumentNullException">Physical value is null.</exception>
    public static async Task<IReadOnlyList<bool?>> ProbeBloomFiltersAsync(Stream source, IReadOnlyList<string> schemaPath, byte[] physicalValue, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(physicalValue);
        var filters = await ReadBloomFiltersAsync(source, schemaPath, cancellationToken).ConfigureAwait(false);
        var results = new bool?[filters.Count];
        for (var index = 0; index < filters.Count; index++)
        {
            results[index] = filters[index]?.MightContain(physicalValue);
        }

        return Array.AsReadOnly(results);
    }

    /// <summary>Matches exact ordered schema components.</summary>
    /// <param name="path">Wire path.</param>
    /// <param name="expected">Requested path.</param>
    /// <returns>Whether paths match.</returns>
    private static bool BloomPathMatches(List<object> path, IReadOnlyList<string> expected)
    {
        if (path.Count != expected.Count)
        {
            return false;
        }

        for (var index = 0; index < path.Count; index++)
        {
            if (!string.Equals(ReadTextValue(path[index]), expected[index], StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Reads an optional local column filter.</summary>
    /// <param name="source">Caller stream.</param>
    /// <param name="chunk">Column chunk.</param>
    /// <param name="detail">Column metadata.</param>
    /// <param name="footerStart">Footer boundary.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Owned filter or null.</returns>
    /// <exception cref="FormatException">Invalid column metadata.</exception>
    private static async Task<ParquetBloomFilter?> ReadOptionalBloomAsync(
        Stream source,
        Dictionary<int, object> chunk,
        Dictionary<int, object> detail,
        long footerStart,
        CancellationToken cancellationToken)
    {
        if (chunk.ContainsKey(1))
        {
            throw new FormatException("External column files are unsupported.");
        }

        if (detail.ContainsKey(BloomOffsetField))
        {
            return await ReadBloomFilterAsync(source, detail, footerStart, cancellationToken).ConfigureAwait(false);
        }

        if (detail.ContainsKey(BloomLengthField))
        {
            throw new FormatException("Bloom length has no offset.");
        }

        return null;
    }

    /// <summary>Validates supported header unions and bitset bounds.</summary>
    /// <param name="header">Decoded header.</param>
    /// <param name="available">Available bitset bytes.</param>
    /// <returns>Bitset size.</returns>
    /// <exception cref="FormatException">Unsupported or invalid header.</exception>
    private static int BloomBitsetSize(Dictionary<int, object> header, long available)
    {
        var size = ReadNumber(header, 1);
        if (size is <= 0 or > BloomBitsetLimit || size % BloomBlockBytes != 0 || size > available)
        {
            throw new FormatException("Invalid Bloom filter bitset size.");
        }

        for (var field = ReadValue2; field <= ReadValue4; field++)
        {
            var union = ReadStruct(header.GetValueOrDefault(field));
            if (union.Count != 1 || ReadStruct(union.GetValueOrDefault(1)).Count != 0)
            {
                throw new FormatException("Unsupported Bloom filter header.");
            }
        }

        return (int)size;
    }

    /// <summary>Reads one bounded serialized filter.</summary>
    /// <param name="source">Caller stream.</param>
    /// <param name="detail">Column metadata.</param>
    /// <param name="footerStart">First footer byte.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Owned filter.</returns>
    /// <exception cref="FormatException">Invalid header or bounds.</exception>
    private static async Task<ParquetBloomFilter> ReadBloomFilterAsync(Stream source, Dictionary<int, object> detail, long footerStart, CancellationToken cancellationToken)
    {
        var start = ReadNumber(detail, BloomOffsetField);
        var available = footerStart - start;
        var declared = detail.ContainsKey(BloomLengthField) ? ReadNumber(detail, BloomLengthField) : available;
        if (start < ReadValue4 || start >= footerStart || declared <= 0 || declared > available)
        {
            throw new FormatException("Invalid Bloom filter bounds.");
        }

        source.Position = start;
        var prefix = new byte[(int)Math.Min(declared, BloomHeaderLimit)];
        await source.ReadExactlyAsync(prefix, cancellationToken).ConfigureAwait(false);
        var cursor = 0;
        var header = ParquetCompact.Read(prefix, ref cursor);
        var size = BloomBitsetSize(header, declared - cursor);

        if (detail.ContainsKey(BloomLengthField) && cursor + size != declared)
        {
            throw new FormatException("Bloom filter length mismatch.");
        }

        var bytes = new byte[size];
        source.Position = start + cursor;
        await source.ReadExactlyAsync(bytes, cancellationToken).ConfigureAwait(false);
        return ParquetBloomFilter.FromBytes(bytes);
    }
}
