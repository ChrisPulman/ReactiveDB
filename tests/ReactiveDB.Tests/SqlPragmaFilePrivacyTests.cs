// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks that database metadata does not disclose attached file paths.</summary>
public sealed class SqlPragmaFilePrivacyTests
{
    /// <summary>Catalog count.</summary>
    private const int CatalogCount = 2;

    /// <summary>Archive alias.</summary>
    private const string ArchiveAlias = "Archive";

    /// <summary>Lists a read-only attached file without exposing its path.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReadOnlyFileAttachmentDoesNotExposePath()
    {
        var root = Directory.CreateTempSubdirectory();
        var path = Path.Combine(root.FullName, "private-archive.dbrx");
        var token = CancellationToken.None;
        try
        {
            await using var file = await DatabaseFile.OpenAsync(path, new(), token);
            await using var connection = new DatabaseConnection(new Database());
            await connection.AttachAsync(ArchiveAlias, file, true, token);

            var pragmaRows = await connection.QuerySql("SELECT * FROM pragma_database_list()", token).ToArrayAsync(token);
            await Assert.That(pragmaRows.Length).IsEqualTo(CatalogCount);
            var primary = pragmaRows[0];
            await Assert.That(primary["name"]).IsEqualTo(SqlInformation.Catalog);
            var attached = pragmaRows[1];
            await Assert.That(attached["name"]).IsEqualTo(ArchiveAlias);
            await Assert.That(primary["file"]).IsNull();
            await Assert.That(attached["file"]).IsNull();

            var databaseRows = await connection.QuerySql("SELECT * FROM reactivedb_databases()", token).ToArrayAsync(token);
            await Assert.That(databaseRows.Length).IsEqualTo(CatalogCount);
            var primaryDatabase = databaseRows[0];
            await Assert.That(primaryDatabase["database_name"]).IsEqualTo(SqlInformation.Catalog);
            var attachedDatabase = databaseRows[1];
            await Assert.That(attachedDatabase["database_name"]).IsEqualTo(ArchiveAlias);
            await Assert.That((bool)primaryDatabase["readonly"]!).IsFalse();
            await Assert.That((bool)attachedDatabase["readonly"]!).IsTrue();
        }
        finally
        {
            root.Delete(true);
        }
    }
}
