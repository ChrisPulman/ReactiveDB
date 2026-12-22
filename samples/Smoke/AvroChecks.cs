// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if FULL_RELEASE
using ReactiveDB;

namespace Smoke;

/// <summary>Exercises Avro container writing in the native package consumer.</summary>
internal static class AvroChecks
{
    /// <summary>Round trips maps, symbols and fixed bytes through both codecs and multiple blocks.</summary>
    /// <returns>Whether all decoded records retain their values.</returns>
    internal static async Task<bool> VerifyAsync()
    {
        const string schema = """
            {"type":"record","name":"Sample","fields":[
              {"name":"labels","type":{"type":"map","values":"long"}},
              {"name":"state","type":{"type":"enum","name":"State","symbols":["Ready","Done"]}},
              {"name":"key","type":{"type":"fixed","name":"Key","size":2}}]}
            """;
        const long expectedCount = 42L;
        const string labels = "labels";
        const string state = "state";
        byte[] firstKey = [0, byte.MaxValue];
        byte[] secondKey = [1, 0];
        var metadata = new Dictionary<string, object?> { ["count"] = expectedCount };
        IReadOnlyDictionary<string, object?>[] rows =
        [
            new Dictionary<string, object?> { [labels] = metadata, [state] = "Done", ["key"] = firstKey },
            new Dictionary<string, object?> { [labels] = new Dictionary<string, object?>(), [state] = "Ready", ["key"] = secondKey },
        ];
        foreach (var deflate in new[] { false, true })
        {
            await using var stream = new MemoryStream();
            await AvroFile.WriteAsync(stream, schema, rows.ToAsyncEnumerable(), deflate, recordsPerBlock: 1, CancellationToken.None).ConfigureAwait(false);
            stream.Position = 0;
            var decoded = await AvroFile.ReadAsync(stream, CancellationToken.None).ToArrayAsync().ConfigureAwait(false);
            if (decoded.Length != rows.Length || decoded[0][state] is not "Done" || decoded[1][state] is not "Ready")
            {
                return false;
            }

            var first = (IReadOnlyDictionary<string, object?>)decoded[0][labels]!;
            var second = (IReadOnlyDictionary<string, object?>)decoded[1][labels]!;
            if (first["count"] is not expectedCount || second.Count != 0
                || !firstKey.AsSpan().SequenceEqual((byte[])decoded[0]["key"]!)
                || !secondKey.AsSpan().SequenceEqual((byte[])decoded[1]["key"]!))
            {
                return false;
            }
        }

        return true;
    }
}
#endif
