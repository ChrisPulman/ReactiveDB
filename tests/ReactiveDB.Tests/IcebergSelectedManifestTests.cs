// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Traverses live files from selected history and named references.</summary>
public sealed class IcebergSelectedManifestTests
{
    /// <summary>List containing data and deletes.</summary>
    private const string MixedList = "mixed-list";

    /// <summary>Manifest path key.</summary>
    private const string ManifestPath = "manifest_path";

    /// <summary>Manifest kind key.</summary>
    private const string Content = "content";

    /// <summary>Instant between commits.</summary>
    private const int QueryTime = 1500;

    /// <summary>Byte length in the fixture.</summary>
    private const long FileSize = 10L;

    /// <summary>Removed entry status.</summary>
    private const int Removed = 2;

    /// <summary>Selects an older snapshot through history or a tag before resolving its manifests.</summary>
    /// <param name="useTag">Whether to select the named tag.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task TraversesSelectedSnapshot(bool useTag)
    {
        await using var metadata = Json("""
            {"format-version":2,"current-snapshot-id":2,
             "refs":{"release":{"snapshot-id":1,"type":"tag"}},
             "snapshot-log":[{"timestamp-ms":1000,"snapshot-id":1},{"timestamp-ms":2000,"snapshot-id":2}],
             "snapshots":[{"snapshot-id":1,"timestamp-ms":1000,"manifest-list":"selected-list"},
                          {"snapshot-id":2,"timestamp-ms":2000,"manifest-list":"current-list"}]}
            """);
        var snapshot = useTag
            ? await IcebergTable.ReadReferenceAsync(metadata, "release", CancellationToken.None)
            : await IcebergTable.ReadSnapshotAtAsync(metadata, DateTimeOffset.FromUnixTimeMilliseconds(QueryTime), CancellationToken.None);
        await Assert.That(snapshot).IsNotNull();
        await Assert.That(snapshot!.SnapshotId).IsEqualTo(1L);
        var opened = new List<string>();
        ValueTask<Stream> Resolve(string key, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            opened.Add(key);
            return ValueTask.FromResult<Stream>(Json(key));
        }

        var paths = new List<string>();
        await foreach (var file in IcebergTable.ReadDataFilesAsync(snapshot!, Resolve, Records, CancellationToken.None))
        {
            paths.Add(file.Path);
        }

        await Assert.That(string.Join(",", opened)).IsEqualTo("selected-list,selected-manifest");
        await Assert.That(string.Join(",", paths)).IsEqualTo("live.parquet");
        await Assert.That(metadata.CanRead).IsTrue();
    }

    /// <summary>A later delete manifest invalidates even the first result of a data manifest.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsLateDeletesBeforeOpeningAnyDataManifest()
    {
        var snapshot = new IcebergSnapshot(1, MixedList, null);
        var opened = new List<string>();
        ValueTask<Stream> Resolve(string key, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            opened.Add(key);
            return ValueTask.FromResult<Stream>(Json(key));
        }

        var files = IcebergTable.ReadDataFilesAsync(snapshot, Resolve, Records, CancellationToken.None);
        await using var cursor = files.GetAsyncEnumerator();
        await Assert.That(async () => await cursor.MoveNextAsync()).Throws<NotSupportedException>();
        await Assert.That(string.Join(",", opened)).IsEqualTo(MixedList);
    }

    /// <summary>Decodes caller-controlled fixtures including a deleted entry.</summary>
    /// <param name="stream">Resolved fixture.</param>
    /// <param name="token">Cancellation signal.</param>
    /// <returns>Manifest records.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Records(Stream stream, [EnumeratorCancellation] CancellationToken token)
    {
        using var reader = new StreamReader(stream, leaveOpen: true);
        var key = await reader.ReadToEndAsync(token);
        if (key == MixedList)
        {
            yield return new Dictionary<string, object?> { [ManifestPath] = "selected-manifest", [Content] = 0 };
            yield return new Dictionary<string, object?> { [ManifestPath] = "delete-manifest", [Content] = 1 };
            yield break;
        }

        if (key == "selected-list")
        {
            yield return new Dictionary<string, object?> { [ManifestPath] = "selected-manifest", [Content] = 0 };
            yield break;
        }

        foreach (var status in new[] { 1, Removed })
        {
            yield return new Dictionary<string, object?>
            {
                ["status"] = status,
                ["data_file"] = new Dictionary<string, object?>
                {
                    [Content] = 0,
                    ["file_path"] = status == 1 ? "live.parquet" : "deleted.parquet",
                    ["file_format"] = "PARQUET",
                    ["record_count"] = 1L,
                    ["file_size_in_bytes"] = FileSize,
                },
            };
        }
    }

    /// <summary>Creates caller-owned fixture streams.</summary>
    /// <param name="text">Fixture contents.</param>
    /// <returns>UTF-8 stream.</returns>
    private static MemoryStream Json(string text) => new(Encoding.UTF8.GetBytes(text));
}
