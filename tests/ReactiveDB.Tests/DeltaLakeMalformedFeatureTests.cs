// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Exercises malformed Delta protocol actions during log replay.</summary>
public sealed class DeltaLakeMalformedFeatureTests
{
    /// <summary>A valid metadata action prevents an incomplete snapshot from masking protocol errors.</summary>
    private const string Metadata = "{\"metaData\":{\"format\":{\"provider\":\"parquet\"},\"partitionColumns\":[],\"configuration\":{}}}";

    /// <summary>The log version under test.</summary>
    private const long InitialVersion = 0;

    /// <summary>Rejects malformed protocol payloads, versions and feature lists.</summary>
    /// <param name="protocol">Malformed protocol JSON value.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("{\"minReaderVersion\":1,\"minWriterVersion\":2,\"readerFeatures\":{}}")]
    [Arguments("{\"minReaderVersion\":1,\"minWriterVersion\":2,\"writerFeatures\":null}")]
    [Arguments("{\"minReaderVersion\":1,\"minWriterVersion\":2,\"readerFeatures\":[\"\"]}")]
    [Arguments("{\"minReaderVersion\":1,\"minWriterVersion\":2,\"writerFeatures\":[\"  \"]}")]
    [Arguments("{\"minReaderVersion\":1,\"minWriterVersion\":2,\"readerFeatures\":[\"feature\",\"feature\"]}")]
    [Arguments("{\"minReaderVersion\":1,\"minWriterVersion\":2,\"writerFeatures\":[\"feature\",\"feature\"]}")]
    [Arguments("{\"minReaderVersion\":1,\"minWriterVersion\":2,\"readerFeatures\":[1]}")]
    [Arguments("{\"minReaderVersion\":1,\"minWriterVersion\":2,\"writerFeatures\":[null]}")]
    [Arguments("{\"minWriterVersion\":2}")]
    [Arguments("{\"minReaderVersion\":1}")]
    [Arguments("{\"minReaderVersion\":\"1\",\"minWriterVersion\":2}")]
    [Arguments("{\"minReaderVersion\":1,\"minWriterVersion\":null}")]
    [Arguments("{\"minReaderVersion\":1.5,\"minWriterVersion\":2}")]
    [Arguments("{\"minReaderVersion\":1,\"minWriterVersion\":2.5}")]
    [Arguments("{\"minReaderVersion\":2147483648,\"minWriterVersion\":2}")]
    [Arguments("{\"minReaderVersion\":1,\"minWriterVersion\":2147483648}")]
    [Arguments("null")]
    [Arguments("[]")]
    [Arguments("\"protocol\"")]
    [Arguments("1")]
    public async Task LoadAsync_MalformedProtocol_ThrowsFormatException(string protocol)
    {
        var bytes = Encoding.UTF8.GetBytes($"{{\"protocol\":{protocol}}}\n{Metadata}");
        ValueTask<Stream> Resolve(string _, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            return ValueTask.FromResult<Stream>(new MemoryStream(bytes, false));
        }

        await Assert.That(async () => await DeltaLakeSnapshot.LoadAsync(InitialVersion, Resolve, CancellationToken.None)).Throws<FormatException>();
    }
}
