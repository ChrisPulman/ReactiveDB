// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveDB.UI.State.Design;
using ReactiveDB.UI.Tests.Data;
using ReactiveDB.UI.Tests.Views;
using ReactiveDB.UI.Views;
using ReactiveDB.UI.Views.Design;

namespace ReactiveDB.UI.Tests.Features.Design;

/// <summary>Uses pages about a table and about other entries while they are read again.</summary>
public sealed class PageReloadTests
{
    /// <summary>The table.</summary>
    private const string People = "people";

    /// <summary>Failure of a read.</summary>
    private const string Failure = "The connection is gone.";

    /// <summary>Button that is only shown instead of the content.</summary>
    private const string Retry = "Try again";

    /// <summary>Button on the page of an index.</summary>
    private const string OpenTable = "Open table";

    /// <summary>Entries of the tests.</summary>
    private const string Script = """
        CREATE TABLE people(id INTEGER PRIMARY KEY, name VARCHAR);
        CREATE INDEX people_name_idx ON people(name);
        """;

    /// <summary>Verifies that a failed read leaves the structure with the name that is typed, and only reports the failure.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task FailuresLeaveTheStructure() => Interface.RunAsync(static async view =>
    {
        var session = await DesignWindow.OpenHeldAsync(view, Script);
        var designer = await DesignWindow.OpenStructureAsync(view, session, People);
        var reading = await ReloadAsync(view, session);
        designer.Focus(new(DesignPart.Columns, 1));
        var name = (TextBox)Interface.Focused(view)!;
        name.SelectAll();
        Interface.Type(view, "nick");
        await FailAsync(view, reading);
        await Assert.That(Interface.Focused(view)).IsSameReferenceAs(name);
        Interface.Type(view, "name");
        await Assert.That((name.Text, DesignWindow.Columns(designer.Design.Current))).IsEqualTo(("nickname", "id, nickname"));
        await Assert.That(DesignWindow.Texts(view)).DoesNotContain(Retry);
    });

    /// <summary>Verifies that a failed read leaves a definition and the page of an index, and that the first read still offers to try again.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task FailuresLeaveOtherPages() => Interface.RunAsync(static async view =>
    {
        var session = await DesignWindow.OpenHeldAsync(view, Script);
        var reading = session.Hold(nameof(ISchemaCatalog.DescribeAsync));
        var page = view.Shell.OpenTable(session, new(CatalogKind.Table, People, DesignWindow.Schema), SectionIds.Definition)!;
        reading.Fail(new InputException(Failure));
        await Interface.UntilAsync(() => DesignWindow.Texts(page.View).Contains(Failure, StringComparison.Ordinal));
        reading = session.Hold(nameof(ISchemaCatalog.DescribeAsync));
        reading.Open();
        Interface.Click(page.View, Retry);
        await Interface.UntilAsync(() => Shown<DefinitionView>(page.View) is { Text.Length: > 0 });
        await FailAsync(view, await ReloadAsync(view, session));
        await Assert.That(Shown<DefinitionView>(page.View)).IsNotNull();

        session.Hold(nameof(ISchemaCatalog.DescribeAsync)).Open();
        var index = await OpenIndexAsync(view, session);
        await FailAsync(view, await ReloadAsync(view, session));
        await Assert.That(Shown<ObjectView>(index)).IsNotNull();
    });

    /// <summary>Verifies that the buttons and values of an index keep the keyboard, a held click and a selected text while the index is read again.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ButtonsStayDuringARead() => Interface.RunAsync(static async view =>
    {
        var session = await DesignWindow.OpenHeldAsync(view, Script);
        var page = await OpenIndexAsync(view, session);
        var button = Button(page);
        await Assert.That(button.Focus()).IsTrue();
        (await ReloadAsync(view, session)).Open();
        await Interface.UntilAsync(() => !ReferenceEquals(Button(page), button));
        await Assert.That(Interface.Focused(view)).IsSameReferenceAs(Button(page));

        var value = Columns(page);
        await Assert.That(value.Focus()).IsTrue();
        value.SelectAll();
        (await ReloadAsync(view, session)).Open();
        await Interface.UntilAsync(() => !ReferenceEquals(Columns(page), value));
        await Assert.That((ReferenceEquals(Interface.Focused(view), Columns(page)), Columns(page).SelectedText)).IsEqualTo((true, "name"));

        // The button that is held while the page is read again still opens the table.
        var reading = await ReloadAsync(view, session);
        Interface.Draw();
        (button, value) = (Button(page), Columns(page));
        var window = TopLevel.GetTopLevel(view)!;
        var point = button.TranslatePoint(new Rect(button.Bounds.Size).Center, window)!.Value;
        window.MouseDown(point, MouseButton.Left);
        reading.Open();
        await Interface.UntilAsync(() => !ReferenceEquals(Columns(page), value));
        await Assert.That(Button(page)).IsSameReferenceAs(button);
        window.MouseUp(point, MouseButton.Left);
        await Assert.That(view.Shell.Pages.Current!.Item!.Name).IsEqualTo(People);
    });

    /// <summary>Verifies that the page of a renamed index shows the new name at once, and not after the explorer was read, when the user may be somewhere else.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RenamedPartsReopenAtOnce() => Interface.RunAsync(static async view =>
    {
        const string renamed = "people_idx";
        var session = await DesignWindow.OpenHeldAsync(view, Script);
        var page = await OpenIndexAsync(view, session);
        Interface.Click(page, "Rename…");
        var dialog = await DesignWindow.DialogAsync(view);
        Interface.Type(view, renamed);
        var count = view.Shell.Pages.Items.Count;
        var listing = session.Hold(nameof(ISchemaCatalog.BrowseAsync));
        Interface.Click(dialog, "Rename");
        await Interface.UntilAsync(() => listing.IsReached && view.Shell.Pages.Current is { Item.Name: renamed });
        listing.Open();
        await Interface.ReportsAsync(view.Shell.Work, $"Renamed people_name_idx to {renamed}.");
        await Assert.That(view.Shell.Pages.Items).Count().IsEqualTo(count);
    });

    /// <summary>Opens the page of the index.</summary>
    /// <param name="view">Window content.</param>
    /// <param name="session">Source.</param>
    /// <returns>The page.</returns>
    private static async Task<Control> OpenIndexAsync(MainView view, HeldSession session)
    {
        await view.Shell.OpenAsync(session, new(CatalogKind.Index, "people_name_idx", DesignWindow.Schema) { Owner = People });
        var page = view.Shell.Pages.Current!.View;
        await Interface.UntilAsync(() => Shown<ObjectView>(page) is not null);
        return page;
    }

    /// <summary>Reads the present page again.</summary>
    /// <param name="view">Window content.</param>
    /// <param name="session">Source.</param>
    /// <returns>What stops the read.</returns>
    private static async Task<RequestGate> ReloadAsync(MainView view, HeldSession session)
    {
        var reading = session.Hold(nameof(ISchemaCatalog.DescribeAsync));
        await Assert.That(view.Shell.Pages.Current!.HandleKey(Key.F5, KeyModifiers.None)).IsTrue();
        await Interface.UntilAsync(() => reading.IsReached);
        return reading;
    }

    /// <summary>Lets a read fail.</summary>
    /// <param name="view">Window content.</param>
    /// <param name="reading">What stops the read.</param>
    /// <returns>Completion after the failure was reported.</returns>
    private static async Task FailAsync(MainView view, RequestGate reading)
    {
        view.Shell.Work.Report(string.Empty);
        reading.Fail(new InputException(Failure));
        await Interface.ReportsAsync(view.Shell.Work, Failure);
        await Assert.That(view.Shell.Work.Latest.Value.IsError).IsTrue();
    }

    /// <summary>Finds a visible part of a page.</summary>
    /// <typeparam name="T">Type of the part.</typeparam>
    /// <param name="page">Page.</param>
    /// <returns>The part, or null.</returns>
    private static T? Shown<T>(Control page)
        where T : Control => page.FindDescendantOfType<T>() is { IsEffectivelyVisible: true } part ? part : null;

    /// <summary>Finds the text with the columns of the index.</summary>
    /// <param name="page">Page.</param>
    /// <returns>The text.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static SelectableTextBlock Columns(Control page) => Interface.Find<SelectableTextBlock>(page, static text => AutomationProperties.GetName(text) == "Columns: name");

    /// <summary>Finds the button that opens the table of the index.</summary>
    /// <param name="page">Page.</param>
    /// <returns>The button.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Button Button(Control page) => Interface.Find<Button>(page, static button => Interface.NameOf(button) == OpenTable);
}
