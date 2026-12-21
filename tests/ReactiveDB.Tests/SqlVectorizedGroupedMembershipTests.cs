// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks membership filters with grouped and global reductions.</summary>
public sealed class SqlVectorizedGroupedMembershipTests
{
    /// <summary>Rows selected by the non-null membership list.</summary>
    private const string SelectedCounts = "c=Int64:2;n=Int64:4;";

    /// <summary>Rows with unknown or false membership produce empty global reductions.</summary>
    private const string EmptyCounts = "c=Int64:0;n=Int64:0;";

    /// <summary>Combines negative membership and comparisons with mixed grouping keys and distinct counts.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NegativeMembershipFiltersGroupedReductions()
    {
        var database = await CreateAsync();
        const string filter = " FROM telemetry WHERE gateway NOT IN (2, 9) AND reading >= 4 AND reading < 10";
        var global = await SqlVectorizedFixture.AssertEquivalentAsync(
            database,
            $"SELECT COUNT(DISTINCT sensor) AS c, COUNT(*) AS n{filter}",
            SqlVectorizedFixture.FilteredAggregate);
        await Assert.That(global).StartsWith(SelectedCounts);
        var groups = await SqlVectorizedFixture.AssertEquivalentAsync(
            database,
            $"SELECT gateway, kind, COUNT(DISTINCT sensor) AS c, COUNT(*) AS n{filter} GROUP BY gateway, kind",
            SqlVectorizedFixture.FilteredGrouped);
        await Assert.That(groups).Contains("gateway=Int32:1;kind=Int64:10;c=Int64:1;n=Int64:3;");
        await Assert.That(groups).Contains("gateway=Int32:3;kind=Int64:20;c=Int64:1;n=Int64:1;");
    }

    /// <summary>Null list members and nullable group keys retain SQL three-valued semantics.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NullMembershipAndGrouping()
    {
        var database = await CreateAsync();
        const string filter = " FROM telemetry WHERE sensor IN (101, 105, NULL) AND reading >= 4";
        var global = await SqlVectorizedFixture.AssertEquivalentAsync(
            database,
            $"SELECT COUNT(DISTINCT sensor) AS c, COUNT(*) AS n{filter}",
            SqlVectorizedFixture.FilteredAggregate);
        await Assert.That(global).StartsWith(SelectedCounts);
        var groups = await SqlVectorizedFixture.AssertEquivalentAsync(
            database,
            $"SELECT gateway, kind, COUNT(DISTINCT sensor) AS c, COUNT(*) AS n{filter} GROUP BY gateway, kind",
            SqlVectorizedFixture.FilteredGrouped);
        await Assert.That(groups).Contains("gateway=:;kind=Int64:20;c=Int64:1;n=Int64:1;");
        await Assert.That(groups).Contains("gateway=Int32:1;kind=Int64:10;c=Int64:1;n=Int64:2;");
        var noMatch = await SqlVectorizedFixture.AssertEquivalentAsync(
            database,
            "SELECT COUNT(DISTINCT sensor) AS c, COUNT(*) AS n FROM telemetry WHERE sensor NOT IN (101, NULL)",
            SqlVectorizedFixture.FilteredAggregate);
        await Assert.That(noMatch).StartsWith(EmptyCounts);
    }

    /// <summary>Creates nullable, duplicated readings across mixed integral grouping keys.</summary>
    /// <returns>Populated database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE telemetry (gateway INTEGER, kind BIGINT, sensor INTEGER, reading DOUBLE)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync(
            "INSERT INTO telemetry VALUES (1,10,101,4.5),(1,10,101,7),(1,10,NULL,9),(1,20,102,1),"
            + "(2,10,103,5),(2,10,104,12),(3,20,105,7),(NULL,20,101,8)",
            CancellationToken.None);
        return database;
    }
}
