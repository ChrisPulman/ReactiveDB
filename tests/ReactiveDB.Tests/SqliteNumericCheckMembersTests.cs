// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises numeric column references in imported SQLite membership checks.</summary>
public sealed class SqliteNumericCheckMembersTests
{
    /// <summary>Retains resolved column members and canonical signed integer literals.</summary>
    /// <param name="predicate">Source SQLite check predicate.</param>
    /// <param name="expected">Expected destination check fragment.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("reading IN (low, high)", "CHECK (\"reading\" IN (\"low\", \"high\"))")]
    [Arguments("reading NOT IN (low, high)", "CHECK (\"reading\" NOT IN (\"low\", \"high\"))")]
    [Arguments("reading IN (low, -002, +003, high)", "CHECK (\"reading\" IN (\"low\", -2, 3, \"high\"))")]
    [Arguments("reading NOT IN (+001, high, -4, low)", "CHECK (\"reading\" NOT IN (1, \"high\", -4, \"low\"))")]
    [Arguments("READING in ([LOW], `HIGH`)", "CHECK (\"reading\" IN (\"low\", \"high\"))")]
    public async Task Declare_ColumnMembers_EmitsResolvedCheck(string predicate, string expected)
    {
        var declaration = SqliteNumericCheckPlan.Declare(predicate);

        await Assert.That(declaration.Contains(expected, StringComparison.Ordinal)).IsTrue();
    }

    /// <summary>Omits an entire check when any membership expression is malformed or unresolved.</summary>
    /// <param name="predicate">Malformed or unsupported SQLite check predicate.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("reading IN ()")]
    [Arguments("reading IN (low,)")]
    [Arguments("reading IN (,low)")]
    [Arguments("reading IN (low,,high)")]
    [Arguments("reading IN (low high)")]
    [Arguments("reading NOT IN (low,)")]
    [Arguments("reading IN (low, missing)")]
    [Arguments("reading IN (low, +)")]
    [Arguments("reading IN (low, high) extra")]
    public async Task Declare_InvalidMembers_OmitsCheck(string predicate)
    {
        var declaration = SqliteNumericCheckPlan.Declare(predicate);

        await Assert.That(declaration.Contains("CHECK", StringComparison.OrdinalIgnoreCase)).IsFalse();
    }

    /// <summary>An unclosed membership list makes the containing schema malformed.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsUnclosedMembershipList() =>
        await Assert.That(static () => SqliteNumericCheckPlan.Declare("reading IN (low, high")).Throws<InvalidDataException>();
}
