// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks histogram overflow boundary types.</summary>
public sealed class OtherBinTests
{
    /// <summary>Every supported scalar type produces its sentinel.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ScalarBoundaries()
    {
        object[] values = [(sbyte)1, (byte)1, (short)1, (ushort)1, 1, 1U, 1L, 1UL, (Int128)1, (UInt128)1, (Half)1, 1F, 1D, 1M, "x",
            new Blob([1]), DateTime.MinValue, DateTimeOffset.MinValue, DateOnly.MinValue, TimeOnly.MinValue, TimeSpan.Zero];
        foreach (var value in values)
        {
            var boundary = SqlOtherBin.For(value);
            await Assert.That(boundary.GetType()).IsEqualTo(value.GetType());
            await Assert.That((bool)SqlOtherBin.IsOther(boundary)).IsTrue();
            await Assert.That((bool)SqlOtherBin.IsOther(value)).IsFalse();
        }

        await GroupingAssertions.CheckAsync("SELECT is_histogram_other_bin(NULL), is_histogram_other_bin(2147483647), is_histogram_other_bin(3)", [[null, true, false]]);
        await Assert.That((bool)SqlOtherBin.IsOther(double.NaN)).IsFalse();
        await Assert.That((bool)SqlOtherBin.IsOther(double.NegativeInfinity)).IsFalse();
    }

    /// <summary>Lists, blobs and structs retain their SQL boundary shape.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task NestedBoundaries()
    {
        object[] values = [new byte[] { 1 }, new[] { 1 }, new List<object?> { 1 }, new SqlStructValue(new Dictionary<string, object?> { ["a"] = 1 })];
        foreach (var value in values)
        {
            await Assert.That((bool)SqlOtherBin.IsOther(value)).IsFalse();
            await Assert.That((bool)SqlOtherBin.IsOther(SqlOtherBin.For(value))).IsTrue();
        }

        await Assert.That(((SqlStructValue)SqlOtherBin.For(values[3])).ContainsKey("a")).IsTrue();
        await Assert.That(static () => SqlOtherBin.For(new())).Throws<FormatException>();
        await Assert.That((bool)SqlOtherBin.IsOther(true)).IsFalse();
        await Assert.That((bool)SqlOtherBin.IsOther(Guid.Empty)).IsFalse();
        await Assert.That((bool)SqlOtherBin.IsOther(default(Interval))).IsFalse();
    }
}
