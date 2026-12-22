// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks translation of numeric column-to-column comparisons in SQLite CHECK constraints.</summary>
public sealed class SqliteNumericCheckComparisonTests
{
    /// <summary>Comparison operators preserve the referenced columns and use normalized spelling.</summary>
    /// <param name="predicate">SQLite CHECK predicate.</param>
    /// <param name="expected">Expected declaration fragment.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("reading < high", "CHECK (\"reading\" < \"high\")")]
    [Arguments("reading > low", "CHECK (\"reading\" > \"low\")")]
    [Arguments("reading <= high", "CHECK (\"reading\" <= \"high\")")]
    [Arguments("reading >= low", "CHECK (\"reading\" >= \"low\")")]
    [Arguments("reading = low", "CHECK (\"reading\" = \"low\")")]
    [Arguments("reading == low", "CHECK (\"reading\" = \"low\")")]
    [Arguments("reading <> high", "CHECK (\"reading\" <> \"high\")")]
    [Arguments("reading != high", "CHECK (\"reading\" <> \"high\")")]
    [Arguments("LOW<=READING", "CHECK (\"low\" <= \"reading\")")]
    [Arguments("[low]/* comment */<=[reading]", "CHECK (\"low\" <= \"reading\")")]
    [Arguments("`reading` >= \"low\"", "CHECK (\"reading\" >= \"low\")")]
    public async Task DeclaresColumnComparisons(string predicate, string expected)
    {
        var declaration = SqliteNumericCheckPlan.Declare(predicate);

        await Assert.That(declaration.Contains(expected, StringComparison.Ordinal)).IsTrue();
    }
}
