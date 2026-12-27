// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;

namespace ReactiveDB.Tests;

/// <summary>Bounds encrypted-region reads before allocating or returning their bytes.</summary>
public sealed class ParquetEncryptedRegionValidationTests
{
    /// <summary>Parquet column-chunk allocation ceiling.</summary>
    private const long MaximumChunkBytes = 268_435_456;

    /// <summary>First byte after file magic.</summary>
    private const int DataStart = sizeof(int);

    /// <summary>Reads an in-bounds region and leaves the caller's stream open.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ReadsBoundedRegion()
    {
        await using var input = new MemoryStream([0, 0, 0, 0, 1]);
        var bytes = await Parquet.ReadEncryptedRegionAsync(input, DataStart, 1, input.Length, CancellationToken.None);
        await Assert.That(bytes.Length).IsEqualTo(1);
        await Assert.That(bytes[0]).IsEqualTo((byte)1);
        await Assert.That(input.CanRead).IsTrue();
    }

    /// <summary>Rejects invalid bounds before allocating a region.</summary>
    /// <param name="start">Requested offset.</param>
    /// <param name="size">Requested byte count.</param>
    /// <param name="end">Exclusive end of the data region.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(3L, 1L, 5L)]
    [Arguments(4L, -1L, 5L)]
    [Arguments(4L, MaximumChunkBytes + 1, 5L)]
    [Arguments(6L, 0L, 5L)]
    [Arguments(4L, 2L, 5L)]
    public async Task RejectsInvalidBounds(long start, long size, long end)
    {
        await using var input = new MemoryStream([0, 0, 0, 0, 1]);
        await Assert.That(async () => await Parquet.ReadEncryptedRegionAsync(input, start, size, end, CancellationToken.None)).Throws<CryptographicException>();
        await Assert.That(input.Position).IsEqualTo(0L);
    }
}
