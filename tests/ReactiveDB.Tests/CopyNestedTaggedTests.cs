// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB.Tests;

/// <summary>Checks COPY JSON for tuples and tagged unions.</summary>
public sealed class CopyNestedTaggedTests
{
    /// <summary>JSON transfer fixture name.</summary>
    private const string FileName = "tagged.json";

    /// <summary>Tagged union output column name.</summary>
    private const string ChoiceColumn = "choice";

    /// <summary>Schema with a nested union in each tuple and union.</summary>
    private const string Columns = "id INTEGER, pair TUPLE(INTEGER, UNION(i INTEGER, s VARCHAR)), "
        + "choice UNION(pair TUPLE(INTEGER, UNION(i INTEGER, s VARCHAR)), i INTEGER, s VARCHAR)";

    /// <summary>Exports expected JSON shapes and imports equivalent nested SQL values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task JsonRoundTrip_PreservesNestedTagsAndNulls()
    {
        using var root = new TransferRoot();
        _ = await root.ExecuteAsync($"CREATE TABLE source ({Columns})");
        _ = await root.ExecuteAsync("INSERT INTO source VALUES "
            + "(1, ROW(1, UNION_VALUE(i := 7)), UNION_VALUE(pair := ROW(2, UNION_VALUE(s := 'x')))), "
            + "(2, ROW(NULL, UNION_VALUE(s := NULL)), UNION_VALUE(i := NULL)), (3, NULL, NULL)");
        const long expectedRows = 3;
        await Assert.That(await root.ExecuteAsync($"COPY (SELECT * FROM source ORDER BY id) TO '{FileName}' (ARRAY true)")).IsEqualTo(expectedRows);
        using var document = JsonDocument.Parse(await File.ReadAllTextAsync(root.Combine(FileName)));
        var records = document.RootElement;
        await Assert.That(records.ValueKind).IsEqualTo(JsonValueKind.Array);
        await Assert.That(records.GetArrayLength()).IsEqualTo((int)expectedRows);
        await Assert.That(records[0].GetProperty("pair").GetRawText()).IsEqualTo("[1,{\"i\":7}]");
        await Assert.That(records[0].GetProperty(ChoiceColumn).GetProperty("pair")[1].GetProperty("s").GetString()).IsEqualTo("x");
        await Assert.That(records[1].GetProperty("pair")[1].GetProperty("s").ValueKind).IsEqualTo(JsonValueKind.Null);
        await Assert.That(records[1].GetProperty(ChoiceColumn).GetProperty("i").ValueKind).IsEqualTo(JsonValueKind.Null);
        const int last = 2;
        await Assert.That(records[last].GetProperty(ChoiceColumn).ValueKind).IsEqualTo(JsonValueKind.Null);
        await Assert.That(records[last].GetProperty("pair").ValueKind).IsEqualTo(JsonValueKind.Null);

        _ = await root.ExecuteAsync($"CREATE TABLE restored ({Columns})");
        await Assert.That(await root.ExecuteAsync($"COPY restored FROM '{FileName}'")).IsEqualTo(expectedRows);
        var original = await root.Database.Current.QuerySql("SELECT * FROM source ORDER BY id", CancellationToken.None).ToArrayAsync();
        var copy = await root.Database.Current.QuerySql("SELECT * FROM restored ORDER BY id", CancellationToken.None).ToArrayAsync();
        await Assert.That(copy.Length).IsEqualTo(original.Length);
        for (var index = 0; index < original.Length; index++)
        {
            await Assert.That(copy[index]["id"]).IsEqualTo(original[index]["id"]);
            await Assert.That(copy[index]["pair"]).IsEqualTo(original[index]["pair"]);
            await Assert.That(copy[index][ChoiceColumn]).IsEqualTo(original[index][ChoiceColumn]);
        }
    }

    /// <summary>Rejects invalid tuple arity and unions without exactly one known member.</summary>
    /// <param name="json">Input row with an invalid nested shape.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("{\"id\":1,\"pair\":[1]}")]
    [Arguments("{\"id\":1,\"pair\":[1,null,3]}")]
    [Arguments("{\"id\":1,\"pair\":[1,{}]}")]
    [Arguments("{\"id\":1,\"pair\":[1,{\"i\":1,\"s\":\"x\"}]}")]
    [Arguments("{\"id\":1,\"choice\":{\"missing\":1}}")]
    [Arguments("{\"id\":1,\"choice\":42}")]
    public async Task InvalidShapes_RejectWithoutPublishing(string json)
    {
        using var root = new TransferRoot();
        _ = await root.ExecuteAsync($"CREATE TABLE target ({Columns})");
        await File.WriteAllTextAsync(root.Combine(FileName), json);
        var version = root.Database.Current.Version;
        await Assert.That(async () => await root.ExecuteAsync($"COPY target FROM '{FileName}'")).Throws<FormatException>();
        await Assert.That(root.Database.Current.Version).IsEqualTo(version);
    }
}
