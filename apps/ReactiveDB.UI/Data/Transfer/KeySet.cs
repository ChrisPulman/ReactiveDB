// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Hashing;
using System.Runtime.InteropServices;

namespace ReactiveDB.UI.Data.Transfer;

/// <summary>Remembers the keys of many rows in little memory: a bit for each whole number, and 16 bytes for a text of any length.</summary>
internal sealed class KeySet
{
    /// <summary>Number of low bits of a whole number that select a bit.</summary>
    private const int BitCount = 6;

    /// <summary>Whole numbers. Each entry holds 64 neighbors.</summary>
    private readonly Dictionary<long, ulong> _numbers = [];

    /// <summary>Digests of texts. Two of a billion texts share one with a probability below one to 10^20.</summary>
    private readonly HashSet<UInt128> _texts = [];

    /// <summary>Values whose text can differ although they are equal, such as dates with an offset.</summary>
    private readonly HashSet<object> _others = [];

    /// <summary>Remembers a key.</summary>
    /// <param name="key">Value of the only key column, or the text of all of them.</param>
    /// <returns>Whether it is new.</returns>
    internal bool Add(object key) => key switch
    {
        int small => AddNumber(small),
        long large => AddNumber(large),
        string text => _texts.Add(XxHash128.HashToUInt128(MemoryMarshal.AsBytes(text.AsSpan()))),
        _ => _others.Add(key),
    };

    /// <summary>Remembers a whole number.</summary>
    /// <param name="number">The number.</param>
    /// <returns>Whether it is new.</returns>
    private bool AddNumber(long number)
    {
        ref var bits = ref CollectionsMarshal.GetValueRefOrAddDefault(_numbers, number >> BitCount, out _);
        var bit = 1UL << (int)(number & ((1 << BitCount) - 1));
        var isNew = (bits & bit) == 0;
        bits |= bit;
        return isNew;
    }
}
