// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;
using System.Numerics;

namespace ReactiveDB.Tests;

/// <summary>Checks logical retained sizes for recursive query rows.</summary>
public sealed class RecursiveLimitSizeTests
{
    /// <summary>Nested size.</summary>
    private const long NestedSize = 770L;

    /// <summary>Empty row size.</summary>
    private const long EmptyRowSize = 16L;

    /// <summary>Nested levels.</summary>
    private const int NestedLevels = 31;

    /// <summary>Field overhead.</summary>
    private const int FieldOverhead = 26;

    /// <summary>Counts scalar payloads, including empty payloads.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ScalarsHaveLogicalSizes()
    {
        const int coefficient = 12;
        const int scale = 2;
        const int largeInteger = 256;
        object?[] values = [null, "abc", new byte[3], new BigInteger(largeInteger), new ExactDecimal(coefficient, scale), 42,
            string.Empty, Array.Empty<byte>(), BitString.Parse("101"), Variant.Create("hi")];
        long[] sizes = [0, 6, 3, 2, 20, 16, 0, 0, 1, 20];
        for (var index = 0; index < values.Length; index++)
        {
            await Assert.That(Measure(new() { ["x"] = values[index] }, default)).IsEqualTo(FieldOverhead + sizes[index]);
        }

        await Assert.That(Measure(new(), default)).IsEqualTo(EmptyRowSize);
    }

    /// <summary>Traverses every composite type and counts repeated references.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CompositesCountSlotsKeysAndRepeatedValues()
    {
        var nested = new Dictionary<string, object?> { ["a"] = "b" };
        var map = new SqlMap(Array.AsReadOnly<object?>(["k"]), Array.AsReadOnly<object?>([nested]), new Dictionary<object, int> { ["k"] = 0 });
        var emptyMap = new SqlMap(Array.AsReadOnly(Array.Empty<object?>()), Array.AsReadOnly(Array.Empty<object?>()), []);
        object?[] values = [nested, new SqlUnion.Value("tag", "hi"), map, new ArrayList { nested, nested }, new ArrayList(), emptyMap, new SqlTuple(["hi"])];
        long[] sizes = [28, 26, 62, 88, 16, 16, 28];
        for (var index = 0; index < values.Length; index++)
        {
            await Assert.That(Measure(new() { ["x"] = values[index] }, default)).IsEqualTo(FieldOverhead + sizes[index]);
        }
    }

    /// <summary>Rejects canceled traversal even for empty rows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CanceledMeasurementThrows()
    {
        using var source = new CancellationTokenSource();
        await source.CancelAsync();
        await Assert.That(() => Measure(new(), source.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>Stops a cyclic collection at the nesting bound.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CyclicListThrows()
    {
        var cycle = new ArrayList();
        _ = cycle.Add(cycle);
        await Assert.That(() => Measure(new() { ["x"] = cycle }, default)).Throws<InvalidOperationException>();
    }

    /// <summary>Accepts the exact nesting boundary and rejects the next level.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NestingBoundaryIsInclusive()
    {
        object? value = null;
        for (var index = 0; index < NestedLevels; index++)
        {
            value = new ArrayList { value };
        }

        await Assert.That(Measure(new() { ["x"] = value }, default)).IsEqualTo(NestedSize);
        value = new ArrayList { value };
        await Assert.That(() => Measure(new() { ["x"] = value }, default)).Throws<InvalidOperationException>();
    }

    /// <summary>Supplies the test row layout.</summary>
    /// <param name="row">Input row.</param>
    /// <param name="token">Test cancellation.</param>
    /// <returns>Logical size.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static long Measure(Dictionary<string, object?> row, CancellationToken token) =>
        SqlRecursiveSize.Measure([.. row.Keys], row, int.MaxValue, token);
}
