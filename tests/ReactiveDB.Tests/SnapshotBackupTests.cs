// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises standalone snapshot recovery.</summary>
public sealed class SnapshotBackupTests
{
    /// <summary>Backup file stem.</summary>
    private const string BackupName = "backup";

    /// <summary>Restores SQL and typed data while the source advances.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task RecoversCapturedCommit()
    {
        var directory = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), Path.GetRandomFileName())).FullName;
        var rows = new TableDefinition<int, int>("typed", static value => value);
        var schema = new DatabaseSchema().Register(rows, StorageJsonContext.Default.Int32Array);
        try
        {
            await using var source = await DatabaseFile.OpenAsync(Path.Combine(directory, "source"), schema, CancellationToken.None);
            _ = await source.WriteAsync(async (transaction, token) => { _ = await transaction.Create(rows).InsertAsync([1], token); }, CancellationToken.None);
            _ = await source.ExecuteSqlAsync("CREATE TABLE items (id INTEGER PRIMARY KEY)", CancellationToken.None);
            _ = await source.ExecuteSqlAsync("INSERT INTO items VALUES (1)", CancellationToken.None);
            var captured = source.Current;
            var backup = DatabaseBackup.WriteAsync(captured, Path.Combine(directory, BackupName), schema, CancellationToken.None).AsTask();
            _ = await source.ExecuteSqlAsync("INSERT INTO items VALUES (2)", CancellationToken.None);
            await backup;
            await using var restored = await DatabaseFile.OpenAsync(Path.Combine(directory, BackupName), schema, CancellationToken.None);
            await Assert.That(restored.Current.Version).IsEqualTo(captured.Version);
            await Assert.That(restored.Current.Open(rows).Current.Rows.Count).IsEqualTo(1);
            await Assert.That((await restored.Current.QuerySql("SELECT id FROM items", CancellationToken.None).SingleAsync())["id"]).IsEqualTo(1);
            await Assert.That(async () => await DatabaseBackup.WriteAsync(captured, Path.Combine(directory, "backup.dbrx"), schema, CancellationToken.None)).Throws<IOException>();
            using var cancelled = new CancellationTokenSource();
            await cancelled.CancelAsync();
            await Assert.That(async () => await DatabaseBackup.WriteAsync(captured, Path.Combine(directory, "cancelled"), schema, cancelled.Token)).Throws<OperationCanceledException>();
            await Assert.That(Directory.GetFiles(directory, "*.tmp").Length).IsEqualTo(0);
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    /// <summary>Rejects invalid inputs before staging.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task RejectsInvalidArguments()
    {
        var snapshot = new Database().Current;
        await Assert.That(static async () => await DatabaseBackup.WriteAsync(null!, BackupName, new(), CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(async () => await DatabaseBackup.WriteAsync(snapshot, null!, new(), CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(async () => await DatabaseBackup.WriteAsync(snapshot, " ", new(), CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(async () => await DatabaseBackup.WriteAsync(snapshot, BackupName, null!, CancellationToken.None)).Throws<ArgumentNullException>();
    }
}
