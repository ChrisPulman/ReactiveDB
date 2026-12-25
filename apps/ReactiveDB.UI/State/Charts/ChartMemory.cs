// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Charts;

namespace ReactiveDB.UI.State.Charts;

/// <summary>Remembers how results are drawn, so that a query keeps its chart when it runs again.</summary>
internal sealed class ChartMemory
{
    /// <summary>Largest number of remembered charts.</summary>
    private const int Capacity = 100;

    /// <summary>Settings by source and columns.</summary>
    private readonly Dictionary<string, ChartSettings> _settings = [];

    /// <summary>Keys from the oldest to the newest one.</summary>
    private readonly List<string> _order = [];

    /// <summary>Finds the settings of a similar result.</summary>
    /// <param name="session">Source.</param>
    /// <param name="names">Column names.</param>
    /// <returns>The settings, or null.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal ChartSettings? Find(IDataSession session, string[] names) => _settings.GetValueOrDefault(Key(session, names));

    /// <summary>Keeps the settings of a result.</summary>
    /// <param name="session">Source.</param>
    /// <param name="names">Column names.</param>
    /// <param name="settings">Settings.</param>
    internal void Keep(IDataSession session, string[] names, ChartSettings settings)
    {
        var key = Key(session, names);
        _ = _order.Remove(key);
        _order.Add(key);
        _settings[key] = settings;
        if (_order.Count <= Capacity)
        {
            return;
        }

        _ = _settings.Remove(_order[0]);
        _order.RemoveAt(0);
    }

    /// <summary>Creates a key.</summary>
    /// <param name="session">Source.</param>
    /// <param name="names">Column names.</param>
    /// <returns>Text that is equal for results with the same columns.</returns>
    private static string Key(IDataSession session, string[] names) => $"{session.Name}\n{string.Join('\n', names)}";
}
