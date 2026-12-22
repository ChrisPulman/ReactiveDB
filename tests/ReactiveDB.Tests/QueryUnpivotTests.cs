// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks standard null-inclusive unpivot composition in prepared SQL relations.</summary>
public sealed class QueryUnpivotTests
{
    /// <summary>The projected amount column.</summary>
    private const string AmountColumn = "amount";

    /// <summary>The metric label column.</summary>
    private const string MetricColumn = "metric";

    /// <summary>Number of included source columns.</summary>
    private const int MetricCount = 2;

    /// <summary>First valid binding.</summary>
    private const int FirstValue = 7;

    /// <summary>Later valid binding.</summary>
    private const int LaterValue = 9;

    /// <summary>Prepared null-inclusive source relation.</summary>
    private const string Expanded = "SELECT * FROM (SELECT CAST(? AS INTEGER) AS a, CAST(NULL AS INTEGER) AS b) src "
        + "UNPIVOT INCLUDE NULLS (amount FOR metric IN (a,b))";

    /// <summary>Prepared CTE and derived relations preserve null rows across independent bindings.</summary>
    /// <param name="sql">Composed standard unpivot query.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments($"WITH expanded AS ({Expanded}) SELECT metric, amount FROM expanded ORDER BY metric")]
    [Arguments($"SELECT metric, amount FROM ({Expanded}) expanded ORDER BY metric")]
    public async Task PreparedRelationsRetainIncludedNulls(string sql)
    {
        var template = SqlParameters.Prepare(sql);
        var snapshot = new Database().Current;
        foreach (var value in new object?[] { FirstValue, null, LaterValue })
        {
            var rows = await template.Bind(value).Query(snapshot, CancellationToken.None).ToArrayAsync();
            await Assert.That(rows.Length).IsEqualTo(MetricCount);
            await Assert.That(rows[0][MetricColumn]).IsEqualTo("a");
            await Assert.That(rows[0][AmountColumn]).IsEqualTo(value);
            await Assert.That(rows[1][MetricColumn]).IsEqualTo("b");
            await Assert.That(rows[1][AmountColumn]).IsNull();
        }
    }

    /// <summary>Outer predicates and aggregation can observe null rows retained by the prepared relation.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task PreparedNullRowsComposeWithOuterFilterAndAggregate()
    {
        var template = SqlParameters.Prepare(
            "WITH expanded AS (SELECT * FROM (SELECT CAST(? AS INTEGER) AS a, CAST(NULL AS INTEGER) AS b) src "
            + "UNPIVOT INCLUDE NULLS (amount FOR metric IN (a,b))) SELECT COUNT(*) AS retained FROM expanded WHERE amount IS NULL");
        var snapshot = new Database().Current;
        var populated = await template.Bind(FirstValue).Query(snapshot, CancellationToken.None).SingleAsync();
        var missing = await template.Bind((object?)null).Query(snapshot, CancellationToken.None).SingleAsync();
        await Assert.That(populated["retained"]).IsEqualTo(1L);
        await Assert.That(missing["retained"]).IsEqualTo((long)MetricCount);
    }
}
