// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks domain validation and null operands in migrated predicates.</summary>
public sealed class SqliteNumericCheckDomainTests
{
    /// <summary>Destination constraint marker.</summary>
    private const string Constraint = "CHECK";

    /// <summary>Retains SQL unknown results in numeric predicates.</summary>
    /// <param name="predicate">Source check.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("reading IN (NULL, low, high)")]
    [Arguments("reading NOT BETWEEN NULL AND high")]
    [Arguments("reading IS DISTINCT FROM NULL")]
    [Arguments("reading IS NOT DISTINCT FROM NULL")]
    public async Task RetainsNullOperands(string predicate) =>
        await Assert.That(SqliteNumericCheckPlan.Declare(predicate)).Contains(Constraint);

    /// <summary>Rejects malformed or incompatible expressions without retaining a prefix.</summary>
    /// <param name="predicate">Source check.</param>
    /// <param name="type">SQLite affinity.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("value IS DISTINCT 1", "INTEGER")]
    [Arguments("value", "TEXT")]
    [Arguments("NOT value", "BLOB")]
    [Arguments("value IS TRUE", "TEXT")]
    [Arguments("value IS 1", "TEXT")]
    [Arguments("1 = value", "TEXT")]
    [Arguments("value = 1", "BLOB")]
    public async Task RejectsInvalidDomains(string predicate, string type) =>
        await Assert.That(SqliteCheckPlan.Declare(predicate, type)).DoesNotContain(Constraint);

    /// <summary>Rejects thresholds requiring rounding and retains exact binary fractions.</summary>
    /// <param name="predicate">Source check.</param>
    /// <param name="retained">Whether the predicate can be retained exactly.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("value IN (0, 1, 2.5)", true)]
    [Arguments("value BETWEEN -1 AND 1", true)]
    [Arguments("value = 0.1", false)]
    [Arguments("value >= 9007199254740993", false)]
    [Arguments("value", true)]
    [Arguments("value IS NOT FALSE", true)]
    [Arguments("value = 1e2", true)]
    [Arguments("value BETWEEN 125e-3 AND 2.5E+1", true)]
    [Arguments("value IN (-.5e0, 1.25e1, 0e-28)", true)]
    [Arguments("value = 1e-1", false)]
    [Arguments("value = 1e-29", false)]
    [Arguments("value = 1e29", false)]
    [Arguments("value = 1e-2147483648", false)]
    [Arguments("value = 1e2147483648", false)]
    [Arguments("value = 99999999999999999999999999999e0", false)]
    [Arguments("value = 99e28", false)]
    [Arguments("value > 9223372036854775808", false)]
    [Arguments("value = -9223372036854775808", true)]
    [Arguments("0.25 < value", true)]
    public async Task ChecksRealThresholds(string predicate, bool retained)
    {
        var declaration = SqliteCheckPlan.Declare(predicate, "REAL");
        await Assert.That(declaration.Contains(Constraint, StringComparison.Ordinal)).IsEqualTo(retained);
    }
}
