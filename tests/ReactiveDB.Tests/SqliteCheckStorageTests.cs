// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks preservation of SQLite CHECK constraints across storage types.</summary>
public sealed class SqliteCheckStorageTests
{
    /// <summary>Destination constraint keyword.</summary>
    private const string Constraint = "CHECK";

    /// <summary>Integer comparisons require integer or numeric affinity and BIGINT destination storage.</summary>
    /// <param name="type">SQLite declared type.</param>
    /// <param name="sample">Observed SQLite value, or null for no observation.</param>
    /// <param name="retained">Whether the constraint should be retained.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("INTEGER", null, true)]
    [Arguments("INTEGER", 2L, true)]
    [Arguments("NUMERIC", 2L, true)]
    [Arguments("NUMERIC", null, false)]
    [Arguments("INTEGER", 1.5D, false)]
    [Arguments("INTEGER", "text", false)]
    [Arguments("REAL", 2L, false)]
    [Arguments("TEXT", 2L, false)]
    [Arguments("BLOB", 2L, false)]
    [Arguments("TEXT", null, false)]
    [Arguments("BLOB", null, false)]
    public async Task IntegerComparisonRequiresCompatibleAffinityAndStorage(string type, object? sample, bool retained)
    {
        var declaration = SqliteCheckPlan.Declare("value >= 1", type, sample);
        await Assert.That(declaration.Contains(Constraint, StringComparison.OrdinalIgnoreCase)).IsEqualTo(retained);
    }

    /// <summary>Null predicates are preserved independently of affinity and destination storage.</summary>
    /// <param name="predicate">SQLite null predicate.</param>
    /// <param name="type">SQLite declared type.</param>
    /// <param name="sample">Observed SQLite value, or null for no observation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("value IS NULL", "INTEGER", null)]
    [Arguments("value IS NOT NULL", "INTEGER", null)]
    [Arguments("value IS NULL", "NUMERIC", null)]
    [Arguments("value IS NOT NULL", "NUMERIC", 2L)]
    [Arguments("value IS NULL", "REAL", null)]
    [Arguments("value IS NOT NULL", "REAL", 1.5D)]
    [Arguments("value IS NULL", "TEXT", null)]
    [Arguments("value IS NOT NULL", "TEXT", "text")]
    [Arguments("value IS NULL", "BLOB", null)]
    [Arguments("value IS NOT NULL", "BLOB", null)]
    public async Task NullPredicatesAreRetainedForAllStorage(string predicate, string type, object? sample)
    {
        var declaration = SqliteCheckPlan.Declare(predicate, type, sample);
        await Assert.That(declaration.Contains(Constraint, StringComparison.OrdinalIgnoreCase)).IsTrue();
    }

    /// <summary>Observed binary values also retain both forms of null predicate.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NullPredicatesAreRetainedForObservedBlob()
    {
        byte[] sample = [1, 2];
        var isNull = SqliteCheckPlan.Declare("value IS NULL", "BLOB", sample);
        var isNotNull = SqliteCheckPlan.Declare("value IS NOT NULL", "BLOB", sample);
        await Assert.That(isNull.Contains(Constraint, StringComparison.OrdinalIgnoreCase)).IsTrue();
        await Assert.That(isNotNull.Contains(Constraint, StringComparison.OrdinalIgnoreCase)).IsTrue();
    }
}
