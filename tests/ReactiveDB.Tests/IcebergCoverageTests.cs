// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Exercises metadata and manifest validation boundaries.</summary>
public sealed class IcebergCoverageTests
{
    /// <summary>Fixture manifest value.</summary>
    private const string ManifestName = "manifest";

    /// <summary>Fixture status value.</summary>
    private const string Status = "status";

    /// <summary>Fixture data_file value.</summary>
    private const string DataFile = "data_file";

    /// <summary>Fixture file_path value.</summary>
    private const string FilePath = "file_path";

    /// <summary>Fixture manifest_path value.</summary>
    private const string ManifestPath = "manifest_path";

    /// <summary>Fixture data format field.</summary>
    private const string FileFormat = "file_format";

    /// <summary>Rejects malformed snapshot metadata without accepting an ambiguous shape.</summary>
    /// <param name="json">Malformed metadata.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("{}")]
    [Arguments("{\"format-version\":null}")]
    [Arguments("{\"format-version\":1.5}")]
    [Arguments("{\"format-version\":2,\"current-snapshot-id\":1}")]
    [Arguments("{\"format-version\":2,\"current-snapshot-id\":1,\"snapshots\":null}")]
    [Arguments("{\"format-version\":2,\"current-snapshot-id\":1,\"snapshots\":[{\"snapshot-id\":1}]}")]
    [Arguments("{\"format-version\":2,\"current-snapshot-id\":1,\"snapshots\":[{\"snapshot-id\":1,\"manifest-list\":1}]}")]
    [Arguments("{\"format-version\":2,\"current-snapshot-id\":1,\"snapshots\":[{\"snapshot-id\":1,\"manifest-list\":\"\"}]}")]
    public async Task RejectsMalformedMetadata(string json)
    {
        await using var source = new MemoryStream(Encoding.UTF8.GetBytes(json));
        await Assert.That(async () => await IcebergTable.ReadSnapshotAsync(source, null, CancellationToken.None)).Throws<FormatException>();
    }

    /// <summary>Explicit selection skips other snapshots and accepts a missing schema identifier.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SelectsExplicitSnapshot()
    {
        await using var source = new MemoryStream("""{"format-version":1,"snapshots":[{"snapshot-id":0},{"snapshot-id":1,"manifest-list":"list","schema-id":null}]}"""u8.ToArray());
        var snapshot = await IcebergTable.ReadSnapshotAsync(source, 1, CancellationToken.None);
        await Assert.That(snapshot!.SchemaId).IsNull();
        await Assert.That(snapshot.ManifestList).IsEqualTo("list");
        await using var absent = new MemoryStream("{\"format-version\":2}"u8.ToArray());
        await Assert.That(await IcebergTable.ReadSnapshotAsync(absent, null, CancellationToken.None)).IsNull();
        await using var invalid = new MemoryStream("{\"format-version\":0}"u8.ToArray());
        await Assert.That(async () => await IcebergTable.ReadSnapshotAsync(invalid, null, CancellationToken.None)).Throws<NotSupportedException>();
    }

    /// <summary>Rejects invalid status, nested record and scalar manifest fields.</summary>
    /// <param name="mode">Malformed field fixture.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("missing-status")]
    [Arguments("negative-status")]
    [Arguments("wrong-status-type")]
    [Arguments("invalid-status")]
    [Arguments("missing-file")]
    [Arguments("wrong-file-type")]
    [Arguments("missing-path")]
    [Arguments("empty-path")]
    [Arguments("wrong-path-type")]
    [Arguments("duplicate-path")]
    public async Task RejectsMalformedEntries(string mode)
    {
        var file = File();
        var entry = new Dictionary<string, object?> { [Status] = 0L, [DataFile] = file };
        MutateEntry(mode, entry, file);

        IReadOnlyDictionary<string, object?>[] entries = mode == "duplicate-path" ? [entry, entry] : [entry];
        await Assert.That(async () => await Traverse(new Dictionary<string, object?> { [ManifestPath] = ManifestName }, entries).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Rejects delete manifests, delete data and unsupported data formats.</summary>
    /// <param name="mode">Unsupported fixture.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("manifest-delete")]
    [Arguments("file-delete")]
    [Arguments("format")]
    public async Task RejectsUnsupportedFiles(string mode)
    {
        var manifest = new Dictionary<string, object?> { [ManifestPath] = ManifestName };
        var file = File();
        if (mode == "manifest-delete")
        {
            manifest["content"] = 1;
        }

        if (mode == "file-delete")
        {
            file["content"] = 1;
        }

        if (mode == "format")
        {
            file[FileFormat] = "JSON";
        }

        IReadOnlyDictionary<string, object?>[] entries = [new Dictionary<string, object?> { [Status] = 0, [DataFile] = file }];
        await Assert.That(async () => await Traverse(manifest, entries).ToArrayAsync()).Throws<NotSupportedException>();
    }

    /// <summary>Ignores removed entries while retaining an existing file.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task IgnoresRemovedEntries()
    {
        const int deleted = 2;
        IReadOnlyDictionary<string, object?>[] entries = [new Dictionary<string, object?> { [Status] = deleted },
            new Dictionary<string, object?> { [Status] = 0, [DataFile] = File() }];
        var rows = await Traverse(new Dictionary<string, object?> { [ManifestPath] = ManifestName }, entries).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0].FileSize).IsEqualTo(0L);
    }

    /// <summary>Removed unsupported data formats are ignored before format validation or live-path registration.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task IgnoresRemovedUnsupportedFormat()
    {
        const int deleted = 2;
        var removed = File();
        removed[FileFormat] = "JSON";
        IReadOnlyDictionary<string, object?>[] entries =
        [
            new Dictionary<string, object?> { [Status] = deleted, [DataFile] = removed },
            new Dictionary<string, object?> { [Status] = 0, [DataFile] = File() },
        ];
        var rows = await Traverse(new Dictionary<string, object?> { [ManifestPath] = ManifestName }, entries).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0].FileSize).IsEqualTo(0L);
    }

    /// <summary>Applies one malformed manifest mutation.</summary>
    /// <param name="mode">Fixture mutation.</param>
    /// <param name="entry">Manifest entry.</param>
    /// <param name="file">Nested data descriptor.</param>
    private static void MutateEntry(string mode, Dictionary<string, object?> entry, Dictionary<string, object?> file)
    {
        switch (mode)
        {
            case "missing-status":
            {
                _ = entry.Remove(Status);
                break;
            }

            case "negative-status":
            {
                entry[Status] = -1L;
                break;
            }

            case "wrong-status-type":
            {
                entry[Status] = "0";
                break;
            }

            case "invalid-status":
            {
                entry[Status] = int.MaxValue;
                break;
            }

            case "missing-file":
            {
                _ = entry.Remove(DataFile);
                break;
            }

            case "wrong-file-type":
            {
                entry[DataFile] = "file";
                break;
            }

            case "missing-path":
            {
                _ = file.Remove(FilePath);
                break;
            }

            case "empty-path":
            {
                file[FilePath] = string.Empty;
                break;
            }

            case "wrong-path-type":
            {
                file[FilePath] = 0;
                break;
            }
        }
    }

    /// <summary>Returns deterministic manifest records through the injectable decoder.</summary>
    /// <param name="manifest">Manifest-list entry.</param>
    /// <param name="entries">Manifest entries.</param>
    /// <returns>Live descriptors.</returns>
    private static IAsyncEnumerable<IcebergDataFile> Traverse(IReadOnlyDictionary<string, object?> manifest, IReadOnlyDictionary<string, object?>[] entries)
    {
        static ValueTask<Stream> Resolve(string key, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            return ValueTask.FromResult<Stream>(new MemoryStream([key == "list" ? (byte)0 : (byte)1]));
        }

        IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Decode(Stream stream, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            return stream.ReadByte() == 0 ? new[] { manifest }.ToAsyncEnumerable() : entries.ToAsyncEnumerable();
        }

        return IcebergTable.ReadDataFilesAsync(new(1, "list", null), Resolve, Decode, CancellationToken.None);
    }

    /// <summary>Creates a valid manifest data descriptor with long-valued counts.</summary>
    /// <returns>Mutable fixture.</returns>
    private static Dictionary<string, object?> File() =>
        new(StringComparer.Ordinal) { [FilePath] = "data.parquet", [FileFormat] = "parquet", ["record_count"] = 0L, ["file_size_in_bytes"] = 0L };
}
