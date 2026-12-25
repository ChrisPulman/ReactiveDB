// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Input;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Features.Guides;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Tests.Data;
using ReactiveDB.UI.Tests.Views;

namespace ReactiveDB.UI.Tests.Features.Guides;

/// <summary>Performs tasks with the mouse and the keyboard.</summary>
public sealed class TaskPageTests
{
    /// <summary>Table of the sample shop.</summary>
    private const string Customers = "customers";

    /// <summary>Title of the field with the table.</summary>
    private const string Table = "Table";

    /// <summary>A task is found by another word for it, opened with Enter and changed with the keyboard.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task FindsAndPerformsATask() => Interface.RunAsync(static async view =>
    {
        var session = await GuidePages.OpenSampleAsync(view);
        var page = await GuidePages.OpenTaskAsync(view, "cumulative");
        await Assert.That(page.Title.Value.Text).IsEqualTo("Running total");
        await Assert.That(Interface.Focused(view)).IsTypeOf<ComboBox>();
        await GuidePages.ChooseAsync(view, Table, "orders");
        await GuidePages.ChooseAsync(view, "Numbers in", "id");
        await GuidePages.ChooseAsync(view, "In the order of", "id");
        await Interface.UntilAsync(() => page.Answer.Sql.Contains("sum(id)", StringComparison.Ordinal));
        const string sql = "SELECT *, sum(id) OVER (ORDER BY id) AS total FROM orders ORDER BY id LIMIT 100";
        await Assert.That(await GuidePages.ReadAsync(page.Answer)).IsEqualTo(await SessionReader.TextAsync(session, sql));
    });

    /// <summary>The list explains that nothing matches, Escape shows everything again, and an opened list starts a new search.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task SearchesAgain() => Interface.RunAsync(static async view =>
    {
        const string nothing = "Nothing matches.";
        _ = await GuidePages.OpenSampleAsync(view);
        await view.Shell.Commands.RunAsync(GuidePages.Tasks);
        var page = view.Shell.Pages.Current!;
        await Assert.That(GuidePages.Texts(page.View)).DoesNotContain(nothing);
        Interface.Type(view, "zebra");
        await Assert.That(GuidePages.Texts(page.View)).Contains(nothing);
        Interface.Press(view, PhysicalKey.Escape);
        await Assert.That(GuidePages.Texts(page.View)).DoesNotContain(nothing);
        await Assert.That((await GuidePages.OpenTaskAsync(view, "cumulative")).Title.Value.Text).IsEqualTo("Running total");
        await Assert.That((await GuidePages.OpenTaskAsync(view, "median")).Title.Value.Text).IsEqualTo("Typical values and spread");
        await view.Shell.Commands.RunAsync("find-value");
        await Assert.That(view.Shell.Pages.Current!.Title.Value.Text).IsEqualTo("Find a value anywhere");
    });

    /// <summary>The query of a task continues in an editor and can be stored as a view.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ContinuesInAnEditorAndAsAView() => Interface.RunAsync(static async view =>
    {
        const string name = "order_statistics";
        var session = await GuidePages.OpenSampleAsync(view);
        var page = await GuidePages.OpenTaskAsync(view, "median");
        await GuidePages.AnsweredAsync(page.Answer);
        Interface.Click(view, "Save as view");
        GuidePages.Enter(view, "Name of the view", name);
        await GuidePages.AcceptAsync(view, "Create view");
        await Assert.That(await SessionReader.TextAsync(session, $"SELECT * FROM {name}")).IsEqualTo(await GuidePages.ReadAsync(page.Answer));
        Interface.Click(view, "Open in editor");
        await Assert.That(view.Shell.Pages.Current).IsNotSameReferenceAs(page);
        await Assert.That(view.Shell.Pages.Current!.Title.Value.Text).Contains("Typical values");
    });

    /// <summary>A change shows the affected rows, asks, is made once and can be undone.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ChangesRowsAndUndoes() => Interface.RunAsync(static async view =>
    {
        const string count = "SELECT count(*) FROM customers WHERE country = 'Lusitania'";
        var session = await GuidePages.OpenSampleAsync(view);
        var before = await SessionReader.TextAsync(session, "SELECT count(*) FROM customers WHERE country = 'Portugal'");
        var page = await GuidePages.OpenTaskAsync(view, "find and replace");
        await GuidePages.ChooseAsync(view, Table, Customers);
        await GuidePages.ChooseAsync(view, "In", "country");
        GuidePages.Enter(view, "Find", "Portugal");
        GuidePages.Enter(view, "Replace by", "Lusitania");
        var action = $"Change {before} rows";
        await Interface.UntilAsync(() => page.Script is not null && GuidePages.HasButton(view, $"{action}…"));
        await Assert.That(await GuidePages.ReadAsync(page.Answer)).Contains("Portugal|Lusitania");
        Interface.Click(view, $"{action}…");
        await Interface.UntilAsync(() => view.Shell.Dialogs.IsOpen);
        await Assert.That(await SessionReader.TextAsync(session, count)).IsEqualTo("0");
        await GuidePages.AcceptAsync(view, action);
        await Interface.UntilAsync(() => GuidePages.HasButton(view, "Undo"));
        await Assert.That(await SessionReader.TextAsync(session, count)).IsEqualTo(before);
        Interface.Click(view, "Undo");
        await Interface.UntilAsync(() => !GuidePages.HasButton(view, "Undo"));
        await Interface.ReportsAsync(view.Shell.Work, $"{before} rows restored");
        await Assert.That(await SessionReader.TextAsync(session, count)).IsEqualTo("0");
        await Interface.UntilAsync(() => GuidePages.HasButton(view, $"{action}…"));
    });

    /// <summary>The best rows are those with the largest amount, not those with the largest key.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task BestRowsHaveTheLargestAmount() => Interface.RunAsync(static async view =>
    {
        _ = await GuidePages.OpenSampleAsync(view);
        var page = await GuidePages.OpenTaskAsync(view, "best rows");
        await Interface.UntilAsync(() => page.Script is not null);
        await Assert.That(page.Script!.Meaning).Contains("latest placed");
        await GuidePages.ChooseAsync(view, Table, "products");
        await Interface.UntilAsync(() => page.Script?.Meaning.Contains("products", StringComparison.Ordinal) is true);
        await Assert.That(page.Script!.Meaning).Contains("latest price for each category");
    });

    /// <summary>The list starts with a table when it is opened from the table.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task StartsWithATable() => Interface.RunAsync(static async view =>
    {
        var session = await GuidePages.OpenSampleAsync(view);
        await view.Shell.Commands.RunAsync(GuidePages.Tasks, new(view.Shell, session, new(CatalogKind.Table, Customers, "main")));
        Interface.Type(view, "best rows");
        Interface.Press(view, PhysicalKey.Enter);
        var page = (TaskPage)view.Shell.Pages.Current!;
        await page.Ready;
        await Interface.UntilAsync(() => page.Script is not null);
        await Assert.That(page.Script!.Sql).Contains(Customers);
    });

    /// <summary>The list and a task fit into every window and both themes.</summary>
    /// <param name="width">Window width.</param>
    /// <param name="height">Window height.</param>
    /// <param name="theme">Theme.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(GuideWindows), nameof(GuideWindows.All))]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task FitsEveryWindow(int width, int height, string theme) => Interface.RunAsync(
        settings => settings with { Theme = Enum.Parse<ThemeChoice>(theme) },
        async (_, view) =>
        {
            await GuidePages.OpenSampleAsync(view);
            Interface.Resize(view, width, height);
            await view.Shell.Commands.RunAsync(GuidePages.Tasks);
            await GuidePages.CheckLayoutAsync(view.Shell.Pages.Current!.View, "list");
            var page = await GuidePages.OpenTaskAsync(view, "pivot");
            await GuidePages.AnsweredAsync(page.Answer);
            await GuidePages.CheckLayoutAsync(page.View, "choices");
            Interface.Press(view, PhysicalKey.F5);
            await GuidePages.AnsweredAsync(page.Answer);
            await GuidePages.CheckLayoutAsync(page.View, "answer");
        });
}
