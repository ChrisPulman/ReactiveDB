// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks translation of SQLite numeric identity predicates.</summary>
public sealed class SqliteNumericCheckIdentityTests
{
    /// <summary>Numeric identity operators preserve their meaning for columns and signed integer constants.</summary>
    /// <param name="predicate">SQLite check predicate.</param>
    /// <param name="expected">Expected translated check fragment.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("reading IS low", "CHECK (\"reading\" IS NOT DISTINCT FROM \"low\")")]
    [Arguments("reading IS NOT high", "CHECK (\"reading\" IS DISTINCT FROM \"high\")")]
    [Arguments("reading IS DISTINCT FROM low", "CHECK (\"reading\" IS DISTINCT FROM \"low\")")]
    [Arguments("reading IS NOT DISTINCT FROM high", "CHECK (\"reading\" IS NOT DISTINCT FROM \"high\")")]
    [Arguments("reading", "CHECK (\"reading\" <> 0)")]
    [Arguments("NOT reading", "CHECK (NOT \"reading\" <> 0)")]
    [Arguments("(reading)", "CHECK ((\"reading\" <> 0))")]
    [Arguments("low and reading OR high", "CHECK (\"low\" <> 0 AND \"reading\" <> 0 OR \"high\" <> 0)")]
    [Arguments("reading IS TRUE", "CHECK ((\"reading\" IS NOT NULL AND \"reading\" <> 0))")]
    [Arguments("reading IS NOT TRUE", "CHECK ((\"reading\" IS NULL OR \"reading\" = 0))")]
    [Arguments("reading IS FALSE", "CHECK ((\"reading\" IS NOT NULL AND \"reading\" = 0))")]
    [Arguments("reading is not false", "CHECK ((\"reading\" IS NULL OR \"reading\" <> 0))")]
    [Arguments("reading IS DISTINCT FROM TRUE", "CHECK ((\"reading\" IS NULL OR \"reading\" = 0))")]
    [Arguments("reading IS NOT DISTINCT FROM FALSE", "CHECK ((\"reading\" IS NOT NULL AND \"reading\" = 0))")]
    [Arguments("reading = TRUE", "CHECK (\"reading\" = 1)")]
    [Arguments("FALSE < reading", "CHECK (0 < \"reading\")")]
    [Arguments("reading IS 0", "CHECK (\"reading\" IS NOT DISTINCT FROM 0)")]
    [Arguments("reading IS NOT -7", "CHECK (\"reading\" IS DISTINCT FROM -7)")]
    [Arguments("reading IS DISTINCT FROM +42", "CHECK (\"reading\" IS DISTINCT FROM 42)")]
    [Arguments("reading IS NOT DISTINCT FROM -9223372036854775808", "CHECK (\"reading\" IS NOT DISTINCT FROM -9223372036854775808)")]
    [Arguments("[reading] is distinct from `HIGH`", "CHECK (\"reading\" IS DISTINCT FROM \"high\")")]
    public async Task DeclaresNumericIdentity(string predicate, string expected)
    {
        var declaration = SqliteNumericCheckPlan.Declare(predicate);

        await Assert.That(declaration.Contains(expected, StringComparison.Ordinal)).IsTrue();
    }

    /// <summary>A source column named true overrides the SQLite keyword in an identity test.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ColumnShadowsBooleanKeyword()
    {
        const int rootPage = 2;
        const string sql = "CREATE TABLE readings(reading INTEGER, [true] INTEGER, CHECK(reading IS TRUE))";
        var plan = new SqliteImportPlan(new("table", "readings", "readings", rootPage, sql));
        await Assert.That(plan.Declaration([default, default], [])).Contains("CHECK (\"reading\" IS NOT DISTINCT FROM \"true\")");
    }

    /// <summary>Unsupported identity operands cause the entire check to be omitted.</summary>
    /// <param name="predicate">SQLite check predicate containing an unsupported operand.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("reading IS missing")]
    [Arguments("reading IS NOT missing")]
    [Arguments("reading IS DISTINCT FROM missing")]
    [Arguments("reading IS NOT DISTINCT FROM missing")]
    [Arguments("reading IS TRUE OR missing IS FALSE")]
    [Arguments("reading IS 1.5")]
    [Arguments("reading IS DISTINCT FROM 9223372036854775808")]
    [Arguments("reading IS NOT DISTINCT FROM -9223372036854775809")]
    [Arguments("reading IS low + 1")]
    [Arguments("reading IS DISTINCT FROM")]
    [Arguments("reading IS low AND reading IS abs(high)")]
    public async Task OmitsUnsupportedNumericIdentity(string predicate)
    {
        var declaration = SqliteNumericCheckPlan.Declare(predicate);

        await Assert.That(declaration.Contains("CHECK (", StringComparison.Ordinal)).IsFalse();
    }
}
