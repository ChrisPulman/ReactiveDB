// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Input;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.Data.Results;
using ReactiveDB.UI.Features.Tables;
using ReactiveDB.UI.Tests.Views;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Tests.Features.Tables;

/// <summary>Tests the rows of a server. It answers every read with its present rows, so that a page that left the memory can have other rows when it is read again.</summary>
[NotInParallel]
public sealed class RowReloadTests
{
    /// <summary>Number of rows.</summary>
    private const int Total = 10_000;

    /// <summary>Column of the key.</summary>
    private const string Key = "id";

    /// <summary>Row on the first page.</summary>
    private const int Early = 5;

    /// <summary>Row so far away that the first page leaves the memory on the way to it.</summary>
    private const int Late = (PageSet.MaximumPages + 2) * PageSet.PageRows;

    /// <summary>A row whose page left the memory is compared before it is deleted, because others can have moved it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ReloadedRowIsComparedBeforeAChange() => RunAsync(static async (page, session, editor) =>
    {
        page.Select(Early, "name");
        await LeaveAsync(page.Grid);
        session.First++;
        await RefusesAsync(page, session);
        await Interface.UntilAsync(() => page.Grid.Current is { Row: Early - 1 });
        page.Press(PhysicalKey.Delete, RawInputModifiers.Control);
        await Assert.That(page.Rows.HasChanges).IsTrue();
        await page.SaveAsync();
        await Assert.That(editor.Stored.Count).IsEqualTo(1);
        await Assert.That(editor.Stored[0].Original![0]).IsEqualTo(Early);
    });

    /// <summary>Many selected rows are only changed when they still begin with the row that the user chose first.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ReloadedSelectionIsComparedBeforeAChange() => RunAsync(static async (page, session, _) =>
    {
        page.Select(Early, "name");
        await LeaveAsync(page.Grid);
        page.Grid.Follow(Early, Late);
        session.First++;
        await RefusesAsync(page, session);
        await Interface.UntilAsync(() => page.Message == RowFollower.Reduced);
        await Assert.That(page.Grid.Range).IsEqualTo(new(Late, 1, Late, 1));
    });

    /// <summary>The row that was chosen for a reference is taken, and not the one that is at its place when it is read again.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task LookupTakesTheChosenRow() => RunAsync(static async (page, session, _) =>
    {
        var target = new CatalogItem(CatalogKind.Table, SlowSession.Table);
        var choosing = LookupDialog.ShowAsync(page.Shell, session, new(null, [Key], target, [Key]), string.Empty);
        var dialog = await page.DialogAsync();
        var grid = Interface.Find<ResultGrid>(dialog);
        await Interface.UntilAsync(() => grid.Source?.Count == Total && grid.Bounds.Height > 0);
        TablePage.ClickRow(grid, Early);
        await LeaveAsync(grid);
        session.First++;
        var reading = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        session.Wait = reading.Task;
        Interface.Click(dialog, ShopRows.Choose);
        reading.SetResult();
        await Interface.UntilAsync(() => grid.Current is { Row: Early - 1 });
        await Interface.UntilAsync(() => Interface.Find<SelectableTextBlock>(dialog).Text == EditBuffer.Loading);
        await Assert.That(choosing.IsCompleted).IsFalse();
        Interface.Click(dialog, ShopRows.Choose);
        var chosen = await choosing;
        await Assert.That(chosen!.Count).IsEqualTo(1);
        await Assert.That(chosen[0]).IsEqualTo(Early);
    });

    /// <summary>Runs a check with the rows of a server.</summary>
    /// <param name="check">Check.</param>
    /// <returns>Completion of the check.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Task RunAsync(Func<TablePage, SlowSession, PlainEditor, Task> check) => Interface.RunAsync(async view =>
    {
        var editor = new PlainEditor();
        var session = new SlowSession(Total) { Editor = editor };
        var page = await TablePage.OpenAsync(view, session, new(CatalogKind.Table, SlowSession.Table, null));
        await page.CountedAsync(Total);
        await check(page, session, editor);
    });

    /// <summary>Checks that nothing is deleted before the first page was read again.</summary>
    /// <param name="page">Page.</param>
    /// <param name="session">Source.</param>
    /// <returns>Completion of the check, after which the page is read.</returns>
    private static async Task RefusesAsync(TablePage page, SlowSession session)
    {
        var reading = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        session.Wait = reading.Task;
        await page.SaysAsync(() => page.Press(PhysicalKey.Delete, RawInputModifiers.Control), EditBuffer.Loading);
        await Assert.That(page.Rows.HasChanges).IsFalse();
        reading.SetResult();
    }

    /// <summary>Scrolls page by page until the first one is not in memory any more.</summary>
    /// <param name="grid">Rows.</param>
    /// <returns>Completion when the last rows are displayed.</returns>
    private static async Task LeaveAsync(ResultGrid grid)
    {
        for (var row = PageSet.PageRows; row <= Late; row += PageSet.PageRows)
        {
            grid.Offset = new(0, row * grid.RowHeight);
            Interface.Draw();
            await Interface.UntilAsync(() => grid.Source!.Loaded(row) is not null);
        }

        await Assert.That(grid.Source!.Loaded(Early)).IsNull();
    }
}
