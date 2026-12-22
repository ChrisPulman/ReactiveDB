// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Checks JSON function declarations through derived query sources.</summary>
public sealed class JsonDerivedDeclarationTests
{
    /// <summary>Empty tables retain JSON aggregate and boolean scalar declarations through a CTE or derived table.</summary>
    /// <param name="query">The query used to create the table.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("WITH projected AS (SELECT json_group_array(v) AS document, json_valid('[1]') AS valid FROM src) SELECT document, valid FROM projected LIMIT 0")]
    [Arguments("SELECT document, valid FROM (SELECT json_group_array(v) AS document, json_valid('[1]') AS valid FROM src) projected LIMIT 0")]
    public async Task EmptyDerivedProjectionRetainsDeclarations(string query)
    {
        var database = new Database();
        await SetupAsync(database, $"CREATE TABLE src (v INTEGER); CREATE TABLE result AS {query}");

        await Assert.That(await ReadAsync(database.Current, "SELECT count(*) FROM result")).IsEqualTo("0");
        await Assert.That(await ReadAsync(database.Current, "SELECT data_type FROM information_schema.columns WHERE table_name = 'result' AND column_name = 'document'")).IsEqualTo("JSON");
        await Assert.That(await ReadAsync(database.Current, "SELECT data_type FROM information_schema.columns WHERE table_name = 'result' AND column_name = 'valid'")).IsEqualTo("BOOLEAN");
    }
}
