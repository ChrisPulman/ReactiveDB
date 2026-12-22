// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if FULL_RELEASE
using System.Numerics;
using ReactiveDB;

namespace Smoke;

/// <summary>Exercises opt-in typed Avro logical values in the Native AOT package consumer.</summary>
internal static class AvroLogicalChecks
{
    /// <summary>Checks typed logical writing and reading alongside physical decoding.</summary>
    /// <returns>Whether logical values and underlying physical representations match.</returns>
    internal static async Task<bool> VerifyAsync()
    {
        const int decimalCoefficient = 12_345;
        const int decimalScale = 2;
        const int durationBytes = 12;
        const int recordsPerBlock = 1;
        const uint durationDays = 2;
        const uint durationMilliseconds = 3;
        const string dateField = "date";
        const string timestampField = "timestamp";
        const string durationField = "duration";
        const string schema = """
            {"type":"record","name":"LogicalSmoke","fields":[
              {"name":"date","type":{"type":"int","logicalType":"date"}},
              {"name":"timestamp","type":{"type":"long","logicalType":"timestamp-micros"}},
              {"name":"uuid","type":{"type":"string","logicalType":"uuid"}},
              {"name":"decimal","type":{"type":"bytes","logicalType":"decimal","precision":8,"scale":2}},
              {"name":"duration","type":{"type":"fixed","name":"Duration","size":12,"logicalType":"duration"}},
              {"name":"nanos","type":{"type":"long","logicalType":"timestamp-nanos"}}]}
            """;
        var expected = new Dictionary<string, object?>
        {
            [dateField] = DateOnly.FromDateTime(DateTime.UnixEpoch),
            [timestampField] = DateTime.UnixEpoch,
            ["uuid"] = Guid.Parse("00112233-4455-6677-8899-aabbccddeeff"),
            ["decimal"] = new AvroDecimal(new BigInteger(decimalCoefficient), decimalScale),
            [durationField] = new AvroDuration(1, durationDays, durationMilliseconds),
            ["nanos"] = new AvroNanoseconds(-1),
        };
        IReadOnlyDictionary<string, object?>[] input = [expected];
        await using var stream = new MemoryStream();
        await AvroFile.WriteLogicalAsync(stream, schema, input.ToAsyncEnumerable(), AvroCodec.None, recordsPerBlock, CancellationToken.None).ConfigureAwait(false);
        stream.Position = 0;
        var decoded = await AvroFile.ReadLogicalAsync(stream, CancellationToken.None).SingleAsync().ConfigureAwait(false);
        foreach (var field in expected)
        {
            if (!Equals(decoded[field.Key], field.Value))
            {
                return false;
            }
        }

        stream.Position = 0;
        var physical = await AvroFile.ReadAsync(stream, CancellationToken.None).SingleAsync().ConfigureAwait(false);
        return physical[dateField] is 0 && physical[timestampField] is 0L
            && physical[durationField] is byte[] bytes && bytes.Length == durationBytes;
    }
}
#endif
