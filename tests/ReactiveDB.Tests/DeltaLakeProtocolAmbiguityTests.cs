// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Exercises ambiguous Delta protocol actions through snapshot loading.</summary>
public sealed class DeltaLakeProtocolAmbiguityTests
{
    /// <summary>Duplicate reader version using identical names.</summary>
    private const string DuplicateReaderVersion = """{"protocol":{"minReaderVersion":1,"minReaderVersion":1,"minWriterVersion":2}}""";

    /// <summary>Duplicate reader version using an escaped name.</summary>
    private const string EscapedReaderVersion = """{"protocol":{"minReaderVersion":1,"minReader\u0056ersion":1,"minWriterVersion":2}}""";

    /// <summary>Duplicate writer version using identical names.</summary>
    private const string DuplicateWriterVersion = """{"protocol":{"minReaderVersion":1,"minWriterVersion":2,"minWriterVersion":2}}""";

    /// <summary>Duplicate writer version using an escaped name.</summary>
    private const string EscapedWriterVersion = """{"protocol":{"minReaderVersion":1,"minWriterVersion":2,"minWriter\u0056ersion":2}}""";

    /// <summary>Duplicate reader features using identical names.</summary>
    private const string DuplicateReaderFeatures = """{"protocol":{"minReaderVersion":1,"minWriterVersion":2,"readerFeatures":[],"readerFeatures":[]}}""";

    /// <summary>Duplicate reader features using an escaped name.</summary>
    private const string EscapedReaderFeatures = """{"protocol":{"minReaderVersion":1,"minWriterVersion":2,"readerFeatures":[],"reader\u0046eatures":[]}}""";

    /// <summary>Duplicate writer features using identical names.</summary>
    private const string DuplicateWriterFeatures = """{"protocol":{"minReaderVersion":1,"minWriterVersion":2,"writerFeatures":[],"writerFeatures":[]}}""";

    /// <summary>Duplicate writer features using an escaped name.</summary>
    private const string EscapedWriterFeatures = """{"protocol":{"minReaderVersion":1,"minWriterVersion":2,"writerFeatures":[],"writer\u0046eatures":[]}}""";

    /// <summary>Valid unpartitioned table metadata.</summary>
    private const string Metadata = """{"metaData":{"format":{"provider":"parquet"},"partitionColumns":[],"configuration":{}}}""";

    /// <summary>Version of the sole commit.</summary>
    private const long InitialVersion = 0;

    /// <summary>Rejects duplicate protocol members after decoding their JSON property names.</summary>
    /// <param name="protocol">A protocol action containing one duplicated member.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(DuplicateReaderVersion)]
    [Arguments(EscapedReaderVersion)]
    [Arguments(DuplicateWriterVersion)]
    [Arguments(EscapedWriterVersion)]
    [Arguments(DuplicateReaderFeatures)]
    [Arguments(EscapedReaderFeatures)]
    [Arguments(DuplicateWriterFeatures)]
    [Arguments(EscapedWriterFeatures)]
    public async Task LoadAsync_DuplicateProtocolMember_ThrowsFormatException(string protocol)
    {
        var bytes = Encoding.UTF8.GetBytes($"{protocol}\n{Metadata}");
        ValueTask<Stream> Resolve(string _, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            return ValueTask.FromResult<Stream>(new MemoryStream(bytes, writable: false));
        }

        await Assert.That(async () => await DeltaLakeSnapshot.LoadAsync(InitialVersion, Resolve, CancellationToken.None)).Throws<FormatException>();
    }
}
