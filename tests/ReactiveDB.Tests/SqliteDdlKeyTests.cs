// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises recognition and extraction of SQLite table constraints.</summary>
public sealed class SqliteDdlKeyTests
{
    /// <summary>Ordinary column definitions are not table constraints.</summary>
    /// <param name="sql">Column definition.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("id INTEGER PRIMARY KEY")]
    [Arguments("\"PRIMARY\" TEXT")]
    [Arguments("")]
    public async Task ColumnsAreNotConstraints(string sql) =>
        await Assert.That(SqliteDdlKey.Constraint(SqliteDdlTokens.Tokenize(sql))).IsNull();

    /// <summary>Other table constraints are recognized without reporting key columns.</summary>
    /// <param name="sql">Table constraint.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("UNIQUE (id)")]
    [Arguments("CHECK (id > 0)")]
    [Arguments("FOREIGN KEY (id) REFERENCES other(id)")]
    [Arguments("CONSTRAINT named UNIQUE (id)")]
    public async Task OtherConstraintsHaveNoPrimaryKeyColumns(string sql)
    {
        var columns = SqliteDdlKey.Constraint(SqliteDdlTokens.Tokenize(sql));
        await Assert.That(columns).IsNotNull();
        await Assert.That(columns!.Length).IsEqualTo(0);
    }

    /// <summary>Preserves key order and unquotes identifiers, ignoring collation and direction.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task PrimaryKeyPreservesColumnOrder()
    {
        var columns = SqliteDdlKey.Constraint(SqliteDdlTokens.Tokenize("CONSTRAINT pk PRIMARY KEY ([second] COLLATE nocase DESC, \"first\" ASC, third) ON CONFLICT REPLACE"));
        await Assert.That(columns).IsNotNull();
        await Assert.That(string.Join("|", columns!)).IsEqualTo("second|first|third");
    }

    /// <summary>Accepts each SQLite conflict resolution in a complete definition.</summary>
    /// <param name="resolution">Conflict resolution keyword.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("ROLLBACK")]
    [Arguments("ABORT")]
    [Arguments("FAIL")]
    [Arguments("IGNORE")]
    [Arguments("REPLACE")]
    public async Task AcceptsConflictResolution(string resolution)
    {
        var columns = SqliteDdlKey.Constraint(SqliteDdlTokens.Tokenize($"primary key (id) on conflict {resolution}"));
        await Assert.That(columns).IsNotNull();
        await Assert.That(string.Join("|", columns!)).IsEqualTo("id");
    }

    /// <summary>Rejects incomplete or extra primary-key syntax.</summary>
    /// <param name="sql">Malformed constraint.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("CONSTRAINT")]
    [Arguments("PRIMARY")]
    [Arguments("PRIMARY KEY")]
    [Arguments("PRIMARY KEY ()")]
    [Arguments("PRIMARY KEY (id")]
    [Arguments("PRIMARY KEY (id,)")]
    [Arguments("PRIMARY KEY (id COLLATE)")]
    [Arguments("PRIMARY KEY (id other)")]
    [Arguments("PRIMARY KEY (id) extra")]
    [Arguments("PRIMARY KEY (id) ON")]
    [Arguments("PRIMARY KEY (id) ON CONFLICT")]
    [Arguments("PRIMARY KEY (id) ON CONFLICT unknown")]
    [Arguments("PRIMARY KEY (id) ON CONFLICT FAIL extra")]
    public async Task RejectsMalformedConstraint(string sql) =>
        await Assert.That(() => SqliteDdlKey.Constraint(SqliteDdlTokens.Tokenize(sql))).Throws<InvalidDataException>();
}
