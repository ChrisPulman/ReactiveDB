// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;

namespace ReactiveDB.Tests;

/// <summary>Creates version-zero Delta transaction log snapshots for partition tests.</summary>
internal static class DeltaLakeFixture
{
    /// <summary>Feature protocol used for unzoned timestamps.</summary>
    private const string NtzProtocol = """{"protocol":{"minReaderVersion":3,"minWriterVersion":7,"readerFeatures":["timestampNtz"],"writerFeatures":["timestampNtz"]}}""";

    /// <summary>Creates a snapshot with an unzoned timestamp.</summary>
    /// <param name="value">Partition value.</param>
    /// <returns>The replayed snapshot.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Task<DeltaLakeSnapshot> LoadNtzAsync(string? value) => LoadAsync("timestamp_ntz", value, NtzProtocol);

    /// <summary>Creates a snapshot with one partition column and one data file.</summary>
    /// <param name="type">Delta schema type of the partition column.</param>
    /// <param name="value">Partition value, or <see langword="null"/> for a null partition.</param>
    /// <param name="protocol">Optional protocol override.</param>
    /// <returns>A task yielding the replayed snapshot.</returns>
    internal static Task<DeltaLakeSnapshot> LoadAsync(string type, string? value, string? protocol = null)
    {
        var escapedType = JsonEncodedText.Encode(type).ToString();
        var schema = $$$$"""{"type":"struct","fields":[{"name":"p","type":"{{{{escapedType}}}}","nullable":true,"metadata":{}}]}""";
        var escapedSchema = JsonEncodedText.Encode(schema).ToString();
        var partition = value is null ? "null" : $"\"{JsonEncodedText.Encode(value)}\"";
        var actions = $$$$"""
            {"metaData":{"format":{"provider":"parquet"},"schemaString":"{{{{escapedSchema}}}}","partitionColumns":["p"],"configuration":{}}}
            {"add":{"path":"a.parquet","partitionValues":{"p":{{{{partition}}}}}}}
            """;
        return ReplayAsync(actions, protocol);
    }

    /// <summary>Replays caller-supplied actions after a valid protocol action.</summary>
    /// <param name="actions">Newline-delimited actions, including the metadata action.</param>
    /// <param name="protocol">Optional protocol override.</param>
    /// <returns>A task yielding the replayed snapshot.</returns>
    internal static Task<DeltaLakeSnapshot> ReplayAsync(string actions, string? protocol = null)
    {
        protocol ??= """{"protocol":{"minReaderVersion":1,"minWriterVersion":2}}""";
        var bytes = Encoding.UTF8.GetBytes($"{protocol}\n{actions}");
        ValueTask<Stream> Resolve(string _, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            return ValueTask.FromResult<Stream>(new MemoryStream(bytes, false));
        }

        return DeltaLakeSnapshot.LoadAsync(0, Resolve, CancellationToken.None);
    }
}
