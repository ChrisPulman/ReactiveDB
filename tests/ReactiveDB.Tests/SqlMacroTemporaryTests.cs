// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Verifies temporary scalar and table macro scope.</summary>
public sealed class SqlMacroTemporaryTests
{
    /// <summary>Removes only the local definition.</summary>
    private const string DropTemporary = "DROP TEMP MACRO m";

    /// <summary>Permanent scalar definition.</summary>
    private const string ScalarPermanent = "CREATE MACRO m(x) AS x + 1";

    /// <summary>Temporary scalar definition.</summary>
    private const string ScalarTemporary = "CREATE TEMP MACRO m(x) AS x + 10";

    /// <summary>Permanent table definition.</summary>
    private const string TablePermanent = "CREATE MACRO m(x) AS TABLE SELECT x + 1 AS v";

    /// <summary>Temporary table definition.</summary>
    private const string TableTemporary = "CREATE TEMPORARY FUNCTION m(x) AS TABLE SELECT x + 10 AS v";

    /// <summary>Scalar macro invocation.</summary>
    private const string ScalarQuery = "SELECT m(2) AS v";

    /// <summary>Table macro invocation.</summary>
    private const string TableQuery = "SELECT v FROM m(2)";

    /// <summary>Temporary definitions shadow permanent definitions until an unqualified drop removes the visible one.</summary>
    /// <param name="permanent">Permanent definition.</param>
    /// <param name="temporary">Temporary definition.</param>
    /// <param name="query">Macro invocation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(ScalarPermanent, ScalarTemporary, ScalarQuery)]
    [Arguments(TablePermanent, TableTemporary, TableQuery)]
    public async Task UnqualifiedDropRemovesVisibleDefinition(string permanent, string temporary, string query)
    {
        var database = new Database();
        await SetupAsync(database, permanent);
        await SetupAsync(database, temporary);
        await Assert.That(await ReadAsync(database.Current, query)).IsEqualTo("12");
        await SetupAsync(database, "DROP MACRO m");
        await Assert.That(await ReadAsync(database.Current, query)).IsEqualTo("3");
        await SetupAsync(database, "DROP FUNCTION m");
        _ = await Assert.That(async () => await ReadAsync(database.Current, query)).Throws<Exception>();
    }

    /// <summary>Duplicate checks and IF NOT EXISTS apply independently to each scope.</summary>
    /// <param name="permanent">Permanent definition.</param>
    /// <param name="temporary">Temporary definition.</param>
    /// <param name="ignoredPermanent">Permanent IF NOT EXISTS definition.</param>
    /// <param name="ignoredTemporary">Temporary IF NOT EXISTS definition.</param>
    /// <param name="query">Macro invocation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(ScalarPermanent, ScalarTemporary, "CREATE MACRO IF NOT EXISTS m(x) AS 99", "CREATE TEMP FUNCTION IF NOT EXISTS m(x) AS 99", ScalarQuery)]
    [Arguments(TablePermanent, TableTemporary, "CREATE FUNCTION IF NOT EXISTS m(x) AS TABLE SELECT 99 AS v", "CREATE TEMPORARY MACRO IF NOT EXISTS m(x) AS TABLE SELECT 99 AS v", TableQuery)]
    public async Task DuplicateChecksAreScopeSpecific(string permanent, string temporary, string ignoredPermanent, string ignoredTemporary, string query)
    {
        var database = new Database();
        await SetupAsync(database, temporary);
        await SetupAsync(database, permanent);
        await SetupAsync(database, ignoredTemporary);
        await SetupAsync(database, ignoredPermanent);
        _ = await Assert.That(async () => await SetupAsync(database, temporary)).Throws<InvalidOperationException>();
        _ = await Assert.That(async () => await SetupAsync(database, permanent)).Throws<InvalidOperationException>();
        await Assert.That(await ReadAsync(database.Current, query)).IsEqualTo("12");
        await SetupAsync(database, DropTemporary);
        await Assert.That(await ReadAsync(database.Current, query)).IsEqualTo("3");
    }

    /// <summary>IF NOT EXISTS creates a temporary definition when only the permanent scope contains the name.</summary>
    /// <param name="permanent">Permanent definition.</param>
    /// <param name="temporary">Temporary conditional definition.</param>
    /// <param name="query">Macro invocation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(ScalarPermanent, "CREATE TEMP MACRO IF NOT EXISTS m(x) AS x + 10", ScalarQuery)]
    [Arguments(TablePermanent, "CREATE TEMPORARY FUNCTION IF NOT EXISTS m(x) AS TABLE SELECT x + 10 AS v", TableQuery)]
    public async Task ConditionalTemporaryCreationIgnoresPermanent(string permanent, string temporary, string query)
    {
        var database = new Database();
        await SetupAsync(database, permanent);
        await SetupAsync(database, temporary);
        await Assert.That(await ReadAsync(database.Current, query)).IsEqualTo("12");
        await SetupAsync(database, DropTemporary);
        await Assert.That(await ReadAsync(database.Current, query)).IsEqualTo("3");
    }

    /// <summary>Replacing each scope leaves the other scope intact.</summary>
    /// <param name="permanent">Permanent definition.</param>
    /// <param name="temporary">Temporary definition.</param>
    /// <param name="replacePermanent">Replacement permanent definition.</param>
    /// <param name="replaceTemporary">Replacement temporary definition.</param>
    /// <param name="query">Macro invocation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(ScalarPermanent, ScalarTemporary, "CREATE OR REPLACE FUNCTION m(x) AS x + 20", "CREATE OR REPLACE TEMPORARY MACRO m(x) AS x + 30", ScalarQuery)]
    [Arguments(TablePermanent, TableTemporary, "CREATE OR REPLACE MACRO m(x) AS TABLE SELECT x + 20 AS v", "CREATE OR REPLACE TEMP FUNCTION m(x) AS TABLE SELECT x + 30 AS v", TableQuery)]
    public async Task ReplacementsAreScopeSpecific(string permanent, string temporary, string replacePermanent, string replaceTemporary, string query)
    {
        var database = new Database();
        await SetupAsync(database, permanent);
        await SetupAsync(database, temporary);
        await SetupAsync(database, replacePermanent);
        await Assert.That(await ReadAsync(database.Current, query)).IsEqualTo("12");
        await SetupAsync(database, replaceTemporary);
        await Assert.That(await ReadAsync(database.Current, query)).IsEqualTo("32");
        await SetupAsync(database, DropTemporary);
        await Assert.That(await ReadAsync(database.Current, query)).IsEqualTo("22");
    }

    /// <summary>An explicit temporary drop cannot delete a permanent definition.</summary>
    /// <param name="permanent">Permanent definition.</param>
    /// <param name="query">Macro invocation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(ScalarPermanent, ScalarQuery)]
    [Arguments(TablePermanent, TableQuery)]
    public async Task ExplicitTemporaryDropDoesNotRemovePermanent(string permanent, string query)
    {
        var database = new Database();
        await SetupAsync(database, permanent);
        _ = await Assert.That(async () => await SetupAsync(database, DropTemporary)).Throws<KeyNotFoundException>();
        await Assert.That(await ReadAsync(database.Current, query)).IsEqualTo("3");
    }
}
