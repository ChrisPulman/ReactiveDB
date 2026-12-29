// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Input;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Transfer;
using ReactiveDB.UI.Features.Queries;
using ReactiveDB.UI.Features.Transfer;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Tests.Views;
using ReactiveDB.UI.Views;
using ReactiveUI.Primitives;

namespace ReactiveDB.UI.Tests.Features.Transfer;

/// <summary>Checks the export forms with the keyboard.</summary>
public sealed class ExportDialogTests
{
    /// <summary>Table of the sample.</summary>
    private const string Stores = "stores";

    /// <summary>Written file.</summary>
    private const string StoresFile = "stores.csv";

    /// <summary>Title of the form.</summary>
    private const string ExportStores = "Export stores";

    /// <summary>View of the sample.</summary>
    private const string View = "sales_by_store";

    /// <summary>Command that exports several tables.</summary>
    private const string ExportTables = "export-tables";

    /// <summary>Accessible name of the destination.</summary>
    private const string SaveTo = "Save to";

    /// <summary>Accessible name of the format.</summary>
    private const string Format = "Format";

    /// <summary>Button that starts the export.</summary>
    private const string Export = "Export";

    /// <summary>Title of the last dialog.</summary>
    private const string Finished = "Export finished";

    /// <summary>Widths and heights that the forms support.</summary>
    private static readonly (double Width, double Height)[] Sizes = [(640, 420), (1024, 700), (1920, 1080)];

    /// <summary>Exports a table that has no page, first refusing and then replacing an existing file.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task TableIsExported() => Interface.RunWithFilesAsync(static async (view, directory) =>
    {
        var path = directory.File(StoresFile);
        await File.WriteAllTextAsync(path, "old");
        var target = await OpenSampleAsync(view);
        var command = view.Shell.Commands.RunAsync(CommandIds.Export, target);
        await Interface.UntilAsync(() => FormKeys.Shows(view, ExportStores));
        FormKeys.Choose(view, Format, "Tab-separated text");
        FormKeys.Choose(view, Format, "CSV");
        await Assert.That(FormKeys.Shows(view, "Character between fields")).IsTrue();
        FormKeys.Enter(view, SaveTo, Stores);
        Interface.Click(view.Shell.Dialogs, Export);
        await Interface.UntilAsync(() => FormKeys.Shows(view, "Enter the full path, such as "));
        FormKeys.Enter(view, SaveTo, Path.Combine(directory.Path, Stores));
        FormKeys.Enter(view, "Character between fields", ";");
        Interface.Press(view, PhysicalKey.Enter);
        await Interface.UntilAsync(() => FormKeys.Shows(view, "already exists"));
        await Assert.That(await File.ReadAllTextAsync(path)).IsEqualTo("old");
        FormKeys.Toggle(view, "Replace existing files");
        Interface.Click(view.Shell.Dialogs, Export);
        await CheckReportAsync(view, command, path);
        await Assert.That((await File.ReadAllLinesAsync(path))[0]).StartsWith("id;");
        await Assert.That(view.Shell.Work.Latest.Value.Text).IsEqualTo("Copied the path");
        await Assert.That(view.Shell.Settings.State.Value.TransferFolder).IsEqualTo(directory.Path);
    });

    /// <summary>Forgets the latest folder when it was removed, because an export would create it again without a word.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RemovedFolderIsNotSuggested() => Interface.RunWithFilesAsync(static async (view, directory) =>
    {
        var target = await OpenSampleAsync(view);
        view.Shell.Settings.Update(settings => settings with { TransferFolder = directory.Path });
        await Assert.That(ExportForm.Folder(view.Shell, target.Source!)).IsEqualTo(directory.Path);
        view.Shell.Settings.Update(settings => settings with { TransferFolder = directory.File("removed") });
        await Assert.That(ExportForm.Folder(view.Shell, target.Source!)).IsEqualTo(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
    });

    /// <summary>Exports complete results without running the query again, which would add a second value to the sequence.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task CompleteResultIsNotRunAgain() => Interface.RunWithFilesAsync(static async (view, directory) =>
    {
        var target = await OpenSampleAsync(view);
        view.Shell.OpenEditor!(target.Source, "SELECT random() AS value", null);
        var query = Interface.Find<QueryView>(view);
        Interface.Press(view, PhysicalKey.F5);
        await Interface.UntilAsync(() => !query.Bar.IsRunning && query.Current is { Phase.Value: RunPhase.Completed });
        var page = (QueryPage)view.Shell.Pages.Current!;
        await Assert.That(page.Offer!.IsComplete).IsTrue();
        var shown = CellText.Format(page.Offer.Rows!.Row(0)![0]);
        Interface.Press(view, PhysicalKey.E, RawInputModifiers.Control | RawInputModifiers.Shift);
        await Interface.UntilAsync(() => FormKeys.Shows(view, Format));
        await Assert.That(FormKeys.Shows(view, "runs the query again")).IsFalse();
        var path = directory.File("one.csv");
        FormKeys.Enter(view, SaveTo, path);
        Interface.Press(view, PhysicalKey.Enter);
        await CheckReportAsync(view);
        await Assert.That((await File.ReadAllLinesAsync(path))[1]).IsEqualTo(shown);
    });

    /// <summary>Recognizes that a page shows a whole table, whose declared types and changes then apply, and that other queries do not.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task WholeTablesAreRecognized() => Interface.RunAsync(static async view =>
    {
        var target = await OpenSampleAsync(view);
        await view.Shell.Commands.RunAsync("query-rows", target);
        var page = (QueryPage)view.Shell.Pages.Current!;
        await Interface.UntilAsync(() => page.Offer?.IsComplete is true);
        await Assert.That(TransferSource.IsWhole(page.Offer!)).IsTrue();
        await Assert.That(CompareInput.From(page.Offer!).Item).IsEqualTo(target.Item);
        await Assert.That(TransferSource.IsWhole(page.Offer! with { Sql = $"{page.Offer!.Sql} LIMIT 1" })).IsFalse();
    });

    /// <summary>Exports several tables as one workbook and as a folder of files, at every size.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task TablesAreExported() => Interface.RunWithFilesAsync(static async (view, directory) =>
    {
        var shell = view.Shell;
        var source = SourceFactory.CreateMemory(1);
        _ = await source.ExecuteAsync(
            """
            CREATE TABLE stores (id INTEGER PRIMARY KEY, name VARCHAR);
            CREATE TABLE sales (store_id INTEGER REFERENCES stores(id), amount DECIMAL(10,2));
            INSERT INTO stores VALUES (1, 'shop');
            INSERT INTO sales VALUES (1, 2.50), (1, 3.50);
            CREATE VIEW sales_by_store AS SELECT store_id, sum(amount) AS revenue FROM sales GROUP BY store_id;
            """,
            CancellationToken.None);
        await shell.Sources.AddAsync(source, null);
        var target = new CommandTarget(shell, source);
        var command = shell.Commands.RunAsync(ExportTables, target);
        await Interface.UntilAsync(() => FormKeys.Shows(view, View));
        FormKeys.Choose(view, Format, "Excel");
        foreach (var (width, height) in Sizes)
        {
            Interface.Resize(view, width, height);
            await Assert.That(LayoutCheck.Problems(view)).IsEmpty();
        }

        FormKeys.Enter(view, "Folder", directory.Path);
        await Interface.ClickWhenReadyAsync(view.Shell.Dialogs, Export);
        await CheckReportAsync(view, command);
        await Assert.That(Directory.GetFiles(directory.Path, "*.xlsx").Length).IsEqualTo(1);
        command = shell.Commands.RunAsync(ExportTables, target);
        await Interface.UntilAsync(() => FormKeys.Shows(view, View));
        FormKeys.Choose(view, Format, "Parquet");
        FormKeys.Enter(view, "Folder", directory.File("all"));
        await Interface.ClickWhenReadyAsync(view.Shell.Dialogs, Export);
        await CheckReportAsync(view, command);
        await Assert.That(File.Exists(Path.Combine(directory.File("all"), "sales_by_store.parquet"))).IsTrue();
    });

    /// <summary>A source cannot be closed while its rows are written to a file, and closing the window tells what is lost.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ExportedSourceStaysOpen() => Interface.RunWithFilesAsync(static async (view, directory) =>
    {
        var shell = view.Shell;
        var target = await OpenSampleAsync(view);
        var command = shell.Commands.RunAsync(CommandIds.Export, target);
        await Interface.UntilAsync(() => FormKeys.Shows(view, ExportStores));
        FormKeys.Enter(view, SaveTo, directory.File(StoresFile));
        (WorkItem Item, Task<bool> Closing, string Answer)? tried = null;

        // The answer comes at the moment when the export starts, however fast it is.
        using var attempt = shell.Work.Items.Subscribe(items =>
        {
            if (tried is null && items is [.., { Text: "Exporting stores" } item])
            {
                var closing = shell.Sources.CloseAsync(target.Source!);
                tried = (item, closing, shell.Work.Latest.Value.Text);
            }
        });
        Interface.Press(view, PhysicalKey.Enter);
        await Interface.UntilAsync(() => tried is not null);
        await Assert.That(tried!.Value.Answer).Contains("is in use");
        await Assert.That(await tried.Value.Closing).IsFalse();
        await Assert.That(tried.Value.Item.Loss).IsNotNull();
        await CheckReportAsync(view, command);
    });

    /// <summary>The page of a sequence or function has no tables. The command then offers those of its source.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task TablesOfTheSourceAreOffered() => Interface.RunAsync(static async view =>
    {
        var target = await OpenSampleAsync(view);
        var command = view.Shell.Commands.RunAsync(ExportTables, target with { Item = new(CatalogKind.Sequence, "numbers") });
        await Interface.UntilAsync(() => FormKeys.Shows(view, View));
        await Assert.That(FormKeys.Shows(view, $"Export tables of {target.Source.Name}")).IsTrue();
        Interface.Press(view, PhysicalKey.Escape);
        await command;
    });

    /// <summary>The notes about an export stay when the user was typing while the export ended, because the next key was not meant for them.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task LateNotesStay() => Interface.RunWithFilesAsync(static async (view, directory) =>
    {
        var (shell, path) = (view.Shell, directory.File(StoresFile));
        await File.WriteAllTextAsync(path, Stores);
        var started = TimeProvider.System.GetTimestamp();
        Interface.Type(view, "SELECT");
        var report = Interface.LateAsync(shell, () => new FilesReport(shell).FinishAsync(new([path], 1, Stores.Length, ["A name was shortened."]), started));
        Interface.Press(view, PhysicalKey.Enter);
        Interface.Press(view, PhysicalKey.Space);
        await Assert.That(FormKeys.Shows(view, "A name was shortened.")).IsTrue();
        Interface.Press(view, PhysicalKey.Tab, RawInputModifiers.Shift);
        Interface.Press(view, PhysicalKey.Enter);
        await report;
        await Assert.That(shell.Dialogs.IsOpen).IsFalse();
    });

    /// <summary>The rare options of Parquet files reach the file.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ParquetOptionsAreWritten() => Interface.RunWithFilesAsync(static async (view, directory) =>
    {
        var path = directory.File("stores.parquet");
        var command = view.Shell.Commands.RunAsync(CommandIds.Export, await OpenSampleAsync(view));
        await Interface.UntilAsync(() => FormKeys.Shows(view, ExportStores));
        FormKeys.Choose(view, Format, "Parquet");
        FormKeys.Toggle(view, "More options");
        FormKeys.Toggle(view, "Filters that find single values faster");
        FormKeys.Toggle(view, "Checksums that reveal damage");
        await Assert.That(LayoutCheck.Problems(view)).IsEmpty();
        FormKeys.Enter(view, SaveTo, path);
        Interface.Click(view.Shell.Dialogs, Export);
        await CheckReportAsync(view, command);
        await using var stream = File.OpenRead(path);
        await Assert.That((await Parquet.ReadBloomFiltersAsync(stream, ["id"], CancellationToken.None))[0]).IsNotNull();
    });

    /// <summary>Checks the report, opening it explicitly when a long export only updated the status bar.</summary>
    /// <param name="view">Window that started the export.</param>
    /// <param name="command">Export command, or null for the keyboard shortcut.</param>
    /// <param name="copyPath">Path to check and copy, if requested.</param>
    /// <returns>Completion after the report closes.</returns>
    private static async Task CheckReportAsync(MainView view, Task? command = null, string? copyPath = null)
    {
        const string exported = "Exported ";
        var shell = view.Shell;
        await Interface.UntilAsync(() => FormKeys.Shows(view, Finished)
            || (command?.IsCompleted ?? (shell.Work.Latest.Value.IsError || shell.Work.Latest.Value.Text.StartsWith(exported, StringComparison.Ordinal))));
        if (!FormKeys.Shows(view, Finished))
        {
            await Assert.That(shell.Work.Latest.Value.Text).StartsWith(exported);
            command = shell.Commands.RunAsync("show-export");
            await Interface.UntilAsync(() => FormKeys.Shows(view, Finished) || command.IsCompleted);
            await Assert.That(FormKeys.Shows(view, Finished)).IsTrue().Because(shell.Work.Latest.Value.Text);
        }

        if (copyPath is not null)
        {
            await Assert.That(FormKeys.Shows(view, copyPath)).IsTrue();
            Interface.Click(shell.Dialogs, "Copy path");
        }

        Interface.Press(view, PhysicalKey.Escape);
        if (command is not null)
        {
            await command;
        }
    }

    /// <summary>Opens the sample and gets one of its tables.</summary>
    /// <param name="view">Main view.</param>
    /// <returns>The table with the stores.</returns>
    private static async Task<CommandTarget> OpenSampleAsync(MainView view)
    {
        var shell = view.Shell;
        await shell.Commands.RunAsync(CommandIds.Sample);
        await Interface.UntilAsync(() => shell.Explorer.Nodes.Count > 1);
        var session = shell.Sources.Items[0];
        return new(shell, session, shell.Explorer.FindTable(session, Stores));
    }
}
