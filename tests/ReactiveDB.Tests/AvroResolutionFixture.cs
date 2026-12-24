// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Creates and resolves single-record Avro containers.</summary>
internal static class AvroResolutionFixture
{
    /// <summary>Writes a record with one schema and reads it with another.</summary>
    /// <param name="writer">Writer record schema as JSON.</param>
    /// <param name="reader">Reader record schema as JSON.</param>
    /// <param name="row">Record to write.</param>
    /// <returns>The resolved record.</returns>
    internal static async Task<IReadOnlyDictionary<string, object?>> ResolveAsync(
        string writer,
        string reader,
        IReadOnlyDictionary<string, object?> row)
    {
        IReadOnlyDictionary<string, object?>[] rows = [row];
        await using var stream = new MemoryStream();
        await AvroFile.WriteAsync(stream, writer, rows.ToAsyncEnumerable(), AvroCodec.None, CancellationToken.None);
        stream.Position = 0;
        return await AvroFile.ReadResolvedAsync(stream, reader, CancellationToken.None).SingleAsync();
    }

    /// <summary>Resolves a value in the same field of writer and reader records.</summary>
    /// <param name="writerType">Writer field type as JSON.</param>
    /// <param name="readerType">Reader field type as JSON.</param>
    /// <param name="value">Value to write.</param>
    /// <returns>The resolved field value.</returns>
    internal static async Task<object?> ValueAsync(string writerType, string readerType, object? value)
    {
        var row = new Dictionary<string, object?> { ["v"] = value };
        var result = await ResolveAsync(Schema(writerType), Schema(readerType), row);
        return result["v"];
    }

    /// <summary>Wraps a raw field type in a named record schema.</summary>
    /// <param name="type">Field type as JSON.</param>
    /// <returns>Record schema as JSON.</returns>
    private static string Schema(string type) => $"{{\"type\":\"record\",\"name\":\"Data\",\"fields\":[{{\"name\":\"v\",\"type\":{type}}}]}}";
}
