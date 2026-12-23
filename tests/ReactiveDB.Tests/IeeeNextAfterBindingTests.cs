// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks dynamic NEXTAFTER binding precision and short-circuit null evaluation.</summary>
public sealed class IeeeNextAfterBindingTests
{
    /// <summary>The single-precision source value.</summary>
    private const float SingleSource = 1F;

    /// <summary>The single-precision target value.</summary>
    private const float SingleTarget = 2F;

    /// <summary>The double-precision source value.</summary>
    private const double DoubleSource = 1D;

    /// <summary>The double-precision target value.</summary>
    private const double DoubleTarget = 2D;

    /// <summary>Unknown declarations retain dynamic FLOAT/FLOAT versus mixed DOUBLE result selection per row.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DynamicOperandsChooseRuntimePrecision()
    {
        List<Func<object?[], object?>> args = [static row => row[0], static row => row[1]];
        var read = SqlFinite.BindNextAfter(args);
        await Assert.That(SqlTypeInspection.Declaration(read)).IsNull();
        var singles = read([SingleSource, SingleTarget]);
        await Assert.That(singles).IsTypeOf<float>();
        await Assert.That(singles).IsEqualTo(float.BitIncrement(SingleSource));
        var mixed = read([SingleSource, DoubleTarget]);
        await Assert.That(mixed).IsTypeOf<double>();
        await Assert.That(mixed).IsEqualTo(double.BitIncrement(DoubleSource));
        var reverse = read([DoubleSource, SingleTarget]);
        await Assert.That(reverse).IsTypeOf<double>();
        await Assert.That(reverse).IsEqualTo(double.BitIncrement(DoubleSource));
        var doubles = read([DoubleTarget, DoubleSource]);
        await Assert.That(doubles).IsEqualTo(double.BitDecrement(DoubleTarget));
    }

    /// <summary>A null first operand prevents a throwing second reader from being evaluated.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NullFirstSkipsSecondReader()
    {
        var calls = 0;
        List<Func<object, object?>> args = [static _ => null, _ =>
        {
            calls++;
            throw new InvalidOperationException("Second reader must not run.");
        }];
        var read = SqlFinite.BindNextAfter(args);
        await Assert.That(read(new())).IsNull();
        await Assert.That(calls).IsEqualTo(0);
    }

    /// <summary>A missing second operand propagates null after evaluating a non-null first operand.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NullSecondReturnsNull()
    {
        List<Func<object, object?>> args = [static _ => SingleSource, static _ => null];
        var read = SqlFinite.BindNextAfter(args);
        await Assert.That(read(new())).IsNull();
    }
}
