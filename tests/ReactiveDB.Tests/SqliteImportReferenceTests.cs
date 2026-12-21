// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks translation of SQLite reference clauses into supported constraints.</summary>
public sealed class SqliteImportReferenceTests
{
    /// <summary>Source column used in single-column references.</summary>
    private const string LocalColumn = "a";

    /// <summary>Referenced table name.</summary>
    private const string Parent = "parent";

    /// <summary>Retains default and explicit immediate restrictions.</summary>
    /// <param name="suffix">Optional reference actions and deferral declaration.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("")]
    [Arguments(" ON DELETE NO ACTION")]
    [Arguments(" ON UPDATE RESTRICT")]
    [Arguments(" ON DELETE RESTRICT ON UPDATE NO ACTION")]
    [Arguments(" ON UPDATE NO ACTION ON DELETE RESTRICT")]
    [Arguments(" NOT DEFERRABLE")]
    [Arguments(" NOT DEFERRABLE INITIALLY IMMEDIATE")]
    public async Task SupportedActionsAreRetained(string suffix)
    {
        var keys = new SqliteImportKeys();
        var tokens = SqliteDdlTokens.Tokenize($"REFERENCES parent(id){suffix}");
        var index = 0;
        keys.Reference([LocalColumn], tokens, ref index);
        await Assert.That(index).IsEqualTo(tokens.Length);
        await Assert.That(keys.References.Count).IsEqualTo(1);
        var reference = keys.References[0];
        await Assert.That(reference.Parent).IsEqualTo(Parent);
        await Assert.That(string.Join(",", reference.Local)).IsEqualTo(LocalColumn);
        await Assert.That(string.Join(",", reference.Target)).IsEqualTo("id");
    }

    /// <summary>An omitted target identifies the parent primary key.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OmittedTargetUsesParentKey()
    {
        var keys = new SqliteImportKeys();
        var tokens = SqliteDdlTokens.Tokenize("REFERENCES parent");
        var index = 0;
        keys.Reference([LocalColumn], tokens, ref index);
        await Assert.That(index).IsEqualTo(tokens.Length);
        await Assert.That(keys.References.Count).IsEqualTo(1);
        await Assert.That(keys.References[0].Parent).IsEqualTo(Parent);
        await Assert.That(keys.References[0].Target.Length).IsEqualTo(0);
    }

    /// <summary>Preserves composite column order and decoded identifiers.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CompositeTargetPreservesOrder()
    {
        var keys = new SqliteImportKeys();
        var tokens = SqliteDdlTokens.Tokenize("REFERENCES [parent] (\"second\", [first])");
        var index = 0;
        keys.Reference([LocalColumn, "b"], tokens, ref index);
        await Assert.That(index).IsEqualTo(tokens.Length);
        await Assert.That(keys.References.Count).IsEqualTo(1);
        await Assert.That(keys.References[0].Parent).IsEqualTo(Parent);
        await Assert.That(string.Join(",", keys.References[0].Local)).IsEqualTo("a,b");
        await Assert.That(string.Join(",", keys.References[0].Target)).IsEqualTo("second,first");
    }

    /// <summary>Unsupported actions, MATCH clauses and deferred constraints are consumed but not imported.</summary>
    /// <param name="suffix">Unsupported reference option.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(" ON DELETE CASCADE")]
    [Arguments(" ON UPDATE CASCADE")]
    [Arguments(" ON DELETE SET NULL")]
    [Arguments(" ON UPDATE SET DEFAULT")]
    [Arguments(" MATCH simple")]
    [Arguments(" DEFERRABLE")]
    [Arguments(" DEFERRABLE INITIALLY DEFERRED")]
    [Arguments(" NOT DEFERRABLE INITIALLY DEFERRED")]
    public async Task UnsupportedOptionsAreSkipped(string suffix)
    {
        var keys = new SqliteImportKeys();
        var tokens = SqliteDdlTokens.Tokenize($"REFERENCES parent(id){suffix}");
        var index = 0;
        keys.Reference([LocalColumn], tokens, ref index);
        await Assert.That(index).IsEqualTo(tokens.Length);
        await Assert.That(keys.References.Count).IsEqualTo(0);
    }

    /// <summary>The parser leaves a subsequent column constraint for its caller.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task StopsBeforeFollowingConstraint()
    {
        var keys = new SqliteImportKeys();
        var tokens = SqliteDdlTokens.Tokenize("REFERENCES parent(id) NOT NULL");
        var index = 0;
        keys.Reference([LocalColumn], tokens, ref index);
        await Assert.That(keys.References.Count).IsEqualTo(1);
        await Assert.That(tokens[index]).IsEqualTo("NOT");
    }

    /// <summary>Rejects incomplete references and malformed action syntax.</summary>
    /// <param name="sql">Malformed reference clause.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("REFERENCES")]
    [Arguments("REFERENCES parent ()")]
    [Arguments("REFERENCES parent(id")]
    [Arguments("REFERENCES parent(id,)")]
    [Arguments("REFERENCES parent(id, other)")]
    [Arguments("REFERENCES parent ON INSERT CASCADE")]
    [Arguments("REFERENCES parent DEFERRABLE INITIALLY UNKNOWN")]
    [Arguments("REFERENCES parent ON DELETE")]
    [Arguments("REFERENCES parent ON UPDATE NO")]
    [Arguments("REFERENCES parent ON DELETE SET")]
    [Arguments("REFERENCES parent ON DELETE UNKNOWN")]
    public async Task MalformedReferenceIsRejected(string sql)
    {
        var keys = new SqliteImportKeys();
        var tokens = SqliteDdlTokens.Tokenize(sql);
        var index = 0;
        await Assert.That(() => keys.Reference([LocalColumn], tokens, ref index)).Throws<InvalidDataException>();
    }

    /// <summary>Implicit and named targets both require portable parent column equality.</summary>
    /// <param name="target">Parent column list or implicit primary key.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("")]
    [Arguments("(code)")]
    public async Task NonBinaryParentIsOmitted(string target)
    {
        const uint parentRoot = 2;
        const uint childRoot = 3;
        var parent = new SqliteImportPlan(new("table", Parent, Parent, parentRoot, "CREATE TABLE parent (other INTEGER, code TEXT COLLATE NOCASE PRIMARY KEY)"));
        var child = new SqliteImportPlan(new("table", "child", "child", childRoot, $"CREATE TABLE child (code TEXT REFERENCES parent{target})"));
        var selected = new Dictionary<string, SqliteImportPlan>(StringComparer.OrdinalIgnoreCase) { [Parent] = parent };
        var declaration = child.Declaration([default], selected);
        await Assert.That(declaration).IsEqualTo(SqliteImportSchema.Declaration(child.Info.Columns, [default]));
    }
}
