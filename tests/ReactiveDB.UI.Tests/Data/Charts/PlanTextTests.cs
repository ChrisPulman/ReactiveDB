// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using ReactiveDB.UI.Data.Charts.Plans;
using ReactiveDB.UI.Views.Charts;

namespace ReactiveDB.UI.Tests.Data.Charts;

/// <summary>Checks how the texts of servers become steps.</summary>
public sealed class PlanTextTests
{
    /// <summary>Lists every available source.</summary>
    /// <returns>Adapter names.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static IEnumerable<string> Sources() => ChartScope.Sources();

    /// <summary>A plan with very many nested steps is shown as text instead of a problem of the reader.</summary>
    /// <param name="depth">Nested steps.</param>
    /// <param name="count">Shown steps.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(20, 21)]
    [Arguments(200, 0)]
    public async Task ReadsDeepPlans(int depth, int count)
    {
        var (server, other) = (new StringBuilder(), new StringBuilder());
        for (var level = 0; level < depth; level++)
        {
            _ = server.Append("{\"Node Type\":\"Nested Loop\",\"Plans\":[");
            _ = other.Append("{\"temporary_table\":");
        }

        _ = server.Append("{\"Node Type\":\"Seq Scan\",\"Relation Name\":\"t\"}").Insert(0, "[{\"Plan\":");
        _ = other.Append("{\"table\":{\"table_name\":\"t\"}}").Insert(0, "{\"query_block\":");
        for (var level = 0; level < depth; level++)
        {
            _ = server.Append("]}");
            _ = other.Append('}');
        }

        foreach (var plan in new[] { PostgreSqlPlan.Read(server.Append("}]").ToString()), MySqlPlan.Read(other.Append('}').ToString()) })
        {
            await Assert.That(Count(plan)).IsEqualTo(count);
            await Assert.That(plan.Source).Contains("Seq Scan").Or.Contains("table_name");
            await Assert.That(plan.Note?.Contains("Show source text", StringComparison.Ordinal) == true).IsEqualTo(count == 0);
        }
    }

    /// <summary>The summary of an estimated plan says nothing about earlier runs of the query.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SummarizesEstimatedPlans() =>
        await Assert.That(PlanText.Summary(PostgreSqlPlan.Read("""[{"Plan": {"Node Type": "Seq Scan", "Relation Name": "t"}}]"""))).IsEqualTo("Estimated without running the query.");

    /// <summary>Parallel workers share the time of a step, so their times are not added.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SharesTheTimeOfWorkers()
    {
        const string json = """
            [{"Execution Time": 52, "Plan": {
              "Node Type": "Gather", "Plan Rows": 100, "Actual Total Time": 50, "Actual Rows": 300, "Actual Loops": 1, "Workers Planned": 2, "Workers Launched": 2,
              "Plans": [{"Node Type": "Seq Scan", "Relation Name": "t", "Alias": "t", "Filter": "(n = 1)", "Plan Rows": 40, "Actual Total Time": 45, "Actual Rows": 100, "Actual Loops": 3,
                "Rows Removed by Filter": 900}]}}]
            """;
        var gather = PostgreSqlPlan.Read(json).Nodes[0];
        var scan = gather.Children[0];
        await Assert.That(PlanText.Facts(scan)).IsEqualTo("reads 3,000 rows · returned 300 rows · expected 120 rows · 45 ms");
        await Assert.That(PlanText.Facts(gather)).IsEqualTo("returned 300 rows · expected 100 rows · 50 ms");
    }

    /// <summary>A comment after the semicolon does not become a part of the explained query.</summary>
    /// <param name="adapter">Adapter name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(nameof(Sources))]
    public async Task IgnoresLastComments(string adapter)
    {
        await using var scope = await ChartScope.OpenAsync(adapter);
        _ = await scope.Session.ExecuteAsync("CREATE TABLE t (n INTEGER)", default);
        var plan = await PlanReader.ReadAsync(scope.Session, "SELECT * FROM t; -- every row; really", false, default);
        await Assert.That(plan.Nodes.Count).IsGreaterThan(0);
    }

    /// <summary>Counts the steps of a plan.</summary>
    /// <param name="plan">Plan.</param>
    /// <returns>The number of steps.</returns>
    private static int Count(PlanResult plan)
    {
        var count = 0;
        foreach (var _ in plan.Flatten())
        {
            count++;
        }

        return count;
    }
}
