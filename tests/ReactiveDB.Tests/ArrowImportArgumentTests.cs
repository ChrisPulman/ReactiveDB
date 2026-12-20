// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies argument validation for atomic Arrow imports.</summary>
public sealed class ArrowImportArgumentTests
{
    /// <summary>Rejects missing stream import arguments before reading the source.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsMissingStreamArguments()
    {
        var table = new Table<int, int>(static row => row);
        Table<int, int> missing = null!;
        var limits = new ArrowReadLimits(1, 1, 1);
        await using var source = new MemoryStream();
        var token = CancellationToken.None;
        await Assert.That(async () => await missing.InsertArrowStreamAsync(source, limits, static (_, row) => row, token)).Throws<ArgumentNullException>();
        await Assert.That(async () => await table.InsertArrowStreamAsync(null!, limits, static (_, row) => row, token)).Throws<ArgumentNullException>();
        await Assert.That(async () => await table.InsertArrowStreamAsync(source, null!, static (_, row) => row, token)).Throws<ArgumentNullException>();
        await Assert.That(async () => await table.InsertArrowStreamAsync(source, limits, null!, token)).Throws<ArgumentNullException>();
    }

    /// <summary>Rejects missing file import arguments before reading the source.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsMissingFileArguments()
    {
        var table = new Table<int, int>(static row => row);
        Table<int, int> missing = null!;
        var limits = new ArrowReadLimits(1, 1, 1);
        await using var source = new MemoryStream();
        var token = CancellationToken.None;
        await Assert.That(async () => await missing.InsertArrowFileAsync(source, limits, static (_, row) => row, token)).Throws<ArgumentNullException>();
        await Assert.That(async () => await table.InsertArrowFileAsync(null!, limits, static (_, row) => row, token)).Throws<ArgumentNullException>();
        await Assert.That(async () => await table.InsertArrowFileAsync(source, null!, static (_, row) => row, token)).Throws<ArgumentNullException>();
        await Assert.That(async () => await table.InsertArrowFileAsync(source, limits, null!, token)).Throws<ArgumentNullException>();
    }
}
