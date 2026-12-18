// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks complete nested leaf row boundaries.</summary>
public sealed class ParquetRowBoundariesTests
{
    /// <summary>Fixture value Two.</summary>
    private const int Two = 2;

    /// <summary>Fixture value Three.</summary>
    private const int Three = 3;

    /// <summary>Fixture value Four.</summary>
    private const int Four = 4;

    /// <summary>Fixture value Five.</summary>
    private const int Five = 5;

    /// <summary>Fixture value Six.</summary>
    private const int Six = 6;

    /// <summary>Fixture value Seven.</summary>
    private const int Seven = 7;

    /// <summary>Fixture value Eight.</summary>
    private const int Eight = 8;

    /// <summary>Checks nested continuations and absence markers across page joins.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Boundaries()
    {
        var result = ParquetRowBoundaries.Create([0, Three, Two, 1, 0, 0], [Eight, Seven, Five, Two, 0, 1], [Two, Four, Six], Eight, Three, default);
        await Assert.That(result.SequenceEqual([0, Four, Five, Six])).IsTrue();
        await Assert.That(ParquetRowBoundaries.Create([], [], [], 0, 0, default).SequenceEqual([0])).IsTrue();
        await Assert.That(ParquetRowBoundaries.Create([0], [0], [], 0, 1, default).SequenceEqual([0, 1])).IsTrue();
    }

    /// <summary>Checks invalid streams and schema metadata.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Invalid()
    {
        await Assert.That(static () => ParquetRowBoundaries.Create(null!, [], [], 0, 0, default)).Throws<ArgumentNullException>();
        await Assert.That(static () => ParquetRowBoundaries.Create([], null!, [], 0, 0, default)).Throws<ArgumentNullException>();
        await Assert.That(static () => ParquetRowBoundaries.Create([], [], null!, 0, 0, default)).Throws<ArgumentNullException>();
        await Assert.That(static () => ParquetRowBoundaries.Create([], [], [], -1, 0, default)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => ParquetRowBoundaries.Create([], [], [], 0, -1, default)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => ParquetRowBoundaries.Create([], [], [], 0, 0, new(true))).Throws<OperationCanceledException>();
        await Assert.That(static () => ParquetRowBoundaries.Create([0], [], [], 0, 0, default)).Throws<FormatException>();
        await Assert.That(static () => ParquetRowBoundaries.Create([], [], [], 0, 1, default)).Throws<FormatException>();
        await Assert.That(static () => ParquetRowBoundaries.Create([], [], [0], 0, 0, default)).Throws<ArgumentException>();
        await Assert.That(static () => ParquetRowBoundaries.Create([], [], [1], 0, 0, default)).Throws<ArgumentException>();
        await Assert.That(static () => ParquetRowBoundaries.Create([], [], [1, 1], 1, 0, default)).Throws<ArgumentException>();
        await Assert.That(static () => ParquetRowBoundaries.Create([1], [1], [], 1, 1, default)).Throws<FormatException>();
        await Assert.That(static () => ParquetRowBoundaries.Create([0], [1], [], 0, 1, default)).Throws<FormatException>();
        await Assert.That(static () => ParquetRowBoundaries.Create([1], [1], [1], 1, 1, default)).Throws<FormatException>();
        await Assert.That(static () => ParquetRowBoundaries.Create([0, 1], [1, 0], [1], 1, 1, default)).Throws<FormatException>();
        await Assert.That(static () => ParquetRowBoundaries.Create([0, 1], [0, 1], [1], 1, 1, default)).Throws<FormatException>();
        await Assert.That(static () => ParquetRowBoundaries.Create([0], [0], [], 0, 0, default)).Throws<FormatException>();
    }
}
