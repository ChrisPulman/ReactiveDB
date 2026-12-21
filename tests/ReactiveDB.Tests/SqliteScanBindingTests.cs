// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks binding of caller-owned SQLite snapshot sources.</summary>
public sealed class SqliteScanBindingTests
{
    /// <summary>Rewrites only physical snapshot calls and decodes table literals.</summary>
    /// <param name="sql">Original query.</param>
    /// <param name="expected">Bound query.</param>
    /// <param name="table">Decoded table name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT * FROM sqlite_scan('input','users')", "SELECT * FROM input", "users")]
    [Arguments("select * from SQLITE_SCAN ( 'INPUT' , 'user''s records' ) u", "select * from input u", "user's records")]
    [Arguments("FROM sqlite_scan('input','x')", "FROM input", "x")]
    [Arguments("SELECT * FROM sqlite_scan('input','x') a JOIN sqlite_scan('input','x') b ON a.id=b.id", "SELECT * FROM input a JOIN input b ON a.id=b.id", "x")]
    [Arguments("SELECT * FROM (SELECT * FROM sqlite_scan('input','x')) s", "SELECT * FROM (SELECT * FROM input) s", "x")]
    [Arguments("WITH s AS (SELECT * FROM sqlite_scan('input','x')) SELECT * FROM s", "WITH s AS (SELECT * FROM input) SELECT * FROM s", "x")]
    [Arguments(
        "WITH RECURSIVE s AS (SELECT * FROM sqlite_scan('input','x') UNION ALL SELECT * FROM s) SELECT * FROM s",
        "WITH RECURSIVE s AS (SELECT * FROM input UNION ALL SELECT * FROM s) SELECT * FROM s",
        "x")]
    [Arguments(
        "SELECT 'sqlite_scan(''outside'',''fake'')', \"sqlite_scan\", `sqlite_scan`, [sqlite_scan] FROM sqlite_scan('input','real')",
        "SELECT 'sqlite_scan(''outside'',''fake'')', \"sqlite_scan\", `sqlite_scan`, [sqlite_scan] FROM input",
        "real")]
    public async Task BindsSnapshotSources(string sql, string expected, string table)
    {
        var result = SqliteScanBinding.Bind(sql);
        await Assert.That(result.Sql).IsEqualTo(expected);
        await Assert.That(result.Table).IsEqualTo(table);
    }

    /// <summary>Rejects missing scans, external sources, malformed calls, and mixed snapshots.</summary>
    /// <param name="sql">Invalid query.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("")]
    [Arguments("SELECT 1")]
    [Arguments("SELECT 'sqlite_scan(''input'',''fake'')'")]
    [Arguments("-- FROM sqlite_scan('input','fake')\nSELECT 1")]
    [Arguments("/* FROM sqlite_scan('input','fake') */ SELECT 1")]
    [Arguments("SELECT * FROM \"sqlite_scan\"")]
    [Arguments("SELECT sqlite_scan('input','x')")]
    [Arguments("SELECT * FROM sqlite_scan")]
    [Arguments("SELECT * FROM sqlite_scan x")]
    [Arguments("SELECT * FROM sqlite_scan('input','x'")]
    [Arguments("SELECT * FROM sqlite_scan('outside.db','x')")]
    [Arguments("SELECT * FROM sqlite_scan(input,'x')")]
    [Arguments("SELECT * FROM sqlite_scan('input';'x')")]
    [Arguments("SELECT * FROM sqlite_scan('input','x',1)")]
    [Arguments("SELECT * FROM sqlite_scan('input','')")]
    [Arguments("SELECT * FROM sqlite_scan('input',x)")]
    [Arguments("SELECT * FROM sqlite_scan('input',12)")]
    [Arguments("SELECT * FROM sqlite_scan('input',\"x\")")]
    [Arguments("SELECT * FROM sqlite_scan('input','x') JOIN sqlite_scan('input','X') ON true")]
    [Arguments("SELECT * FROM sqlite_scan('input','x') JOIN other ON true")]
    [Arguments("WITH s AS (SELECT * FROM s) SELECT * FROM sqlite_scan('input','x')")]
    [Arguments("WITH s AS (SELECT * FROM sqlite_scan('input','x')) SELECT * FROM other")]
    public async Task RejectsInvalidSources(string sql) =>
        await Assert.That(() => SqliteScanBinding.Bind(sql)).Throws<FormatException>();

    /// <summary>Checks the null argument guard.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsNull() =>
        await Assert.That(static () => SqliteScanBinding.Bind(null!)).Throws<ArgumentNullException>();
}
