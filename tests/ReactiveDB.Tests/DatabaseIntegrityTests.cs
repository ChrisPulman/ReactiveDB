// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies offline inspection preserves durable files.</summary>
public sealed class DatabaseIntegrityTests
{
    /// <summary>Checks validation, exclusive ownership, replay, and corruption.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ChecksOfflineFiles()
    {
        const int expectedId = 7;
        var directory = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), Path.GetRandomFileName())).FullName;
        var path = Path.Combine(directory, "catalog.dbrx");
        try
        {
            await Assert.That(static async () => await DatabaseIntegrity.CheckAsync(null!, new(), CancellationToken.None)).Throws<ArgumentNullException>();
            await Assert.That(async () => await DatabaseIntegrity.CheckAsync(path, null!, CancellationToken.None)).Throws<ArgumentNullException>();
            using var canceled = new CancellationTokenSource();
            await canceled.CancelAsync();
            await Assert.That(async () => await DatabaseIntegrity.CheckAsync(path, new(), canceled.Token)).Throws<OperationCanceledException>();
            await Assert.That(async () => await DatabaseIntegrity.CheckAsync(Path.Combine(directory, "absent"), new(), CancellationToken.None)).Throws<FileNotFoundException>();
            await Assert.That(File.Exists(Path.Combine(directory, "absent.dbrx"))).IsFalse();
            var bare = Path.Combine(directory, "bare");
            await File.WriteAllBytesAsync(bare, []);
            await Assert.That(async () => await DatabaseIntegrity.CheckAsync(bare, new(), CancellationToken.None)).Throws<InvalidDataException>();
            File.Delete(bare);
            _ = Directory.CreateDirectory($"{bare}.wal");
            await Assert.That(async () => await DatabaseIntegrity.CheckAsync(bare, new(), CancellationToken.None)).Throws<FileNotFoundException>();
            long version;
            await using (var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
            {
                _ = await database.ExecuteSqlAsync("CREATE TABLE items (id INTEGER PRIMARY KEY)", CancellationToken.None);
                _ = await database.ExecuteSqlAsync("INSERT INTO items VALUES (7)", CancellationToken.None);
                version = database.Current.Version;
                await Assert.That(async () => await DatabaseIntegrity.CheckAsync(path, new(), CancellationToken.None)).Throws<IOException>();
            }

            var bytes = await File.ReadAllBytesAsync(path);
            var snapshot = await DatabaseIntegrity.CheckAsync(path, new(), CancellationToken.None);
            await Assert.That(snapshot.Version).IsEqualTo(version);
            var row = await snapshot.QuerySql("SELECT id FROM items", CancellationToken.None).SingleAsync();
            await Assert.That(row["id"]).IsEqualTo(expectedId);
            await Assert.That(Convert.ToHexString(await File.ReadAllBytesAsync(path))).IsEqualTo(Convert.ToHexString(bytes));
            bytes[0] ^= 1;
            await File.WriteAllBytesAsync(path, bytes);
            await Assert.That(async () => await DatabaseIntegrity.CheckAsync(path, new(), CancellationToken.None)).Throws<InvalidDataException>();
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
