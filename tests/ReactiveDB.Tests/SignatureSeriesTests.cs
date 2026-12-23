// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks sequence table signatures and representative public execution.</summary>
public sealed class SignatureSeriesTests
{
    /// <summary>Every registered series export describes a table result.</summary>
    /// <param name="name">Sequence function name.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("range")]
    [Arguments("generate_series")]
    [Arguments("generate_subscripts")]
    [Arguments("unnest")]
    public async Task MetadataDescribesTableFunctions(string name)
    {
        var rows = await new Database().Current.QuerySql(
            $"SELECT function_type, return_type FROM reactivedb_functions() WHERE function_name = '{name}' AND function_type = 'table'",
            CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length > 0).IsTrue();
        foreach (var row in rows)
        {
            await Assert.That(row["function_type"]).IsEqualTo("table");
            await Assert.That(row["return_type"]).IsEqualTo("TABLE");
        }
    }

    /// <summary>Declared sequence signatures correspond to executable relations.</summary>
    /// <param name="source">Table function call.</param>
    /// <param name="count">Expected output rows.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("range(3)", 3L)]
    [Arguments("range(1,4)", 3L)]
    [Arguments("generate_series(1,5,2)", 3L)]
    [Arguments("generate_subscripts([10,NULL,30],1)", 3L)]
    [Arguments("unnest([10,NULL,30])", 3L)]
    [Arguments("generate_series(DATE '2026-01-01', DATE '2026-01-03', INTERVAL '1 day')", 3L)]
    public async Task RegisteredSeriesExecute(string source, long count)
    {
        var row = await new Database().Current.QuerySql($"SELECT COUNT(*) AS count FROM {source}", CancellationToken.None).SingleAsync();
        await Assert.That(row["count"]).IsEqualTo(count);
    }
}
