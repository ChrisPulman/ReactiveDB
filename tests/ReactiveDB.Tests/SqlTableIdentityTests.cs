// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB.Tests;

/// <summary>OPS-04 durable table object identities.</summary>
public sealed class SqlTableIdentityTests
{
    /// <summary>Creation changes identity while writes, alters and failed statements preserve it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RecreatedTableChangesIdentity()
    {
        const int columnCount = 3;
        const int secondOrdinal = 2;
        const string ordinalPosition = "ordinal_position";
        var db = new Database();
        var token = CancellationToken.None;
        await SqlCatalogTestHelpers.SetupAsync(db, "CREATE TABLE items (id INTEGER PRIMARY KEY, label TEXT DEFAULT 'x', quantity INTEGER DEFAULT 1)");
        var old = db.Current;
        var identity = await IdentityAsync(old);
        await Assert.That(identity).IsGreaterThan(0);
        await Assert.That(async () => await db.ExecuteSqlAsync("CREATE TABLE items (id INTEGER)", token)).Throws<InvalidOperationException>();
        await SqlCatalogTestHelpers.SetupAsync(db, "CREATE TABLE aaa (id INTEGER); INSERT INTO items (id) VALUES (1); CREATE INDEX labels ON items (label); "
            + "UPDATE items SET label = 'y'; ALTER TABLE items ADD extra INTEGER; ALTER TABLE items ALTER COLUMN label SET DEFAULT 'z'");
        await Assert.That(await IdentityAsync(db.Current)).IsEqualTo(identity);
        var columns = await old.QuerySql("SELECT ordinal_position, column_default FROM information_schema.columns WHERE table_name = 'items' ORDER BY ordinal_position", token).ToArrayAsync(token);
        await Assert.That(columns.Length).IsEqualTo(columnCount);
        await Assert.That(columns[0][ordinalPosition]).IsEqualTo(1);
        await Assert.That(columns[1][ordinalPosition]).IsEqualTo(secondOrdinal);
        await Assert.That(columns[2][ordinalPosition]).IsEqualTo(columnCount);
        await Assert.That(columns[1]["column_default"]).IsEqualTo("'x'");
        await SqlCatalogTestHelpers.SetupAsync(db, "DROP TABLE items; CREATE TABLE items (id INTEGER)");
        await Assert.That(await IdentityAsync(db.Current)).IsNotEqualTo(identity);
        await Assert.That(await IdentityAsync(old)).IsEqualTo(identity);
        await Assert.That(async () => await db.ExecuteSqlAsync("DROP TABLE missing", token)).Throws<KeyNotFoundException>();
    }

    /// <summary>Journal replay and checkpoint reopen keep the same identity.</summary>
    /// <param name="checkpoint">Whether to checkpoint before reopen.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task IdentitySurvivesRecovery(bool checkpoint)
    {
        using var root = new TransferRoot();
        var path = root.Combine("identity.dbrx");
        var token = CancellationToken.None;
        long identity;
        await using (var db = await DatabaseFile.OpenAsync(path, new(), token))
        {
            _ = await db.ExecuteBatchAsync("CREATE TABLE anchor (id INTEGER)", token);
            await db.CheckpointAsync(token);
            _ = await db.ExecuteBatchAsync("CREATE TABLE items (id INTEGER PRIMARY KEY); INSERT INTO items VALUES (1); CREATE INDEX ids ON items (id); INSERT INTO items VALUES (2)", token);
            identity = await IdentityAsync(db.Current);
            if (checkpoint)
            {
                await db.CheckpointAsync(token);
            }
        }

        await using var restored = await DatabaseFile.OpenAsync(path, new(), token);
        await Assert.That(await IdentityAsync(restored.Current)).IsEqualTo(identity);
        _ = await restored.ExecuteBatchAsync("DROP TABLE items; CREATE TABLE items (id INTEGER)", token);
        await Assert.That(await IdentityAsync(restored.Current)).IsNotEqualTo(identity);
    }

    /// <summary>Legacy table records receive repeatable identities and malformed persisted identities fail.</summary>
    /// <param name="metadata">Optional stored index metadata.</param>
    /// <param name="valid">Whether the identity is valid.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("", true)]
    [Arguments(",[{\"table_oid\":42}]", true)]
    [Arguments(",[{\"table_oid\":0}]", false)]
    [Arguments(",[{\"table_oid\":-1}]", false)]
    [Arguments(",[{\"table_oid\":\"bad\"}]", false)]
    public async Task StoredIdentityValidation(string metadata, bool valid)
    {
        using var document = JsonDocument.Parse($"[\"items\",\"id INTEGER\",0,[]{metadata}]");
        if (!valid)
        {
            await Assert.That(() => new DatabaseSchema().Read(Wrap(document.RootElement), CancellationToken.None)).Throws<InvalidDataException>();
            return;
        }

        var first = SqlTableStorage.Read(document.RootElement, false, CancellationToken.None);
        var second = SqlTableStorage.Read(document.RootElement, false, CancellationToken.None);
        await Assert.That(first.ObjectId).IsEqualTo(second.ObjectId);
        await Assert.That(first.ObjectId).IsGreaterThan(0);
    }

    /// <summary>Legacy generated declarations keep their established format until identity-bearing tables are created.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LegacyGeneratedTableKeepsDeclarationFormat()
    {
        const string declaration = "id INTEGER, calculated INTEGER GENERATED ALWAYS AS (id + 1) VIRTUAL";
        using var document = JsonDocument.Parse($"[\"ReactiveDB/1\",0,[\"items\",\"{declaration}\",0,[]]]");
        var schema = new DatabaseSchema();
        var snapshot = schema.Read(document.RootElement, CancellationToken.None);
        await using var stream = new MemoryStream();
        await using (var writer = new Utf8JsonWriter(stream))
        {
            schema.Write(writer, snapshot, CancellationToken.None);
        }

        using var stored = JsonDocument.Parse(stream.ToArray());
        await Assert.That(stored.RootElement[0].GetString()).IsEqualTo(RecoveryFraming.DeclarationCheckpoint);
        var restored = schema.Read(stored.RootElement, CancellationToken.None);
        await Assert.That(await IdentityAsync(restored)).IsEqualTo(await IdentityAsync(snapshot));
        var transaction = new DatabaseTransaction(restored, true);
        _ = await transaction.ExecuteSqlAsync("INSERT INTO items(id) VALUES (1)", CancellationToken.None);
        var after = transaction.Freeze();
        stream.SetLength(0);
        stream.Position = 0;
        await using (var writer = new Utf8JsonWriter(stream))
        {
            schema.WriteChanges(writer, transaction, after, CancellationToken.None);
        }

        using var journal = JsonDocument.Parse(stream.ToArray());
        await Assert.That(journal.RootElement[0].GetString()).IsEqualTo(RecoveryFraming.DeclarationJournal);
        var replayed = schema.Replay(journal.RootElement, restored, CancellationToken.None);
        await Assert.That(await IdentityAsync(replayed)).IsEqualTo(await IdentityAsync(snapshot));
    }

    /// <summary>Adds a generated column to an identity-free table and replays the resulting declaration.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task AlterLegacyTable()
    {
        using var document = JsonDocument.Parse("""["ReactiveDB/1",0,["items","id INTEGER",0,[]]]""");
        var schema = new DatabaseSchema();
        var before = schema.Read(document.RootElement, default);
        var transaction = new DatabaseTransaction(before, true);
        _ = await transaction.ExecuteSqlAsync("ALTER TABLE items ADD doubled INTEGER GENERATED ALWAYS AS (id * 2) VIRTUAL", default);
        await using var stream = new MemoryStream();
        await using (var writer = new Utf8JsonWriter(stream))
        {
            schema.WriteChanges(writer, transaction, transaction.Freeze(), default);
        }

        using var journal = JsonDocument.Parse(stream.ToArray());
        await Assert.That(journal.RootElement[0].GetString()).IsEqualTo(RecoveryFraming.DeclarationJournal);
        await Assert.That(await IdentityAsync(schema.Replay(journal.RootElement, before, default))).IsEqualTo(await IdentityAsync(before));
    }

    /// <summary>Wraps a table record in a legacy readable checkpoint.</summary>
    /// <param name="entry">Table record.</param>
    /// <returns>Independent JSON root.</returns>
    private static JsonElement Wrap(JsonElement entry)
    {
        using var document = JsonDocument.Parse($"[\"ReactiveDB/1\",0,{entry.GetRawText()}]");
        return document.RootElement.Clone();
    }

    /// <summary>Reads the native identifier for the test table.</summary>
    /// <param name="snapshot">Captured database.</param>
    /// <returns>Object identifier.</returns>
    private static async Task<long> IdentityAsync(DatabaseSnapshot snapshot)
    {
        var row = await snapshot.QuerySql("SELECT table_oid FROM reactivedb_tables() WHERE table_name = 'items'", CancellationToken.None).SingleAsync();
        return (long)row["table_oid"]!;
    }
}
