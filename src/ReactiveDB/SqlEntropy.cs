// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Computes Shannon entropy using one counter per distinct non-null SQL value.</summary>
internal sealed class SqlEntropy
{
    /// <summary>Canonical function name.</summary>
    internal const string Name = "ENTROPY";

    /// <summary>Compares numbers by value and nested lists by content.</summary>
    private static readonly SqlJoinKeys Comparer = new([], false);

    /// <summary>Frequencies shared by ordinary and distinct reductions.</summary>
    private readonly Dictionary<object, long> _counts =
#if NET11_0_OR_GREATER
        [with(Comparer)];
#else
        new(Comparer);
#endif

    /// <summary>Computes entropy in bits for equally frequent inputs.</summary>
    /// <param name="count">Distinct values.</param>
    /// <returns>Information content per observation.</returns>
    internal static double Uniform(double count) => count == 0 ? 0 : Math.Log2(count);

    /// <summary>Counts one accepted observation.</summary>
    /// <param name="value">Non-null input.</param>
    /// <param name="budget">Counter shared by groups in a scan.</param>
    internal void Add(object value, SqlReductionBudget? budget = null) => SqlReductionBudget.Frequency(_counts, value, budget, out _)++;

    /// <summary>Weights each value's information content by its observed frequency.</summary>
    /// <param name="count">Number of observations.</param>
    /// <param name="distinct">Whether every value contributes once.</param>
    /// <returns>Entropy in bits.</returns>
    internal double Result(long count, bool distinct)
    {
        if (distinct || count == _counts.Count)
        {
            return Uniform(_counts.Count);
        }

        double bits = 0;
        foreach (var entry in _counts)
        {
            bits += entry.Value * Math.Log2((double)count / entry.Value);
        }

        return bits / count;
    }
}
