// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB.Tests;

/// <summary>Checks that integer set promotion preserves membership and remaining counts.</summary>
public sealed class IntegerSetPromotionTests
{
    /// <summary>Projected column shared by test rows.</summary>
    private const string ColumnName = "value";

    /// <summary>Nonintegral value used after promotion.</summary>
    private const string FallbackValue = "other";

    /// <summary>Repeated intersection key.</summary>
    private const int RepeatedValue = 2;

    /// <summary>Distinct intersection key.</summary>
    private const int DistinctValue = 3;

    /// <summary>Repeated exclusion key.</summary>
    private const int ExcludedDuplicate = 4;

    /// <summary>Excluded key in distinct except.</summary>
    private const int ExcludedValue = 5;

    /// <summary>Included key in distinct except.</summary>
    private const int IncludedValue = 6;

    /// <summary>Distinct union key.</summary>
    private const int UnionValue = 7;

    /// <summary>Repeated union all key.</summary>
    private const int UnionAllValue = 8;

    /// <summary>Right-side promotion combines equivalent numeric keys and retains null separately.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RightPromotionPreservesIntersectAllCounts()
    {
        var state = Create(IntegerSetOperation.IntersectAll);
        state.AddRight(Value(1));
        state.AddRight(Value(1));
        state.AddRight(Value(null));
        state.AddRight(Value(0));
        state.AddRight(Value(1L));
        state.AddRight(Value(int.MaxValue));

        await Assert.That(state.Accept(Value(int.MaxValue))).IsTrue();
        await Assert.That(state.Accept(Value(1L))).IsTrue();
        await Assert.That(state.Accept(Value(1))).IsTrue();
        await Assert.That(state.Accept(Value(1))).IsTrue();
        await Assert.That(state.Accept(Value(1))).IsFalse();
        await Assert.That(state.Accept(Value(null))).IsTrue();
        await Assert.That(state.Accept(Value(null))).IsFalse();
        await Assert.That(state.Accept(Value(0L))).IsTrue();
        await Assert.That(state.Accept(Value(0))).IsFalse();
    }

    /// <summary>Promotion during left scanning transfers remaining rather than original counts.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LeftPromotionRetainsConsumedIntersectAllCounts()
    {
        var state = Create(IntegerSetOperation.IntersectAll);
        state.AddRight(Value(RepeatedValue));
        state.AddRight(Value(RepeatedValue));
        state.AddRight(Value(null));
        await Assert.That(state.Accept(Value(RepeatedValue))).IsTrue();
        await Assert.That(state.Accept(Value(null))).IsTrue();
        await Assert.That(state.Accept(Value((long)RepeatedValue))).IsTrue();
        await Assert.That(state.Accept(Value(RepeatedValue))).IsFalse();
        await Assert.That(state.Accept(Value(null))).IsFalse();
    }

    /// <summary>Distinct intersection cannot revive keys removed before promotion.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LeftPromotionRetainsDistinctIntersectionRemoval()
    {
        var state = Create(IntegerSetOperation.Intersect);
        state.AddRight(Value(DistinctValue));
        state.AddRight(Value(DistinctValue));
        state.AddRight(Value(0));
        state.AddRight(Value(null));
        await Assert.That(state.Accept(Value(DistinctValue))).IsTrue();
        await Assert.That(state.Accept(Value((long)DistinctValue))).IsFalse();
        await Assert.That(state.Accept(Value(0L))).IsTrue();
        await Assert.That(state.Accept(Value(null))).IsTrue();
        await Assert.That(state.Accept(Value(null))).IsFalse();
    }

    /// <summary>Except all preserves exhausted exclusions when an equivalent long triggers promotion.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LeftPromotionRetainsConsumedExceptAllCounts()
    {
        var state = Create(IntegerSetOperation.ExceptAll);
        state.AddRight(Value(ExcludedDuplicate));
        state.AddRight(Value(ExcludedDuplicate));
        state.AddRight(Value(null));
        await Assert.That(state.Accept(Value(ExcludedDuplicate))).IsFalse();
        await Assert.That(state.Accept(Value((long)ExcludedDuplicate))).IsFalse();
        await Assert.That(state.Accept(Value(ExcludedDuplicate))).IsTrue();
        await Assert.That(state.Accept(Value((long)ExcludedDuplicate))).IsTrue();
        await Assert.That(state.Accept(Value(null))).IsFalse();
        await Assert.That(state.Accept(Value(0))).IsTrue();
        await Assert.That(state.Accept(Value(null))).IsTrue();
    }

    /// <summary>Distinct except retains both excluded keys and previously emitted keys.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LeftPromotionRetainsExceptMembership()
    {
        var state = Create(IntegerSetOperation.Except);
        state.AddRight(Value(ExcludedValue));
        await Assert.That(state.Accept(Value(IncludedValue))).IsTrue();
        await Assert.That(state.Accept(Value((long)IncludedValue))).IsFalse();
        await Assert.That(state.Accept(Value((long)ExcludedValue))).IsFalse();
        await Assert.That(state.Accept(Value(null))).IsTrue();
        await Assert.That(state.Accept(Value(0))).IsTrue();
        await Assert.That(state.Accept(Value(null))).IsFalse();
    }

    /// <summary>Union preserves previously seen integers and distinguishes null from zero.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LeftPromotionRetainsUnionMembership()
    {
        var state = Create(IntegerSetOperation.Union);
        await Assert.That(state.Accept(Value(UnionValue))).IsTrue();
        await Assert.That(state.Accept(Value(null))).IsTrue();
        await Assert.That(state.Accept(Value((long)UnionValue))).IsFalse();
        await Assert.That(state.Accept(Value(null))).IsFalse();
        await Assert.That(state.Accept(Value(0L))).IsTrue();
        await Assert.That(state.Accept(Value(0))).IsFalse();
        await Assert.That(state.Accept(Value(FallbackValue))).IsTrue();
        await Assert.That(state.Accept(Value(FallbackValue))).IsFalse();
    }

    /// <summary>Union all accepts every duplicate across specialized and fallback values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UnionAllAcceptsEveryValue()
    {
        var state = Create(IntegerSetOperation.UnionAll);
        state.AddRight(Value(null));
        foreach (var value in new object?[] { UnionAllValue, UnionAllValue, null, 0, (long)UnionAllValue, UnionAllValue, null, FallbackValue, FallbackValue })
        {
            await Assert.That(state.Accept(Value(value))).IsTrue();
        }
    }

    /// <summary>Creates a state with SQL-like numeric equality for the tested column.</summary>
    /// <param name="operation">Set operation.</param>
    /// <returns>The state.</returns>
    private static SqlIntegerSetState Create(IntegerSetOperation operation) => new(ColumnName, operation, new NumericRowComparer());

    /// <summary>Builds a single projected row.</summary>
    /// <param name="value">Projected value.</param>
    /// <returns>The row.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Dictionary<string, object?> Value(object? value) => new Dictionary<string, object?> { [ColumnName] = value };

    /// <summary>Matches integral values across CLR types without conflating null and zero.</summary>
    private sealed class NumericRowComparer : IEqualityComparer<Row>
    {
        /// <inheritdoc/>
        public bool Equals(Row? x, Row? y) => ReferenceEquals(x, y) || (x is not null && y is not null && object.Equals(Normalize(x[ColumnName]), Normalize(y[ColumnName])));

        /// <inheritdoc/>
        public int GetHashCode(Row obj) => Normalize(obj[ColumnName])?.GetHashCode() ?? 0;

        /// <summary>Widens integers for consistent equality and hashing.</summary>
        /// <param name="value">Value to normalize.</param>
        /// <returns>The normalized value.</returns>
        private static object? Normalize(object? value) => value is int integer ? (long)integer : value;
    }
}
