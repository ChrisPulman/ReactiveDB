// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Creates mixed-format Iceberg snapshot fixtures.</summary>
internal static partial class IcebergMixedFixture
{
    /// <summary>Manifest-list resolver key.</summary>
    private const string ListPath = "list";

    /// <summary>Manifest resolver key.</summary>
    private const string ManifestPath = "manifest";

    /// <summary>Gets the snapshot associated with the fixture manifest list.</summary>
    internal static IcebergSnapshot Snapshot { get; } = new(1, ListPath, null);

    /// <summary>Builds an Avro manifest list and a manifest for supplied data files.</summary>
    /// <param name="files">Data paths, declared formats, payloads, and row counts.</param>
    /// <returns>Resolver paths mapped to file contents.</returns>
    internal static async Task<Dictionary<string, byte[]>> FilesAsync(params (string Path, string Format, byte[] Payload, long Count)[] files)
    {
        const string listSchema = """{"type":"record","name":"list","fields":[{"name":"manifest_path","type":"string"}]}""";
        const string manifestSchema = """{"type":"record","name":"entry","fields":[{"name":"status","type":"int"},{"name":"data_file","type":{"type":"record","name":"file","fields":[{"name":"file_path","type":"string"},{"name":"file_format","type":"string"},{"name":"record_count","type":"long"},{"name":"file_size_in_bytes","type":"long"}]}}]}""";
        IReadOnlyDictionary<string, object?>[] listRows = [new Dictionary<string, object?> { ["manifest_path"] = ManifestPath }];
        var manifestRows = new IReadOnlyDictionary<string, object?>[files.Length];
        var result = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        for (var index = 0; index < files.Length; index++)
        {
            var file = files[index];
            result.Add(file.Path, file.Payload);
            manifestRows[index] = new Dictionary<string, object?>
            {
                ["status"] = 0,
                ["data_file"] = new Dictionary<string, object?>
                {
                    ["file_path"] = file.Path,
                    ["file_format"] = file.Format,
                    ["record_count"] = file.Count,
                    ["file_size_in_bytes"] = (long)file.Payload.Length,
                },
            };
        }

        await using var list = new MemoryStream();
        await using var manifest = new MemoryStream();
        await AvroFile.WriteAsync(list, listSchema, listRows.ToAsyncEnumerable(), AvroCodec.None, CancellationToken.None);
        await AvroFile.WriteAsync(manifest, manifestSchema, manifestRows.ToAsyncEnumerable(), AvroCodec.None, CancellationToken.None);
        result.Add(ListPath, list.ToArray());
        result.Add(ManifestPath, manifest.ToArray());
        return result;
    }

    /// <summary>Reads rows through the fixture's in-memory resolver.</summary>
    /// <param name="files">Resolver paths mapped to file contents.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>Snapshot rows.</returns>
    internal static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadAsync(Dictionary<string, byte[]> files, CancellationToken token)
    {
        return IcebergTable.ReadAsync(Snapshot, Resolve, token);

        ValueTask<Stream> Resolve(string path, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return ValueTask.FromResult<Stream>(new MemoryStream(files[path], false));
        }
    }
}
