// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Size bounds of the Parquet writer. The defaults keep every file inside the fixed limits of the reader.</summary>
internal sealed record ParquetWriteLimits
{
    /// <summary>Gets the bounds of every public writer.</summary>
    internal static ParquetWriteLimits Default { get; } = new();

    /// <summary>Gets the estimated page size after which the next row starts a new page.</summary>
    internal int PageTarget { get; init; } = 8_388_608;

    /// <summary>Gets the estimated page size after which a long row continues on a new page. It is also the largest dictionary.</summary>
    /// <remarks>It is half of the page limit, so level data and incompressible values cannot push such a page over that limit.</remarks>
    internal int PageSplit { get; init; } = 33_554_432;

    /// <summary>Gets the largest page that the reader accepts, both stored and decompressed.</summary>
    internal int Page { get; init; } = 67_108_864;

    /// <summary>Gets the buffered size after which a row group ends. Each level entry counts, so it also bounds the number of values.</summary>
    internal int Group { get; init; } = 67_108_864;

    /// <summary>Gets the largest stored column chunk that the reader accepts.</summary>
    internal int Chunk { get; init; } = 268_435_456;

    /// <summary>Gets the largest number of values in a column chunk that the reader accepts.</summary>
    internal int Values { get; init; } = 16_777_216;

    /// <summary>Gets the largest footer that the reader accepts.</summary>
    internal int Footer { get; init; } = 67_108_864;

    /// <summary>Gets the largest number of row groups that the reader accepts.</summary>
    internal int Groups { get; init; } = 1_048_576;
}
