// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks that unsupported SQLite predicates are omitted as a whole.</summary>
public sealed class SqliteCheckOmissionTests
{
    /// <summary>Unsupported constructs must not appear in the imported declaration.</summary>
    /// <param name="predicate">SQLite check predicate to omit.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("abs(value) > 0")]
    [Arguments("(abs(value) > 0)")]
    [Arguments("value IN 1")]
    [Arguments("value IS TRUE + 1")]
    [Arguments("value COLLATE NOCASE = 1")]
    [Arguments("value + 1 > 0")]
    [Arguments("value * 2 = 4")]
    [Arguments("missing > 0")]
    [Arguments("value = missing")]
    [Arguments("value >")]
    [Arguments("value > 0; DROP TABLE readings")]
    [Arguments("value > 0 AND abs(value) < 10")]
    [Arguments("abs(value) < 10 AND value > 0")]
    [Arguments("value > 0 OR missing = 1")]
    [Arguments("missing = 1 OR value > 0")]
    [Arguments("value > 0 AND")]
    [Arguments("value > 0 OR")]
    [Arguments("NOT")]
    public async Task OmitsWholeUnsupportedCheck(string predicate) =>
        await Assert.That(SqliteCheckPlan.Declare(predicate)).IsEqualTo("value BIGINT");

    /// <summary>Limits recursive work before translating deeply nested expressions.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OmitsOversizedExpression()
    {
        const int levels = 128;
        var predicate = $"{new string('(', levels)}value = 0{new string(')', levels)}";
        await Assert.That(SqliteCheckPlan.Declare(predicate)).IsEqualTo("value BIGINT");
    }
}
