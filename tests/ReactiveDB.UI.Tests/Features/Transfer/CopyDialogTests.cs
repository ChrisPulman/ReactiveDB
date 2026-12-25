// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Input;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Hub;
using ReactiveDB.UI.Features.Transfer;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.Tests.Data;
using ReactiveDB.UI.Tests.Views;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Tests.Features.Transfer;

/// <summary>Checks the forms that copy tables, with the keyboard.</summary>
public sealed class CopyDialogTests
{
    /// <summary>Command that opens the form.</summary>
    private const string CopyTo = "copy-to";

    /// <summary>Text above the two rows of the preview.</summary>
    private const string Preview = "2 rows as they will be stored";

    /// <summary>Name of a copy in the same database.</summary>
    private const string OldStaff = "staff_old";

    /// <summary>Destination in the forms.</summary>
    private const string To = "To";

    /// <summary>Button that starts a copy.</summary>
    private const string Copy = "Copy";

    /// <summary>Table with a reference.</summary>
    private const string Visits = "visits";

    /// <summary>Number of the destination in memory.</summary>
    private const int TargetNumber = 2;

    /// <summary>Tables of the source.</summary>
    private const string Shop = """
        CREATE TABLE people (id INTEGER PRIMARY KEY, name VARCHAR NOT NULL, CHECK (id > 0));
        CREATE TABLE visits (id INTEGER PRIMARY KEY, person INTEGER REFERENCES people(id), day DATE);
        CREATE INDEX visits_person ON visits (person);
        INSERT INTO people VALUES (1, 'Anna'), (2, 'Bruno');
        INSERT INTO visits VALUES (1, 1, DATE '2026-01-31'), (2, 2, NULL), (3, 1, NULL);
        """;

    /// <summary>Widths and heights that the forms support.</summary>
    private static readonly (double Width, double Height)[] Sizes = [(640, 420), (1024, 700), (1920, 1080)];

    /// <summary>Copies one table under a new name, and then its rows into an existing table.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task TableIsCopied() => Interface.RunAsync(static async view =>
    {
        var (shell, source, target) = await OpenAsync(view);
        var command = shell.Commands.RunAsync(CopyTo, new(shell, source, new(CatalogKind.Table, "people"), null));
        await Interface.UntilAsync(() => FormKeys.Shows(view, Preview));
        foreach (var (width, height) in Sizes)
        {
            Interface.Resize(view, width, height);
            await Assert.That(LayoutCheck.Problems(shell.Dialogs)).IsEmpty();
        }

        FormKeys.Enter(view, "Table name", "guests");
        FormKeys.Enter(view, "Name for name", "guest");
        Interface.Press(view, PhysicalKey.Enter);
        await Interface.UntilAsync(() => FormKeys.Shows(view, "check constraints were left out"));
        Interface.Press(view, PhysicalKey.Escape);
        await command;
        await Assert.That(await SessionReader.TextAsync(target, "SELECT id, guest FROM guests ORDER BY id")).IsEqualTo("1|Anna;2|Bruno");
        await Assert.That(string.Join(',', (await target.DescribeAsync(new(CatalogKind.Table, "guests"), CancellationToken.None)).RowKey)).IsEqualTo("id");

        command = shell.Commands.RunAsync(CopyTo, new(shell, source, new(CatalogKind.Table, "people"), null));
        await Interface.UntilAsync(() => FormKeys.Shows(view, Preview));
        FormKeys.Choose(view, "Into", "Existing table");
        await Interface.UntilAsync(() => FormKeys.Shows(view, "(leave out)"));
        FormKeys.Choose(view, "Column for name", "guest");
        FormKeys.Choose(view, "Rows", "Replace all rows");
        Interface.Click(shell.Dialogs, Copy);
        await Interface.UntilAsync(() => FormKeys.Shows(view, "Replace the rows of guests?"));
        Interface.Click(shell.Dialogs, "Replace");
        await command;
        await Assert.That(await SessionReader.TextAsync(target, "SELECT count(*) FROM guests")).IsEqualTo("2");
    });

    /// <summary>A copy beside the original refers to itself, not to the original, and has its own indexes.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task CopyRefersToItself() => Interface.RunAsync(static async view =>
    {
        var (shell, source, _) = await OpenAsync(view);
        const string script = "CREATE TABLE staff (id INTEGER PRIMARY KEY, boss INTEGER REFERENCES staff(id)); CREATE INDEX staff_boss ON staff (boss); INSERT INTO staff VALUES (1, NULL), (2, 1)";
        _ = await source.ExecuteAsync(script, CancellationToken.None);
        var command = shell.Commands.RunAsync(CopyTo, new(shell, source, new(CatalogKind.Table, "staff"), null));
        await Interface.UntilAsync(() => FormKeys.Shows(view, Preview));
        FormKeys.Choose(view, To, source.Name);
        FormKeys.Enter(view, "Table name", OldStaff);
        Interface.Press(view, PhysicalKey.Enter);
        await command;
        var copy = await source.DescribeAsync(new(CatalogKind.Table, OldStaff), CancellationToken.None);
        await Assert.That(copy.ForeignKeys[0].Target.Name).IsEqualTo(OldStaff);
        await Assert.That(copy.Indexes[0].Name).IsEqualTo("staff_old_boss");
    });

    /// <summary>Copies every table with its references and refuses to do it twice.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task DatabaseIsCopied() => Interface.RunAsync(static async view =>
    {
        var (shell, source, target) = await OpenAsync(view);
        var command = shell.Commands.RunAsync("copy-tables", new(shell, source, null, null));
        await Interface.UntilAsync(() => FormKeys.Shows(view, Visits));
        await Assert.That(FormKeys.Shows(view, To)).IsTrue();
        foreach (var (width, height) in Sizes)
        {
            Interface.Resize(view, width, height);
            await Assert.That(LayoutCheck.Problems(shell.Dialogs)).IsEmpty();
        }

        Interface.Click(shell.Dialogs, Copy);
        await command;
        await Assert.That(shell.Work.Latest.Value.Text).IsEqualTo($"Copied 2 tables with 5 rows to {target.Name}");
        await Assert.That((await target.DescribeAsync(new(CatalogKind.Table, Visits), CancellationToken.None)).ForeignKeys.Count).IsEqualTo(1);

        command = shell.Commands.RunAsync("copy-tables", new(shell, source, new(CatalogKind.Table, Visits)));
        await Interface.UntilAsync(() => FormKeys.Shows(view, Visits));
        Interface.Click(shell.Dialogs, Copy);
        await Interface.UntilAsync(() => FormKeys.Shows(view, "'people' already exists"));
        FormKeys.Choose(view, "Tables that exist already", "Keep them");
        Interface.Click(shell.Dialogs, Copy);
        await Interface.UntilAsync(() => FormKeys.Shows(view, "the existing table was kept"));
        Interface.Press(view, PhysicalKey.Escape);
        await command;
        await Assert.That(await SessionReader.TextAsync(target, "SELECT count(*) FROM visits")).IsEqualTo("3");
    });

    /// <summary>Offers the source where the command was started as the destination, although another one was opened earlier.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task TablesAreFetchedIntoTheChosenSource() => Interface.RunAsync(static async view =>
    {
        var other = SourceFactory.CreateMemory(TargetNumber + 1);
        await view.Shell.Sources.AddAsync(other, null);
        var (shell, _, target) = await OpenAsync(view);
        var command = shell.Commands.RunAsync("copy-tables-from", new(shell, target));
        Interface.Press(view, PhysicalKey.ArrowDown);
        Interface.Press(view, PhysicalKey.Enter);
        await Interface.UntilAsync(() => FormKeys.Shows(view, Visits));
        Interface.Click(shell.Dialogs, Copy);
        await command;
        await Assert.That(await SessionReader.TextAsync(target, "SELECT count(*) FROM visits")).IsEqualTo("3");
        await Assert.That(shell.Explorer.FindTable(other, Visits)).IsNull();
    });

    /// <summary>Offers combined sources after the databases that keep the rows, and the copied source last.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task LastingDestinationsComeFirst() => Interface.RunAsync(static async view =>
    {
        await view.Shell.Sources.AddAsync(new HubSession("combined 1"), null);
        var (shell, source, target) = await OpenAsync(view);
        var names = CopyDialog.Destinations(shell, source).ConvertAll(static session => session.Name);
        await Assert.That(string.Join(',', names)).IsEqualTo($"{target.Name},combined 1,{source.Name}");
    });

    /// <summary>Opens a filled and an empty database.</summary>
    /// <param name="view">Main view.</param>
    /// <returns>Application, source and destination.</returns>
    private static async Task<(AppShell Shell, IDataSession Source, IDataSession Target)> OpenAsync(MainView view)
    {
        var (source, target) = (SourceFactory.CreateMemory(1), SourceFactory.CreateMemory(TargetNumber));
        _ = await source.ExecuteAsync(Shop, CancellationToken.None);
        await view.Shell.Sources.AddAsync(source, null);
        await view.Shell.Sources.AddAsync(target, null);
        return (view.Shell, source, target);
    }
}
