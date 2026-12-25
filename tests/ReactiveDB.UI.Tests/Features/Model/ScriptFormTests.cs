// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Input;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Features;
using ReactiveDB.UI.Tests.Data.Model;
using ReactiveDB.UI.Tests.Features.Design;
using ReactiveDB.UI.Tests.Views;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Tests.Features.Model;

/// <summary>Writes scripts and descriptions through their dialogs.</summary>
public sealed class ScriptFormTests
{
    /// <summary>Tables of the test.</summary>
    private const string Tables = "CREATE TABLE customers (id INTEGER PRIMARY KEY, name VARCHAR); INSERT INTO customers VALUES (1, 'Ana'), (2, 'Ben');";

    /// <summary>Smallest window width.</summary>
    private const double SmallestWidth = 640;

    /// <summary>Smallest window height.</summary>
    private const double SmallestHeight = 420;

    /// <summary>File name of a description.</summary>
    private const string WebPage = "shop.html";

    /// <summary>Button that writes a description.</summary>
    private const string Describe = "Write description";

    /// <summary>Explains a name without a folder.</summary>
    private const string FullPath = "Enter the full path, such as";

    /// <summary>Button that writes a script.</summary>
    private const string Write = "Write script";

    /// <summary>Longest wait for a dialog.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    /// <summary>The keyboard selects another product and rows, and the script opens in an editor.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task KeysWriteAnEditorScript() => ModelSources.ShowAsync(ModelSources.Native, Tables, static async (view, _) =>
    {
        Interface.Resize(view, SmallestWidth, SmallestHeight);
        var shown = FormProbe.Open(view, ModelFeature.Script);
        await FormProbe.CheckAsync(view);
        Interface.Press(view, PhysicalKey.ArrowDown);
        Interface.Press(view, PhysicalKey.Tab);
        Interface.Press(view, PhysicalKey.Tab);
        Interface.Press(view, PhysicalKey.Space);
        Interface.Press(view, PhysicalKey.Tab);
        await Assert.That(FormProbe.NameOf(Interface.Focused(view))).IsEqualTo("Most rows of each table");
        Interface.Type(view, "1");
        Interface.Press(view, PhysicalKey.Enter);
        await shown;
        var editor = Interface.Find<QueryView>(view);
        await Assert.That(view.Shell.Work.Latest.Value.Text).Contains("Wrote 1 table and 1 row. 1 table has more rows than the script.");
        await Assert.That(editor.Sql).Contains("for PostgreSQL").And.Contains("CREATE TABLE \"customers\"").And.Contains("(1, 'Ana')").And.DoesNotContain("Ben");
    });

    /// <summary>A database with functions and sequences but without tables has a script too.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task WritesFunctionsWithoutTables() => ModelSources.ShowAsync(ModelSources.Native, "CREATE MACRO twice(x) AS x * 2; CREATE SEQUENCE numbers START 5;", static async (view, _) =>
    {
        var shown = FormProbe.Open(view, ModelFeature.Script);
        await FormProbe.CheckAsync(view);
        Interface.Click(view.Shell.Dialogs, Write);
        await shown.WaitAsync(Patience);
        await Assert.That(Interface.Find<QueryView>(view).Sql).Contains("MACRO twice").And.Contains("SEQUENCE numbers START 5");
    });

    /// <summary>A name without a folder or with an unknown ending is explained, because the file would be written where nobody finds it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ExplainsUnusableFileNames() => ModelSources.ShowAsync(ModelSources.Native, Tables, static async (view, _) =>
    {
        var shown = FormProbe.Open(view, ModelFeature.Dictionary);
        await FormProbe.SetAsync(view, nameof(File), WebPage);
        Interface.Click(view.Shell.Dialogs, Describe);
        await Interface.UntilAsync(() => DesignWindow.Texts(view.Shell.Dialogs).Contains(FullPath, StringComparison.Ordinal));
        await FormProbe.SetAsync(view, nameof(File), Path.Combine(Path.GetTempPath(), "shop.txt"));
        Interface.Click(view.Shell.Dialogs, Describe);
        await Interface.UntilAsync(() => DesignWindow.Texts(view.Shell.Dialogs).Contains("End the name in .html or .md.", StringComparison.Ordinal));
        Interface.Press(view, PhysicalKey.Escape);
        await shown.WaitAsync(Patience);
        await Assert.That(File.Exists(WebPage)).IsFalse();
        shown = FormProbe.Open(view, ModelFeature.Script);
        await Interface.UntilAsync(() => view.Shell.Dialogs.IsOpen);
        FormProbe.Find<ComboBox>(view, "Result").SelectedIndex = 1;
        await FormProbe.SetAsync(view, nameof(File), "shop.sql");
        Interface.Click(view.Shell.Dialogs, Write);
        await Interface.UntilAsync(() => DesignWindow.Texts(view.Shell.Dialogs).Contains(FullPath, StringComparison.Ordinal));
        Interface.Press(view, PhysicalKey.Escape);
        await shown.WaitAsync(Patience);
    });

    /// <summary>The list of what uses an entry continues with the followed entry after going back.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ReturnsToTheFollowedEntry() => ModelSources.ShowAsync(
        ModelSources.Native,
        """
        CREATE TABLE stores (id INTEGER PRIMARY KEY);
        CREATE TABLE a (store INTEGER REFERENCES stores(id));
        CREATE TABLE b (id INTEGER PRIMARY KEY, store INTEGER REFERENCES stores(id));
        CREATE TABLE c (b INTEGER REFERENCES b(id));
        """,
        static async (view, _) =>
        {
            var shown = FormProbe.Open(view, ModelFeature.Uses, new(CatalogKind.Table, "stores", "main"));
            await Interface.UntilAsync(() => DesignWindow.Texts(view.Shell.Dialogs).Contains("2 entries use stores.", StringComparison.Ordinal));
            var list = Interface.Find<ListBox>(view.Shell.Dialogs);
            Interface.Press(view, PhysicalKey.ArrowDown);
            Interface.Press(view, PhysicalKey.ArrowRight, RawInputModifiers.Alt);
            await Interface.UntilAsync(() => DesignWindow.Texts(view.Shell.Dialogs).Contains("1 entry uses b.", StringComparison.Ordinal));
            Interface.Press(view, PhysicalKey.ArrowLeft, RawInputModifiers.Alt);
            await Assert.That(DesignWindow.Texts(view.Shell.Dialogs)).Contains("2 entries use stores.");
            await Assert.That(list.SelectedIndex).IsEqualTo(1);
            Interface.Press(view, PhysicalKey.Escape);
            await shown.WaitAsync(Patience);
        });

    /// <summary>A script and both descriptions are saved, and a failed script keeps the earlier file.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SavesFiles()
    {
        using var directory = new TemporaryDirectory();
        await ModelSources.ShowAsync(ModelSources.Native, Tables, async (view, _) =>
        {
            var script = directory.File("shop.sql");
            var shown = FormProbe.Open(view, ModelFeature.Script);
            FormProbe.Find<ComboBox>(view, "Result").SelectedIndex = 1;
            await FormProbe.SetAsync(view, nameof(File), script);
            Interface.Click(view.Shell.Dialogs, "Write script");
            await shown;
            await Assert.That(await File.ReadAllTextAsync(script)).Contains("CREATE TABLE main.customers").And.DoesNotContain("INSERT");
            foreach (var name in (string[])["shop.md", WebPage])
            {
                shown = FormProbe.Open(view, ModelFeature.Dictionary);
                await FormProbe.CheckAsync(view);
                await FormProbe.SetAsync(view, nameof(File), directory.File(name));
                Interface.Click(view.Shell.Dialogs, Describe);
                await shown;
            }

            await Assert.That(await File.ReadAllTextAsync(directory.File("shop.md"))).Contains("## customers");
            await Assert.That(await File.ReadAllTextAsync(directory.File(WebPage))).Contains("<svg").And.Contains("var(--text)");
            await Assert.That(Directory.GetFiles(Path.GetDirectoryName(script)!, "*.tmp")).IsEmpty();
        });
    }
}
