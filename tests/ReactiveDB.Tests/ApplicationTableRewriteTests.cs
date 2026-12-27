// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;

namespace ReactiveDB.Tests;

/// <summary>Checks application source rewriting before general SQL alias normalization.</summary>
public sealed class ApplicationTableRewriteTests
{
    /// <summary>Quoted aliases retain distinct sources and normalize their qualified references.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task QuotedAliasesNormalizeEachCapturedSource()
    {
        var bindings = CreateBindings();
        const string sql = "SELECT \"LEFTROW\".id, \"RIGHTROW\".id FROM app_items() AS \"leftrow\" CROSS JOIN app_items() \"rightrow\"";
        var rewritten = SqlApplicationTables.Bind(sql, static name => throw new KeyNotFoundException(name), bindings);
        await Assert.That(rewritten.Sql).IsEqualTo("SELECT leftrow.id, rightrow.id FROM __application_table_0 AS leftrow CROSS JOIN __application_table_1 AS rightrow");
        await Assert.That(rewritten.Resolve("__application_table_0")).IsTypeOf<SqlApplicationTableSource>();
        await Assert.That(rewritten.Resolve("__application_table_1")).IsTypeOf<SqlApplicationTableSource>();
        await Assert.That(rewritten.Bindings).IsNull();
    }

    /// <summary>Uncaptured sources retain the catalog resolver and its missing-source diagnostic.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task QuotedAliasDoesNotCaptureMissingCatalogSource()
    {
        var rewritten = SqlApplicationTables.Bind("SELECT \"leaf\".id FROM app_items() \"leaf\"", static name => throw new KeyNotFoundException(name), CreateBindings());
        var error = await Assert.That(() => rewritten.Resolve("missing")).Throws<KeyNotFoundException>();
        await Assert.That(error!.Message).IsEqualTo("missing");
        await Assert.That(rewritten.Resolve("__application_table_0")).IsTypeOf<SqlApplicationTableSource>();
    }

    /// <summary>Creates statically rooted table-only services.</summary>
    /// <returns>The captured table registration.</returns>
    private static SqlStatementBindings CreateBindings()
    {
        var function = new ApplicationTableFunction("app_items", [], [new("id", typeof(int))], static (_, _) => Array.Empty<IReadOnlyList<object?[]>>().ToAsyncEnumerable());
        return SqlStatementBindings.ForTables(ImmutableDictionary.Create<string, ApplicationTableFunction>(StringComparer.OrdinalIgnoreCase).Add(function.Name, function));
    }
}
