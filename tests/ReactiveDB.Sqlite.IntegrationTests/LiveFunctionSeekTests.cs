// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using Microsoft.Data.Sqlite;

namespace ReactiveDB.Tests;

/// <summary>Checks application functions in SQLite-generated values and index expressions.</summary>
public sealed class LiveFunctionSeekTests
{
    /// <summary>Normalized expression key.</summary>
    private const string Folded = "[mixed]";

    /// <summary>Case-preserving generated value.</summary>
    private const string Original = "[MiXeD]";

    /// <summary>Application function name.</summary>
    private const string Function = "decorate";

    /// <summary>Virtual generated column name.</summary>
    private const string Generated = "decorated";

    /// <summary>Computed index name.</summary>
    private const string ExpressionIndex = "by_expression";

    /// <summary>Nested computed indexes locate ordinary rows with virtual generated values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task OrdinaryTableExpressionIndex() => WithFileAsync(
        static command => command.CommandText =
            "CREATE TABLE records(id INTEGER PRIMARY KEY, name TEXT, decorated TEXT AS (decorate(name)) VIRTUAL, payload TEXT);"
            + "CREATE INDEX by_expression ON records(lower(decorate(name)), id DESC);"
            + "INSERT INTO records(id,name,payload) VALUES(1,'MiXeD','one'),(2,'mixed','two'),(3,NULL,'null');",
        static async snapshot =>
        {
            await Assert.That(async () => await snapshot.SeekNamedIndexAsync(ExpressionIndex, [Folded], CancellationToken.None).ToArrayAsync())
                .Throws<NotSupportedException>();
            snapshot.RegisterFunction("DECORATE", 1, Decorate);

            const int matches = 2;
            const long secondId = 2;
            var raw = await snapshot.SeekIndexAsync(ExpressionIndex, [Folded], CancellationToken.None).ToArrayAsync();
            await Assert.That(raw.Length).IsEqualTo(matches);
            await Assert.That(raw[0][0]).IsEqualTo(Folded);
            await Assert.That(raw[0][1]).IsEqualTo(secondId);
            await Assert.That(raw[1][1]).IsEqualTo(1L);
            var named = await snapshot.SeekNamedIndexAsync(ExpressionIndex, [Folded], CancellationToken.None).ToArrayAsync();
            await Assert.That(named.Length).IsEqualTo(matches);
            await Assert.That(named[0][Generated]).IsEqualTo(Folded);
            await Assert.That(named[1][Generated]).IsEqualTo(Original);
            await Assert.That(named[1]["payload"]).IsEqualTo("one");
            var nullRow = await snapshot.SeekNamedIndexAsync(ExpressionIndex, [null], CancellationToken.None).SingleAsync();
            await Assert.That(nullRow[Generated]).IsNull();
        });

    /// <summary>Primary and computed index seeks materialize virtual values on a WITHOUT ROWID table.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task WithoutRowIdExpressionIndexAndPrimary() => WithFileAsync(
        static command => command.CommandText =
            "CREATE TABLE records(id INTEGER PRIMARY KEY, name TEXT, decorated TEXT AS (decorate(name)) VIRTUAL, payload TEXT) WITHOUT ROWID;"
            + "CREATE INDEX by_expression ON records(lower(decorate(name)), id DESC);"
            + "INSERT INTO records(id,name,payload) VALUES(1,'MiXeD','one'),(2,'mixed','two');",
        static async snapshot =>
        {
            await Assert.That(async () => await snapshot.SeekNamedWithoutRowIdAsync("records", [1L], CancellationToken.None).ToArrayAsync())
                .Throws<NotSupportedException>();
            snapshot.RegisterFunction(Function, 1, Decorate);

            var primary = await snapshot.SeekNamedWithoutRowIdAsync("records", [1L], CancellationToken.None).SingleAsync();
            await Assert.That(primary[Generated]).IsEqualTo(Original);
            await Assert.That(primary["payload"]).IsEqualTo("one");
            const int matches = 2;
            const long secondId = 2;
            var raw = await snapshot.SeekIndexAsync(ExpressionIndex, [Folded], CancellationToken.None).ToArrayAsync();
            await Assert.That(raw.Length).IsEqualTo(matches);
            await Assert.That(raw[0][0]).IsEqualTo(Folded);
            await Assert.That(raw[0][1]).IsEqualTo(secondId);
            await Assert.That(raw[1][1]).IsEqualTo(1L);
            var named = await snapshot.SeekNamedIndexAsync(ExpressionIndex, [Folded], CancellationToken.None).ToArrayAsync();
            await Assert.That(named.Length).IsEqualTo(matches);
            await Assert.That(named[0][Generated]).IsEqualTo(Folded);
            await Assert.That(named[1][Generated]).IsEqualTo(Original);
        });

    /// <summary>Applies the same scalar operation as the provider fixture.</summary>
    /// <param name="arguments">Function arguments.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Decorated text or null.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static object? Decorate(ReadOnlySpan<object?> arguments, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return DecorateValue((string?)arguments[0]);
    }

    /// <summary>Decorates a nullable value.</summary>
    /// <param name="value">Input text.</param>
    /// <returns>Decorated text or null.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static string? DecorateValue(string? value) => value is null ? null : $"[{value}]";

    /// <summary>Creates a provider file with the deterministic function and opens a snapshot.</summary>
    /// <param name="setup">Provider schema and data.</param>
    /// <param name="check">Snapshot assertions.</param>
    /// <returns>Test completion.</returns>
    private static async Task WithFileAsync(Action<SqliteCommand> setup, Func<SqliteSnapshot, Task> check)
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(directory.FullName, "source.sqlite");
            var options = new SqliteConnectionStringBuilder { DataSource = path, Pooling = false };
            await using (var connection = new SqliteConnection(options.ToString()))
            {
                await connection.OpenAsync(CancellationToken.None);
                connection.CreateFunction<string?, string?>(Function, DecorateValue, isDeterministic: true);
                await LiveRealFixture.ExecuteAsync(connection, setup);
            }

            await using var snapshot = await SqliteSnapshot.OpenAsync(path, CancellationToken.None);
            await check(snapshot);
        }
        finally
        {
            directory.Delete(true);
        }
    }
}
