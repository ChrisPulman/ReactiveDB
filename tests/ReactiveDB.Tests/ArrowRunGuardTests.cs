// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks run-end encoded descriptor and writer validation.</summary>
public sealed class ArrowRunGuardTests
{
    /// <summary>The column containing the encoded values.</summary>
    private const string Column = "value";

    /// <summary>The smallest supported run-end width.</summary>
    private const int ShortRunEndWidth = 16;

    /// <summary>A negative run-end width.</summary>
    private const int NegativeRunEndWidth = -1;

    /// <summary>A zero run-end width.</summary>
    private const int ZeroRunEndWidth = 0;

    /// <summary>A run-end width below the supported range.</summary>
    private const int NarrowRunEndWidth = 8;

    /// <summary>A run-end width between supported widths.</summary>
    private const int IntermediateRunEndWidth = 24;

    /// <summary>A run-end width above the supported range.</summary>
    private const int WideRunEndWidth = 128;

    /// <summary>A run length exceeding the largest signed 16-bit run end.</summary>
    private const int OverflowingRunLength = 32_768;

    /// <summary>An integer scalar used in the encoded run.</summary>
    private const int Number = 42;

    /// <summary>A scalar that does not match the integer descriptor.</summary>
    private const string WrongValue = "wrong";

    /// <summary>Rejects a missing value descriptor.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task FactoryRejectsInvalidArguments() =>
        await Assert.That(static () => ArrowNestedType.RunEndEncoded(null!)).Throws<ArgumentNullException>();

    /// <summary>Rejects unsupported run-end widths.</summary>
    /// <param name="width">An unsupported run-end width.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(NegativeRunEndWidth)]
    [Arguments(ZeroRunEndWidth)]
    [Arguments(NarrowRunEndWidth)]
    [Arguments(IntermediateRunEndWidth)]
    [Arguments(WideRunEndWidth)]
    public async Task FactoryRejectsInvalidWidths(int width)
    {
        var scalar = ArrowNestedType.Scalar(typeof(int));
        await Assert.That(() => ArrowNestedType.RunEndEncoded(scalar, width)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Rejects an encoded scalar that conflicts with its descriptor.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task WriterRejectsMismatchedScalar()
    {
        var type = ArrowNestedType.RunEndEncoded(ArrowNestedType.Scalar(typeof(int)));
        IReadOnlyDictionary<string, object?>[] rows = [new Dictionary<string, object?> { [Column] = WrongValue }];
        await using var destination = new MemoryStream();

        await Assert.That(async () => await ArrowIpc.WriteNestedStreamAsync(rows.ToAsyncEnumerable(), Schema(type), destination, CancellationToken.None)).Throws<ArgumentException>();
    }

    /// <summary>Rejects a nested encoded run whose end cannot fit in 16 bits.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task WriterRejectsRunEndOverflow()
    {
        var run = ArrowNestedType.RunEndEncoded(ArrowNestedType.Scalar(typeof(int)), ShortRunEndWidth);
        var type = ArrowNestedType.List(run);
        var values = new object?[OverflowingRunLength];
        for (var index = 0; index < values.Length; index++)
        {
            values[index] = Number;
        }

        IReadOnlyDictionary<string, object?>[] rows = [new Dictionary<string, object?> { [Column] = values }];
        await using var destination = new MemoryStream();

        await Assert.That(async () => await ArrowIpc.WriteNestedStreamAsync(rows.ToAsyncEnumerable(), Schema(type), destination, CancellationToken.None)).Throws<InvalidDataException>();
    }

    /// <summary>Creates a single-column nested schema.</summary>
    /// <param name="type">The column descriptor.</param>
    /// <returns>The schema containing the descriptor.</returns>
    private static Dictionary<string, ArrowNestedType> Schema(ArrowNestedType type) => new() { [Column] = type };
}
