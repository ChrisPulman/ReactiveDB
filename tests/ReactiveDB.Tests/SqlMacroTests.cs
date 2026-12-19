// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;
using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Verifies scalar and table SQL macros, their errors and their persistence.</summary>
public sealed class SqlMacroTests
{
    /// <summary>Scalar macro doubling its argument.</summary>
    private const string Twice = "CREATE MACRO twice(x) AS x + x";

    /// <summary>Table macro returning range values above its argument.</summary>
    private const string RowsAfter = "CREATE MACRO rows_after(n) AS TABLE SELECT i FROM range(5) AS r(i) WHERE i > n";

    /// <summary>Macros expand by token substitution in queries and writes.</summary>
    /// <param name="setup">Setup script.</param>
    /// <param name="query">Query.</param>
    /// <param name="expected">First column values.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(Twice, "SELECT twice(3) AS v", "6")]
    [Arguments(Twice, "SELECT twice(twice(1)) AS v", "4")]
    [Arguments(Twice, "SELECT twice(1 + 1) * 2 AS v", "8")]
    [Arguments(RowsAfter, "SELECT * FROM rows_after(2) ORDER BY i", "3,4")]
    [Arguments(RowsAfter, "SELECT q.i FROM rows_after(3) q", "4")]
    [Arguments(RowsAfter, "SELECT * FROM rows_after(3)", "4")]
    [Arguments($"{RowsAfter}; CREATE TABLE k (i INTEGER); INSERT INTO k VALUES (4)", "SELECT k.i FROM k JOIN rows_after(2) ON k.i = rows_after.i", "4")]
    [Arguments("CREATE MACRO answer() AS 42", "SELECT answer() AS v", "42")]
    [Arguments("CREATE FUNCTION tag(x) AS 'x' || \"x\" || ',' || length('x')", "SELECT tag('y') AS v", "xy,1")]
    [Arguments("CREATE MACRO pair(a, b) AS a - b", "SELECT pair(5, (2)) AS v", "3")]
    [Arguments($"{Twice}; CREATE OR REPLACE MACRO twice(x) AS x * 2; CREATE MACRO IF NOT EXISTS twice(x) AS 0", "SELECT twice(5) AS v", "10")]
    [Arguments($"{Twice}; DROP MACRO twice; DROP MACRO IF EXISTS twice; DROP FUNCTION IF EXISTS twice", "SELECT count(*) FROM range(1)", "1")]
    [Arguments($"{RowsAfter}; DROP MACRO TABLE rows_after", "SELECT count(*) FROM range(1)", "1")]
    [Arguments($"{Twice}; CREATE TABLE t (i INTEGER); INSERT INTO t VALUES (twice(2)); UPDATE t SET i = twice(i)", "SELECT i FROM t", "8")]
    [Arguments($"{Twice}; CREATE VIEW v AS SELECT twice(4) AS x; DROP MACRO twice", "SELECT x FROM v", "8")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Reads(string setup, string query, string expected) => ReadsAsync(setup, query, expected);

    /// <summary>Invalid definitions and calls fail with binding diagnostics.</summary>
    /// <param name="setup">Setup script.</param>
    /// <param name="sql">Failing statement.</param>
    /// <param name="error">Exception type.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(Twice, "SELECT twice(1, 2) AS v", typeof(FormatException))]
    [Arguments(Twice, "SELECT twice(1 AS v", typeof(FormatException))]
    [Arguments(RowsAfter, "SELECT rows_after(1) AS v", typeof(FormatException))]
    [Arguments(RowsAfter, "rows_after(1)", typeof(FormatException))]
    [Arguments("", "CREATE MACRO self(x) AS self(x) + 1", typeof(FormatException))]
    [Arguments("", "CREATE MACRO dup(x, X) AS x", typeof(FormatException))]
    [Arguments("CREATE MACRO a(x) AS b(x); CREATE MACRO b(x) AS a(x)", "SELECT a(1) AS v", typeof(FormatException))]
    [Arguments(Twice, "CREATE MACRO twice(x) AS x", typeof(InvalidOperationException))]
    [Arguments("", "CREATE OR REPLACE MACRO IF NOT EXISTS m(x) AS x", typeof(FormatException))]
    [Arguments("", "DROP MACRO missing", typeof(KeyNotFoundException))]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Rejects(string setup, string sql, Type error) => RejectsAsync(setup, sql, error);

    /// <summary>Macros survive journal replay, checkpoints and reopening.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task MacrosSurviveReopen() => WithPathAsync(static async path =>
    {
        var token = CancellationToken.None;
        await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
        {
            _ = await database.ExecuteSqlAsync(Twice, token);
            _ = await database.ExecuteSqlAsync(RowsAfter, token);
            _ = await database.ExecuteSqlAsync("CREATE MACRO gone() AS 1", token);
            _ = await database.ExecuteSqlAsync("DROP MACRO gone", token);
        }

        await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
        {
            await Assert.That(await ReadAsync(database.Current, "SELECT twice(4) AS v")).IsEqualTo("8");
            _ = await database.ExecuteSqlAsync("CREATE OR REPLACE MACRO twice(x) AS x * 3", token);
            _ = await database.ExecuteSqlAsync("CREATE SCHEMA s", token);
            await database.CheckpointAsync(token);
        }

        await using var reopened = await DatabaseFile.OpenAsync(path, new(), token);
        await Assert.That(await ReadAsync(reopened.Current, "SELECT twice(4) AS v")).IsEqualTo("12");
        await Assert.That(await ReadAsync(reopened.Current, "SELECT i FROM rows_after(3)")).IsEqualTo("4");
        var gone = await Assert.That(async () => await ReadAsync(reopened.Current, "SELECT gone() AS v")).Throws<Exception>();
        await Assert.That(gone).IsNotNull();
    });

    /// <summary>Malformed reserved entries fail recovery framing.</summary>
    /// <param name="entry">Reserved entry JSON.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("[\"\\u0000macro\"]")]
    [Arguments("[\"\\u0000macro\",1,\"x\"]")]
    [Arguments("[\"\\u0000macro\",\" \"]")]
    [Arguments("[\"\\u0000macro\",\"m\",1]")]
    [Arguments("[\"\\u0000macro\",\"m\",\"x\",\"y\"]")]
    public async Task MalformedEntriesAreRejected(string entry)
    {
        using var document = JsonDocument.Parse($"[\"{RecoveryFraming.CatalogCheckpoint}\",1,\"{Guid.Empty}\",{entry}]");
        _ = await Assert.That(() => RecoveryFraming.Validate(document.RootElement, false, CancellationToken.None)).Throws<InvalidDataException>();
    }

    /// <summary>Stored definitions are validated when read.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task StoredDefinitionsAreValidated()
    {
        _ = await Assert.That(static () => SqlMacro.Parse("SELECT 1")).Throws<FormatException>();
        _ = await Assert.That(static () => SqlMacro.Parse("DROP MACRO m")).Throws<FormatException>();
        await Assert.That(SqlMacro.Parse("CREATE MACRO m(x) AS x").Definition).IsEqualTo("CREATE MACRO m(x) AS x");
        using var unknown = JsonDocument.Parse("[\"\\u0000other\",\"x\",\"y\"]");
        _ = await Assert.That(() => SqlDefinitions.Empty.Read(unknown.RootElement)).Throws<InvalidDataException>();
    }
}
