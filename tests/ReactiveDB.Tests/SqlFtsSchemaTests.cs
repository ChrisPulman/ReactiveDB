// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks full-text declaration ownership during schema changes.</summary>
public sealed class SqlFtsSchemaTests
{
    /// <summary>Supported tokenizer version.</summary>
    private const int TokenizerVersion = 1;

    /// <summary>Preserves a declaration when unrelated columns are rewritten.</summary>
    /// <param name="action">Requested unrelated alteration.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("ADD COLUMN extra INTEGER")]
    [Arguments("DROP COLUMN spare")]
    [Arguments("ALTER COLUMN spare TYPE BIGINT")]
    [Arguments("RENAME TO renamed")]
    public async Task UnrelatedChangesPreserveFullText(string action)
    {
        var source = Create(true);
        var result = SqlSchemaChange.Build(source, new("docs", action, null!), true, CancellationToken.None);

        await Assert.That(result.FullText).IsSameReferenceAs(source.FullText);
        await Assert.That(result.FullTextIndex).IsNotNull();
    }

    /// <summary>Rejects destructive edits of explicit and wildcard index columns.</summary>
    /// <param name="wildcard">Whether all text columns are indexed.</param>
    /// <param name="action">Requested destructive alteration.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false, "DROP COLUMN body")]
    [Arguments(false, "RENAME COLUMN body TO renamed")]
    [Arguments(false, "ALTER COLUMN body TYPE INTEGER")]
    [Arguments(false, "DROP COLUMN id")]
    [Arguments(false, "ALTER COLUMN id TYPE BIGINT")]
    [Arguments(true, "DROP COLUMN body")]
    [Arguments(true, "RENAME COLUMN body TO renamed")]
    [Arguments(true, "ALTER COLUMN body TYPE INTEGER")]
    public async Task ReferencedColumnsRequireDroppingIndex(bool wildcard, string action)
    {
        var source = Create(wildcard);
        var definition = source.FullText;

        await Assert.That(() => SqlSchemaChange.Build(source, new("docs", action, null!), true, CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(source.FullText).IsSameReferenceAs(definition);
    }

    /// <summary>Preserves scalar capabilities while checking search arity.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task CoexistsWithSpatial()
    {
        var table = Create(false);
        var bindings = SqlStatementBindings.WithFullText(new(), _ => table, CancellationToken.None);
        var columns = new Dictionary<string, Func<int, object?>>();
        bindings.Map(columns);
        await Assert.That(SqlStatementBindings.Bind("ST_POINT", [static _ => 1, static _ => 1], columns)).IsNotNull();
        await Assert.That(() => SqlStatementBindings.Bind("FTS_MAIN_DOCS.MATCH_BM25", [], columns)).Throws<FormatException>();
    }

    /// <summary>Creates an empty table with an explicit or wildcard full-text declaration.</summary>
    /// <param name="wildcard">Whether all text fields are indexed.</param>
    /// <returns>The indexed table.</returns>
    private static SqlTable Create(bool wildcard)
    {
        var table = new SqlTable("id INTEGER PRIMARY KEY, body VARCHAR, spare INTEGER");
        table.SetFullText(new("id", wildcard ? ["*"] : ["body"], TokenizerVersion, true, true), CancellationToken.None);
        return table;
    }
}
