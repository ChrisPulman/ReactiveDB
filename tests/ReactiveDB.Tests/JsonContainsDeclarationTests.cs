// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Checks the static declaration and null behavior of JSON containment.</summary>
public sealed class JsonContainsDeclarationTests
{
    /// <summary>Empty and null-only projections retain the Boolean declaration.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CtasRetainsBooleanTypeForEmptyAndNullResults()
    {
        var database = new Database();
        await SetupAsync(
            database,
            "CREATE TABLE src (document VARCHAR, candidate VARCHAR); "
            + "CREATE TABLE empty_result AS SELECT JSON_CONTAINS(document, candidate) AS v FROM src; "
            + "INSERT INTO src VALUES (NULL, '1'), ('[1]', NULL); "
            + "CREATE TABLE null_result AS SELECT JSON_CONTAINS(document, candidate) AS v FROM src");
        await Assert.That(await ReadAsync(database.Current, "SELECT data_type FROM information_schema.columns WHERE table_name = 'empty_result' AND column_name = 'v'")).IsEqualTo("BOOLEAN");
        await Assert.That(await ReadAsync(database.Current, "SELECT data_type FROM information_schema.columns WHERE table_name = 'null_result' AND column_name = 'v'")).IsEqualTo("BOOLEAN");
        await Assert.That(await ReadAsync(database.Current, "SELECT v FROM null_result")).IsEqualTo("NULL,NULL");
    }

    /// <summary>Containment retains its Boolean results and propagates null operands.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ContainmentRetainsValuesAndNulls()
    {
        var database = new Database();
        await Assert.That(await ReadAsync(database.Current, "SELECT JSON_CONTAINS('[1,2]', '1')")).IsEqualTo("True");
        await Assert.That(await ReadAsync(database.Current, "SELECT JSON_CONTAINS('[1,2]', '3')")).IsEqualTo("False");
        await Assert.That(await ReadAsync(database.Current, "SELECT JSON_CONTAINS(NULL, '1')")).IsEqualTo("NULL");
        await Assert.That(await ReadAsync(database.Current, "SELECT JSON_CONTAINS('[1]', NULL)")).IsEqualTo("NULL");
    }
}
