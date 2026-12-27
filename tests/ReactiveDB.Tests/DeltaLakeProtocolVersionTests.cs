// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Exercises protocol compatibility during transaction log replay.</summary>
public sealed class DeltaLakeProtocolVersionTests
{
    /// <summary>Version of the single fixture commit.</summary>
    private const long InitialVersion = 0;

    /// <summary>Number of files in the fixture snapshot.</summary>
    private const int ExpectedFileCount = 1;

    /// <summary>File added by the fixture commit.</summary>
    private const string ActiveFile = "data.parquet";

    /// <summary>Valid metadata and file action following the protocol.</summary>
    private const string Actions = "\n{\"metaData\":{\"format\":{\"provider\":\"parquet\"},\"partitionColumns\":[],\"configuration\":{}}}\n"
        + "{\"add\":{\"path\":\"data.parquet\"}}";

    /// <summary>Replays supported legacy and feature-based protocols.</summary>
    /// <param name="protocol">Protocol action JSON.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("{\"protocol\":{\"minReaderVersion\":1,\"minWriterVersion\":1}}")]
    [Arguments("{\"protocol\":{\"minReaderVersion\":1,\"minWriterVersion\":2}}")]
    [Arguments("{\"protocol\":{\"minReaderVersion\":1,\"minWriterVersion\":3}}")]
    [Arguments("{\"protocol\":{\"minReaderVersion\":1,\"minWriterVersion\":4}}")]
    [Arguments("{\"protocol\":{\"minReaderVersion\":1,\"minWriterVersion\":5}}")]
    [Arguments("{\"protocol\":{\"minReaderVersion\":1,\"minWriterVersion\":6}}")]
    [Arguments("{\"protocol\":{\"minReaderVersion\":1,\"minWriterVersion\":7,\"writerFeatures\":[\"appendOnly\"]}}")]
    [Arguments("{\"protocol\":{\"minReaderVersion\":2,\"minWriterVersion\":5}}")]
    [Arguments("{\"protocol\":{\"minReaderVersion\":2,\"minWriterVersion\":6}}")]
    [Arguments("{\"protocol\":{\"minReaderVersion\":2,\"minWriterVersion\":7,\"writerFeatures\":[\"columnMapping\"]}}")]
    [Arguments("{\"protocol\":{\"minReaderVersion\":3,\"minWriterVersion\":7,\"readerFeatures\":[],\"writerFeatures\":[]}}")]
    [Arguments("{\"protocol\":{\"minReaderVersion\":3,\"minWriterVersion\":7,\"readerFeatures\":[\"timestampNtz\"],\"writerFeatures\":[\"timestampNtz\"]}}")]
    [Arguments("{\"protocol\":{\"minReaderVersion\":3,\"minWriterVersion\":7,\"readerFeatures\":[\"vacuumProtocolCheck\"],\"writerFeatures\":[\"vacuumProtocolCheck\"]}}")]
    public async Task LoadAsync_SupportedProtocol_ReplaysCommit(string protocol)
    {
        var snapshot = await LoadAsync(protocol);

        await Assert.That(snapshot.Version).IsEqualTo(InitialVersion);
        await Assert.That(snapshot.ActiveFiles.Count).IsEqualTo(ExpectedFileCount);
        await Assert.That(snapshot.ActiveFiles[0]).IsEqualTo(ActiveFile);
    }

    /// <summary>Rejects unsupported versions, missing lists and incompatible reader features.</summary>
    /// <param name="protocol">Unsupported protocol action JSON.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("{\"protocol\":{\"minReaderVersion\":0,\"minWriterVersion\":1}}")]
    [Arguments("{\"protocol\":{\"minReaderVersion\":2,\"minWriterVersion\":4}}")]
    [Arguments("{\"protocol\":{\"minReaderVersion\":2,\"minWriterVersion\":7,\"writerFeatures\":[]}}")]
    [Arguments("{\"protocol\":{\"minReaderVersion\":2,\"minWriterVersion\":7,\"writerFeatures\":[\"columnMapping\",\"deletionVectors\"]}}")]
    [Arguments("{\"protocol\":{\"minReaderVersion\":1,\"minWriterVersion\":7,\"writerFeatures\":[\"columnMapping\"]}}")]
    [Arguments("{\"protocol\":{\"minReaderVersion\":1,\"minWriterVersion\":2,\"readerFeatures\":[]}}")]
    [Arguments("{\"protocol\":{\"minReaderVersion\":4,\"minWriterVersion\":7,\"readerFeatures\":[],\"writerFeatures\":[]}}")]
    [Arguments("{\"protocol\":{\"minReaderVersion\":1,\"minWriterVersion\":0}}")]
    [Arguments("{\"protocol\":{\"minReaderVersion\":1,\"minWriterVersion\":8,\"writerFeatures\":[]}}")]
    [Arguments("{\"protocol\":{\"minReaderVersion\":3,\"minWriterVersion\":6,\"readerFeatures\":[],\"writerFeatures\":[]}}")]
    [Arguments("{\"protocol\":{\"minReaderVersion\":1,\"minWriterVersion\":7}}")]
    [Arguments("{\"protocol\":{\"minReaderVersion\":3,\"minWriterVersion\":7,\"writerFeatures\":[]}}")]
    [Arguments("{\"protocol\":{\"minReaderVersion\":3,\"minWriterVersion\":7,\"readerFeatures\":[]}}")]
    [Arguments("{\"protocol\":{\"minReaderVersion\":3,\"minWriterVersion\":7,\"readerFeatures\":[\"unknownFeature\"],\"writerFeatures\":[]}}")]
    [Arguments("{\"protocol\":{\"minReaderVersion\":3,\"minWriterVersion\":7,\"readerFeatures\":[\"timestampNtz\"],\"writerFeatures\":[]}}")]
    [Arguments("{\"protocol\":{\"minReaderVersion\":3,\"minWriterVersion\":7,\"readerFeatures\":[],\"writerFeatures\":[\"timestampNtz\"]}}")]
    [Arguments("{\"protocol\":{\"minReaderVersion\":3,\"minWriterVersion\":7,\"readerFeatures\":[\"vacuumProtocolCheck\"],\"writerFeatures\":[]}}")]
    public async Task LoadAsync_UnsupportedProtocol_Throws(string protocol) =>
        await Assert.That(async () => await LoadAsync(protocol)).Throws<NotSupportedException>();

    /// <summary>Reader features without an implementation are rejected by name.</summary>
    /// <param name="feature">Feature name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("typeWidening")]
    [Arguments("typeWidening-preview")]
    [Arguments("variantType")]
    [Arguments("variantShredding-preview")]
    [Arguments("catalogManaged")]
    public async Task LoadAsync_UnsupportedFeature_NamesFeature(string feature)
    {
        var protocol = $$$"""{"protocol":{"minReaderVersion":3,"minWriterVersion":7,"readerFeatures":["{{{feature}}}"],"writerFeatures":["{{{feature}}}"]}}""";

        await Assert.That(async () => await LoadAsync(protocol)).Throws<NotSupportedException>().WithMessageContaining($"'{feature}'");
    }

    /// <summary>Loads a single in-memory transaction log through the public replay API.</summary>
    /// <param name="protocol">Protocol action JSON.</param>
    /// <returns>The replayed snapshot.</returns>
    private static Task<DeltaLakeSnapshot> LoadAsync(string protocol)
    {
        var bytes = Encoding.UTF8.GetBytes(protocol + Actions);
        ValueTask<Stream> Resolve(string _, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            return ValueTask.FromResult<Stream>(new MemoryStream(bytes, false));
        }

        return DeltaLakeSnapshot.LoadAsync(InitialVersion, Resolve, CancellationToken.None);
    }
}
