// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;

namespace ReactiveDB;

/// <summary>Indexes fixed-schema integer, DOUBLE, Boolean and ordinal text rows using reusable lane storage.</summary>
/// <param name="width">Positive number of lanes in each logical row.</param>
internal sealed class SqlIntegerSetLanes(int width)
{
    /// <summary>Key components in the inline pair.</summary>
    private const int PairWidth = 2;

    /// <summary>Statement budget for retained rows.</summary>
    private readonly SqlStatementLimits _limits = SqlStatementLimits.Active;

    /// <summary>Stores single-lane keys inline.</summary>
    private readonly HashSet<(bool Valid, long Bits)>? _single = width == 1 ? [] : null;

    /// <summary>Stores two-lane keys inline.</summary>
    private readonly HashSet<((bool Valid, long Bits) First, (bool Valid, long Bits) Second)>? _pair = width == PairWidth ? [] : null;

    /// <summary>Indexes wider rows by their values and packed validity words.</summary>
    private readonly IntegerSetIndex? _index = width > PairWidth ? new(IntegerSetOperation.Union) : null;

    /// <summary>Provides reusable value and validity storage for wider rows.</summary>
    private readonly long[]? _scratch = width > PairWidth ? new long[width + ((width - 1) / IntegerBatch.BitsPerWord) + 1] : null;

    /// <summary>Combined count for inline keys, including separately stored nulls.</summary>
    private int _retained;

    /// <summary>Stores single text keys directly, including null.</summary>
    private HashSet<string?>? _strings;

    /// <summary>Holds the single text key until the next probe.</summary>
    private string? _value;

    /// <summary>Maps distinct ordinal strings to stable identifiers within this enumeration.</summary>
    private Dictionary<string, int>? _symbols;

    /// <summary>Retains the first IEEE representation in each SQL equality class.</summary>
    private HashSet<long>? _numbers;

    /// <summary>Bounded cache of canonical DOUBLE bits for repeated composite readings.</summary>
    private long[]? _recent;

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

    /// <summary>Records the raw bits of a DOUBLE column and normalizes composite key peers.</summary>
    /// <param name="key">Position in the fixed schema.</param>
    /// <param name="valid">Whether this row has a value.</param>
    /// <param name="bits">Original IEEE representation.</param>
    internal void SetDouble(int key, bool valid, long bits)
    {
        if (!valid)
        {
            Key[key] = default;
            return;
        }

#if NET11_0_OR_GREATER
        _numbers ??= [with(DoubleComparer.Instance)];
#else
        _numbers ??= new(DoubleComparer.Instance);
#endif
        if (Key.Length == 1)
        {
            Key[key] = (true, bits);
            return;
        }

        Key[key] = (true, ResolveDouble(_numbers, bits));
    }

    /// <summary>Normalizes null lanes and records the current logical row.</summary>
    /// <returns>Whether the current key appears for the first time.</returns>
    internal bool Accept()
    {
        if (_strings is not null)
        {
            return Retain(_strings, _value);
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
            return _numbers is not null && Key[0].Valid ? Retain(_numbers, Key[0].Bits) : Retain(_single, Key[0]);
        }

        if (_pair is not null)
        {
            return Retain(_pair, (Key[0], Key[1]));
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

    /// <summary>Looks up a numeric peer and retains the first bit pattern when absent.</summary>
    /// <param name="numbers">SQL peer set for this enumeration.</param>
    /// <param name="bits">Original floating representation.</param>
    /// <returns>The retained representative.</returns>
    private static long InternDouble(HashSet<long> numbers, long bits)
    {
        if (numbers.TryGetValue(bits, out var representative))
        {
            return representative;
        }

        _ = numbers.Add(bits);
        return bits;
    }

    /// <summary>Charges each distinct inline row once across the physical sets.</summary>
    /// <typeparam name="T">Physical key type.</typeparam>
    /// <param name="keys">Inline key storage.</param>
    /// <param name="key">Candidate key.</param>
    /// <returns>Whether the candidate is new.</returns>
    private bool Retain<T>(HashSet<T> keys, T key)
    {
        if (_retained >= _limits.BufferRows && !keys.Contains(key))
        {
            _limits.CheckBuffer(_retained + 1L);
        }

        if (!keys.Add(key))
        {
            return false;
        }

        _retained++;
        return true;
    }

    /// <summary>Reuses only exact, previously established representatives across composite probes.</summary>
    /// <param name="numbers">SQL peer set for this enumeration.</param>
    /// <param name="bits">Original floating representation.</param>
    /// <returns>The first representation of this value in the peer set.</returns>
    private long ResolveDouble(HashSet<long> numbers, long bits)
    {
        const int cacheThreshold = 64;
        const int cacheSize = 512;
        if (numbers.Count < cacheThreshold)
        {
            return InternDouble(numbers, bits);
        }

        _recent ??= new long[cacheSize];
        ref var cached = ref _recent[HashCode.Combine(bits) & (cacheSize - 1)];

        // Empty entries contain zero, which may actually have a negative-zero representative.
        if (bits != 0 && cached == bits)
        {
            return cached;
        }

        cached = InternDouble(numbers, bits);
        return cached;
    }

    /// <summary>Uses the same numeric equality for direct DOUBLE keys as SQL grouping.</summary>
    private sealed class DoubleComparer : IEqualityComparer<long>
    {
        /// <summary>Shared stateless comparer.</summary>
        internal static readonly DoubleComparer Instance = new();

        /// <inheritdoc/>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public bool Equals(long x, long y) => SqlDoubleGroupKey.Equal(x, y);

        /// <inheritdoc/>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public int GetHashCode(long obj) => SqlDoubleGroupKey.Hash(obj);
    }
}
