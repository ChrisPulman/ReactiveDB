// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace Smoke;

/// <summary>Exercises generated SQL series in the packaged consumer.</summary>
internal static class SeriesChecks
{
    /// <summary>Checks generated series unions, bounded filtering, and scalar aggregates.</summary>
    /// <param name="snapshot">Catalog used to query the series.</param>
    /// <returns>The verification task.</returns>
    /// <exception cref="InvalidOperationException">A query returned an unexpected result.</exception>
    internal static async Task VerifyAsync(DatabaseSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        const string generatedSql = "WITH source(id) AS (VALUES (0), (1) UNION ALL SELECT 1) SELECT SUM(id) AS total FROM source UNION SELECT SUM(n) FROM range(2, 3) t(n)";
        var generated = await snapshot.QuerySql(generatedSql, CancellationToken.None).SingleAsync().ConfigureAwait(false);
        const decimal expectedTotal = 2M;
        if (generated["total"] is not expectedTotal)
        {
            throw new InvalidOperationException("The generated series union returned an unexpected total.");
        }

        const string batchSql = "SELECT COUNT(*) AS n FROM range(515) t(i) WHERE i BETWEEN 259 AND 514";
        const long expectedCount = 256L;
        var result = await snapshot.QuerySql(batchSql, CancellationToken.None).SingleAsync().ConfigureAwait(false);
        if (result["n"] is not expectedCount)
        {
            throw new InvalidOperationException($"Expected {expectedCount} filtered series rows, but got {result["n"]}.");
        }

        const string scalarSql = "SELECT ABS(SUM(CAST(i AS INT) * i) FILTER (WHERE i > 0)) AS squares, LIST(i ORDER BY i DESC) AS items,"
            + " STRING_AGG(i, ',' ORDER BY i DESC) AS digits, FIRST(i ORDER BY i) AS head,"
            + " CASE WHEN COUNT(*) = 3 THEN IF(MAX(i)::DECIMAL(5,2) = 2, TRY_CAST('bad' AS INT) IS NULL, FALSE) ELSE FALSE END AS valid FROM range(3) t(i)"
            + " WHERE DATE '2024-02-29'::TIMESTAMP::DATE = CAST('2024-02-29' AS DATE) AND (i + 1) > 0 AND CONCAT('v', i) LIKE 'v_' HAVING ABS(SUM(i * i)) = 5 AND BOOL_AND(i >= 0) AND LAST(i) = 2";
        var scalar = await snapshot.QuerySql(scalarSql, CancellationToken.None).SingleAsync().ConfigureAwait(false);
        const int expectedItems = 3;
        const decimal expectedSquares = 5M;
        if (scalar["digits"] is not "2,1,0" || scalar["head"] is not 0L
            || scalar["valid"] is not true || scalar["items"] is not IReadOnlyList<object?> { Count: expectedItems }
            || scalar["squares"] is not expectedSquares)
        {
            throw new InvalidOperationException("The generated series scalar aggregates returned unexpected results.");
        }

        await VerifyExtendedZoneParsingAsync(snapshot).ConfigureAwait(false);
    }

    /// <summary>Checks exact extended-year instants and tolerant overflow handling.</summary>
    /// <param name="snapshot">Catalog used for the query.</param>
    /// <returns>The verification task.</returns>
    /// <exception cref="InvalidOperationException">A parsed instant or invalid result is incorrect.</exception>
    private static async Task VerifyExtendedZoneParsingAsync(DatabaseSnapshot snapshot)
    {
        const long expectedMicroseconds = 316_516_204_800_123_456L;
        const string sql = "SELECT epoch_us(strptime('12000-01-01 02:30:00.123456 +0230', '%Y-%m-%d %H:%M:%S.%f %z')) AS offset_value, "
            + "epoch_us(strptime('12000-01-01 00:00:00.123456 UTC', '%Y-%m-%d %H:%M:%S.%f %Z')) AS utc_value, "
            + "try_strptime('999999999-01-01 00:00:00 +00', '%Y-%m-%d %H:%M:%S %z') AS invalid";
        var row = await snapshot.QuerySql(sql, CancellationToken.None).SingleAsync().ConfigureAwait(false);
        if (row["offset_value"] is not expectedMicroseconds || row["utc_value"] is not expectedMicroseconds || row["invalid"] is not null)
        {
            throw new InvalidOperationException("Extended-year zone parsing returned an unexpected result.");
        }
    }
}
