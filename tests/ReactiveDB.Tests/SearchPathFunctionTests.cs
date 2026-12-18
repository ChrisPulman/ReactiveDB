// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Search path membership expressions.</summary>
public sealed class SearchPathFunctionTests
{
    /// <summary>Checks membership, case, hidden schemas and nulls.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Membership()
    {
        var row = await new Database().Current.QuerySql(
            "SELECT in_search_path(current_database(), current_schema()) AS a, "
            + "in_search_path('REACTIVEDB', 'MAIN') AS b, in_search_path('other', 'main') AS c, "
            + "in_search_path('reactivedb', 'hidden') AS d, in_search_path(NULL, 'main') AS e, "
            + "in_search_path('reactivedb', NULL) AS f",
            CancellationToken.None).SingleAsync();
        await Assert.That((bool)row["a"]!).IsTrue();
        await Assert.That((bool)row["b"]!).IsTrue();
        await Assert.That((bool)row["c"]!).IsFalse();
        await Assert.That((bool)row["d"]!).IsFalse();
        await Assert.That(row["e"]).IsNull();
        await Assert.That(row["f"]).IsNull();
    }

    /// <summary>Rejects invalid argument counts and types.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Errors()
    {
        await Assert.That(static async () => await new Database().Current.QuerySql("SELECT in_search_path()", CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        await Assert.That(static async () => await new Database().Current.QuerySql("SELECT in_search_path('reactivedb')", CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        await Assert.That(static async () => await new Database().Current.QuerySql(
            "SELECT in_search_path('reactivedb', 'main', 'extra')",
            CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        await Assert.That(static async () => await new Database().Current.QuerySql("SELECT in_search_path(1, 'main')", CancellationToken.None).ToArrayAsync()).Throws<ArgumentException>();
        await Assert.That(static async () => await new Database().Current.QuerySql("SELECT in_search_path('reactivedb', 1)", CancellationToken.None).ToArrayAsync()).Throws<ArgumentException>();
    }
}
