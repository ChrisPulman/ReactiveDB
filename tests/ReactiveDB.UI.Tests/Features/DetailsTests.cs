// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Features;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Tests.Views;
using ReactiveDB.UI.Views;
using ReactiveDB.UI.Views.DataFiles;

namespace ReactiveDB.UI.Tests.Features;

/// <summary>Checks the Details section of data files with real key presses.</summary>
public sealed class DetailsTests
{
    /// <summary>Title of the first list.</summary>
    private const string Overview = "Overview";

    /// <summary>Parquet file with a structure.</summary>
    private const string Nested = "nested.parquet";

    /// <summary>The keyboard selects a list, sorts it and shows the complete value.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task KeyboardSelectsAndSortsLists()
    {
        using var directory = new TemporaryDirectory();
        await FileWindow.WriteAsync(directory);
        await Interface.RunAsync(async view =>
        {
            var session = await FileWindow.OpenAsync(view, directory.Path);
            var section = await FileWindow.DetailsAsync(view, session, "bloom.parquet");
            await Assert.That(section.Current).IsEqualTo(Overview);
            await Assert.That(FileWindow.Row(section, 0)).IsEqualTo("Format|Parquet");
            var first = FileWindow.Row(section, 0);
            PressHeader(section);
            await Assert.That(FileWindow.Row(section, 0)).IsNotEqualTo(first);
            PressHeader(section);
            PressHeader(section);
            await Assert.That(FileWindow.Row(section, 0)).IsEqualTo(first);
            var selector = FileWindow.Input<ComboBox>(section.View, "List");
            _ = selector.Focus();
            Interface.Press(view, PhysicalKey.ArrowDown);
            await Interface.UntilAsync(() => section.Current != Overview && !section.IsLoading);
            await Assert.That(section.Current).IsEqualTo("Row groups");
            section.Select("Bloom filters");
            await Interface.UntilAsync(() => section.Current == "Bloom filters" && !section.IsLoading);
            await Assert.That(Interface.Find<Button>(view, static button => Interface.NameOf(button) == "Test a value…").IsVisible).IsTrue();
        });
    }

    /// <summary>Enter opens an old version of a lake table as another entry, which can be removed again.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EnterOpensAnOldVersion()
    {
        using var directory = new TemporaryDirectory();
        await FileWindow.WriteAsync(directory);
        await Interface.RunAsync(async view =>
        {
            var session = await FileWindow.OpenAsync(view, directory.Path);
            var section = await FileWindow.DetailsAsync(view, session, FileWindow.Lake);
            section.Select("Versions");
            await Interface.UntilAsync(() => section.Current == "Versions");
            section.Focus();
            Interface.Press(view, PhysicalKey.End, RawInputModifiers.Control);
            Interface.Press(view, PhysicalKey.Enter);
            await Interface.UntilAsync(() => view.Shell.Pages.Items.Count > 1);
            await Assert.That(view.Shell.Pages.Current!.Item!.Name).IsEqualTo("orders_v0");
            await Assert.That(view.Shell.Work.Latest.Value.Text).Contains("Added orders_v0");
            await view.Shell.Commands.RunAsync(FilesFeature.RemoveEntry);
            await Assert.That(view.Shell.Pages.Items.Count).IsEqualTo(1);
            await Assert.That(session.Find(new(CatalogKind.Table, "orders_v0"))).IsNull();
        });
    }

    /// <summary>A file that was deleted is explained, and F5 reads it when it is back.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MissingFilesAreExplained()
    {
        using var directory = new TemporaryDirectory();
        await FileWindow.WriteAsync(directory);
        await Interface.RunAsync(async view =>
        {
            var session = await FileWindow.OpenAsync(view, directory.Path);
            var item = await FileWindow.ItemAsync(session, Nested);
            File.Move(directory.File(Nested), directory.File("away.bin"));
            var section = (DetailsSection)view.Shell.OpenTable(session, item, FilesFeature.Details)!.Current!;
            await Interface.UntilAsync(() => !section.IsLoading);
            await Assert.That(Interface.Find<ErrorPanel>(view).IsVisible).IsTrue();
            File.Move(directory.File("away.bin"), directory.File(Nested));
            section.Focus();
            Interface.Press(view, PhysicalKey.F5);
            await Interface.UntilAsync(() => section.Current == Overview && !section.IsLoading);
            await Assert.That(FileWindow.Row(section, 0)).IsEqualTo("Format|Parquet");
        });
    }

    /// <summary>The details of every format fit into small and large windows in both themes.</summary>
    /// <param name="width">Window width.</param>
    /// <param name="height">Window height.</param>
    /// <param name="theme">Theme.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(640, 420, "Light")]
    [Arguments(1024, 700, "Dark")]
    [Arguments(1280, 860, "Light")]
    [Arguments(1920, 1080, "Dark")]
    public async Task DetailsFit(int width, int height, string theme)
    {
        const double compact = 800;
        using var directory = new TemporaryDirectory();
        await FileWindow.WriteAsync(directory);
        await Interface.RunAsync(
            settings => settings with { Theme = Enum.Parse<ThemeChoice>(theme) },
            async (_, view) =>
            {
                var session = await FileWindow.OpenAsync(view, directory.Path);
                Interface.Resize(view, width, height);
                foreach (var name in (string[])["bloom.parquet", "nested", "events", FileWindow.Text, FileWindow.Lake, "sales"])
                {
                    var section = await FileWindow.DetailsAsync(view, session, name);
                    await Assert.That(string.Join('\n', LayoutCheck.Problems(width < compact ? section.View : view))).IsEmpty().Because(name);
                }
            });
    }

    /// <summary>Clicks the header of the first column.</summary>
    /// <param name="section">Section.</param>
    private static void PressHeader(DetailsSection section)
    {
        const double inside = 10;
        var grid = section.Grid;
        var window = TopLevel.GetTopLevel(grid)!;
        var point = grid.TranslatePoint(new(grid.Gutter + inside, inside), window)!.Value;
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }
}
