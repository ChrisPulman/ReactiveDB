// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using System.Text.Json;

namespace ReactiveDB.Tests;

/// <summary>Exercises mixed typed partitions through physical Parquet reads.</summary>
public sealed class DeltaLakeMixedPartitionTests
{
    /// <summary>Wide decimal partition value beyond CLR decimal precision.</summary>
    private const string Amount = "123456789012345678901234567890.12345678";

    /// <summary>Reads one accepted file and restores every mixed partition type.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task PrunesBeforeOpeningAndRestoresMixedPartitions()
    {
        const string Accepted = "accepted.parquet";
        const string Rejected = "rejected.parquet";
        const string LogPath = "_delta_log/00000000000000000000.json";
        const string Timestamp = "2026-12-15 12:34:56.123456";
        const string TimestampFormat = "yyyy-MM-dd HH:mm:ss.ffffff";
        const string ValueColumn = "value";
        const int PhysicalValue = 42;
        const int ExpectedCandidates = 2;
        const int ExpectedRows = 1;
        const int ExpectedOpens = 1;
        const long SnapshotVersion = 0;
        const byte LowAscii = 127;
        const byte HighAscii = 128;
        var expectedTime = DateTime.ParseExact(Timestamp, TimestampFormat, CultureInfo.InvariantCulture);
        var expectedAmount = ExactDecimal.Parse(Amount);
        byte[] expectedBinary = [byte.MinValue, LowAscii, HighAscii, byte.MaxValue];
        var log = CreateLog(Accepted, Rejected, Timestamp);
        await using var parquet = new MemoryStream();
        IReadOnlyDictionary<string, object?>[] physicalRows = [new Dictionary<string, object?> { [ValueColumn] = PhysicalValue }];
        _ = await Parquet.WriteAsync(
            physicalRows.ToAsyncEnumerable(),
            new Dictionary<string, Type> { [ValueColumn] = typeof(int) },
            parquet,
            CancellationToken.None);
        var resources = new Dictionary<string, byte[]> { [LogPath] = log, [Accepted] = parquet.ToArray(), [Rejected] = parquet.ToArray() };
        var requests = new List<string>();
        var acceptedOpens = 0;
        ValueTask<Stream> Resolve(string path, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            requests.Add(path);
            if (path == Accepted)
            {
                acceptedOpens++;
            }

            return ValueTask.FromResult<Stream>(new MemoryStream(resources[path], false));
        }

        var snapshot = await DeltaLakeSnapshot.LoadAsync(SnapshotVersion, Resolve, CancellationToken.None);
        var candidates = 0;
        bool Predicate(IReadOnlyDictionary<string, object?> values)
        {
            candidates++;
            return values["amount"] is ExactDecimal amount && amount == expectedAmount
                && values["time"] is DateTime time && time == expectedTime
                && values["binary"] is byte[] binary && binary.AsSpan().SequenceEqual(expectedBinary);
        }

        var rows = await snapshot.ReadPartitionsAsync(Resolve, Predicate, CancellationToken.None).ToArrayAsync();
        await Assert.That(candidates).IsEqualTo(ExpectedCandidates);
        await Assert.That(requests.Contains(Rejected)).IsFalse();
        await Assert.That(acceptedOpens).IsEqualTo(ExpectedOpens);
        await Assert.That(rows.Length).IsEqualTo(ExpectedRows);
        await Assert.That(rows[0][ValueColumn]).IsEqualTo(PhysicalValue);
        await Assert.That(rows[0]["amount"]).IsEqualTo((object)expectedAmount);
        await Assert.That(rows[0]["time"]).IsEqualTo((object)expectedTime);
        await Assert.That(((DateTime)rows[0]["time"]!).Kind).IsEqualTo(DateTimeKind.Unspecified);
        await Assert.That(rows[0]["binary"] is byte[] restored && restored.AsSpan().SequenceEqual(expectedBinary)).IsTrue();
    }

    /// <summary>Creates a mixed partition log without reflection serialization.</summary>
    /// <param name="accepted">Accepted path.</param>
    /// <param name="rejected">Rejected path.</param>
    /// <param name="timestamp">Partition timestamp.</param>
    /// <returns>Encoded transaction log.</returns>
    private static byte[] CreateLog(string accepted, string rejected, string timestamp)
    {
        const string Schema = """
            {"type":"struct","fields":[{"name":"time","type":"timestamp_ntz","nullable":true,"metadata":{}},
            {"name":"binary","type":"binary","nullable":true,"metadata":{}},
            {"name":"amount","type":"decimal(38,8)","nullable":true,"metadata":{}}]}
            """;
        var encodedSchema = JsonEncodedText.Encode(Schema).ToString();
        var metadata = $$$$"""
            {"metaData":{"format":{"provider":"parquet"},"schemaString":"{{{{encodedSchema}}}}","partitionColumns":["time","binary","amount"],"configuration":{}}}
            """;
        string Add(string path, string amount) => $$$$"""
            {"add":{"path":"{{{{path}}}}","partitionValues":{"time":"{{{{timestamp}}}}","binary":"\u0000\u007f\u0080\u00ff","amount":"{{{{amount}}}}"}}}
            """;
        const string Protocol = """
            {"protocol":{"minReaderVersion":3,"minWriterVersion":7,"readerFeatures":["timestampNtz"],"writerFeatures":["timestampNtz"]}}
            """;
        return Encoding.UTF8.GetBytes($"{Protocol}\n{metadata}\n{Add(accepted, Amount)}\n{Add(rejected, "0.00000000")}");
    }
}
