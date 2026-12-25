// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using Avalonia.Controls;
using Avalonia.Input;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Features.Tables;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Tests.Data;
using ReactiveDB.UI.Tests.Views;

namespace ReactiveDB.UI.Tests.Features.Tables;

/// <summary>Checks the rows of special tables and of files.</summary>
public sealed class TableSourcesTests
{
    /// <summary>Column of the names.</summary>
    private const string Name = "name";

    /// <summary>Column of the bytes.</summary>
    private const string Content = "content";

    /// <summary>Name of a small table.</summary>
    private const string Notes = "notes";

    /// <summary>Comparison with two limits.</summary>
    private const string Between = "is between";

    /// <summary>Third row.</summary>
    private const int Third = 2;

    /// <summary>Characters of a long text that the window of a value shows.</summary>
    private const int ShownCharacters = 100_000;

    /// <summary>Rows of the large table, too many to read all of them.</summary>
    private const int ManyRows = 250_000;

    /// <summary>Statements that create the large table.</summary>
    private static readonly string Large = $"CREATE TABLE big (id INTEGER PRIMARY KEY, name VARCHAR); INSERT INTO big SELECT i, 'row ' || i FROM range({ManyRows}) r(i);";

    /// <summary>Stored bytes appear in the dialog and in the form, where nobody can change them by accident.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ShowsStoredBytes() => TablePage.RunAsync("CREATE TABLE files (id INTEGER PRIMARY KEY, content BLOB); INSERT INTO files VALUES (1, NULL);", "files", static async page =>
    {
        page.Select(0, Content);
        await Assert.That(page.Rows.Edits!.Set(0, 1, "Some bytes"u8.ToArray())).IsNull();
        await page.SaveAsync();
        await Assert.That(page.Section.IsChanged).IsFalse();
        page.Press(PhysicalKey.F2, RawInputModifiers.Shift);
        var dialog = await page.DialogAsync();
        await Assert.That(Interface.Find<TextBox>(dialog).Text).Contains("53 6F 6D 65 20 62 79 74 65 73").And.Contains("Some bytes");
        await Assert.That(Interface.Find<TextBox>(dialog).IsReadOnly).IsTrue();
        page.Press(PhysicalKey.Escape);
        await page.ClosedAsync();
        page.Press(PhysicalKey.Enter, RawInputModifiers.Alt);
        await Interface.UntilAsync(() => page.Layout.Form.IsVisible);
        var field = Interface.Find<TextBox>(page.Layout.Form, static box => box.Text?.StartsWith("0x", StringComparison.Ordinal) is true);
        await Assert.That(field.IsReadOnly).IsTrue();
        await Assert.That(page.Problems()).IsEmpty();
    });

    /// <summary>The window of a value shows the beginning of a very long text, which stays as it is.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ShortensLongText() => TablePage.RunAsync("CREATE TABLE notes (id INTEGER PRIMARY KEY, name VARCHAR); INSERT INTO notes VALUES (1, repeat('long ', 600000))", Notes, static async page =>
    {
        page.Select(0, Name);
        page.Press(PhysicalKey.F2);
        var dialog = await page.DialogAsync();
        var box = Interface.Find<TextBox>(dialog);
        await Assert.That(box.Text!.Length).IsEqualTo(ShownCharacters);
        await Assert.That(box.IsReadOnly).IsTrue();
        _ = Interface.Find<TextBlock>(dialog, static text => text.Text?.StartsWith("3,000,000 characters. This window shows the first 100,000", StringComparison.Ordinal) is true);
        await Assert.That(page.Problems()).IsEmpty();
        page.Click("Use this value");
        await page.ClosedAsync();
        await Assert.That(page.Section.IsChanged).IsFalse();
    });

    /// <summary>A text file must be Unicode, because other characters would be replaced without a word.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReadsUnicodeFiles()
    {
        using var directory = new TemporaryDirectory();
        var path = directory.File("value.txt");
        await File.WriteAllTextAsync(path, "Café", Encoding.Unicode);
        await Assert.That(await ValueDialog.ReadTextAsync(path)).IsEqualTo("Café");
        await File.WriteAllBytesAsync(path, Encoding.Latin1.GetBytes("Café"));
        await Assert.That(async () => await ValueDialog.ReadTextAsync(path)).Throws<InputException>();
    }

    /// <summary>The list of tables counts the rows again after rows were added.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task CountsAddedRows() => TablePage.RunAsync("CREATE TABLE notes (id INTEGER PRIMARY KEY, name VARCHAR);", Notes, static async page =>
    {
        page.Press(PhysicalKey.Insert);
        page.Type("1");
        page.Press(PhysicalKey.Enter);
        await page.SaveAsync();
        await Interface.UntilAsync(() => page.Shell.Explorer.FindTable(page.Section.Session, Notes) is { Rows: 1 });
        await Assert.That(page.Layout.Status.Text).IsEqualTo("1 row");
    });

    /// <summary>Equal rows of a table without key are all shown, and the page tells why they cannot be changed.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ReadsRowsWithoutKey() => TablePage.RunAsync("CREATE TABLE notes (name VARCHAR); INSERT INTO notes VALUES ('b'), ('a'), ('b');", Notes, static async page =>
    {
        await Assert.That(page.Layout.Restriction.Text).Contains("no primary key");
        page.ClickHeader(Name);
        await page.SettleAsync();
        await Assert.That(page.Texts(Name)).IsEqualTo("a b b");
        page.Select(0, Name);
        page.Type("x");
        await Assert.That(page.Grid.Editor).IsNull();
        await Assert.That(page.Text(0, Name)).IsEqualTo("a");
        page.Press(PhysicalKey.Insert);
        await Assert.That(page.Rows.Rows.Count).IsEqualTo(Third + 1);
    });

    /// <summary>The rows of a text file are ordered, filtered and searched like those of a table.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReadsFiles()
    {
        using var directory = new TemporaryDirectory();
        var path = directory.File("a.csv");
        await File.WriteAllTextAsync(path, "id,name\n1,Tea\n2,Coffee\n3,Water\n");
        await Interface.RunAsync(async view =>
        {
            var session = await FileSession.OpenAsync(path, CancellationToken.None);
            var page = await TablePage.OpenAsync(view, session, (await SessionReader.ItemsAsync(session, null)).GetAt(0).Value);
            await Assert.That(page.Texts(Name)).IsEqualTo("Tea Coffee Water");
            await Assert.That(page.Layout.Status.Text).IsEqualTo("3 rows");
            await Assert.That(page.Layout.Restriction.IsVisible).IsTrue();
            page.ClickHeader(Name);
            await page.SettleAsync();
            await Assert.That(page.Texts(Name)).IsEqualTo("Coffee Tea Water");
            page.Select(Third, "id");
            page.Section.FilterByValue(FilterOperator.NotEqual);
            await page.SettleAsync();
            await Assert.That(page.Texts(Name)).IsEqualTo("Coffee Tea");
            await Assert.That(page.Problems()).IsEmpty();
        });
    }

    /// <summary>A large table is read in parts, also at its end.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task KeepsOnlyWhatIsShown() => TablePage.RunAsync(Large, "big", static async page =>
    {
        await Assert.That(page.Layout.Status.Text).IsEqualTo($"{ManyRows:N0} rows");
        page.Press(PhysicalKey.End, RawInputModifiers.Control);
        await page.SettleAsync();
        await Interface.UntilAsync(() => page.Rows.Rows.Row(ManyRows - 1) is not null);
        await Assert.That(page.Text(ManyRows - 1, Name)).IsEqualTo($"row {ManyRows - 1}");
        await Assert.That(page.Rows.Rows.Row(ManyRows / Third) is null).IsTrue();
        await Assert.That(page.Problems()).IsEmpty();
    });

    /// <summary>Two limits and a list of values are typed with the keyboard.</summary>
    /// <param name="comparison">Comparison.</param>
    /// <param name="first">First text.</param>
    /// <param name="second">Second text.</param>
    /// <param name="chip">Explanation of the condition.</param>
    /// <param name="found">Names of the rows.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(Between, "2", "3", "id is between 2 and 3", "Coffee Water")]
    [Arguments("is one of", "1", "3", "id is one of 1, 3", "Tea Water")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task FiltersSeveralValues(string comparison, string first, string second, string chip, string found) => TablePage.RunAsync(
        "CREATE TABLE drinks (id INTEGER PRIMARY KEY, name VARCHAR); INSERT INTO drinks VALUES (1, 'Tea'), (2, 'Coffee'), (3, 'Water'), (4, 'Milk');",
        "drinks",
        async page =>
        {
            page.Select(0, "id");
            page.Press(PhysicalKey.L, RawInputModifiers.Control);
            page.Press(PhysicalKey.Tab, RawInputModifiers.Shift);
            var list = (ComboBox)Interface.Focused(page.View)!;
            for (var index = 0; index < list.ItemCount && list.SelectedItem as string != comparison; index++)
            {
                page.Press(PhysicalKey.ArrowDown);
            }

            page.Press(PhysicalKey.Tab);
            page.Type(first);
            page.Press(comparison == Between ? PhysicalKey.Tab : PhysicalKey.Enter);
            page.Type(second);
            await Assert.That(page.Problems()).IsEmpty();
            page.Press(PhysicalKey.Enter, RawInputModifiers.Control);
            await page.SettleAsync();
            await Assert.That(page.Chips()).IsEqualTo(chip);
            await Assert.That(page.Texts(Name)).IsEqualTo(found);
        });
}
