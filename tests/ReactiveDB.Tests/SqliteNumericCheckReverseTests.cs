// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks translation of literal-first SQLite comparisons.</summary>
public sealed class SqliteNumericCheckReverseTests
{
    /// <summary>Valid signed integer comparisons with a literal first retain the check.</summary>
    /// <param name="predicate">SQLite CHECK predicate.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("value >= 0 AND -42 < value")]
    [Arguments("1e2 = value")]
    [Arguments("-42 < value")]
    [Arguments("+42 > value")]
    [Arguments("-42 <= value")]
    [Arguments("+42 >= value")]
    [Arguments("-42 = value")]
    [Arguments("+42 == value")]
    [Arguments("-42 <> value")]
    [Arguments("+42 != value")]
    [Arguments("-9223372036854775808 <= value")]
    [Arguments("+9223372036854775807 >= value")]
    public async Task RetainsLiteralFirstComparisons(string predicate)
    {
        var declaration = SqliteCheckPlan.Declare(predicate);

        await Assert.That(declaration.Contains("CHECK", StringComparison.OrdinalIgnoreCase)).IsTrue();
    }

    /// <summary>Unsupported literal-first expressions are omitted in full.</summary>
    /// <param name="predicate">SQLite CHECK predicate.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("-9223372036854775809 < value")]
    [Arguments("+9223372036854775808 > value")]
    [Arguments("1.5 = value")]
    [Arguments("1e-2 = value")]
    [Arguments("+-42 = value")]
    [Arguments("- = value")]
    [Arguments("-42 = missing")]
    public async Task OmitsUnsupportedLiteralFirstExpressions(string predicate)
    {
        var declaration = SqliteCheckPlan.Declare(predicate);

        await Assert.That(declaration.Contains("CHECK", StringComparison.OrdinalIgnoreCase)).IsFalse();
    }
}
