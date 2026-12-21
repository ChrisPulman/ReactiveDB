// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks inline SQLite keys collected while parsing columns.</summary>
public sealed class SqliteImportInlineKeyTests
{
    /// <summary>Local column name used by reference fixtures.</summary>
    private const string Child = "child";

    /// <summary>Recognizes supported uniqueness and omits incompatible conflict policies.</summary>
    /// <param name="declaration">Column definition.</param>
    /// <param name="collected">Whether a unique key is retained.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("code TEXT UNIQUE", true)]
    [Arguments("code TEXT UNIQUE ON CONFLICT ABORT", true)]
    [Arguments("code TEXT CONSTRAINT uq UNIQUE NOT NULL", true)]
    [Arguments("code TEXT NOT NULL DEFAULT 'x' UNIQUE", true)]
    [Arguments("code TEXT UNIQUE ON CONFLICT IGNORE", false)]
    [Arguments("code TEXT UNIQUE ON CONFLICT REPLACE", false)]
    [Arguments("code TEXT UNIQUE ON CONFLICT FAIL", false)]
    [Arguments("code TEXT UNIQUE ON CONFLICT ROLLBACK", false)]
    public async Task InlineUniquePolicies(string declaration, bool collected)
    {
        var keys = new SqliteImportKeys();
        var column = SqliteDdlColumn.Parse(SqliteDdlTokens.Tokenize(declaration), keys);
        await Assert.That(column.Name).IsEqualTo("code");
        await Assert.That(keys.Unique.Count).IsEqualTo(collected ? 1 : 0);
        await Assert.That(keys.References.Count).IsEqualTo(0);
        if (collected)
        {
            await Assert.That(keys.Unique[0]).IsEquivalentTo(["code"]);
        }
    }

    /// <summary>Collects an inline reference regardless of surrounding ordinary constraints.</summary>
    /// <param name="declaration">Column definition.</param>
    /// <param name="parent">Expected parent table.</param>
    /// <param name="target">Expected explicit target, or empty for the parent primary key.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("child INTEGER REFERENCES parent(id) NOT NULL DEFAULT 1", "parent", "id")]
    [Arguments("child INTEGER NOT NULL DEFAULT 1 REFERENCES parent(id)", "parent", "id")]
    [Arguments("child INTEGER CONSTRAINT fk REFERENCES parent", "parent", "")]
    [Arguments("child INTEGER REFERENCES parent(id) ON DELETE RESTRICT ON UPDATE NO ACTION NOT NULL", "parent", "id")]
    public async Task InlineReferences(string declaration, string parent, string target)
    {
        var keys = new SqliteImportKeys();
        var column = SqliteDdlColumn.Parse(SqliteDdlTokens.Tokenize(declaration), keys);
        await Assert.That(column.Name).IsEqualTo(Child);
        await Assert.That(keys.Unique.Count).IsEqualTo(0);
        await Assert.That(keys.References.Count).IsEqualTo(1);
        var reference = keys.References[0];
        await Assert.That(reference.Local).IsEquivalentTo([Child]);
        await Assert.That(reference.Parent).IsEqualTo(parent);
        string[] expectedTarget = target.Length == 0 ? [] : [target];
        await Assert.That(reference.Target).IsEquivalentTo(expectedTarget);
    }

    /// <summary>Decodes quoted names in collected local and referenced columns.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task QuotedIdentifiers()
    {
        var keys = new SqliteImportKeys();
        _ = SqliteDdlColumn.Parse(SqliteDdlTokens.Tokenize("\"child value\" INTEGER UNIQUE REFERENCES \"parent table\"(\"key name\")"), keys);
        await Assert.That(keys.Unique.Count).IsEqualTo(1);
        await Assert.That(keys.Unique[0]).IsEquivalentTo(["child value"]);
        await Assert.That(keys.References.Count).IsEqualTo(1);
        await Assert.That(keys.References[0].Local).IsEquivalentTo(["child value"]);
        await Assert.That(keys.References[0].Parent).IsEqualTo("parent table");
        await Assert.That(keys.References[0].Target).IsEquivalentTo(["key name"]);
    }

    /// <summary>Unsupported reference actions are omitted without losing later constraints.</summary>
    /// <param name="action">Reference action clause.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("ON DELETE CASCADE")]
    [Arguments("ON UPDATE SET NULL")]
    [Arguments("ON DELETE SET DEFAULT")]
    [Arguments("DEFERRABLE INITIALLY DEFERRED")]
    public async Task UnsupportedReferenceStillReadsFollowingUnique(string action)
    {
        var keys = new SqliteImportKeys();
        var column = SqliteDdlColumn.Parse(SqliteDdlTokens.Tokenize($"child INTEGER REFERENCES parent(id) {action} UNIQUE NOT NULL"), keys);
        await Assert.That(keys.References.Count).IsEqualTo(0);
        await Assert.That(keys.Unique.Count).IsEqualTo(1);
        await Assert.That(keys.Unique[0]).IsEquivalentTo([Child]);
        await Assert.That(column.NotNull).IsTrue();
    }

    /// <summary>Retains uniqueness and references independently when both occur on one column.</summary>
    /// <param name="declaration">Column definition.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("child INTEGER UNIQUE REFERENCES parent(id)")]
    [Arguments("child INTEGER REFERENCES parent(id) UNIQUE")]
    [Arguments("child INTEGER CONSTRAINT fk REFERENCES parent(id) CONSTRAINT uq UNIQUE ON CONFLICT ABORT")]
    public async Task BothConstraints(string declaration)
    {
        var keys = new SqliteImportKeys();
        _ = SqliteDdlColumn.Parse(SqliteDdlTokens.Tokenize(declaration), keys);
        await Assert.That(keys.Unique.Count).IsEqualTo(1);
        await Assert.That(keys.Unique[0]).IsEquivalentTo([Child]);
        await Assert.That(keys.References.Count).IsEqualTo(1);
        await Assert.That(keys.References[0].Local).IsEquivalentTo([Child]);
        await Assert.That(keys.References[0].Parent).IsEqualTo("parent");
        await Assert.That(keys.References[0].Target).IsEquivalentTo(["id"]);
    }

    /// <summary>Keywords inside defaults and checks do not create phantom constraints.</summary>
    /// <param name="declaration">Column definition.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("value TEXT DEFAULT 'UNIQUE REFERENCES parent(id)'")]
    [Arguments("value TEXT DEFAULT ('REFERENCES parent UNIQUE')")]
    [Arguments("value TEXT CHECK (value <> 'UNIQUE REFERENCES parent(id)')")]
    [Arguments("value TEXT DEFAULT 'it''s UNIQUE' CHECK (value <> 'REFERENCES')")]
    public async Task LiteralsAndExpressionsAreNotConstraints(string declaration)
    {
        var keys = new SqliteImportKeys();
        _ = SqliteDdlColumn.Parse(SqliteDdlTokens.Tokenize(declaration), keys);
        await Assert.That(keys.Unique.Count).IsEqualTo(0);
        await Assert.That(keys.References.Count).IsEqualTo(0);
    }
}
