// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies argument validation for atomic Parquet imports.</summary>
public sealed class ParquetImportArgumentTests
{
    /// <summary>Rejects missing stream import arguments before reading the source.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsMissingStreamArguments()
    {
        var table = new Table<int, int>(static row => row);
        Table<int, int> missing = null!;
        var limits = new ParquetReadLimits(1, 1, 1, 1);
        await using var source = new MemoryStream();
        var token = CancellationToken.None;
        await Assert.That(async () => await missing.InsertParquetAsync(source, limits, static _ => 0, token)).Throws<ArgumentNullException>();
        await Assert.That(async () => await table.InsertParquetAsync(null!, limits, static _ => 0, token)).Throws<ArgumentNullException>();
        await Assert.That(async () => await table.InsertParquetAsync(source, null!, static _ => 0, token)).Throws<ArgumentNullException>();
        await Assert.That(async () => await table.InsertParquetAsync(source, limits, null!, token)).Throws<ArgumentNullException>();
    }

    /// <summary>Rejects missing field identifier import arguments before reading the source.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsMissingProjectionArguments()
    {
        var table = new Table<int, int>(static row => row);
        Table<int, int> missing = null!;
        var limits = new ParquetReadLimits(1, 1, 1, 1);
        await using var source = new MemoryStream();
        var token = CancellationToken.None;
        var projection = new Dictionary<string, int> { ["id"] = 1 };
        await Assert.That(async () => await missing.InsertParquetByFieldIdAsync(source, projection, limits, static _ => 0, token)).Throws<ArgumentNullException>();
        await Assert.That(async () => await table.InsertParquetByFieldIdAsync(null!, projection, limits, static _ => 0, token)).Throws<ArgumentNullException>();
        await Assert.That(async () => await table.InsertParquetByFieldIdAsync(source, null!, limits, static _ => 0, token)).Throws<ArgumentNullException>();
        await Assert.That(async () => await table.InsertParquetByFieldIdAsync(source, projection, null!, static _ => 0, token)).Throws<ArgumentNullException>();
        await Assert.That(async () => await table.InsertParquetByFieldIdAsync(source, projection, limits, null!, token)).Throws<ArgumentNullException>();
    }
}
