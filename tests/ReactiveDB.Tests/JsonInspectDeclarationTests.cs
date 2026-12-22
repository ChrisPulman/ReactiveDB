// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Checks JSON inspection result declarations in query-derived tables.</summary>
public sealed class JsonInspectDeclarationTests
{
    /// <summary>Empty and null-only projections retain inspection result types.</summary>
    /// <param name="expression">JSON inspection expression.</param>
    /// <param name="type">Expected SQL declaration.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("json_valid(doc)", "BOOLEAN")]
    [Arguments("json_structure(doc)", "JSON")]
    [Arguments("json_type(doc)", "VARCHAR")]
    [Arguments("json_type(doc, path)", "VARCHAR")]
    [Arguments("json_type(doc, paths)", "VARCHAR[]")]
    [Arguments("json_type(doc, ['$', '$.missing'])", "VARCHAR[]")]
    [Arguments("json_type(doc, CAST(NULL AS VARCHAR[]))", "VARCHAR[]")]
    [Arguments("json_array_length(doc)", "UBIGINT")]
    [Arguments("json_array_length(doc, path)", "UBIGINT")]
    [Arguments("json_array_length(doc, paths)", "UBIGINT[]")]
    [Arguments("json_array_length(doc, ['$', '$.missing'])", "UBIGINT[]")]
    [Arguments("json_array_length(doc, CAST(NULL AS VARCHAR[]))", "UBIGINT[]")]
    public async Task EmptyAndNullProjectionsRetainTypes(string expression, string type)
    {
        var database = new Database();
        await SetupAsync(
            database,
            "CREATE TABLE src (doc VARCHAR, path VARCHAR, paths VARCHAR[]); "
            + $"CREATE TABLE empty_result AS SELECT {expression} AS v FROM src; "
            + "INSERT INTO src VALUES (NULL, NULL, NULL); "
            + $"CREATE TABLE null_result AS SELECT {expression} AS v FROM src");
        await Assert.That(await ReadAsync(database.Current, "SELECT data_type FROM information_schema.columns WHERE table_name = 'empty_result' AND column_name = 'v'")).IsEqualTo(type);
        await Assert.That(await ReadAsync(database.Current, "SELECT data_type FROM information_schema.columns WHERE table_name = 'null_result' AND column_name = 'v'")).IsEqualTo(type);
        await Assert.That(await ReadAsync(database.Current, "SELECT v FROM null_result")).IsEqualTo("NULL");
    }
}
