// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks the cumulative byte budget for recursive CTE rows.</summary>
public sealed class RecursiveLimitBytesTests
{
    /// <summary>Final row.</summary>
    private const int FinalRow = 2;

    /// <summary>The exact cumulative limit admits both the anchor and recursive row.</summary>
    /// <param name="value">SQL expression for the payload.</param>
    /// <param name="limit">Exact budget for two rows.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("'abc'", 116)]
    [Arguments("encode('abc')", 110)]
    public async Task ExactLimitAdmitsBothRows(string value, int limit)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync($"SET recursive_max_bytes = {limit}", CancellationToken.None);
        var rows = await database.Current.QuerySql(Query(value), CancellationToken.None).ToArrayAsync();

        await Assert.That(rows.Length).IsEqualTo(FinalRow);
        await Assert.That(rows[0]["n"]).IsEqualTo(1);
        await Assert.That(rows[1]["n"]).IsEqualTo(FinalRow);
    }

    /// <summary>One byte below the cumulative size rejects the recursive row.</summary>
    /// <param name="value">SQL expression for the payload.</param>
    /// <param name="limit">One less than the total budget required.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("'abc'", 115)]
    [Arguments("encode('abc')", 109)]
    public async Task ExceedingCumulativeLimitThrows(string value, int limit)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync($"SET recursive_max_bytes = {limit}", CancellationToken.None);
        var error = await Assert.That(async () => await database.Current.QuerySql(Query(value), CancellationToken.None).ToArrayAsync())
            .Throws<InvalidOperationException>();
        await Assert.That(error!.Message.Contains("recursive_max_bytes", StringComparison.OrdinalIgnoreCase)).IsTrue();
    }

    /// <summary>Builds two rows, each with a fixed scalar and a variable-width payload.</summary>
    /// <param name="value">SQL payload expression.</param>
    /// <returns>The recursive query.</returns>
    private static string Query(string value) =>
        // Each row: 16 overhead + (8 field + 2 key + 16 scalar) +
        // (8 field + 2 key + 6 UTF-16 string bytes or 3 binary bytes).
        $"WITH RECURSIVE t(n, v) AS (SELECT 1, {value} UNION ALL SELECT n + 1, v FROM t WHERE n < 2) SELECT n FROM t ORDER BY n";
}
