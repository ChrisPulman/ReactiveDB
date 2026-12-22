// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using System.Text.Json;

namespace ReactiveDB.Tests;

/// <summary>Creates version-zero Delta transaction log snapshots for partition tests.</summary>
internal static class DeltaLakeFixture
{
    /// <summary>Creates a snapshot with one partition column and one data file.</summary>
    /// <param name="type">Delta schema type of the partition column.</param>
    /// <param name="value">Partition value, or <see langword="null"/> for a null partition.</param>
    /// <returns>A task yielding the replayed snapshot.</returns>
    internal static Task<DeltaLakeSnapshot> LoadAsync(string type, string? value)
    {
        var escapedType = JsonEncodedText.Encode(type).ToString();
        var schema = $$$$"""{"type":"struct","fields":[{"name":"p","type":"{{{{escapedType}}}}","nullable":true,"metadata":{}}]}""";
        var escapedSchema = JsonEncodedText.Encode(schema).ToString();
        var partition = value is null ? "null" : $"\"{JsonEncodedText.Encode(value)}\"";
        var actions = $$$$"""
            {"metaData":{"format":{"provider":"parquet"},"schemaString":"{{{{escapedSchema}}}}","partitionColumns":["p"],"configuration":{}}}
            {"add":{"path":"a.parquet","partitionValues":{"p":{{{{partition}}}}}}}
            """;
        return ReplayAsync(actions);
    }

    /// <summary>Replays caller-supplied actions after a valid protocol action.</summary>
    /// <param name="actions">Newline-delimited actions, including the metadata action.</param>
    /// <returns>A task yielding the replayed snapshot.</returns>
    internal static Task<DeltaLakeSnapshot> ReplayAsync(string actions)
    {
        var bytes = Encoding.UTF8.GetBytes($"{{\"protocol\":{{\"minReaderVersion\":1,\"minWriterVersion\":2}}}}\n{actions}");
        ValueTask<Stream> Resolve(string _, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            return ValueTask.FromResult<Stream>(new MemoryStream(bytes, false));
        }

        return DeltaLakeSnapshot.LoadAsync(0, Resolve, CancellationToken.None);
    }
}
