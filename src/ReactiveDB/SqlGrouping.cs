// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Expands grouping alternatives at bind time, preserving repeated sets and key order.</summary>
/// <param name="positions">Ordinal lookup shared across grouping alternatives.</param>
/// <param name="resolve">Resolves projection aliases and ordinals.</param>
internal sealed class SqlGrouping(Dictionary<string, int> positions, Func<string, string> resolve)
{
    /// <summary>Maximum expanded grouping sets per query.</summary>
    private const int MaximumSets = 65_535;

    /// <summary>Maximum identifier width in a signed BIGINT.</summary>
    private const int MaximumBits = 63;

    /// <summary>Maximum nested grouping terms.</summary>
    private const int MaximumDepth = 64;

    /// <summary>Recognizes grouping operators without treating ordinary scalar functions as operators.</summary>
    private static readonly Regex Header = new(
        @"\A(?:(?<sets>GROUPING\s+SETS)|(?<cube>CUBE)|(?<roll>ROLLUP))?\s*\(",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Gets all expressions used by any group.</summary>
    internal List<string> Keys { get; } = [];

    /// <summary>Precomputes GROUPING and GROUPING_ID in argument order.</summary>
    /// <param name="expression">Grouping function call.</param>
    /// <param name="keys">Declared expressions.</param>
    /// <param name="sets">Grouping alternatives, or null for ordinary grouping.</param>
    /// <param name="filter">Optional aggregate filter.</param>
    /// <returns>Accessor for the current grouping set.</returns>
    /// <exception cref="FormatException">Invalid argument list or filter.</exception>
    internal static Func<object?[], object?> Identifier(string expression, List<string> keys, int[][]? sets, string? filter)
    {
        var body = expression[(expression.IndexOf('(') + 1)..^1].Trim();
        var arguments = body.Length == 0 ? keys.ToArray() : SqlGrammar.Split(body);
        if (filter is not null || arguments.Length is 0 or > MaximumBits)
        {
            throw new FormatException("Grouping functions require one to 63 grouping expressions and do not accept FILTER.");
        }

        var positions = new int[arguments.Length];
        for (var index = 0; index < positions.Length; index++)
        {
            var argument = arguments[index];
            var position = keys.FindIndex(key => key.Equals(argument, StringComparison.OrdinalIgnoreCase));
            if (position < 0)
            {
                throw new FormatException($"'{argument}' is not a grouping expression.");
            }

            positions[index] = position;
        }

        return sets is null ? static _ => 0L : BindMasks(sets, positions);
    }

    /// <summary>Compiles a grouping clause to source key ordinals per set.</summary>
    /// <param name="group">Clause after GROUP BY.</param>
    /// <returns>Input positions retained by each grouping set.</returns>
    internal int[][] Expand(string group)
    {
        var masks = Product(SqlGrammar.Split(group), 0);
        var sets = new int[masks.Count][];
        for (var index = 0; index < masks.Count; index++)
        {
            var mask = masks[index];
            var slots = new int[(int)BigInteger.PopCount(mask)];
            for (var slot = 0; slot < slots.Length; slot++)
            {
                slots[slot] = (int)BigInteger.TrailingZeroCount(mask);
                mask &= mask - 1;
            }

            sets[index] = slots;
        }

        return sets;
    }

    /// <summary>Resolves argument bits once per alternative.</summary>
    /// <param name="sets">Retained key positions.</param>
    /// <param name="positions">Requested grouping expressions.</param>
    /// <returns>Accessor for the current result group.</returns>
    private static Func<object?[], object?> BindMasks(int[][] sets, int[] positions)
    {
        var masks = new object[sets.Length];
        for (var index = 0; index < sets.Length; index++)
        {
            long value = 0;
            foreach (var position in positions)
            {
                value = (value << 1) | (Array.IndexOf(sets[index], position) < 0 ? 1L : 0L);
            }

            masks[index] = value;
        }

        return values => masks[(int)values[^1]!];
    }

    /// <summary>Rejects excessive expansion before allocating the next product.</summary>
    /// <param name="count">Requested cardinality.</param>
    /// <exception cref="FormatException">Too many grouping sets.</exception>
    private static void Check(long count)
    {
        if (count > MaximumSets)
        {
            throw new FormatException("Too many grouping sets.");
        }
    }

    /// <summary>Combines comma-separated grouping factors.</summary>
    /// <param name="terms">Grouping factors.</param>
    /// <param name="depth">Current nesting level.</param>
    /// <returns>Cartesian product with duplicate expressions merged inside each set.</returns>
    private List<BigInteger> Product(string[] terms, int depth)
    {
        List<BigInteger> result = [BigInteger.Zero];
        foreach (var term in terms)
        {
            var options = Factor(term, depth);
            Check((long)result.Count * options.Count);
            var next = new List<BigInteger>(result.Count * options.Count);
            foreach (var prefix in result)
            {
                foreach (var option in options)
                {
                    next.Add(prefix | option);
                }
            }

            result = next;
        }

        return result;
    }

    /// <summary>Resolves a scalar expression, composite grouping unit or set generator.</summary>
    /// <param name="term">One grouping factor.</param>
    /// <param name="depth">Current nesting level.</param>
    /// <returns>Alternative key masks.</returns>
    /// <exception cref="FormatException">Missing or malformed grouping factor.</exception>
    private List<BigInteger> Factor(string term, int depth)
    {
        if (term.Length == 0 || depth >= MaximumDepth)
        {
            throw new FormatException("Expected a grouping expression within the nesting limit.");
        }

        var header = Header.Match(term);
        if (!header.Success)
        {
            return [Key(term)];
        }

        var close = SqlNesting.Close(term, header.Length);
        if (close != term.Length - 1)
        {
            throw new FormatException("Unexpected text after grouping factor.");
        }

        var body = term[header.Length..close].Trim();
        var terms = SqlGrammar.Split(body);
        if (header.Groups["sets"].Success)
        {
            var sets = new List<BigInteger>();
            foreach (var item in terms)
            {
                var options = Factor(item, depth + 1);
                Check(sets.Count + options.Count);
                sets.AddRange(options);
            }

            return sets;
        }

        var cube = header.Groups["cube"].Success;
        if (cube || header.Groups["roll"].Success)
        {
            return Levels(terms, cube, depth + 1);
        }

        return body.Length == 0 ? [BigInteger.Zero] : Product(terms, depth + 1);
    }

    /// <summary>Assigns a bit to each distinct expression.</summary>
    /// <param name="term">Grouping expression.</param>
    /// <returns>Expression mask.</returns>
    private BigInteger Key(string term)
    {
        term = resolve(term);
        if (positions.TryAdd(term, Keys.Count))
        {
            Keys.Add(term);
        }

        return BigInteger.One << positions[term];
    }

    /// <summary>Builds prefixes or all combinations of simple and composite grouping units.</summary>
    /// <param name="terms">Ordered grouping units.</param>
    /// <param name="cube">Produce all subsets.</param>
    /// <param name="depth">Nesting depth.</param>
    /// <returns>Subtotals and grand total.</returns>
    /// <exception cref="FormatException">An individual unit generates several sets.</exception>
    private List<BigInteger> Levels(string[] terms, bool cube, int depth)
    {
        List<BigInteger> result = [BigInteger.Zero];
        foreach (var term in terms)
        {
            var unit = Factor(term, depth);
            if (unit.Count != 1)
            {
                throw new FormatException("Expected a single grouping unit.");
            }

            var count = result.Count;
            var start = cube ? 0 : count - 1;
            Check(count + count - start);
            for (var index = start; index < count; index++)
            {
                result.Add(result[index] | unit[0]);
            }
        }

        result.Reverse();
        return result;
    }
}
