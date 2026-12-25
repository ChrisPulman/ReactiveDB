// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.VisualTree;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Features.Sources;
using ReactiveDB.UI.Platform;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State.Sources;
using ReactiveDB.UI.Tests.Data;
using ReactiveDB.UI.Tests.Features.Transfer;
using ReactiveDB.UI.Tests.Views;
using ReactiveDB.UI.Views;
using ReactiveDB.UI.Views.Sources;

namespace ReactiveDB.UI.Tests.Features.Sources;

/// <summary>Tests the connection form and saved connections with real key presses. Servers are used when their variables are set.</summary>
public sealed class ConnectionTests
{
    /// <summary>Command that opens the form.</summary>
    private const string Connect = "connect";

    /// <summary>Command that lists the saved connections.</summary>
    private const string Saved = "saved-connections";

    /// <summary>Button that fills the form.</summary>
    private const string Paste = "Paste connection string";

    /// <summary>Server in the examples.</summary>
    private const string Host = "db.example";

    /// <summary>Choice of the database system.</summary>
    private const string DatabaseType = "Database type";

    /// <summary>Host input.</summary>
    private const string Server = "Server";

    /// <summary>Address of this computer.</summary>
    private const string Local = "127.0.0.1";

    /// <summary>Password input.</summary>
    private const string Password = "Password";

    /// <summary>Name input.</summary>
    private const string Name = "Name";

    /// <summary>Name of a duplicated connection.</summary>
    private const string Copy = "Work copy";

    /// <summary>New name of a saved connection.</summary>
    private const string Renamed = "Office";

    /// <summary>Server of the duplicated connection.</summary>
    private const string OtherHost = "test.example";

    /// <summary>Button that tests the settings.</summary>
    private const string Test = "Test connection";

    /// <summary>Input for a SQLite file.</summary>
    private const string DatabaseFile = "Database file";

    /// <summary>Option that creates a SQLite file.</summary>
    private const string CreatesFile = "Create the file";

    /// <summary>Option that protects data.</summary>
    private const string Refuses = "Refuse changes";

    /// <summary>Option that saves a connection.</summary>
    private const string SavesConnection = "Save this connection";

    /// <summary>A connection string fills the form, and the copy has no password.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ConnectionStringFillsTheForm() => Interface.RunAsync(static async view =>
    {
        var secret = $"{Guid.NewGuid():N}";
        var clipboard = TopLevel.GetTopLevel(view)!.Clipboard!;
        await clipboard.SetTextAsync($"mysql://ann:{secret}@db.example:3307/shop?Keepalive=30");
        var connecting = view.Shell.Commands.RunAsync(Connect);
        await Interface.UntilAsync(() => view.Shell.Dialogs.IsOpen);
        Interface.Click(Button(view, Paste));
        await Interface.UntilAsync(() => Box(view, Server).Text == Host);
        await Assert.That(Box(view, "User").Text).IsEqualTo("ann");
        await Assert.That(Box(view, Password).Text).IsEqualTo(secret);
        await Assert.That(Box(view, "Additional settings").Text).Contains("30");
        Interface.Click(Button(view, "Copy connection string"));
        await Interface.UntilAsync(() => HasText(view, "without the password"));
        await Assert.That(await clipboard.TryGetTextAsync()).StartsWith("Server=db.example;Port=3307;");
        await Assert.That(await clipboard.TryGetTextAsync()).DoesNotContain(secret);
        await Assert.That(LayoutCheck.Problems(view)).IsEmpty();
        Interface.Press(view, PhysicalKey.Escape);
        await connecting;
    });

    /// <summary>The help below the fields is about the chosen database system only.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task HelpIsAboutTheChosenSystem() => Interface.RunAsync(static async view =>
    {
        const string user = "the database with the name of the user is opened";
        const string local = "(localdb)";
        var connecting = view.Shell.Commands.RunAsync(Connect);
        await Interface.UntilAsync(() => view.Shell.Dialogs.IsOpen);
        FormKeys.Choose(view, DatabaseType, "PostgreSQL");
        await Interface.UntilAsync(() => HasText(view, user));
        FormKeys.Choose(view, DatabaseType, "MySQL");
        await Interface.UntilAsync(() => !HasText(view, user));
        await Assert.That(HasText(view, "Open the list to see the databases of the server.")).IsTrue();
        await Assert.That(HasText(view, local)).IsFalse();
        FormKeys.Choose(view, DatabaseType, "SQL Server");
        await Interface.UntilAsync(() => HasText(view, local));
        await Assert.That(HasText(view, "Leave empty to sign in with your Windows account.")).IsTrue();
        Interface.Press(view, PhysicalKey.Escape);
        await connecting;
    });

    /// <summary>A failed test stays in the form and does not open a source.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task FailedTestStaysInTheForm() => Interface.RunAsync(static async view =>
    {
        var connecting = view.Shell.Commands.RunAsync(Connect);
        await Interface.UntilAsync(() => view.Shell.Dialogs.IsOpen);
        Fill(view, Server, Local);
        Fill(view, "Port", "1");
        Interface.Click(Button(view, Test));
        await Interface.UntilAsync(() => HasText(view, "The server cannot be reached.") && Button(view, Test).IsEffectivelyVisible);
        await Assert.That(view.Shell.Dialogs.IsOpen).IsTrue();
        await Assert.That(view.Shell.Sources.Items).IsEmpty();

        // The result belongs to the settings that were tested.
        Fill(view, "Port", "2");
        await Interface.UntilAsync(() => !HasText(view, "The server cannot be reached."));
        Interface.Press(view, PhysicalKey.Escape);
        await connecting;
    });

    /// <summary>A SQLite file is created, and opened again without the possibility to change it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task SqliteFileIsCreatedAndProtected() => Interface.RunWithFilesAsync(static async (view, directory) =>
    {
        var path = directory.File("shop.sqlite");
        await OpenFileAsync(view, path, CreatesFile);
        _ = await SessionReader.TextAsync(view.Shell.Sources.Items[0], "CREATE TABLE items(id INTEGER)");
        await Assert.That(await view.Shell.Sources.CloseAsync(view.Shell.Sources.Items[0])).IsTrue();
        await OpenFileAsync(view, path, Refuses);
        var session = view.Shell.Sources.Items[0];
        await Assert.That(session.IsReadOnly).IsTrue();
        await Assert.That(async () => await SessionReader.TextAsync(session, "INSERT INTO items VALUES (1)")).Throws<Exception>();
        await Assert.That(await SessionReader.TextAsync(session, "SELECT count(*) FROM items")).IsEqualTo("0");
    });

    /// <summary>Testing the settings of a new SQLite file does not create it, so that connecting still can.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task TestDoesNotCreateTheFile() => Interface.RunWithFilesAsync(static async (view, directory) =>
    {
        var path = directory.File("new.sqlite");
        var connecting = view.Shell.Commands.RunAsync(Connect);
        await FillFileAsync(view, path, CreatesFile);
        Interface.Click(Button(view, Test));
        await Interface.UntilAsync(() => HasText(view, $"will create {path}"));
        await Assert.That(File.Exists(path)).IsFalse();
        Fill(view, DatabaseFile, path);
        Interface.Press(view, PhysicalKey.Enter);
        await connecting;
        await Assert.That(view.Shell.Sources.Items.Count).IsEqualTo(1);
        await Assert.That(File.Exists(path)).IsTrue();
    });

    /// <summary>Connecting does not replace another saved connection that has the same name.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public async Task SavedNameIsNotReplaced()
    {
        using var directory = new TemporaryDirectory();
        var memory = new SourceMemory(directory.Path);
        memory.SaveConnection(new(Renamed, Servers.PostgreSql, Host, 1), null);
        await memory.FlushAsync();
        await StoredView.RunAsync(directory.Path, static async view =>
        {
            var connecting = view.Shell.Commands.RunAsync(Connect);
            await Interface.UntilAsync(() => view.Shell.Dialogs.IsOpen);
            Fill(view, Server, Local);
            Fill(view, "Port", "1");
            Interface.Find<CheckBox>(view.Shell.Dialogs, static box => AutomationProperties.GetName(box) == SavesConnection).IsChecked = true;
            Fill(view, Name, "office");
            Interface.Press(view, PhysicalKey.Enter);
            await Interface.UntilAsync(() => HasText(view, "Another connection is saved as office"));
            Interface.Press(view, PhysicalKey.Escape);
            await connecting;
        });
    }

    /// <summary>The form after a failed saved connection takes no key when the user has continued with something else while it was connecting.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public async Task LateFormTakesNoKey()
    {
        using var directory = new TemporaryDirectory();
        await StoredView.RunAsync(directory.Path, async view =>
        {
            var shell = view.Shell;
            var memory = new SourceMemory(directory.Path);
            memory.SaveConnection(new(Renamed, Servers.PostgreSql, Local, 1, KeepsPassword: true), null);
            new ServerCommands(shell, memory, new FakeVault("secret")).Register();
            using var typing = Interface.ContinueDuring(shell, $"Connecting to {Renamed}");
            var connecting = shell.Commands.RunAsync(Saved);
            await Interface.UntilAsync(() => shell.Dialogs.IsOpen);
            Interface.Press(view, PhysicalKey.Enter);
            await Interface.UntilAsync(() => HasText(view, "Connect to a server"));
            Interface.Type(view, "x");
            await Assert.That(Box(view, Password).Text ?? string.Empty).IsEmpty();
            Interface.Press(view, PhysicalKey.Escape);
            Interface.Press(view, PhysicalKey.Escape);
            await connecting;
            await memory.FlushAsync();
        });
    }

    /// <summary>The connection string of a SQLite file selects the file, and settings of other programs are named instead of refusing the text.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ForeignSettingsAreExplained() => Interface.RunAsync(static async view =>
    {
        var clipboard = TopLevel.GetTopLevel(view)!.Clipboard!;
        await clipboard.SetTextAsync($"postgres://ann@{Host}/shop?pgbouncer=true");
        var connecting = view.Shell.Commands.RunAsync(Connect);
        await Interface.UntilAsync(() => view.Shell.Dialogs.IsOpen);
        Interface.Click(Button(view, Paste));
        await Interface.UntilAsync(() => HasText(view, "ReactiveDB does not use pgbouncer."));
        await Assert.That(Box(view, Server).Text).IsEqualTo(Host);
        await clipboard.SetTextAsync("Data Source=/data/shop.db;Mode=ReadOnly");
        Interface.Click(Button(view, Paste));
        await Interface.UntilAsync(() => Box(view, DatabaseFile) is { IsEffectivelyVisible: true, Text: "/data/shop.db" });
        await Assert.That(Interface.Find<CheckBox>(view.Shell.Dialogs, static box => AutomationProperties.GetName(box) == Refuses).IsChecked).IsTrue();
        await Assert.That(LayoutCheck.Problems(view)).IsEmpty();
        Interface.Press(view, PhysicalKey.Escape);
        await connecting;
    });

    /// <summary>Saved connections can be edited, duplicated and removed with the keyboard and the mouse.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public async Task SavedConnectionsAreManaged()
    {
        const string last = "Zoo";
        using var directory = new TemporaryDirectory();
        var memory = new SourceMemory(directory.Path);
        memory.SaveConnection(new("Work", Servers.PostgreSql, Host, 1, "shop", "ann"), null);
        await memory.FlushAsync();
        await StoredView.RunAsync(directory.Path, static async view =>
        {
            var managing = view.Shell.Commands.RunAsync(Saved);
            await Interface.UntilAsync(() => view.Shell.Dialogs.IsOpen);
            await Assert.That(LayoutCheck.Problems(view)).IsEmpty();
            Interface.Click(Button(view, "Duplicate…"));
            await Interface.UntilAsync(() => HasText(view, "Save a connection"));
            await Assert.That(Box(view, Name).Text).IsEqualTo(Copy);
            await Assert.That(HasText(view, "Passwords are not saved")).IsEqualTo(PasswordVault.Find() is null);
            await Assert.That(LayoutCheck.Problems(view)).IsEmpty();
            Fill(view, Server, OtherHost);
            Interface.Press(view, PhysicalKey.Enter);
            await Interface.UntilAsync(() => HasText(view, OtherHost));
            await Assert.That(Interface.Find<ChoiceList>(view).Selected!.Title).IsEqualTo(Copy);
            Interface.Press(view, PhysicalKey.ArrowUp);
            Interface.Click(Button(view, "Edit…"));
            await Interface.UntilAsync(() => HasText(view, "Edit Work"));
            Fill(view, Name, Copy);
            Interface.Press(view, PhysicalKey.Enter);
            await Interface.UntilAsync(() => HasText(view, "Another connection is saved as Work copy"));
            Fill(view, Name, last);
            Interface.Press(view, PhysicalKey.Enter);
            await Interface.UntilAsync(() => HasText(view, last));
            await Assert.That(Interface.Find<ChoiceList>(view).Selected!.Title).IsEqualTo(last);
            Interface.Click(Button(view, "Remove"));
            await Interface.UntilAsync(() => HasText(view, "The server and its data stay."));
            Interface.Click(Button(view, $"Remove {last}"));
            await Interface.UntilAsync(() => HasText(view, "Choose a connection.") && !HasText(view, last));
            Interface.Press(view, PhysicalKey.Escape);
            await managing;
        });
        var saved = new SourceMemory(directory.Path).Connections;
        await Assert.That(saved.Count).IsEqualTo(1);
        await Assert.That(saved[0]).IsEqualTo(new(Copy, Servers.PostgreSql, OtherHost, 1, "shop", "ann"));
    }

    /// <summary>A server is opened from a connection string, saved without its password, reconnected, and shows its other databases.</summary>
    /// <param name="adapter">Adapter.</param>
    /// <param name="variable">Variable with the connection string.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(Servers.PostgreSql, "REACTIVEDB_UI_POSTGRES")]
    [Arguments(Servers.MySql, "REACTIVEDB_UI_MYSQL")]
    [Arguments(Servers.SqlServer, "REACTIVEDB_UI_SQLSERVER")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ServerIsUsedAgain(string adapter, string variable) => Interface.RunAsync(async view =>
    {
        if (Environment.GetEnvironmentVariable(variable) is not { Length: > 0 } text)
        {
            return;
        }

        await TopLevel.GetTopLevel(view)!.Clipboard!.SetTextAsync(text);
        var connecting = view.Shell.Commands.RunAsync(Connect);
        await Interface.UntilAsync(() => view.Shell.Dialogs.IsOpen);
        Interface.Click(Button(view, Paste));
        await Interface.UntilAsync(() => Box(view, Password).Text is { Length: > 0 });
        Interface.Click(Button(view, Test));
        await Interface.UntilAsync(() => HasText(view, "The connection works."));
        Interface.Find<CheckBox>(view.Shell.Dialogs, static box => AutomationProperties.GetName(box) == SavesConnection).IsChecked = true;
        Fill(view, Name, Renamed);
        Interface.Press(view, PhysicalKey.Enter);
        await connecting;
        var session = (ProviderSession)view.Shell.Sources.Items[0];
        await Assert.That(session.Name).IsEqualTo(Renamed);
        await Assert.That(session.Provider.Name).IsEqualTo(adapter);
        await Assert.That(view.Shell.Work.Latest.Value.Text).IsEqualTo("Saved Office without a password.");
        await RunAsync(view, "reconnect", session);
        await Assert.That(view.Shell.Work.Latest.Value.IsError).IsFalse();
        await Assert.That(await SessionReader.TextAsync(session, "SELECT 1")).IsEqualTo("1");

        var name = $"ui_source_{Guid.NewGuid():N}";
        _ = await SessionReader.TextAsync(session, $"CREATE DATABASE {name}");
        try
        {
            var choosing = RunAsync(view, "open-server-database", session);
            await Interface.UntilAsync(() => view.Shell.Dialogs.IsOpen);
            Interface.Type(view, name);
            Interface.Press(view, PhysicalKey.Enter);
            await choosing;
            var other = view.Shell.Sources.Items[1];
            await Assert.That(other.Name).IsEqualTo(name);
            await Assert.That(await view.Shell.Sources.CloseAsync(other)).IsTrue();
        }
        finally
        {
            await session.ReconnectAsync(CancellationToken.None);
            _ = await SessionReader.TextAsync(session, adapter is Servers.SqlServer ? ServerSql.RemoveDatabase(name) : $"DROP DATABASE {name}");
        }
    });

    /// <summary>Opens a SQLite file with the form.</summary>
    /// <param name="view">Application view.</param>
    /// <param name="path">Path.</param>
    /// <param name="option">Option to select.</param>
    /// <returns>Completion after the file is open.</returns>
    private static async Task OpenFileAsync(MainView view, string path, string option)
    {
        var connecting = view.Shell.Commands.RunAsync(Connect);
        await FillFileAsync(view, path, option);
        Interface.Press(view, PhysicalKey.Enter);
        await connecting;
    }

    /// <summary>Enters the path of a SQLite file and selects an option.</summary>
    /// <param name="view">Application view.</param>
    /// <param name="path">Path.</param>
    /// <param name="option">Option to select.</param>
    /// <returns>Completion after the form is filled.</returns>
    private static async Task FillFileAsync(MainView view, string path, string option)
    {
        await Interface.UntilAsync(() => view.Shell.Dialogs.IsOpen);
        var type = Interface.Find<ComboBox>(view.Shell.Dialogs);
        type.SelectedIndex = ((IReadOnlyList<FormChoice>)type.ItemsSource!).Count - 1 - 1;
        Fill(view, DatabaseFile, path);
        Interface.Find<CheckBox>(view.Shell.Dialogs, box => box.IsEffectivelyVisible && AutomationProperties.GetName(box) == option).IsChecked = true;
    }

    /// <summary>Runs a command for a source.</summary>
    /// <param name="view">Application view.</param>
    /// <param name="id">Command.</param>
    /// <param name="session">Source.</param>
    /// <returns>Completion of the command.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Task RunAsync(MainView view, string id, IDataSession session) => view.Shell.Commands.RunAsync(view.Shell.Commands.Find(id)!, new(view.Shell, session));

    /// <summary>Types into a named input of a dialog.</summary>
    /// <param name="view">Application view.</param>
    /// <param name="name">Name of the input.</param>
    /// <param name="text">New text.</param>
    private static void Fill(MainView view, string name, string text)
    {
        var box = Box(view, name);
        _ = box.Focus();
        box.SelectAll();
        Interface.Type(view, text);
    }

    /// <summary>Finds a named input of a dialog.</summary>
    /// <param name="view">Application view.</param>
    /// <param name="name">Name of the input.</param>
    /// <returns>The input.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static TextBox Box(MainView view, string name) => Interface.Find<TextBox>(view.Shell.Dialogs, box => AutomationProperties.GetName(box) == name);

    /// <summary>Finds a visible button of a dialog.</summary>
    /// <param name="view">Application view.</param>
    /// <param name="text">Text on the button.</param>
    /// <returns>The button.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Button Button(MainView view, string text) => Interface.Find<Button>(view.Shell.Dialogs, button => button is { IsEffectivelyVisible: true, Content: string shown } && shown == text);

    /// <summary>Reports whether a dialog shows a text.</summary>
    /// <param name="view">Application view.</param>
    /// <param name="text">Part of the text.</param>
    /// <returns>Whether it is visible.</returns>
    private static bool HasText(MainView view, string text)
    {
        foreach (var visual in view.Shell.Dialogs.GetVisualDescendants())
        {
            if (visual is TextBlock { IsEffectivelyVisible: true, Text: { } shown } && shown.Contains(text, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }
}
