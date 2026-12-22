// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises set and range predicates in imported SQLite checks.</summary>
public sealed class SqliteCheckSetTests
{
    /// <summary>Retains supported membership and range checks in the declaration.</summary>
    /// <param name="predicate">SQLite check predicate.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("value IN (1, 2, 3)")]
    [Arguments("value IN (-2, 0, 3)")]
    [Arguments("value NOT IN (-2, 0, 3)")]
    [Arguments("value BETWEEN 1 AND 3")]
    [Arguments("value BETWEEN -3 AND -1")]
    [Arguments("value NOT BETWEEN -3 AND 3")]
    public async Task RetainsSetAndRangeChecks(string predicate)
    {
        var declaration = SqliteCheckPlan.Declare(predicate);
        await Assert.That(declaration.Contains("CHECK", StringComparison.OrdinalIgnoreCase)).IsTrue();
    }

    /// <summary>Omits incomplete or unsupported membership and range checks.</summary>
    /// <param name="predicate">Malformed or unsupported SQLite check predicate.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("value IN (1,)")]
    [Arguments("value IN (,1)")]
    [Arguments("value IN (1,,2)")]
    [Arguments("value IN (1 2)")]
    [Arguments("value NOT IN (1,)")]
    [Arguments("value IN (SELECT 1)")]
    [Arguments("value BETWEEN 1 3")]
    [Arguments("value BETWEEN AND 3")]
    [Arguments("value BETWEEN 1 AND")]
    [Arguments("value NOT BETWEEN 1 AND")]
    [Arguments("value NOT LIKE '1'")]
    public async Task OmitsMalformedOrUnsupportedChecks(string predicate)
    {
        var declaration = SqliteCheckPlan.Declare(predicate);
        await Assert.That(declaration.Contains("CHECK", StringComparison.OrdinalIgnoreCase)).IsFalse();
    }
}
