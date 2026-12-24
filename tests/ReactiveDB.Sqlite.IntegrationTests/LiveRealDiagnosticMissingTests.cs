// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Microsoft.Data.Sqlite;

namespace ReactiveDB.Tests;

/// <summary>Checks diagnostic scans retain real provider errors for nonexistent catalog objects.</summary>
public sealed class LiveRealDiagnosticMissingTests
{
    /// <summary>Valid identifier for a schema that is not attached.</summary>
    private const string MissingSchema = "missing_schema";

    /// <summary>Existing provider schema.</summary>
    private const string MainSchema = "main";

    /// <summary>Maximum diagnostic messages.</summary>
    private const int MaximumErrors = 10;

    /// <summary>Storage diagnostic selector.</summary>
    private const int StorageOperation = 2;

    /// <summary>Missing schemas surface provider failures and leave subsequent independent diagnostics usable.</summary>
    /// <param name="operation">Diagnostic selector.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(StorageOperation)]
    public async Task MissingSchemaRetainsProviderFailure(int operation)
    {
        await using var anchor = await LiveRealFixture.OpenAsync();
        var database = LiveRealFixture.Database(anchor);
        var sequence = operation switch
        {
            0 => SqliteLive.IntegrityCheckAsync(database, MissingSchema, MaximumErrors, CancellationToken.None),
            1 => SqliteLive.QuickCheckAsync(database, MissingSchema, MaximumErrors, CancellationToken.None),
            _ => SqliteLive.StorageAsync(database, MissingSchema, CancellationToken.None),
        };
        var error = await Assert.That(async () => await sequence.ToArrayAsync()).Throws<SqliteException>();
        await Assert.That(error!.SqliteErrorCode).IsEqualTo(1);
        var healthy = await SqliteLive.QuickCheckAsync(database, MainSchema, MaximumErrors, CancellationToken.None).SingleAsync();
        await Assert.That(healthy["message"]).IsEqualTo("ok");
    }

    /// <summary>EXPLAIN of a validly named nonexistent table fails in SQLite and a later real table can be explained.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ExplainMissingTableRetainsProviderFailure()
    {
        await using var anchor = await LiveRealFixture.OpenAsync();
        var database = LiveRealFixture.Database(anchor);
        var query = SqliteLive.ExplainScanAsync(database, "missing_table", MainSchema, new(), CancellationToken.None);
        var error = await Assert.That(async () => await query.ToArrayAsync()).Throws<SqliteException>();
        await Assert.That(error!.SqliteErrorCode).IsEqualTo(1);
        await LiveRealFixture.ExecuteAsync(anchor, static command => command.CommandText = "CREATE TABLE present_table (id INTEGER PRIMARY KEY)");
        var plan = await SqliteLive.ExplainScanAsync(database, "present_table", MainSchema, new(), CancellationToken.None).ToArrayAsync();
        await Assert.That(plan.Length > 0).IsTrue();
        foreach (var row in plan)
        {
            await Assert.That(row["detail"]).IsNotNull();
        }
    }
}
