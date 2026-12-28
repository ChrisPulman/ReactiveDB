// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks role authorization through the encrypted file lifecycle.</summary>
public sealed class SqlSecurityEncryptedStorageTests
{
    /// <summary>Reads the protected relation as an authenticated principal.</summary>
    private const string ReadSecrets = "SELECT id FROM secrets";

    /// <summary>Replays grants, checkpoints them and retains revocations through key rotation.</summary>
    /// <param name="layout">Checkpoint format.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments((int)CheckpointLayout.Legacy)]
    [Arguments((int)CheckpointLayout.Paged)]
    [Arguments((int)CheckpointLayout.Format3)]
    public async Task ReopenAndRotationRetainAuthorization(int layout)
    {
        using var fixture = new EncryptedFixture();
        using var ring = EncryptedFixture.Ring();
        await using (var database = await EncryptedFixture.OpenAsync(fixture.Database, ring))
        {
            await SeedAsync(database);
        }

        await using (var database = await EncryptedFixture.OpenAsync(fixture.Database, ring))
        {
            await VerifyAsync(database, true);
            await EncryptedFixture.CheckpointAsync(database, layout);
            ring.Rotate(EncryptedFixture.SecondKey, EncryptedFixture.Key(EncryptedFixture.SecondSeed));
            await database.RotateWrappingKeyAsync(CancellationToken.None);
            await VerifyAsync(database, true);
            _ = await database.ExecuteSqlAsync("REVOKE SELECT ON TABLE secrets FROM readers", CancellationToken.None);
            await database.RotateDataKeyAsync(CancellationToken.None);
            await VerifyAsync(database, false);
        }

        await using var reopened = await EncryptedFixture.OpenAsync(fixture.Database, ring);
        await VerifyAsync(reopened, false);
        await Assert.That(reopened.EncryptionStatus!.Value.KeyId).IsEqualTo(EncryptedFixture.SecondKey);
    }

    /// <summary>A protected backup retains inherited grants and independent denials after restoration.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task BackupRestoreRetainsAuthorization()
    {
        using var fixture = new EncryptedFixture();
        using var ring = EncryptedFixture.Ring();
        var backup = Path.Combine(fixture.Root, "backup.dbrx");
        var restored = Path.Combine(fixture.Root, "restored.dbrx");
        await using (var database = await EncryptedFixture.OpenAsync(fixture.Database, ring))
        {
            await SeedAsync(database);
            await DatabaseBackup.WriteAsync(database.Current, backup, new(), ring, CancellationToken.None);
            _ = await database.ExecuteSqlAsync("REVOKE readers FROM reader", CancellationToken.None);
            await VerifyAsync(database, false);
        }

        await using (var stream = File.OpenRead(backup))
        {
            await DatabaseRestore.RestoreAsync(stream, restored, new(), ring, CancellationToken.None);
        }

        await using (var database = await EncryptedFixture.OpenAsync(restored, ring))
        {
            await VerifyAsync(database, true);
            _ = await database.ExecuteSqlAsync("REVOKE SELECT ON TABLE secrets FROM readers", CancellationToken.None);
        }

        await using var reopened = await EncryptedFixture.OpenAsync(restored, ring);
        await VerifyAsync(reopened, false);
    }

    /// <summary>Explicit SQL export and import retain role identities in an encrypted destination.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ExportImportRetainsAuthorization()
    {
        using var fixture = new EncryptedFixture();
        using var ring = EncryptedFixture.Ring();
        var destination = Path.Combine(fixture.Root, "imported.dbrx");
        await using (var source = await EncryptedFixture.OpenAsync(fixture.Database, ring))
        {
            await SeedAsync(source);
            source.FileTransferRoot = fixture.Root;
            var reader = source.OpenSqlSession("reader");
            await Assert.That(async () => await reader.ExecuteSqlAsync("EXPORT DATABASE 'denied' (FORMAT JSON)", CancellationToken.None))
                .Throws<UnauthorizedAccessException>();
            await Assert.That(Directory.Exists(Path.Combine(fixture.Root, "denied"))).IsFalse();
            _ = await source.ExecuteSqlAsync("EXPORT DATABASE 'transfer' (FORMAT JSON)", CancellationToken.None);
            await using var imported = await EncryptedFixture.OpenAsync(destination, ring);
            imported.FileTransferRoot = fixture.Root;
            _ = await imported.ExecuteSqlAsync("IMPORT DATABASE 'transfer'", CancellationToken.None);
            await VerifyAsync(imported, true);
            await Assert.That(imported.Current.Definitions.Security.Identity(SqlSecurityObjectKind.Table, "secrets"))
                .IsEqualTo(source.Current.Definitions.Security.Identity(SqlSecurityObjectKind.Table, "secrets"));
        }

        await using var reopened = await EncryptedFixture.OpenAsync(destination, ring);
        await VerifyAsync(reopened, true);
        await Assert.That(reopened.EncryptionStatus.HasValue).IsTrue();
    }

    /// <summary>Creates an inherited read grant and an independent connected role.</summary>
    /// <param name="database">Encrypted database.</param>
    /// <returns>Seed completion.</returns>
    private static async Task SeedAsync(DatabaseFile database)
    {
        await EncryptedFixture.SeedAsync(database);
        foreach (var statement in new[]
        {
            "CREATE ROLE reader",
            "CREATE ROLE readers",
            "CREATE ROLE outsider",
            "GRANT CONNECT ON DATABASE reactivedb TO reader, outsider",
            "GRANT USAGE ON SCHEMA main TO reader, outsider",
            "GRANT SELECT ON TABLE secrets TO readers",
            "GRANT readers TO reader",
        })
        {
            _ = await database.ExecuteSqlAsync(statement, CancellationToken.None);
        }
    }

    /// <summary>Checks owner data, effective membership and an unrelated denied principal.</summary>
    /// <param name="database">Recovered or live database.</param>
    /// <param name="allowed">Expected inherited read permission.</param>
    /// <returns>Verification completion.</returns>
    private static async Task VerifyAsync(DatabaseFile database, bool allowed)
    {
        await Assert.That(await EncryptedFixture.CountAsync(database.Current)).IsEqualTo(EncryptedFixture.SeededRows);
        var reader = database.OpenSqlSession("reader");
        if (allowed)
        {
            await Assert.That(await reader.QuerySql(ReadSecrets, CancellationToken.None).CountAsync()).IsEqualTo(EncryptedFixture.SeededRows);
        }
        else
        {
            await Assert.That(async () => await reader.QuerySql(ReadSecrets, CancellationToken.None).CountAsync()).Throws<UnauthorizedAccessException>();
        }

        var outsider = database.OpenSqlSession("outsider");
        await Assert.That(async () => await outsider.QuerySql(ReadSecrets, CancellationToken.None).CountAsync()).Throws<UnauthorizedAccessException>();
    }
}
