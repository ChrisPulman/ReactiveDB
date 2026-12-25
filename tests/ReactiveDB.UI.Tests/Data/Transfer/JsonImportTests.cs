// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Transfer;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Tests.Data.Transfer;

/// <summary>Checks that JSON files are read completely.</summary>
public sealed class JsonImportTests
{
    /// <summary>Rows without the optional field.</summary>
    private const int FirstRows = 1500;

    /// <summary>All rows of the long file.</summary>
    private const int AllRows = 1600;

    /// <summary>Good rows of a damaged file.</summary>
    private const int GoodRows = 2;

    /// <summary>Table that receives the rows.</summary>
    private static readonly CatalogItem Item = new(CatalogKind.Table, "items");

    /// <summary>A field and a type that first appear behind the sample have a column that accepts them.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task LateFieldsHaveColumns()
    {
        using var directory = new TemporaryDirectory();
        var text = new StringBuilder();
        for (var index = 0; index < AllRows; index++)
        {
            _ = text.Append(index < FirstRows ? $"{{\"id\":{index}}}\n" : $"{{\"id\":{index}.5,\"note\":\"late\"}}\n");
        }

        await using var session = SourceFactory.CreateMemory(1);
        var plan = await ImportFiles.PlanAsync(await ImportFiles.ReadAsync(directory, "late.jsonl", text.ToString()), session, Item, ImportMode.Create);
        await Assert.That(plan.Rows.Count).IsEqualTo(AllRows);
        await Assert.That(string.Join('|', Array.ConvertAll([.. plan.Columns], static column => $"{column.Name} {column.Type}"))).IsEqualTo("id DECIMAL(28,1)|note VARCHAR");
        await Assert.That((await ImportFiles.RunAsync(plan)).Stored).IsEqualTo(AllRows);
        await Assert.That(await SessionReader.TextAsync(session, "SELECT count(note), max(id) FROM items")).IsEqualTo("100|1599.5");
    }

    /// <summary>A damaged line is listed, and the lines behind it are stored.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task DamagedLinesAreListed()
    {
        using var directory = new TemporaryDirectory();
        await using var session = SourceFactory.CreateMemory(1);
        var rows = await ImportFiles.ReadAsync(directory, "damaged.jsonl", "{\"id\":1}\nno json\n\n{\"id\":2}\n");
        var result = await ImportFiles.RunAsync(await ImportFiles.PlanAsync(rows, session, Item, ImportMode.Create) with { SkipsErrors = true });
        await Assert.That(result.Stored).IsEqualTo(GoodRows);
        await Assert.That(result.Problems[0].Text).StartsWith("Row 2: The line is not JSON.");
    }

    /// <summary>Reads a list, single objects and plain values.</summary>
    /// <param name="text">Content of the file.</param>
    /// <param name="types">Expected columns.</param>
    /// <param name="stored">Expected rows.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [Arguments("""[{"a":1,"b":true},{"b":null,"a":2,"c":{"d":[1, 2]}}]""", "a BIGINT|b BOOLEAN|c VARCHAR", """1|true|NULL;2|NULL|{"d":[1, 2]}""")]
    [Arguments("""{"a":"2026-01-31"} {"a":"2026-02-01"}""", "a DATE", "2026-01-31;2026-02-01")]
    [Arguments("[12345678901234567890, 1]", "value DECIMAL(28,0)", "12345678901234567890;1")]
    [Arguments("""[{"A":1,"a":2}]""", "A BIGINT|a_2 BIGINT", "1|2")]
    public async Task EveryShapeIsRead(string text, string types, string stored)
    {
        using var directory = new TemporaryDirectory();
        await using var session = SourceFactory.CreateMemory(1);
        var plan = await ImportFiles.PlanAsync(await ImportFiles.ReadAsync(directory, "shape.json", text), session, Item, ImportMode.Create);
        await Assert.That(string.Join('|', Array.ConvertAll([.. plan.Columns], static column => $"{column.Name} {column.Type}"))).IsEqualTo(types);
        _ = await ImportFiles.RunAsync(plan);
        await Assert.That(await SessionReader.TextAsync(session, "SELECT * FROM items")).IsEqualTo(stored);
    }

    /// <summary>Text that is not JSON is named with its file.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task DamagedListIsRefused()
    {
        using var directory = new TemporaryDirectory();
        var refused = await Assert.That(() => ImportFiles.ReadAsync(directory, "cut.json", """[{"a":1},""")).Throws<InputException>();
        await Assert.That(refused!.Message).StartsWith("cut.json is not valid JSON.");
    }

    /// <summary>Exported bytes and numbers return unchanged from both forms of JSON.</summary>
    /// <param name="extension">Format.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [Arguments(".json")]
    [Arguments(".jsonl.gz")]
    public async Task ExportedValuesReturn(string extension)
    {
        using var directory = new TemporaryDirectory();
        await using var source = SourceFactory.CreateMemory(1);
        const string values = "SELECT 1, '\\x00\\xFF\\x27'::BLOB, 0.30000000000000004::DOUBLE, 1234567890123456.7891 UNION ALL SELECT 2, ''::BLOB, 5e-324::DOUBLE, -0.0001";
        const string table = "CREATE TABLE items (id INTEGER PRIMARY KEY, b BLOB, r DOUBLE, d DECIMAL(20,4))";
        _ = await source.ExecuteAsync($"{table}; INSERT INTO items {values}", CancellationToken.None);
        var path = directory.File($"items{extension}");
        var options = ExportOptions.Default with { Compression = extension.EndsWith(".gz", StringComparison.Ordinal) ? QueryCompression.GZip : null };
        var file = new ExportFile(path, [token => TransferSource.FromRelationAsync(source, Item, token)]);
        _ = await ExportRun.SaveAsync(ExportFormat.ForPath(path)!, options, [file], false, new Progress<WorkProgress>(), CancellationToken.None);
        await using var target = SourceFactory.CreateMemory(1);
        _ = await target.ExecuteAsync(table, CancellationToken.None);
        await using var files = await ImportSource.OpenAsync([path], CancellationToken.None);
        var rows = await files.Items[0].OpenAsync(new(), CancellationToken.None);
        _ = await ImportFiles.RunAsync(await ImportFiles.PlanAsync(rows, target, Item, ImportMode.Add));
        await Assert.That(await SessionReader.TextAsync(target, "SELECT * FROM items ORDER BY id")).IsEqualTo(await SessionReader.TextAsync(source, "SELECT * FROM items ORDER BY id"));
    }
}
