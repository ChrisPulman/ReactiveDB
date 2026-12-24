// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Microsoft.Data.Sqlite;

namespace ReactiveDB.Tests;

/// <summary>Checks grouped index keys and their primary-key locators against SQLite.</summary>
public sealed class LiveGroupedKeyTests
{
    /// <summary>Composite primary storage order.</summary>
    private const string StorageKey = " PRIMARY KEY(device,id DESC)) WITHOUT ROWID;";

    /// <summary>First source payload.</summary>
    private const string FirstPayload = "one";

    /// <summary>Grouped arithmetic key.</summary>
    private const string GroupedIndex = "by_grouped";

    /// <summary>Folded expression key.</summary>
    private const string FoldedIndex = "by_folded";

    /// <summary>Constant expression key.</summary>
    private const string LiteralIndex = "by_literal";

    /// <summary>Source payload column.</summary>
    private const string Payload = "payload";

    /// <summary>Normalized device key.</summary>
    private const string LookupDevice = "unit";

    /// <summary>Grouped arithmetic and a grouped primary column retain their ordering and collation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task GroupedArithmeticAndPrimaryColumn() => WithFileAsync(
        static command => command.CommandText =
            "CREATE TABLE records(device TEXT COLLATE NOCASE, id INTEGER, tick INTEGER, label TEXT, payload TEXT,"
            + StorageKey
            + "CREATE INDEX by_grouped ON records(((tick + 1)*2) DESC, ((device)));"
            + "INSERT INTO records VALUES ('Unit',1,5,'Alpha','one'),('UNIT',2,5,'ALPHA','two'),"
            + "('Unit',3,2,'Beta','three'),('other',1,5,'Alpha','other');",
        static async snapshot =>
        {
            const int matches = 2;
            const long highKey = 12;
            const long lowerKey = 6;
            const long firstId = 1;
            const long secondId = 2;
            const int compositeWidth = 3;
            var raw = await snapshot.SeekIndexAsync(GroupedIndex, [highKey, LookupDevice], CancellationToken.None).ToArrayAsync();
            await Assert.That(raw.Length).IsEqualTo(matches);
            await Assert.That(raw[0].Count).IsEqualTo(compositeWidth);
            await Assert.That(raw[0][0]).IsEqualTo(highKey);
            await Assert.That(raw[0][1]).IsEqualTo("UNIT");
            await Assert.That(raw[0][2]).IsEqualTo(secondId);
            await Assert.That(raw[1][2]).IsEqualTo(firstId);

            var exact = await snapshot.SeekNamedIndexAsync(GroupedIndex, [highKey, LookupDevice], CancellationToken.None).LastAsync();
            await Assert.That(exact[Payload]).IsEqualTo(FirstPayload);
            var lower = await snapshot.SeekNamedIndexAsync(GroupedIndex, [lowerKey, LookupDevice], CancellationToken.None).SingleAsync();
            await Assert.That(lower[Payload]).IsEqualTo("three");
        });

    /// <summary>Grouped functions with explicit collation and grouped primary columns use the correct suffix.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task GroupedFunctionAndPrimaryColumn() => WithFileAsync(
        static command => command.CommandText =
            "CREATE TABLE records(device TEXT COLLATE NOCASE, id INTEGER, label TEXT, payload TEXT,"
            + StorageKey
            + "CREATE INDEX by_folded ON records(((lower(label))) COLLATE NOCASE, ((device)));"
            + "INSERT INTO records VALUES ('Unit',1,'Alpha','one'),('UNIT',2,'ALPHA','two'),"
            + "('Unit',3,'Beta','three');",
        static async snapshot =>
        {
            const int matches = 2;
            const long firstId = 1;
            const long secondId = 2;
            const int compositeWidth = 3;
            var raw = await snapshot.SeekIndexAsync(FoldedIndex, ["ALPHA", LookupDevice], CancellationToken.None).ToArrayAsync();
            await Assert.That(raw.Length).IsEqualTo(matches);
            await Assert.That(raw[0].Count).IsEqualTo(compositeWidth);
            await Assert.That(raw[0][0]).IsEqualTo("alpha");
            await Assert.That(raw[0][2]).IsEqualTo(secondId);
            await Assert.That(raw[1][2]).IsEqualTo(firstId);
            var exact = await snapshot.SeekNamedIndexAsync(FoldedIndex, ["ALPHA", LookupDevice], CancellationToken.None).LastAsync();
            await Assert.That(exact[Payload]).IsEqualTo(FirstPayload);
        });

    /// <summary>Grouped numeric and null literals remain searchable index keys.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task GroupedLiteralKeys() => WithFileAsync(
        static command => command.CommandText =
            "CREATE TABLE records(device TEXT COLLATE NOCASE, id INTEGER, payload TEXT,"
            + StorageKey
            + "CREATE INDEX by_literal ON records(((42)), ((NULL)), ((device)));"
            + "INSERT INTO records VALUES ('Unit',1,'one'),('UNIT',2,'two'),('other',1,'other');",
        static async snapshot =>
        {
            const int matches = 2;
            const long numericKey = 42;
            const long firstId = 1;
            const long secondId = 2;
            const int literalWidth = 4;
            var raw = await snapshot.SeekIndexAsync(LiteralIndex, [numericKey, null, LookupDevice], CancellationToken.None).ToArrayAsync();
            await Assert.That(raw.Length).IsEqualTo(matches);
            await Assert.That(raw[0].Count).IsEqualTo(literalWidth);
            await Assert.That(raw[0][0]).IsEqualTo(numericKey);
            await Assert.That(raw[0][1]).IsNull();
            await Assert.That(raw[0][3]).IsEqualTo(secondId);
            await Assert.That(raw[1][3]).IsEqualTo(firstId);
            var exact = await snapshot.SeekNamedIndexAsync(LiteralIndex, [numericKey, null, LookupDevice], CancellationToken.None).LastAsync();
            await Assert.That(exact[Payload]).IsEqualTo(FirstPayload);
        });

    /// <summary>Writes the fixture before opening an immutable snapshot.</summary>
    /// <param name="setup">Provider commands.</param>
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
