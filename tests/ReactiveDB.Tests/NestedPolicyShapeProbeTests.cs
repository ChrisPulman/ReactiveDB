// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks that incompatible scalar probes fall back to scanning struct columns.</summary>
public sealed class NestedPolicyShapeProbeTests
{
    /// <summary>Scalar integer literal used to probe a struct column.</summary>
    private const int ScalarInteger = 1;

    /// <summary>Scalar text literal used to probe a struct column.</summary>
    private const string ScalarText = "text";

    /// <summary>Checks that incompatible literal shapes cannot become storage keys.</summary>
    /// <param name="literal">Scalar literal to probe.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(ScalarInteger)]
    [Arguments(ScalarText)]
    public async Task Probe_ScalarAgainstStruct_ReturnsNull(object literal)
    {
        var column = new SqlColumn("value STRUCT(x INTEGER)", [], []);

        await Assert.That(column.Probe(literal)).IsNull();
    }

    /// <summary>Binding an equality filter on an empty struct table permits a scan.</summary>
    /// <param name="sql">Equality filter containing an incompatible scalar literal.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT value FROM readings WHERE value = 1")]
    [Arguments("SELECT value FROM readings WHERE value = 'text'")]
    public async Task Equality_ScalarAgainstEmptyStructTable_ReturnsNoRows(string sql)
    {
        const int expectedCount = 0;
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE readings (value STRUCT(x INTEGER))", token);

        var rows = await db.Current.QuerySql(sql, token).ToArrayAsync(token);

        await Assert.That(rows.Length).IsEqualTo(expectedCount);
    }
}
