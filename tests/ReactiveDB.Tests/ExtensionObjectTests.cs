// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Text.Json;

namespace ReactiveDB.Tests;

/// <summary>Checks versioned objects that extensions store in a database file.</summary>
public sealed class ExtensionObjectTests
{
    /// <summary>Owning extension.</summary>
    private const string Owner = "alpha";

    /// <summary>Stored object.</summary>
    private const string Model = "models/main";

    /// <summary>Second object.</summary>
    private const string Other = "other";

    /// <summary>Activates the owner.</summary>
    private const string Load = "LOAD alpha";

    /// <summary>Lists stored objects.</summary>
    private const string Catalog = "SELECT * FROM information_schema.extension_objects";

    /// <summary>Start of a payload without extension objects.</summary>
    private const string OldFormat = "[\"ReactiveDB/Checkpoint4\"";

    /// <summary>First payload.</summary>
    private static readonly byte[] First = [1, 2, 3];

    /// <summary>Second payload.</summary>
    private static readonly byte[] Second = [4, 5];

    /// <summary>Objects survive journal replay, checkpoints and removal in every checkpoint layout.</summary>
    /// <param name="layout">Zero for the default checkpoint, one for paged and two for format 3.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ObjectsAreRecovered(int layout) => WithPathAsync(async path =>
    {
        await using (var database = await OpenAsync(path, 1))
        {
            _ = await database.ExecuteSqlAsync("CREATE TABLE t(id INTEGER PRIMARY KEY)", CancellationToken.None);
            _ = await database.ExecuteSqlAsync(Load, CancellationToken.None);
            await WriteAsync(database, Model, First);
            await WriteAsync(database, Other, First);
        }

        await using (var database = await OpenAsync(path, 1))
        {
            await Assert.That(await ExtensionFixture.TextAsync(database.Current, Catalog)).IsEqualTo("alpha,models/main,1,3,False;alpha,other,1,3,False");
            _ = await database.ExecuteSqlAsync(Load, CancellationToken.None);
            await AssertPayloadAsync(database.Current, First, 1);
            await CheckpointAsync(database, layout);
            await WriteAsync(database, Model, Second);
            _ = await database.WriteAsync(
                static (transaction, _) =>
                {
                    if (!transaction.DropExtensionObject(Owner, Other) || transaction.DropExtensionObject(Owner, Other))
                    {
                        throw new InvalidOperationException();
                    }

                    return ValueTask.CompletedTask;
                },
                CancellationToken.None);
        }

        await using (var database = await OpenAsync(path, 1))
        {
            _ = await database.ExecuteSqlAsync(Load, CancellationToken.None);
            await AssertPayloadAsync(database.Current, Second, 1);
            await Assert.That(database.Current.ReadExtensionObject(Owner, Other)).IsNull();
            await CheckpointAsync(database, layout);
        }

        await using var last = await OpenAsync(path, 1);
        _ = await last.ExecuteSqlAsync(Load, CancellationToken.None);
        await AssertPayloadAsync(last.Current, Second, 1);
        await Assert.That(await ExtensionFixture.TextAsync(last.Current, Catalog)).IsEqualTo("alpha,models/main,1,2,True");
    });

    /// <summary>A file opens without its extension, keeps the bytes and refuses only access to the objects.</summary>
    /// <returns>Completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task MissingExtensionsKeepTheirObjects() => WithPathAsync(static async path =>
    {
        await using (var database = await OpenAsync(path, 1))
        {
            _ = await database.ExecuteSqlAsync("CREATE TABLE t(id INTEGER PRIMARY KEY)", CancellationToken.None);
            _ = await database.ExecuteSqlAsync(Load, CancellationToken.None);
            await WriteAsync(database, Model, First);
        }

        await using (var plain = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
        {
            await Assert.That(await ExtensionFixture.TextAsync(plain.Current, Catalog)).IsEqualTo("alpha,models/main,1,3,False");
            await RefusedAsync(() => plain.Current.ReadExtensionObject(Owner, Model), ExtensionErrorCode.NotBundled);
            await Assert.That(async () => await WriteAsync(plain, Model, Second)).Throws<ExtensionException>();
            _ = await plain.ExecuteSqlAsync("INSERT INTO t VALUES (1)", CancellationToken.None);
            await plain.CheckpointAsync(CancellationToken.None);
        }

        await using var restored = await OpenAsync(path, 1);
        await RefusedAsync(() => restored.Current.ReadExtensionObject(Owner, Model), ExtensionErrorCode.NotLoaded);
        _ = await restored.ExecuteSqlAsync(Load, CancellationToken.None);
        await AssertPayloadAsync(restored.Current, First, 1);
    });

    /// <summary>A newer extension reads and replaces old objects, and an older one refuses new objects.</summary>
    /// <returns>Completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task VersionsAreChecked() => WithPathAsync(static async path =>
    {
        const int newer = 2;
        await using (var database = await OpenAsync(path, 1))
        {
            _ = await database.ExecuteSqlAsync(Load, CancellationToken.None);
            await WriteAsync(database, Model, First);
        }

        await using (var database = await OpenAsync(path, newer, First))
        {
            _ = await database.ExecuteSqlAsync(Load, CancellationToken.None);
            await AssertPayloadAsync(database.Current, First, 1);
            await WriteAsync(database, Model, Second);
            await AssertPayloadAsync(database.Current, Second, newer);
        }

        await using (var older = await OpenAsync(path, 1))
        {
            _ = await older.ExecuteSqlAsync(Load, CancellationToken.None);
            await RefusedAsync(() => older.Current.ReadExtensionObject(Owner, Model), ExtensionErrorCode.StorageVersionUnsupported);
            await Assert.That(async () => await WriteAsync(older, Model, Second)).Throws<ExtensionException>();
            await Assert.That(await ExtensionFixture.TextAsync(older.Current, Catalog)).IsEqualTo("alpha,models/main,2,2,False");
        }

        await using var none = await OpenAsync(path, 0);
        _ = await none.ExecuteSqlAsync(Load, CancellationToken.None);
        await RefusedAsync(() => none.Current.ReadExtensionObject(Owner, Model), ExtensionErrorCode.StorageVersionUnsupported);
        await Assert.That(static () => ExtensionObjectStore.Find(SqlDefinitions.Empty, Owner, Model, 0)).Throws<ExtensionException>();
    });

    /// <summary>Failed transactions and savepoints do not keep staged objects, and names and sizes are checked.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ObjectsAreTransactional()
    {
        const int longest = 129;
        var database = Database.Create(Manifest(1, null));
        _ = await database.ExecuteSqlAsync(Load, CancellationToken.None);
        await Assert.That(async () => await database.WriteAsync(
            static (transaction, _) =>
            {
                transaction.WriteExtensionObject(Owner, Model, First);
                return transaction.ReadExtensionObject(Owner, Model) is null ? ValueTask.CompletedTask : throw new InvalidOperationException("rollback");
            },
            CancellationToken.None)).Throws<InvalidOperationException>().WithMessage("rollback");
        await Assert.That(database.Current.ReadExtensionObject(Owner, Model)).IsNull();
        foreach (var name in new[] { "with space", new string('a', longest), "\0" })
        {
            await Assert.That(() => database.Current.ReadExtensionObject(Owner, name)).Throws<ArgumentException>();
        }

        var oversized = new byte[ExtensionObject.MaximumPayloadBytes + 1];
        await Assert.That(async () => await database.WriteAsync(
            (transaction, _) =>
            {
                transaction.WriteExtensionObject(Owner, Model, oversized);
                return ValueTask.CompletedTask;
            },
            CancellationToken.None)).Throws<ArgumentException>();
        var detached = new DatabaseSnapshot(0, ImmutableDictionary<string, ITableState>.Empty);
        await RefusedAsync(() => detached.ReadExtensionObject(Owner, Model), ExtensionErrorCode.NotBundled);
        await Assert.That(await ExtensionFixture.TextAsync(detached, Catalog)).IsEmpty();
        var stored = SqlDefinitions.Empty with { ExtensionObjects = ExtensionObjectStore.Empty.Add("alpha/other", new(Owner, Other, 1, First)) };
        await Assert.That(stored.IsEmpty).IsFalse();
        var orphan = new DatabaseSnapshot(0, ImmutableDictionary<string, ITableState>.Empty) { Definitions = stored };
        await Assert.That(await ExtensionFixture.TextAsync(orphan, "SELECT available FROM information_schema.extension_objects")).IsEqualTo("False");
        await Assert.That(await ExtensionFixture.TextAsync(orphan, "SELECT * FROM information_schema.extensions")).IsEmpty();
    }

    /// <summary>A transaction lists its own staged objects.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task StagedObjectsAreListed()
    {
        var database = Database.Create(Manifest(1, null));
        _ = await database.ExecuteSqlAsync(Load, CancellationToken.None);
        var count = 0;
        _ = await database.WriteAsync(
            async (transaction, token) =>
            {
                transaction.WriteExtensionObject(Owner, Model, First);
                await foreach (var row in transaction.QuerySql(Catalog, token))
                {
                    count += (bool)row["available"]! ? 1 : 0;
                }
            },
            CancellationToken.None);
        await Assert.That(count).IsEqualTo(1);
    }

    /// <summary>Only a catalog with objects uses the new payload versions, and removing the last object restores the old one.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task FormatChangesOnlyWithObjects()
    {
        var schema = new DatabaseSchema();
        var database = Database.Create(Manifest(1, null));
        await Assert.That(Payload(schema, database.Current)).StartsWith(OldFormat);
        _ = await database.ExecuteSqlAsync(Load, CancellationToken.None);
        await Assert.That(Payload(schema, database.Current)).StartsWith(OldFormat);
        _ = await database.WriteAsync(
            static (transaction, _) =>
            {
                transaction.WriteExtensionObject(Owner, Model, First);
                return ValueTask.CompletedTask;
            },
            CancellationToken.None);
        await Assert.That(Payload(schema, database.Current)).StartsWith("[\"ReactiveDB/Checkpoint11\"").And.Contains("[\"\\u0000extension\",\"alpha/models/main\",1,\"AQID\"]");
        _ = await database.WriteAsync(
            static (transaction, _) => transaction.DropExtensionObject(Owner, Model) ? ValueTask.CompletedTask : throw new InvalidOperationException(),
            CancellationToken.None);
        await Assert.That(Payload(schema, database.Current)).StartsWith(OldFormat);
    }

    /// <summary>Damaged entries are refused before the catalog is rebuilt.</summary>
    /// <param name="tag">Payload version.</param>
    /// <param name="entries">Catalog entries.</param>
    /// <param name="valid">Expected decision.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("Checkpoint11", "[\"\\u0000extension\",\"a/b\",1,\"AQID\"]", true)]
    [Arguments("Checkpoint10", "[\"\\u0000extension\",\"a/b\",1,\"AQID\"]", false)]
    [Arguments("Checkpoint11", "[\"\\u0000extension\",\"a/b\"]", false)]
    [Arguments("Checkpoint11", "[5,1]", false)]
    [Arguments("Checkpoint11", "[\"\\u0000extension\"]", false)]
    [Arguments("Checkpoint11", "[\"\\u0000extension\",1,1,\"AQID\"]", false)]
    [Arguments("Checkpoint11", "[\"\\u0000extension\",\"ab\",1,\"AQID\"]", false)]
    [Arguments("Checkpoint11", "[\"\\u0000extension\",\"/b\",1,\"AQID\"]", false)]
    [Arguments("Checkpoint11", "[\"\\u0000extension\",\"A/b\",1,\"AQID\"]", false)]
    [Arguments("Checkpoint11", "[\"\\u0000extension\",\"aB/b\",1,\"AQID\"]", false)]
    [Arguments("Checkpoint11", "[\"\\u0000extension\",\"a/\",1,\"AQID\"]", false)]
    [Arguments("Checkpoint11", "[\"\\u0000extension\",\"a/b c\",1,\"AQID\"]", false)]
    [Arguments("Checkpoint11", "[\"\\u0000extension\",\"a/b\",0,\"AQID\"]", false)]
    [Arguments("Checkpoint11", "[\"\\u0000extension\",\"a/b\",1.5,\"AQID\"]", false)]
    [Arguments("Checkpoint11", "[\"\\u0000extension\",\"a/b\",\"1\",\"AQID\"]", false)]
    [Arguments("Checkpoint11", "[\"\\u0000extension\",\"a/b\",1,5]", false)]
    [Arguments("Checkpoint11", "[\"\\u0000extension\",\"a/b\",1,\"?\"]", false)]
    [Arguments("Checkpoint11", "[\"\\u0000extension\",\"a/b\",1,\"AQID\",1]", false)]
    [Arguments("Checkpoint11", "[\"\\u0000extension\",\"a/b\",1,\"AQID\"],[\"\\u0000extension\",\"a/b\",1,\"AQID\"]", false)]
    [Arguments("Checkpoint11", "[\"\\u0000extension\",\"a/b\",1,\"AQID\"],[\"\\u0000extension\",\"a/B\",1,\"\"]", true)]
    public async Task DamagedEntriesAreRefused(string tag, string entries, bool valid)
    {
        using var document = JsonDocument.Parse($"[\"ReactiveDB/{tag}\",1,\"00000000-0000-0000-0000-000000000001\",\"2025b\",{entries}]");
        if (valid)
        {
            await Assert.That(RecoveryFraming.Validate(document.RootElement, false, CancellationToken.None)).IsGreaterThan(0);
            return;
        }

        await Assert.That(() => RecoveryFraming.Validate(document.RootElement, false, CancellationToken.None)).Throws<InvalidDataException>();
    }

    /// <summary>Writes the current checkpoint payload.</summary>
    /// <param name="schema">Serialization schema.</param>
    /// <param name="snapshot">Catalog.</param>
    /// <returns>JSON payload.</returns>
    private static string Payload(DatabaseSchema schema, DatabaseSnapshot snapshot)
    {
        using var output = new MemoryStream();
        using (var writer = new Utf8JsonWriter(output))
        {
            schema.Write(writer, snapshot, CancellationToken.None);
        }

        return System.Text.Encoding.UTF8.GetString(output.ToArray());
    }

    /// <summary>Publishes a checkpoint in one of the layouts.</summary>
    /// <param name="database">Open database.</param>
    /// <param name="layout">Layout number.</param>
    /// <returns>Completion.</returns>
    private static ValueTask CheckpointAsync(DatabaseFile database, int layout) => layout switch
    {
        0 => database.CheckpointAsync(CancellationToken.None),
        1 => database.CheckpointPagedAsync(CancellationToken.None),
        _ => database.CheckpointFormat3Async(CancellationToken.None),
    };

    /// <summary>Stores one object.</summary>
    /// <param name="database">Open database.</param>
    /// <param name="name">Object name.</param>
    /// <param name="payload">Payload.</param>
    /// <returns>Completion.</returns>
    private static async Task WriteAsync(DatabaseFile database, string name, byte[] payload) =>
        _ = await database.WriteAsync(
            (transaction, _) =>
            {
                transaction.WriteExtensionObject(Owner, name, payload);
                return ValueTask.CompletedTask;
            },
            CancellationToken.None);

    /// <summary>Checks the stored model.</summary>
    /// <param name="snapshot">Catalog.</param>
    /// <param name="payload">Expected payload.</param>
    /// <param name="version">Expected version.</param>
    /// <returns>Completion.</returns>
    private static async Task AssertPayloadAsync(DatabaseSnapshot snapshot, byte[] payload, int version)
    {
        var stored = snapshot.ReadExtensionObject(Owner, Model)!;
        await Assert.That(stored.Payload.Span.SequenceEqual(payload)).IsTrue();
        await Assert.That(stored.Version).IsEqualTo(version);
        await Assert.That(stored.ExtensionName).IsEqualTo(Owner);
        await Assert.That(stored.ObjectName).IsEqualTo(Model);
    }

    /// <summary>Checks a refusal.</summary>
    /// <param name="read">Refused operation.</param>
    /// <param name="code">Expected reason.</param>
    /// <returns>Completion.</returns>
    private static async Task RefusedAsync(Func<ExtensionObject?> read, ExtensionErrorCode code)
    {
        var error = await Assert.That(read).Throws<ExtensionException>();
        await Assert.That(error!.Code).IsEqualTo(code);
        await Assert.That(error.ExtensionName).IsEqualTo(Owner);
        await Assert.That(error.Phase).IsEqualTo(ExtensionPhase.Storage);
    }

    /// <summary>Creates a manifest with the owner.</summary>
    /// <param name="version">Storage version.</param>
    /// <param name="expected">Payload that the activation must find, or null.</param>
    /// <returns>Manifest.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static ApplicationExtensionManifest Manifest(int version, byte[]? expected) => new ApplicationExtensionManifest().Register(
        new ApplicationExtension(
            Owner,
            ExtensionFixture.Version,
            [],
            (context, _) => expected is null || context.ReadObject(Model)!.Payload.Span.SequenceEqual(expected)
                ? ValueTask.FromResult(new ApplicationExtensionServices())
                : throw new InvalidOperationException()) { StorageVersion = version });

    /// <summary>Opens a file with the owner.</summary>
    /// <param name="path">Database path.</param>
    /// <param name="version">Storage version.</param>
    /// <param name="expected">Payload that the activation must find, or null.</param>
    /// <returns>Open database.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static ValueTask<DatabaseFile> OpenAsync(string path, int version, byte[]? expected = null) =>
        DatabaseFile.OpenAsync(path, new(), new DatabaseFileOptions { Extensions = Manifest(version, expected) }, CancellationToken.None);

    /// <summary>Runs a test in its own directory.</summary>
    /// <param name="run">Test body.</param>
    /// <returns>Completion.</returns>
    private static async Task WithPathAsync(Func<string, Task> run)
    {
        var directory = Directory.CreateTempSubdirectory("reactivedb-objects-");
        try
        {
            await run(Path.Combine(directory.FullName, "database.dbrx"));
        }
        finally
        {
            directory.Delete(true);
        }
    }
}
