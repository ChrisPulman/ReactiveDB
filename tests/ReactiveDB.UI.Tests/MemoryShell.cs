// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using ReactiveDB.UI.Platform;

namespace ReactiveDB.UI.Tests;

/// <summary>Stores registry values in memory.</summary>
internal sealed class MemoryShell : IWindowsShell
{
    /// <summary>The values by key and name.</summary>
    private readonly Dictionary<(string Key, string Name), string> _values = [];

    /// <summary>Gets the number of Explorer notifications.</summary>
    internal int Notifications { get; private set; }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public string? Read(string key, string name) => _values.GetValueOrDefault((key, name));

    /// <inheritdoc/>
    public string[] ReadNames(string key)
    {
        var names = new List<string>();
        foreach (var entry in _values.Keys)
        {
            if (entry.Key == key)
            {
                names.Add(entry.Name);
            }
        }

        return [.. names];
    }

    /// <inheritdoc/>
    public void Write(string key, string name, string value) => _values[(key, name)] = value;

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void DeleteValue(string key, string name) => _values.Remove((key, name));

    /// <inheritdoc/>
    public void DeleteTree(string key)
    {
        // A dictionary allows removal during its own enumeration.
        foreach (var entry in _values.Keys)
        {
            if ($@"{entry.Key}\".StartsWith($@"{key}\", StringComparison.Ordinal))
            {
                _ = _values.Remove(entry);
            }
        }
    }

    /// <inheritdoc/>
    public void DeleteIfEmpty(string key)
    {
        // Keys exist here only while they hold values.
    }

    /// <inheritdoc/>
    public void NotifyChanged() => Notifications++;

    /// <summary>Lists every value.</summary>
    /// <returns>The values.</returns>
    internal List<string> Describe()
    {
        var values = new List<string>();
        foreach (var ((key, name), value) in _values)
        {
            values.Add($"{key}|{name}={value}");
        }

        return values;
    }
}
