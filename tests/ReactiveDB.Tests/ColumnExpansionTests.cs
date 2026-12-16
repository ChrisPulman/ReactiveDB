// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises column expansion in SQL expressions and predicates.</summary>
public sealed class ColumnExpansionTests
{
    /// <summary>Second input.</summary>
    private const int Two = 2;

    /// <summary>Third input.</summary>
    private const int Three = 3;

    /// <summary>Doubled second input.</summary>
    private const int Four = 4;

    /// <summary>Doubled third input.</summary>
    private const int Six = 6;

    /// <summary>Expands all columns in source order.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task WildcardProjection() =>
        GroupingAssertions.CheckAsync(
            "SELECT COLUMNS(*) FROM (VALUES (1, 2, 3)) t(id, a, b)",
            [[1, Two, Three]]);

    /// <summary>Applies an aggregate to each included column.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task AggregateExcludesColumn() =>
        GroupingAssertions.CheckAsync(
            "SELECT MIN(COLUMNS(* EXCLUDE (id))) FROM (VALUES (1, 4, 2), (2, 3, 5)) t(id, a, b)",
            [[Three, Two]]);

    /// <summary>Pairs matching expansions in an arithmetic expression.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task PairedArithmetic() =>
        GroupingAssertions.CheckAsync(
            "SELECT COLUMNS(*) + COLUMNS(*) FROM (VALUES (1, 2, 3)) t(a, b, c)",
            [[Two, Four, Six]]);

    /// <summary>Requires every expanded predicate to hold.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task PredicateCombinesColumns() =>
        GroupingAssertions.CheckAsync(
            "SELECT a, b FROM (VALUES (1, 2), (1, 0), (0, 2)) t(a, b) WHERE COLUMNS(*) > 0",
            [[1, Two]]);

    /// <summary>Preserves the explicit list order in the projection.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ExplicitListOrder() =>
        GroupingAssertions.CheckAsync(
            "SELECT COLUMNS(['b', 'a']) FROM (VALUES (1, 2, 3)) t(a, b, c)",
            [[Two, 1]]);

    /// <summary>Unpacks expanded columns into one function call.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task UnpackFunctionArguments() =>
        GroupingAssertions.CheckAsync(
            "SELECT coalesce(UNPACK(COLUMNS(*))) FROM (VALUES (NULL, 2, 3), (1, NULL, 3)) t(a, b, c)",
            [[Two], [1]]);

    /// <summary>Selects columns whose names satisfy the lambda predicate.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task LambdaSelection() =>
        GroupingAssertions.CheckAsync(
            "SELECT COLUMNS(lambda c: c LIKE 's%') FROM (VALUES (1, 2, 3)) t(sales, id, stock)",
            [[1, Three]]);
}
