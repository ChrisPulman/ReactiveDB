// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises persistence of database catalogs and snapshots.</summary>
public sealed class FileRoundTripTests
{
    /// <summary>Second row key.</summary>
    private const int Two = 2;

    /// <summary>Second database version.</summary>
    private const long TwoVersions = 2L;

    /// <summary>Third row key.</summary>
    private const int Three = 3;

    /// <summary>Fourth row key.</summary>
    private const int Four = 4;

    /// <summary>First persisted table.</summary>
    private static readonly TableDefinition<int, int> First = new TableDefinition<int, int>("first", static row => row).WithColumn("id", static row => row);

    /// <summary>Second persisted table.</summary>
    private static readonly TableDefinition<int, int> Second = new TableDefinition<int, int>("second", static row => row).WithColumn("id", static row => row);

    /// <summary>Empty persisted table.</summary>
    private static readonly TableDefinition<int, int> Empty = new("empty", static row => row);

    /// <summary>Checks that committed tables, versions and SQL queries survive reopening.</summary>
    /// <returns>The test task.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task CommittedCatalogRoundTrips() =>
        WithPathAsync(static async path =>
        {
            var schema = CreateSchema();
            long databaseVersion;
            long firstVersion;
            long secondVersion;
            await using (var database = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None))
            {
                _ = await database.WriteAsync(
                    static async (transaction, token) =>
                    {
                        _ = await transaction.Create(First).InsertAsync([1, Two], token);
                        _ = await transaction.Create(Second).InsertAsync([Three], token);
                        _ = transaction.Create(Empty);
                    },
                    CancellationToken.None);
                _ = await database.WriteAsync(
                    static async (transaction, token) =>
                    {
                        _ = await transaction.Open(First).InsertAsync([Four], token);
                    },
                    CancellationToken.None);
                databaseVersion = database.Current.Version;
                firstVersion = database.Current.Open(First).Current.Version;
                secondVersion = database.Current.Open(Second).Current.Version;
            }

            await using var restored = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None);
            await Assert.That(restored.Current.Version).IsEqualTo(databaseVersion);
            await Assert.That(restored.Current.Open(First).Current.Version).IsEqualTo(firstVersion);
            await Assert.That(restored.Current.Open(Second).Current.Version).IsEqualTo(secondVersion);
            await Assert.That(restored.Current.Open(First).Current.Rows.Count).IsEqualTo(Three);
            await Assert.That(restored.Current.Open(First).Current.Rows[Four]).IsEqualTo(Four);
            await Assert.That(restored.Current.Open(Second).Current.Rows[Three]).IsEqualTo(Three);
            await Assert.That(restored.Current.Open(Empty).Current.Rows.IsEmpty).IsTrue();
            await Assert.That((await restored.Current.QuerySql("SELECT COUNT(*) AS n FROM first", CancellationToken.None).SingleAsync())["n"]).IsEqualTo((long)Three);
            await Assert.That((await restored.Current.QuerySql("SELECT COUNT(*) AS n FROM second", CancellationToken.None).SingleAsync())["n"]).IsEqualTo(1L);
        });

    /// <summary>Checks that a dropped table remains absent after reopening.</summary>
    /// <returns>The test task.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task DroppedTableStaysAbsent() =>
        WithPathAsync(static async path =>
        {
            var schema = CreateSchema();
            await using (var database = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None))
            {
                _ = await database.WriteAsync(
                    static (transaction, token) =>
                    {
                        _ = transaction.Create(First);
                        _ = transaction.Create(Empty);
                        return ValueTask.CompletedTask;
                    },
                    CancellationToken.None);
                _ = await database.WriteAsync(
                    static (transaction, token) =>
                    {
                        transaction.Drop(First.Name);
                        return ValueTask.CompletedTask;
                    },
                    CancellationToken.None);
            }

            await using var restored = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None);
            await Assert.That(restored.Current.Names).DoesNotContain(First.Name);
            await Assert.That(restored.Current.Open(Empty).Current.Rows.IsEmpty).IsTrue();
            await Assert.That(() => restored.Current.Open(First)).Throws<KeyNotFoundException>();
        });

    /// <summary>Checks invalid bytes are rejected when opening a database.</summary>
    /// <returns>The test task.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task CorruptFileIsRejected() =>
        WithPathAsync(static async path =>
        {
            await File.WriteAllBytesAsync(path, [0, 1, Two, Three]);
            await Assert.That(async () =>
            {
                await using var ignored = await DatabaseFile.OpenAsync(path, CreateSchema(), CancellationToken.None);
            }).Throws<InvalidDataException>();
        });

    /// <summary>Checks that every stored table requires a registered definition.</summary>
    /// <returns>The test task.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task MissingRegistrationIsRejected() =>
        WithPathAsync(static async path =>
        {
            await using (var database = await DatabaseFile.OpenAsync(path, CreateSchema(), CancellationToken.None))
            {
                _ = await database.WriteAsync(
                    static (transaction, token) =>
                    {
                        _ = transaction.Create(First);
                        _ = transaction.Create(Second);
                        return ValueTask.CompletedTask;
                    },
                    CancellationToken.None);
            }

            var incomplete = new DatabaseSchema().Register(First, StorageJsonContext.Default.Int32Array);
            await Assert.That(async () =>
            {
                await using var ignored = await DatabaseFile.OpenAsync(path, incomplete, CancellationToken.None);
            }).Throws<InvalidOperationException>();
        });

    /// <summary>Checks that one database file cannot be opened twice concurrently.</summary>
    /// <returns>The test task.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ConcurrentOpenIsRejected() =>
        WithPathAsync(static async path =>
        {
            var schema = CreateSchema();
            await using var database = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None);
            await Assert.That(async () =>
            {
                await using var ignored = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None);
            }).Throws<IOException>();
        });

    /// <summary>Replays changes over a checkpoint created before commit identities were stored.</summary>
    /// <returns>The test task.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task LegacyCheckpointAcceptsJournal() =>
        WithPathAsync(static async path =>
        {
            var bytes = """["ReactiveDB/1",1,["first",1,[1]]]"""u8.ToArray();
            var digest = System.Security.Cryptography.SHA256.HashData(bytes);
            await File.WriteAllBytesAsync(path, [.. digest, .. bytes]);
            await using (var database = await DatabaseFile.OpenAsync(path, CreateSchema(), CancellationToken.None))
            {
                _ = await database.WriteAsync(
                    static async (transaction, token) =>
                    {
                        _ = await transaction.Open(First).InsertAsync([Two], token);
                    },
                    CancellationToken.None);
            }

            await using var reopened = await DatabaseFile.OpenAsync(path, CreateSchema(), CancellationToken.None);
            var rows = reopened.Current.Open(First).Current.Rows;
            await Assert.That(rows[1]).IsEqualTo(1);
            await Assert.That(rows[Two]).IsEqualTo(Two);
        });

    /// <summary>Rejects invalid checkpoints even when the checksum matches.</summary>
    /// <param name="json">Malformed checkpoint payload.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("[\"ReactiveDB/2\",1]")]
    [Arguments("[\"ReactiveDB/1\",1,[\"sales\",\"id INTEGER PRIMARY KEY\",1,[[\"1\",\"extra\"]]]]")]
    [Arguments("[\"ReactiveDB/1\",1,[\"first\",1,null]]")]
    [Arguments("[\"ReactiveDB/1\",1,[\"first\",1,[1,1]]]")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task MalformedCheckpoint(string json) =>
        WithPathAsync(async path =>
        {
            var bytes = System.Text.Encoding.UTF8.GetBytes(json);
            var digest = System.Security.Cryptography.SHA256.HashData(bytes);
            await File.WriteAllBytesAsync(path, [.. digest, .. bytes]);
            await Assert.That(async () =>
            {
                await using var rejected = await DatabaseFile.OpenAsync(path, CreateSchema(), CancellationToken.None);
            }).Throws<InvalidDataException>();
        });

    /// <summary>Completes pending observers and releases the file on disposal.</summary>
    /// <returns>The test task.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ClosingFinishesWatch() =>
        WithPathAsync(static async path =>
        {
            var database = await DatabaseFile.OpenAsync(path, CreateSchema(), CancellationToken.None);
            await using var watch = database.WatchAsync(CancellationToken.None).GetAsyncEnumerator();
            await Assert.That(await watch.MoveNextAsync()).IsTrue();
            var pending = watch.MoveNextAsync();
            await database.DisposeAsync();
            await Assert.That(await pending).IsFalse();
            await using var reopened = await DatabaseFile.OpenAsync(path, CreateSchema(), CancellationToken.None);
            await Assert.That(reopened.Current.Version).IsEqualTo(0L);
        });

    /// <summary>Verifies a serialization failure preserves the old database, and detects later corruption.</summary>
    /// <returns>The test task.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task FailedSerializationAndCorruptPayload() =>
        WithPathAsync(static async path =>
        {
            var schema = new DatabaseSchema().Register(First, StorageJsonContext.Default.Int32Array);
            await using (var database = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None))
            {
                _ = await database.WriteAsync(
                    static async (transaction, token) =>
                    {
                        _ = await transaction.Create(First).InsertAsync([1], token);
                    },
                    CancellationToken.None);
                await Assert.That(async () => await database.WriteAsync(
                    static (transaction, token) =>
                    {
                        transaction.Drop(First.Name);
                        _ = transaction.Create(Second);
                        return ValueTask.CompletedTask;
                    },
                    CancellationToken.None)).Throws<InvalidOperationException>();
                await Assert.That(database.Current.Version).IsEqualTo(1L);
            }

            await using (var restored = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None))
            {
                await Assert.That(restored.Current.Open(First).Current.Rows[1]).IsEqualTo(1);
            }

            var bytes = await File.ReadAllBytesAsync(path);
            bytes[^1] ^= 1;
            await File.WriteAllBytesAsync(path, bytes);
            await Assert.That(async () =>
            {
                await using var rejected = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None);
            }).Throws<InvalidDataException>();
        });

    /// <summary>Opens new extensionless paths using the default database extension and shared lock.</summary>
    /// <returns>The test task.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ExtensionlessPathUsesDefaultExtension() =>
        WithPathAsync(static async path =>
        {
            var stem = Path.Combine(Path.GetDirectoryName(path)!, "newdatabase");
            await Assert.That(DatabaseFile.FileExtension).IsEqualTo(".dbrx");
            var actual = stem + DatabaseFile.FileExtension;
            var schema = CreateSchema();
            await using (var database = await DatabaseFile.OpenAsync(stem, schema, CancellationToken.None))
            {
                await Assert.That(async () =>
                {
                    await using var duplicate = await DatabaseFile.OpenAsync(actual, schema, CancellationToken.None);
                }).Throws<IOException>();
                _ = await database.WriteAsync(
                    static (transaction, token) =>
                    {
                        _ = transaction.Create(Empty);
                        return ValueTask.CompletedTask;
                    },
                    CancellationToken.None);
                _ = await database.WriteAsync(static (transaction, token) => ValueTask.CompletedTask, CancellationToken.None);
            }

            await Assert.That(File.Exists(actual)).IsTrue();
            await Assert.That(File.Exists(stem)).IsFalse();
            await Assert.That(Directory.Exists($"{actual}.wal")).IsTrue();
            await using var restored = await DatabaseFile.OpenAsync(stem, schema, CancellationToken.None);
            await Assert.That(restored.Current.Version).IsEqualTo(TwoVersions);
        });

    /// <summary>Preserves existing extensionless checkpoints and their journals.</summary>
    /// <returns>The test task.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ExistingExtensionlessPathRemainsReadable() =>
        WithPathAsync(static async path =>
        {
            var stem = Path.Combine(Path.GetDirectoryName(path)!, "existing");
            var schema = CreateSchema();
            await using (var database = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None))
            {
                _ = await database.WriteAsync(
                    static (transaction, token) =>
                    {
                        _ = transaction.Create(Empty);
                        return ValueTask.CompletedTask;
                    },
                    CancellationToken.None);
                _ = await database.WriteAsync(static (transaction, token) => ValueTask.CompletedTask, CancellationToken.None);
            }

            File.Move(path, stem);
            CopyJournal(path, stem);
            await using var restored = await DatabaseFile.OpenAsync(stem, schema, CancellationToken.None);
            await Assert.That(restored.Current.Version).IsEqualTo(TwoVersions);
            await Assert.That(File.Exists(stem + DatabaseFile.FileExtension)).IsFalse();
        });

    /// <summary>Rejects an extensionless journal when its checkpoint is missing.</summary>
    /// <returns>The test task.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ExtensionlessOrphanJournalIsRejected() =>
        WithPathAsync(static async path =>
        {
            var stem = Path.Combine(Path.GetDirectoryName(path)!, "orphan");
            await using (var database = await DatabaseFile.OpenAsync(path, CreateSchema(), CancellationToken.None))
            {
                _ = await database.WriteAsync(static (transaction, token) => ValueTask.CompletedTask, CancellationToken.None);
                _ = await database.WriteAsync(static (transaction, token) => ValueTask.CompletedTask, CancellationToken.None);
            }

            CopyJournal(path, stem);
            await Assert.That(async () =>
            {
                await using var ignored = await DatabaseFile.OpenAsync(stem, CreateSchema(), CancellationToken.None);
            }).Throws<InvalidDataException>();
        });

    /// <summary>Uses an explicitly supplied extension unchanged.</summary>
    /// <returns>The test task.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ExplicitExtensionIsPreserved() =>
        WithPathAsync(static async path =>
        {
            var custom = Path.ChangeExtension(path, ".custom");
            await using (var database = await DatabaseFile.OpenAsync(custom, CreateSchema(), CancellationToken.None))
            {
                _ = await database.WriteAsync(
                    static (transaction, token) =>
                    {
                        _ = transaction.Create(Empty);
                        return ValueTask.CompletedTask;
                    },
                    CancellationToken.None);
            }

            await Assert.That(File.Exists(custom)).IsTrue();
            await Assert.That(File.Exists(custom + DatabaseFile.FileExtension)).IsFalse();
        });

    /// <summary>Copies closed journal segments without renaming a Windows directory under inspection.</summary>
    /// <param name="source">Original database path.</param>
    /// <param name="destination">Extensionless database path.</param>
    private static void CopyJournal(string source, string destination)
    {
        var target = Directory.CreateDirectory($"{destination}.wal");
        foreach (var segment in Directory.EnumerateFiles($"{source}.wal"))
        {
            File.Copy(segment, Path.Combine(target.FullName, Path.GetFileName(segment)));
        }
    }

    /// <summary>Creates registrations used by the tests.</summary>
    /// <returns>The schema.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static DatabaseSchema CreateSchema() => new DatabaseSchema()
        .Register(First, StorageJsonContext.Default.Int32Array)
        .Register(Second, StorageJsonContext.Default.Int32Array)
        .Register(Empty, StorageJsonContext.Default.Int32Array);

    /// <summary>Runs a test with an isolated temporary database path.</summary>
    /// <param name="action">The test action.</param>
    /// <returns>The test task.</returns>
    private static async Task WithPathAsync(Func<string, Task> action)
    {
        var directory = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        _ = Directory.CreateDirectory(directory);
        try
        {
            await action(Path.Combine(directory, "database.dbrx"));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
