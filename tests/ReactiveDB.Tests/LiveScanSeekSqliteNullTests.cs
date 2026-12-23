// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks SQLite cursor predicates for SQL null keys.</summary>
public sealed class LiveScanSeekSqliteNullTests
{
    /// <summary>Fully qualified SQLite ordering key.</summary>
    private const string Key = "\"main\".\"items\".\"key\"";

    /// <summary>Predicate for a cursor with no values on its requested side.</summary>
    private const string NoMatches = "1 = 0";

    /// <summary>Null and database-null cursors use SQLite's null-low ordering in both directions.</summary>
    /// <param name="descending">Whether ordering is descending.</param>
    /// <param name="after">Whether the cursor is an exclusive lower bound in sort order.</param>
    /// <param name="databaseNull">Whether to represent SQL null with <see cref="DBNull.Value"/>.</param>
    /// <param name="nonNullMatches">Whether non-null keys fall on the requested side.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false, true, false, true)]
    [Arguments(false, true, true, true)]
    [Arguments(false, false, false, false)]
    [Arguments(false, false, true, false)]
    [Arguments(true, true, false, false)]
    [Arguments(true, true, true, false)]
    [Arguments(true, false, false, true)]
    [Arguments(true, false, true, true)]
    public async Task NullCursorRespectsDirection(bool descending, bool after, bool databaseNull, bool nonNullMatches)
    {
        object? value = databaseNull ? DBNull.Value : null;
        object?[] cursor = [value];
        var options = new RelationalScan { OrderBy = [new("key", descending)], After = after ? cursor : null, Before = after ? null : cursor };
        var plan = RelationalScanSql.Build(RelationalDialect.Sqlite, "items", "main", options);
        var predicate = nonNullMatches ? $"{Key} IS NOT NULL" : NoMatches;
        var expected = $"SELECT * FROM \"main\".\"items\" WHERE ({predicate}) ORDER BY {Key} {(descending ? "DESC" : "ASC")}";
        await Assert.That(plan.Sql).IsEqualTo(expected);
        await Assert.That(plan.Parameters is null || plan.Parameters.Count == 0).IsTrue();
    }

    /// <summary>Both null cursor bounds remain separate parenthesized predicates with no parameters.</summary>
    /// <param name="descending">Whether ordering is descending.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task NullBeforeAndAfterNeedNoParameters(bool descending)
    {
        var options = new RelationalScan { OrderBy = [new("key", descending)], After = [null], Before = [DBNull.Value] };
        var plan = RelationalScanSql.Build(RelationalDialect.Sqlite, "items", "main", options);
        var first = descending ? NoMatches : $"{Key} IS NOT NULL";
        var second = descending ? $"{Key} IS NOT NULL" : NoMatches;
        var expected = $"SELECT * FROM \"main\".\"items\" WHERE ({first}) AND ({second}) ORDER BY {Key} {(descending ? "DESC" : "ASC")}";
        await Assert.That(plan.Sql).IsEqualTo(expected);
        await Assert.That(plan.Parameters is null || plan.Parameters.Count == 0).IsTrue();
    }
}
