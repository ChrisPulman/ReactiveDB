// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks JSON COPY for structs and nested lists.</summary>
public sealed class CopyNestedStructTests
{
    /// <summary>Common declaration for a struct containing a list and a list of structs.</summary>
    private const string Columns = "id INTEGER, info STRUCT(name VARCHAR, scores INTEGER[]), items STRUCT(label VARCHAR, n INTEGER)[]";

    /// <summary>Writes struct fields in declaration order and restores nested values.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task RoundTripNestedStructs()
    {
        using var root = new TransferRoot();
        _ = await root.ExecuteAsync($"CREATE TABLE src ({Columns})");
        _ = await root.ExecuteAsync("INSERT INTO src VALUES (1, STRUCT_PACK(name := 'alpha', scores := [2,3]), "
            + "[STRUCT_PACK(label := 'x', n := 4), STRUCT_PACK(label := 'y', n := 5)])");
        await Assert.That(await root.ExecuteAsync("COPY src TO 'nested.json'")).IsEqualTo(1L);
        var json = await File.ReadAllTextAsync(root.Combine("nested.json"));
        await Assert.That(json).IsEqualTo("{\"id\":1,\"info\":{\"name\":\"alpha\",\"scores\":[2,3]},\"items\":[{\"label\":\"x\",\"n\":4},{\"label\":\"y\",\"n\":5}]}\n");
        _ = await root.ExecuteAsync($"CREATE TABLE dst ({Columns})");
        await Assert.That(await root.ExecuteAsync("COPY dst FROM 'nested.json'")).IsEqualTo(1L);
        const string query = "SELECT info['name'] AS name, info['scores'][2] AS score, "
            + "items[1]['label'] AS first_label, items[2]['n'] AS second_n FROM dst";
        var row = await root.Database.Current.QuerySql(query, CancellationToken.None).SingleAsync();
        const int score = 3;
        const int secondNumber = 5;
        await Assert.That(row["name"]).IsEqualTo("alpha");
        await Assert.That(row["score"]).IsEqualTo(score);
        await Assert.That(row["first_label"]).IsEqualTo("x");
        await Assert.That(row["second_n"]).IsEqualTo(secondNumber);
    }

    /// <summary>Rejects non-object structs and unknown or duplicate case-insensitive fields.</summary>
    /// <param name="type">Declared type of the column.</param>
    /// <param name="value">JSON value for the column.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("STRUCT(name VARCHAR, n INTEGER)", "[]")]
    [Arguments("STRUCT(name VARCHAR, n INTEGER)", "42")]
    [Arguments("STRUCT(name VARCHAR, n INTEGER)", "\"text\"")]
    [Arguments("STRUCT(name VARCHAR, n INTEGER)", "{\"name\":\"ok\",\"unexpected\":1}")]
    [Arguments("STRUCT(name VARCHAR, n INTEGER)", "{\"name\":\"a\",\"NAME\":\"b\"}")]
    [Arguments("STRUCT(x INTEGER)[]", "[{\"x\":1},[]]")]
    [Arguments("STRUCT(x INTEGER)[]", "[{\"x\":1},{\"other\":2}]")]
    [Arguments("STRUCT(x INTEGER)[]", "[{\"x\":1},{\"x\":2,\"X\":3}]")]
    public async Task RejectInvalidStructFields(string type, string value)
    {
        using var root = new TransferRoot();
        _ = await root.ExecuteAsync($"CREATE TABLE t (v {type})");
        await File.WriteAllTextAsync(root.Combine("bad.json"), $"{{\"v\":{value}}}\n");
        await Assert.That(async () => await root.ExecuteAsync("COPY t FROM 'bad.json'")).Throws<FormatException>();
    }
}
