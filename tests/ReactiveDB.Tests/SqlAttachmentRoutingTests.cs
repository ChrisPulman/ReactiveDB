// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks mutation routing and recovery boundaries.</summary>
public sealed class SqlAttachmentRoutingTests
{
    /// <summary>Exercises qualified targets with modifiers and reserved internal-looking names.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RoutesQualifiedTargets()
    {
        var token = CancellationToken.None;
        await using var connection = new DatabaseConnection(new Database());
        await connection.AttachAsync("archive", new Database(), false, token);
        _ = await connection.ExecuteSqlAsync("CREATE TABLE __rx_catalog_0 (id INT)", token);
        _ = await connection.ExecuteSqlAsync("CREATE TABLE IF NOT EXISTS archive.t (id INT)", token);
        _ = await connection.ExecuteSqlAsync("INSERT INTO archive.t VALUES (1)", token);
        var row = await connection.QuerySql("SELECT id FROM archive.t", token).SingleAsync();
        await Assert.That(row["id"]).IsEqualTo(1);
        _ = await connection.ExecuteSqlAsync("TRUNCATE archive.t", token);
        await Assert.That(await connection.QuerySql("SELECT id FROM archive.t", token).AnyAsync()).IsFalse();
        _ = await connection.ExecuteSqlAsync("DROP TABLE IF EXISTS archive.t", token);
    }

    /// <summary>Unsupported and incomplete commands cannot implicitly change the catalog.</summary>
    /// <param name="sql">Command text.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("CREATE TABLE .")]
    [Arguments("SELECT 1.0")]
    [Arguments("CREATE .")]
    [Arguments("CREATE TABLE /* . */")]
    [Arguments("MERGE INTO logs.t")]
    [Arguments("INSERT broken.name")]
    [Arguments("DELETE broken.name")]
    [Arguments("CREATE TABLE /* x */ .")]
    public async Task RejectsInvalidCommand(string sql)
    {
        var token = CancellationToken.None;
        await using var connection = new DatabaseConnection(new Database());
        await connection.AttachAsync("logs", new Database(), false, token);
        await Assert.That(async () => await connection.ExecuteSqlAsync(sql, token)).Throws<FormatException>();
    }

    /// <summary>Rejects corrupt checkpoints, concurrent leases and journals without committed segments.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FailedFileOpenLeavesAliasFree()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            const string catalog = "logs";
            var path = Path.Combine(root.FullName, "logs.dbrx");
            var token = CancellationToken.None;
            await using var connection = new DatabaseConnection(new Database(), root.FullName);
            var journal = Directory.CreateDirectory($"{path}.wal");
            await File.WriteAllTextAsync(Path.Combine(journal.FullName, "staged.tmp"), string.Empty, token);
            await Assert.That(async () => await connection.AttachAsync(catalog, path, true, token)).Throws<FileNotFoundException>();
            await File.WriteAllTextAsync(path, "invalid checkpoint", token);
            await Assert.That(async () => await connection.AttachAsync(catalog, path, true, token)).Throws<InvalidDataException>();
            File.Delete(path);
            await using (var held = await DatabaseFile.OpenAsync(path, new(), token))
            {
                await Assert.That(async () => await connection.AttachAsync(catalog, path, false, token)).Throws<IOException>();
            }

            await connection.AttachAsync(catalog, path, false, token);
            await Assert.That(connection.AttachedDatabases.Count).IsEqualTo(1);
        }
        finally
        {
            root.Delete(true);
        }
    }
}
