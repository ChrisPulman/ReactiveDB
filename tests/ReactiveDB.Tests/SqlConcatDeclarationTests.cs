// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Checks static text concatenation declarations and retained operator behavior.</summary>
public sealed class SqlConcatDeclarationTests
{
    /// <summary>Empty scalar and grouped aggregate projections retain text result declarations.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptyProjectionsRetainTextType()
    {
        var database = new Database();
        await SetupAsync(
            database,
            "CREATE TABLE src (s VARCHAR); "
            + "CREATE TABLE scalar_text AS SELECT s || 'x' AS v FROM src; "
            + "CREATE TABLE grouped_text AS SELECT min(s || 'x') AS v FROM src GROUP BY s");
        await Assert.That(await ReadAsync(database.Current, "SELECT data_type FROM information_schema.columns WHERE table_name = 'scalar_text' AND column_name = 'v'")).IsEqualTo("VARCHAR");
        await Assert.That(await ReadAsync(database.Current, "SELECT data_type FROM information_schema.columns WHERE table_name = 'grouped_text' AND column_name = 'v'")).IsEqualTo("VARCHAR");
    }

    /// <summary>Text concatenation keeps null propagation, collation and unrelated list and blob kernels.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ScalarConcatenationRetainsBehavior()
    {
        var database = new Database();
        await Assert.That(await ReadAsync(database.Current, "SELECT 'a' || 'x'")).IsEqualTo("ax");
        await Assert.That(await ReadAsync(database.Current, "SELECT NULL || 'x'")).IsEqualTo("NULL");
        await Assert.That(await ReadAsync(database.Current, "SELECT ('A' COLLATE NOCASE || 'x') = 'ax'")).IsEqualTo("True");
        await Assert.That(await ReadAsync(database.Current, "SELECT len([1] || [2])")).IsEqualTo("2");
        await Assert.That(await ReadAsync(database.Current, "SELECT typeof('a'::BLOB || 'b'::BLOB)")).IsEqualTo("BLOB");
    }
}
