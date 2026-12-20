// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks chapter 15.7 current-row offset expression evaluation.</summary>
public sealed class SqlWindowDynamicOffsetTests
{
    /// <summary>Offset and default expressions use the current row, including zero offsets.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CurrentRowOffsets()
    {
        const int ten = 10;
        const int thirty = 30;
        const int thirdDefault = -3;
        const int fourthDefault = -4;
        const string sql = "SELECT k, lag(v, d, -k) OVER (ORDER BY k) AS p, lead(v, d, -k) OVER (ORDER BY k) AS n FROM (VALUES (1, 10, 0), (2, 20, 1), (3, 30, 2), (4, 40, 9)) t(k,v,d) ORDER BY k";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows[0]["p"]).IsEqualTo(ten);
        await Assert.That(rows[0]["n"]).IsEqualTo(ten);
        await Assert.That(rows[1]["p"]).IsEqualTo(ten);
        await Assert.That(rows[1]["n"]).IsEqualTo(thirty);
        await Assert.That(rows[2]["p"]).IsEqualTo(ten);
        await Assert.That(rows[2]["n"]).IsEqualTo(thirdDefault);
        await Assert.That(rows[3]["p"]).IsEqualTo(fourthDefault);
    }

    /// <summary>Null skipping applies each row's offset after filtering null values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task IgnoreNullsOffsets()
    {
        const int ten = 10;
        const string sql = "SELECT k, lag(v, d, -k IGNORE NULLS) OVER (ORDER BY k) AS p FROM (VALUES (1, 10, 0), (2, NULL, 0), (3, 30, 1), (4, 40, 2)) t(k,v,d) ORDER BY k";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows[0]["p"]).IsEqualTo(ten);
        await Assert.That(rows[1]["p"]).IsNull();
        await Assert.That(rows[2]["p"]).IsEqualTo(ten);
        await Assert.That(rows[3]["p"]).IsEqualTo(ten);
    }

    /// <summary>Invalid row offsets fail without fractional rounding.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InvalidOffsets()
    {
        foreach (var value in new[] { "-1", "NULL", "1.5", "2147483648" })
        {
            var sql = $"SELECT lag(k, d) OVER (ORDER BY k) FROM (VALUES (1, {value})) t(k,d)";
            await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        }
    }

    /// <summary>Accepts every supported boxed integral representation at its boundaries.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SupportedOffsetTypes()
    {
        object[] values =
        [
            byte.MinValue, byte.MaxValue,
            (short)0, short.MaxValue,
            0, int.MaxValue,
            0L, (long)int.MaxValue,
            decimal.Zero, (decimal)int.MaxValue,
        ];
        foreach (var value in values)
        {
            await Assert.That(SqlWindowOffset.Read(value)).IsEqualTo(Convert.ToInt32(value));
        }
    }

    /// <summary>Rejects each guarded type below zero, above the bound, or fractional.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectedOffsetTypes()
    {
        const decimal fraction = 1.5M;
        var oversized = (long)int.MaxValue + 1;
        object?[] values =
        [
            short.MinValue, int.MinValue, long.MinValue, oversized,
            decimal.MinusOne, (decimal)oversized, fraction,
            null, "1", true, 1D, 1F,
        ];
        foreach (var value in values)
        {
            await Assert.That(() => SqlWindowOffset.Read(value)).Throws<FormatException>();
        }
    }
}
