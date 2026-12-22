// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks JSON declarations and values across durable recovery.</summary>
public sealed class JsonDeclarationRecoveryTests
{
    /// <summary>Projected JSON field.</summary>
    private const string Payload = "payload";

    /// <summary>CTAS JSON expressions retain their declarations after replay and checkpoint.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RoundTrip()
    {
        using var root = new TransferRoot();
        var path = root.Combine("json-declarations.dbrx");
        var token = CancellationToken.None;
        await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
        {
            await database.CheckpointAsync(token);
            _ = await database.ExecuteSqlAsync("CREATE TABLE arrays AS SELECT json_group_array(v) AS payload FROM (VALUES (1),(NULL)) t(v)", token);
            _ = await database.ExecuteSqlAsync("CREATE TABLE objects AS SELECT json_object('value', 1, 'missing', NULL) AS payload", token);
            _ = await database.ExecuteSqlAsync("INSERT INTO arrays VALUES (NULL)", token);
            _ = await database.ExecuteSqlAsync("INSERT INTO objects VALUES (NULL)", token);
            await VerifyAsync(database);
        }

        await using (var replayed = await DatabaseFile.OpenAsync(path, new(), token))
        {
            await VerifyAsync(replayed);
            await replayed.CheckpointAsync(token);
        }

        await using var restored = await DatabaseFile.OpenAsync(path, new(), token);
        await VerifyAsync(restored);
    }

    /// <summary>Checks schema, JSON contents and SQL nulls.</summary>
    /// <param name="database">Database to inspect.</param>
    /// <returns>Verification completion.</returns>
    private static async Task VerifyAsync(DatabaseFile database)
    {
        var token = CancellationToken.None;
        foreach (var table in new[] { "arrays", "objects" })
        {
            var column = await database.Current.QuerySql($"DESCRIBE {table}", token).SingleAsync();
            await Assert.That(column["column_type"]).IsEqualTo("JSON");
            var nullRow = await database.Current.QuerySql($"SELECT payload FROM {table} WHERE payload IS NULL", token).SingleAsync();
            await Assert.That(nullRow[Payload]).IsNull();
        }

        var array = await database.Current.QuerySql("SELECT payload FROM arrays WHERE payload IS NOT NULL", token).SingleAsync();
        await Assert.That(array[Payload]).IsEqualTo("[1,null]");
        var obj = await database.Current.QuerySql("SELECT payload FROM objects WHERE payload IS NOT NULL", token).SingleAsync();
        await Assert.That(obj[Payload]).IsEqualTo("{\"value\":1,\"missing\":null}");
    }
}
