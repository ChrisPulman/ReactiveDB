// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB.Tests;

/// <summary>Compares advisory table hints against complete engine evaluation.</summary>
public sealed class ApplicationTableEquivalenceTests
{
    /// <summary>First source row rejected by the identifier filter.</summary>
    private const int FirstId = 1;

    /// <summary>First matching identifier.</summary>
    private const int SecondId = 2;

    /// <summary>Identifier whose odd value requires residual filtering.</summary>
    private const int ThirdId = 3;

    /// <summary>Last matching identifier.</summary>
    private const int FourthId = 4;

    /// <summary>Last source identifier.</summary>
    private const int FifthId = 5;

    /// <summary>Number of rows requested by the real limit.</summary>
    private const int PageSize = 2;

    /// <summary>Expected arithmetic residual matches.</summary>
    private static readonly object?[] ResidualValues = [SecondId, FourthId];

    /// <summary>Expected filter-only matches.</summary>
    private static readonly object?[] FilterValues = [SecondId, ThirdId, FourthId, FifthId];

    /// <summary>Expected first page.</summary>
    private static readonly object?[] PageValues = [FirstId, SecondId];

    /// <summary>Partial conjunct hints leave remainder arithmetic to the engine.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task PartialConjunct_EnabledAndDisabledReturnSameRows()
    {
        const string sql = "SELECT id FROM app_equivalence() WHERE id >= 2 AND value % 2 = 0";
        var enabled = await Execute(sql, true);
        var disabled = await Execute(sql, false);
        await Assert.That(enabled.Values.SequenceEqual(disabled.Values)).IsTrue();
        await Assert.That(enabled.Values.SequenceEqual(ResidualValues)).IsTrue();
        await Assert.That(HasColumn(enabled.Scan, 1)).IsTrue();
        await Assert.That(enabled.Scan.Filters.Count).IsEqualTo(1);
        await Assert.That(enabled.Scan.Limit).IsNull();
        await Assert.That(disabled.Scan.Filters.Count).IsEqualTo(0);
    }

    /// <summary>Projection retains a column needed only by a filter.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task FilterOnlyColumn_EnabledAndDisabledReturnSameRows()
    {
        const string sql = "SELECT value FROM app_equivalence() WHERE id >= 2";
        var enabled = await Execute(sql, true);
        var disabled = await Execute(sql, false);
        await Assert.That(enabled.Values.SequenceEqual(disabled.Values)).IsTrue();
        await Assert.That(enabled.Values.SequenceEqual(FilterValues)).IsTrue();
        await Assert.That(HasColumn(enabled.Scan, 0)).IsTrue();
        await Assert.That(enabled.Scan.Filters.Count).IsEqualTo(1);
        await Assert.That(enabled.Scan.Filters[0].Column).IsEqualTo(0);
        await Assert.That(enabled.Scan.Filters[0].Operator).IsEqualTo(">=");
    }

    /// <summary>An unfiltered SQL limit preserves results when passed to the reader.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task Limit_EnabledAndDisabledReturnSamePage()
    {
        const string sql = "SELECT id FROM app_equivalence() LIMIT 2";
        var enabled = await Execute(sql, true);
        var disabled = await Execute(sql, false);
        await Assert.That(enabled.Values.SequenceEqual(disabled.Values)).IsTrue();
        await Assert.That(enabled.Values.SequenceEqual(PageValues)).IsTrue();
        await Assert.That(enabled.Scan.Limit).IsEqualTo((int?)PageSize);
        await Assert.That(disabled.Scan.Limit).IsNull();
    }

    /// <summary>A field before a line break does not request the other columns.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task Projection_LineBreakRequestsOnlySelectedColumns()
    {
        var result = await Execute("SELECT id\n, id AS again FROM app_equivalence() LIMIT 1", true);
        await Assert.That(result.Values.Length).IsEqualTo(PageSize);
        await Assert.That(HasColumn(result.Scan, 0)).IsTrue();
        await Assert.That(HasColumn(result.Scan, 1)).IsFalse();
    }

    /// <summary>Runs a public SQL query against an optionally hinted reader.</summary>
    /// <param name="sql">Query to evaluate.</param>
    /// <param name="enabled">Whether hints are enabled.</param>
    /// <returns>Projected values and the observed scan request.</returns>
    private static async Task<(object?[] Values, ApplicationTableScan Scan)> Execute(string sql, bool enabled)
    {
        ApplicationTableScan? observed = null;
        var function = new ApplicationTableFunction("app_equivalence", [], [new("id", typeof(int)), new("value", typeof(int))], (scan, token) =>
        {
            observed = scan;
            return Read(scan, token);
        }) { EnablePushdown = enabled };
        var database = new Database([], [new ApplicationTableExtension("equivalence", "1.0.0", [function])]);
        _ = await database.ExecuteSqlAsync("LOAD equivalence", CancellationToken.None);
        var rows = await database.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(observed).IsNotNull();
        var values = new List<object?>();
        foreach (var row in rows)
        {
            foreach (var value in row.Values)
            {
                values.Add(value);
            }
        }

        return (values.ToArray(), observed!);
    }

    /// <summary>Enforces only the supported identifier hint and leaves arithmetic residuals untouched.</summary>
    /// <param name="scan">Advisory scan request.</param>
    /// <param name="token">Execution cancellation.</param>
    /// <returns>One schema-width batch respecting requested columns.</returns>
    private static async IAsyncEnumerable<IReadOnlyList<object?[]>> Read(ApplicationTableScan scan, [EnumeratorCancellation] CancellationToken token)
    {
        await Task.Yield();
        var batch = new List<object?[]>();
        for (var id = FirstId; id <= FifthId; id++)
        {
            token.ThrowIfCancellationRequested();
            if (Rejected(scan, id))
            {
                continue;
            }

            if (scan.Limit is int limit && batch.Count >= limit)
            {
                break;
            }

            batch.Add([HasColumn(scan, 0) ? id : null, HasColumn(scan, 1) ? id : null]);
        }

        yield return batch;
    }

    /// <summary>Applies the reader's supported identifier hint.</summary>
    /// <param name="scan">Advisory scan request.</param>
    /// <param name="id">Candidate identifier.</param>
    /// <returns>Whether a supported hint excludes the row.</returns>
    private static bool Rejected(ApplicationTableScan scan, int id)
    {
        foreach (var filter in scan.Filters)
        {
            if (filter.Column == 0 && filter.Operator == ">=" && id < (int)filter.Value)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Checks whether a schema column was requested.</summary>
    /// <param name="scan">Scan request.</param>
    /// <param name="ordinal">Column ordinal.</param>
    /// <returns>Whether the column is projected.</returns>
    private static bool HasColumn(ApplicationTableScan scan, int ordinal)
    {
        foreach (var column in scan.Projection)
        {
            if (column == ordinal)
            {
                return true;
            }
        }

        return false;
    }
}
