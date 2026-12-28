// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks that recursive and BIGNUM limits are independent on a database handle.</summary>
public sealed class RecursiveLimitPrecisionTests
{
    /// <summary>Column containing the recursive limit.</summary>
    private const string RowsColumn = "rows";

    /// <summary>Column containing the BIGNUM limit.</summary>
    private const string DigitsColumn = "digits";

    /// <summary>Setting and resetting either limit leaves the other effective for subsequent statements.</summary>
    /// <param name="cancellationToken">Test cancellation.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task Limits_SetAndResetIndependently(CancellationToken cancellationToken)
    {
        const int rowLimit = 2;
        const int digitLimit = 3;
        const int expectedRows = 3;
        const string recursion = "WITH RECURSIVE t(n) AS (SELECT 1 UNION ALL SELECT n + 1 FROM t WHERE n < 3) SELECT n FROM t ORDER BY n";
        const string arithmetic = "SELECT ('999'::BIGNUM + '1'::BIGNUM)::TEXT AS result";
        var database = new Database();
        var defaults = await database.Current.QuerySql(
            "SELECT current_setting('recursive_max_rows') AS rows, current_setting('bignum_max_digits') AS digits",
            cancellationToken).SingleAsync(cancellationToken);

        _ = await database.ExecuteSqlAsync("SET recursive_max_rows = 2", cancellationToken);
        _ = await database.ExecuteSqlAsync("SET bignum_max_digits = 3", cancellationToken);
        await CheckSettingsAsync(database, rowLimit, digitLimit, cancellationToken);
        await Assert.That(async () => await database.Current.QuerySql(recursion, cancellationToken).ToArrayAsync(cancellationToken)).Throws<InvalidOperationException>();
        await Assert.That(async () => await database.Current.QuerySql(arithmetic, cancellationToken).SingleAsync(cancellationToken)).Throws<OverflowException>();

        _ = await database.ExecuteSqlAsync("RESET bignum_max_digits", cancellationToken);
        await CheckSettingsAsync(database, rowLimit, defaults[DigitsColumn], cancellationToken);
        var result = await database.Current.QuerySql(arithmetic, cancellationToken).SingleAsync(cancellationToken);
        await Assert.That(result["result"]).IsEqualTo("1000");
        await Assert.That(async () => await database.Current.QuerySql(recursion, cancellationToken).ToArrayAsync(cancellationToken)).Throws<InvalidOperationException>();

        _ = await database.ExecuteSqlAsync("SET bignum_max_digits = 3", cancellationToken);
        _ = await database.ExecuteSqlAsync("RESET recursive_max_rows", cancellationToken);
        await CheckSettingsAsync(database, defaults[RowsColumn], digitLimit, cancellationToken);
        var rows = await database.Current.QuerySql(recursion, cancellationToken).ToArrayAsync(cancellationToken);
        await Assert.That(rows.Length).IsEqualTo(expectedRows);
        await Assert.That(async () => await database.Current.QuerySql(arithmetic, cancellationToken).SingleAsync(cancellationToken)).Throws<OverflowException>();

        _ = await database.ExecuteSqlAsync("RESET bignum_max_digits", cancellationToken);
        await CheckSettingsAsync(database, defaults[RowsColumn], defaults[DigitsColumn], cancellationToken);
        result = await database.Current.QuerySql(arithmetic, cancellationToken).SingleAsync(cancellationToken);
        await Assert.That(result["result"]).IsEqualTo("1000");
    }

    /// <summary>Checks both effective settings on the same handle.</summary>
    /// <param name="database">Database handle.</param>
    /// <param name="rows">Expected recursive row limit.</param>
    /// <param name="digits">Expected BIGNUM digit limit.</param>
    /// <param name="cancellationToken">Test cancellation.</param>
    /// <returns>A task representing the asynchronous check.</returns>
    private static async Task CheckSettingsAsync(Database database, object? rows, object? digits, CancellationToken cancellationToken)
    {
        var settings = await database.Current.QuerySql(
            "SELECT current_setting('recursive_max_rows') AS rows, current_setting('bignum_max_digits') AS digits",
            cancellationToken).SingleAsync(cancellationToken);
        await Assert.That(settings[RowsColumn]).IsEqualTo(rows);
        await Assert.That(settings[DigitsColumn]).IsEqualTo(digits);
    }
}
