// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Rejects any read overlapping an unselected physical column chunk.</summary>
/// <param name="bytes">Parquet fixture.</param>
/// <param name="start">First forbidden byte.</param>
/// <param name="length">Forbidden byte count.</param>
internal sealed class ParquetDeniedChunkStream(byte[] bytes, long start, long length) : MemoryStream(bytes)
{
    /// <inheritdoc/>
    public override int Read(byte[] buffer, int offset, int count)
    {
        CheckRead(count);
        return base.Read(buffer, offset, count);
    }

    /// <inheritdoc/>
    public override int Read(Span<byte> buffer)
    {
        CheckRead(buffer.Length);
        return base.Read(buffer);
    }

    /// <inheritdoc/>
    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
    {
        CheckRead(count);
        return base.ReadAsync(buffer, offset, count, cancellationToken);
    }

    /// <inheritdoc/>
    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        CheckRead(buffer.Length);
        return base.ReadAsync(buffer, cancellationToken);
    }

    /// <inheritdoc/>
    public override int ReadByte()
    {
        CheckRead(1);
        return base.ReadByte();
    }

    /// <summary>Protects one named leaf in a two-column fixture.</summary>
    /// <param name="source">Fixture stream.</param>
    /// <param name="name">Leaf name.</param>
    /// <returns>Stream guarding its physical chunk.</returns>
    /// <exception cref="InvalidOperationException">Missing chunk.</exception>
    internal static async Task<ParquetDeniedChunkStream> CreateAsync(MemoryStream source, string name)
    {
        var metadata = await Parquet.ReadColumnMetadataAsync(source, default);
        foreach (var column in metadata)
        {
            if (column.Path[^1] == name && column.CompressedSize > 0)
            {
                return new(source.ToArray(), column.DictionaryPageOffset ?? column.DataPageOffset, column.CompressedSize);
            }
        }

        throw new InvalidOperationException("The expected column is absent.");
    }

    /// <summary>Checks the requested interval before accessing the underlying bytes.</summary>
    /// <param name="count">Requested byte count.</param>
    /// <exception cref="IOException">An excluded chunk would be read.</exception>
    private void CheckRead(int count)
    {
        if (count > 0 && Position < start + length && Position + count > start)
        {
            throw new IOException("An unselected sibling column chunk was read.");
        }
    }
}
