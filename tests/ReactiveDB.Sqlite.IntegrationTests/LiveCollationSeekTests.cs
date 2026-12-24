// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using Microsoft.Data.Sqlite;

namespace ReactiveDB.Tests;

/// <summary>Checks custom collation seeks against SQLite-generated pages.</summary>
public sealed class LiveCollationSeekTests
{
    /// <summary>Provider collation name.</summary>
    private const string Collation = "flip_ascii";

    /// <summary>Payload column name.</summary>
    private const string Payload = "payload";

    /// <summary>Primary table name.</summary>
    private const string Records = "records";

    /// <summary>Indexed expression name.</summary>
    private const string ExpressionIndex = "by_expression";

    /// <summary>Reverse collation controls multi-page primary ranges and can be registered after a failed lookup.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task ReversePrimaryRange() => WithFileAsync(
        static command => command.CommandText =
            "PRAGMA page_size=512; CREATE TABLE records(k TEXT COLLATE flip_ascii PRIMARY KEY, payload TEXT) WITHOUT ROWID;"
            + "WITH RECURSIVE seq(i) AS (VALUES(1) UNION ALL SELECT i+1 FROM seq WHERE i<1200)"
            + " INSERT INTO records SELECT CASE WHEN i%2=0 THEN printf('K%04d',i) ELSE printf('k%04d',i) END, printf('p%04d',i) FROM seq;",
        static async snapshot =>
        {
            await Assert.That(async () => await snapshot.SeekWithoutRowIdAsync(Records, ["k0750"], CancellationToken.None).ToArrayAsync())
                .Throws<NotSupportedException>();
            snapshot.RegisterCollation("FLIP_ASCII", CompareReverse);

            const int expected = 5;
            var raw = await snapshot.ReadWithoutRowIdRangeAsync(Records, ["k0750"], ["K0746"], CancellationToken.None).ToArrayAsync();
            await Assert.That(raw.Length).IsEqualTo(expected);
            await Assert.That(raw[0][0]).IsEqualTo("K0750");
            await Assert.That(raw[^1][0]).IsEqualTo("K0746");
            var named = await snapshot.ReadNamedWithoutRowIdRangeAsync(Records, ["K0750"], ["k0746"], CancellationToken.None).ToArrayAsync();
            await Assert.That(named.Length).IsEqualTo(expected);
            await Assert.That(named[0][Payload]).IsEqualTo("p0750");
            await Assert.That(named[^1][Payload]).IsEqualTo("p0746");
            var point = await snapshot.SeekNamedWithoutRowIdAsync(Records, ["K0749"], CancellationToken.None).SingleAsync();
            await Assert.That(point[Payload]).IsEqualTo("p0749");
        });

    /// <summary>Automatic unique and explicit expression indexes both use the registered comparison.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task UniqueAndExpressionIndexes() => WithFileAsync(
        static command => command.CommandText =
            "CREATE TABLE records(id INTEGER PRIMARY KEY, code TEXT COLLATE flip_ascii UNIQUE, name TEXT, payload TEXT);"
            + "CREATE INDEX by_expression ON records(lower(name) COLLATE flip_ascii, id DESC);"
            + "INSERT INTO records VALUES(1,'Alpha','MiXeD','one'),(2,'Bravo','mixed','two'),(3,'Charlie','other','three');",
        static async snapshot =>
        {
            snapshot.RegisterCollation("FLIP_ASCII", CompareReverse);
            var index = await snapshot.ReadSchemaAsync(CancellationToken.None).SingleAsync(static entry => entry.Type == "index" && entry.Sql is null);
            var unique = await snapshot.SeekIndexAsync(index.Name, ["aLPHA"], CancellationToken.None).SingleAsync();
            await Assert.That(unique[0]).IsEqualTo("Alpha");
            await Assert.That(unique[1]).IsEqualTo(1L);
            var uniqueNamed = await snapshot.SeekNamedIndexAsync(index.Name, ["bRAVO"], CancellationToken.None).SingleAsync();
            await Assert.That(uniqueNamed[Payload]).IsEqualTo("two");

            const int expected = 2;
            const long secondId = 2;
            var raw = await snapshot.SeekIndexAsync(ExpressionIndex, ["MIXED"], CancellationToken.None).ToArrayAsync();
            await Assert.That(raw.Length).IsEqualTo(expected);
            await Assert.That(raw[0][0]).IsEqualTo("mixed");
            await Assert.That(raw[0][1]).IsEqualTo(secondId);
            await Assert.That(raw[1][1]).IsEqualTo(1L);
            var named = await snapshot.SeekNamedIndexAsync(ExpressionIndex, ["Mixed"], CancellationToken.None).ToArrayAsync();
            await Assert.That(named.Length).IsEqualTo(expected);
            await Assert.That(named[0][Payload]).IsEqualTo("two");
            await Assert.That(named[1][Payload]).IsEqualTo("one");
        });

    /// <summary>Both the custom index entry and its target exist only in committed WAL frames.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task WalOnlyEntry()
    {
        const string suffix = "-wal";
        const string index = "by_code";
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var original = Path.Combine(directory.FullName, "writer.sqlite");
            var copy = Path.Combine(directory.FullName, "snapshot.sqlite");
            var options = new SqliteConnectionStringBuilder { DataSource = original, Pooling = false };
            await using (var writer = new SqliteConnection(options.ToString()))
            {
                await writer.OpenAsync(CancellationToken.None);
                writer.CreateCollation(Collation, CompareReverse);
                await LiveRealFixture.ExecuteAsync(writer, static command => command.CommandText =
                    "PRAGMA journal_mode=WAL; PRAGMA wal_autocheckpoint=0;"
                    + "CREATE TABLE records(code TEXT,payload TEXT);"
                    + "CREATE INDEX by_code ON records(code COLLATE flip_ascii);"
                    + "PRAGMA wal_checkpoint(TRUNCATE);");
                File.Copy(original, copy);
                await LiveRealFixture.ExecuteAsync(writer, static command => command.CommandText =
                    "INSERT INTO records VALUES('Mixed','committed');");
                File.Copy(original + suffix, copy + suffix);
            }

            await using var snapshot = await SqliteSnapshot.OpenWalAsync(copy, CancellationToken.None);
            snapshot.RegisterCollation(Collation, CompareReverse);
            var row = await snapshot.SeekNamedIndexAsync(index, ["mIxEd"], CancellationToken.None).SingleAsync();
            await Assert.That(row[Payload]).IsEqualTo("committed");
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Compares fixture ASCII keys in reverse, ignoring case.</summary>
    /// <param name="left">Left key.</param>
    /// <param name="right">Right key.</param>
    /// <returns>Reverse comparison.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int CompareReverse(string left, string right) => string.Compare(right, left, StringComparison.OrdinalIgnoreCase);

    /// <summary>Creates a provider file using the custom collation and opens an immutable snapshot.</summary>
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
                connection.CreateCollation(Collation, CompareReverse);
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
