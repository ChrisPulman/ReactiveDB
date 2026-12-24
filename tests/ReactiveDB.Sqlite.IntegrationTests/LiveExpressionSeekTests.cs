// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Microsoft.Data.Sqlite;

namespace ReactiveDB.Tests;

/// <summary>Checks expression index seeks against indexes written by SQLite.</summary>
public sealed class LiveExpressionSeekTests
{
    /// <summary>Compound index name.</summary>
    private const string ExpressionIndex = "by_expression";

    /// <summary>Projected payload column.</summary>
    private const string Payload = "payload";

    /// <summary>Uppercase lookup key.</summary>
    private const string UpperKey = "MIXED";

    /// <summary>Folded lookup key.</summary>
    private const string LowerKey = "mixed";

    /// <summary>Seeks compound expressions and explicit primary-key suffixes in physical order.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task CompoundExpressionsWithExplicitPrimarySuffix() => WithFileAsync(
        static command => command.CommandText =
            "PRAGMA page_size=512; CREATE TABLE records(tenant TEXT, id INTEGER, name TEXT, score INTEGER, payload TEXT,"
            + " PRIMARY KEY(tenant COLLATE NOCASE,id DESC)) WITHOUT ROWID;"
            + "CREATE INDEX by_expression ON records(lower(name) COLLATE NOCASE,abs(score) DESC,id DESC,tenant COLLATE NOCASE);"
            + "INSERT INTO records VALUES ('Unit',1,'MiXeD',-8,'one'),('UNIT',2,'mixed',8,'two'),"
            + "('Unit',3,'MIXED',-3,'three'),('Unit',4,'other',4,'four');"
            + "WITH RECURSIVE seq(i) AS (VALUES(10) UNION ALL SELECT i+1 FROM seq WHERE i<300)"
            + " INSERT INTO records SELECT 'Unit',i,'other',i,'filler' FROM seq;",
        static async snapshot =>
        {
            const int matches = 3;
            const long highScore = 8;
            const long lowScore = 3;
            const long thirdId = 3;
            const long absentId = 9;
            const long secondId = 2;
            var raw = await snapshot.SeekIndexAsync(ExpressionIndex, [UpperKey], CancellationToken.None).ToArrayAsync();
            await Assert.That(raw.Length).IsEqualTo(matches);
            await Assert.That(raw[0][0]).IsEqualTo(LowerKey);
            await Assert.That(raw[0][1]).IsEqualTo(highScore);
            await Assert.That(raw[0][2]).IsEqualTo(secondId);
            await Assert.That(raw[0][3]).IsEqualTo("UNIT");
            await Assert.That(raw[1][2]).IsEqualTo(1L);
            await Assert.That(raw[2][1]).IsEqualTo(lowScore);
            await Assert.That(raw[2][2]).IsEqualTo(thirdId);

            var named = await snapshot.ReadNamedIndexRangeAsync(ExpressionIndex, [LowerKey, highScore], [UpperKey, lowScore], CancellationToken.None).ToArrayAsync();
            await Assert.That(named.Length).IsEqualTo(matches);
            await Assert.That(named[0][Payload]).IsEqualTo("two");
            await Assert.That(named[1][Payload]).IsEqualTo("one");
            await Assert.That(named[2][Payload]).IsEqualTo("three");
            var exact = await snapshot.SeekNamedIndexAsync(ExpressionIndex, [UpperKey, highScore, 1L, "unit"], CancellationToken.None).SingleAsync();
            await Assert.That(exact["name"]).IsEqualTo("MiXeD");
            await Assert.That(exact["score"]).IsEqualTo(-highScore);
            var missing = await snapshot.SeekIndexAsync(ExpressionIndex, [LowerKey, highScore, absentId, "unit"], CancellationToken.None).ToArrayAsync();
            await Assert.That(missing.Length).IsEqualTo(0);
        });

    /// <summary>Nested expression terms preserve null keys and follow implicit primary locators.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task NestedExpressionsWithNull() => WithFileAsync(
        static command => command.CommandText =
            "CREATE TABLE records(id INTEGER PRIMARY KEY, name TEXT, score INTEGER, payload TEXT) WITHOUT ROWID;"
            + "CREATE INDEX by_nested ON records(coalesce(lower(name),NULL),abs(score) DESC);"
            + "INSERT INTO records VALUES (1,NULL,-2,'null'),(2,NULL,-5,'second'),(3,'x',1,'text');",
        static async snapshot =>
        {
            const int matches = 2;
            const long lowScore = 2;
            const long highScore = 5;
            const long secondId = 2;
            var raw = await snapshot.SeekIndexAsync("by_nested", [null], CancellationToken.None).ToArrayAsync();
            await Assert.That(raw.Length).IsEqualTo(matches);
            await Assert.That(raw[0][0]).IsNull();
            await Assert.That(raw[0][1]).IsEqualTo(highScore);
            await Assert.That(raw[0][2]).IsEqualTo(secondId);
            await Assert.That(raw[1][1]).IsEqualTo(lowScore);
            await Assert.That(raw[1][2]).IsEqualTo(1L);
            var named = await snapshot.SeekNamedIndexAsync("by_nested", [null], CancellationToken.None).ToArrayAsync();
            await Assert.That(named.Length).IsEqualTo(matches);
            await Assert.That(named[0][Payload]).IsEqualTo("second");
            await Assert.That(named[1][Payload]).IsEqualTo("null");
            await Assert.That(named[1]["name"]).IsNull();
        });

    /// <summary>Creates a provider file and opens it as a snapshot after closing SQLite.</summary>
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
