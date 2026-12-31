// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Numerics;
using System.Security.Cryptography;
using TUnit.Assertions;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace ReactiveDB.Paged.Tests;

/// <summary>Exercises column page validation and scans.</summary>
public class ColumnPageTests
{
    /// <summary>Fixture value for MaximumColumns.</summary>
    private const int MaximumColumns = 64;

    /// <summary>Fixture value for InvalidColumnCount.</summary>
    private const int InvalidColumnCount = 65;

    /// <summary>Fixture value for ShortScanLength.</summary>
    private const int ShortScanLength = 255;

    /// <summary>Fixture value for VersionFieldOffset.</summary>
    private const int VersionFieldOffset = 4;

    /// <summary>Fixture value for ScanLength.</summary>
    private const int ScanLength = 257;

    /// <summary>Fixture value for ExpectedPageSize.</summary>
    private const int ExpectedPageSize = 16_384;

    /// <summary>Fixture value for ReservedOffset.</summary>
    private const int ReservedOffset = 40;

    /// <summary>Fixture value for VectorTailLength.</summary>
    private const int VectorTailLength = 17;

    /// <summary>Fixture value for OtherPhysicalPage.</summary>
    private const int OtherPhysicalPage = 43;

    /// <summary>Fixture value for LastColumn.</summary>
    private const int LastColumn = 63;

    /// <summary>Fixture value for ScanStride.</summary>
    private const int ScanStride = 31;

    /// <summary>Fixture value for MinimumOffset.</summary>
    private const int MinimumOffset = 24;

    /// <summary>Fixture value for ChecksumSize.</summary>
    private const int ChecksumSize = 32;

    /// <summary>Fixture value for NegativeSampleMagnitude.</summary>
    private const int NegativeSampleMagnitude = 7;

    /// <summary>Fixture value for TruncatedPageSize.</summary>
    private const int TruncatedPageSize = 100;

    /// <summary>Fixture value for PositiveThreshold.</summary>
    private const int PositiveThreshold = 25;

    /// <summary>Fixture value for ThreeRows.</summary>
    private const int ThreeRows = 3;

    /// <summary>Fixture value for PageNumberOffset.</summary>
    private const int PageNumberOffset = 16;

    /// <summary>Fixture value for RowCountOffset.</summary>
    private const int RowCountOffset = 12;

    /// <summary>Fixture value for LongSize.</summary>
    private const int LongSize = 8;

    /// <summary>Fixture value for SecondKey.</summary>
    private const int SecondKey = 2;

    /// <summary>Fixture value for ScanMagnitude.</summary>
    private const int ScanMagnitude = 4000;

    /// <summary>Fixture value for PhysicalPage.</summary>
    private const int PhysicalPage = 42;

    /// <summary>Checks RoundTripPreservesSignedColumnValuesAndPhysicalPageNumber.</summary>
    /// <returns>The asynchronous test completion.</returns>
    [Test]
    public async Task RoundTripPreservesSignedColumnValuesAndPhysicalPageNumber()
    {
        long[][] rows = [[long.MinValue, long.MaxValue], [-1, -NegativeSampleMagnitude], [long.MaxValue, long.MinValue]];
        var page = ColumnPage.Encode(PhysicalPage, SecondKey, rows);
        await Assert.That(page.Length).IsEqualTo(ExpectedPageSize);
        await Assert.That(ColumnPage.Validate(page, PhysicalPage, SecondKey)).IsEqualTo(ThreeRows);
        await Assert.That(ColumnPage.Values(page, 0).ToArray()).IsEquivalentTo(GetColumn(rows, 0));
        await Assert.That(ColumnPage.Values(page, 1).ToArray()).IsEquivalentTo(GetColumn(rows, 1));
        await Assert.That(BinaryPrimitives.ReadInt64LittleEndian(page.AsSpan(ColumnPage.HeaderSize))).IsEqualTo(long.MinValue);
        await Assert.That(RejectsInvalidData(() => ColumnPage.Validate(page, OtherPhysicalPage, SecondKey))).IsTrue();
        await Assert.That(RejectsInvalidData(() => ColumnPage.Validate(page, PhysicalPage, 1))).IsTrue();
    }

    /// <summary>Checks FullPageFitsAtMaximumColumnCount.</summary>
    /// <returns>The asynchronous test completion.</returns>
    [Test]
    public async Task FullPageFitsAtMaximumColumnCount()
    {
        var rows = CreateRows(ColumnPage.Capacity(MaximumColumns), MaximumColumns);
        var page = ColumnPage.Encode(0, MaximumColumns, rows);
        await Assert.That(ColumnPage.Validate(page, 0, MaximumColumns)).IsEqualTo(rows.Length);
        await Assert.That(ColumnPage.Values(page, LastColumn).ToArray()).IsEquivalentTo(GetColumn(rows, LastColumn));
    }

    /// <summary>Checks CorruptionAndTruncationAreRejected.</summary>
    /// <returns>The asynchronous test completion.</returns>
    [Test]
    public async Task CorruptionAndTruncationAreRejected()
    {
        var page = ColumnPage.Encode(0, 1, [[1], [SecondKey]]);
        page[ColumnPage.HeaderSize + LongSize] ^= 1;
        await Assert.That(RejectsInvalidData(() => ColumnPage.Validate(page, 0, 1))).IsTrue();
        await Assert.That(RejectsInvalidData(static () => ColumnPage.Validate(new byte[TruncatedPageSize], 0, 1))).IsTrue();
    }

    /// <summary>Checks ValidChecksumCannotHideInvalidKeyOrderingOrBounds.</summary>
    /// <returns>The asynchronous test completion.</returns>
    [Test]
    public async Task ValidChecksumCannotHideInvalidKeyOrderingOrBounds()
    {
        var page = ColumnPage.Encode(0, 1, [[1], [SecondKey]]);
        BinaryPrimitives.WriteInt64LittleEndian(page.AsSpan(ColumnPage.HeaderSize + LongSize), 1);
        Rehash(page);
        await Assert.That(RejectsInvalidData(() => ColumnPage.Validate(page, 0, 1))).IsTrue();
        page = ColumnPage.Encode(0, 1, [[1], [SecondKey]]);
        BinaryPrimitives.WriteInt64LittleEndian(page.AsSpan(MinimumOffset), -1);
        Rehash(page);
        await Assert.That(RejectsInvalidData(() => ColumnPage.Validate(page, 0, 1))).IsTrue();
    }

    /// <summary>Checks EncodingRejectsInvalidShapeKeysAndCapacity.</summary>
    /// <returns>The asynchronous test completion.</returns>
    [Test]
    public async Task EncodingRejectsInvalidShapeKeysAndCapacity()
    {
        await Assert.That(RejectsArgument(static () => ColumnPage.Capacity(0))).IsTrue();
        await Assert.That(RejectsArgument(static () => ColumnPage.Capacity(InvalidColumnCount))).IsTrue();
        await Assert.That(RejectsArgument(static () => ColumnPage.Encode(-1, 1, [[1]]))).IsTrue();
        await Assert.That(RejectsArgument(static () => ColumnPage.Encode(0, 1, []))).IsTrue();
        await Assert.That(RejectsArgument(static () => ColumnPage.Encode(0, SecondKey, [[1]]))).IsTrue();
        await Assert.That(RejectsArgument(static () => ColumnPage.Encode(0, 1, [[SecondKey], [1]]))).IsTrue();
        await Assert.That(RejectsArgument(static () => ColumnPage.Encode(0, 1, [[1], [1]]))).IsTrue();
        var oversized = CreateRows(ColumnPage.Capacity(1) + 1, 1);
        await Assert.That(RejectsArgument(() => ColumnPage.Encode(0, 1, oversized))).IsTrue();
    }

    /// <summary>Checks inputs shorter than one vector and inputs of several vectors, with every possible remainder.</summary>
    /// <returns>The asynchronous test completion.</returns>
    [Test]
    public async Task SimdScanMatchesScalarAcrossSignedExtremesAndTails()
    {
        var values = CreateScanValues();
        values[0] = long.MinValue;
        var lengths = new List<int> { PageNumberOffset, VectorTailLength, ShortScanLength, ScanLength };
        foreach (var vectors in new[] { 0, 1, SecondKey, ThreeRows, ScanLength / Vector<long>.Count })
        {
            for (var remainder = 0; remainder < Vector<long>.Count; remainder++)
            {
                var length = (vectors * Vector<long>.Count) + remainder;
                await Assert.That(length % Vector<long>.Count).IsEqualTo(remainder);
                if (length <= ScanLength)
                {
                    lengths.Add(length);
                }
            }
        }

        foreach (var length in lengths)
        {
            // The last value of each length is an extreme, so a lost remainder changes the count.
            var input = values.AsSpan(0, length).ToArray();
            if (length > 1)
            {
                input[^1] = long.MaxValue;
            }

            foreach (var threshold in new[] { long.MinValue, -ScanMagnitude, -1, 0, PositiveThreshold, ScanMagnitude, long.MaxValue })
            {
                await Assert.That(ColumnPage.CountAtLeast(input, threshold)).IsEqualTo(ScalarCount(input, length, threshold)).Because($"length {length}, threshold {threshold}");
            }
        }
    }

    /// <summary>Checks every protected header field independently.</summary>
    /// <returns>The asynchronous test completion.</returns>
    [Test]
    public async Task InvalidHeaderFieldsAreRejectedAfterChecksumVerification()
    {
        foreach (var offset in new[] { 0, VersionFieldOffset, LongSize, RowCountOffset, PageNumberOffset, ChecksumSize, ReservedOffset })
        {
            var page = ColumnPage.Encode(0, 1, [[1], [SecondKey]]);
            page[offset] ^= 1;
            Rehash(page);
            await Assert.That(RejectsInvalidData(() => ColumnPage.Validate(page, 0, 1))).IsTrue();
        }

        var empty = ColumnPage.Encode(0, 1, [[1]]);
        BinaryPrimitives.WriteInt32LittleEndian(empty.AsSpan(RowCountOffset), 0);
        Rehash(empty);
        await Assert.That(RejectsInvalidData(() => ColumnPage.Validate(empty, 0, 1))).IsTrue();
        var excessive = ColumnPage.Encode(0, 1, [[1]]);
        BinaryPrimitives.WriteInt32LittleEndian(excessive.AsSpan(RowCountOffset), ColumnPage.Capacity(1) + 1);
        Rehash(excessive);
        await Assert.That(RejectsInvalidData(() => ColumnPage.Validate(excessive, 0, 1))).IsTrue();
        await Assert.That(RejectsInvalidData(() => ColumnPage.Validate(empty, -1, 1))).IsTrue();
    }

    /// <summary>Checks null rows and invalid column views.</summary>
    /// <returns>The asynchronous test completion.</returns>
    [Test]
    public async Task NullRowsAndInvalidColumnViewsAreRejected()
    {
        await Assert.That(RejectsArgument(static () => ColumnPage.Encode(0, 1, null!))).IsTrue();
        await Assert.That(RejectsArgument(static () => ColumnPage.Encode(0, 1, [null!]))).IsTrue();
        var page = ColumnPage.Encode(0, 1, [[1]]);
        await Assert.That(RejectsArgument(() => ColumnPage.Values(page, -1).ToArray())).IsTrue();
        await Assert.That(RejectsArgument(() => ColumnPage.Values(page, 1).ToArray())).IsTrue();
    }

    /// <summary>Rejects incompatible machine byte order before exposing a zero-copy view.</summary>
    /// <returns>The asynchronous test completion.</returns>
    [Test]
    public async Task ColumnViewsRequireLittleEndianMachineOrder()
    {
        var page = ColumnPage.Encode(0, 1, [[long.MinValue], [long.MaxValue]]);
        var values = ColumnPage.Values(page, 0, true).ToArray();
        await Assert.That(values[0]).IsEqualTo(long.MinValue);
        await Assert.That(values[1]).IsEqualTo(long.MaxValue);
        await Assert.That(() => ColumnPage.Values(page, 0, false).ToArray()).Throws<PlatformNotSupportedException>();
    }

    /// <summary>Builds sequential keys with identical column values.</summary>
    /// <param name="count">Row count.</param>
    /// <param name="columns">Column count.</param>
    /// <returns>The generated rows.</returns>
    private static long[][] CreateRows(int count, int columns)
    {
        var rows = new long[count][];
        for (var row = 0; row < count; row++)
        {
            rows[row] = new long[columns];
            Array.Fill(rows[row], (long)row);
        }

        return rows;
    }

    /// <summary>Extracts an expected column without using the page codec.</summary>
    /// <param name="rows">Expected rows.</param>
    /// <param name="column">Column number.</param>
    /// <returns>The expected values.</returns>
    private static long[] GetColumn(long[][] rows, int column)
    {
        var values = new long[rows.Length];
        for (var row = 0; row < rows.Length; row++)
        {
            values[row] = rows[row][column];
        }

        return values;
    }

    /// <summary>Builds a signed scan fixture.</summary>
    /// <returns>The values to scan.</returns>
    private static long[] CreateScanValues()
    {
        var values = new long[ScanLength];
        for (var index = 0; index < values.Length; index++)
        {
            values[index] = ((long)index * ScanStride) - ScanMagnitude;
        }

        return values;
    }

    /// <summary>Computes a scalar reference result.</summary>
    /// <param name="values">Input values.</param>
    /// <param name="length">Prefix length.</param>
    /// <param name="threshold">Inclusive lower bound.</param>
    /// <returns>The reference count.</returns>
    private static int ScalarCount(long[] values, int length, long threshold)
    {
        var count = 0;
        for (var index = 0; index < length; index++)
        {
            if (values[index] >= threshold)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>Refreshes a test page checksum after a deliberate mutation.</summary>
    /// <param name="page">Page to rehash.</param>
    private static void Rehash(byte[] page) => _ = SHA256.HashData(page.AsSpan(0, page.Length - ChecksumSize), page.AsSpan(page.Length - ChecksumSize));

    /// <summary>Checks whether an operation rejects corrupt data.</summary>
    /// <param name="action">Operation to execute.</param>
    /// <returns>Whether the expected exception was thrown.</returns>
    private static bool RejectsInvalidData(Action action)
    {
        try
        {
            action();
            return false;
        }
        catch (InvalidDataException)
        {
            return true;
        }
    }

    /// <summary>Checks whether an operation rejects its arguments.</summary>
    /// <param name="action">Operation to execute.</param>
    /// <returns>Whether the expected exception was thrown.</returns>
    private static bool RejectsArgument(Action action)
    {
        try
        {
            action();
            return false;
        }
        catch (ArgumentException)
        {
            return true;
        }
    }
}
