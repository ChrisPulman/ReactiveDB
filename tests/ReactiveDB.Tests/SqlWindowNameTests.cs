// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises named SQL window definitions and references.</summary>
public sealed class SqlWindowNameTests
{
    /// <summary>Expected identifiers after qualification.</summary>
    private static readonly long[] QualifiedIds = [2, 4];

    /// <summary>Expected numbers within the partitions.</summary>
    private static readonly long[] QualifiedNumbers = [2, 2];

    /// <summary>Expected cumulative totals from the ordered window.</summary>
    private static readonly decimal[] CumulativeTotals = [0, 1, 3, 6];

    /// <summary>Expected totals from a one-row preceding frame.</summary>
    private static readonly decimal[] MovingTotals = [0, 1, 3, 5];

    /// <summary>Expected ranks in reverse order.</summary>
    private static readonly long[] ReverseRanks = [4, 3, 2, 1];

    /// <summary>Resolves direct names without regard to case and filters their outputs.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task NamedPartitionIsAvailableToQualify()
    {
        const string sql = "SELECT id, ROW_NUMBER() OVER SalesWindow AS position"
            + " FROM (VALUES (1, 'a'), (2, 'a'), (3, 'b'), (4, 'b')) t(id, team)"
            + " WINDOW saleswindow AS (PARTITION BY team ORDER BY id)"
            + " QUALIFY position = 2 ORDER BY id LIMIT 2";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(QualifiedIds.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index]["id"]).IsEqualTo((int)QualifiedIds[index]);
            await Assert.That(rows[index]["position"]).IsEqualTo(QualifiedNumbers[index]);
        }
    }

    /// <summary>Resolves several definitions with different sort orders.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task MultipleNamesUseIndependentOrdering()
    {
        const string sql = "SELECT i, SUM(i) OVER ascending_rows AS total, RANK() OVER descending_rows AS reverse_rank"
            + " FROM range(4) t(i) WINDOW ascending_rows AS (ORDER BY i), descending_rows AS (ORDER BY i DESC) ORDER BY i";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(CumulativeTotals.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index]["total"]).IsEqualTo(CumulativeTotals[index]);
            await Assert.That(rows[index]["reverse_rank"]).IsEqualTo(ReverseRanks[index]);
        }
    }

    /// <summary>Extends a named definition in another definition and in an OVER clause.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task WindowDefinitionsCanBeExtended()
    {
        const string sql = "SELECT i, SUM(i) OVER ordered_rows AS total,"
            + " SUM(i) OVER (ordered_rows ROWS 1 PRECEDING) AS moving"
            + " FROM range(4) t(i) WINDOW base_rows AS (), ordered_rows AS (base_rows ORDER BY i) ORDER BY i";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(CumulativeTotals.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index]["total"]).IsEqualTo(CumulativeTotals[index]);
            await Assert.That(rows[index]["moving"]).IsEqualTo(MovingTotals[index]);
        }
    }

    /// <summary>Keeps each derived query's window definitions in its own scope.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task DerivedQueryHasIndependentWindowScope()
    {
        const string sql = "SELECT i, inner_rank, ROW_NUMBER() OVER shared AS outer_rank"
            + " FROM (SELECT i, ROW_NUMBER() OVER shared AS inner_rank FROM range(4) t(i)"
            + " WINDOW shared AS (ORDER BY i DESC)) nested_rows"
            + " WINDOW shared AS (ORDER BY i) ORDER BY i";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(ReverseRanks.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index]["inner_rank"]).IsEqualTo(ReverseRanks[index]);
            await Assert.That(rows[index]["outer_rank"]).IsEqualTo(index + 1L);
        }
    }

    /// <summary>Checks the documented adjacent average and previous known reading.</summary>
    /// <returns>Test operation.</returns>
    [Test]
    public async Task AdjacentAverageExcludesCurrentReading()
    {
        const string sql = """
            SELECT id, reading,
                   LAG(reading IGNORE NULLS) OVER readings AS previous_known,
                   AVG(reading) OVER (
                       readings ROWS BETWEEN 1 PRECEDING AND 1 FOLLOWING EXCLUDE CURRENT ROW
                   ) AS adjacent_average
            FROM (VALUES (1, 10), (2, NULL), (3, 14), (4, 20)) t(id, reading)
            WINDOW readings AS (ORDER BY id)
            ORDER BY id
            """;
        decimal?[] averages = [null, 12, 20, 14];
        int?[] previous = [null, 10, 10, 14];
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(averages.Length);
        for (var index = 0; index < averages.Length; index++)
        {
            await Assert.That(rows[index]["previous_known"]).IsEqualTo(previous[index]);
            await Assert.That(rows[index]["adjacent_average"]).IsEqualTo(averages[index]);
        }
    }

    /// <summary>Rejects unknown references, duplicates and invalid inheritance.</summary>
    /// <param name="sql">Invalid query.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("SELECT ROW_NUMBER() OVER w AS n FROM range(1) t(i) WINDOW w AS () AS ()")]
    [Arguments("SELECT ROW_NUMBER() OVER w AS n FROM range(1) t(i) WINDOW w ()")]
    [Arguments("SELECT ROW_NUMBER() OVER (w) AS n FROM range(1) t(i) WINDOW w AS (ROWS CURRENT ROW)")]
    [Arguments("SELECT ROW_NUMBER() OVER missing AS n FROM range(1) t(i)")]
    [Arguments("SELECT ROW_NUMBER() OVER w AS n FROM range(1) t(i) WINDOW w AS (), W AS ()")]
    [Arguments("SELECT ROW_NUMBER() OVER w AS n FROM range(1) t(i) WINDOW w AS (unknown ORDER BY i)")]
    [Arguments("SELECT ROW_NUMBER() OVER (w PARTITION BY i) AS n FROM range(1) t(i) WINDOW w AS (PARTITION BY i)")]
    [Arguments("SELECT ROW_NUMBER() OVER (w ORDER BY i) AS n FROM range(1) t(i) WINDOW w AS (ORDER BY i)")]
    public async Task InvalidDefinitionsThrow(string sql) =>
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
}
