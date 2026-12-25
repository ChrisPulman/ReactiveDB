// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Charts;

/// <summary>Combines the values of each group and series. The number of groups in memory is limited.</summary>
/// <typeparam name="TKey">What tells groups apart.</typeparam>
internal sealed class ChartGroups<TKey>
    where TKey : notnull
{
    /// <summary>Groups that are kept apart. Later ones are combined.</summary>
    internal const int Maximum = 20_000;

    /// <summary>Totals by group and series, in the order of the first row.</summary>
    private readonly Dictionary<TKey, ChartTotal?[]> _groups = [];

    /// <summary>Gets the totals of the groups that did not fit.</summary>
    internal ChartTotal?[] Rest { get; } = new ChartTotal?[ChartSettings.MaximumSeries];

    /// <summary>Gets a value indicating whether some groups did not fit.</summary>
    internal bool IsFull { get; private set; }

    /// <summary>Gets a value indicating whether a group received several values for one series.</summary>
    internal bool IsCombined { get; private set; }

    /// <summary>Gets the number of groups.</summary>
    internal int Count => _groups.Count;

    /// <summary>Gets the group that receives values.</summary>
    internal ChartTotal?[] Current { get; private set; } = [];

    /// <summary>Selects the group of the next values.</summary>
    /// <param name="key">Group.</param>
    internal void Select(TKey key)
    {
        if (_groups.TryGetValue(key, out var totals))
        {
            Current = totals;
            return;
        }

        if (_groups.Count == Maximum)
        {
            IsFull = true;
            Current = Rest;
            return;
        }

        Current = new ChartTotal?[ChartSettings.MaximumSeries];
        _groups.Add(key, Current);
    }

    /// <summary>Adds a value to the selected group.</summary>
    /// <param name="series">Series.</param>
    /// <param name="value">Number.</param>
    internal void Add(int series, double value)
    {
        var total = Current[series];
        IsCombined |= total is not null;
        total ??= Current[series] = new();
        total.Add(value);
    }

    /// <summary>Lists the groups.</summary>
    /// <param name="name">Names a group.</param>
    /// <param name="order">Returns the place of a group.</param>
    /// <returns>Groups in the order of their first row.</returns>
    internal List<ChartGroup> List(Func<TKey, string> name, Func<TKey, double> order)
    {
        var groups = new List<ChartGroup>(_groups.Count);
        foreach (var (key, totals) in _groups)
        {
            groups.Add(new(name(key), order(key), totals));
        }

        return groups;
    }
}
