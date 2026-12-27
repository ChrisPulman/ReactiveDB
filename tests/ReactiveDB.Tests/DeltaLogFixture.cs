// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Builds small Delta logs for error cases. These files are not independent fixtures.</summary>
internal static class DeltaLogFixture
{
    /// <summary>First commit.</summary>
    internal const string Commit = "_delta_log/00000000000000000000.json";

    /// <summary>Second commit.</summary>
    internal const string NextCommit = "_delta_log/00000000000000000001.json";

    /// <summary>Classic checkpoint of the first commit.</summary>
    internal const string Checkpoint = "_delta_log/00000000000000000000.checkpoint.parquet";

    /// <summary>V2 checkpoint of the first commit.</summary>
    internal const string UniqueCheckpoint = "_delta_log/00000000000000000000.checkpoint.6374b053-df23-479b-b2cf-c9c550132b49.json";

    /// <summary>Data file.</summary>
    internal const string DataPath = "data.parquet";

    /// <summary>Deletion vector file named by <see cref="VectorLocation" />.</summary>
    internal const string VectorPath = "deletion_vector_d2c639aa-8816-431a-aaf6-d3fe2512ff61.bin";

    /// <summary>Encoded deletion vector identifier. The pair comes from the Delta protocol specification.</summary>
    internal const string VectorLocation = "^-aqEH.-t@S}K{vb[*k^";

    /// <summary>Protocol of the oldest readers.</summary>
    internal const string LegacyProtocol = """{"protocol":{"minReaderVersion":1,"minWriterVersion":2}}""";

    /// <summary>Protocol with all supported features.</summary>
    internal const string Protocol = """{"protocol":{"minReaderVersion":3,"minWriterVersion":7,"readerFeatures":["columnMapping","deletionVectors","v2Checkpoint"],"writerFeatures":["columnMapping","deletionVectors","v2Checkpoint"]}}""";

    /// <summary>Metadata without partitions or schema.</summary>
    internal const string Metadata = """{"metaData":{"format":{"provider":"parquet"},"partitionColumns":[],"configuration":{}}}""";

    /// <summary>One data file without deletes.</summary>
    internal const string Add = """{"add":{"path":"data.parquet"}}""";

    /// <summary>First version of a V2 checkpoint.</summary>
    internal const string CheckpointMetadata = """{"checkpointMetadata":{"version":0}}""";

    /// <summary>Creates a table with one commit.</summary>
    /// <param name="actions">Commit lines.</param>
    /// <returns>The table.</returns>
    internal static LakehouseFixture Table(params string[] actions)
    {
        var table = new LakehouseFixture();
        table.Write(Commit, string.Join('\n', actions));
        return table;
    }

    /// <summary>Creates a table with consecutive integers in one data file.</summary>
    /// <param name="rowCount">Number of rows.</param>
    /// <param name="actions">Commit lines.</param>
    /// <returns>The table.</returns>
    internal static async Task<LakehouseFixture> NumbersAsync(int rowCount, params string[] actions)
    {
        var table = Table(actions);
        table.Files[DataPath] = await LakehouseFixture.ParquetAsync([ParquetField.Scalar("n", typeof(int))], Numbers(rowCount));
        return table;
    }

    /// <summary>Creates consecutive integer rows.</summary>
    /// <param name="rowCount">Number of rows.</param>
    /// <returns>The rows.</returns>
    internal static IReadOnlyDictionary<string, object?>[] Numbers(int rowCount)
    {
        var rows = new IReadOnlyDictionary<string, object?>[rowCount];
        for (var index = 0; index < rows.Length; index++)
        {
            rows[index] = new Dictionary<string, object?> { ["n"] = index };
        }

        return rows;
    }

    /// <summary>Creates an add action with a deletion vector.</summary>
    /// <param name="vector">Deletion vector JSON.</param>
    /// <returns>The action.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string AddVector(string vector) => $$$"""{"add":{"path":"data.parquet","deletionVector":{{{vector}}}}}""";

    /// <summary>Loads the first version with the log listing.</summary>
    /// <param name="table">Table.</param>
    /// <param name="version">Snapshot version.</param>
    /// <returns>The snapshot.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static Task<DeltaLakeSnapshot> LoadAsync(LakehouseFixture table, long version = 0) => DeltaLakeSnapshot.LoadAsync(version, table.Resolve, table.List, CancellationToken.None);

    /// <summary>Loads the first version and reads all its rows as sorted text.</summary>
    /// <param name="table">Table.</param>
    /// <returns>Rows.</returns>
    internal static async Task<string[]> ReadAsync(LakehouseFixture table)
    {
        var snapshot = await LoadAsync(table);
        return await LakehouseFixture.DescribeAsync(snapshot.ReadAsync(table.Resolve, CancellationToken.None));
    }
}
