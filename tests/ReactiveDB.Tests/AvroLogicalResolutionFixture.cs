// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Creates and logically resolves single-record Avro containers.</summary>
internal static class AvroLogicalResolutionFixture
{
    /// <summary>Writes a physical record and reads it with a logical reader schema.</summary>
    /// <param name="writer">Writer record schema as JSON.</param>
    /// <param name="reader">Reader record schema as JSON.</param>
    /// <param name="row">Physical record to write.</param>
    /// <returns>The logically resolved record.</returns>
    internal static async Task<IReadOnlyDictionary<string, object?>> ResolveAsync(
        string writer,
        string reader,
        IReadOnlyDictionary<string, object?> row)
    {
        IReadOnlyDictionary<string, object?>[] rows = [row];
        await using var stream = new MemoryStream();
        await AvroFile.WriteAsync(stream, writer, rows.ToAsyncEnumerable(), AvroCodec.None, CancellationToken.None);
        stream.Position = 0;
        return await AvroFile.ReadResolvedLogicalAsync(stream, reader, CancellationToken.None).SingleAsync();
    }

    /// <summary>Resolves a field value through a logical reader schema.</summary>
    /// <param name="writerType">Writer field type as JSON.</param>
    /// <param name="readerType">Reader field type as JSON.</param>
    /// <param name="value">Physical value to write.</param>
    /// <returns>The logically resolved field value.</returns>
    internal static async Task<object?> ValueAsync(string writerType, string readerType, object? value)
    {
        var row = new Dictionary<string, object?> { ["v"] = value };
        var result = await ResolveAsync(Schema(writerType), Schema(readerType), row);
        return result["v"];
    }

    /// <summary>Resolves a logical field absent from the writer using its reader default.</summary>
    /// <param name="readerType">Reader field type as JSON.</param>
    /// <param name="json">Default value as JSON.</param>
    /// <returns>The logically resolved default.</returns>
    internal static async Task<object?> DefaultAsync(string readerType, string json)
    {
        const string writer = """{"type":"record","name":"Data","fields":[]}""";
        var reader = $"{{\"type\":\"record\",\"name\":\"Data\",\"fields\":[{{\"name\":\"v\",\"type\":{readerType},\"default\":{json}}}]}}";
        var result = await ResolveAsync(writer, reader, new Dictionary<string, object?>());
        return result["v"];
    }

    /// <summary>Wraps a raw field type in a named record schema.</summary>
    /// <param name="type">Field type as JSON.</param>
    /// <returns>Record schema as JSON.</returns>
    private static string Schema(string type) => $"{{\"type\":\"record\",\"name\":\"Data\",\"fields\":[{{\"name\":\"v\",\"type\":{type}}}]}}";
}
