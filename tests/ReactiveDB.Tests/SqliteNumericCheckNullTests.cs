// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks normalization of SQLite null predicate shorthand.</summary>
public sealed class SqliteNumericCheckNullTests
{
    /// <summary>Null shorthand is preserved as the corresponding standard predicate for every SQLite affinity.</summary>
    /// <param name="type">SQLite declared column type.</param>
    /// <param name="suffix">SQLite null predicate shorthand.</param>
    /// <param name="expected">Normalized destination predicate.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("INTEGER", "ISNULL", "IS NULL")]
    [Arguments("INTEGER", "NOTNULL", "IS NOT NULL")]
    [Arguments("INTEGER", "NOT NULL", "IS NOT NULL")]
    [Arguments("NUMERIC", "ISNULL", "IS NULL")]
    [Arguments("NUMERIC", "NOTNULL", "IS NOT NULL")]
    [Arguments("NUMERIC", "NOT NULL", "IS NOT NULL")]
    [Arguments("REAL", "ISNULL", "IS NULL")]
    [Arguments("REAL", "NOTNULL", "IS NOT NULL")]
    [Arguments("REAL", "NOT NULL", "IS NOT NULL")]
    [Arguments("TEXT", "ISNULL", "IS NULL")]
    [Arguments("TEXT", "NOTNULL", "IS NOT NULL")]
    [Arguments("TEXT", "NOT NULL", "IS NOT NULL")]
    [Arguments("BLOB", "ISNULL", "IS NULL")]
    [Arguments("BLOB", "NOTNULL", "IS NOT NULL")]
    [Arguments("BLOB", "NOT NULL", "IS NOT NULL")]
    public async Task NullShorthandIsNormalizedForEveryAffinity(string type, string suffix, string expected)
    {
        var declaration = SqliteCheckPlan.Declare($"value {suffix}", type);

        await Assert.That(declaration.Contains($"CHECK (\"value\" {expected})", StringComparison.Ordinal)).IsTrue();
    }
}
