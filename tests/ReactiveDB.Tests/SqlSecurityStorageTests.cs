// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using System.Text.Json;

using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Checks durable role catalogs and their format compatibility boundary.</summary>
public sealed class SqlSecurityStorageTests
{
    /// <summary>Creates the test principal.</summary>
    private const string CreateReader = "CREATE ROLE reader";

    /// <summary>Lets the role open a session.</summary>
    private const string GrantConnect = "GRANT CONNECT ON DATABASE reactivedb TO reader";

    /// <summary>Lets the role resolve relations in the default schema.</summary>
    private const string GrantUsage = "GRANT USAGE ON SCHEMA main TO reader";

    /// <summary>Test principal.</summary>
    private const string Reader = "reader";

    /// <summary>Persisted database catalog key.</summary>
    private const string Catalog = "reactivedb";

    /// <summary>Name of the exported table.</summary>
    private const string Entries = "entries";

    /// <summary>Persists a grant through replay, each checkpoint container and subsequent revocation.</summary>
    /// <param name="layout">Checkpoint container selection.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(3)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RecoversJournalAndCheckpoint(int layout) => WithPathAsync(async path =>
    {
        var token = CancellationToken.None;
        await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
        {
            _ = await database.ExecuteSqlAsync(CreateReader, token);
            _ = await database.ExecuteSqlAsync(GrantConnect, token);
        }

        await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
        {
            await Assert.That(database.Current.Definitions.Security.Allows(Reader, SqlSecurityObjectKind.Database, Catalog, SqlPrivilege.Connect)).IsTrue();
            await CheckpointAsync(database, layout);
        }

        await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
        {
            await Assert.That(database.Current.Definitions.Security.Allows(Reader, SqlSecurityObjectKind.Database, Catalog, SqlPrivilege.Connect)).IsTrue();
            _ = await database.ExecuteSqlAsync("REVOKE CONNECT ON DATABASE reactivedb FROM reader", token);
        }

        await using var reopened = await DatabaseFile.OpenAsync(path, new(), token);
        await Assert.That(reopened.Current.Definitions.Security.Allows(Reader, SqlSecurityObjectKind.Database, Catalog, SqlPrivilege.Connect)).IsFalse();
    });

    /// <summary>Catalogs without roles retain their original bytes, including after the last role is dropped.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task EmptySecurityPreservesLegacyPayload()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE ROLE disposable", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("DROP ROLE disposable", CancellationToken.None);
        var snapshot = database.Current;
        var definitions = snapshot.Definitions with { Security = SqlSecurityCatalog.Empty };
        DatabaseSnapshot legacy = new(snapshot.Version, snapshot.Tables, snapshot.CommitId) { Definitions = definitions };
        await Assert.That(Encode(snapshot)).IsEqualTo(Encode(legacy));
        await Assert.That(Encode(snapshot)).Contains(RecoveryFraming.ZoneCheckpoint);
    }

    /// <summary>Export retains permission identities; import rejects attaching those grants to preexisting objects.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ExportImportPreservesSecurity()
    {
        using var root = new TransferRoot();
        _ = await root.ExecuteAsync("CREATE TABLE entries (id INTEGER)");
        _ = await root.ExecuteAsync("INSERT INTO entries VALUES (7)");
        _ = await root.ExecuteAsync(CreateReader);
        _ = await root.ExecuteAsync(GrantConnect);
        _ = await root.ExecuteAsync(GrantUsage);
        _ = await root.ExecuteAsync("GRANT SELECT ON TABLE entries TO reader");
        _ = await root.ExecuteAsync("EXPORT DATABASE 'secured' (FORMAT JSON)");
        var restored = root.Create();
        _ = await restored.ExecuteSqlAsync("IMPORT DATABASE 'secured'", CancellationToken.None);
        var expected = root.Database.Current.Definitions.Security;
        var actual = restored.Current.Definitions.Security;
        await Assert.That(actual.Identity(SqlSecurityObjectKind.Table, Entries)).IsEqualTo(expected.Identity(SqlSecurityObjectKind.Table, Entries));
        await Assert.That(actual.Allows(Reader, SqlSecurityObjectKind.Table, Entries, SqlPrivilege.Select)).IsTrue();
        await Assert.That(await ReadAsync(restored.Current, "SELECT id FROM entries")).IsEqualTo("7");
        var occupied = root.Create();
        _ = await occupied.ExecuteSqlAsync("CREATE TABLE unrelated (id INTEGER)", CancellationToken.None);
        var version = occupied.Current.Version;
        await Assert.That(async () => await occupied.ExecuteSqlAsync("IMPORT DATABASE 'secured'", CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(occupied.Current.Version).IsEqualTo(version);
    }

    /// <summary>Rejects role entries in old payload versions and duplicate complete security records.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task SecurityEntriesRequireTheirVersion()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync(CreateReader, CancellationToken.None);
        var payload = Encode(database.Current);
        await Assert.That(payload).Contains(RecoveryFraming.SecurityCheckpoint);
        using var legacy = JsonDocument.Parse(payload.Replace(RecoveryFraming.SecurityCheckpoint, RecoveryFraming.IndexCheckpoint, StringComparison.Ordinal));
        await Assert.That(() => RecoveryFraming.Validate(legacy.RootElement, false, CancellationToken.None)).Throws<InvalidDataException>();
        using var current = JsonDocument.Parse(payload);
        var records = current.RootElement;
        var record = records[records.GetArrayLength() - 1].GetRawText();
        using var duplicate = JsonDocument.Parse($"{payload[..^1]},{record}]");
        await Assert.That(() => RecoveryFraming.Validate(duplicate.RootElement, false, CancellationToken.None)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects structurally invalid permission records before restoring a catalog.</summary>
    /// <param name="record">Serialized permission catalog.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("[]")]
    [Arguments("[0,[],[],[],[]]")]
    [Arguments("""[1,["reader"],[["reader"]],[],[]]""")]
    [Arguments("""[1,["reader"],[],[["local_owner","reader"]],[]]""")]
    [Arguments("""[1,["reader"],[],[],[["published"]]]""")]
    [Arguments("""[1,[],[],[],[["published","main"]]]""")]
    [Arguments("""[1,["reader"],[],[["local_owner","reader",999,"entries","01234567-89ab-cdef-0123-456789abcdef",2,false]],[]]""")]
    [Arguments("""[1,["reader"],[],[["local_owner","reader",2,"entries","01234567-89ab-cdef-0123-456789abcdef",999,false]],[]]""")]
    [Arguments("""[1,["reader"],[],[["local_owner","reader",2,"entries","00000000-0000-0000-0000-000000000000",2,false]],[]]""")]
    [Arguments("""[1,["reader"],[],[["local_owner","reader",2,"","01234567-89ab-cdef-0123-456789abcdef",2,false]],[]]""")]
    [Arguments("""[1,["reader"],[],[["reader","reader",2,"entries","01234567-89ab-cdef-0123-456789abcdef",2,false]],[]]""")]
    public async Task RejectsInvalidPermissionRecords(string record)
    {
        using var document = JsonDocument.Parse(record);
        await Assert.That(() => SqlSecurityCatalog.Read(document.RootElement)).Throws<InvalidDataException>();
    }

    /// <summary>Restores inherited permissions and a definer view without granting access to the view's source.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RestoresDefinerViewAndMembership() => WithPathAsync(async path =>
    {
        var token = CancellationToken.None;
        await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
        {
            _ = await database.ExecuteSqlAsync(CreateReader, token);
            _ = await database.ExecuteSqlAsync("CREATE ROLE guest", token);
            _ = await database.ExecuteSqlAsync("GRANT reader TO guest", token);
            _ = await database.ExecuteSqlAsync(GrantConnect, token);
            _ = await database.ExecuteSqlAsync(GrantUsage, token);
            _ = await database.ExecuteSqlAsync("CREATE TABLE entries (id INTEGER)", token);
            _ = await database.ExecuteSqlAsync("INSERT INTO entries VALUES (7)", token);
            _ = await database.ExecuteSqlAsync("CREATE VIEW published SQL SECURITY DEFINER AS SELECT id FROM entries", token);
            _ = await database.ExecuteSqlAsync("GRANT SELECT ON VIEW published TO reader", token);
            await database.CheckpointAsync(token);
        }

        await using var recovered = await DatabaseFile.OpenAsync(path, new(), token);
        var guest = recovered.OpenSqlSession("guest");
        var rows = await guest.QuerySql("SELECT id FROM published", token).ToArrayAsync(token);
        await Assert.That(rows.Length).IsEqualTo(1);
        const int persistedId = 7;
        await Assert.That(rows[0]["id"]).IsEqualTo(persistedId);
        await Assert.That(async () => await guest.QuerySql("SELECT id FROM entries", token).ToArrayAsync(token)).Throws<UnauthorizedAccessException>();
    });

    /// <summary>Rejects a catalog that assigns one grant identity to different objects.</summary>
    /// <param name="differentKind">Whether the second grant changes its target kind.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task RejectsSharedObjectIdentities(bool differentKind)
    {
        var database = new Database();
        var token = CancellationToken.None;
        _ = await database.ExecuteSqlAsync("CREATE TABLE first_entry (id INTEGER)", token);
        _ = await database.ExecuteSqlAsync("CREATE TABLE second_entry (id INTEGER)", token);
        _ = await database.ExecuteSqlAsync(CreateReader, token);
        _ = await database.ExecuteSqlAsync("GRANT SELECT ON TABLE first_entry TO reader", token);
        _ = await database.ExecuteSqlAsync(differentKind ? "GRANT USAGE ON SCHEMA main TO reader" : "GRANT SELECT ON TABLE second_entry TO reader", token);
        var security = database.Current.Definitions.Security;
        var first = security.Identity(SqlSecurityObjectKind.Table, "first_entry");
        var second = security.Identity(differentKind ? SqlSecurityObjectKind.Schema : SqlSecurityObjectKind.Table, differentKind ? "main" : "second_entry");
        var payload = Encode(database.Current).Replace(second.ToString(), first.ToString(), StringComparison.Ordinal);
        using var corrupted = JsonDocument.Parse(payload);
        await Assert.That(() => new DatabaseSchema().Read(corrupted.RootElement, token)).Throws<InvalidDataException>();
    }

    /// <summary>Serializes a checkpoint without physical framing.</summary>
    /// <param name="snapshot">Committed state.</param>
    /// <returns>UTF-8 recovery payload.</returns>
    private static string Encode(DatabaseSnapshot snapshot)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            new DatabaseSchema().Write(writer, snapshot, CancellationToken.None);
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    /// <summary>Compacts using the requested physical layout.</summary>
    /// <param name="database">File handle.</param>
    /// <param name="layout">Checkpoint selection.</param>
    /// <returns>Checkpoint completion.</returns>
    private static ValueTask CheckpointAsync(DatabaseFile database, int layout) => layout switch
    {
        0 => database.CheckpointAsync(CancellationToken.None),
        1 => database.CheckpointPagedAsync(CancellationToken.None),
        _ => database.CheckpointFormat3Async(CancellationToken.None),
    };
}
