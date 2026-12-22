// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks conservative application table scan hints independently of residual execution.</summary>
public sealed class ApplicationTablePushdownTests
{
    /// <summary>All schema ordinals.</summary>
    private const string AllColumns = "0,1,2";

    /// <summary>Ordinal of the value column.</summary>
    private const int ValueColumn = 1;

    /// <summary>Ordinal of the text column.</summary>
    private const int TextColumn = 2;

    /// <summary>Safe unfiltered row bound.</summary>
    private const int RowLimit = 3;

    /// <summary>Checks requested projection includes predicate dependencies in schema order.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ProjectionIncludesFilterDependencies()
    {
        var scan = SqlApplicationPushdown.Plan(SqlGrammar.Parse("SELECT label FROM app_readings() WHERE value >= 2"), Function(), []);
        await Assert.That(string.Join(',', scan.Projection)).IsEqualTo($"{ValueColumn},{TextColumn}");
        await Assert.That(scan.Filters.Count).IsEqualTo(1);
        await Assert.That(scan.Filters[0].Column).IsEqualTo(ValueColumn);
        await Assert.That(scan.Filters[0].Operator).IsEqualTo(">=");
        await Assert.That(scan.Limit).IsNull();
    }

    /// <summary>Only a simple unfiltered projection can receive an early limit.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SimpleProjectionReceivesLimit()
    {
        object?[] arguments = ["source"];
        var scan = SqlApplicationPushdown.Plan(SqlGrammar.Parse("SELECT id FROM app_readings() LIMIT 3"), Function(), arguments);
        await Assert.That(string.Join(',', scan.Projection)).IsEqualTo("0");
        await Assert.That(scan.Limit).IsEqualTo(RowLimit);
        await Assert.That(scan.Filters.Count).IsEqualTo(0);
        await Assert.That(scan.Arguments[0]).IsEqualTo("source");
    }

    /// <summary>Unsafe early limits are withheld when later operators can change membership.</summary>
    /// <param name="sql">Query containing a limit and a blocking operator.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT id FROM app_readings() WHERE value > 0 LIMIT 3")]
    [Arguments("SELECT id FROM app_readings() ORDER BY value LIMIT 3")]
    [Arguments("SELECT id FROM app_readings() LIMIT 3 OFFSET 1")]
    [Arguments("SELECT COUNT(*) FROM app_readings() LIMIT 3")]
    [Arguments("SELECT DISTINCT id FROM app_readings() LIMIT 3")]
    public async Task ComplexQueriesDoNotReceiveLimit(string sql)
    {
        var scan = SqlApplicationPushdown.Plan(SqlGrammar.Parse(sql), Function(), []);
        await Assert.That(scan.Limit).IsNull();
    }

    /// <summary>Disabling hints preserves every source column and removes filters and limits.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DisabledPushdownRequestsCompleteRows()
    {
        var function = Function(false);
        var scan = SqlApplicationPushdown.Plan(SqlGrammar.Parse("SELECT id FROM app_readings() WHERE value > 0 LIMIT 3"), function, []);
        await Assert.That(string.Join(',', scan.Projection)).IsEqualTo(AllColumns);
        await Assert.That(scan.Filters.Count).IsEqualTo(0);
        await Assert.That(scan.Limit).IsNull();
    }

    /// <summary>Unsupported Boolean filters conservatively retain all columns.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OrPredicateDoesNotReceivePartialFilter()
    {
        var scan = SqlApplicationPushdown.Plan(SqlGrammar.Parse("SELECT id FROM app_readings() WHERE value > 0 OR label = 'x' LIMIT 3"), Function(), []);
        await Assert.That(string.Join(',', scan.Projection)).IsEqualTo(AllColumns);
        await Assert.That(scan.Filters.Count).IsEqualTo(0);
        await Assert.That(scan.Limit).IsNull();
    }

    /// <summary>Unknown projected fields conservatively retain the complete source schema for residual binding.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UnknownProjectionRequestsCompleteRows()
    {
        var scan = SqlApplicationPushdown.Plan(SqlGrammar.Parse("SELECT missing FROM app_readings()"), Function(), []);
        await Assert.That(string.Join(',', scan.Projection)).IsEqualTo(AllColumns);
        await Assert.That(scan.Filters.Count).IsEqualTo(0);
        await Assert.That(scan.Limit).IsNull();
    }

    /// <summary>Creates a schema-only table function.</summary>
    /// <param name="enabled">Whether hints are enabled.</param>
    /// <returns>Registration.</returns>
    private static ApplicationTableFunction Function(bool enabled = true) =>
        new("app_readings", [], [new("id", typeof(int)), new("value", typeof(int)), new("label", typeof(string))], static (_, _) => Empty()) { EnablePushdown = enabled };

    /// <summary>Provides an empty batch sequence without executing a scan.</summary>
    /// <returns>No batches.</returns>
    private static async IAsyncEnumerable<IReadOnlyList<object?[]>> Empty()
    {
        await Task.CompletedTask;
        yield break;
    }
}
