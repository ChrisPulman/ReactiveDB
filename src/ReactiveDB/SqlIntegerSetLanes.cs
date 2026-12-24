// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;

namespace ReactiveDB;

/// <summary>Indexes fixed-schema integer, Boolean and ordinal text rows using reusable lane storage.</summary>
/// <param name="width">Positive number of lanes in each logical row.</param>
internal sealed class SqlIntegerSetLanes(int width)
{
    /// <summary>Key components in the inline pair.</summary>
    private const int PairWidth = 2;

    /// <summary>Stores single-lane keys inline.</summary>
    private readonly HashSet<(bool Valid, long Bits)>? _single = width == 1 ? [] : null;

    /// <summary>Stores two-lane keys inline.</summary>
    private readonly HashSet<((bool Valid, long Bits) First, (bool Valid, long Bits) Second)>? _pair = width == PairWidth ? [] : null;

    /// <summary>Indexes wider rows by their values and packed validity words.</summary>
    private readonly IntegerSetIndex? _index = width > PairWidth ? new(IntegerSetOperation.Union) : null;

    /// <summary>Provides reusable value and validity storage for wider rows.</summary>
    private readonly long[]? _scratch = width > PairWidth ? new long[width + ((width - 1) / IntegerBatch.BitsPerWord) + 1] : null;

    /// <summary>Stores single text keys directly, including null.</summary>
    private HashSet<string?>? _strings;

    /// <summary>Holds the single text key until the next probe.</summary>
    private string? _value;

    /// <summary>Maps distinct ordinal strings to stable identifiers within this enumeration.</summary>
    private Dictionary<string, int>? _symbols;

    /// <summary>Gets reusable lanes to populate before accepting a logical row.</summary>
    internal (bool Valid, long Bits)[] Key { get; } = new (bool Valid, long Bits)[width];

    /// <summary>Sets a fixed text position without boxing or retaining duplicate string instances.</summary>
    /// <param name="key">Position in the composite key.</param>
    /// <param name="value">Text from the current physical row, or null.</param>
    internal void SetText(int key, string? value)
    {
        if (Key.Length == 1)
        {
            _strings ??= [];
            _value = value;
            return;
        }

        if (value is null)
        {
            Key[key] = default;
            return;
        }

        _symbols ??= [];
        ref var id = ref CollectionsMarshal.GetValueRefOrAddDefault(_symbols, value, out var exists);
        if (!exists)
        {
            id = _symbols.Count;
        }

        Key[key] = (true, id);
    }

    /// <summary>Normalizes null lanes and records the current logical row.</summary>
    /// <returns>Whether the current key appears for the first time.</returns>
    internal bool Accept()
    {
        if (_strings is not null)
        {
            return _strings.Add(_value);
        }

        for (var i = 0; i < Key.Length; i++)
        {
            if (!Key[i].Valid)
            {
                Key[i].Bits = 0;
            }
        }

        if (_single is not null)
        {
            return _single.Add(Key[0]);
        }

        if (_pair is not null)
        {
            return _pair.Add((Key[0], Key[1]));
        }

        var scratch = _scratch!;
        scratch.AsSpan(Key.Length).Clear();
        for (var i = 0; i < Key.Length; i++)
        {
            scratch[i] = Key[i].Bits;
            if (Key[i].Valid)
            {
                scratch[Key.Length + (i / IntegerBatch.BitsPerWord)] |= 1L << (i % IntegerBatch.BitsPerWord);
            }
        }

        return _index!.Accept(scratch);
    }
}
