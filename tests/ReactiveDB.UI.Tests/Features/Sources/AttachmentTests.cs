// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.State.Sources;
using ReactiveDB.UI.Tests.Data;
using ReactiveDB.UI.Tests.Features.Transfer;
using ReactiveDB.UI.Tests.Shell;
using ReactiveDB.UI.Tests.Views;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Tests.Features.Sources;

/// <summary>Attaches databases to an open source with the keyboard.</summary>
public sealed class AttachmentTests
{
    /// <summary>Name of the main database.</summary>
    private const string Name = "shop.dbrx";

    /// <summary>Name of the other database.</summary>
    private const string Other = "stock.dbrx";

    /// <summary>Suggested name of the other database.</summary>
    private const string Alias = "stock";

    /// <summary>Rows of the other database.</summary>
    private const int Rows = 3;

    /// <summary>Command that attaches a database.</summary>
    private const string Attach = "attach-database";

    /// <summary>Command that detaches a database.</summary>
    private const string Detach = "detach-database";

    /// <summary>Input for the name of an attached database.</summary>
    private const string NameField = "Name in queries";

    /// <summary>Name of a database in memory.</summary>
    private const string Scratch = "scratch";

    /// <summary>Counts the rows of a database itself.</summary>
    private const string CountOwn = "SELECT count(*) FROM items";

    /// <summary>Counts the rows of the attached database.</summary>
    private const string Count = "SELECT count(*) FROM stock.main.items";

    /// <summary>A file is attached under a suggested name, refuses changes, comes back when its source opens again, and can be detached.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task AttachedFileComesBack() => Interface.RunWithFilesAsync(static async (view, directory) =>
    {
        await DatabaseSamples.CreateAsync(directory.File(Name), 1);
        await DatabaseSamples.CreateAsync(directory.File(Other), Rows);
        var session = (NativeSession)(await view.Shell.Sources.OpenPathAsync(directory.File(Name)))!;
        var attaching = RunAsync(view, Attach, session);
        await Interface.UntilAsync(() => view.Shell.Dialogs.IsOpen);
        await Assert.That(LayoutCheck.Problems(view)).IsEmpty();
        Fill(view, "Database file", directory.File(Other));
        await Assert.That(Box(view, NameField).Text).IsEqualTo(Alias);
        Interface.Press(view, PhysicalKey.Enter);
        await attaching;
        await Assert.That(await SessionReader.TextAsync(session, Count)).IsEqualTo("3");
        await Assert.That(async () => await SessionReader.TextAsync(session, "DELETE FROM stock.main.items")).Throws<Exception>();
        await Assert.That(await view.Shell.Sources.CloseAsync(session)).IsTrue();

        session = (NativeSession)(await view.Shell.Sources.OpenPathAsync(directory.File(Name)))!;
        await Interface.UntilAsync(() => session.Attachments.Items.ContainsKey(Alias));
        await Assert.That(await SessionReader.TextAsync(session, Count)).IsEqualTo("3");
        await RunAsync(view, Detach, session, new(CatalogKind.Database, Alias, string.Empty) { Database = Alias });
        await Assert.That(session.Attachments.Items).IsEmpty();
        await Assert.That(await view.Shell.Sources.CloseAsync(session)).IsTrue();
        session = (NativeSession)(await view.Shell.Sources.OpenPathAsync(directory.File(Name)))!;
        await Assert.That(session.Attachments.Items).IsEmpty();
    });

    /// <summary>An open source can be attached to another one. Closing it detaches it first.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task OpenSourceIsLent() => Interface.RunWithFilesAsync(static async (view, directory) =>
    {
        await DatabaseSamples.CreateAsync(directory.File(Name), 1);
        await DatabaseSamples.CreateAsync(directory.File(Other), Rows);
        var session = (NativeSession)(await view.Shell.Sources.OpenPathAsync(directory.File(Name)))!;
        var other = (await view.Shell.Sources.OpenPathAsync(directory.File(Other)))!;
        var attaching = RunAsync(view, Attach, session);
        await Interface.UntilAsync(() => view.Shell.Dialogs.IsOpen);
        var origin = Interface.Find<ComboBox>(view.Shell.Dialogs);
        await Assert.That(Interface.Focused(view)).IsSameReferenceAs(origin);
        Interface.Press(view, PhysicalKey.ArrowDown);
        await Interface.UntilAsync(() => !Box(view, "Database file").IsEffectivelyVisible);
        Interface.Find<CheckBox>(view.Shell.Dialogs, static box => box.IsEffectivelyVisible && AutomationProperties.GetName(box) == "Refuse changes to the attached database").IsChecked = false;
        _ = Box(view, NameField).Focus();
        Interface.Press(view, PhysicalKey.Enter);
        await attaching;
        _ = await SessionReader.TextAsync(session, "INSERT INTO stock.main.items VALUES (9, 'new')");
        await Assert.That(await SessionReader.TextAsync(other, CountOwn)).IsEqualTo("4");
        await Assert.That(await view.Shell.Sources.CloseAsync(other)).IsTrue();
        await Assert.That(session.Attachments.Items).IsEmpty();
        await Assert.That(await SessionReader.TextAsync(session, CountOwn)).IsEqualTo("1");
    });

    /// <summary>A source stays open when the user keeps unsaved work on its tables in another source that uses it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task UnsavedWorkKeepsLentSourceOpen() => Interface.RunWithFilesAsync(static async (view, directory) =>
    {
        await DatabaseSamples.CreateAsync(directory.File(Name), 1);
        await DatabaseSamples.CreateAsync(directory.File(Other), Rows);
        var session = (NativeSession)(await view.Shell.Sources.OpenPathAsync(directory.File(Name)))!;
        var other = (NativeSession)(await view.Shell.Sources.OpenPathAsync(directory.File(Other)))!;
        _ = await session.Attachments.AttachAsync(Alias, other.Store, true, CancellationToken.None);
        var page = view.Shell.Pages.Open("unsaved", () => new FakePage("unsaved", session) { Allows = false, Item = new(CatalogKind.Table, "items", "main") { Database = Alias } });
        await Assert.That(await view.Shell.Sources.CloseAsync(other)).IsFalse();
        await Assert.That(page.IsDisposed).IsFalse();
        await Assert.That(await SessionReader.TextAsync(session, Count)).IsEqualTo("3");
        page.Allows = true;
        await Assert.That(await view.Shell.Sources.CloseAsync(other)).IsTrue();
        await Assert.That(page.IsDisposed).IsTrue();
        await Assert.That(session.Attachments.Items).IsEmpty();
    });

    /// <summary>A database whose file is gone is not attached, and the user can stop the question.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public async Task MissingDatabaseIsForgotten()
    {
        using var directory = new TemporaryDirectory();
        var path = directory.File(Name);
        await DatabaseSamples.CreateAsync(path, 1);
        var memory = new SourceMemory(directory.Path);
        memory.Update(path, record => record with { Attachments = [new(Alias, directory.File(Other), true)] });
        await memory.FlushAsync();
        await StoredView.RunAsync(directory.Path, async view =>
        {
            var opening = view.Shell.Sources.OpenPathAsync(path);
            await Interface.UntilAsync(() => view.Shell.Dialogs.IsOpen);
            await Assert.That(LayoutCheck.Problems(view)).IsEmpty();
            Interface.Click(view.Shell.Dialogs, "Do not attach again");
            var session = (await opening)!;
            await Interface.UntilAsync(() => !view.Shell.Dialogs.IsOpen);
            await Assert.That(await SessionReader.TextAsync(session, CountOwn)).IsEqualTo("1");
        });
        await Assert.That(new SourceMemory(directory.Path).Find(path).Attachments ?? []).IsEmpty();
    }

    /// <summary>The question about a missing database takes no key when the user has continued with something else while the source was opened.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public async Task LateMissingDatabaseIsKept()
    {
        using var directory = new TemporaryDirectory();
        var path = directory.File(Name);
        await DatabaseSamples.CreateAsync(path, 1);
        var memory = new SourceMemory(directory.Path);
        memory.Update(path, record => record with { Attachments = [new(Alias, directory.File(Other), true)] });
        await memory.FlushAsync();
        await StoredView.RunAsync(directory.Path, async view =>
        {
            using var typing = Interface.ContinueDuring(view.Shell, "Opening shop");
            var opening = view.Shell.Sources.OpenPathAsync(path);
            await FormKeys.StaysAsync(view, "stock was not attached");
            Interface.Click(view.Shell.Dialogs, "Cancel");
            await Assert.That(await opening).IsNotNull();
        });
        await Assert.That(new SourceMemory(directory.Path).Find(path).Attachments!.Count).IsEqualTo(1);
    }

    /// <summary>A new database in memory is attached writable. Detaching it asks first, because its tables are lost.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task NewDatabaseInMemoryAsksBeforeItIsLost() => Interface.RunAsync(static async view =>
    {
        var session = SourceFactory.CreateMemory(1);
        await view.Shell.Sources.AddAsync(session, null);
        var attaching = RunAsync(view, "attach-new", session);
        await Interface.UntilAsync(() => view.Shell.Dialogs.IsOpen);
        Interface.Find<CheckBox>(view.Shell.Dialogs).IsChecked = true;
        _ = Box(view, NameField).Focus();
        Interface.Press(view, PhysicalKey.Enter);
        await attaching;
        _ = await SessionReader.TextAsync(session, "CREATE TABLE scratch.main.notes(id INTEGER)");
        var detaching = RunAsync(view, Detach, session, new(CatalogKind.Database, Scratch, string.Empty) { Database = Scratch });
        await Interface.UntilAsync(() => view.Shell.Dialogs.IsOpen);
        Interface.Click(view.Shell.Dialogs, "Discard scratch");
        await detaching;
        await Assert.That(session.Attachments.Items).IsEmpty();
    });

    /// <summary>Runs a command for a source.</summary>
    /// <param name="view">Application view.</param>
    /// <param name="id">Command.</param>
    /// <param name="session">Source.</param>
    /// <param name="item">Selected object, or null.</param>
    /// <returns>Completion of the command.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Task RunAsync(MainView view, string id, IDataSession session, CatalogItem? item = null) =>
        view.Shell.Commands.RunAsync(view.Shell.Commands.Find(id)!, new(view.Shell, session, item));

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
}
