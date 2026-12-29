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
using ReactiveDB.UI.Tests.Data.Files;
using ReactiveDB.UI.Tests.Views;
using ReactiveDB.UI.Views;
using ReactiveDB.UI.Views.DataFiles;

namespace ReactiveDB.UI.Tests.Features;

/// <summary>Checks the Details section of data files with real key presses.</summary>
public sealed class DetailsTests
{
    /// <summary>Title of the first list.</summary>
    private const string Overview = "Overview";

    /// <summary>Title of the list with the states of a lake table.</summary>
    private const string Versions = "Versions";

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
            Interface.Focus(selector);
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
            section.Select(Versions);
            await Interface.UntilAsync(() => section.Current == Versions);
            section.Focus();
            Interface.Press(view, PhysicalKey.End, RawInputModifiers.Control);
            Interface.Press(view, PhysicalKey.Enter);
            await Interface.UntilAsync(() => view.Shell.Pages.Items.Count > 1);
            await Assert.That(view.Shell.Pages.Current!.Item!.Name).IsEqualTo("orders_v0");
            await Interface.ReportsAsync(view.Shell.Work, "Added orders_v0");
            await view.Shell.Commands.RunAsync(FilesFeature.RemoveEntry);
            await Assert.That(view.Shell.Pages.Items.Count).IsEqualTo(1);
            await Assert.That(session.Find(new(CatalogKind.Table, "orders_v0"))).IsNull();
        });
    }

    /// <summary>When the versions of a lake table are read again, their order and the chosen version stay, so that Enter opens that version and not the one that has its place now.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReadingAgainKeepsTheChosenVersion()
    {
        const int three = 3;
        const string chosen = "1|";
        using var directory = new TemporaryDirectory();
        await FileWindow.WriteAsync(directory);
        await Interface.RunAsync(async view =>
        {
            var section = await ShowVersionsAsync(view, directory);
            PressHeader(section);
            section.Grid.Select(1, 0);
            await Assert.That(FileWindow.Row(section, 1)).StartsWith(chosen);
            await ReadAgainAsync(section, directory, three);
            await Assert.That(section.Grid.Sorts.Count).IsEqualTo(1);
            await Assert.That(section.Grid.Current).IsEqualTo((1, 0));
            await Assert.That(FileWindow.Row(section, 1)).StartsWith(chosen);
            PressHeader(section);
            PressHeader(section);
            section.Grid.Select(1 + 1, 0);
            await Assert.That(FileWindow.Row(section, 1 + 1)).StartsWith(chosen);
            await ReadAgainAsync(section, directory, three + 1);
            await Assert.That(section.Grid.Current).IsEqualTo((three, 0));
            section.Focus();
            Interface.Press(view, PhysicalKey.Enter);
            await Interface.UntilAsync(() => view.Shell.Pages.Items.Count > 1);
            await Assert.That(view.Shell.Pages.Current!.Item!.Name).IsEqualTo("orders_v1");
        });
    }

    /// <summary>A list that is chosen while the file is read again appears when the read ends.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ListChosenDuringTheReadAppears()
    {
        using var directory = new TemporaryDirectory();
        await FileWindow.WriteAsync(directory);
        await Interface.RunAsync(async view =>
        {
            var session = await FileWindow.OpenAsync(view, directory.Path);
            var section = await FileWindow.DetailsAsync(view, session, FileWindow.Lake);
            var selector = FileWindow.Input<ComboBox>(section.View, "List");
            var stop = Interface.Find<Button>(section.View, static button => Interface.NameOf(button) == "Stop");
            var wasLoading = false;

            // The button appears when the read starts. The end of the read needs this thread, and the choice comes before it.
            stop.PropertyChanged += (_, e) =>
            {
                if (e.Property == Visual.IsVisibleProperty && stop.IsVisible && selector.SelectedItem as string != Versions)
                {
                    Dispatcher.UIThread.Post(Choose, DispatcherPriority.Send);
                }
            };
            session.Changed.OnNext(string.Empty);
            await Interface.UntilAsync(() => selector.SelectedItem as string == Versions && !section.IsLoading);
            await Assert.That(wasLoading).IsTrue();
            await Assert.That(section.Current).IsEqualTo(Versions);
            await Assert.That(section.Note).IsEmpty();
            await Assert.That(selector.SelectedItem as string).IsEqualTo(Versions);

            void Choose()
            {
                wasLoading = section.IsLoading;
                selector.SelectedItem = Versions;
            }
        });
    }

    /// <summary>When the user stops the read, the selector shows the list whose rows are still there. The chosen one can be chosen again.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task StoppedReadShowsTheEarlierList()
    {
        using var directory = new TemporaryDirectory();
        await FileWindow.WriteAsync(directory);
        await Interface.RunAsync(async view =>
        {
            var session = await FileWindow.OpenAsync(view, directory.Path);
            var section = await FileWindow.DetailsAsync(view, session, FileWindow.Lake);
            var stop = Interface.Find<Button>(section.View, static button => Interface.NameOf(button) == "Stop");
            var selector = FileWindow.Input<ComboBox>(section.View, "List");

            // The read ends on this thread, so it cannot end before the button is pressed.
            _ = section.HandleKey(Key.F5, KeyModifiers.None);
            selector.SelectedItem = Versions;
            stop.RaiseEvent(new(Button.ClickEvent));
            await Interface.UntilAsync(() => !stop.IsVisible);
            await Assert.That(section.Current).IsEqualTo(Overview);
            await Assert.That(selector.SelectedItem as string).IsEqualTo(Overview);
            selector.SelectedItem = Versions;
            await Interface.UntilAsync(() => section.Current == Versions && !section.IsLoading);
            await Assert.That(selector.SelectedItem as string).IsEqualTo(Versions);
        });
    }

    /// <summary>The button that stops a read moves no other button, and the keyboard stays in the section when the button or the rows go away.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task KeyboardStaysWhenTheReadEnds()
    {
        using var directory = new TemporaryDirectory();
        await FileWindow.WriteAsync(directory);
        await Interface.RunAsync(async view =>
        {
            var session = await FileWindow.OpenAsync(view, directory.Path);
            var section = await FileWindow.DetailsAsync(view, session, FileWindow.Lake);
            var stop = Interface.Find<Button>(section.View, static button => Interface.NameOf(button) == "Stop");
            var selector = FileWindow.Input<ComboBox>(section.View, "List");
            var last = Interface.Find<Button>(section.View, button => !ReferenceEquals(button, stop) && button.IsVisible && ReferenceEquals(button.Parent, stop.Parent));
            var place = last.Bounds;

            // The read ends on this thread, so it cannot end before the button is pressed. Nothing is awaited until then.
            _ = section.HandleKey(Key.F5, KeyModifiers.None);
            section.View.UpdateLayout();
            var (during, isFocused) = (last.Bounds, stop.Focus());
            stop.RaiseEvent(new(Button.ClickEvent));
            await Interface.UntilAsync(() => !stop.IsVisible);
            await Assert.That(isFocused).IsTrue();
            await Assert.That(during).IsEqualTo(place);
            await Assert.That(selector.IsFocused).IsTrue();
            section.Focus();
            await Assert.That(section.Grid.IsFocused).IsTrue();
            Directory.Move(directory.File(FileWindow.Lake), directory.File("away"));
            Interface.Press(view, PhysicalKey.F5);
            await Interface.UntilAsync(() => !section.IsLoading && Interface.Find<ErrorPanel>(section.View).IsVisible);
            await Assert.That(selector.IsFocused).IsTrue();
        });
    }

    /// <summary>
    /// When a read ends by itself, a key that was meant for the button Stop opens no version of the lake table.
    /// The keyboard also stays in the section when the chosen version is gone, so that "Open selected" cannot be used any more.
    /// </summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LateKeyOpensNoVersion()
    {
        const int three = 3;
        const string name = "Open selected";
        using var directory = new TemporaryDirectory();
        await FileWindow.WriteAsync(directory);
        await Interface.RunAsync(async view =>
        {
            var section = await ShowVersionsAsync(view, directory);
            var selector = FileWindow.Input<ComboBox>(section.View, "List");
            var stop = Interface.Find<Button>(section.View, static button => Interface.NameOf(button) == "Stop");

            // The read ends on this thread, so it cannot end before the button has the keyboard.
            _ = section.HandleKey(Key.F5, KeyModifiers.None);
            section.View.UpdateLayout();
            var isFocused = stop.Focus();
            await Interface.UntilAsync(() => !stop.IsVisible && !section.IsLoading);
            await Assert.That(isFocused).IsTrue();
            await Assert.That(section.Grid.Current).IsNotNull();
            await Assert.That(selector.IsFocused).IsTrue();
            Interface.Press(view, PhysicalKey.Enter);
            Interface.Press(view, PhysicalKey.Escape);
            await ReadAgainAsync(section, directory, three);
            section.Grid.Select(FileWindow.Row(section, 0).StartsWith($"{three}|", StringComparison.Ordinal) ? 0 : three, 0);
            await Assert.That(FileWindow.Row(section, section.Grid.Current!.Value.Row)).StartsWith($"{three}|");
            var open = Interface.Find<Button>(section.View, static button => Interface.NameOf(button) == name);
            await Assert.That(open.Focus()).IsTrue();
            File.Delete(LakeTables.LogFile(directory.File(FileWindow.Lake), three));
            Interface.Press(view, PhysicalKey.F5);
            await Interface.UntilAsync(() => !section.IsLoading && section.Grid.Source!.Count == three);
            await Assert.That(open.IsEffectivelyEnabled).IsFalse();
            await Assert.That(selector.IsFocused).IsTrue();
            await Assert.That(view.Shell.Pages.Items.Count).IsEqualTo(1);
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

    /// <summary>Opens the versions of the lake table.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="directory">Folder with the files.</param>
    /// <returns>The section.</returns>
    private static async Task<DetailsSection> ShowVersionsAsync(MainView view, TemporaryDirectory directory)
    {
        var session = await FileWindow.OpenAsync(view, directory.Path);
        var section = await FileWindow.DetailsAsync(view, session, FileWindow.Lake);
        section.Select(Versions);
        await Interface.UntilAsync(() => section.Current == Versions && !section.IsLoading);
        return section;
    }

    /// <summary>Adds a version to the lake table and reads it with the keyboard.</summary>
    /// <param name="section">Section.</param>
    /// <param name="directory">Folder with the files.</param>
    /// <param name="version">Number of the new version.</param>
    /// <returns>Completion when the version is visible.</returns>
    private static async Task ReadAgainAsync(DetailsSection section, TemporaryDirectory directory, int version)
    {
        await LakeTables.AddVersionAsync(directory.File(FileWindow.Lake), version);
        section.Focus();
        Interface.Press(section.View, PhysicalKey.F5);
        await Interface.UntilAsync(() => !section.IsLoading && section.Grid.Source!.Count == version + 1);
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
