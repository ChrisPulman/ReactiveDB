// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if FULL_RELEASE
using ReactiveDB;

namespace Smoke;

/// <summary>Checks manifest-declared Avro data routing in the Native AOT smoke application.</summary>
internal static class IcebergFormatChecks
{
    /// <summary>Manifest-list resolver key.</summary>
    private const string ListPath = "list.avro";

    /// <summary>Manifest resolver key.</summary>
    private const string ManifestPath = "manifest.avro";

    /// <summary>Deliberately misleading data suffix; the manifest format must control decoding.</summary>
    private const string DataPath = "data.parquet";

    /// <summary>Expected number of rows in the data file.</summary>
    private const long RowCount = 2;

    /// <summary>Data field name.</summary>
    private const string ValueColumn = "v";

    /// <summary>Manifest-list schema.</summary>
    private const string ListSchema = """
        {"type":"record","name":"ManifestList","fields":[{"name":"manifest_path","type":"string"}]}
        """;

    /// <summary>Minimal live manifest-entry schema with declared data format.</summary>
    private const string ManifestSchema = """
        {"type":"record","name":"Entry","fields":[{"name":"status","type":"int"},
         {"name":"data_file","type":{"type":"record","name":"DataFile","fields":[
          {"name":"file_path","type":"string"},{"name":"file_format","type":"string"},
          {"name":"record_count","type":"long"},{"name":"file_size_in_bytes","type":"long"}]}}]}
        """;

    /// <summary>Actual Avro data schema.</summary>
    private const string DataSchema = """{"type":"record","name":"Data","fields":[{"name":"v","type":"int"}]}""";

    /// <summary>Writes real Avro metadata and data, then resolves the complete snapshot through public APIs.</summary>
    /// <returns>Whether format metadata selects Avro decoding despite the Parquet suffix.</returns>
    internal static async Task<bool> VerifyAsync()
    {
        IReadOnlyDictionary<string, object?>[] dataRows =
        [
            new Dictionary<string, object?> { [ValueColumn] = 1 },
            new Dictionary<string, object?> { [ValueColumn] = (int)RowCount },
        ];
        var data = await EncodeAsync(DataSchema, dataRows).ConfigureAwait(false);
        IReadOnlyDictionary<string, object?>[] manifestRows = [new Dictionary<string, object?>
        {
            ["status"] = 0,
            ["data_file"] = new Dictionary<string, object?> { ["file_path"] = DataPath, ["file_format"] = "aVrO", ["record_count"] = RowCount, ["file_size_in_bytes"] = (long)data.Length },
        }];
        IReadOnlyDictionary<string, object?>[] listRows = [new Dictionary<string, object?> { ["manifest_path"] = ManifestPath }];
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            [DataPath] = data,
            [ManifestPath] = await EncodeAsync(ManifestSchema, manifestRows).ConfigureAwait(false),
            [ListPath] = await EncodeAsync(ListSchema, listRows).ConfigureAwait(false),
        };
        ValueTask<Stream> Resolve(string path, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            return ValueTask.FromResult<Stream>(new MemoryStream(files[path], writable: false));
        }

        var snapshot = new IcebergSnapshot(1, ListPath, null);
        var descriptors = await IcebergTable.ReadDataFilesAsync(snapshot, Resolve, CancellationToken.None).ToArrayAsync().ConfigureAwait(false);
        if (descriptors.Length != 1 || descriptors[0].Format != IcebergFileFormat.Avro || descriptors[0].Path != DataPath)
        {
            return false;
        }

        var rows = await IcebergTable.ReadAsync(snapshot, Resolve, CancellationToken.None).ToArrayAsync().ConfigureAwait(false);
        return rows.Length == RowCount && Equals(rows[0][ValueColumn], 1) && Equals(rows[1][ValueColumn], (int)RowCount);
    }

    /// <summary>Encodes one real Avro object container using only the interchange API.</summary>
    /// <param name="schema">Record schema.</param>
    /// <param name="rows">Physical record values.</param>
    /// <returns>Owned Avro container bytes.</returns>
    private static async Task<byte[]> EncodeAsync(string schema, IReadOnlyDictionary<string, object?>[] rows)
    {
        await using var stream = new MemoryStream();
        await AvroFile.WriteAsync(stream, schema, rows.ToAsyncEnumerable(), AvroCodec.Deflate, CancellationToken.None).ConfigureAwait(false);
        return stream.ToArray();
    }
}
#endif
