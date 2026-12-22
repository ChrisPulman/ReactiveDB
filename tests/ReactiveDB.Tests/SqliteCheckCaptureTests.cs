// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks capture of SQLite CHECK expression tokens for import.</summary>
public sealed class SqliteCheckCaptureTests
{
    /// <summary>Retains nested expressions and quoted tokens without the outer parentheses.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TableCheckRetainsExpressionTokens()
    {
        var keys = new SqliteImportKeys();
        keys.Table(SqliteDdlTokens.Tokenize("CONSTRAINT [valid] CHECK (([value] > 0) AND [value] <> 'a)b')"));

        await Assert.That(keys.Checks.Length).IsEqualTo(1);
        await Assert.That(string.Join(' ', keys.Checks[0])).IsEqualTo("( [value] > 0 ) AND [value] < > 'a)b'");
    }

    /// <summary>Rejects a missing, empty, or unterminated CHECK expression.</summary>
    /// <param name="definition">Malformed constraint.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("CHECK")]
    [Arguments("CHECK value")]
    [Arguments("CHECK ()")]
    [Arguments("CHECK (value")]
    [Arguments("CHECK ((value)")]
    public async Task MalformedTableCheckIsRejected(string definition)
    {
        var keys = new SqliteImportKeys();
        await Assert.That(() => keys.Table(SqliteDdlTokens.Tokenize(definition))).Throws<InvalidDataException>();
        await Assert.That(keys.Checks.IsEmpty).IsTrue();
    }

    /// <summary>Omits a table CHECK with a trailing conflict clause.</summary>
    /// <param name="policy">SQLite conflict policy.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("ABORT")]
    [Arguments("IGNORE")]
    public async Task TableCheckWithConflictClauseIsOmitted(string policy)
    {
        var keys = new SqliteImportKeys();
        keys.Table(SqliteDdlTokens.Tokenize($"CHECK (value > 0) ON CONFLICT {policy}"));
        await Assert.That(keys.Checks.IsEmpty).IsTrue();
    }

    /// <summary>Captures multiple named and unnamed inline checks alongside other constraints.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InlineChecksRetainOrderAndFollowingConstraints()
    {
        var keys = new SqliteImportKeys();
        const int expected = 2;
        var column = SqliteDdlColumn.Parse(SqliteDdlTokens.Tokenize("value INTEGER CONSTRAINT positive CHECK (value > 0) CHECK ((value < 10)) NOT NULL"), keys);

        await Assert.That(keys.Checks.Length).IsEqualTo(expected);
        await Assert.That(string.Join(' ', keys.Checks[0])).IsEqualTo("value > 0");
        await Assert.That(string.Join(' ', keys.Checks[1])).IsEqualTo("( value < 10 )");
        await Assert.That(column.NotNull).IsTrue();
    }
}
