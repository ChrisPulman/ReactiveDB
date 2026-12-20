// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks that multi-file imports recover from durable rows without reopening their sources.</summary>
public sealed class SqlCopyListRecoveryTests
{
    /// <summary>Journal replay and checkpoint recovery retain only the successful import.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task RecoversImportedRowsAfterSourcesAreDeleted()
    {
        const long expectedRows = 3;
        using var root = new TransferRoot();
        var path = root.Combine("copy.dbrx");
        var token = CancellationToken.None;
        await File.WriteAllTextAsync(root.Combine("first.csv"), "id\n1\n2\n", token);
        await File.WriteAllTextAsync(root.Combine("second.csv"), "id\n3\n", token);
        await File.WriteAllTextAsync(root.Combine("staged.csv"), "id\n4\n", token);
        await File.WriteAllTextAsync(root.Combine("invalid.csv"), "id\ninvalid\n", token);
        await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
        {
            database.FileTransferRoot = root.Path;
            _ = await database.ExecuteSqlAsync("CREATE TABLE t (id INTEGER PRIMARY KEY)", token);
            await Assert.That(await database.ExecuteSqlAsync("COPY t FROM ['first.csv', 'second.csv'] (HEADER true)", token)).IsEqualTo(expectedRows);
            var version = database.Current.Version;
            await Assert.That(async () => await database.ExecuteSqlAsync("COPY t FROM ['staged.csv', 'invalid.csv'] (HEADER true)", token)).Throws<FormatException>();
            await Assert.That(database.Current.Version).IsEqualTo(version);
            await VerifyAsync(database);
        }

        File.Delete(root.Combine("first.csv"));
        File.Delete(root.Combine("second.csv"));
        File.Delete(root.Combine("staged.csv"));
        File.Delete(root.Combine("invalid.csv"));
        await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
        {
            await VerifyAsync(database);
            await database.CheckpointAsync(token);
        }

        await using var restored = await DatabaseFile.OpenAsync(path, new(), token);
        await VerifyAsync(restored);
    }

    /// <summary>Checks committed rows and the absence of rows staged by the failed import.</summary>
    /// <param name="database">Durable database to inspect.</param>
    /// <returns>Verification completion.</returns>
    private static async Task VerifyAsync(DatabaseFile database) =>
        await Assert.That(await TransferRoot.RowsAsync(database.Current, "SELECT id FROM t ORDER BY id"))
            .IsEquivalentTo(["id=Int32:1;", "id=Int32:2;", "id=Int32:3;"]);
}
