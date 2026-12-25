// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.State.Tables;

/// <summary>Remembers the arrangement of every table that was open while the application runs. It is used on the interface thread.</summary>
internal sealed class ArrangementMemory
{
    /// <summary>Arrangements by table identity.</summary>
    private readonly Dictionary<string, TableArrangement> _tables = [];

    /// <summary>Gets or sets a value indicating whether rows are read again whenever the source changes.</summary>
    internal bool RefreshesAutomatically { get; set; }

    /// <summary>Gets the arrangement of a table.</summary>
    /// <param name="key">Table identity.</param>
    /// <returns>The arrangement, which shows everything for an unknown table.</returns>
    internal TableArrangement Get(string key) => _tables.GetValueOrDefault(key) ?? new TableArrangement();

    /// <summary>Stores the arrangement of a table.</summary>
    /// <param name="key">Table identity.</param>
    /// <param name="arrangement">Arrangement.</param>
    internal void Set(string key, TableArrangement arrangement) => _tables[key] = arrangement;
}
