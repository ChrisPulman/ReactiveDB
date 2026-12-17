// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks scaling and negation of SQL interval components.</summary>
public sealed class IntervalScaleTests
{
    /// <summary>Half a day in microseconds.</summary>
    private const long HalfDay = 43_200_000_000;

    /// <summary>Checks each component separately because interval equality uses a comparison magnitude.</summary>
    /// <param name="expression">SQL interval arithmetic.</param>
    /// <param name="months">Expected months.</param>
    /// <param name="days">Expected days.</param>
    /// <param name="micros">Expected microseconds.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("INTERVAL '1 month 2 days 3 microseconds' * 2", 2, 4, 6L)]
    [Arguments("2 * INTERVAL '1 month 2 days 3 microseconds'", 2, 4, 6L)]
    [Arguments("INTERVAL '1 month 2 days 3 microseconds' * -2", -2, -4, -6L)]
    [Arguments("INTERVAL '1 month' * 0.5", 0, 15, 0L)]
    [Arguments("0.5 * INTERVAL '1 day'", 0, 0, HalfDay)]
    [Arguments("INTERVAL '1 month 1 day' * 1.5", 1, 16, HalfDay)]
    [Arguments("INTERVAL '1 month 1 day' / 2", 0, 15, HalfDay)]
    [Arguments("INTERVAL '1 month' / 3", 0, 10, 0L)]
    [Arguments("INTERVAL '1 month' / -2", 0, -15, 0L)]
    [Arguments("INTERVAL '3 microseconds' * 0.5", 0, 0, 2L)]
    [Arguments("INTERVAL '1 microsecond' * 0.5", 0, 0, 0L)]
    [Arguments("-(INTERVAL '1 month -2 days 3 microseconds')", -1, 2, -3L)]
    [Arguments("INTERVAL '1 month' * 2::HUGEINT", 2, 0, 0L)]
    public async Task Components(string expression, int months, int days, long micros)
    {
        var row = await new Database().Current.QuerySql($"SELECT {expression} AS value", CancellationToken.None).SingleAsync();
        var interval = (Interval)row["value"]!;
        await Assert.That(interval.Months).IsEqualTo(months);
        await Assert.That(interval.Days).IsEqualTo(days);
        await Assert.That(interval.Microseconds).IsEqualTo(micros);
    }

    /// <summary>Accepts the supported numeric widths for multiplication and division.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NumericWidths()
    {
        const int two = 2;
        const int fifteen = 15;
        object[] factors = [(byte)two, (sbyte)two, (short)two, (ushort)two, two, (uint)two, (long)two, (ulong)two, (Int128)two, (float)two, (double)two, (decimal)two];
        foreach (var factor in factors)
        {
            var input = new Interval(1, 0, 0);
            var product = (Interval)SqlMath.Binary(input, factor, "*")!;
            var quotient = (Interval)SqlMath.Binary(input, factor, "/")!;
            await Assert.That(product.Months).IsEqualTo(two);
            await Assert.That(quotient.Days).IsEqualTo(fifteen);
        }
    }

    /// <summary>Propagates null factors, divisors and operands.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Nulls()
    {
        const string sql = "SELECT INTERVAL '1 day' * NULL, NULL * INTERVAL '1 day', INTERVAL '1 day' / NULL, -CAST(NULL AS INTERVAL)";
        await GroupingAssertions.CheckAsync(sql, [[null, null, null, null]]);
    }

    /// <summary>Rejects division by zero, including floating-point negative zero.</summary>
    /// <param name="expression">Division by zero.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("INTERVAL '1 day' / 0")]
    [Arguments("INTERVAL '1 day' / -0.0")]
    public async Task ZeroDivisor(string expression)
    {
        var sql = $"SELECT {expression} AS value";
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<DivideByZeroException>();
    }

    /// <summary>Rejects invalid interval scaling operand combinations.</summary>
    /// <param name="expression">Invalid arithmetic.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("2 / INTERVAL '1 day'")]
    [Arguments("INTERVAL '1 day' * INTERVAL '1 day'")]
    [Arguments("INTERVAL '1 day' / INTERVAL '1 day'")]
    [Arguments("INTERVAL '1 day' * TRUE")]
    [Arguments("INTERVAL '1 day' / '2'")]
    public async Task InvalidOperand(string expression)
    {
        var sql = $"SELECT {expression} AS value";
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Checks overflow in each component and nonfinite factors.</summary>
    /// <param name="expression">Overflowing arithmetic.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("INTERVAL '2147483647 months' * 2")]
    [Arguments("INTERVAL '2147483647 days' * 2")]
    [Arguments("INTERVAL '9223372036854775807 microseconds' * 2")]
    [Arguments("-(INTERVAL '-2147483648 months')")]
    [Arguments("-(INTERVAL '-2147483648 days')")]
    [Arguments("-(INTERVAL '-9223372036854775808 microseconds')")]
    [Arguments("INTERVAL '1 day' * CAST('NaN' AS DOUBLE)")]
    [Arguments("INTERVAL '1 day' / 1e-320")]
    [Arguments("INTERVAL '2147483647 months' * 2.0")]
    [Arguments("INTERVAL '-2147483648 months' * 2.0")]
    public async Task Overflow(string expression)
    {
        var sql = $"SELECT {expression} AS value";
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<OverflowException>();
    }
}
