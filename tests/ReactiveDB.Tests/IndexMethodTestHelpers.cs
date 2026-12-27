// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Shared fixtures for spatial, vector and collated index tests.</summary>
internal static class IndexMethodTestHelpers
{
    /// <summary>Loads the spatial functions.</summary>
    internal const string LoadSpatial = "LOAD spatial";

    /// <summary>Plan value of a spatial index scan.</summary>
    internal const string SpatialScan = "spatial index";

    /// <summary>Plan value of a vector index scan.</summary>
    internal const string VectorScan = "vector index";

    /// <summary>Plan value of a collated index scan.</summary>
    internal const string CollatedScan = "collated index";

    /// <summary>Plan value of a complete scan.</summary>
    internal const string SequentialScan = "sequential";

    /// <summary>Plan field naming the access path.</summary>
    internal const string ScanField = "scan";

    /// <summary>Reads one field of a query plan.</summary>
    /// <param name="snapshot">Snapshot to query.</param>
    /// <param name="sql">Query without EXPLAIN.</param>
    /// <param name="field">Plan field.</param>
    /// <returns>First value of the field, or an empty string.</returns>
    internal static async Task<string> PlanAsync(DatabaseSnapshot snapshot, string sql, string field = ScanField)
    {
        await foreach (var row in snapshot.QuerySql($"EXPLAIN {sql}", CancellationToken.None))
        {
            if (field.Equals(row["explain_key"]))
            {
                return Convert.ToString(row["explain_value"], CultureInfo.InvariantCulture)!;
            }
        }

        return string.Empty;
    }

    /// <summary>Replaces text in a checkpoint and writes a matching digest.</summary>
    /// <param name="path">Checkpoint path.</param>
    /// <param name="from">Stored text.</param>
    /// <param name="to">Replacement text.</param>
    /// <returns>Completion.</returns>
    internal static async Task RewriteAsync(string path, string from, string to)
    {
        string json;
        using (var document = await JournalFiles.ReadAsync(path, CancellationToken.None))
        {
            json = document.RootElement.GetRawText();
        }

        await Assert.That(json).Contains(from);
        var payload = Encoding.UTF8.GetBytes(json.Replace(from, to, StringComparison.Ordinal));
        await File.WriteAllBytesAsync(path, [.. SHA256.HashData(payload), .. payload], CancellationToken.None);
    }

    /// <summary>Creates a repeatable number without a random source.</summary>
    /// <param name="seed">Sequence position.</param>
    /// <returns>Number from zero up to one.</returns>
    internal static double Next(int seed)
    {
        const ulong multiplier = 0x9E3779B97F4A7C15;
        const ulong mixer = 0xBF58476D1CE4E5B9;
        const int shift = 31;
        const int high = 32;
        unchecked
        {
            var value = ((ulong)(uint)seed + 1) * multiplier;
            value = (value ^ (value >> shift)) * mixer;
            return (value >> high) / (double)(1UL << high);
        }
    }
}
