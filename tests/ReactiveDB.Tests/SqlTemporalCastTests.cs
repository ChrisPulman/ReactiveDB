// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises temporal and identifier casts and typed literals.</summary>
public sealed class SqlTemporalCastTests
{
    /// <summary>Checks invariant formatting and conversions between temporal types.</summary>
    /// <param name="expression">SQL expression.</param>
    /// <param name="expected">Formatted value.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("DATE '2024-02-29'::DATE", "2024-02-29")]
    [Arguments("DATE '2024-02-29'::TIMESTAMP", "2024-02-29 00:00:00")]
    [Arguments("TIME '14:05'::TIME", "14:05:00")]
    [Arguments("TIMESTAMP '2024-02-29 23:59:59.123400'::TIMESTAMP", "2024-02-29 23:59:59.1234")]
    [Arguments("CAST('2024-02-29T12:30:01' AS DATETIME)::DATE", "2024-02-29")]
    [Arguments("TIMESTAMP '2024-02-29 12:30:01'::TIME", "12:30:01")]
    [Arguments("'2024-02-29'::TIMESTAMP", "2024-02-29 00:00:00")]
    [Arguments("UUID '550E8400-E29B-41D4-A716-446655440000'::UUID", "550e8400-e29b-41d4-a716-446655440000")]
    public async Task RoundTrip(string expression, string expected)
    {
        var sql = $"SELECT ({expression})::VARCHAR AS formatted";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["formatted"]).IsEqualTo(expected);
    }

    /// <summary>Rejects malformed or incompatible values without throwing in tolerant mode.</summary>
    /// <param name="expression">Invalid conversion.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("TRY_CAST('2023-02-29' AS DATE)")]
    [Arguments("TRY_CAST('25:00' AS TIME)")]
    [Arguments("TRY_CAST('never' AS TIMESTAMP)")]
    [Arguments("TRY_CAST('invalid' AS UUID)")]
    [Arguments("TRY_CAST(1 AS DATE)")]
    [Arguments("TRY_CAST(1 AS TIME)")]
    [Arguments("TRY_CAST(1 AS TIMESTAMP)")]
    [Arguments("TRY_CAST(1 AS UUID)")]
    [Arguments("TRY_CAST(DATE '2024-01-01' AS INT)")]
    [Arguments("TRY_CAST(DATE '2024-01-01' AS FLOAT)")]
    [Arguments("TRY_CAST(DATE '2024-01-01' AS BOOL)")]
    public async Task InvalidConversion(string expression)
    {
        var sql = $"SELECT {expression} AS invalid";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["invalid"]).IsNull();
    }

    /// <summary>Compares typed dates and returns a typed endpoint.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task DateRange()
    {
        const string sql = "SELECT MAX(d::DATE) AS latest FROM (VALUES ('2024-03-01'), ('2024-02-29')) t(d) WHERE d::DATE < DATE '2024-03-01'";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        var expected = DateOnly.ParseExact("2024-02-29", "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        await Assert.That(row["latest"]).IsEqualTo(expected);
    }
}
