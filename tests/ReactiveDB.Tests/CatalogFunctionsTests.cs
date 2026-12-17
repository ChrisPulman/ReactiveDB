// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Catalog context expressions.</summary>
public sealed class CatalogFunctionsTests
{
    /// <summary>Checks standard spellings and list/null behavior.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Context()
    {
        var row = await new Database().Current.QuerySql(
            "SELECT current_database() AS d, current_catalog AS c, current_schema AS s, current_schema() AS f, "
            + "current_schemas(true) AS p, current_schemas(false) AS q, current_schemas(NULL) AS n",
            CancellationToken.None).SingleAsync();
        await Assert.That(row["d"]).IsEqualTo("reactivedb");
        await Assert.That(row["c"]).IsEqualTo("reactivedb");
        await Assert.That(row["s"]).IsEqualTo("main");
        await Assert.That(row["f"]).IsEqualTo("main");
        await Assert.That(((IReadOnlyList<object?>)row["p"]!)[0]).IsEqualTo("main");
        await Assert.That(((IReadOnlyList<object?>)row["q"]!)[0]).IsEqualTo("main");
        await Assert.That(row["n"]).IsNull();
    }

    /// <summary>Rejects incorrect arity and argument types.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Errors()
    {
        await Assert.That(static async () => await new Database().Current.QuerySql("SELECT current_database(1)", CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        await Assert.That(static async () => await new Database().Current.QuerySql("SELECT current_schema(1)", CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        await Assert.That(static async () => await new Database().Current.QuerySql("SELECT current_schemas()", CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        await Assert.That(static async () => await new Database().Current.QuerySql("SELECT current_schemas(true, false)", CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        await Assert.That(static async () => await new Database().Current.QuerySql("SELECT current_schemas(1)", CancellationToken.None).ToArrayAsync()).Throws<ArgumentException>();
    }
}
