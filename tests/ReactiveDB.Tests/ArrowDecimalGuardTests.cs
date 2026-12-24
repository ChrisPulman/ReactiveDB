// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB.Tests;

/// <summary>Verifies decimal export rejects inconsistent values and descriptors.</summary>
public sealed class ArrowDecimalGuardTests
{
    /// <summary>The decimal column name.</summary>
    private const string Amount = "amount";

    /// <summary>The declared number of coefficient digits.</summary>
    private const int Precision = 3;

    /// <summary>The declared decimal scale.</summary>
    private const int Scale = 2;

    /// <summary>The radix used to count decimal coefficient digits.</summary>
    private const int DecimalRadix = 10;

    /// <summary>Gets the decimal column schema.</summary>
    private static Dictionary<string, Type> Schema => new() { [Amount] = typeof(ArrowDecimalValue) };

    /// <summary>Gets the descriptor matching the decimal column.</summary>
    private static Dictionary<string, ArrowDecimalType> Descriptors => new() { [Amount] = new(Precision, Scale) };

    /// <summary>Rejects coefficients outside the declared precision in either direction.</summary>
    /// <param name="negative">Whether the coefficient is negative.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task RejectsCoefficientOutsidePrecision(bool negative)
    {
        var coefficient = BigInteger.Pow(DecimalRadix, Precision);
        var value = new ArrowDecimalValue(negative ? -coefficient : coefficient, Scale);
        await RejectValueAsync(value);
    }

    /// <summary>Rejects a value whose scale differs from its column descriptor.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RejectsMismatchedScale() =>
        RejectValueAsync(new ArrowDecimalValue(BigInteger.One, Scale + 1));

    /// <summary>Rejects CLR decimal values in an exact Arrow decimal column.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RejectsMismatchedValueType() => RejectValueAsync(decimal.One);

    /// <summary>Requires descriptors even when no rows are written.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsMissingDescriptor()
    {
        var rows = Array.Empty<IReadOnlyDictionary<string, object?>>().ToAsyncEnumerable();
        await using var output = new MemoryStream();
        await Assert.That(async () => await ArrowIpc.WriteStreamAsync(rows, Schema, new Dictionary<string, ArrowDecimalType>(), output, CancellationToken.None)).Throws<ArgumentException>();
    }

    /// <summary>Rejects decimal schemas passed through the descriptor-free overload.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsMissingDescriptorsInOriginalOverload()
    {
        var rows = Array.Empty<IReadOnlyDictionary<string, object?>>().ToAsyncEnumerable();
        await using var output = new MemoryStream();
        await Assert.That(async () => await ArrowIpc.WriteStreamAsync(rows, Schema, output, CancellationToken.None)).Throws<ArgumentException>();
    }

    /// <summary>Rejects descriptors for absent columns and columns with another CLR type.</summary>
    /// <param name="existingColumn">Whether the extraneous descriptor names an integer column.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task RejectsExtraneousDescriptor(bool existingColumn)
    {
        const string extra = "extra";
        var schema = Schema;
        if (existingColumn)
        {
            schema.Add(extra, typeof(int));
        }

        var descriptors = Descriptors;
        descriptors.Add(extra, new(Precision, Scale));
        var rows = Array.Empty<IReadOnlyDictionary<string, object?>>().ToAsyncEnumerable();
        await using var output = new MemoryStream();
        await Assert.That(async () => await ArrowIpc.WriteStreamAsync(rows, schema, descriptors, output, CancellationToken.None)).Throws<ArgumentException>();
    }

    /// <summary>Rejects a null descriptor map before writing.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsNullDescriptorMap()
    {
        var rows = Array.Empty<IReadOnlyDictionary<string, object?>>().ToAsyncEnumerable();
        await using var output = new MemoryStream();
        await Assert.That(async () => await ArrowIpc.WriteStreamAsync(rows, Schema, null!, output, CancellationToken.None)).Throws<ArgumentNullException>();
    }

    /// <summary>Asserts that exporting an invalid decimal value fails.</summary>
    /// <param name="value">The invalid column value.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task RejectValueAsync(object value)
    {
        IReadOnlyDictionary<string, object?>[] rows = [new Dictionary<string, object?> { [Amount] = value }];
        await using var output = new MemoryStream();
        await Assert.That(async () => await ArrowIpc.WriteStreamAsync(rows.ToAsyncEnumerable(), Schema, Descriptors, output, CancellationToken.None)).Throws<ArgumentException>();
    }
}
