// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks decimal sums beyond CLR decimal precision.</summary>
public sealed class ExactDecimalSumTests
{
    /// <summary>Retains all coefficient digits through add, merge and removal.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task AddsMergesAndRemoves()
    {
        var value = ExactDecimal.Parse("123456789012345678901234567890.12");
        SqlSum sum = default;
        SqlSum segment = default;
        sum.Add(value, false);
        segment.Add(value, false);
        sum.Merge(segment);
        await Assert.That(sum.Value.ToString()).IsEqualTo("246913578024691357802469135780.24");
        sum.Add(value, true);
        await Assert.That(sum.Value.ToString()).IsEqualTo(value.ToString());
        sum.Add(value, true);
        sum.Add(1M, false);
        await Assert.That(sum.Value).IsEqualTo(1M);
    }

    /// <summary>Floating lanes retain vector rounding when the subtotal loses scale.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task FloatingPointRounding()
    {
        const double large = 1E20;
        const float small = 1E-12F;
        SqlSum sum = default;
        sum.Add(large, false);
        sum.Add(small, false);
        await Assert.That(sum.Value).IsEqualTo((decimal)large);
        sum.Add(large, true);
        await Assert.That(sum.Value).IsEqualTo(decimal.Zero);
    }

    /// <summary>Widens overflowing and rounded CLR decimal intermediates before storage.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task WidensClrSubtotal()
    {
        const decimal large = 50000000000000000000000000000M;
        const decimal fraction = 0.01M;
        const int pair = 2;
        SqlSum left = default;
        SqlSum right = default;
        left.Add(large, false);
        right.Add(large, false);
        left.Merge(right);
        await Assert.That(left.Value.ToString()).IsEqualTo("100000000000000000000000000000");
        await Assert.That(left.Average(pair)).IsEqualTo((double)large);
        left.Add(large, true);
        left.Add(large, true);
        await Assert.That(left.Value).IsEqualTo(0M);
        right.Add(fraction, false);
        await Assert.That(right.Value.ToString()).IsEqualTo("50000000000000000000000000000.01");
    }

    /// <summary>Restores unscaled wide integers after the last fractional contribution leaves a window.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task MixedWindow()
    {
        var amount = ExactDecimal.Parse("99999999999999999999999999999.95");
        var integer = new System.Numerics.BigInteger(1);
        SqlSum sum = default;
        SqlSum segment = default;
        segment.Add(integer, false);
        sum.Add(amount, false);
        sum.Merge(segment);
        sum.Add(integer, false);
        sum.Add(integer, true);
        await Assert.That(sum.Value.ToString()).IsEqualTo("100000000000000000000000000000.95");
        sum.Add(amount, true);
        await Assert.That(sum.Value).IsEqualTo((object)integer);
    }

    /// <summary>Rejects sums beyond the supported 38 digit coefficient.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task RejectsOverflow()
    {
        SqlSum sum = default;
        sum.Add(ExactDecimal.Parse("99999999999999999999999999999999999999"), false);
        sum.Add(1M, false);
        await Assert.That(() => sum.Value).Throws<OverflowException>();
    }

    /// <summary>Checks grouped sums, null inputs, sliding frames and inferred CTAS decimals.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task SqlWindowsAndCtas()
    {
        const string label = "total";
        var database = new Database();
        var token = CancellationToken.None;
        _ = await database.ExecuteSqlAsync("CREATE TABLE inputs (id INTEGER, amount DECIMAL(38,2))", token);
        _ = await database.ExecuteSqlAsync("INSERT INTO inputs VALUES (1,123456789012345678901234567890.12),(2,1.01),(3,NULL),(4,2.02)", token);
        var rows = await database.Current.QuerySql("SELECT SUM(amount) OVER (ORDER BY id ROWS BETWEEN 1 PRECEDING AND CURRENT ROW) AS total FROM inputs ORDER BY id", token).ToArrayAsync();
        await Assert.That(rows[0][label]!.ToString()).IsEqualTo("123456789012345678901234567890.12");
        await Assert.That(rows[1][label]!.ToString()).IsEqualTo("123456789012345678901234567891.13");
        await Assert.That(rows[2][label]!.ToString()).IsEqualTo("1.01");
        await Assert.That(rows[3][label]!.ToString()).IsEqualTo("2.02");
        _ = await database.ExecuteSqlAsync("CREATE TABLE totals AS SELECT SUM(amount) AS total FROM inputs", token);
        var total = await database.Current.QuerySql("SELECT total FROM totals", token).SingleAsync();
        await Assert.That(total[label]!.ToString()).IsEqualTo("123456789012345678901234567893.15");
        var empty = await database.Current.QuerySql("SELECT SUM(amount) AS total FROM inputs WHERE amount IS NULL", token).SingleAsync();
        await Assert.That(empty[label]).IsNull();
    }
}
