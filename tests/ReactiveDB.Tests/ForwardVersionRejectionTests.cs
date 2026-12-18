// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Exercises authenticated future formats through actual database recovery.</summary>
public sealed class ForwardVersionRejectionTests
{
    /// <summary>Unsupported page version and paged case selector.</summary>
    private const int FutureVersion = 2;

    /// <summary>Final committed key.</summary>
    private const int LastKey = 3;

    /// <summary>Persisted table definition.</summary>
    private static readonly TableDefinition<int, int> Items = new TableDefinition<int, int>("items", static row => row).WithColumn("id", static row => row);

    /// <summary>Rejects future headers without modifying any committed file, then recovers after repair.</summary>
    /// <param name="kind">Envelope kind: checkpoint, journal, or paged checkpoint.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    public async Task FutureEnvelopePreservesHistory(int kind)
    {
        var directory = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), Path.GetRandomFileName())).FullName;
        var path = Path.Combine(directory, "database.dbrx");
        var schema = new DatabaseSchema().Register(Items, StorageJsonContext.Default.Int32Array);
        try
        {
            long version;
            await using (var database = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None))
            {
                _ = await database.WriteAsync(static async (transaction, token) => { _ = await transaction.Create(Items).InsertAsync([1], token); }, CancellationToken.None);
                for (var key = 2; key <= LastKey; key++)
                {
                    _ = await database.WriteAsync(async (transaction, token) => { _ = await transaction.Open(Items).InsertAsync([key], token); }, CancellationToken.None);
                }

                version = database.Current.Version;
            }

            var journal = kind == 1;
            var target = journal ? Path.Combine($"{path}.wal", $"{version:D20}.wal") : path;
            var original = await File.ReadAllBytesAsync(target);
            var json = journal
                ? $"[\"ReactiveDB/WAL2\",{version},\"00000000-0000-0000-0000-000000000001\",\"00000000-0000-0000-0000-000000000002\",[\"items\",0,[],[]]]"
                : "[\"ReactiveDB/Checkpoint3\",1,\"00000000-0000-0000-0000-000000000001\",[\"items\",0,[]]]";
            var payload = Encoding.UTF8.GetBytes(json);
            var fixture = EncodeFixture(payload, kind);
            await File.WriteAllBytesAsync(target, fixture);
            var files = Directory.GetFiles(directory, "*", SearchOption.AllDirectories);
            var saved = new Dictionary<string, byte[]>();
            foreach (var file in files)
            {
                saved.Add(file, await File.ReadAllBytesAsync(file));
            }

            await Assert.That(async () => { await using var rejected = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None); }).Throws<InvalidDataException>();
            await Assert.That(Directory.GetFiles(directory, "*", SearchOption.AllDirectories).Length).IsEqualTo(files.Length);
            foreach (var file in files)
            {
                await Assert.That((await File.ReadAllBytesAsync(file)).AsSpan().SequenceEqual(saved[file])).IsTrue();
            }

            await File.WriteAllBytesAsync(target, original);
            await using var recovered = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None);
            await Assert.That(recovered.Current.Version).IsEqualTo(version);
            await Assert.That(recovered.Current.Open(Items).Current.Rows.Count).IsEqualTo(LastKey);
            for (var key = 1; key <= LastKey; key++)
            {
                await Assert.That(recovered.Current.Open(Items).Current.Rows[key]).IsEqualTo(key);
            }
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>Independently encodes authenticated future envelopes.</summary>
    /// <param name="payload">JSON payload.</param>
    /// <param name="kind">Fixture representation.</param>
    /// <returns>Encoded bytes.</returns>
    private static byte[] EncodeFixture(byte[] payload, int kind)
    {
        byte[] fixture = [.. SHA256.HashData(payload), .. payload];
        if (kind == FutureVersion)
        {
            const int pageSize = 4096;
            const int signedSize = pageSize - SHA256.HashSizeInBytes;
            const int headerSize = 32;
            const int versionOffset = 8;
            const int countOffset = 16;
            const int totalOffset = 20;
            const int lengthOffset = 28;
            payload = "[\"ReactiveDB/1\",0]"u8.ToArray();
            fixture = new byte[pageSize];
            "RDBPAGE1"u8.CopyTo(fixture);
            BinaryPrimitives.WriteInt32LittleEndian(fixture.AsSpan(versionOffset), FutureVersion);
            BinaryPrimitives.WriteInt32LittleEndian(fixture.AsSpan(countOffset), 1);
            BinaryPrimitives.WriteInt64LittleEndian(fixture.AsSpan(totalOffset), SHA256.HashSizeInBytes + payload.Length);
            BinaryPrimitives.WriteInt32LittleEndian(fixture.AsSpan(lengthOffset), SHA256.HashSizeInBytes + payload.Length);
            SHA256.HashData(payload).CopyTo(fixture.AsSpan(headerSize));
            payload.CopyTo(fixture.AsSpan(headerSize + SHA256.HashSizeInBytes));
            _ = SHA256.HashData(fixture.AsSpan(0, signedSize), fixture.AsSpan(signedSize));
        }

        return fixture;
    }
}
