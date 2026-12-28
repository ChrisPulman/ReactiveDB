// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks ordinary recursive fixed-point equality, conversion and work limits.</summary>
public sealed class QueryRecursiveTests
{
    /// <summary>Expected rows for the finite numeric recursion.</summary>
    private const int NumericRows = 2;

    /// <summary>Final allowed schema binding attempt.</summary>
    private const int LastAttempt = 63;

    /// <summary>First rejected schema binding attempt.</summary>
    private const int ExhaustedAttempt = 64;

    /// <summary>First distinct nested payload.</summary>
    private static readonly object?[] FirstPayload = [1, null];

    /// <summary>Second distinct nested payload.</summary>
    private static readonly object?[] SecondPayload = [2, null];

    /// <summary>Full-row UNION equality compares nested lists, tuples and nulls across iterations.</summary>
    /// <param name="token">Timeout cancellation.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task RecursiveUnion_DeduplicatesNestedValues(CancellationToken token)
    {
        const string sql = "WITH RECURSIVE t(v) AS (SELECT STRUCT_PACK(a := [1, NULL], b := ROW('x', 2)) "
            + "UNION SELECT STRUCT_PACK(a := [1, NULL], b := ROW('x', 2)) FROM t) SELECT COUNT(*) AS n FROM t";
        var row = await new Database().Current.QuerySql(sql, token).SingleAsync(token);
        await Assert.That(row["n"]).IsEqualTo(1L);
    }

    /// <summary>Retains distinct nested payloads even when another column agrees.</summary>
    /// <param name="token">Timeout cancellation.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task RecursiveUnion_UsesEveryColumnForEquality(CancellationToken token)
    {
        const string sql = "WITH RECURSIVE t(n, v) AS (VALUES (1, [1, NULL]), (1, [1, NULL]), (1, [2, NULL]) "
            + "UNION SELECT n, v FROM t) SELECT n, v FROM t";
        var rows = await new Database().Current.QuerySql(sql, token).ToArrayAsync(token);
        await Assert.That(rows.Length).IsEqualTo(NumericRows);
        await Assert.That(SqlJoinKeys.Equal(rows[0]["v"], FirstPayload)).IsTrue();
        await Assert.That(SqlJoinKeys.Equal(rows[1]["v"], SecondPayload)).IsTrue();
    }

    /// <summary>Promotes anchor and step values to their shared declaration before output.</summary>
    /// <param name="operation">UNION policy.</param>
    /// <param name="token">Timeout cancellation.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    [Arguments("UNION")]
    [Arguments("UNION ALL")]
    public async Task RecursiveOperands_UseCommonNumericType(string operation, CancellationToken token)
    {
        var sql = $"WITH RECURSIVE t(n) AS (SELECT CAST(1 AS INTEGER) {operation} SELECT CAST(n + 1 AS BIGINT) FROM t WHERE n < 2) SELECT n FROM t ORDER BY n";
        var rows = await new Database().Current.QuerySql(sql, token).ToArrayAsync(token);
        await Assert.That(rows.Length).IsEqualTo(NumericRows);
        await Assert.That(rows[0]["n"]).IsEqualTo(1L);
        await Assert.That(rows[1]["n"]).IsEqualTo((long)NumericRows);
    }

    /// <summary>Rejects an anchor that cannot fit the resolved decimal domain.</summary>
    /// <param name="token">Timeout cancellation.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task RecursiveOperands_CommonTypeConversion_IsChecked(CancellationToken token)
    {
        const string sql = "WITH RECURSIVE t(n) AS (SELECT CAST('99999999999999999999999999999999999999' AS DECIMAL(38,0)) "
            + "UNION ALL SELECT CAST(0 AS DECIMAL(38,1)) FROM t WHERE FALSE) SELECT n FROM t";
        await Assert.That(async () => await new Database().Current.QuerySql(sql, token).ToArrayAsync(token)).Throws<OverflowException>();
    }

    /// <summary>Charges duplicate candidates before UNION eliminates them and names the exceeded limit.</summary>
    /// <param name="token">Timeout cancellation.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task RecursiveUnion_DuplicateCandidates_CountAgainstLimit(CancellationToken token)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("SET recursive_max_rows = 2", token);
        const string sql = "WITH RECURSIVE t(n) AS (VALUES (1), (1) UNION SELECT n FROM t) SELECT n FROM t";
        var error = await Assert.That(async () => await database.Current.QuerySql(sql, token).ToArrayAsync(token)).Throws<InvalidOperationException>();
        await Assert.That(error!.Message).Contains("recursive_max_rows");
    }

    /// <summary>Rejects a recursive schema that does not stabilize within the binding limit.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TypeResolution_ExceededAttemptLimit_Throws()
    {
        SqlRecursiveResolution.CheckAttempt(LastAttempt);
        var error = await Assert.That(static () => SqlRecursiveResolution.CheckAttempt(ExhaustedAttempt)).Throws<FormatException>();
        await Assert.That(error!.Message).IsEqualTo("Recursive type resolution did not converge.");
    }
}
