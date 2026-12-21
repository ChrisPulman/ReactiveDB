// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB.Tests;

/// <summary>Validation of 64-bit variable-width Arrow buffers.</summary>
public sealed class ArrowWideOffsetTests
{
    /// <summary>Arrow type union tag for large UTF-8 strings.</summary>
    private const byte LargeUtf8 = 20;

    /// <summary>Length in bytes of the invalid UTF-8 sequence.</summary>
    private const long InvalidUtf8Length = 2;

    /// <summary>Rejects negative, reversed, overflowing, and out-of-range offsets.</summary>
    /// <param name="kind">The Arrow type union tag.</param>
    /// <param name="start">The first offset.</param>
    /// <param name="end">The final offset.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments((byte)19, -1L, 0L)]
    [Arguments((byte)19, 0L, -1L)]
    [Arguments((byte)19, 1L, 0L)]
    [Arguments((byte)19, 0L, 2L)]
    [Arguments((byte)19, 0L, 2_147_483_648L)]
    [Arguments((byte)19, 0L, long.MaxValue)]
    [Arguments((byte)20, -1L, 0L)]
    [Arguments((byte)20, 0L, -1L)]
    [Arguments((byte)20, 1L, 0L)]
    [Arguments((byte)20, 0L, 2L)]
    [Arguments((byte)20, 0L, 2_147_483_648L)]
    [Arguments((byte)20, 0L, long.MaxValue)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task InvalidOffsetsAreRejected(byte kind, long start, long end) =>
        AssertRejectedAsync(ArrowWideFixture.Stream(kind, 1, [0x61], [start, end]));

    /// <summary>Rejects an offsets buffer lacking the final 64-bit offset.</summary>
    /// <param name="kind">The Arrow type union tag.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments((byte)19)]
    [Arguments((byte)20)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task TruncatedOffsetsAreRejected(byte kind) =>
        AssertRejectedAsync(ArrowWideFixture.Stream(kind, 1, [0x61], [0]));

    /// <summary>Rejects malformed UTF-8 in a large string value.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task InvalidLargeUtf8IsRejected() =>
        AssertRejectedAsync(ArrowWideFixture.Stream(LargeUtf8, 1, [0xC3, 0x28], [0, InvalidUtf8Length]));

    /// <summary>Asserts that decoding a malformed stream fails.</summary>
    /// <param name="bytes">The encoded Arrow stream.</param>
    /// <returns>A task representing the asynchronous assertion.</returns>
    private static async Task AssertRejectedAsync(byte[] bytes)
    {
        await using var input = new MemoryStream(bytes);
        _ = await Assert.That(() => ArrowIpcTests.ReadAllAsync(input, CancellationToken.None)).Throws<FormatException>();
    }
}
