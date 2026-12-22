// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks checked arithmetic errors and selection before computed reductions.</summary>
public sealed class ComputedReductionErrorsTests
{
    /// <summary>Maximum signed integer SQL literal.</summary>
    private const string Maximum = "2147483647";

    /// <summary>Minimum signed integer SQL literal.</summary>
    private const string Minimum = "-2147483648";

    /// <summary>Lowered global computed reduction.</summary>
    private const string AggregatePlan = "scan, computed input, aggregate";

    /// <summary>Lowered reduction after row selection.</summary>
    private const string WherePlan = "scan, filter, computed input, aggregate";

    /// <summary>Lowered reduction after aggregate-local selection.</summary>
    private const string FilterPlan = "scan, aggregate filter, computed input, aggregate";

    /// <summary>Expected checked failure marker from the shared fixture.</summary>
    private const string Overflow = "!OverflowException";

    /// <summary>Selected overflow remains observable in direct and nested arithmetic.</summary>
    /// <param name="expression">Computed integer expression.</param>
    /// <param name="left">Left input literal.</param>
    /// <param name="right">Right input literal.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("a + b", Maximum, "1")]
    [Arguments("a - b", Minimum, "1")]
    [Arguments("a * b", Maximum, "2")]
    [Arguments("a // b", Minimum, "-1")]
    [Arguments("(a + b) * b", Maximum, "1")]
    public async Task SelectedArithmeticPreservesOverflow(string expression, string left, string right)
    {
        var database = await CreateAsync(left, right);
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(database, $"SELECT COUNT({expression}) AS n FROM t", AggregatePlan);
        await Assert.That(result).IsEqualTo(Overflow);
    }

    /// <summary>WHERE and local FILTER suppress arithmetic for excluded overflowing rows.</summary>
    /// <param name="expression">Potentially overflowing expression.</param>
    /// <param name="left">Overflowing left input.</param>
    /// <param name="right">Overflowing right input.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("a + b", Maximum, "1")]
    [Arguments("a - b", Minimum, "1")]
    [Arguments("a * b", Maximum, "2")]
    [Arguments("a // b", Minimum, "-1")]
    [Arguments("(a + b) * b", Maximum, "1")]
    public async Task ExcludedArithmeticDoesNotThrow(string expression, string left, string right)
    {
        var database = await CreateAsync(left, right);
        var selected = await SqlVectorizedFixture.AssertEquivalentAsync(
            database,
            $"SELECT COUNT({expression}) AS n FROM t WHERE id = 1",
            WherePlan);
        var filtered = await SqlVectorizedFixture.AssertEquivalentAsync(
            database,
            $"SELECT COUNT({expression}) FILTER (WHERE id = 1) AS n FROM t",
            FilterPlan);
        await Assert.That(selected.StartsWith('!')).IsFalse();
        await Assert.That(filtered.StartsWith('!')).IsFalse();
        await Assert.That(selected).IsEqualTo("n=Int64:1;\n");
        await Assert.That(filtered).IsEqualTo(selected);
    }

    /// <summary>Builds one overflowing row followed by a safe row.</summary>
    /// <param name="left">Overflowing left input literal.</param>
    /// <param name="right">Overflowing right input literal.</param>
    /// <returns>Database containing the two rows.</returns>
    private static async Task<Database> CreateAsync(string left, string right)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE t(id INTEGER, a INTEGER, b INTEGER)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync($"INSERT INTO t VALUES (0,{left},{right}),(1,2,1)", CancellationToken.None);
        return database;
    }
}
