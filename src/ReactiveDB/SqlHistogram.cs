// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;
using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Accumulates SQL frequencies or counts against a fixed ordered set of boundaries.</summary>
internal sealed class SqlHistogram
{
    /// <summary>Frequency and upper-bound aggregate.</summary>
    internal const string Name = "HISTOGRAM";

    /// <summary>Exact membership aggregate.</summary>
    internal const string Exact = "HISTOGRAM_EXACT";

    /// <summary>Shared SQL equality for observed keys.</summary>
    private static readonly SqlJoinKeys Equality = new([], false);

    /// <summary>Ordering used to sort and search boundaries.</summary>
    private static readonly IComparer<object> Order = Comparer<object>.Create(Compare);

    /// <summary>Observed counts when boundaries are omitted.</summary>
    private readonly Dictionary<object, ulong>? _frequencies;

    /// <summary>Sorted unique bounds and the corresponding counts.</summary>
    private readonly object[]? _keys;

    /// <summary>One counter per boundary plus a trailing overflow bucket.</summary>
    private readonly ulong[]? _counts;

    /// <summary>Whether nonmatching values bypass the next upper boundary.</summary>
    private readonly bool _exact;

    /// <summary>Sample determining the type of the overflow key.</summary>
    private readonly object _sample;

    /// <summary>Previously counted SQL values for distinct histograms.</summary>
    private HashSet<object>? _seen;

    /// <summary>Initializes a new instance of the <see cref="SqlHistogram"/> class.</summary>
    /// <param name="sample">First non-null observation.</param>
    /// <param name="bins">Optional ordered or unordered boundaries.</param>
    /// <param name="exact">Whether to require exact membership.</param>
    /// <param name="budget">Counter shared by groups in a scan.</param>
    internal SqlHistogram(object sample, IList? bins, bool exact, SqlReductionBudget? budget = null)
    {
        if (bins is null)
        {
            _sample = sample;
#if NET11_0_OR_GREATER
            _frequencies = [with(Equality)];
#else
            _frequencies = new(Equality);
#endif
            return;
        }

        _exact = exact;
        _keys = Boundaries(ref sample, bins);
        _sample = sample;
        budget?.ReserveBins(_keys.Length);
        _counts = new ulong[_keys.Length + 1];
    }

    /// <summary>Checks for a histogram operation.</summary>
    /// <param name="operation">Normalized aggregate name.</param>
    /// <returns>Whether the reducer builds a histogram.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool Supports(string operation) => operation is Name or Exact;

    /// <summary>Validates declared boundaries and aligns the observation with their element type before scanning.</summary>
    /// <typeparam name="T">Source row type.</typeparam>
    /// <param name="input">Observation reader.</param>
    /// <param name="boundaries">Boundary list reader.</param>
    /// <exception cref="FormatException">The boundaries are not a compatible list.</exception>
    internal static void Align<T>(ref Func<T, object?> input, ref Func<T, object?> boundaries)
    {
        var list = SqlCastReader<T>.TypeOf(boundaries.Target);
        if (list is null)
        {
            return;
        }

        if (!list.EndsWith(']'))
        {
            throw new FormatException("Histogram boundaries must be a list.");
        }

        var source = SqlCastReader<T>.TypeOf(input.Target);
        if (source is null or "NULL" or SqlVariantTypes.Declaration)
        {
            return;
        }

        var element = list[..list.LastIndexOf('[')];
        var common = SqlSetType.Implicit(source, element);
        if (common != source)
        {
            var column = new SqlColumn($"key_value {SqlOrigin.Resolve(common)}", [], [], 0, true);
            input = new SqlCastReader<T>(input, column.ConvertValue, common, false).Read;
        }

        if (common != element && element != "NULL")
        {
            var target = $"{SqlOrigin.Resolve(common)}[]";
            var column = new SqlColumn($"boundaries {target}", [], [], 0, true);
            boundaries = new SqlCastReader<T>(boundaries, column.ConvertValue, target, false).Read;
        }
    }

    /// <summary>Evaluates a direct or named histogram list reduction.</summary>
    /// <typeparam name="T">Source row type.</typeparam>
    /// <param name="args">Bound list arguments.</param>
    /// <param name="row">Current source row.</param>
    /// <param name="operation">Histogram operation.</param>
    /// <param name="offset">First optional argument.</param>
    /// <returns>Ordered map or null for no observations.</returns>
    /// <exception cref="FormatException">Invalid boundary arguments.</exception>
    internal static object? Reduce<T>(List<Func<T, object?>> args, T row, string operation, int offset)
    {
        var exact = operation == Exact;
        var extra = args.Count - offset;
        if (extra != 1 && (exact || extra != 0))
        {
            throw new FormatException("Expected a boundary list for the histogram.");
        }

        if (args[0](row) is not { } input)
        {
            return null;
        }

        var items = SqlList.List(input);
        SqlHistogram? state = null;
        for (var i = 0; i < items.Count; i++)
        {
            if (items[i] is not { } value)
            {
                continue;
            }

            state ??= new(value, extra == 0 ? null : SqlList.List(args[offset](row)!), exact);
            state.Add(value);
        }

        return state?.Result();
    }

    /// <summary>Counts one accepted value in the group.</summary>
    /// <param name="value">Non-null observation.</param>
    /// <param name="distinct">Whether to count equal observations only once.</param>
    /// <param name="budget">Counter shared by groups in a scan.</param>
    internal void Add(object value, bool distinct = false, SqlReductionBudget? budget = null)
    {
        if (distinct)
        {
#if NET11_0_OR_GREATER
            _seen ??= [with(Equality)];
#else
            _seen ??= new(Equality);
#endif
            if (!SqlReductionBudget.Add(_seen, value, budget))
            {
                return;
            }
        }

        if (_frequencies is not null)
        {
            SqlReductionBudget.Frequency(_frequencies, value, distinct ? null : budget, out _)++;
            return;
        }

        CountBin(value, budget);
    }

    /// <summary>Creates a detached ordered map, including an overflow key only when needed.</summary>
    /// <returns>SQL map of unsigned counts.</returns>
    internal SqlMap Result()
    {
        if (_frequencies is not null)
        {
            var keys = new object[_frequencies.Count];
            _frequencies.Keys.CopyTo(keys, 0);
            Array.Sort(keys, Order);
            var values = new object[keys.Length];
            for (var i = 0; i < keys.Length; i++)
            {
                values[i] = _frequencies[keys[i]];
            }

            return SqlMap.Create(keys, values)!;
        }

        var bounds = _keys!;
        if (_counts![^1] != 0)
        {
            Array.Resize(ref bounds, bounds.Length + 1);
            bounds[^1] = SqlOtherBin.For(_sample);
        }

        var counts = new object[bounds.Length];
        for (var i = 0; i < counts.Length; i++)
        {
            counts[i] = _counts[i];
        }

        return SqlMap.Create(bounds, counts)!;
    }

    /// <summary>Compares generated series keys directly and delegates mixed types to SQL ordering.</summary>
    /// <param name="left">First key.</param>
    /// <param name="right">Second key.</param>
    /// <returns>Relative order.</returns>
    private static int Compare(object left, object right) =>
        left is long a && right is long b ? a.CompareTo(b) : SqlComparison.Compare(left, right);

    /// <summary>Sorts a private copy of the boundaries and removes duplicates by SQL value.</summary>
    /// <param name="sample">First input value.</param>
    /// <param name="bins">Requested boundaries.</param>
    /// <returns>Sorted, unique keys.</returns>
    /// <exception cref="FormatException">A boundary is null or incompatible with the input.</exception>
    private static object[] Boundaries(ref object sample, IList bins)
    {
        var keys = new object[bins.Count];
        var target = Copy(sample, bins, keys);
        if (target is not null)
        {
            var convert = SqlSetType.Converter(target);
            sample = SqlSetPlan.ConvertCell(sample, convert)!;
            for (var i = 0; i < keys.Length; i++)
            {
                keys[i] = convert(keys[i]) ?? throw new FormatException("Invalid histogram boundary.");
            }
        }

        Array.Sort(keys, Order);
        var count = 0;
        foreach (var key in keys)
        {
            if (count != 0 && SqlComparison.Compare(keys[count - 1], key) == 0)
            {
                continue;
            }

            keys[count] = key;
            count++;
        }

        Array.Resize(ref keys, count);
        return keys;
    }

    /// <summary>Copies boundaries and infers a shared numeric declaration when widths differ.</summary>
    /// <param name="sample">First non-null observation.</param>
    /// <param name="bins">Input boundaries.</param>
    /// <param name="keys">Destination array.</param>
    /// <returns>Optional conversion target.</returns>
    /// <exception cref="FormatException">A bin is null.</exception>
    private static string? Copy(object sample, IList bins, object[] keys)
    {
        string? target = null;
        for (var i = 0; i < keys.Length; i++)
        {
            var key = bins[i] ?? throw new FormatException("Histogram boundaries cannot be null.");
            keys[i] = key;
            if (key.GetType() == sample.GetType() && key is not decimal)
            {
                continue;
            }

            target ??= Declaration(sample);
            if (SqlComparison.IsNumber(sample) && SqlComparison.IsNumber(key))
            {
                target = SqlSetType.Common(target, Declaration(key));
            }
        }

        return target;

        static string Declaration(object value)
        {
            SqlInferredType type = default;
            type.Observe(value, 0);
            return type.Declaration();
        }
    }

    /// <summary>Counts a bounded observation and reserves overflow only on first use.</summary>
    /// <param name="value">Accepted observation.</param>
    /// <param name="budget">Shared histogram counter.</param>
    private void CountBin(object value, SqlReductionBudget? budget)
    {
        var index = Array.BinarySearch(_keys!, value, Order);
        if (index < 0)
        {
            index = _exact ? _keys!.Length : ~index;
        }

        if (index == _keys!.Length && _counts![index] == 0)
        {
            budget?.Reserve();
        }

        _counts![index]++;
    }
}
