// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks SQL binding at nested expression and declaration boundaries.</summary>
public sealed class SqlSessionBindingTests
{
    /// <summary>Disallows column constraints and malformed registrations.</summary>
    /// <param name="sql">Invalid statement.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("DEALLOCATE")]
    [Arguments("PREPARE x (INTEGER PRIMARY KEY) AS SELECT ?")]
    [Arguments("PREPARE x (INTEGER NOT NULL) AS SELECT ?")]
    [Arguments("PREPARE x (INTEGER UNIQUE) AS SELECT ?")]
    [Arguments("PREPARE x (INTEGER DEFAULT 4) AS SELECT ?")]
    [Arguments("PREPARE x (INTEGER CHECK (parameter > 1)) AS SELECT ?")]
    [Arguments("PREPARE x (INTEGER REFERENCES other(id)) AS SELECT ?")]
    public async Task RejectsConstraints(string sql) =>
        await Assert.That(async () => await new Database().ExecuteSqlAsync(sql, default)).Throws<FormatException>();

    /// <summary>Distinguishes expression parentheses from single column query assignments.</summary>
    /// <param name="expression">Expression to evaluate.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("(1 + 1)")]
    [Arguments("(VALUES (2))")]
    [Arguments("(WITH x AS (SELECT 2 AS n) SELECT n FROM x)")]
    public async Task ParenthesizedAssignments(string expression)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync($"SET VARIABLE sample = {expression}", default);
        const string query = "SELECT getvariable('sample')::VARCHAR AS v";
        var row = await database.Current.QuerySql(query, default).SingleAsync();
        await Assert.That(row["v"]).IsEqualTo("2");
    }

    /// <summary>Decodes quoted labels after wildcard expansion.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CaptureLabel()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE t (id INTEGER)", default);
        _ = await database.ExecuteSqlAsync("INSERT INTO t VALUES (1)", default);
        const string query = "SELECT COLUMNS('^(id)$') AS \"sensor \\1\" FROM t";
        var row = await database.Current.QuerySql(query, default).SingleAsync();
        await Assert.That(row["sensor id"]).IsEqualTo(1);
    }
}
