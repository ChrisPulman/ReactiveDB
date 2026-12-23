// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;
using System.Data.Common;
using System.Runtime.CompilerServices;

namespace ReactiveDB.Tests;

/// <summary>Checks binary values through the real SQLite provider.</summary>
public sealed class LiveRealBlobTests
{
    /// <summary>Result column containing the binary value.</summary>
    private const string Payload = "payload";

    /// <summary>Reads successive portions of a provider blob while its row is current.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TypedProjectionReadsBlobInParts()
    {
        await using var anchor = await LiveRealFixture.OpenAsync();
        await PopulateAsync(anchor);
        var database = LiveRealFixture.Database(anchor);
        var result = await database.QueryAsync(
            static command => command.CommandText = "SELECT rowid, payload FROM blobs WHERE rowid = 1",
            null,
            ReadParts,
            CancellationToken.None).SingleAsync();

        const int nextByte = 0x55;
        await Assert.That(result.Id).IsEqualTo(1L);
        await Assert.That(Convert.ToHexString(result.Bytes)).IsEqualTo("0011223344");
        await Assert.That(result.Next).IsEqualTo(nextByte);
    }

    /// <summary>Dictionary results retain independent byte arrays after the reader closes.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DictionaryBlobsRemainDetachedAfterEnumeration()
    {
        await using var anchor = await LiveRealFixture.OpenAsync();
        await PopulateAsync(anchor);
        var database = LiveRealFixture.Database(anchor);
        var rows = await database.QueryAsync(
            static command => command.CommandText = "SELECT payload FROM blobs ORDER BY rowid",
            null,
            CancellationToken.None).ToArrayAsync();

        const int expectedRows = 4;
        await Assert.That(rows.Length).IsEqualTo(expectedRows);
        var first = (byte[])rows[0][Payload]!;
        var second = (byte[])rows[1][Payload]!;
        await Assert.That(Convert.ToHexString(first)).IsEqualTo("00112233445566778899");
        await Assert.That(Convert.ToHexString(second)).IsEqualTo("FEEDC0FFEE");
        await Assert.That(((byte[])rows[2][Payload]!).Length).IsEqualTo(0);
        await Assert.That(rows[3][Payload]).IsNull();

        first[0] = 0xFF;
        await Assert.That(Convert.ToHexString(second)).IsEqualTo("FEEDC0FFEE");
        var stored = await database.QueryAsync(
            static command => command.CommandText = "SELECT payload FROM blobs WHERE rowid = 1",
            null,
            CancellationToken.None).SingleAsync();
        await Assert.That(Convert.ToHexString((byte[])stored[Payload]!)).IsEqualTo("00112233445566778899");
    }

    /// <summary>Creates binary, empty and null values in the shared in-memory database.</summary>
    /// <param name="anchor">Connection retaining the fixture database.</param>
    /// <returns>Setup completion.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Task PopulateAsync(Microsoft.Data.Sqlite.SqliteConnection anchor) =>
        LiveRealFixture.ExecuteAsync(anchor, static command => command.CommandText =
            "CREATE TABLE blobs (id INTEGER PRIMARY KEY, payload BLOB); "
            + "INSERT INTO blobs VALUES (1,X'00112233445566778899'),(2,X'FEEDC0FFEE'),(3,X''),(4,NULL)");

    /// <summary>Copies two successive segments before the provider advances its reader.</summary>
    /// <param name="record">Current SQLite provider record.</param>
    /// <returns>Row id, copied bytes and following byte.</returns>
    private static (long Id, byte[] Bytes, int Next) ReadParts(IDataRecord record)
    {
        const int firstLength = 3;
        const int secondLength = 2;
        using var stream = ((DbDataReader)record).GetStream(1);
        var bytes = new byte[firstLength + secondLength];
        stream.ReadExactly(bytes, 0, firstLength);
        stream.ReadExactly(bytes, firstLength, secondLength);
        return (record.GetInt64(0), bytes, stream.ReadByte());
    }
}
