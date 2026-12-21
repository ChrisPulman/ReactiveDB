// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks schema listing against attached database catalogs.</summary>
public sealed class SqlAttachmentSchemaListingTests
{
    /// <summary>Local schema listing statement.</summary>
    private const string LocalQuery = "SHOW SCHEMAS";

    /// <summary>Attached schema listing statement.</summary>
    private const string ArchiveQuery = "SHOW SCHEMAS FROM archive";

    /// <summary>Second attachment schema listing statement.</summary>
    private const string OtherQuery = "SHOW SCHEMAS FROM other";

    /// <summary>Second attachment schema names.</summary>
    private const string OtherSchemas = "information_schema,main,other_only";

    /// <summary>Schema listing of the local fixture.</summary>
    private const string LocalSchemas = "information_schema,local_only,main";

    /// <summary>Schema listing of the first attachment.</summary>
    private const string ArchiveSchemas = "alpha,information_schema,main,zeta";

    /// <summary>Lists each catalog independently, including quoted and case-insensitive aliases.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ListsSelectedCatalog()
    {
        var token = CancellationToken.None;
        var primary = new Database();
        var archive = new Database();
        var other = new Database();
        _ = await primary.ExecuteSqlAsync("CREATE SCHEMA local_only", token);
        _ = await archive.ExecuteSqlAsync("CREATE SCHEMA zeta", token);
        _ = await archive.ExecuteSqlAsync("CREATE SCHEMA alpha", token);
        _ = await other.ExecuteSqlAsync("CREATE SCHEMA other_only", token);
        await using var connection = new DatabaseConnection(primary);
        await connection.AttachAsync("Archive", archive, false, token);
        await connection.AttachAsync("other", other, false, token);

        await Assert.That(await SchemasAsync(connection, LocalQuery)).IsEqualTo(LocalSchemas);
        await Assert.That(await SchemasAsync(connection, "SHOW SCHEMAS FROM reactivedb")).IsEqualTo(LocalSchemas);
        await Assert.That(await SchemasAsync(connection, ArchiveQuery)).IsEqualTo(ArchiveSchemas);
        await Assert.That(await SchemasAsync(connection, "show schemas from ArChIvE;")).IsEqualTo(ArchiveSchemas);
        await Assert.That(await SchemasAsync(connection, "SHOW SCHEMAS FROM \"ARCHIVE\"")).IsEqualTo(ArchiveSchemas);
        await Assert.That(await SchemasAsync(connection, OtherQuery)).IsEqualTo(OtherSchemas);

        _ = await connection.ExecuteSqlAsync("CREATE SCHEMA archive.later", token);
        await Assert.That(await SchemasAsync(connection, ArchiveQuery))
            .IsEqualTo("alpha,information_schema,later,main,zeta");
        await Assert.That(await SchemasAsync(connection, LocalQuery)).IsEqualTo(LocalSchemas);
        await Assert.That(await SchemasAsync(connection, OtherQuery)).IsEqualTo(OtherSchemas);
    }

    /// <summary>Attached aliases are connection-scoped and stop resolving when detached.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task AttachmentScopeAndUnknownAlias()
    {
        var token = CancellationToken.None;
        var primary = new Database();
        var archive = new Database();
        _ = await archive.ExecuteSqlAsync("CREATE SCHEMA alpha", token);
        await using var first = new DatabaseConnection(primary);
        await using var second = new DatabaseConnection(primary);
        await first.AttachAsync("archive", archive, false, token);
        await Assert.That(await SchemasAsync(first, ArchiveQuery)).IsEqualTo("alpha,information_schema,main");
        await Assert.That(await SchemasAsync(second, LocalQuery)).IsEqualTo("information_schema,main");
        await Assert.That(async () => await SchemasAsync(second, ArchiveQuery)).Throws<KeyNotFoundException>();
        await Assert.That(async () => await SchemasAsync(first, "SHOW SCHEMAS FROM missing")).Throws<KeyNotFoundException>();
        await Assert.That(async () => await SchemasAsync(first, "SHOW SCHEMAS FROM \"missing\"")).Throws<KeyNotFoundException>();
        await first.DetachAsync("archive", token);
        await Assert.That(async () => await SchemasAsync(first, ArchiveQuery)).Throws<KeyNotFoundException>();
        await Assert.That(await SchemasAsync(first, LocalQuery)).IsEqualTo("information_schema,main");
    }

    /// <summary>Returns schema names in the listing's output order.</summary>
    /// <param name="connection">Connection whose catalog scope is queried.</param>
    /// <param name="sql">Schema listing statement.</param>
    /// <returns>Comma-separated names.</returns>
    private static async Task<string> SchemasAsync(DatabaseConnection connection, string sql)
    {
        var rows = await connection.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        var names = new string[rows.Length];
        for (var index = 0; index < rows.Length; index++)
        {
            names[index] = (string)rows[index]["schema_name"]!;
        }

        return string.Join(',', names);
    }
}
