// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Snapshot selection and caller-controlled manifest traversal.</summary>
public sealed class IcebergTableTests
{
    /// <summary>Reads current and explicit snapshot metadata without reflection serialization.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task SelectsSnapshot()
    {
        using var stream = Json("""{"format-version":2,"current-snapshot-id":9,"snapshots":[{"snapshot-id":9,"manifest-list":"list.avro","schema-id":3}]}""");
        var snapshot = await IcebergTable.ReadSnapshotAsync(stream, null, CancellationToken.None);
        await Assert.That(snapshot!.SnapshotId).IsEqualTo(9L);
        await Assert.That(snapshot.ManifestList).IsEqualTo("list.avro");
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Rejects unsupported metadata versions and missing snapshots.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task RejectsUnsupportedMetadata()
    {
        using var future = Json("""{"format-version":3}""");
        await Assert.ThrowsAsync<NotSupportedException>(async () => await IcebergTable.ReadSnapshotAsync(future, null, CancellationToken.None));
        using var missing = Json("""{"format-version":2,"current-snapshot-id":9,"snapshots":[]}""");
        await Assert.ThrowsAsync<FormatException>(async () => await IcebergTable.ReadSnapshotAsync(missing, null, CancellationToken.None));
    }

    /// <summary>Traverses supplied records and opens only manifest resolver keys.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task TraversesLiveManifest()
    {
        var opened = new List<string>();
        ValueTask<Stream> Resolve(string key, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            opened.Add(key);
            return ValueTask.FromResult<Stream>(Json(key));
        }

        var count = 0;
        await foreach (var file in IcebergTable.ReadDataFilesAsync(new(1, "list", null), Resolve, Records, CancellationToken.None))
        {
            await Assert.That(file.Path).IsEqualTo("data.parquet");
            await Assert.That(file.RecordCount).IsEqualTo(2L);
            count++;
        }

        await Assert.That(count).IsEqualTo(1);
        await Assert.That(string.Join(",", opened)).IsEqualTo("list,manifest");
    }

    /// <summary>Supplies deterministic manifest records.</summary>
    /// <param name="stream">Resolver stream.</param>
    /// <param name="token">Cancellation signal.</param>
    /// <returns>Records.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Records(Stream stream, CancellationToken token)
    {
        using var reader = new StreamReader(stream, leaveOpen: true);
        var key = await reader.ReadToEndAsync(token);
        if (key == "list")
        {
            yield return new Dictionary<string, object?> { ["manifest_path"] = "manifest", ["content"] = 0 };
            yield break;
        }

        yield return new Dictionary<string, object?>
        {
            ["status"] = 1,
            ["data_file"] = new Dictionary<string, object?> { ["content"] = 0, ["file_path"] = "data.parquet", ["file_format"] = "PARQUET", ["record_count"] = 2L, ["file_size_in_bytes"] = 100L },
        };
    }

    /// <summary>Creates caller-owned UTF-8 fixture streams.</summary>
    /// <param name="text">Contents.</param>
    /// <returns>Stream.</returns>
    private static MemoryStream Json(string text) => new(Encoding.UTF8.GetBytes(text));
}
