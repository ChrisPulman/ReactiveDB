// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if FULL_RELEASE
using ReactiveDB;

namespace Smoke;

/// <summary>Exercises typed Delta partitions in the native package consumer.</summary>
internal static class DeltaPartitionChecks
{
    /// <summary>Expected scalar payload.</summary>
    private static readonly byte[] Payload = [0, 1, byte.MaxValue];

    /// <summary>Replays an integer partition and rejects its file before opening it.</summary>
    /// <returns>Whether the partition is typed and pruning avoids the data file.</returns>
    internal static async Task<bool> VerifyAsync()
    {
        const int site = 42;
        var log = """
            {"protocol":{"minReaderVersion":1,"minWriterVersion":2}}
            {"metaData":{"format":{"provider":"parquet"},"partitionColumns":["site"],"schemaString":"{\"type\":\"struct\",\"fields\":[{\"name\":\"site\",\"type\":\"integer\"}]}","configuration":{}}}
            {"add":{"path":"a.parquet","partitionValues":{"site":"42"}}}
            """u8.ToArray();
        var dataOpened = false;
        ValueTask<Stream> Resolve(string path, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (path != "_delta_log/00000000000000000000.json")
            {
                dataOpened = true;
                return ValueTask.FromResult<Stream>(new MemoryStream());
            }

            return ValueTask.FromResult<Stream>(new MemoryStream(log, false));
        }

        var snapshot = await DeltaLakeSnapshot.LoadAsync(0, Resolve, CancellationToken.None).ConfigureAwait(false);
        if (snapshot.GetPartitionValues("a.parquet")["site"] is not site)
        {
            return false;
        }

        var predicateCalled = false;
        bool Reject(IReadOnlyDictionary<string, object?> values)
        {
            predicateCalled = values["site"] is site;
            return false;
        }

        await using var rows = snapshot.ReadPartitionsAsync(Resolve, Reject, CancellationToken.None).GetAsyncEnumerator();
        return !await rows.MoveNextAsync().ConfigureAwait(false) && predicateCalled && !dataOpened;
    }

    /// <summary>Checks extended scalar partitions with the timestampNtz table feature.</summary>
    /// <returns>Whether scalar partitions retain their exact representations.</returns>
    internal static async Task<bool> VerifyScalarAsync()
    {
        const int FractionTicks = 1_234_560;
        var log = """
            {"protocol":{"minReaderVersion":3,"minWriterVersion":7,"readerFeatures":["timestampNtz"],"writerFeatures":["timestampNtz"]}}
            {"metaData":{"format":{"provider":"parquet"},"partitionColumns":["payload","amount","local"],"schemaString":"{\"type\":\"struct\",\"fields\":[{\"name\":\"payload\",\"type\":\"binary\"},{\"name\":\"amount\",\"type\":\"decimal(38,0)\"},{\"name\":\"local\",\"type\":\"timestamp_ntz\"}]}","configuration":{}}}
            {"add":{"path":"scalars.parquet","partitionValues":{"payload":"\u0000\u0001\u00ff","amount":"99999999999999999999999999999999999999","local":"2026-12-15 12:34:56.123456"}}}
            """u8.ToArray();
        ValueTask<Stream> Resolve(string path, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            return path == "_delta_log/00000000000000000000.json"
                ? ValueTask.FromResult<Stream>(new MemoryStream(log, false))
                : throw new InvalidOperationException("Scalar partition verification must not open data files.");
        }

        var snapshot = await DeltaLakeSnapshot.LoadAsync(0, Resolve, CancellationToken.None).ConfigureAwait(false);
        var values = snapshot.GetPartitionValues("scalars.parquet");
        return values["payload"] is byte[] bytes && bytes.AsSpan().SequenceEqual(Payload)
            && values["amount"] is ExactDecimal amount && amount.ToString() == "99999999999999999999999999999999999999"
            && values["local"] is DateTime { Kind: DateTimeKind.Unspecified } local
            && local == new DateTime(2026, 12, 15, 12, 34, 56, DateTimeKind.Unspecified).AddTicks(FractionTicks);
    }
}
#endif
