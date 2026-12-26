// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;
using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Preserves named type identities and declarations across recovery boundaries.</summary>
public sealed class SqlNamedTypeStorageTests
{
    /// <summary>Base alias name.</summary>
    private const string Amount = "amount";

    /// <summary>DDL-13 keeps enum identities, keys and generated values across both recovery paths.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task EnumRecoveryAsync() => WithPathAsync(static async path =>
    {
        const string query = "SELECT CAST(p AS VARCHAR) FROM jobs ORDER BY p";
        const string key = "priority";
        Guid identity;
        var token = CancellationToken.None;
        await using (var file = await DatabaseFile.OpenAsync(path, new(), token))
        {
            _ = await file.ExecuteSqlAsync("CREATE TABLE seed (i INTEGER)", token);
            _ = await file.ExecuteBatchAsync(
                """
                CREATE TYPE priority AS ENUM ('low', 'high');
                CREATE TYPE ranking AS priority;
                CREATE TABLE jobs (p priority PRIMARY KEY, copy ranking GENERATED ALWAYS AS (CAST(p AS ranking)));
                INSERT INTO jobs (p) VALUES ('high'), ('low');
                """, token);
            identity = file.Current.Definitions.Types[key].Id;
            await Assert.That(async () => await file.ExecuteSqlAsync("INSERT INTO jobs (p) VALUES ('low')", token)).Throws<InvalidOperationException>();
        }

        await using (var replay = await DatabaseFile.OpenAsync(path, new(), token))
        {
            await Assert.That(replay.Current.Definitions.Types[key].Id).IsEqualTo(identity);
            await Assert.That(await ReadAsync(replay.Current, query)).IsEqualTo("low,high");
            await Assert.That(await ReadAsync(replay.Current, "SELECT enum_code(copy) FROM jobs ORDER BY p")).IsEqualTo("0,1");
            await Assert.That(async () => await replay.ExecuteSqlAsync("DROP TYPE priority RESTRICT", token)).Throws<InvalidOperationException>();
            await replay.CheckpointAsync(token);
        }

        await using var restored = await DatabaseFile.OpenAsync(path, new(), token);
        await Assert.That(restored.Current.Definitions.Types[key].Id).IsEqualTo(identity);
        await Assert.That(await ReadAsync(restored.Current, query)).IsEqualTo("low,high");
        await Assert.That(async () => await restored.ExecuteSqlAsync("INSERT INTO jobs (p) VALUES ('bad')", token)).Throws<FormatException>();
    });

    /// <summary>Round-trips dependent types, generated declarations and values through both recovery paths.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RecoverDependentTypesAsync() => WithPathAsync(static async path =>
    {
        Guid identity;
        await using (var database = await DatabaseFile.OpenAsync(path, new(), default))
        {
            _ = await database.ExecuteSqlAsync("CREATE TABLE seed (i INTEGER)", default);
            _ = await database.ExecuteBatchAsync(
                "CREATE TYPE amount AS INTEGER; CREATE TYPE total AS amount; "
                + "CREATE MACRO typed(x) AS CAST(x AS total); CREATE TABLE items(value total); INSERT INTO items VALUES (7)", default);
            identity = database.Current.Definitions.Types[Amount].Id;
            var segment = Path.Combine($"{path}.wal", $"{database.Current.Version:D20}.wal");
            await Assert.That(await CatalogFormatGateTests.TagAsync(segment)).IsEqualTo(RecoveryFraming.ObjectJournal);
        }

        await using (var replayed = await DatabaseFile.OpenAsync(path, new(), default))
        {
            await Assert.That(replayed.Current.Definitions.Types["AMOUNT"].Id).IsEqualTo(identity);
            await Assert.That(await ReadAsync(replayed.Current, "SELECT typed(value) FROM items")).IsEqualTo("7");
            _ = await replayed.ExecuteSqlAsync("CREATE TYPE extra AS total", default);
            _ = await replayed.ExecuteSqlAsync("INSERT INTO items VALUES (8)", default);
            await replayed.CheckpointAsync(default);
        }

        await Assert.That(await CatalogFormatGateTests.TagAsync(path)).IsEqualTo(RecoveryFraming.ObjectCheckpoint);
        await using var reopened = await DatabaseFile.OpenAsync(path, new(), default);
        await Assert.That(reopened.Current.Definitions.Types[Amount].Id).IsEqualTo(identity);
        await Assert.That(await ReadAsync(reopened.Current, "SELECT typed(value) FROM items ORDER BY value")).IsEqualTo("7,8");
    });

    /// <summary>The final removal is replayed with the feature version and later checkpoints use the ordinary version.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task DropReturnsToOrdinaryFormatAsync() => WithPathAsync(static async path =>
    {
        await using (var database = await DatabaseFile.OpenAsync(path, new(), default))
        {
            _ = await database.ExecuteSqlAsync("CREATE TYPE amount AS INTEGER", default);
            await database.CheckpointAsync(default);
            _ = await database.ExecuteSqlAsync("DROP TYPE amount", default);
            var segment = Path.Combine($"{path}.wal", $"{database.Current.Version:D20}.wal");
            await Assert.That(await CatalogFormatGateTests.TagAsync(segment)).IsEqualTo(RecoveryFraming.TypeJournal);
        }

        await using var replayed = await DatabaseFile.OpenAsync(path, new(), default);
        await Assert.That(replayed.Current.Definitions.IsEmpty).IsTrue();
        await replayed.CheckpointAsync(default);
        await Assert.That(await CatalogFormatGateTests.TagAsync(path)).IsEqualTo(RecoveryFraming.ZoneCheckpoint);
    });

    /// <summary>A replacement at one commit preserves the new identity on replay.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RecreateAtOneCommitAsync() => WithPathAsync(static async path =>
    {
        Guid identity;
        await using (var database = await DatabaseFile.OpenAsync(path, new(), default))
        {
            _ = await database.ExecuteSqlAsync("CREATE TYPE amount AS INTEGER", default);
            await database.CheckpointAsync(default);
            var old = database.Current.Definitions.Types[Amount].Id;
            _ = await database.ExecuteBatchAsync("BEGIN; DROP TYPE amount; CREATE TYPE amount AS VARCHAR; COMMIT", default);
            identity = database.Current.Definitions.Types[Amount].Id;
            await Assert.That(identity).IsNotEqualTo(old);
        }

        await using var replayed = await DatabaseFile.OpenAsync(path, new(), default);
        await Assert.That(replayed.Current.Definitions.Types[Amount].Id).IsEqualTo(identity);
        await Assert.That(replayed.Current.Definitions.Types[Amount].Definition).IsEqualTo("VARCHAR");
    });

    /// <summary>Rejects malformed, duplicate, inaccessible and unresolved stored type declarations.</summary>
    /// <param name="entry">Invalid named type record.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("[\"\\u0000type\",\"amount\",\"invalid\",\"INTEGER\"]")]
    [Arguments("[\"\\u0000type\",\" \",\"00000000-0000-0000-0000-000000000001\",\"INTEGER\"]")]
    [Arguments("[\"\\u0000type\",\"amount\",\"00000000-0000-0000-0000-000000000001\"]")]
    [Arguments("[\"\\u0000type\",\"amount\",\"00000000-0000-0000-0000-000000000001\",null]")]
    [Arguments("[\"\\u0000type\",\"amount\",\"00000000-0000-0000-0000-000000000001\",\"missing_type\"]")]
    [Arguments("[\"\\u0000type\",\"temp\\u2040amount\",\"00000000-0000-0000-0000-000000000001\",\"INTEGER\"]")]
    [Arguments("[\"\\u0000type\",\"missing\\u2040amount\",\"00000000-0000-0000-0000-000000000001\",\"INTEGER\"]")]
    [Arguments("[\"\\u0000type\",\"amount\",\"00000000-0000-0000-0000-000000000001\",\"INTEGER\"],[\"\\u0000type\",\"AMOUNT\",\"00000000-0000-0000-0000-000000000002\",\"VARCHAR\"]")]
    public async Task RejectMalformedTypeAsync(string entry)
    {
        using var document = JsonDocument.Parse($"[\"ReactiveDB/Checkpoint6\",1,\"00000000-0000-0000-0000-000000000001\",\"{SqlZoneRules.Version}\",{entry}]");
        await Assert.That(() => new DatabaseSchema().Read(document.RootElement, default)).Throws<InvalidDataException>();
    }

    /// <summary>Earlier payload versions reject named type entries instead of accepting an unversioned extension.</summary>
    /// <param name="journal">Whether to validate a journal envelope.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task RequiresFeatureVersionAsync(bool journal)
    {
        var prefix = journal
            ? "\"ReactiveDB/WAL4\",1,\"00000000-0000-0000-0000-000000000001\",\"00000000-0000-0000-0000-000000000002\""
            : "\"ReactiveDB/Checkpoint5\",1,\"00000000-0000-0000-0000-000000000001\"";
        using var document = JsonDocument.Parse($"[{prefix},\"{SqlZoneRules.Version}\",[\"\\u0000type\",\"amount\",\"00000000-0000-0000-0000-000000000001\",\"INTEGER\"]]");
        await Assert.That(() => RecoveryFraming.Validate(document.RootElement, journal, default)).Throws<InvalidDataException>();
    }
}
