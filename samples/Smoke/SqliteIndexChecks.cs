// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;
using ReactiveDB;

namespace Smoke;

/// <summary>Native AOT checks for SQLite index and generated-column snapshots.</summary>
internal static class SqliteIndexChecks
{
    /// <summary>Reads physical records from a composite primary key table.</summary>
    /// <returns>Whether all records match in index order.</returns>
    internal static async Task<bool> VerifyAsync()
    {
        // SQLite snapshot with a composite primary key (sensor, tick DESC) and 512-byte pages.
        const string image =
            "G/8DAI7DOBY8CwfVLShkzvsCuaqmrhJoIAwrQDU5OUXkKpycXDdkwuaz3AG1FaC1+1/BB62tgMLmgWSQ4C8OlMq8telRREVnv9Mz"
            + "5tLYbebHe/5Alz4GEoMkAQwz7AKssjh0g9oApC/1Ff3QmnKjOFZ7oIYZ4ZkMIYdJsk3GJaUPb7hHV0Lq6fr3AHHEIhKkfe2z6T6N"
            + "ljIImTy3LNOzNW9XO30SAKZ+6K/bp1wm15IfGs9ud75sz/FYeXYB";
        await using var source = new MemoryStream(Convert.FromBase64String(image));
        await using var compressed = new BrotliStream(source, CompressionMode.Decompress);
        await using var stream = new MemoryStream();
        await compressed.CopyToAsync(stream, CancellationToken.None).ConfigureAwait(false);
        stream.Position = 0;
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None).ConfigureAwait(false);
        var rows = new List<IReadOnlyList<object?>>();
        await foreach (var row in snapshot.ReadWithoutRowIdAsync("events", CancellationToken.None).ConfigureAwait(false))
        {
            rows.Add(row);
        }

        const long second = 2;
        const int expectedCount = 3;
        return rows.Count == expectedCount
            && rows[0] is [1L, second, "v2"]
            && rows[1] is [1L, 1L, "v1"]
            && rows[2] is [second, 1L, "v1"]
            && await VerifyGeneratedColumnsAsync().ConfigureAwait(false);
    }

    /// <summary>Reads stored and virtual generated columns by name from a physical snapshot.</summary>
    /// <returns>Whether both generated rows retain their expected values.</returns>
    private static async Task<bool> VerifyGeneratedColumnsAsync()
    {
        const int expectedCount = 2;
        await using var stream = new MemoryStream(SqliteGeneratedFixtures.Small());
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None).ConfigureAwait(false);
        var rows = new List<IReadOnlyDictionary<string, object?>>();
        await foreach (var row in snapshot.ReadNamedRowsAsync("readings", CancellationToken.None).ConfigureAwait(false))
        {
            rows.Add(row);
        }

        return rows.Count == expectedCount
            && IsFirstGeneratedRow(rows[0]) && IsSecondGeneratedRow(rows[1])
            && await SqliteImportTablesChecks.VerifyAsync(snapshot, CancellationToken.None).ConfigureAwait(false);
    }

    /// <summary>Checks the generated values for the first reading.</summary>
    /// <param name="row">Named snapshot row.</param>
    /// <returns>Whether the row contains the expected values.</returns>
    private static bool IsFirstGeneratedRow(IReadOnlyDictionary<string, object?> row)
    {
        const long rawValue = 10L;
        const long doubledValue = 20L;
        const long totalValue = 21L;
        return row["id"] is 1L && row["raw"] is rawValue && row["doubled"] is doubledValue
            && row["tag"] is "ab" && row["stamp"] is "AB:1" && row["total"] is totalValue;
    }

    /// <summary>Checks null propagation and the stored value for the second reading.</summary>
    /// <param name="row">Named snapshot row.</param>
    /// <returns>Whether the row contains the expected values.</returns>
    private static bool IsSecondGeneratedRow(IReadOnlyDictionary<string, object?> row)
    {
        const long secondId = 2L;
        return row["id"] is secondId && row["raw"] is null && row["doubled"] is null
            && row["tag"] is "xy" && row["stamp"] is "XY:2" && row["total"] is null;
    }
}
