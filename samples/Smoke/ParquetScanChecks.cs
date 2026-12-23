// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace Smoke;

/// <summary>Checks the public Parquet scan options in the native package consumer.</summary>
internal static class ParquetScanChecks
{
    /// <summary>Checks visited group indices and the filtered result.</summary>
    /// <returns>Smoke test completion.</returns>
    /// <exception cref="InvalidOperationException">The callback or query result is incorrect.</exception>
    internal static async Task VerifyAsync()
    {
        await FileParquetPruningChecks.VerifyAsync().ConfigureAwait(false);
        if (!await ParquetBloomChecks.VerifyAsync().ConfigureAwait(false))
        {
            throw new InvalidOperationException("Parquet Bloom verification failed.");
        }

        const string column = "x";
        const int expected = 42;
        const int secondExpected = 3;
        const int groupSize = 2;
        IReadOnlyDictionary<string, object?>[] rows =
        [
            new Dictionary<string, object?> { [column] = 1 },
            new Dictionary<string, object?> { [column] = expected },
            new Dictionary<string, object?> { [column] = secondExpected },
            new Dictionary<string, object?> { [column] = 0 },
        ];
        ParquetField[] fields = [ParquetField.Scalar(column, typeof(int))];
        await using var stream = new MemoryStream();
        _ = await Parquet.WriteFieldsAsync(rows.ToAsyncEnumerable(), fields, stream, new ParquetWriteOptions { RowGroupSize = groupSize }, CancellationToken.None).ConfigureAwait(false);
        stream.Position = 0;
        var visited = new List<int>();
        var options = new ParquetScanOptions { EnableRowGroupPruning = true, RowGroupVisited = (index, _) => visited.Add(index) };
        const string sql = "SELECT x FROM read_parquet('input') WHERE x > 1";
        var actual = await stream.QueryParquetAsync(sql, null, options, CancellationToken.None).ToArrayAsync().ConfigureAwait(false);
        if (visited is not [0, 1] || actual is not [var first, var second]
            || first[column] is not int a || second[column] is not int b
            || Math.Min(a, b) != secondExpected || Math.Max(a, b) != expected)
        {
            throw new InvalidOperationException("Parquet scan callback or result was incorrect.");
        }
    }
}
