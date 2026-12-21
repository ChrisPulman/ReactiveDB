// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Checks schema identities in macro function metadata.</summary>
public sealed class SqlMacroSchemaMetadataTests
{
    /// <summary>Same-name macros and overloads retain their owning schema and stable catalog identities.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SchemaAndOverloadMetadataRemainDistinct()
    {
        var database = new Database();
        await SetupAsync(
            database,
            "CREATE SCHEMA alpha; CREATE SCHEMA beta; "
            + "CREATE MACRO alpha.catalog_scoped(x) AS x, (x, y) AS x + y; "
            + "CREATE MACRO beta.catalog_scoped(x) AS x + 1; "
            + "CREATE TEMP MACRO catalog_scoped(x) AS x + 2");
        const string schemas = "SELECT schema_name FROM reactivedb_functions() WHERE function_name = 'catalog_scoped' ORDER BY function_oid";
        const string identities = "SELECT function_oid FROM reactivedb_functions() WHERE function_name = 'catalog_scoped' ORDER BY function_oid";
        await Assert.That(await ReadAsync(database.Current, schemas)).IsEqualTo("alpha,alpha,beta,temp");
        var before = await ReadAsync(database.Current, identities);
        await Assert.That(await ReadAsync(database.Current, identities)).IsEqualTo(before);
        await Assert.That(await ReadAsync(
            database.Current,
            "SELECT count(*) FROM reactivedb_functions() WHERE function_name = 'catalog_scoped' AND temporary = true")).IsEqualTo("1");
        await Assert.That(await ReadAsync(
            database.Current,
            "SELECT count(*) FROM reactivedb_functions() WHERE function_name = 'alpha.catalog_scoped'")).IsEqualTo("0");
    }

    /// <summary>Dropping an owning schema removes its macro rows while preserving the other namespace.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DroppedSchemaRemovesOnlyItsMetadata()
    {
        var database = new Database();
        await SetupAsync(
            database,
            "CREATE SCHEMA alpha; CREATE SCHEMA beta; "
            + "CREATE MACRO alpha.catalog_scoped(x) AS x; "
            + "CREATE MACRO beta.catalog_scoped(x) AS x; "
            + "DROP SCHEMA alpha CASCADE");
        await Assert.That(await ReadAsync(
            database.Current,
            "SELECT schema_name FROM reactivedb_functions() WHERE function_name = 'catalog_scoped'")).IsEqualTo("beta");
    }
}
