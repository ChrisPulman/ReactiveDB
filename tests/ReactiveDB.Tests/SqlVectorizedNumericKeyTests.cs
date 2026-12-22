// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks numeric vectorized sort keys against scalar SQL ordering.</summary>
public sealed class SqlVectorizedNumericKeyTests
{
    /// <summary>Integer extremes and equal values follow SQL ordering in every direction and null placement.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Compare_IntegerExtremes_MatchesSqlOrder()
    {
        object?[] integers = [null, int.MinValue, -1, 0, 1, int.MaxValue];
        object?[] longs = [null, long.MinValue, -1L, 0L, 1L, long.MaxValue];
        await CheckDomain(SqlVectorizedKind.Int8, [null, sbyte.MinValue, (sbyte)0, sbyte.MaxValue]);
        await CheckDomain(SqlVectorizedKind.UInt8, [null, byte.MinValue, byte.MaxValue]);
        await CheckDomain(SqlVectorizedKind.Int16, [null, short.MinValue, (short)0, short.MaxValue]);
        await CheckDomain(SqlVectorizedKind.UInt16, [null, ushort.MinValue, ushort.MaxValue]);
        await CheckDomain(SqlVectorizedKind.UInt32, [null, uint.MinValue, (uint)int.MaxValue, uint.MaxValue]);
        await CheckDomain(SqlVectorizedKind.Int32, integers);
        await CheckDomain(SqlVectorizedKind.Int64, longs);
    }

    /// <summary>Floating-point extremes, NaNs and decimal-normalized ties follow scalar SQL ordering.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Compare_DoubleExtremesAndDecimalTies_MatchesSqlOrder()
    {
        const double Unit = 1.0;
        const ulong OtherNaNBits = 0x7ff8000000000001UL;
        object?[] values =
        [
            null, double.NegativeInfinity, -double.MaxValue, (double)decimal.MinValue,
            -Unit, -double.Epsilon, -0.0, 0.0, double.Epsilon, Unit,
            Math.BitIncrement(Unit), (double)decimal.MaxValue, double.MaxValue,
            double.PositiveInfinity, double.NaN, BitConverter.UInt64BitsToDouble(OtherNaNBits),
        ];
        await CheckDomain(SqlVectorizedKind.Double, values);
    }

    /// <summary>Unknown storage kinds cannot be silently treated as integers.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Compare_UnknownKind_RejectsInvalidBinding()
    {
        var key = new SqlVectorizedSortKey(0, (SqlVectorizedKind)int.MaxValue, new SqlOrder("value", false, false));
        var row = new SqlRecord(1, [1]);
        await Assert.That(() => key.Compare(row, row)).Throws<InvalidOperationException>();
    }

    /// <summary>Unrecognized scan kinds cannot silently reinterpret integer values.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task LoadPage_UnknownKind_RejectsInvalidBinding()
    {
        using var scan = new SqlVectorizedScan([(0, (SqlVectorizedKind)int.MaxValue)]);
        SqlRecord[] page = [new(1, [1U])];
        await Assert.That(() => scan.LoadPage(page, 0)).Throws<InvalidOperationException>();
    }

    /// <summary>Compares every pair at a nonzero offset, including nulls and distinct record identities.</summary>
    /// <param name="kind">Stored numeric lane type.</param>
    /// <param name="values">Values in that lane's domain.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    private static async Task CheckDomain(SqlVectorizedKind kind, object?[] values)
    {
        const int Offset = 1;
        const int LeftIdentity = 10;
        const int RightIdentity = 20;
        foreach (var descending in new[] { false, true })
        {
            foreach (var nullsFirst in new[] { false, true })
            {
                var order = new SqlOrder("value", descending, nullsFirst);
                var key = new SqlVectorizedSortKey(Offset, kind, order);
                foreach (var left in values)
                {
                    foreach (var right in values)
                    {
                        var leftRecord = new SqlRecord(LeftIdentity, ["ignored-left", left]);
                        var rightRecord = new SqlRecord(RightIdentity, ["ignored-right", right]);
                        var expected = Math.Sign(order.Compare(left, right));
                        var actual = Math.Sign(key.Compare(leftRecord, rightRecord));
                        await Assert.That(actual).IsEqualTo(expected);
                    }
                }
            }
        }
    }
}
