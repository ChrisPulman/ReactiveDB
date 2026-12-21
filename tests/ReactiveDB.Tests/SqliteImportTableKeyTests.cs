// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks importable SQLite table-level key constraints.</summary>
public sealed class SqliteImportTableKeyTests
{
    /// <summary>Expected number of supported keys in the combined fixture.</summary>
    private const int TwoKeys = 2;

    /// <summary>Preserves unique column order and decodes named and quoted definitions.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UniqueConstraintsRetainColumns()
    {
        var keys = new SqliteImportKeys();
        keys.Table(SqliteDdlTokens.Tokenize("UNIQUE (first)"));
        keys.Table(SqliteDdlTokens.Tokenize("CONSTRAINT \"uq\" UNIQUE ([second] COLLATE BINARY DESC, `first` ASC) ON CONFLICT ABORT"));
        await Assert.That(keys.Unique.Count).IsEqualTo(TwoKeys);
        await Assert.That(string.Join('|', keys.Unique[0])).IsEqualTo("first");
        await Assert.That(string.Join('|', keys.Unique[1])).IsEqualTo("second|first");
        await Assert.That(keys.References).IsEmpty();
    }

    /// <summary>Nonbinary collation and nondefault conflict actions are parsed but not imported.</summary>
    /// <param name="definition">Unsupported unique definition.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("UNIQUE (a COLLATE NOCASE)")]
    [Arguments("UNIQUE (a, b COLLATE custom DESC)")]
    [Arguments("UNIQUE (a) ON CONFLICT ROLLBACK")]
    [Arguments("UNIQUE (a) ON CONFLICT FAIL")]
    [Arguments("UNIQUE (a) ON CONFLICT IGNORE")]
    [Arguments("UNIQUE (a) ON CONFLICT REPLACE")]
    [Arguments("")]
    [Arguments("CHECK (a > 0)")]
    [Arguments("PRIMARY KEY (a)")]
    [Arguments("CONSTRAINT pk PRIMARY KEY (a)")]
    public async Task UnsupportedAndUnrelatedConstraintsAreSkipped(string definition)
    {
        var keys = new SqliteImportKeys();
        keys.Table(SqliteDdlTokens.Tokenize(definition));
        await Assert.That(keys.Unique).IsEmpty();
        await Assert.That(keys.References).IsEmpty();
    }

    /// <summary>Foreign keys retain local order, parent spelling and explicit or implicit target columns.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ForeignKeysRetainReferences()
    {
        var keys = new SqliteImportKeys();
        keys.Table(SqliteDdlTokens.Tokenize("FOREIGN KEY (account) REFERENCES parents"));
        keys.Table(SqliteDdlTokens.Tokenize(
            "CONSTRAINT [fk] FOREIGN KEY (\"child_a\", `child_b`) REFERENCES [Parent] (\"id_a\", id_b) "
            + "ON DELETE NO ACTION ON UPDATE RESTRICT NOT DEFERRABLE INITIALLY IMMEDIATE"));
        await Assert.That(keys.References.Count).IsEqualTo(TwoKeys);
        await Assert.That(string.Join('|', keys.References[0].Local)).IsEqualTo("account");
        await Assert.That(keys.References[0].Parent).IsEqualTo("parents");
        await Assert.That(keys.References[0].Target).IsEmpty();
        await Assert.That(string.Join('|', keys.References[1].Local)).IsEqualTo("child_a|child_b");
        await Assert.That(keys.References[1].Parent).IsEqualTo("Parent");
        await Assert.That(string.Join('|', keys.References[1].Target)).IsEqualTo("id_a|id_b");
        await Assert.That(keys.Unique).IsEmpty();
    }

    /// <summary>Actions or timing the destination cannot enforce are skipped.</summary>
    /// <param name="definition">Unsupported foreign key definition.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("FOREIGN KEY (a) REFERENCES parent(id) ON DELETE CASCADE")]
    [Arguments("FOREIGN KEY (a) REFERENCES parent(id) ON UPDATE SET NULL")]
    [Arguments("FOREIGN KEY (a) REFERENCES parent(id) ON DELETE SET DEFAULT")]
    [Arguments("FOREIGN KEY (a) REFERENCES parent(id) MATCH FULL")]
    [Arguments("FOREIGN KEY (a) REFERENCES parent(id) DEFERRABLE INITIALLY DEFERRED")]
    [Arguments("FOREIGN KEY (a) REFERENCES parent(id) DEFERRABLE INITIALLY IMMEDIATE")]
    public async Task UnsupportedForeignKeyIsSkipped(string definition)
    {
        var keys = new SqliteImportKeys();
        keys.Table(SqliteDdlTokens.Tokenize(definition));
        await Assert.That(keys.References).IsEmpty();
        await Assert.That(keys.Unique).IsEmpty();
    }

    /// <summary>Recognized malformed constraints are rejected instead of silently skipped.</summary>
    /// <param name="definition">Malformed unique or foreign key constraint.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("CONSTRAINT")]
    [Arguments("UNIQUE")]
    [Arguments("UNIQUE ()")]
    [Arguments("UNIQUE (a,)")]
    [Arguments("UNIQUE (a, A)")]
    [Arguments("UNIQUE (a COLLATE)")]
    [Arguments("UNIQUE (a) ON CONFLICT")]
    [Arguments("UNIQUE (a) ON CONFLICT UNKNOWN")]
    [Arguments("UNIQUE (a) trailing")]
    [Arguments("FOREIGN")]
    [Arguments("FOREIGN KEY () REFERENCES parent")]
    [Arguments("FOREIGN KEY (a, A) REFERENCES parent")]
    [Arguments("FOREIGN KEY (a, b) REFERENCES parent(id)")]
    [Arguments("FOREIGN KEY (a) REFERENCES")]
    [Arguments("FOREIGN KEY (a) REFERENCES parent()")]
    [Arguments("FOREIGN KEY (a) REFERENCES parent(id) ON DELETE SET")]
    [Arguments("FOREIGN KEY (a) REFERENCES parent(id) trailing")]
    public async Task MalformedConstraintsAreRejected(string definition)
    {
        var keys = new SqliteImportKeys();
        await Assert.That(() => keys.Table(SqliteDdlTokens.Tokenize(definition))).Throws<InvalidDataException>();
    }

    /// <summary>Null token arrays are rejected.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NullTokensAreRejected()
    {
        var keys = new SqliteImportKeys();
        await Assert.That(() => keys.Table(null!)).Throws<ArgumentNullException>();
    }
}
