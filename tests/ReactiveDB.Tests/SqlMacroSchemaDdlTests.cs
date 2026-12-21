// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Checks schema-scoped macro DDL and search-path drop resolution.</summary>
public sealed class SqlMacroSchemaDdlTests
{
    /// <summary>Two permanent schemas with same-named definitions.</summary>
    private const string Definitions = "CREATE SCHEMA alpha; CREATE SCHEMA beta; "
        + "CREATE MACRO alpha.adjust(x) AS x + 1; CREATE MACRO beta.adjust(x) AS x + 10";

    /// <summary>Qualified invocation in the first schema.</summary>
    private const string AlphaQuery = "SELECT alpha.adjust(2)";

    /// <summary>Invocation resolved through the search path.</summary>
    private const string PathQuery = "SELECT adjust(2)";

    /// <summary>Conditional creation and replacement affect only the specified schema, including FUNCTION aliases.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ConditionalCreateAndReplacementAreSchemaScoped()
    {
        var database = new Database();
        await SetupAsync(database, Definitions);
        await SetupAsync(database, "CREATE FUNCTION IF NOT EXISTS alpha.adjust(x) AS x + 100");
        await Assert.That(await ReadAsync(database.Current, AlphaQuery)).IsEqualTo("3");
        await SetupAsync(database, "CREATE OR REPLACE FUNCTION alpha.adjust(x) AS x + 20");
        await Assert.That(await ReadAsync(database.Current, AlphaQuery)).IsEqualTo("22");
        await Assert.That(await ReadAsync(database.Current, "SELECT beta.adjust(2)")).IsEqualTo("12");
        await SetupAsync(database, "CREATE MACRO IF NOT EXISTS beta.other(x) AS x + 1");
        await Assert.That(await ReadAsync(database.Current, "SELECT beta.other(2)")).IsEqualTo("3");
    }

    /// <summary>Unqualified drops follow the configured permanent schema order.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UnqualifiedDropUsesSearchPathOrder()
    {
        var database = new Database();
        await SetupAsync(database, $"{Definitions}; CREATE MACRO main.adjust(x) AS x + 100; SET search_path = 'beta,alpha,main'");
        await Assert.That(await ReadAsync(database.Current, PathQuery)).IsEqualTo("12");
        await SetupAsync(database, "DROP FUNCTION adjust");
        await Assert.That(await ReadAsync(database.Current, PathQuery)).IsEqualTo("3");
        await Assert.That(await ReadAsync(database.Current, "SELECT main.adjust(2)")).IsEqualTo("102");
        await SetupAsync(database, "DROP MACRO adjust");
        await Assert.That(await ReadAsync(database.Current, PathQuery)).IsEqualTo("102");
        await SetupAsync(database, "DROP FUNCTION main.adjust; DROP MACRO IF EXISTS adjust; DROP FUNCTION IF EXISTS beta.adjust");
        _ = await Assert.That(async () => await SetupAsync(database, "DROP MACRO adjust")).Throws<KeyNotFoundException>();
    }

    /// <summary>Duplicate definitions are rejected only in their own schema.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DuplicateNamesAreScopedToSchema()
    {
        var database = new Database();
        await SetupAsync(database, Definitions);
        _ = await Assert.That(async () => await SetupAsync(database, "CREATE FUNCTION alpha.adjust(x) AS x")).Throws<InvalidOperationException>();
        await Assert.That(await ReadAsync(database.Current, AlphaQuery)).IsEqualTo("3");
        await Assert.That(await ReadAsync(database.Current, "SELECT beta.adjust(2)")).IsEqualTo("12");
    }

    /// <summary>Conditional qualified drops tolerate missing schemas and remove only temporary definitions.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ConditionalQualifiedDropsHandleMissingAndTemporarySchemas()
    {
        var database = new Database();
        await SetupAsync(database, "CREATE MACRO foo(x) AS x + 1; CREATE TEMP MACRO foo(x) AS x + 10");
        await SetupAsync(database, "DROP MACRO IF EXISTS missing_schema.foo");
        await Assert.That(await ReadAsync(database.Current, "SELECT foo(2)")).IsEqualTo("12");
        await SetupAsync(database, "DROP MACRO IF EXISTS temp.foo; DROP MACRO IF EXISTS temp.foo");
        await Assert.That(await ReadAsync(database.Current, "SELECT foo(2)")).IsEqualTo("3");
    }

    /// <summary>Qualified creation and removal require an existing schema.</summary>
    /// <param name="statement">Statement referencing a missing schema.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("CREATE MACRO missing.adjust(x) AS x")]
    [Arguments("CREATE FUNCTION missing.adjust(x) AS x")]
    [Arguments("CREATE OR REPLACE MACRO missing.adjust(x) AS x")]
    [Arguments("DROP MACRO missing.adjust")]
    public async Task MissingSchemaFails(string statement)
    {
        var database = new Database();
        _ = await Assert.That(async () => await SetupAsync(database, statement)).Throws<KeyNotFoundException>();
    }
}
