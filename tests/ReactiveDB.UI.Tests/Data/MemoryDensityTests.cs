// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;

namespace ReactiveDB.UI.Tests.Data;

/// <summary>Tests the estimate of the memory that a database needs.</summary>
public sealed class MemoryDensityTests
{
    /// <summary>Memory for each byte of a file with one short value in every row, of which 11 were measured.</summary>
    private const double Narrow = 8;

    /// <summary>Memory for each byte of a file with long texts, of which 3.7 were measured.</summary>
    private const double Long = 5;

    /// <summary>Many short values need much more memory than few long texts of the same size.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DependsOnTheValues()
    {
        await Assert.That(await MeasureAsync("SELECT range * 7 AS i FROM range(200000)")).IsGreaterThan(Narrow);
        await Assert.That(await MeasureAsync("SELECT repeat('text ', 2000) AS t FROM range(400)")).IsLessThan(Long);
        await Assert.That(await MeasureAsync("SELECT 'say \"hi\" \\' AS t FROM range(1000)")).IsGreaterThan(Long);
    }

    /// <summary>Stores rows and measures the file.</summary>
    /// <param name="query">Query that creates the rows.</param>
    /// <returns>Bytes in memory for each byte of the file.</returns>
    private static async Task<double> MeasureAsync(string query)
    {
        using var directory = new TemporaryDirectory();
        var path = directory.File("size.dbrx");
        await using (var session = await SourceFactory.OpenDatabaseAsync(path, new ReactiveDB.UI.Data.Native.NativeOpenOptions { Create = true }, CancellationToken.None))
        {
            _ = await SessionReader.TextAsync(session, $"CREATE TABLE t AS {query}");
        }

        return OpenEstimate.For(path) is { SteadyBytes: var memory, FileBytes: var file, LogBytes: var log } ? (double)memory / (file + log) : 0;
    }
}
