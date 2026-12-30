// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ReactiveDB.Tests;

/// <summary>Exercises recovery of persisted tuple and tagged union cells.</summary>
public sealed class SqlTaggedStorageTests
{
    /// <summary>Number of consecutive restore cycles.</summary>
    private const int Passes = 2;

    /// <summary>Rejects a damaged second cell after reading a valid table and row.</summary>
    /// <param name="cell">Replacement JSON for the final tuple.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("""["7"]""")]
    [Arguments("""["7",{"i":"1"},"extra"]""")]
    [Arguments("""["7",{"unknown":"1"}]""")]
    [Arguments("""["7",{}]""")]
    [Arguments("""["7",{"i":"1","s":"two"}]""")]
    [Arguments("""["bad",{"i":"1"}]""")]
    [Arguments("""["7",{"i":"bad"}]""")]
    public async Task RejectsDamagedCheckpoint(string cell)
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, "nested.dbrx");
        var token = CancellationToken.None;
        try
        {
            await using (var file = await DatabaseFile.OpenAsync(path, new(), token))
            {
                _ = await file.ExecuteSqlAsync("CREATE TABLE first_table (id INTEGER)", token);
                _ = await file.ExecuteSqlAsync("INSERT INTO first_table VALUES (1)", token);
                _ = await file.ExecuteSqlAsync("CREATE TABLE nested_rows (v TUPLE(INTEGER, UNION(i INTEGER, s VARCHAR)))", token);
                _ = await file.ExecuteSqlAsync("INSERT INTO nested_rows VALUES (ROW(1, union_value(i := 1))), (ROW(7, union_value(s := 'marker')))", token);
                await file.CheckpointAsync(token);
            }

            var original = await File.ReadAllBytesAsync(path, token);
            var json = Encoding.UTF8.GetString(original, SHA256.HashSizeInBytes, original.Length - SHA256.HashSizeInBytes);
            var damaged = json.Replace("""["7",{"s":"marker"}]""", cell, StringComparison.Ordinal);
            await Assert.That(damaged).IsNotEqualTo(json);
            var payload = Encoding.UTF8.GetBytes(damaged);
            byte[] image = [.. SHA256.HashData(payload), .. payload];
            await File.WriteAllBytesAsync(path, image, token);
            DatabaseSnapshot? published = null;
            await Assert.That(async () =>
            {
                await using var file = await DatabaseFile.OpenAsync(path, new(), token);
                published = file.Current;
            }).Throws<InvalidDataException>();
            await Assert.That(published).IsNull();
            await Assert.That((await File.ReadAllBytesAsync(path, token)).SequenceEqual(image)).IsTrue();
            await File.WriteAllBytesAsync(path, original, token);
            await using var restored = await DatabaseFile.OpenAsync(path, new(), token);
            var row = await restored.Current.QuerySql("SELECT count(*) AS n FROM nested_rows", token).SingleAsync();
            const long expectedRows = 2;
            await Assert.That(row["n"]).IsEqualTo(expectedRows);
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Rejects corrupted structured cells during direct recovery.</summary>
    /// <param name="declaration">Stored schema.</param>
    /// <param name="cell">Corrupted JSON cell.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("v UNION(i INTEGER, s VARCHAR)", """{"i":"2","I":"3"}""")]
    [Arguments("v TUPLE(INTEGER, VARCHAR)", """[true,"s"]""")]
    [Arguments("v UNION(i INTEGER, s VARCHAR)", """{"unknown":"1"}""")]
    [Arguments("v TUPLE(INTEGER, VARCHAR)", """["1"]""")]
    [Arguments("v TUPLE(INTEGER, VARCHAR)", """["1","a","3"]""")]
    [Arguments("v TUPLE(INTEGER, UNION(i INTEGER, s VARCHAR))", """["1",{"unknown":"2"}]""")]
    public async Task RejectsCorruptCell(string declaration, string cell)
    {
        using var entry = JsonDocument.Parse($"""["fixture","{declaration}",0,[[1,{cell}]]]""");
        await Assert.That(() => SqlTableStorage.Read(entry.RootElement, false, CancellationToken.None)).Throws<FormatException>();
    }

    /// <summary>Preserves active null members separately from null union columns across repeated recovery.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task PreservesActiveNullAcrossRecovery()
    {
        const long secondRow = 2;
        using var entry = JsonDocument.Parse("""["fixture","v UNION(i INTEGER, s VARCHAR)",0,[[1,{"s":null}],[2,null]]]""");
        var table = SqlTableStorage.Read(entry.RootElement, false, CancellationToken.None);
        for (var pass = 0; pass < Passes; pass++)
        {
            await Assert.That(table.Data.Current.Rows[1L].Values[0]).IsNotNull();
            await Assert.That(table.Data.Current.Rows[secondRow].Values[0]).IsNull();
            table = RecoverAgain(table);
        }
    }

    /// <summary>Preserves nested tuple arrays and union objects through repeated storage cycles.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task PreservesNestedCellsAcrossRecovery()
    {
        const int width = 2;
        const long expected = 7;
        using var entry = JsonDocument.Parse("""["fixture","v TUPLE(INTEGER, UNION(s VARCHAR, i INTEGER))",0,[[1,["7",{"s":"value"}]]]]""");
        var table = SqlTableStorage.Read(entry.RootElement, false, CancellationToken.None);
        for (var pass = 0; pass < Passes; pass++)
        {
            var tuple = (SqlTuple)table.Data.Current.Rows[1L].Values[0]!;
            await Assert.That(tuple.Count).IsEqualTo(width);
            await Assert.That(Convert.ToInt64(tuple[0], System.Globalization.CultureInfo.InvariantCulture)).IsEqualTo(expected);
            await Assert.That(tuple[1]).IsNotNull();
            table = RecoverAgain(table);
        }
    }

    /// <summary>Restores positional fields inside lists without treating them as another dimension.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RecoversTupleList()
    {
        using var entry = JsonDocument.Parse("""["fixture","v TUPLE(INTEGER, VARCHAR)[]",0,[[1,[["1","one"],null]]]]""");
        var table = RecoverAgain(SqlTableStorage.Read(entry.RootElement, false, CancellationToken.None));
        var list = (IReadOnlyList<object?>)table.Data.Current.Rows[1L].Values[0]!;
        var tuple = (SqlTuple)list[0]!;
        await Assert.That(tuple[0]).IsEqualTo(1);
        await Assert.That(tuple[1]).IsEqualTo("one");
        await Assert.That(list[1]).IsNull();
    }

    /// <summary>Writes a complete table record and restores it using the ordinary storage reader.</summary>
    /// <param name="table">Recovered table.</param>
    /// <returns>New recovered table.</returns>
    private static SqlTable RecoverAgain(SqlTable table)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartArray();
            writer.WriteStringValue("fixture");
            SqlTableStorage.Write(writer, table, null, null, CancellationToken.None);
            writer.WriteEndArray();
        }

        using var entry = JsonDocument.Parse(Encoding.UTF8.GetString(stream.ToArray()));
        return SqlTableStorage.Read(entry.RootElement, false, CancellationToken.None);
    }
}
