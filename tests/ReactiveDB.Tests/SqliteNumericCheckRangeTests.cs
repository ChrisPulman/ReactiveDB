// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks translation of SQLite numeric range constraints with column bounds.</summary>
public sealed class SqliteNumericCheckRangeTests
{
    /// <summary>Retains range predicates and quotes each referenced column in the declaration.</summary>
    /// <param name="predicate">SQLite CHECK predicate.</param>
    /// <param name="expected">Expected CHECK fragment.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("reading BETWEEN low AND high", "CHECK (\"reading\" BETWEEN \"low\" AND \"high\")")]
    [Arguments("reading NOT BETWEEN low AND high", "CHECK (\"reading\" NOT BETWEEN \"low\" AND \"high\")")]
    [Arguments("reading BETWEEN -2 AND high", "CHECK (\"reading\" BETWEEN -2 AND \"high\")")]
    [Arguments("reading BETWEEN low AND +2", "CHECK (\"reading\" BETWEEN \"low\" AND 2)")]
    [Arguments("reading NOT BETWEEN -2 AND high", "CHECK (\"reading\" NOT BETWEEN -2 AND \"high\")")]
    [Arguments("reading NOT BETWEEN low AND +2", "CHECK (\"reading\" NOT BETWEEN \"low\" AND 2)")]
    public async Task DeclaresColumnRanges(string predicate, string expected)
    {
        var declaration = SqliteNumericCheckPlan.Declare(predicate);

        await Assert.That(declaration.Contains(expected, StringComparison.Ordinal)).IsTrue();
    }

    /// <summary>Omits an entire CHECK when its range expression is malformed or references an unknown column.</summary>
    /// <param name="predicate">Unsupported SQLite CHECK predicate.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("reading BETWEEN low")]
    [Arguments("reading BETWEEN low AND")]
    [Arguments("reading BETWEEN AND high")]
    [Arguments("reading BETWEEN low OR high")]
    [Arguments("reading NOT BETWEEN low AND")]
    [Arguments("reading BETWEEN missing AND high")]
    [Arguments("reading BETWEEN low AND missing")]
    [Arguments("reading BETWEEN low AND high trailing")]
    public async Task OmitsMalformedColumnRanges(string predicate)
    {
        var declaration = SqliteNumericCheckPlan.Declare(predicate);

        await Assert.That(declaration.Contains("CHECK", StringComparison.OrdinalIgnoreCase)).IsFalse();
    }
}
