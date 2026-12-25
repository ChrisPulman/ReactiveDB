// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data;

/// <summary>Column names discovered by one producer while a view reads them from another thread.</summary>
internal sealed class ColumnNames
{
    /// <summary>The current immutable array, replaced whenever a column is discovered.</summary>
    private string[] _names = [];

    /// <summary>Gets the names discovered so far.</summary>
    internal string[] Current => Volatile.Read(ref _names);

    /// <summary>Publishes a complete set of names.</summary>
    /// <param name="names">Ordered names owned by this instance.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Set(string[] names) => Volatile.Write(ref _names, names);

    /// <summary>Finds a column, appending it when a later row introduces it.</summary>
    /// <param name="name">Case sensitive column name.</param>
    /// <returns>The zero-based ordinal.</returns>
    internal int FindOrAdd(string name)
    {
        var names = _names;
        var index = Array.IndexOf(names, name);
        if (index >= 0)
        {
            return index;
        }

        Set([.. names, name]);
        return names.Length;
    }
}
