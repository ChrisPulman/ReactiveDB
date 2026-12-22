// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks declarations of global JSON aggregates independently of their input values.</summary>
public sealed class JsonGlobalDeclarationTests
{
    /// <summary>Expected field count.</summary>
    private const int FieldCount = 3;

    /// <summary>Preserves JSON declarations for empty and all-null global inputs through materialization and recovery.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptyAndNullInputsRetainJsonDeclarations()
    {
        const string projection = "json_group_array(v) AS a, json_group_object(k,v) AS o, json_group_structure(v) AS s";
        const string source = " FROM (VALUES ('a',NULL),('b',NULL)) t(k,v)";
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, "aggregates.dbrx");
        var token = CancellationToken.None;
        try
        {
            await using (var file = await DatabaseFile.OpenAsync(path, new(), token))
            {
                var described = await file.Current.QuerySql($"DESCRIBE SELECT {projection}{source} WHERE FALSE", token).ToArrayAsync();
                await Assert.That(described.Length).IsEqualTo(FieldCount);
                foreach (var field in described)
                {
                    await Assert.That(field["column_type"]).IsEqualTo("JSON");
                }

                _ = await file.ExecuteSqlAsync($"CREATE TABLE empty_result AS SELECT {projection}{source} WHERE FALSE", token);
                _ = await file.ExecuteSqlAsync($"CREATE TABLE null_result AS SELECT {projection}{source}", token);
                await file.CheckpointAsync(token);
            }

            await using var reopened = await DatabaseFile.OpenAsync(path, new(), token);
            foreach (var table in new[] { "empty_result", "null_result" })
            {
                var fields = await reopened.Current.QuerySql($"DESCRIBE {table}", token).ToArrayAsync();
                await Assert.That(fields.Length).IsEqualTo(FieldCount);
                foreach (var field in fields)
                {
                    await Assert.That(field["column_type"]).IsEqualTo("JSON");
                }
            }

            var empty = await reopened.Current.QuerySql("SELECT a, o, s FROM empty_result", token).SingleAsync();
            await Assert.That(empty["a"]).IsNull();
            await Assert.That(empty["o"]).IsNull();
            await Assert.That(empty["s"]).IsNull();
            var nulls = await reopened.Current.QuerySql("SELECT a, o, s FROM null_result", token).SingleAsync();
            await Assert.That(nulls["a"]).IsEqualTo("[null,null]");
            await Assert.That(nulls["o"]).IsEqualTo("{\"a\":null,\"b\":null}");
            await Assert.That(nulls["s"]).IsNull();
        }
        finally
        {
            directory.Delete(true);
        }
    }
}
