// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;
using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Stores one or two projected values directly in an independently owned result row.</summary>
/// <param name="ordinals">Shared case-insensitive column positions.</param>
/// <param name="first">First projected value.</param>
/// <param name="second">Second projected value when present.</param>
internal sealed class SqlNarrowRow(Dictionary<string, int> ordinals, object? first, object? second) : IReadOnlyDictionary<string, object?>
{
    /// <inheritdoc/>
    public int Count => ordinals.Count;

    /// <inheritdoc/>
    public IEnumerable<string> Keys => ordinals.Keys;

    /// <inheritdoc/>
    public IEnumerable<object?> Values
    {
        get
        {
            yield return SqlUnavailableValue.Reveal(first);
            if (Count > 1)
            {
                yield return SqlUnavailableValue.Reveal(second);
            }
        }
    }

    /// <summary>Gets the column positions, shared across the result set.</summary>
    internal Dictionary<string, int> Ordinals => ordinals;

    /// <inheritdoc/>
    public object? this[string key] => SqlUnavailableValue.Reveal(ordinals[key] == 0 ? first : second);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool ContainsKey(string key) => ordinals.ContainsKey(key);

    /// <inheritdoc/>
    public bool TryGetValue(string key, out object? value)
    {
        if (ordinals.TryGetValue(key, out var position))
        {
            value = SqlUnavailableValue.Reveal(position == 0 ? first : second);
            return true;
        }

        value = null;
        return false;
    }

    /// <inheritdoc/>
    public IEnumerator<KeyValuePair<string, object?>> GetEnumerator()
    {
        foreach (var (name, position) in ordinals)
        {
            yield return new(name, SqlUnavailableValue.Reveal(position == 0 ? first : second));
        }
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
