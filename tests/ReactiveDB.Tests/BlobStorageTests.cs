// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies binary conversion, keys and durable values.</summary>
public sealed class BlobStorageTests
{
    /// <summary>Checks printable and escaped bytes including delimiters.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Literal()
    {
        await GroupingAssertions.CheckAsync("SELECT BLOB 'a' = encode('a'), decode(BLOB 'b' || from_base64('YQ=='))", [[true, "ba"]]);
        await Assert.That(static async () => await new Database().Current.QuerySql("SELECT 1 || BLOB 'b'", CancellationToken.None).SingleAsync()).Throws<FormatException>();
        const string sql = """SELECT BLOB 'A\x00\xff\x5C\x27\x22' AS payload, ''::BYTEA AS empty_value, CAST('hello'::VARBINARY AS VARCHAR) AS greeting""";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        var blob = (Blob)row["payload"]!;
        await Assert.That(blob.ToString()).IsEqualTo(@"A\x00\xFF\x5C\x27\x22");
        await Assert.That(blob.Equals(row["empty_value"])).IsFalse();
        await Assert.That(blob.Equals(null)).IsFalse();
        await Assert.That(row["empty_value"]!.ToString()).IsEqualTo(string.Empty);
        await Assert.That(row["greeting"]).IsEqualTo("hello");
        const string compare = """SELECT 'a'::BLOB = 'a'::BLOB, '\x00'::BLOB < '\xff'::BINARY""";
        await GroupingAssertions.CheckAsync(compare, [[true, true]]);
        const string invalid = @"VALUES (BLOB '\xZZ')";
        await Assert.That(static async () => await new Database().Current.QuerySql(invalid, CancellationToken.None).SingleAsync()).Throws<FormatException>();
    }

    /// <summary>Rejects malformed input and unsupported conversions.</summary>
    /// <param name="value">Operand.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(@"'\xF'")]
    [Arguments(@"'\z01'")]
    [Arguments(@"'\xZZ'")]
    [Arguments("'☃'")]
    [Arguments("1")]
    public async Task Invalid(string value)
    {
        var snapshot = new Database().Current;
        var row = await snapshot.QuerySql($"SELECT TRY_CAST({value} AS BLOB) AS b", CancellationToken.None).SingleAsync();
        await Assert.That(row["b"]).IsNull();
        await Assert.That(async () => await snapshot.QuerySql($"SELECT CAST({value} AS BLOB)", CancellationToken.None).SingleAsync()).Throws<FormatException>();
    }

    /// <summary>Restores binary keys and lists of binary values before and after checkpoint.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task RoundTrip()
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, "payload.dbrx");
        var token = CancellationToken.None;
        try
        {
            await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
            {
                _ = await database.ExecuteSqlAsync("CREATE TABLE chunks (id BLOB PRIMARY KEY, parts BLOB[])", token);
                _ = await database.ExecuteSqlAsync(@"INSERT INTO chunks VALUES ('\x01', [BLOB 'a\x00',NULL,BLOB '\xff'])", token);
                _ = await database.ExecuteSqlAsync("CREATE TABLE duplicate AS SELECT CAST(id AS BYTEA) AS content FROM chunks", token);
            }

            await using (var replayed = await DatabaseFile.OpenAsync(path, new(), token))
            {
                await CheckAsync(replayed);
                await replayed.CheckpointAsync(token);
            }

            await using var restored = await DatabaseFile.OpenAsync(path, new(), token);
            await CheckAsync(restored);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>Checks content equality independent of buffer identity.</summary>
    /// <param name="database">Reopened file.</param>
    /// <returns>Completion.</returns>
    private static async Task CheckAsync(DatabaseFile database)
    {
        const string sql = @"SELECT parts[1] AS first_part, parts[2] AS missing, parts[3] AS last_part, base64(parts[3]) AS encoded FROM chunks WHERE id = BLOB '\x01'";
        var row = await database.Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["first_part"]!.ToString()).IsEqualTo(@"a\x00");
        await Assert.That(row["missing"]).IsNull();
        await Assert.That(row["last_part"]!.ToString()).IsEqualTo(@"\xFF");
        await Assert.That(row["encoded"]).IsEqualTo("/w==");
        var meta = await database.Current.QuerySql("DESCRIBE duplicate", CancellationToken.None).SingleAsync();
        await Assert.That(meta["column_type"]).IsEqualTo("BLOB");
        const string insert = @"INSERT INTO chunks VALUES ('\x01',NULL)";
        await Assert.That(async () => await database.ExecuteSqlAsync(insert, CancellationToken.None)).Throws<InvalidOperationException>();
    }
}
