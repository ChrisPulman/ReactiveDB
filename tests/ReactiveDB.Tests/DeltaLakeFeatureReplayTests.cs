// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Verifies timestamp feature requirements at each transaction boundary.</summary>
public sealed class DeltaLakeFeatureReplayTests
{
    /// <summary>Initial transaction version.</summary>
    private const long InitialVersion = 0;

    /// <summary>Following transaction version.</summary>
    private const long NextVersion = 1;

    /// <summary>Legacy protocol without table features.</summary>
    private const string LegacyProtocol = """{"protocol":{"minReaderVersion":1,"minWriterVersion":2}}""";

    /// <summary>Protocol declaring timestamp without time zone support.</summary>
    private const string FeatureProtocol = """{"protocol":{"minReaderVersion":3,"minWriterVersion":7,"readerFeatures":["timestampNtz"],"writerFeatures":["timestampNtz"]}}""";

    /// <summary>Schema requiring timestamp without time zone support.</summary>
    private const string TimestampMetadata = """
        {"metaData":{"format":{"provider":"parquet"},"partitionColumns":["stamp"],"schemaString":"{\"type\":\"struct\",\"fields\":[{\"name\":\"stamp\",\"type\":\"timestamp_ntz\",\"nullable\":true,\"metadata\":{}}]}","configuration":{}}}
        """;

    /// <summary>Initial schema with no feature requirements.</summary>
    private const string EmptyMetadata = """{"metaData":{"format":{"provider":"parquet"},"partitionColumns":[],"configuration":{}}}""";

    /// <summary>Null partition addition still requires the schema feature.</summary>
    private const string NullAdd = """{"add":{"path":"data.parquet","partitionValues":{"stamp":null}}}""";

    /// <summary>Metadata can precede its enabling protocol within one transaction.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task MetadataBeforeProtocolInInitialCommitIsSupported()
    {
        var snapshot = await LoadAsync(InitialVersion, [string.Join('\n', TimestampMetadata, FeatureProtocol, NullAdd)]);
        await Assert.That(snapshot.Version).IsEqualTo(InitialVersion);
        await Assert.That(snapshot.GetPartitionValues("data.parquet")["stamp"]).IsNull();
    }

    /// <summary>A later transaction can upgrade protocol after declaring its new schema.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task LaterCommitCanDeclareMetadataBeforeProtocolUpgrade()
    {
        var snapshot = await LoadAsync(
            NextVersion,
            [string.Join('\n', LegacyProtocol, EmptyMetadata), string.Join('\n', TimestampMetadata, NullAdd, FeatureProtocol)]);
        await Assert.That(snapshot.Version).IsEqualTo(NextVersion);
        await Assert.That(snapshot.GetPartitionValues("data.parquet")["stamp"]).IsNull();
    }

    /// <summary>A future upgrade cannot legitimize an invalid earlier schema, even with null values.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task FutureUpgradeDoesNotRepairEarlierUnsupportedNullPartition() =>
        await Assert.That(static () => LoadAsync(
            NextVersion,
            [string.Join('\n', LegacyProtocol, TimestampMetadata, NullAdd), FeatureProtocol])).Throws<NotSupportedException>();

    /// <summary>Retained metadata must remain compatible when a later transaction downgrades protocol.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ProtocolDowngradeRevalidatesUnchangedTimestampSchema() =>
        await Assert.That(static () => LoadAsync(
            NextVersion,
            [string.Join('\n', FeatureProtocol, TimestampMetadata, NullAdd), LegacyProtocol])).Throws<NotSupportedException>();

    /// <summary>Loads contiguous in-memory transaction logs through the public snapshot API.</summary>
    /// <param name="version">Inclusive snapshot version.</param>
    /// <param name="commits">Ordered transaction contents.</param>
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
