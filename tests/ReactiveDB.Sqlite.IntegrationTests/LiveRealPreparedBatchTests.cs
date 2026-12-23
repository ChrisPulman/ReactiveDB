// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;
using System.Data.Common;

namespace ReactiveDB.Tests;

/// <summary>Checks prepared batch execution with a real SQLite provider.</summary>
public sealed class LiveRealPreparedBatchTests
{
    /// <summary>Identifier parameter.</summary>
    private const string Id = "@id";

    /// <summary>Text parameter.</summary>
    private const string Text = "@text";

    /// <summary>Binary parameter.</summary>
    private const string Blob = "@blob";

    /// <summary>Identifier column.</summary>
    private const string IdColumn = "id";

    /// <summary>Text column.</summary>
    private const string TextColumn = "text_value";

    /// <summary>Binary column.</summary>
    private const string BlobColumn = "blob_value";

    /// <summary>Second row identifier.</summary>
    private const int Second = 2;

    /// <summary>Third row identifier.</summary>
    private const int Third = 3;

    /// <summary>Fourth row identifier and row count.</summary>
    private const int Fourth = 4;

    /// <summary>Reuses parameters without retaining prior null, text or binary values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PreparedBatchWritesIndependentNullAndBlobValues()
    {
        await using var anchor = await LiveRealFixture.OpenAsync();
        await LiveRealFixture.ExecuteAsync(anchor, static command => command.CommandText = "CREATE TABLE items (id INTEGER PRIMARY KEY, text_value TEXT, blob_value BLOB)");
        var database = LiveRealFixture.Database(anchor);
        (int Id, string? Text, byte[]? Blob, bool Assign)[] input =
        [
            (1, "first", [0x00, 0xff], true),
            (Second, null, null, false),
            (Third, null, [], true),
            (Fourth, "last", [0x12, 0x34, 0x56], true),
        ];
        var count = await database.ExecuteBatchAsync(Configure, input.ToAsyncEnumerable(), Bind, CancellationToken.None);
        await Assert.That(count).IsEqualTo((long)Fourth);

        var rows = await database.QueryAsync(
            static command => command.CommandText = "SELECT id, text_value, blob_value FROM items ORDER BY id",
            null,
            CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Fourth);
        await Assert.That(rows[0][IdColumn]).IsEqualTo(1L);
        await Assert.That(rows[0][TextColumn]).IsEqualTo("first");
        await Assert.That(Convert.ToHexString((byte[])rows[0][BlobColumn]!)).IsEqualTo("00FF");
        await Assert.That(rows[1][IdColumn]).IsEqualTo((long)Second);
        await Assert.That(rows[1][TextColumn]).IsNull();
        await Assert.That(rows[1][BlobColumn]).IsNull();
        await Assert.That(rows[2][IdColumn]).IsEqualTo((long)Third);
        await Assert.That(rows[2][TextColumn]).IsNull();
        await Assert.That(((byte[])rows[2][BlobColumn]!).Length).IsEqualTo(0);
        await Assert.That(rows[3][IdColumn]).IsEqualTo((long)Fourth);
        await Assert.That(rows[3][TextColumn]).IsEqualTo("last");
        await Assert.That(Convert.ToHexString((byte[])rows[3][BlobColumn]!)).IsEqualTo("123456");
    }

    /// <summary>Defines the prepared command and its reusable parameters.</summary>
    /// <param name="command">Provider command.</param>
    private static void Configure(DbCommand command)
    {
        command.CommandText = "INSERT INTO items (id, text_value, blob_value) VALUES (@id, @text, @blob)";
        Add(command, Id, DbType.Int32);
        Add(command, Text, DbType.String);
        Add(command, Blob, DbType.Binary);
    }

    /// <summary>Adds one typed parameter to a command.</summary>
    /// <param name="command">Provider command.</param>
    /// <param name="name">Parameter name.</param>
    /// <param name="type">Parameter type.</param>
    private static void Add(DbCommand command, string name, DbType type)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.DbType = type;
        parameter.Value = DBNull.Value;
        _ = command.Parameters.Add(parameter);
    }

    /// <summary>Binds one row, deliberately omitting optional values for the second row.</summary>
    /// <param name="parameters">Reusable provider parameters.</param>
    /// <param name="row">Input row.</param>
    private static void Bind(DbParameterCollection parameters, (int Id, string? Text, byte[]? Blob, bool Assign) row)
    {
        parameters[Id].Value = row.Id;
        if (!row.Assign)
        {
            return;
        }

        parameters[Text].Value = row.Text;
        parameters[Blob].Value = row.Blob;
    }
}
