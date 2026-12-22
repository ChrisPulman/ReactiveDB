// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks bracket slicing in Unicode scalar coordinates.</summary>
public sealed class BracketSliceUnicodeTests
{
    /// <summary>Six scalars including two supplementary characters and a combining mark.</summary>
    private const string Text = "A😀e\u0301𝄞Z";

    /// <summary>All scalars in reverse order.</summary>
    private const string Reverse = "Z𝄞\u0301e😀A";

    /// <summary>Empty scalar sequence.</summary>
    private const string Empty = "";

    /// <summary>First scalar.</summary>
    private const string First = "A";

    /// <summary>Last scalar.</summary>
    private const string Last = "Z";

    /// <summary>Supplementary scalar at the second position.</summary>
    private const string Face = "😀";

    /// <summary>Checks inclusive bounds, strides, omitted bounds and extreme indices.</summary>
    /// <param name="begin">Optional one-based start.</param>
    /// <param name="end">Optional one-based inclusive end.</param>
    /// <param name="step">Signed stride.</param>
    /// <param name="expected">Expected scalar sequence.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(null, null, 1L, Text)]
    [Arguments(-5L, -2L, 1L, "😀e\u0301𝄞")]
    [Arguments(2L, 5L, 2L, "😀\u0301")]
    [Arguments(null, null, -1L, Reverse)]
    [Arguments(5L, 2L, -2L, "𝄞e")]
    [Arguments(long.MinValue, long.MaxValue, 1L, Text)]
    [Arguments(long.MaxValue, long.MinValue, -1L, Reverse)]
    [Arguments(1L, 6L, long.MaxValue, First)]
    [Arguments(6L, 1L, long.MinValue, Last)]
    [Arguments(long.MaxValue, long.MaxValue, 1L, Empty)]
    [Arguments(long.MinValue, long.MinValue, -1L, Empty)]
    [Arguments(3L, 2L, 1L, Empty)]
    [Arguments(2L, 3L, -1L, Empty)]
    [Arguments(0L, 0L, 1L, Empty)]
    public async Task Slice_UsesScalarCoordinates(long? begin, long? end, long step, string expected) =>
        await Assert.That(SqlTextSlice.Slice(Text, begin, end, step)).IsEqualTo(expected);

    /// <summary>Extracts one scalar with positive or negative indices and rejects out-of-range positions.</summary>
    /// <param name="index">One-based or negative index.</param>
    /// <param name="expected">Selected scalar or null.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(1L, First)]
    [Arguments(2L, Face)]
    [Arguments(3L, "e")]
    [Arguments(4L, "\u0301")]
    [Arguments(5L, "𝄞")]
    [Arguments(6L, Last)]
    [Arguments(-1L, Last)]
    [Arguments(-5L, Face)]
    [Arguments(0L, null)]
    [Arguments(7L, null)]
    [Arguments(-7L, null)]
    [Arguments(long.MinValue, null)]
    [Arguments(long.MaxValue, null)]
    public async Task Extract_ReturnsOneScalarOrNull(long index, string? expected) =>
        await Assert.That(SqlTextSlice.Extract(Text, index)).IsEqualTo(expected);

    /// <summary>Empty input yields an empty slice and no indexed scalar.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptyInput_HasNoScalars()
    {
        await Assert.That(SqlTextSlice.Slice(string.Empty, null, null, 1L)).IsEqualTo(string.Empty);
        await Assert.That(SqlTextSlice.Slice(string.Empty, null, null, -1L)).IsEqualTo(string.Empty);
        await Assert.That(SqlTextSlice.Extract(string.Empty, 1L)).IsNull();
        await Assert.That(SqlTextSlice.Extract(string.Empty, -1L)).IsNull();
    }

    /// <summary>Rejects a zero stride.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Slice_ZeroStride_Throws() =>
        await Assert.That(static () => SqlTextSlice.Slice(Text, null, null, 0L)).Throws<FormatException>();
}
