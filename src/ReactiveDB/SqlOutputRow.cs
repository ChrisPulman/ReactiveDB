// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;
using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Stores one result row with a case-insensitive index shared across the result set.</summary>
/// <param name="ordinals">Column positions in projection order.</param>
/// <param name="values">Values belonging to this row.</param>
internal sealed class SqlOutputRow(Dictionary<string, int> ordinals, object?[] values) : IReadOnlyDictionary<string, object?>
{
    /// <inheritdoc/>
    public int Count => values.Length;

    /// <inheritdoc/>
    public IEnumerable<string> Keys => ordinals.Keys;

    /// <inheritdoc/>
    public IEnumerable<object?> Values => SqlUnavailableValue.RevealAll(values);

    /// <summary>Gets the column positions, shared across the result set.</summary>
    internal Dictionary<string, int> Ordinals => ordinals;

    /// <inheritdoc/>
    public object? this[string key] => SqlUnavailableValue.Reveal(values[ordinals[key]]);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool ContainsKey(string key) => ordinals.ContainsKey(key);

    /// <inheritdoc/>
    public bool TryGetValue(string key, out object? value)
    {
        var found = ordinals.TryGetValue(key, out var index);
        value = found ? SqlUnavailableValue.Reveal(values[index]) : null;
        return found;
    }

    /// <inheritdoc/>
    public IEnumerator<KeyValuePair<string, object?>> GetEnumerator()
    {
        foreach (var (name, index) in ordinals)
        {
            yield return new(name, SqlUnavailableValue.Reveal(values[index]));
        }
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
