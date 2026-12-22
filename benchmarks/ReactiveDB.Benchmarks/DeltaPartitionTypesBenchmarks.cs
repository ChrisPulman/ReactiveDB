// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures mixed binary, wide decimal, and local timestamp partition snapshots.</summary>
[MemoryDiagnoser]
[DebuggerDisplay("Delta mixed partition types")]
public class DeltaPartitionTypesBenchmarks
{
    /// <summary>Number of active partition files.</summary>
    private const int FileCount = 100;

    /// <summary>Serialized commit used by each load.</summary>
    private byte[] _log = [];

    /// <summary>Snapshot used for partition retrieval.</summary>
    private DeltaLakeSnapshot _snapshot = null!;

    /// <summary>Creates a feature-enabled in-memory transaction log.</summary>
    /// <returns>Setup completion.</returns>
    [GlobalSetup]
    public async Task Setup()
    {
        const string schema = """
            {"type":"struct","fields":[{"name":"p","type":"binary","nullable":true,"metadata":{}},{"name":"q","type":"decimal(38,8)","nullable":true,"metadata":{}},{"name":"t","type":"timestamp_ntz","nullable":true,"metadata":{}}]}
            """;
        var log = new StringBuilder();
        _ = log.AppendLine("""{"protocol":{"minReaderVersion":3,"minWriterVersion":7,"readerFeatures":["timestampNtz"],"writerFeatures":["timestampNtz"]}}""");
        var encoded = JsonEncodedText.Encode(schema).ToString();
        _ = log.AppendLine($$$$"""{"metaData":{"format":{"provider":"parquet"},"partitionColumns":["p","q","t"],"schemaString":"{{{{encoded}}}}"}}""");
        for (var index = 0; index < FileCount; index++)
        {
            var id = index.ToString(CultureInfo.InvariantCulture);
            const string Values = """{"p":"\u0000\u007f\u0080\u00ff","q":"123456789012345678901234567890.12345678","t":"2026-01-02 03:04:05.123456"}""";
            _ = log.AppendLine($$$$"""{"add":{"path":"part-{{{{id}}}}.parquet","partitionValues":{{{{Values}}}}}}""");
        }

        _log = Encoding.UTF8.GetBytes(log.ToString());
        _snapshot = await LoadAsync();
    }

    /// <summary>Loads and binds all mixed partition values from memory.</summary>
    /// <returns>The loaded snapshot.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<DeltaLakeSnapshot> LoadAsync() => DeltaLakeSnapshot.LoadAsync(0, Resolve, CancellationToken.None);

    /// <summary>Retrieves each partition map, including defensive binary copies.</summary>
    /// <returns>The number of retrieved partition values.</returns>
    [Benchmark]
    public int RetrieveMixedPartitions()
    {
        var count = 0;
        foreach (var path in _snapshot.ActiveFiles)
        {
            count += _snapshot.GetPartitionValues(path).Count;
        }

        return count;
    }

    /// <summary>Opens the serialized in-memory commit.</summary>
    /// <param name="path">Requested log path.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <returns>An independently disposable stream.</returns>
    private ValueTask<Stream> Resolve(string path, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.FromResult<Stream>(new MemoryStream(_log, writable: false));
    }
}
