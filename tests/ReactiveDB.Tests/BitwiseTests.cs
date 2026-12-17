// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies bitwise precedence, common widths and checked shifts.</summary>
public sealed class BitwiseTests
{
    /// <summary>Checks additive, bitwise, concatenation and unary binding strength.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Precedence()
    {
        const double square = 9;
        await GroupingAssertions.CheckAsync("SELECT (~2)^2, (~2)**2", [[square, square]]);
        const int four = 4;
        const int three = 3;
        const int two = 2;
        const int five = 5;
        const int seven = 7;
        const int eight = 8;
        await GroupingAssertions.CheckAsync(
            "SELECT ~1 + 2, (~1) + 2, ~ ~1 + 2, 5 & ~1 + 2, ~1 & 3, 1 | 2 & 2, 1 << 1 + 2",
            [[-four, 0, three, four, two, two, eight]]);
        await GroupingAssertions.CheckAsync(
            "SELECT 6 & 3, 6 | 3, xor(6,3), 6 >> 1, 1 | 2 || 'x', 1 << 2 << 1, 1 << 0",
            [[two, seven, five, three, "3x", eight, 1]]);
        await GroupingAssertions.CheckAsync("SELECT ~NULL, 1 | NULL, NULL & 2, xor(NULL,1), NULL >> 2, 1 << NULL", [[null, null, null, null, null, null]]);
    }

    /// <summary>Checks shift bounds and arithmetic right shifts.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Widths()
    {
        const int negative = -2;
        const int top = 126;
        const long third = 3;
        const byte high = 128;
        const short bits = 257;
        await GroupingAssertions.CheckAsync(
            "SELECT -4 >> 1, -1 >> 31, -1 >> 32, 15 >> -1, 0 << 1024, ~0, CAST(1 AS HUGEINT) << 126",
            [[negative, -1, 0, 0, 0, -1, Int128.One << top]]);
        await GroupingAssertions.CheckAsync(
            "SELECT ~CAST(0 AS UTINYINT), CAST(1 AS UTINYINT) << CAST(7 AS UTINYINT), CAST(1 AS UTINYINT) | CAST(256 AS SMALLINT)",
            [[byte.MaxValue, high, bits]]);
        await GroupingAssertions.CheckAsync("SELECT i FROM range(4) r(i) WHERE i & 1 = 1 ORDER BY i", [[1L], [third]]);
    }

    /// <summary>Checks domain, shift overflow and signature failures.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Errors()
    {
        foreach (var expression in new[] { "1 << -1", "-1 << 0", "1 << 31", "2 << 30", "CAST(1 AS UTINYINT) << CAST(8 AS UTINYINT)" })
        {
            await Assert.That(async () => await new Database().Current.QuerySql($"SELECT {expression}", CancellationToken.None).SingleAsync()).Throws<OverflowException>();
        }

        foreach (var expression in new[] { "~2^2", "~'abc'", "1.5 | 2", "xor(1)", "1 >> true" })
        {
            await Assert.That(async () => await new Database().Current.QuerySql($"SELECT {expression}", CancellationToken.None).SingleAsync()).Throws<FormatException>();
        }
    }
}
