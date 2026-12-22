// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Verifies partition state across independent transaction-log snapshots.</summary>
public sealed class DeltaLakePartitionReplayTests
{
    /// <summary>The initial transaction version.</summary>
    private const long InitialVersion = 0;

    /// <summary>The removal transaction version.</summary>
    private const long RemovalVersion = 1;

    /// <summary>The replacement transaction version.</summary>
    private const long ReplacementVersion = 2;

    /// <summary>The number of active files after an addition.</summary>
    private const int OneFile = 1;

    /// <summary>The number of active files after removal.</summary>
    private const int NoFiles = 0;

    /// <summary>The partition column.</summary>
    private const string Site = "site";

    /// <summary>The original site partition value.</summary>
    private const string OriginalSite = "north";

    /// <summary>The reused data path.</summary>
    private const string DataPath = "data.parquet";

    /// <summary>Supported protocol action.</summary>
    private const string Protocol = "{\"protocol\":{\"minReaderVersion\":1,\"minWriterVersion\":2}}";

    /// <summary>Partitioned metadata containing a Spark struct schema.</summary>
    private const string Metadata = """
        {"metaData":{"format":{"provider":"parquet"},"partitionColumns":["site"],"schemaString":"{\"type\":\"struct\",\"fields\":[{\"name\":\"site\",\"type\":\"string\",\"nullable\":true,\"metadata\":{}}]}","configuration":{}}}
        """;

    /// <summary>Initial partition addition.</summary>
    private const string OriginalAdd = """
        {"add":{"path":"data.parquet","partitionValues":{"site":"north"}}}
        """;

    /// <summary>Replaying removal and replacement preserves each version's partition state.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ReaddedPathUsesNewPartitionWithoutChangingEarlierSnapshot()
    {
        string[] commits =
        [
            string.Join('\n', Protocol, Metadata, OriginalAdd),
            """{"remove":{"path":"data.parquet"}}""",
            """{"add":{"path":"data.parquet","partitionValues":{"site":"south"}}}""",
        ];
        var original = await LoadAsync(InitialVersion, commits);
        var removed = await LoadAsync(RemovalVersion, commits);
        var replacement = await LoadAsync(ReplacementVersion, commits);

        await Assert.That(original.ActiveFiles.Count).IsEqualTo(OneFile);
        await Assert.That(original.ActiveFiles[NoFiles]).IsEqualTo(DataPath);
        await Assert.That(original.GetPartitionValues(DataPath)[Site]).IsEqualTo(OriginalSite);
        await Assert.That(removed.ActiveFiles.Count).IsEqualTo(NoFiles);
        await Assert.That(() => removed.GetPartitionValues(DataPath)).Throws<KeyNotFoundException>();
        await Assert.That(replacement.ActiveFiles.Count).IsEqualTo(OneFile);
        await Assert.That(replacement.ActiveFiles[NoFiles]).IsEqualTo(DataPath);
        await Assert.That(replacement.GetPartitionValues(DataPath)[Site]).IsEqualTo("south");
        await Assert.That(original.GetPartitionValues(DataPath)[Site]).IsEqualTo(OriginalSite);

        var reloadedOriginal = await LoadAsync(InitialVersion, commits);
        await Assert.That(reloadedOriginal.GetPartitionValues(DataPath)[Site]).IsEqualTo(OriginalSite);
    }

    /// <summary>Initial additions can precede schema and protocol actions within the same commit.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task InitialAddBeforeMetadataRetainsPartitionValues()
    {
        string[] commits = [string.Join('\n', OriginalAdd, Metadata, Protocol)];
        var snapshot = await LoadAsync(InitialVersion, commits);
        await Assert.That(snapshot.ActiveFiles.Count).IsEqualTo(OneFile);
        await Assert.That(snapshot.ActiveFiles[NoFiles]).IsEqualTo(DataPath);
        await Assert.That(snapshot.GetPartitionValues(DataPath)[Site]).IsEqualTo(OriginalSite);
    }

    /// <summary>Loads a snapshot from in-memory contiguous JSON commits.</summary>
    /// <param name="version">Inclusive transaction version.</param>
    /// <param name="commits">Transaction contents in version order.</param>
    /// <returns>The loaded snapshot.</returns>
    private static Task<DeltaLakeSnapshot> LoadAsync(long version, string[] commits)
    {
        var resources = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var index = 0; index < commits.Length; index++)
        {
            resources.Add($"_delta_log/{index.ToString("D20", CultureInfo.InvariantCulture)}.json", commits[index]);
        }

        ValueTask<Stream> Resolve(string path, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            return ValueTask.FromResult<Stream>(new MemoryStream(Encoding.UTF8.GetBytes(resources[path]), false));
        }

        return DeltaLakeSnapshot.LoadAsync(version, Resolve, CancellationToken.None);
    }
}
