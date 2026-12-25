// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Transfer;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Tests.Data.Transfer;

/// <summary>Checks names, keys and numbers of imported rows.</summary>
public sealed class ImportRulesTests
{
    /// <summary>File with the same key twice.</summary>
    private const string Repeated = "id,name\n1,one\n1,uno\n2,two\n";

    /// <summary>Name of the destination.</summary>
    private const string Items = "items";

    /// <summary>Rows with different keys.</summary>
    private const int Different = 2;

    /// <summary>A column with exactly the same name wins over a similar one, whatever the order is.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task SameNameWins()
    {
        using var directory = new TemporaryDirectory();
        await using var session = SourceFactory.CreateMemory(1);
        _ = await session.ExecuteAsync("CREATE TABLE items (ab INTEGER, a_b INTEGER, _ INTEGER)", CancellationToken.None);
        var rows = await ImportFiles.ReadAsync(directory, "similar.csv", "a_b,A-B,ab,%\n1,2,3,4\n");
        var plan = await ImportFiles.PlanAsync(rows, session, new(CatalogKind.Table, Items), ImportMode.Add);
        await Assert.That(string.Join('|', Array.ConvertAll([.. plan.Columns], static column => column.Name))).IsEqualTo("a_b||ab|");
        _ = await ImportFiles.RunAsync(plan);
        await Assert.That(await SessionReader.TextAsync(session, "SELECT ab, a_b FROM items")).IsEqualTo("3|1");
    }

    /// <summary>Letters of every language stay in the names of new columns.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task NamesKeepTheirLetters()
    {
        using var directory = new TemporaryDirectory();
        await using var session = SourceFactory.CreateMemory(1);
        var rows = await ImportFiles.ReadAsync(directory, "names.csv", "größe,姓名,First name,1é,from,%%\n1,2,3,4,5,6\n");
        var plan = await ImportFiles.PlanAsync(rows, session, new(CatalogKind.Table, Items), ImportMode.Create);
        await Assert.That(string.Join('|', Array.ConvertAll([.. plan.Columns], static column => column.Name))).IsEqualTo("größe|姓名|First_name|_1é|_from|column6");
        _ = await ImportFiles.RunAsync(plan);
        await Assert.That(await SessionReader.TextAsync(session, "SELECT größe, 姓名 FROM items")).IsEqualTo("1|2");
    }

    /// <summary>A text column of a new MySQL table gets a type that a key accepts when the user adds it to the key, unless the user wrote a type.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task KeyChangesTheSuggestedType()
    {
        const string written = "CHAR(3)";
        using var directory = new TemporaryDirectory();
        var rows = await ImportFiles.ReadAsync(directory, "codes.csv", "code,price\nabc,1\nabd,2\n");
        var column = ImportMapping.ForNew(rows, CultureInfo.InvariantCulture, ProviderDialect.MySql)[0];
        await Assert.That(column.Type).IsEqualTo("LONGTEXT");
        await Assert.That(column.WithKey(true)).IsEqualTo(column with { IsKey = true, Type = "VARCHAR(255)" });
        await Assert.That(column.WithKey(true).WithKey(false)).IsEqualTo(column);
        await Assert.That((column with { Type = written }).WithKey(true).Type).IsEqualTo(written);
        await Assert.That(ImportMapping.ForNew(rows, CultureInfo.InvariantCulture, null)[0].WithKey(true).Type).IsEqualTo("VARCHAR");
    }

    /// <summary>A key that occurs twice in the file stops the import with a reason, or is listed when damaged rows are left out.</summary>
    /// <param name="adapter">Destination.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [Arguments("")]
    [Arguments(Servers.Sqlite)]
    [Arguments(Servers.PostgreSql)]
    [Arguments(Servers.MySql)]
    [Arguments(Servers.SqlServer)]
    public async Task RepeatedKeysAreListed(string adapter)
    {
        await using var scope = adapter.Length == 0 ? null : await Servers.TryOpenAsync(adapter);
        if (scope is null && adapter.Length != 0)
        {
            return;
        }

        using var directory = new TemporaryDirectory();
        await using var memory = SourceFactory.CreateMemory(1);
        var session = scope?.Session ?? (IDataSession)memory;
        var item = new CatalogItem(CatalogKind.Table, Items, scope?.Schema);
        var plan = await ImportFiles.PlanAsync(await ImportFiles.ReadAsync(directory, "keys.csv", Repeated), session, item, ImportMode.Create);
        plan = plan with { Columns = Array.ConvertAll([.. plan.Columns], static column => column with { IsKey = column.Name == "id" }) };
        var refused = await Assert.That(() => ImportFiles.RunAsync(plan)).Throws<InputException>();
        await Assert.That(refused!.Message).Contains("has the same key as another one. Nothing was imported.");
        var result = await ImportFiles.RunAsync(plan with { SkipsErrors = true });
        await Assert.That(result.Stored).IsEqualTo(Different);
        await Assert.That(result.Problems[0].Text).IsEqualTo("Row 2, column 'id', value \"1\": An earlier row has the same key.");
        var again = await ImportFiles.PlanAsync(plan.Rows, session, item, ImportMode.Add);
        var stored = await Assert.That(() => ImportFiles.RunAsync(again with { SkipsErrors = true })).Throws<InputException>();
        await Assert.That(stored!.Message).EndsWith("has a key that is stored already. Nothing was imported. Update existing rows, or add only rows with a new key.");
    }

    /// <summary>A row that breaks a rule of the table is named by its number in the file, although an earlier row was left out.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task RowNumbersCountEveryRow()
    {
        using var directory = new TemporaryDirectory();
        await using var session = SourceFactory.CreateMemory(1);
        _ = await session.ExecuteAsync("CREATE TABLE items (id INTEGER, amount INTEGER CHECK (amount > 0))", CancellationToken.None);
        var rows = await ImportFiles.ReadAsync(directory, "rules.csv", "id,amount\n1,1\nx,2\n3,3\n4,-1\n");
        var plan = await ImportFiles.PlanAsync(rows, session, new(CatalogKind.Table, Items), ImportMode.Add);
        var refused = await Assert.That(() => ImportFiles.RunAsync(plan with { SkipsErrors = true })).ThrowsException();
        await Assert.That(refused!.Message).StartsWith("Row 4:");
    }

    /// <summary>Numbers in the form that programs write are recognized, and codes that look like them stay text.</summary>
    /// <param name="value">Value in the file.</param>
    /// <param name="type">Expected type.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [Arguments("1E-07", "DOUBLE")]
    [Arguments("-2.5e+300", "DOUBLE")]
    [Arguments("0.30000000000000004", "DOUBLE")]
    [Arguments("0.3000000000000000", "DOUBLE")]
    [Arguments("1.234567890123456789", "VARCHAR")]
    [Arguments("12E3", "VARCHAR")]
    [Arguments("E-7", "VARCHAR")]
    [Arguments("1E-", "VARCHAR")]
    public async Task ExponentsAreRecognized(string value, string type)
    {
        using var directory = new TemporaryDirectory();
        var rows = await ImportFiles.ReadAsync(directory, "numbers.csv", $"id,value\n1,{value}\n");
        await Assert.That(ImportMapping.ForNew(rows, CultureInfo.InvariantCulture, null)[1].Type).IsEqualTo(type);
    }

    /// <summary>A range of a worksheet is read, and a wrong one is explained.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task RangesAreRead()
    {
        using var directory = new TemporaryDirectory();
        await using var session = SourceFactory.CreateMemory(1);
        _ = await session.ExecuteAsync("CREATE TABLE items (id INTEGER, name VARCHAR); INSERT INTO items VALUES (1, 'a'), (2, 'b')", CancellationToken.None);
        var file = new ExportFile(directory.File("items.xlsx"), [token => TransferSource.FromRelationAsync(session, new(CatalogKind.Table, Items), token)]);
        _ = await ExportRun.SaveAsync(ExportFormat.ForPath(file.Path)!, ExportOptions.Default, [file], false, new Progress<WorkProgress>(), CancellationToken.None);
        await using var source = await ImportSource.OpenAsync([file.Path], CancellationToken.None);
        var rows = await source.Items[0].OpenAsync(new(Range: "B1:B2"), CancellationToken.None);
        await Assert.That(string.Join('|', Array.ConvertAll([.. rows.Columns], static column => column.Name))).IsEqualTo("name");
        await Assert.That(rows.Sample.Count).IsEqualTo(1);
        var refused = await Assert.That(async () => await source.Items[0].OpenAsync(new(Range: "B2:A1"), CancellationToken.None)).Throws<InputException>();
        await Assert.That(refused!.Message).IsEqualTo("'B2:A1' is not a range of cells. Enter the first and the last cell, such as B3:F200.");
    }

    /// <summary>A number with more digits than .NET decimals is stored exactly when the column has room for it, and is refused with the reason otherwise.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task LongNumbersAreStoredOrExplained()
    {
        using var directory = new TemporaryDirectory();
        await using var session = SourceFactory.CreateMemory(1);
        _ = await session.ExecuteAsync("CREATE TABLE items (amount DECIMAL(38,0))", CancellationToken.None);
        const string number = "12345678901234567890123456789012345678";
        var item = new CatalogItem(CatalogKind.Table, Items);
        _ = await ImportFiles.RunAsync(await ImportFiles.PlanAsync(await ImportFiles.ReadAsync(directory, "long.csv", $"amount\n{number}\n"), session, item, ImportMode.Add));
        await Assert.That(await SessionReader.TextAsync(session, "SELECT * FROM items")).IsEqualTo(number);
        var rows = await ImportFiles.ReadAsync(directory, "longer.csv", $"amount\n{number}0\n");
        var refused = await Assert.That(async () => await ImportFiles.RunAsync(await ImportFiles.PlanAsync(rows, session, item, ImportMode.Add))).Throws<InputException>();
        await Assert.That(refused!.Message).Contains("The number is too large. Enter at most 38 digits before the decimal separator.");
    }
}
