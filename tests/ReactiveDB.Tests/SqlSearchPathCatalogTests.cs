// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Catalog functions follow the configured schema search path.</summary>
public sealed class SqlSearchPathCatalogTests
{
    /// <summary>Both implicit flag values preserve the explicit path order.</summary>
    /// <param name="implicitSchemas">Whether to include implicit schemas.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task SchemasFollowPathAndReset(bool implicitSchemas)
    {
        var database = new Database();
        await SetupAsync(database, "CREATE SCHEMA reporting; SET search_path = 'reporting,main'");
        var flag = implicitSchemas ? "true" : "false";
        var row = await database.Current.QuerySql($"SELECT current_schemas({flag}) AS p", CancellationToken.None).SingleAsync();
        var schemas = (IReadOnlyList<object?>)row["p"]!;
        await Assert.That(schemas.Count).IsEqualTo(2);
        await Assert.That(schemas[0]).IsEqualTo("reporting");
        await Assert.That(schemas[1]).IsEqualTo("main");
        await SetupAsync(database, "SET search_path = 'main,reporting'");
        row = await database.Current.QuerySql($"SELECT current_schemas({flag}) AS p", CancellationToken.None).SingleAsync();
        schemas = (IReadOnlyList<object?>)row["p"]!;
        await Assert.That(schemas[0]).IsEqualTo("main");
        await Assert.That(schemas[1]).IsEqualTo("reporting");
        await SetupAsync(database, "RESET search_path");
        row = await database.Current.QuerySql($"SELECT current_schemas({flag}) AS p", CancellationToken.None).SingleAsync();
        schemas = (IReadOnlyList<object?>)row["p"]!;
        await Assert.That(schemas.Count).IsEqualTo(1);
        await Assert.That(schemas[0]).IsEqualTo("main");
    }

    /// <summary>Membership uses every row's arguments and respects omitted main.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task MembershipPerRow()
    {
        var database = new Database();
        await SetupAsync(database, "CREATE SCHEMA reporting; CREATE TABLE inputs (id INTEGER, catalog VARCHAR, schema_name VARCHAR); INSERT INTO inputs VALUES (1, 'REACTIVEDB', 'REPORTING'), (2, 'reactivedb', 'main'), (3, 'other', 'reporting'), (4, NULL, 'reporting'), (5, 'reactivedb', NULL); SET search_path = 'reporting'");
        await Assert.That(await ReadAsync(database.Current, "SELECT in_search_path(catalog, schema_name) FROM main.inputs ORDER BY id")).IsEqualTo("True,False,False,NULL,NULL");
        await SetupAsync(database, "RESET search_path");
        await Assert.That(await ReadAsync(database.Current, "SELECT in_search_path(catalog, schema_name) FROM inputs ORDER BY id")).IsEqualTo("False,True,False,NULL,NULL");
    }

    /// <summary>Validation and null propagation survive a changed path.</summary>
    /// <param name="query">Expression query.</param>
    /// <param name="error">Expected exception.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("SELECT current_schemas()", typeof(FormatException))]
    [Arguments("SELECT current_schemas(true, false)", typeof(FormatException))]
    [Arguments("SELECT current_schemas(1)", typeof(ArgumentException))]
    [Arguments("SELECT in_search_path()", typeof(FormatException))]
    [Arguments("SELECT in_search_path('reactivedb')", typeof(FormatException))]
    [Arguments("SELECT in_search_path('reactivedb', 'reporting', 'main')", typeof(FormatException))]
    [Arguments("SELECT in_search_path(1, 'reporting')", typeof(ArgumentException))]
    [Arguments("SELECT in_search_path('reactivedb', 1)", typeof(ArgumentException))]
    public Task InvalidCalls(string query, Type error) => RejectsAsync("CREATE SCHEMA reporting; SET search_path = 'reporting'", query, error);

    /// <summary>A null implicit flag retains null propagation.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public Task NullImplicitFlag() => ReadsAsync("CREATE SCHEMA reporting; SET search_path = 'reporting'", "SELECT current_schemas(NULL)", "NULL");
}
