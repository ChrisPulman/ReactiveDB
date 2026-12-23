// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks ranked extrema against a stable full-sort reference.</summary>
public sealed class RankedExtremaHeapTests
{
    /// <summary>Associated maximum operation name.</summary>
    private const string Maximum = "ARG_MAX";

    /// <summary>Large input population with repeated ordering keys.</summary>
    private const int Population = 4096;

    /// <summary>Number of distinct synthetic ordering values.</summary>
    private const int KeyRange = 23;

    /// <summary>Deterministic arithmetic mixing step.</summary>
    private const int Seed = 137;

    /// <summary>Half-population snapshot boundary.</summary>
    private const int Half = Population / 2;

    /// <summary>Large result count for ordered and shuffled streams.</summary>
    private const int HeapBudget = 2049;

    /// <summary>Number of repeated local ordering keys.</summary>
    private const int TieRange = 5;

    /// <summary>Exercises large heaps with monotone and repeated keys and stable ordered ties.</summary>
    /// <param name="descending">Extrema direction.</param>
    /// <param name="pattern">Increasing, decreasing, or repeated comparison keys.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false, 0)]
    [Arguments(true, 0)]
    [Arguments(false, 1)]
    [Arguments(true, 1)]
    [Arguments(false, 2)]
    [Arguments(true, 2)]
    public async Task LargeHeapOrderedTies(bool descending, int pattern)
    {
        Dictionary<string, Func<int, object?>> columns = new(StringComparer.OrdinalIgnoreCase) { ["tie"] = static row => row % TieRange, ["argument"] = static row => row };
        var terms = SqlOrderedValues<int>.Bind("tie DESC", columns, "argument", false);
        var state = new SqlArgExtremaState<int>(descending ? Maximum : "ARG_MIN", HeapBudget, false, terms);
        var candidates = new List<(int Argument, int Key)>();
        for (var index = 0; index < Population; index++)
        {
            var key = pattern switch
            {
                0 => index,
                1 => Population - index,
                _ => index % KeyRange,
            };
            candidates.Add((index, key));
            state.Add(index, key, index);
        }

        var snapshot = state.Result();
        var expected = Reference(candidates, descending, HeapBudget, true);
        await Check(snapshot, expected, HeapBudget);
        await Check(state.Result(), expected, HeapBudget);
        var best = descending ? int.MaxValue : int.MinValue;
        state.Add(Population, best, Population);
        candidates.Add((Population, best));
        await Check(state.Result(), Reference(candidates, descending, HeapBudget, true), HeapBudget);
        await Check(snapshot, expected, HeapBudget);
    }

    /// <summary>Checks scalar, partial, full and oversized budgets in both directions.</summary>
    /// <param name="descending">Whether larger keys rank first.</param>
    /// <param name="budget">Requested count, or zero for scalar results.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false, 0)]
    [Arguments(true, 0)]
    [Arguments(false, 1)]
    [Arguments(true, 1)]
    [Arguments(false, 7)]
    [Arguments(true, 7)]
    [Arguments(false, 128)]
    [Arguments(true, 128)]
    [Arguments(false, Population)]
    [Arguments(true, Population)]
    [Arguments(false, Population + 1)]
    [Arguments(true, Population + 1)]
    public async Task StableRandomizedReference(bool descending, int budget)
    {
        var state = new SqlArgExtremaState<int>(descending ? Maximum : "ARG_MIN", budget, false, null);
        await Assert.That(state.Result()).IsNull();
        var candidates = new List<(int Argument, int Key)>();
        for (var index = 0; index < Half; index++)
        {
            var key = ((index * Seed) + (index / KeyRange)) % KeyRange;
            candidates.Add((index, key));
            state.Add(index, key, index);
        }

        var snapshot = state.Result();
        var expectedSnapshot = Reference(candidates, descending, budget);
        await Check(snapshot, expectedSnapshot, budget);
        await Check(state.Result(), expectedSnapshot, budget);
        for (var index = Half; index < Population; index++)
        {
            var key = ((index * Seed) + (index / KeyRange)) % KeyRange;
            candidates.Add((index, key));
            state.Add(index, key, index);
        }

        await Check(state.Result(), Reference(candidates, descending, budget), budget);
        await Check(snapshot, expectedSnapshot, budget);
        var bestKey = descending ? int.MaxValue : int.MinValue;
        candidates.Add((Population, bestKey));
        state.Add(Population, bestKey, Population);
        await Check(state.Result(), Reference(candidates, descending, budget), budget);
        await Check(snapshot, expectedSnapshot, budget);
    }

    /// <summary>Exercises promotion of a wrapped run to a heap with mixed integer widths.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task WrappedRunAcceptsMixedKeys()
    {
        const int budget = 3;
        object[] keys = [1L, 2L, 3, 4L, 3, 5];
        var state = new SqlArgExtremaState<int>(Maximum, budget, false, null);
        var candidates = new List<(int Argument, int Key)>();
        for (var index = 0; index < keys.Length; index++)
        {
            state.Add(index, keys[index], index);
            candidates.Add((index, Convert.ToInt32(keys[index], System.Globalization.CultureInfo.InvariantCulture)));
        }

        await Check(state.Result(), Reference(candidates, true, budget), budget);
    }

    /// <summary>Sorts all candidates with original input order as the final tie breaker.</summary>
    /// <param name="candidates">Input pairs.</param>
    /// <param name="descending">Extrema direction.</param>
    /// <param name="budget">Result budget.</param>
    /// <param name="ordered">Whether to apply the descending local tie key.</param>
    /// <returns>Expected associated values.</returns>
    private static int[] Reference(List<(int Argument, int Key)> candidates, bool descending, int budget, bool ordered = false)
    {
        var sorted = new List<(int Argument, int Key)>(candidates);
        sorted.Sort((left, right) =>
        {
            var order = descending ? right.Key.CompareTo(left.Key) : left.Key.CompareTo(right.Key);
            if (order == 0 && ordered)
            {
                order = (right.Argument % TieRange).CompareTo(left.Argument % TieRange);
            }

            return order == 0 ? left.Argument.CompareTo(right.Argument) : order;
        });
        var count = Math.Min(Math.Max(1, budget), sorted.Count);
        var expected = new int[count];
        for (var index = 0; index < count; index++)
        {
            expected[index] = sorted[index].Argument;
        }

        return expected;
    }

    /// <summary>Checks exact stable result order and scalar result representation.</summary>
    /// <param name="actual">Materialized state result.</param>
    /// <param name="expected">Reference associated values.</param>
    /// <param name="budget">Requested result form.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task Check(object? actual, int[] expected, int budget)
    {
        if (budget == 0)
        {
            await Assert.That(actual).IsEqualTo(expected[0]);
            return;
        }

        var list = (IReadOnlyList<object?>)actual!;
        await Assert.That(list.Count).IsEqualTo(expected.Length);
        for (var index = 0; index < expected.Length; index++)
        {
            await Assert.That(list[index]).IsEqualTo(expected[index]);
        }
    }
}
