// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Binds unboxed comparisons over ordinal text measurements.</summary>
internal static partial class SqlTextMeasure
{
    /// <summary>Compares one measured value with a signed integer literal.</summary>
    /// <param name="measure">Bound text measurement.</param>
    /// <param name="comparison">Normalized comparison operation.</param>
    /// <param name="value">Signed literal bound.</param>
    /// <returns>A predicate evaluating the measurement once per call.</returns>
    internal static Func<string, string, bool> Compare(Func<string, string, long> measure, VectorComparison comparison, long value) =>
        (text, other) => VectorKernels.Matches(measure(text, other).CompareTo(value), comparison);

    /// <summary>Tests inclusive signed integer bounds without overflowing at either endpoint.</summary>
    /// <param name="measure">Bound text measurement.</param>
    /// <param name="lower">Inclusive lower bound.</param>
    /// <param name="upper">Inclusive upper bound.</param>
    /// <returns>A predicate evaluating the measurement once per call.</returns>
    internal static Func<string, string, bool> Between(Func<string, string, long> measure, long lower, long upper) =>
        (text, other) =>
        {
            var value = measure(text, other);
            return VectorKernels.Matches(value.CompareTo(lower), VectorComparison.GreaterOrEqual)
                && VectorKernels.Matches(value.CompareTo(upper), VectorComparison.LessOrEqual);
        };
}
