// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;
using System.Diagnostics.CodeAnalysis;

namespace ReactiveDB.UI.Data.Transfer;

/// <summary>One row read by column name. Every row of a stream shares the names.</summary>
/// <param name="names">Column names in the order of the values.</param>
/// <param name="positions">Position of each name.</param>
/// <param name="values">Values.</param>
internal sealed class NamedRow(string[] names, Dictionary<string, int> positions, object?[] values) : IReadOnlyDictionary<string, object?>
{
    /// <inheritdoc/>
    public IEnumerable<string> Keys => names;

    /// <inheritdoc/>
    public IEnumerable<object?> Values => values;

    /// <inheritdoc/>
    public int Count => names.Length;

    /// <inheritdoc/>
    public object? this[string key] => values[positions[key]];

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public bool ContainsKey(string key) => positions.ContainsKey(key);

    /// <inheritdoc/>
    public bool TryGetValue(string key, [MaybeNullWhen(false)] out object? value)
    {
        var found = positions.TryGetValue(key, out var position);
        value = found ? values[position] : null;
        return found;
    }

    /// <inheritdoc/>
    public IEnumerator<KeyValuePair<string, object?>> GetEnumerator()
    {
        for (var index = 0; index < names.Length; index++)
        {
            yield return new(names[index], values[index]);
        }
    }

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
