// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Charts;

/// <summary>The combined values of one group.</summary>
/// <param name="Name">Display name.</param>
/// <param name="Place">Number or time of the group, or zero for a name.</param>
/// <param name="Totals">Values by series. Missing ones are null.</param>
internal sealed record ChartGroup(string Name, double Place, ChartTotal?[] Totals)
{
    /// <summary>Returns the size of the group for sorting.</summary>
    /// <param name="aggregate">How values are combined.</param>
    /// <returns>The sum of the absolute values of all series.</returns>
    internal double Weight(ChartAggregate aggregate)
    {
        var weight = 0D;
        foreach (var total in Totals)
        {
            var value = total?.Value(aggregate) ?? 0;
            weight += double.IsNaN(value) ? 0 : Math.Abs(value);
        }

        return weight;
    }
}
