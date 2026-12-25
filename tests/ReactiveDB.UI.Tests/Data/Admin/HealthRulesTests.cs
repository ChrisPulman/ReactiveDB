// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Admin;

namespace ReactiveDB.UI.Tests.Data.Admin;

/// <summary>Checks when a metric becomes a remark.</summary>
public sealed class HealthRulesTests
{
    /// <summary>A healthy source has no remarks, and every metric has a remark when it is bad.</summary>
    /// <param name="metric">Metric.</param>
    /// <param name="good">Value without a remark.</param>
    /// <param name="bad">Value with a remark.</param>
    /// <param name="limit">Limit of the metric.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(HealthMetric.Connections, 10, 90, 100)]
    [Arguments(HealthMetric.Cache, 990_000, 500_000, 1_000_000)]
    [Arguments(HealthMetric.Wraparound, 1_000, 1_500_000_000, 2_000_000_000)]
    [Arguments(HealthMetric.Free, 1_000, 500_000_000, 1_000_000_000)]
    [Arguments(HealthMetric.Slow, 1, 500, 1_000)]
    [Arguments(HealthMetric.Dead, 0, 1, 0)]
    [Arguments(HealthMetric.Unanalyzed, 0, 2, 0)]
    [Arguments(HealthMetric.Invalid, 0, 2, 0)]
    [Arguments(HealthMetric.Blocked, 0, 1, 0)]
    [Arguments(HealthMetric.Idle, 0, 1, 0)]
    [Arguments(HealthMetric.Keys, 0, 1, 0)]
    [Arguments(HealthMetric.Engine, 0, 1, 0)]
    public async Task OnlyBadValuesAreReported(string metric, double good, double bad, double limit)
    {
        await Assert.That(HealthRules.Judge(new([], [[metric, good, limit]]))).IsEmpty();
        var findings = HealthRules.Judge(new([], [[metric, bad, limit]]));
        await Assert.That(findings.Count).IsEqualTo(1);
        await Assert.That(findings[0].Title).DoesNotContain(" %");
    }
}
