// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks tuple key ordering against scalar SQL comparisons.</summary>
public sealed class SortKeyTests
{
    /// <summary>Checks deterministic pairs across comparison domains and both directions.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Ordering()
    {
        const int negativeTen = -10;
        const decimal fraction = 1.5M;
        const decimal tiny = 0.00001M;
        const double negativeFraction = -1.5D;
        const float singleFraction = 1.5F;
        const int exactScale = 38;
        const double subdecimal = 1e-35;
        object?[][] domains =
        [
            [null, string.Empty, "a", "aa", "ab", "a\0", "é", "😀"],
            [null, decimal.MinValue, negativeTen, -fraction, 0, tiny, 1, fraction, ulong.MaxValue, decimal.MaxValue, Int128.MaxValue],
            [double.NegativeInfinity, -double.MaxValue, negativeFraction, -0D, double.Epsilon, singleFraction, double.MaxValue, double.PositiveInfinity, double.NaN],
            [-subdecimal, -double.Epsilon, 0D, double.Epsilon, new ExactDecimal(1, exactScale), subdecimal, Math.BitIncrement(subdecimal)],
            [false, true],
            [BitString.Parse(string.Empty), BitString.Parse("0"), BitString.Parse("1"), BitString.Parse("10")],
            [DateOnly.MinValue, DateTime.MinValue, DateTime.MaxValue],
            [TimeOnly.MinValue, TimeOnly.MaxValue],
            [TimeSpan.MinValue, TimeSpan.Zero, TimeSpan.MaxValue],
            [DateTimeOffset.MinValue, DateTimeOffset.MaxValue],
            [new Interval(0, 0, 0), new Interval(1, 0, 0)],
            [new Blob([]), new Blob([0]), new Blob([0, 1]), new Blob([byte.MaxValue])],
            [(Int128)(-1), (Int128)0, Int128.MinValue],
            [1.0M, 1.00M, 1D, 1F],
        ];
        foreach (var domain in domains)
        {
            await Domain(domain);
        }
    }

    /// <summary>Materializes SQL keys and rejects malformed function calls.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Sql()
    {
        await GroupingAssertions.CheckAsync(
            "SELECT create_sort_key('a','ASC NULLS LAST') < create_sort_key('aa','ASC NULLS LAST'), "
            + "create_sort_key(1,'ASC NULLS FIRST',2,'DESC NULLS LAST') < create_sort_key(1,'ASC NULLS FIRST',1,'DESC NULLS LAST')", [[true, true]]);
        foreach (var sql in new[] { "SELECT create_sort_key()", "SELECT create_sort_key(1)" })
        {
            await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync()).Throws<FormatException>();
        }

        foreach (var sql in new[] { "SELECT create_sort_key(1,NULL)", "SELECT create_sort_key(1,'ASC')", "SELECT create_sort_key([1],'ASC NULLS LAST')" })
        {
            await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync()).Throws<InvalidOperationException>();
        }
    }

    /// <summary>Checks every pair in a compatible domain.</summary>
    /// <param name="values">Compatible scalars.</param>
    /// <returns>Completion.</returns>
    private static async Task Domain(object?[] values)
    {
        foreach (var left in values)
        {
            foreach (var right in values)
            {
                await Pair(left, right);
            }
        }
    }

    /// <summary>Checks each ordering for one pair.</summary>
    /// <param name="left">First value.</param>
    /// <param name="right">Second value.</param>
    /// <returns>Completion.</returns>
    private static async Task Pair(object? left, object? right)
    {
        foreach (var direction in new[] { "ASC", "DESC" })
        {
            foreach (var first in new[] { true, false })
            {
                var qualifier = $"{direction} NULLS {(first ? "FIRST" : "LAST")}";
                var expected = Order(left, right, first, direction == "DESC");
                var actual = Key(left, qualifier).Bytes.SequenceCompareTo(Key(right, qualifier).Bytes);
                await Assert.That(Math.Sign(actual)).IsEqualTo(expected);
            }
        }
    }

    /// <summary>Computes the independently requested SQL ordering.</summary>
    /// <param name="left">First value.</param>
    /// <param name="right">Second value.</param>
    /// <param name="first">Nulls first.</param>
    /// <param name="descending">Reverse non-null values.</param>
    /// <returns>Comparison sign.</returns>
    private static int Order(object? left, object? right, bool first, bool descending)
    {
        if (left is null && right is null)
        {
            return 0;
        }

        if (left is null)
        {
            return first ? -1 : 1;
        }

        if (right is null)
        {
            return first ? 1 : -1;
        }

        return Math.Sign(SqlComparison.Compare(left, right)) * (descending ? -1 : 1);
    }

    /// <summary>Builds a single-column key through the normal scalar binder.</summary>
    /// <param name="value">Scalar value.</param>
    /// <param name="qualifier">Column order.</param>
    /// <returns>Materialized binary.</returns>
    private static Blob Key(object? value, string qualifier) => (Blob)SqlSortKey.Bind<object>([_ => value, _ => qualifier])(new())!;
}
