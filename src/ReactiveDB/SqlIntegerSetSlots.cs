// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;

namespace ReactiveDB;

/// <summary>Assigns stable distinct slots while compactly storing nullable integer keys.</summary>
/// <param name="width">Number of key components.</param>
/// <param name="comparer">Fallback tuple comparer.</param>
/// <param name="enabled">Whether integer specialization is permitted.</param>
internal sealed class SqlIntegerSetSlots(int width, IEqualityComparer<object?[]> comparer, bool enabled)
{
    /// <summary>Number of keys stored inline in a pair.</summary>
    private const int PairWidth = 2;

    /// <summary>Represents null outside the integer range.</summary>
    private const long Null = long.MinValue;

    /// <summary>Statement budget for distinct keys.</summary>
    private readonly SqlStatementLimits _limits = SqlStatementLimits.Active;

    /// <summary>Compact single-component slots.</summary>
    private Dictionary<long, int>? _single = enabled && width == 1 ? new() : null;

    /// <summary>Compact two-component slots.</summary>
    private Dictionary<(long First, long Second), int>? _pair = enabled && width == PairWidth ? new() : null;

    /// <summary>General slots after promotion or when specialization is disabled.</summary>
    private Dictionary<object?[], int>? _general = !enabled || width is not (1 or PairWidth)
#if NET11_0_OR_GREATER
        ? [with(comparer)]
#else
        ? new(comparer)
#endif
        : null;

    /// <summary>Finds a tuple or assigns its first-occurrence slot.</summary>
    /// <param name="key">Reusable probe, replaced when retained by the general index.</param>
    /// <param name="exists">Whether the tuple was already present.</param>
    /// <returns>The stable slot for the tuple.</returns>
    internal int Locate(ref object?[] key, out bool exists)
    {
        if (_single is not null && TryEncode(key[0], out var first))
        {
            _limits.CheckKey(_single, first);
            ref var slot = ref CollectionsMarshal.GetValueRefOrAddDefault(_single, first, out exists);
            if (!exists)
            {
                slot = _single.Count - 1;
            }

            return slot;
        }

        if (_pair is not null && TryEncode(key[0], out first) && TryEncode(key[1], out var second))
        {
            _limits.CheckKey(_pair, (first, second));
            ref var slot = ref CollectionsMarshal.GetValueRefOrAddDefault(_pair, (first, second), out exists);
            if (!exists)
            {
                slot = _pair.Count - 1;
            }

            return slot;
        }

        var index = _general ?? Promote();
        _limits.CheckKey(index, key);
        ref var generalSlot = ref CollectionsMarshal.GetValueRefOrAddDefault(index, key, out exists);
        if (!exists)
        {
            generalSlot = index.Count - 1;
            key = new object?[key.Length];
        }

        return generalSlot;
    }

    /// <summary>Encodes a nullable integer without retaining its boxed value.</summary>
    /// <param name="value">Runtime key component.</param>
    /// <param name="encoded">Integer value or null sentinel.</param>
    /// <returns>Whether the component supports compact storage.</returns>
    private static bool TryEncode(object? value, out long encoded)
    {
        encoded = value is int integer ? integer : Null;
        return value is null or int;
    }

    /// <summary>Restores an integer component with its original runtime type.</summary>
    /// <param name="value">Compact component.</param>
    /// <returns>A boxed integer or null.</returns>
    private static int? Decode(long value) => value == Null ? null : (int)value;

    /// <summary>Permanently converts compact keys to tuples without changing their slots.</summary>
    /// <returns>The general index.</returns>
    private Dictionary<object?[], int> Promote()
    {
        var index = new Dictionary<object?[], int>(comparer);
        if (_single is not null)
        {
            foreach (var entry in _single)
            {
                index.Add([Decode(entry.Key)], entry.Value);
            }

            _single = null;
        }

        if (_pair is not null)
        {
            foreach (var entry in _pair)
            {
                index.Add([Decode(entry.Key.First), Decode(entry.Key.Second)], entry.Value);
            }

            _pair = null;
        }

        _general = index;
        return index;
    }
}
