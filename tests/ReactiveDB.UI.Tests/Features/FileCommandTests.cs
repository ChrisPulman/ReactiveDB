// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using Avalonia.Controls;
using Avalonia.Input;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Files;
using ReactiveDB.UI.Features;
using ReactiveDB.UI.Features.DataFiles;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Tests.Data;
using ReactiveDB.UI.Tests.Data.Files;
using ReactiveDB.UI.Tests.Views;
using ReactiveDB.UI.Views;
using ReactiveDB.UI.Views.DataFiles;

namespace ReactiveDB.UI.Tests.Features;

/// <summary>Checks the dialogs for data files with real key presses.</summary>
public sealed class FileCommandTests
{
    /// <summary>Parquet file with a structure.</summary>
    private const string Nested = "nested.parquet";

    /// <summary>Parquet file with Bloom filters.</summary>
    private const string Bloom = "bloom.parquet";

    /// <summary>The preview follows every change, and the options change the table.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TextOptionsShowAPreview()
    {
        using var directory = new TemporaryDirectory();
        await FileWindow.WriteAsync(directory);
        await Interface.RunAsync(async view =>
        {
            var session = await FileWindow.OpenAsync(view, directory.Path);
            var closed = await FileWindow.StartAsync(view, FilesFeature.Options, session, FileWindow.Text);
            var dialog = await FileWindow.DialogAsync(view);
            var options = Interface.Find<TextOptionsView>(dialog);
            await Interface.UntilAsync(() => !options.IsLoading);
            await Assert.That(options.Status).IsEqualTo("The file has 3 rows with 3 columns.");
            var delimiter = FileWindow.Input<ComboBox>(dialog, "Character between fields");
            delimiter.Text = ",";
            await Interface.UntilAsync(() => options.Status.StartsWith("These options do not fit the file.", StringComparison.Ordinal));
            await Assert.That(options.Rows.Count).IsEqualTo(0);
            Interface.Click(dialog, "Use detected options");
            await Interface.UntilAsync(() => !options.IsLoading && options.Status.Contains("3 columns", StringComparison.Ordinal));
            var header = FileWindow.Input<CheckBox>(dialog, "Column names in the first row");
            _ = header.Focus();
            Interface.Press(view, PhysicalKey.Space);
            await Interface.UntilAsync(() => !options.IsLoading && options.Status.Contains("4 rows", StringComparison.Ordinal));
            Interface.Click(dialog, "Apply");
            await closed;
            var item = await FileWindow.ItemAsync(session, FileWindow.Text);
            await Assert.That(session.TextOptions(item)!.HasHeader).IsFalse();
            await Assert.That(await SessionReader.TextAsync(session, $"SELECT count(*) FROM {session.Source(item)}")).IsEqualTo("4");
        });
    }

    /// <summary>The page of a file starts again with new options. It keeps its place and section, and the page in front stays there with the keyboard.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NewOptionsRestartThePage()
    {
        using var directory = new TemporaryDirectory();
        await FileWindow.WriteAsync(directory);
        await Interface.RunAsync(async view =>
        {
            var session = await FileWindow.OpenAsync(view, directory.Path);
            var (shell, pages) = (view.Shell, view.Shell.Pages);
            var item = await FileWindow.ItemAsync(session, FileWindow.Text);
            var first = shell.OpenTable(session, item, FilesFeature.Details);
            var front = shell.OpenTable(session, await FileWindow.ItemAsync(session, "sales"), FilesFeature.Details);
            session.SetTextOptions(item, session.TextOptions(item)! with { HasHeader = false });
            var hidden = 0;
            front!.View.PropertyChanged += (_, e) => hidden += e.Property == Avalonia.Visual.IsVisibleProperty ? 1 : 0;
            await Interface.UntilAsync(() => FocusFinder.IsWithin(front.View));
            var keyboard = Interface.Focused(view);
            await FileEntries.RestartAsync(new(shell, session, item));
            await Assert.That(hidden).IsEqualTo(0);
            await Assert.That(Interface.Focused(view)).IsSameReferenceAs(keyboard);
            await Assert.That(ReferenceEquals(pages.Items[^1], front)).IsTrue();
            await Assert.That(ReferenceEquals(pages.Items[0], first)).IsFalse();
            await Assert.That(pages.Items[0].Item!.Name).IsEqualTo(FileWindow.Text);
            await Assert.That(((SectionPage)pages.Items[0]).Current is DetailsSection).IsTrue();
            await Assert.That(ReferenceEquals(pages.Current, front)).IsTrue();
            pages.Activate(pages.Items[0]);
            await Interface.UntilAsync(() => FocusFinder.IsWithin(pages.Items[0].View));
            await FileEntries.RestartAsync(new(shell, session, item));
            await Assert.That(ReferenceEquals(pages.Current, pages.Items[0])).IsTrue();
            await Interface.UntilAsync(() => FocusFinder.IsWithin(pages.Items[0].View));
            await Assert.That(shell.Explorer.FocusList()).IsTrue();
            await FileEntries.RestartAsync(new(shell, session, item));
            await Assert.That(ReferenceEquals(pages.Current, pages.Items[0])).IsTrue();
            await Assert.That(FocusFinder.IsWithin(shell.Explorer.List)).IsTrue();
        });
    }

    /// <summary>A lake table opens at a branch, tag, snapshot or time.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LakeTablesOpenAtATag()
    {
        using var directory = new TemporaryDirectory();
        await FileWindow.WriteAsync(directory);
        await Interface.RunAsync(async view =>
        {
            var session = await FileWindow.OpenAsync(view, directory.Path);
            var closed = await FileWindow.StartAsync(view, FilesFeature.OpenVersion, session, "sales");
            var dialog = await FileWindow.DialogAsync(view);
            var way = FileWindow.Input<ComboBox>(dialog, "Open");
            _ = way.Focus();
            Interface.Press(view, PhysicalKey.ArrowDown);
            Interface.Press(view, PhysicalKey.ArrowDown);
            var time = FileWindow.Input<TextBox>(dialog, "Date and time");
            _ = time.Focus();
            Interface.Type(view, "1999-01-01 10:00");
            Interface.Click(dialog, "Open");
            await Interface.UntilAsync(() => HasText(dialog, "did not exist"));
            _ = way.Focus();
            Interface.Press(view, PhysicalKey.ArrowUp);
            var reference = FileWindow.Input<ComboBox>(dialog, "Branch or tag");
            _ = reference.Focus();
            Interface.Press(view, PhysicalKey.ArrowDown);
            Interface.Click(dialog, "Open");
            await closed;
            await Assert.That(view.Shell.Pages.Current!.Item!.Name).IsEqualTo("sales_v1");
        });
    }

    /// <summary>The time that the list shows for a version opens this version, although versions have fractions of a second.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ShownTimesOpenTheirVersion()
    {
        using var directory = new TemporaryDirectory();
        await FileWindow.WriteAsync(directory);
        await Interface.RunAsync(async view =>
        {
            var session = await FileWindow.OpenAsync(view, directory.Path);
            var closed = await FileWindow.StartAsync(view, FilesFeature.OpenVersion, session, FileWindow.Lake);
            var dialog = await FileWindow.DialogAsync(view);
            var shown = DateTimeOffset.FromUnixTimeMilliseconds(LakeTables.Start + LakeTables.Day).LocalDateTime.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            var versions = FileWindow.Input<ComboBox>(dialog, "Version");
            await Assert.That(versions.Items[1]!.ToString()).StartsWith($"Version 1: {shown}");
            var way = FileWindow.Input<ComboBox>(dialog, "Open");
            _ = way.Focus();
            Interface.Press(view, PhysicalKey.ArrowDown);
            _ = FileWindow.Input<TextBox>(dialog, "Date and time").Focus();
            Interface.Type(view, shown);
            Interface.Click(dialog, "Open");
            await closed;
            await Assert.That(view.Shell.Pages.Current!.Item!.Name).IsEqualTo("orders_v1");
        });
    }

    /// <summary>Two chosen versions become the two sides of the comparison.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task VersionsAreCompared()
    {
        using var directory = new TemporaryDirectory();
        await FileWindow.WriteAsync(directory);
        await Interface.RunAsync(async view =>
        {
            var session = await FileWindow.OpenAsync(view, directory.Path);
            var closed = await FileWindow.StartAsync(view, FilesFeature.CompareVersions, session, FileWindow.Lake);
            Interface.Click(await FileWindow.DialogAsync(view), "Continue");
            await Interface.UntilAsync(() => HasText(view, "Compare data"));
            var dialog = await FileWindow.DialogAsync(view);
            var (left, right) = (FileWindow.Input<ComboBox>(dialog, "Left table or view"), FileWindow.Input<ComboBox>(dialog, "Right table or view"));
            await Interface.UntilAsync(() => left.SelectedItem is not null && right.SelectedItem is not null);
            await Assert.That(left.SelectedItem?.ToString()).Contains("orders_v1");
            await Assert.That(right.SelectedItem?.ToString()).Contains("orders_v2");
            Interface.Press(view, PhysicalKey.Escape);
            await closed;
        });
    }

    /// <summary>The command search offers only what fits the chosen file, instead of commands that answer that they do not apply.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SearchLeavesOutUnsuitableCommands()
    {
        using var directory = new TemporaryDirectory();
        await FileWindow.WriteAsync(directory);
        await Interface.RunAsync(async view =>
        {
            var session = await FileWindow.OpenAsync(view, directory.Path);
            var text = await TitlesAsync(FileWindow.Text);
            await Assert.That(text).Contains("Text options…");
            await Assert.That(text).DoesNotContain("Open at a version…");
            await Assert.That(text).DoesNotContain("Remove from list");
            var lake = await TitlesAsync(FileWindow.Lake);
            await Assert.That(lake).Contains("Open at a version…");
            await Assert.That(lake).DoesNotContain("Text options…");

            async Task<List<string>> TitlesAsync(string name) =>
                view.Shell.Commands.Entries(new(view.Shell, session, await FileWindow.ItemAsync(session, name))).ConvertAll(static entry => entry.Title);
        });
    }

    /// <summary>Files that match a pattern become one table with a column for each partition.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FilesBecomeOneTable()
    {
        using var directory = new TemporaryDirectory();
        await FileWindow.WriteAsync(directory);
        await Interface.RunAsync(async view =>
        {
            var session = await FileWindow.OpenAsync(view, directory.Path);
            var closed = view.Shell.Commands.RunAsync(FilesFeature.QueryFiles, new(view.Shell, session));
            var dialog = await FileWindow.DialogAsync(view);
            var pattern = FileWindow.Input<ComboBox>(dialog, "Pattern");
            pattern.Text = "nothing/*.csv";
            Interface.Click(dialog, "Open");
            await Interface.UntilAsync(() => HasText(dialog, "No data file"));
            pattern.Text = "month=*/*.csv";
            Interface.Click(dialog, "Open");
            await closed;
            var item = view.Shell.Pages.Current!.Item!;
            await Assert.That(await SessionReader.TextAsync(session, $"SELECT count(*), count(DISTINCT month), sum(amount) FROM {session.Source(item)}")).IsEqualTo("4|2|606");
        });
    }

    /// <summary>Chosen fields and another Avro schema become entries.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FieldsBecomeEntries()
    {
        using var directory = new TemporaryDirectory();
        await FileWindow.WriteAsync(directory);
        await Interface.RunAsync(async view =>
        {
            var session = await FileWindow.OpenAsync(view, directory.Path);
            foreach (var name in (string[])[Nested, "nested"])
            {
                var choosing = await FileWindow.StartAsync(view, FilesFeature.ChooseColumns, session, name);
                var columns = await FileWindow.DialogAsync(view);
                var list = Interface.Find<ListBox>(columns);
                _ = list.Focus();
                Interface.Press(view, PhysicalKey.Space);
                Interface.Click(columns, "Open");
                await choosing;
                await Assert.That(view.Shell.Pages.Current!.Item!.Name).StartsWith("nested_columns");
            }

            var converting = await FileWindow.StartAsync(view, FilesFeature.ReadWithSchema, session, "events");
            var dialog = await FileWindow.DialogAsync(view);
            var fields = FileWindow.Input<TextBox>(dialog, "Fields");
            var first = fields.Text!.Split('\n')[0];
            fields.Text = $"renamed = {first}";
            Interface.Click(dialog, "Open");
            await converting;
            var item = view.Shell.Pages.Current!.Item!;
            await Assert.That(await SessionReader.TextAsync(session, $"SELECT count(renamed) FROM {session.Source(item)}")).IsEqualTo("2");
        });
    }

    /// <summary>A value that no row group holds is found without reading rows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BloomFiltersAreTested()
    {
        using var directory = new TemporaryDirectory();
        await FileWindow.WriteAsync(directory);
        await Interface.RunAsync(async view =>
        {
            var session = await FileWindow.OpenAsync(view, directory.Path);
            var closed = await FileWindow.StartAsync(view, FilesFeature.TestValue, session, Bloom);
            var dialog = await FileWindow.DialogAsync(view);
            _ = FileWindow.Input<TextBox>(dialog, "Value").Focus();
            Interface.Type(view, SampleFiles.KnownValue.ToString(CultureInfo.InvariantCulture));
            Interface.Click(dialog, nameof(Test));
            await Interface.UntilAsync(() => HasText(view, "Every row group can contain this value."));
            Interface.Press(view, PhysicalKey.Escape);
            await closed;
            closed = await FileWindow.StartAsync(view, FilesFeature.TestValue, session, Bloom);
            dialog = await FileWindow.DialogAsync(view);
            _ = FileWindow.Input<TextBox>(dialog, "Value").Focus();
            Interface.Type(view, (SampleFiles.KnownValue + 1).ToString(CultureInfo.InvariantCulture));
            Interface.Click(dialog, nameof(Test));
            await Interface.UntilAsync(() => HasText(view, "No row group contains this value."));
            Interface.Press(view, PhysicalKey.Escape);
            await closed;
        });
    }

    /// <summary>New files appear when the window becomes active, and a file above its limits asks first.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task WindowLooksForNewFiles()
    {
        using var directory = new TemporaryDirectory();
        await FileWindow.WriteAsync(directory);
        await Interface.RunAsync(async view =>
        {
            var session = await FileWindow.OpenAsync(view, directory.Path);
            await File.WriteAllTextAsync(directory.File("late.csv"), "a,b\n1,2\n");
            var other = new Window();
            other.Show();
            other.Activate();
            ((Window)TopLevel.GetTopLevel(view)!).Activate();
            await Interface.UntilAsync(() => view.Shell.Work.Latest.Value.Text.Contains("1 new file", StringComparison.Ordinal));
            other.Close();
            await Assert.That(session.Find(new(CatalogKind.Table, "late.csv"))).IsNotNull();
        });
    }

    /// <summary>A folder with more files than are listed offers to read them as one table.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LargeFoldersAreExplained()
    {
        const int files = 5001;
        using var directory = new TemporaryDirectory();
        for (var index = 0; index < files; index++)
        {
            await File.WriteAllTextAsync(directory.File($"{index}.csv"), "a,b\n1,2\n");
        }

        await Interface.RunAsync(async view =>
        {
            var opening = view.Shell.Sources.OpenPathAsync(directory.Path);
            var question = await FileWindow.DialogAsync(view);
            await Assert.That(HasText(question, "Only the first")).IsTrue();
            Interface.Click(question, "Query files as one table…");
            await Interface.UntilAsync(() => HasText(view, "Name of the entry"));
            Interface.Click(Interface.Find<DialogLayer>(view), "Open");
            await Interface.UntilAsync(() => view.Shell.Pages.Current?.Item is not null);
            var session = (FileSession)(await opening)!;
            await Assert.That(session.Notice).IsNotNull();
            await Assert.That(await SessionReader.TextAsync(session, $"SELECT sum(b) FROM {session.Source(view.Shell.Pages.Current!.Item!)}")).IsEqualTo("10002");
        });
    }

    /// <summary>A file above its limits asks once. The user can still allow it later.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LimitsAskFirst()
    {
        using var directory = new TemporaryDirectory();
        await FileWindow.WriteAsync(directory);
        await Interface.RunAsync(async view =>
        {
            var session = await FileWindow.OpenAsync(view, directory.Path);
            var item = await FileWindow.ItemAsync(session, Nested);
            var path = session.Find(item)!.Origin.Path;
            FileLimits.Set(path, 1);
            _ = FileLimits.Exceed(path, null);
            var dialog = await FileWindow.DialogAsync(view);
            await Assert.That(HasText(dialog, "Read nested.parquet without a limit?")).IsTrue();
            Interface.Press(view, PhysicalKey.Escape);
            await Interface.UntilAsync(() => !view.Shell.Dialogs.IsOpen);
            await view.Shell.Commands.RunAsync(FilesFeature.ReadAnySize, new(view.Shell, session, item));
            await Assert.That(FileLimits.IsAllowed(path)).IsTrue();
        });
    }

    /// <summary>A file reaches its limits on a worker while the user goes on. A key that was meant for something else does not answer the question.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LateLimitsTakeNoKeys()
    {
        using var directory = new TemporaryDirectory();
        await FileWindow.WriteAsync(directory);
        await Interface.RunAsync(async view =>
        {
            var session = await FileWindow.OpenAsync(view, directory.Path);
            var path = session.Find(await FileWindow.ItemAsync(session, Nested))!.Origin.Path;
            await Interface.LateAsync(view.Shell, () => Task.Run(() => FileLimits.Exceed(path, null)));
            _ = await FileWindow.DialogAsync(view);
            Interface.Press(view, PhysicalKey.Enter);
            Interface.Press(view, PhysicalKey.Space);
            await Assert.That(view.Shell.Dialogs.IsOpen).IsTrue();
            Interface.Press(view, PhysicalKey.Escape);
            await Assert.That(view.Shell.Dialogs.IsOpen).IsTrue();
            Interface.Press(view, PhysicalKey.Escape);
            await Interface.UntilAsync(() => !view.Shell.Dialogs.IsOpen);
        });
    }

    /// <summary>Every dialog fits into small and large windows.</summary>
    /// <param name="width">Window width.</param>
    /// <param name="height">Window height.</param>
    /// <param name="theme">Theme.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(640, 420, "Dark")]
    [Arguments(1024, 700, "Light")]
    [Arguments(1280, 860, "Dark")]
    [Arguments(1920, 1080, "Light")]
    public async Task DialogsFit(int width, int height, string theme)
    {
        using var directory = new TemporaryDirectory();
        await FileWindow.WriteAsync(directory);
        await Interface.RunAsync(
            settings => settings with { Theme = Enum.Parse<ThemeChoice>(theme) },
            async (_, view) =>
            {
                var session = await FileWindow.OpenAsync(view, directory.Path);
                Interface.Resize(view, width, height);
                foreach (var (id, name) in ((string Id, string Name)[])[
                    (FilesFeature.Options, FileWindow.Text),
                    (FilesFeature.OpenVersion, FileWindow.Lake),
                    (FilesFeature.QueryFiles, FileWindow.Text),
                    (FilesFeature.ChooseColumns, Nested),
                    (FilesFeature.ReadWithSchema, "events"),
                    (FilesFeature.TestValue, Bloom),
                ])
                {
                    var closed = await FileWindow.StartAsync(view, id, session, name);
                    var dialog = await FileWindow.DialogAsync(view);
                    await Assert.That(string.Join('\n', LayoutCheck.Problems(dialog))).IsEmpty().Because(id);
                    await Assert.That(FileWindow.Holds(dialog, Interface.Focused(view))).IsTrue().Because(id);
                    Interface.Press(view, PhysicalKey.Escape);
                    await closed;
                }
            });
    }

    /// <summary>Tells whether a text is visible.</summary>
    /// <param name="root">Search root.</param>
    /// <param name="part">Part of the text.</param>
    /// <returns>Whether a control shows it.</returns>
    private static bool HasText(Control root, string part)
    {
        try
        {
            return Interface.Find<TextBlock>(root, text => text.IsEffectivelyVisible && text.Text?.Contains(part, StringComparison.Ordinal) == true) is not null;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }
}
