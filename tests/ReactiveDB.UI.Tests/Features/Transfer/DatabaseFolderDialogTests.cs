// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Input;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Transfer;
using ReactiveDB.UI.Tests.Data;
using ReactiveDB.UI.Tests.Views;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Tests.Features.Transfer;

/// <summary>Checks the forms for whole databases with the keyboard.</summary>
public sealed class DatabaseFolderDialogTests
{
    /// <summary>Name of the folder and of its table.</summary>
    private const string Prices = "prices";

    /// <summary>Command that imports a folder.</summary>
    private const string ImportCommand = "import-database";

    /// <summary>Label of the destination.</summary>
    private const string Into = "Import into";

    /// <summary>Label of the folder.</summary>
    private const string Folder = "Folder with the exported database";

    /// <summary>Button that starts the import.</summary>
    private const string Import = "Import";

    /// <summary>Table of the exported database.</summary>
    private const string PricesSql = "CREATE TABLE prices (id INTEGER PRIMARY KEY, price DECIMAL(8,2), total HUGEINT); INSERT INTO prices VALUES (1, 2.50, 3)";

    /// <summary>Reads the price of the table.</summary>
    private const string PriceQuery = "SELECT price FROM prices";

    /// <summary>Widths and heights that the forms support.</summary>
    private static readonly (double Width, double Height)[] Sizes = [(640, 420), (1024, 700), (1920, 1080)];

    /// <summary>Exports a database and imports it into a new file.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task DatabaseIsExportedAndImported() => Interface.RunWithFilesAsync(static async (view, directory) =>
    {
        var shell = view.Shell;
        var source = SourceFactory.CreateMemory(1);
        _ = await source.ExecuteAsync(PricesSql, CancellationToken.None);
        await shell.Sources.AddAsync(source, null);

        var command = shell.Commands.RunAsync("export-database", new(shell, source));
        await Interface.UntilAsync(() => FormKeys.Shows(view, "Name of the new folder"));
        await Assert.That(FormKeys.Shows(view, "the schemas, types, tables with their keys and indexes, views, sequences and macros")).IsTrue();
        await Assert.That(FormKeys.Shows(view, "Temporary tables are not.")).IsTrue();
        FormKeys.Enter(view, "Create the folder in", directory.Path);
        FormKeys.Enter(view, "Name of the new folder", Prices);
        FormKeys.Choose(view, "Format of the rows", "Parquet");
        await Interface.ClickWhenReadyAsync(shell.Dialogs, "Export");
        await Interface.UntilAsync(() => FormKeys.Shows(view, "cannot store prices.total (HUGEINT)"));
        foreach (var (width, height) in Sizes)
        {
            Interface.Resize(view, width, height);
            await Assert.That(LayoutCheck.Problems(shell.Dialogs)).IsEmpty();
        }

        FormKeys.Choose(view, "Format of the rows", "CSV");
        await Interface.ClickWhenReadyAsync(shell.Dialogs, "Export");
        await Interface.UntilAsync(() => FormKeys.Shows(view, "Export finished"));
        Interface.Press(view, PhysicalKey.Escape);
        await command;
        await Assert.That(File.Exists(Path.Combine(directory.Path, Prices, "prices.csv"))).IsTrue();

        command = shell.Commands.RunAsync(ImportCommand, new(shell, source));
        await Interface.UntilAsync(() => FormKeys.Shows(view, Into));
        FormKeys.Enter(view, Folder, directory.Path);
        await Interface.ClickWhenReadyAsync(shell.Dialogs, Import);
        await Interface.UntilAsync(() => FormKeys.Shows(view, "has no manifest.json"));
        FormKeys.Enter(view, Folder, Path.Combine(directory.Path, Prices));
        foreach (var (width, height) in Sizes)
        {
            Interface.Resize(view, width, height);
            await Assert.That(LayoutCheck.Problems(shell.Dialogs)).IsEmpty();
        }

        await Interface.ClickWhenReadyAsync(shell.Dialogs, Import);
        await command;
        var opened = shell.Sources.Items[^1];
        await Assert.That(opened.Name).IsEqualTo("prices.dbrx");
        await Assert.That(await SessionReader.TextAsync(opened, PriceQuery)).IsEqualTo("2.50");
    });

    /// <summary>The new file gets its extension, an existing file is not replaced, and another open database can receive the tables.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task DestinationIsChosen() => Interface.RunWithFilesAsync(static async (view, directory) =>
    {
        var shell = view.Shell;
        var source = SourceFactory.CreateMemory(1);
        _ = await source.ExecuteAsync(PricesSql, CancellationToken.None);
        await shell.Sources.AddAsync(source, null);
        var folder = Path.Combine(directory.Path, Prices);
        _ = await DatabaseFolder.ExportAsync(source, folder, DatabaseFolder.Json, CancellationToken.None);

        // A name without an extension stands for the same file.
        var path = Path.Combine(directory.Path, "again");
        await StartAsync(view, folder, path);
        await Interface.UntilAsync(() => shell.Sources.Items.Count == 1 + 1);
        await Assert.That(shell.Settings.State.Value.Recent[0].Location).IsEqualTo($"{path}.dbrx");
        await Interface.UntilAsync(() => !shell.Dialogs.IsOpen);
        _ = await shell.Sources.CloseAsync(shell.Sources.Items[^1]);
        await StartAsync(view, folder, path);
        await Interface.UntilAsync(() => FormKeys.Shows(view, "again.dbrx already exists in this folder"));
        await Interface.ClickWhenReadyAsync(shell.Dialogs, "Cancel");
        await Interface.UntilAsync(() => !shell.Dialogs.IsOpen);

        // A source of another kind can be selected, because the folder does not have to go there.
        await File.WriteAllTextAsync(directory.File("notes.csv"), "id\n1\n");
        var file = await FileSession.OpenAsync(directory.File("notes.csv"), CancellationToken.None);
        await shell.Sources.AddAsync(file, null);
        var empty = SourceFactory.CreateMemory(Sizes.Length);
        await shell.Sources.AddAsync(empty, null);
        await Assert.That(shell.Commands.Find(ImportCommand)!.IsReady(new(shell, file))).IsTrue();
        var command = shell.Commands.RunAsync(ImportCommand, new(shell, file));
        await Interface.UntilAsync(() => FormKeys.Shows(view, Into));
        FormKeys.Choose(view, Into, empty.Name);
        FormKeys.Enter(view, Folder, folder);
        await Interface.ClickWhenReadyAsync(shell.Dialogs, Import);
        await command;
        await Assert.That(await SessionReader.TextAsync(empty, PriceQuery)).IsEqualTo("2.50");
    });

    /// <summary>Starts the import of a folder into a new file.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="folder">Exported folder.</param>
    /// <param name="path">Entered path of the new file.</param>
    /// <returns>Completion after the button was pressed.</returns>
    private static async Task StartAsync(MainView view, string folder, string path)
    {
        _ = view.Shell.Commands.RunAsync(ImportCommand, new(view.Shell, view.Shell.Sources.Items[0]));
        await Interface.UntilAsync(() => FormKeys.Shows(view, Into));
        FormKeys.Enter(view, Folder, folder);
        FormKeys.Enter(view, "New database", path);
        await Interface.ClickWhenReadyAsync(view.Shell.Dialogs, Import);
    }
}
