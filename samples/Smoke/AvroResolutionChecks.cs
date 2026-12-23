// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if FULL_RELEASE
using ReactiveDB;

namespace Smoke;

/// <summary>Checks Avro reader-schema resolution in the Native AOT smoke application.</summary>
internal static class AvroResolutionChecks
{
    /// <summary>Writer schema with a field omitted by the reader.</summary>
    private const string WriterSchema = """
        {"type":"record","name":"Before","fields":[
          {"name":"id","type":"int"},
          {"name":"discarded","type":"string"}]}
        """;

    /// <summary>Reader schema renames the record and field, promotes its type and adds a default.</summary>
    private const string ReaderSchema = """
        {"type":"record","name":"After","aliases":["Before"],"fields":[
          {"name":"status","type":"string","default":"ready"},
          {"name":"identifier","aliases":["id"],"type":{"type":"long","logicalType":"timestamp-millis"}}]}
        """;

    /// <summary>Second fixture identifier.</summary>
    private const int SecondId = 7;

    /// <summary>Number of fixture records.</summary>
    private const int RecordCount = 2;

    /// <summary>Writer field deliberately excluded by the reader schema.</summary>
    private const string DiscardedField = "discarded";

    /// <summary>Exports records and resolves them using only the public physical-value APIs.</summary>
    /// <returns>Whether aliases, promotion, defaults and field omission work together.</returns>
    internal static async Task<bool> VerifyAsync()
    {
        IReadOnlyDictionary<string, object?>[] rows =
        [
            new Dictionary<string, object?> { ["id"] = 1, [DiscardedField] = "not projected" },
            new Dictionary<string, object?> { ["id"] = SecondId, [DiscardedField] = "also omitted" },
        ];
        await using var stream = new MemoryStream();
        await AvroFile.WriteAsync(stream, WriterSchema, rows.ToAsyncEnumerable(), AvroCodec.Deflate, 1, CancellationToken.None).ConfigureAwait(false);
        stream.Position = 0;
        var resolved = await AvroFile.ReadResolvedAsync(stream, ReaderSchema, CancellationToken.None).ToArrayAsync().ConfigureAwait(false);
        if (resolved.Length != RecordCount || !stream.CanRead)
        {
            return false;
        }

        if (!CheckRows(resolved))
        {
            return false;
        }

        return await CheckLogicalAsync(stream).ConfigureAwait(false);
    }

    /// <summary>Verifies promoted values, field aliases and missing defaults.</summary>
    /// <param name="resolved">Rows decoded from separate compressed blocks.</param>
    /// <returns>Whether both rows match the requested reader schema.</returns>
    private static bool CheckRows(IReadOnlyDictionary<string, object?>[] resolved)
    {
        for (var index = 0; index < resolved.Length; index++)
        {
            var expected = index == 0 ? 1L : SecondId;
            if (resolved[index].Count != RecordCount
                || !resolved[index].TryGetValue("identifier", out var id) || id is not long actual || actual != expected
                || !resolved[index].TryGetValue("status", out var status) || status is not "ready"
                || resolved[index].ContainsKey(DiscardedField))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Checks reader timestamp annotations after integer promotion and record resolution.</summary>
    /// <param name="stream">Reusable physical object-container stream.</param>
    /// <returns>Whether logical values retain UTC instants and reader defaults.</returns>
    private static async Task<bool> CheckLogicalAsync(MemoryStream stream)
    {
        stream.Position = 0;
        var logical = await AvroFile.ReadResolvedLogicalAsync(stream, ReaderSchema, CancellationToken.None).ToArrayAsync().ConfigureAwait(false);
        if (logical.Length != RecordCount)
        {
            return false;
        }

        for (var index = 0; index < logical.Length; index++)
        {
            var expected = DateTime.UnixEpoch.AddMilliseconds(index == 0 ? 1L : SecondId);
            if (!logical[index].TryGetValue("identifier", out var value) || value is not DateTime { Kind: DateTimeKind.Utc } timestamp
                || timestamp != expected
                || !logical[index].TryGetValue("status", out var status) || status is not "ready"
                || logical[index].ContainsKey(DiscardedField))
            {
                return false;
            }
        }

        return stream.CanRead;
    }
}
#endif
