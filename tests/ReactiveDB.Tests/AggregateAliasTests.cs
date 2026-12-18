// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks alternate aggregate spellings in each supported context.</summary>
public sealed class AggregateAliasTests
{
    /// <summary>Expected sum.</summary>
    private const double Four = 4;

    /// <summary>Expected sample variance.</summary>
    private const double Two = 2;

    /// <summary>Expected window total.</summary>
    private const double Three = 3;

    /// <summary>Expected window population variance.</summary>
    private const double Quarter = 0.25;

    /// <summary>Expected window sample variance.</summary>
    private const double Half = 0.5;

    /// <summary>Verifies ordinary and list reductions including empty inputs.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task OrdinaryAndLists()
    {
        await GroupingAssertions.CheckAsync("SELECT kahan_sum(v), variance_pop(v), var_sample(v) FROM (VALUES (1),(3),(NULL)) t(v)", [[Four, 1D, Two]]);
        await GroupingAssertions.CheckAsync("SELECT kahan_sum(i), variance_pop(i), var_sample(i) FROM range(0) t(i)", [[null, null, null]]);
        await GroupingAssertions.CheckAsync("SELECT kahan_sum(NULL), variance_pop(NULL), var_sample(NULL)", [[null, null, null]]);
        await GroupingAssertions.CheckAsync("SELECT variance_pop(i), var_sample(i) FROM range(1) t(i)", [[0D, null]]);
        await GroupingAssertions.CheckAsync("SELECT list_kahan_sum([1,NULL,3]), list_variance_pop([1,NULL,3]), list_var_sample([1,NULL,3])", [[Four, 1D, Two]]);
        await GroupingAssertions.CheckAsync("SELECT list_aggregate([1,3], 'kahan_sum'), list_aggregate([1,3], 'variance_pop'), list_aggregate([1,3], 'var_sample')", [[Four, 1D, Two]]);
        await GroupingAssertions.CheckAsync("SELECT list_kahan_sum([]), list_variance_pop([NULL]), list_var_sample([1])", [[null, null, null]]);
    }

    /// <summary>Rejects misspelled dispersion operation names.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task InvalidNames()
    {
        string[] names = ["VAR_POP", "VARIANCE_POP", "VAR_SAMP", "VAR_SAMPLE", "VARIANCE", "STDDEV_POP", "STDDEV_SAMP", "STDDEV"];
        foreach (var name in names)
        {
            await Assert.That(SqlDispersion.Supports(name)).IsTrue();
            for (var index = 0; index < name.Length; index++)
            {
                var invalid = string.Concat(name.AsSpan(0, index), "?", name.AsSpan(index + 1));
                await Assert.That(SqlDispersion.Supports(invalid)).IsFalse();
            }
        }
    }

    /// <summary>Verifies grouped filters and window frames.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task GroupsAndWindows()
    {
        await GroupingAssertions.CheckAsync(
            "SELECT g, kahan_sum(v) FILTER (WHERE v > 0), variance_pop(v) FILTER (WHERE v > 0), var_sample(v) FILTER (WHERE v > 0) "
            + "FROM (VALUES ('a',1),('a',3),('a',NULL),('b',-1)) t(g,v) GROUP BY g ORDER BY g",
            [["a", Four, 1D, Two], ["b", null, null, null]]);
        await GroupingAssertions.CheckAsync(
            "SELECT kahan_sum(i) OVER (ORDER BY i ROWS BETWEEN 1 PRECEDING AND CURRENT ROW), "
            + "variance_pop(i) OVER (ORDER BY i ROWS BETWEEN 1 PRECEDING AND CURRENT ROW), "
            + "var_sample(i) OVER (ORDER BY i ROWS BETWEEN 1 PRECEDING AND CURRENT ROW) FROM range(1,3) r(i)",
            [[1D, 0D, null], [Three, Quarter, Half]]);
    }
}
