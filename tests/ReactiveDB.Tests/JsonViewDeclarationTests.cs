// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Checks JSON result declarations through persistent SQL views.</summary>
public sealed class JsonViewDeclarationTests
{
    /// <summary>Empty CTAS results retain JSON aggregate and JSON type declarations from views.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptyCtasPreservesViewDeclarations()
    {
        var database = new Database();
        await SetupAsync(
            database,
            "CREATE TABLE source_documents (document JSON); "
            + "CREATE VIEW grouped_documents AS SELECT json_group_array(document) AS value FROM source_documents; "
            + "CREATE VIEW document_types AS SELECT json_type(document) AS value FROM source_documents; "
            + "CREATE TABLE array_copy AS SELECT value FROM grouped_documents WHERE FALSE; "
            + "CREATE TABLE type_copy AS SELECT value FROM document_types WHERE FALSE");

        await Assert.That(await ReadAsync(database.Current, "SELECT data_type FROM information_schema.columns WHERE table_name = 'array_copy' AND column_name = 'value'")).IsEqualTo("JSON");
        await Assert.That(await ReadAsync(database.Current, "SELECT data_type FROM information_schema.columns WHERE table_name = 'type_copy' AND column_name = 'value'")).IsEqualTo("VARCHAR");
        await Assert.That(await ReadAsync(database.Current, "SELECT count(*) FROM array_copy")).IsEqualTo("0");
        await Assert.That(await ReadAsync(database.Current, "SELECT count(*) FROM type_copy")).IsEqualTo("0");
    }
}
