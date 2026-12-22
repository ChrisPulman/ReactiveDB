// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks direct full-text index command parsing.</summary>
public sealed class SqlFtsCommandTests
{
    /// <summary>Expected number of declared text fields.</summary>
    private const int FieldCount = 2;

    /// <summary>Recognizes unrelated statements without claiming them.</summary>
    /// <param name="sql">Unrelated SQL.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT 1")]
    [Arguments("PRAGMA unrelated('articles')")]
    public async Task UnrelatedReturnsNull(string sql) =>
        await Assert.That(SqlFtsCommand.Parse(sql)).IsNull();

    /// <summary>Preserves table, key and ordered fields with default text normalization.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ParsesCreateDefaults()
    {
        var command = SqlFtsCommand.Parse("PRAGMA create_fts_index('articles','id','body','title')")!;
        await Assert.That(command.Table).IsEqualTo("articles");
        await Assert.That(command.Overwrite).IsFalse();
        var definition = command.Definition!;
        await Assert.That(definition.Key).IsEqualTo("id");
        await Assert.That(definition.Fields.Length).IsEqualTo(FieldCount);
        await Assert.That(definition.Fields[0]).IsEqualTo("body");
        await Assert.That(definition.Fields[1]).IsEqualTo("title");
        await Assert.That(definition.Lower).IsTrue();
        await Assert.That(definition.Strip).IsTrue();
    }

    /// <summary>Accepts numeric and literal booleans with wildcard fields.</summary>
    /// <param name="options">Equivalent explicit options.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("overwrite=1,lower=0,strip_accents=0")]
    [Arguments("overwrite=true,lower=false,strip_accents=false")]
    public async Task ParsesExplicitOptions(string options)
    {
        var command = SqlFtsCommand.Parse($"PRAGMA create_fts_index('articles','id','*',{options})")!;
        await Assert.That(command.Overwrite).IsTrue();
        await Assert.That(command.Definition!.Fields[0]).IsEqualTo("*");
        await Assert.That(command.Definition.Lower).IsFalse();
        await Assert.That(command.Definition.Strip).IsFalse();
    }

    /// <summary>Recognizes drop without an index definition.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ParsesDrop()
    {
        var command = SqlFtsCommand.Parse("PRAGMA drop_fts_index('articles')")!;
        await Assert.That(command.Table).IsEqualTo("articles");
        await Assert.That(command.Definition).IsNull();
    }

    /// <summary>Rejects malformed recognized commands.</summary>
    /// <param name="sql">Malformed pragma.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("PRAGMA create_fts_index(")]
    [Arguments("PRAGMA create_fts_index('a','id',lower=1)")]
    [Arguments("PRAGMA create_fts_index('a','id','*','x')")]
    [Arguments("PRAGMA create_fts_index('a','id','x','X')")]
    [Arguments("PRAGMA create_fts_index('a','id','x',lower=1,'y')")]
    [Arguments("PRAGMA create_fts_index('*','id','x')")]
    [Arguments("PRAGMA create_fts_index('a','id','x',lower=1,lower=0)")]
    [Arguments("PRAGMA create_fts_index()")]
    [Arguments("PRAGMA create_fts_index('articles','id')")]
    [Arguments("PRAGMA create_fts_index('articles','id','body',lower=2)")]
    [Arguments("PRAGMA create_fts_index('articles','id','body',unknown=1)")]
    [Arguments("PRAGMA drop_fts_index()")]
    [Arguments("PRAGMA drop_fts_index('articles','extra')")]
    public async Task RejectsMalformedCommands(string sql) =>
        await Assert.That(() => SqlFtsCommand.Parse(sql)).Throws<FormatException>();
}
