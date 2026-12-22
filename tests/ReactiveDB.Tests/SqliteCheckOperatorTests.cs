// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks translation of SQLite CHECK comparison operators.</summary>
public sealed class SqliteCheckOperatorTests
{
    /// <summary>Comparison operators are emitted with the expected normalized spelling.</summary>
    /// <param name="predicate">SQLite CHECK predicate.</param>
    /// <param name="expected">Expected declaration fragment.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("value < 1", "CHECK (\"value\" < 1)")]
    [Arguments("value > 1", "CHECK (\"value\" > 1)")]
    [Arguments("value <= 1", "CHECK (\"value\" <= 1)")]
    [Arguments("value >= 1", "CHECK (\"value\" >= 1)")]
    [Arguments("value = 1", "CHECK (\"value\" = 1)")]
    [Arguments("value == 1", "CHECK (\"value\" = 1)")]
    [Arguments("value <> 1", "CHECK (\"value\" <> 1)")]
    [Arguments("value != 1", "CHECK (\"value\" <> 1)")]
    [Arguments("value>=1", "CHECK (\"value\" >= 1)")]
    [Arguments("value/* comment */>=/* comment */1", "CHECK (\"value\" >= 1)")]
    [Arguments("value -- comment\n >= 1", "CHECK (\"value\" >= 1)")]
    [Arguments("\"value\" >= 1", "CHECK (\"value\" >= 1)")]
    [Arguments("`value`>=1", "CHECK (\"value\" >= 1)")]
    [Arguments("[value]>=1", "CHECK (\"value\" >= 1)")]
    public async Task DeclaresComparisons(string predicate, string expected)
    {
        var declaration = SqliteCheckPlan.Declare(predicate);

        await Assert.That(declaration.Contains(expected, StringComparison.Ordinal)).IsTrue();
    }
}
