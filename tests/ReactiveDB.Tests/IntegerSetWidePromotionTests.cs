// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB.Tests;

/// <summary>Checks wide integer keys retain membership and counts when promoted to rows.</summary>
public sealed class IntegerSetWidePromotionTests
{
    /// <summary>First projected column.</summary>
    private const string FirstColumn = "first";

    /// <summary>Second projected column.</summary>
    private const string SecondColumn = "second";

    /// <summary>Third projected column.</summary>
    private const string ThirdColumn = "third";

    /// <summary>Repeated key value.</summary>
    private const int RepeatedValue = 7;

    /// <summary>Other integral component.</summary>
    private const int OtherValue = 11;

    /// <summary>Integral value distinct from a null component.</summary>
    private const int ZeroValue = 0;

    /// <summary>Fallback component that is not an integer.</summary>
    private const string FallbackValue = "fallback";

    /// <summary>Right-side promotion merges equivalent numeric rows and preserves null components.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RightPromotionPreservesIntersectAllCounts()
    {
        var state = Create(IntegerSetOperation.IntersectAll);
        state.AddRight(Value(RepeatedValue, null));
        state.AddRight(Value(RepeatedValue, null));
        state.AddRight(Value(RepeatedValue, ZeroValue));
        state.AddRight(Value((long)RepeatedValue, null));
        state.AddRight(Value(FallbackValue, null));

        await Assert.That(state.Accept(Value((long)RepeatedValue, null))).IsTrue();
        await Assert.That(state.Accept(Value(RepeatedValue, null))).IsTrue();
        await Assert.That(state.Accept(Value(RepeatedValue, null))).IsTrue();
        await Assert.That(state.Accept(Value(RepeatedValue, null))).IsFalse();
        await Assert.That(state.Accept(Value(RepeatedValue, ZeroValue))).IsTrue();
        await Assert.That(state.Accept(Value(RepeatedValue, ZeroValue))).IsFalse();
        await Assert.That(state.Accept(Value(FallbackValue, null))).IsTrue();
        await Assert.That(state.Accept(Value(FallbackValue, null))).IsFalse();
    }

    /// <summary>Left-side promotion retains remaining counts without restoring consumed rows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LeftPromotionPreservesRemainingIntersectAllCounts()
    {
        var state = Create(IntegerSetOperation.IntersectAll);
        state.AddRight(Value(RepeatedValue, null));
        state.AddRight(Value(RepeatedValue, null));
        state.AddRight(Value(RepeatedValue, ZeroValue));

        await Assert.That(state.Accept(Value(RepeatedValue, null))).IsTrue();
        await Assert.That(state.Accept(Value(RepeatedValue, ZeroValue))).IsTrue();
        await Assert.That(state.Accept(Value((long)RepeatedValue, null))).IsTrue();
        await Assert.That(state.Accept(Value(RepeatedValue, null))).IsFalse();
        await Assert.That(state.Accept(Value((long)RepeatedValue, ZeroValue))).IsFalse();
    }

    /// <summary>Distinct intersection keeps removed entries absent across promotion.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LeftPromotionPreservesDistinctIntersectionRemoval()
    {
        var state = Create(IntegerSetOperation.Intersect);
        state.AddRight(Value(RepeatedValue, null));
        state.AddRight(Value(RepeatedValue, null));
        state.AddRight(Value(RepeatedValue, ZeroValue));

        await Assert.That(state.Accept(Value(RepeatedValue, null))).IsTrue();
        await Assert.That(state.Accept(Value((long)RepeatedValue, null))).IsFalse();
        await Assert.That(state.Accept(Value((long)RepeatedValue, ZeroValue))).IsTrue();
        await Assert.That(state.Accept(Value(RepeatedValue, ZeroValue))).IsFalse();
    }

    /// <summary>Except all transfers remaining exclusions and remembers exhausted counts.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LeftPromotionPreservesExceptAllCounts()
    {
        var state = Create(IntegerSetOperation.ExceptAll);
        state.AddRight(Value(RepeatedValue, null));
        state.AddRight(Value(RepeatedValue, null));
        state.AddRight(Value(RepeatedValue, ZeroValue));

        await Assert.That(state.Accept(Value(RepeatedValue, null))).IsFalse();
        await Assert.That(state.Accept(Value(RepeatedValue, ZeroValue))).IsFalse();
        await Assert.That(state.Accept(Value((long)RepeatedValue, null))).IsFalse();
        await Assert.That(state.Accept(Value(RepeatedValue, null))).IsTrue();
        await Assert.That(state.Accept(Value((long)RepeatedValue, ZeroValue))).IsTrue();
    }

    /// <summary>Union retains previously accepted keys under the supplied numeric comparer.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LeftPromotionPreservesUnionMembership()
    {
        var state = Create(IntegerSetOperation.Union);
        await Assert.That(state.Accept(Value(RepeatedValue, null))).IsTrue();
        await Assert.That(state.Accept(Value((long)RepeatedValue, null))).IsFalse();
        await Assert.That(state.Accept(Value(RepeatedValue, ZeroValue))).IsTrue();
        await Assert.That(state.Accept(Value((long)RepeatedValue, ZeroValue))).IsFalse();
        await Assert.That(state.Accept(Value(FallbackValue, null))).IsTrue();
        await Assert.That(state.Accept(Value(FallbackValue, null))).IsFalse();
    }

    /// <summary>Creates a state for three projected columns.</summary>
    /// <param name="operation">The set operation.</param>
    /// <returns>The integer state.</returns>
    private static SqlIntegerSetColumns Create(IntegerSetOperation operation) => new([FirstColumn, SecondColumn, ThirdColumn], operation, new NumericRowComparer());

    /// <summary>Builds a row with a nullable component separate from its promotion component.</summary>
    /// <param name="first">The component used to trigger promotion.</param>
    /// <param name="second">The nullable component.</param>
    /// <returns>The projected row.</returns>
    private static Dictionary<string, object?> Value(object? first, object? second) => new() { [FirstColumn] = first, [SecondColumn] = second, [ThirdColumn] = OtherValue };

    /// <summary>Compares all projected components using cross-type integral equality.</summary>
    private sealed class NumericRowComparer : IEqualityComparer<Row>
    {
        /// <inheritdoc/>
        public bool Equals(Row? x, Row? y) => ReferenceEquals(x, y) || (x is not null && y is not null
            && object.Equals(Normalize(x[FirstColumn]), Normalize(y[FirstColumn]))
            && object.Equals(Normalize(x[SecondColumn]), Normalize(y[SecondColumn]))
            && object.Equals(Normalize(x[ThirdColumn]), Normalize(y[ThirdColumn])));

        /// <inheritdoc/>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public int GetHashCode(Row obj) => HashCode.Combine(Normalize(obj[FirstColumn]), Normalize(obj[SecondColumn]), Normalize(obj[ThirdColumn]));

        /// <summary>Normalizes integers without conflating null and zero.</summary>
        /// <param name="value">The component.</param>
        /// <returns>The normalized component.</returns>
        private static object? Normalize(object? value) => value is int integer ? (long)integer : value;
    }
}
