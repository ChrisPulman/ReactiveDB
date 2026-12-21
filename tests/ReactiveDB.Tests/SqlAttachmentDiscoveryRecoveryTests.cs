// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks read-only attached discovery against recovered durable catalogs.</summary>
public sealed class SqlAttachmentDiscoveryRecoveryTests
{
    /// <summary>Qualified listings and descriptions preserve constraints across both recovery paths and detach.</summary>
    /// <param name="checkpoint">Whether to checkpoint before the read-only reopen.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task DiscoversRecoveredReadOnlyAttachment(bool checkpoint)
    {
        using var root = new TransferRoot();
        var path = root.Combine("archive.dbrx");
        var token = CancellationToken.None;
        await using (var file = await DatabaseFile.OpenAsync(path, new(), token))
        {
            _ = await file.ExecuteSqlAsync("CREATE SCHEMA reporting", token);
            _ = await file.ExecuteSqlAsync("CREATE TABLE reporting.items (id INTEGER PRIMARY KEY, code VARCHAR UNIQUE, quantity INTEGER DEFAULT 3)", token);
            _ = await file.ExecuteSqlAsync("INSERT INTO reporting.items(id, code) VALUES (1, 'saved')", token);
            if (checkpoint)
            {
                await file.CheckpointAsync(token);
            }
        }

        await using var connection = new DatabaseConnection(new Database(), root.Path);
        _ = await connection.ExecuteSqlAsync("ATTACH 'archive.dbrx' AS archive (READ_ONLY)", token);
        var listing = await connection.QuerySql("SHOW TABLES FROM archive.reporting", token).SingleAsync();
        await Assert.That(listing["name"]).IsEqualTo("items");
        var schemas = await connection.QuerySql("SHOW SCHEMAS FROM archive", token).ToArrayAsync();
        var foundReporting = false;
        foreach (var schema in schemas)
        {
            foundReporting |= Equals(schema["schema_name"], "reporting");
        }

        await Assert.That(foundReporting).IsTrue();
        var fields = await connection.QuerySql("DESCRIBE archive.reporting.items", token).ToArrayAsync();
        const int columnCount = 3;
        const int quantityColumn = 2;
        await Assert.That(fields.Length).IsEqualTo(columnCount);
        await Assert.That(fields[0]["column_name"]).IsEqualTo("id");
        await Assert.That(fields[0]["key"]).IsEqualTo("PRI");
        await Assert.That(fields[0]["null"]).IsEqualTo("NO");
        await Assert.That(fields[1]["key"]).IsEqualTo("UNI");
        await Assert.That(fields[quantityColumn]["default"]).IsEqualTo("3");
        var row = await connection.QuerySql("SELECT code, quantity FROM archive.reporting.items", token).SingleAsync();
        await Assert.That(row["code"]).IsEqualTo("saved");
        await Assert.That(row["quantity"]).IsEqualTo(columnCount);
        await Assert.That(async () => await connection.ExecuteSqlAsync("INSERT INTO archive.reporting.items(id, code) VALUES (2, 'blocked')", token))
            .Throws<InvalidOperationException>();
        _ = await connection.ExecuteSqlAsync("DETACH archive", token);
        await Assert.That(async () => await connection.QuerySql("SHOW TABLES FROM archive.reporting", token).ToArrayAsync())
            .Throws<KeyNotFoundException>();
        await Assert.That(async () => await connection.QuerySql("DESCRIBE archive.reporting.items", token).ToArrayAsync())
            .Throws<KeyNotFoundException>();
    }
}
