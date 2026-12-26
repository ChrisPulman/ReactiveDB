// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB;

/// <summary>Estimates group cardinality with a sparse prefix and bounded HyperLogLog registers.</summary>
internal sealed class SqlApproxDistinct
{
    /// <summary>SQL aggregate identifier.</summary>
    internal const string Name = "APPROX_COUNT_DISTINCT";

    /// <summary>Number of register address bits.</summary>
    private const int Precision = 12;

    /// <summary>Number of independent registers.</summary>
    private const int Size = 1 << Precision;

    /// <summary>Small groups avoid a full register array.</summary>
    private readonly ulong[] _prefix = new ulong[16];

    /// <summary>Maximum observed ranks per address.</summary>
    private byte[]? _registers;

    /// <summary>Occupied prefix slots.</summary>
    private int _count;

    /// <summary>Accumulates one non-null key using SQL grouping semantics.</summary>
    /// <typeparam name="T">Input value type.</typeparam>
    /// <param name="value">Observed key.</param>
    internal void Add<T>([System.Diagnostics.CodeAnalysis.DisallowNull] T value)
    {
        const ulong offset = 0x9E3779B97F4A7C15UL;
        var word = value switch
        {
            long number => SqlNumericKeys.Fold(number),
            int integer => SqlNumericKeys.Fold(integer),
            _ => Fingerprint(value),
        };

        var hash = SqlSampleRandom.Mix(unchecked(offset + word));
        AddHash(hash);
    }

    /// <summary>Combines a partition without retaining its observations or changing its state.</summary>
    /// <param name="other">Partition to combine, including an empty partition.</param>
    internal void Merge(SqlApproxDistinct other)
    {
        if (other._registers is null)
        {
            for (var i = 0; i < other._count; i++)
            {
                AddHash(other._prefix[i]);
            }

            return;
        }

        if (_registers is null)
        {
            _registers = new byte[Size];
            for (var i = 0; i < _count; i++)
            {
                Record(_registers, _prefix[i]);
            }
        }

        for (var i = 0; i < Size; i++)
        {
            _registers[i] = Math.Max(_registers[i], other._registers[i]);
        }
    }

    /// <summary>Uses linear counting at low occupancy and the harmonic estimator otherwise.</summary>
    /// <returns>Estimated number of distinct inputs.</returns>
    internal long Result()
    {
        if (_registers is null)
        {
            return _count;
        }

        const double alpha = 0.7213 / (1D + (1.079 / Size));
        const double cutoff = 2.5 * Size;
        var zeros = 0;
        var sum = 0D;
        foreach (var rank in _registers)
        {
            zeros += rank == 0 ? 1 : 0;
            sum += 1D / (1UL << rank);
        }

        var raw = alpha * Size * Size / sum;
        var estimate = zeros != 0 && raw <= cutoff ? Size * Math.Log((double)Size / zeros) : raw;
        return (long)Math.Round(estimate);
    }

    /// <summary>Preserves wide numeric keys and hashes text independently of the process seed.</summary>
    /// <param name="value">Non-null SQL key.</param>
    /// <returns>Word for the final mixing step.</returns>
    private static ulong Fingerprint(object value)
    {
        if (value is string text)
        {
            const ulong basis = 14_695_981_039_346_656_037UL;
            const ulong prime = 1_099_511_628_211UL;
            var hash = basis;
            foreach (var unit in text)
            {
                hash = unchecked((hash ^ unit) * prime);
            }

            return hash;
        }

        return SqlComparison.IsNumber(value) ? SqlNumericKeys.Fingerprint(value) : unchecked((uint)SqlJoinKeys.Hash(value));
    }

    /// <summary>Uses the high bits as an address and a sentinel to bound the zero run.</summary>
    /// <param name="registers">Register storage.</param>
    /// <param name="hash">Mixed key.</param>
    private static void Record(byte[] registers, ulong hash)
    {
        const int shift = 64 - Precision;
        const ulong sentinel = 1UL << (Precision - 1);
        ref var slot = ref registers[hash >> shift];
        var rank = BitOperations.LeadingZeroCount((hash << Precision) | sentinel) + 1;
        slot = Math.Max(slot, (byte)rank);
    }

    /// <summary>Accepts an already fingerprinted observation.</summary>
    /// <param name="hash">Stable mixed key.</param>
    private void AddHash(ulong hash)
    {
        if (_registers is null)
        {
            if (_prefix.AsSpan(0, _count).Contains(hash))
            {
                return;
            }

            if (_count < _prefix.Length)
            {
                _prefix[_count] = hash;
                _count++;
                return;
            }

            _registers = new byte[Size];
            foreach (var previous in _prefix)
            {
                Record(_registers, previous);
            }
        }

        Record(_registers, hash);
    }
}
