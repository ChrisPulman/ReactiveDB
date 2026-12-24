// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if FULL_RELEASE
using ReactiveDB;

namespace Smoke;

/// <summary>Exercises Avro container writing in the native package consumer.</summary>
internal static class AvroChecks
{
    /// <summary>Expected map value.</summary>
    private const long ExpectedCount = 42L;

    /// <summary>Map column name.</summary>
    private const string Labels = "labels";

    /// <summary>Enum column name.</summary>
    private const string State = "state";

    /// <summary>Second enum symbol.</summary>
    private const string Ready = "Ready";

    /// <summary>Round trips maps, symbols, fixed bytes and recursive records through supported codecs.</summary>
    /// <returns>Whether all decoded records retain their values.</returns>
    internal static async Task<bool> VerifyAsync()
    {
        await AvroUnionChecks.VerifyAsync().ConfigureAwait(false);

        if (!await AvroLogicalChecks.VerifyAsync().ConfigureAwait(false)
            || !await AvroResolutionChecks.VerifyAsync().ConfigureAwait(false))
        {
            return false;
        }

        const string schema = """
            {"type":"record","name":"Sample","fields":[
              {"name":"labels","type":{"type":"map","values":"long"}},
              {"name":"state","type":{"type":"enum","name":"State","symbols":["Ready","Done"]}},
              {"name":"key","type":{"type":"fixed","name":"Key","size":2}}]}
            """;
        byte[] firstKey = [0, byte.MaxValue];
        byte[] secondKey = [1, 0];
        var metadata = new Dictionary<string, object?> { ["count"] = ExpectedCount };
        IReadOnlyDictionary<string, object?>[] rows =
        [
            new Dictionary<string, object?> { [Labels] = metadata, [State] = "Done", ["key"] = firstKey },
            new Dictionary<string, object?> { [Labels] = new Dictionary<string, object?>(), [State] = Ready, ["key"] = secondKey },
        ];
        foreach (var deflate in new[] { false, true })
        {
            await using var stream = new MemoryStream();
            await AvroFile.WriteAsync(stream, schema, rows.ToAsyncEnumerable(), deflate, recordsPerBlock: 1, CancellationToken.None).ConfigureAwait(false);
            stream.Position = 0;
            var decoded = await AvroFile.ReadAsync(stream, CancellationToken.None).ToArrayAsync().ConfigureAwait(false);
            if (!CheckRecords(decoded, firstKey, secondKey))
            {
                return false;
            }
        }

        foreach (var codec in new[] { AvroCodec.Snappy, AvroCodec.Zstandard })
        {
            await using var stream = new MemoryStream();
            await AvroFile.WriteAsync(stream, schema, rows.ToAsyncEnumerable(), codec, recordsPerBlock: 1, CancellationToken.None).ConfigureAwait(false);
            stream.Position = 0;
            var decoded = await AvroFile.ReadAsync(stream, CancellationToken.None).ToArrayAsync().ConfigureAwait(false);
            if (!CheckRecords(decoded, firstKey, secondKey))
            {
                return false;
            }
        }

        return await VerifyRecursiveAsync().ConfigureAwait(false)
            && await AvroIndexChecks.VerifyAsync().ConfigureAwait(false);
    }

    /// <summary>Checks decoded map, enum and fixed values.</summary>
    /// <param name="decoded">Decoded records.</param>
    /// <param name="firstKey">Expected first fixed value.</param>
    /// <param name="secondKey">Expected second fixed value.</param>
    /// <returns>Whether the records match the fixture.</returns>
    private static bool CheckRecords(IReadOnlyDictionary<string, object?>[] decoded, byte[] firstKey, byte[] secondKey)
    {
        const int expectedRows = 2;
        if (decoded.Length != expectedRows || decoded[0][State] is not "Done" || decoded[1][State] is not Ready)
        {
            return false;
        }

        var first = (IReadOnlyDictionary<string, object?>)decoded[0][Labels]!;
        var second = (IReadOnlyDictionary<string, object?>)decoded[1][Labels]!;
        return first["count"] is ExpectedCount && second.Count == 0
            && firstKey.AsSpan().SequenceEqual((byte[])decoded[0]["key"]!)
            && secondKey.AsSpan().SequenceEqual((byte[])decoded[1]["key"]!);
    }

    /// <summary>Checks recursive values across separate blocks.</summary>
    /// <returns>Whether all values retain their types and nesting.</returns>
    private static async Task<bool> VerifyRecursiveAsync()
    {
        const string ValueKey = "value";
        const long ChildValue = 2L;
        const long LastValue = 3L;
        const string schema = """
            {"type":"record","name":"Node","namespace":"smoke","fields":[
              {"name":"value","type":"long"},
              {"name":"next","type":["null","smoke.Node"]}]}
            """;
        IReadOnlyDictionary<string, object?>[] rows =
        [
            new Dictionary<string, object?> { [ValueKey] = 1L, ["next"] = new Dictionary<string, object?> { [ValueKey] = ChildValue, ["next"] = null } },
            new Dictionary<string, object?> { [ValueKey] = LastValue, ["next"] = null },
        ];
        foreach (var deflate in new[] { false, true })
        {
            await using var stream = new MemoryStream();
            await AvroFile.WriteAsync(stream, schema, rows.ToAsyncEnumerable(), deflate, recordsPerBlock: 1, CancellationToken.None).ConfigureAwait(false);
            stream.Position = 0;
            var decoded = await AvroFile.ReadAsync(stream, CancellationToken.None).ToArrayAsync().ConfigureAwait(false);
            if (decoded.Length != 2 || decoded[0][ValueKey] is not 1L
                || decoded[0]["next"] is not IReadOnlyDictionary<string, object?> child
                || child[ValueKey] is not ChildValue || child["next"] is not null
                || decoded[1][ValueKey] is not LastValue || decoded[1]["next"] is not null)
            {
                return false;
            }
        }

        return true;
    }
}
#endif
