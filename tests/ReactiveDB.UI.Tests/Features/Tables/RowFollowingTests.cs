// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Features.Tables;
using ReactiveDB.UI.Tests.Data;
using ReactiveDB.UI.Tests.Views;
using ReactiveDB.UI.Views;
using static ReactiveDB.UI.Tests.Features.Tables.ShopRows;

namespace ReactiveDB.UI.Tests.Features.Tables;

/// <summary>Tests that the selection, the inputs and the lookup stay at the row that the user chose when other rows take its place.</summary>
[NotInParallel]
public sealed class RowFollowingTests
{
    /// <summary>Column with a list of two values.</summary>
    private const string Sold = "sold";

    /// <summary>A key reaches the row that the user chose, although a refresh gave it another place.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task KeysReachTheChosenRow() => RunAsync(static async (page, _) =>
    {
        page.Select(0, Name);
        await RefreshAsync(page, Earlier, Rows + 1);
        await Assert.That(page.Grid.Current).IsEqualTo((1, 1));
        page.Press(PhysicalKey.Delete, RawInputModifiers.Control);
        await page.SaveAsync();
        await Assert.That(await page.ReadAsync(Everything)).IsEqualTo("1New 3Hammer 5Nail");

        // The deleted row was the current one, and the row at its place was not chosen.
        await Assert.That(page.Grid.Current).IsNull();
        await Assert.That(page.Message).StartsWith("Saved 1 change");
    });

    /// <summary>A row that others deleted leaves nothing selected, and no key changes the row beside it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task DeletedRowSelectsNothing() => RunAsync(static async (page, _) =>
    {
        page.Select(0, Name);
        await TopLevel.GetTopLevel(page.View)!.Clipboard!.SetTextAsync("pasted");
        await RefreshAsync(page, Removal, Rows - 1);
        await Assert.That(page.Grid.Current).IsNull();
        await Assert.That(page.Message).IsEqualTo(RowFollower.Deleted);
        await page.SaysAsync(() => page.Press(PhysicalKey.Delete), ResultGrid.NothingSelected);
        await page.SaysAsync(() => page.Press(PhysicalKey.Delete, RawInputModifiers.Control), ResultGrid.NothingSelected);
        await page.SaysAsync(() => page.Press(PhysicalKey.V, RawInputModifiers.Control), ResultGrid.NothingSelected);
        await page.SaysAsync(() => page.Press(PhysicalKey.C, RawInputModifiers.Control), ResultGrid.NothingSelected);
        await page.SaysAsync(() => page.Press(PhysicalKey.F2), ResultGrid.NothingSelected);
        await page.SaysAsync(() => page.Press(PhysicalKey.F4), ResultGrid.NothingSelected);
        await page.SaysAsync(() => page.Type("x"), ResultGrid.NothingSelected);
        await Assert.That(page.Rows.HasChanges).IsFalse();
        page.Press(PhysicalKey.ArrowDown);
        await Assert.That(page.Grid.Current).IsEqualTo((0, 1));
        page.Press(PhysicalKey.Delete, RawInputModifiers.Control);
        await page.SaveAsync();
        await Assert.That(await page.ReadAsync(Everything)).IsEqualTo("5Nail");
    });

    /// <summary>Text that is typed in the form before and after a refresh ended belongs to one row.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task FormFollowsItsRow() => RunAsync(static async (page, session) =>
    {
        await OpenFormAsync(page, Name);
        page.Press(PhysicalKey.A, RawInputModifiers.Control);
        var reading = await StartRefreshAsync(page, session, Earlier);
        page.Type("Pe");
        reading.Open();
        await ShownAsync(page, Rows + 1);
        await Assert.That(page.Grid.Current).IsEqualTo((1, 1));
        page.Type("ar");
        page.Press(PhysicalKey.Tab);
        await page.SaveAsync();
        await Assert.That(await page.ReadAsync(Everything)).IsEqualTo("1New 2Pear 3Hammer 5Nail");
    });

    /// <summary>Text that was typed for a row is kept when somebody else deleted the row, and the form shows no other one.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task FormKeepsTextOfDeletedRow() => RunAsync(static async (page, session) =>
    {
        await OpenFormAsync(page, Name);
        page.Press(PhysicalKey.A, RawInputModifiers.Control);
        var reading = await StartRefreshAsync(page, session, Removal);
        page.Type("Pear");
        reading.Open();
        await ShownAsync(page, Rows - 1);
        await Assert.That(page.Message).IsEqualTo(RowFollower.Deleted + RowFollower.Kept);
        await Assert.That(page.Grid.Current).IsNull();
        await Assert.That(Interface.Focused(page.View)).IsSameReferenceAs(page.Grid);
        await page.SaysAsync(() => page.Type("x"), ResultGrid.NothingSelected);
        page.Press(PhysicalKey.S, RawInputModifiers.Control);
        await Assert.That((await page.DialogAsync()).IsVisible).IsTrue();
        page.Press(PhysicalKey.Escape);
        await page.ClosedAsync();
        await Assert.That(await page.ReadAsync(Everything)).IsEqualTo("3Hammer 5Nail");
    });

    /// <summary>An open cell keeps its text and its row, and the next cell is the one below it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task CellFollowsItsRow() => RunAsync(static async (page, session) =>
    {
        page.Select(0, Name);
        var reading = await StartRefreshAsync(page, session, Earlier);
        page.Type("Pe");
        reading.Open();
        await ShownAsync(page, Rows + 1);
        page.Type("ar");
        page.Press(PhysicalKey.Enter);
        await Assert.That(page.Grid.Current).IsEqualTo((1 + 1, 1));
        await page.SaveAsync();
        await Assert.That(await page.ReadAsync(Everything)).IsEqualTo("1New 2Pear 3Hammer 5Nail");
    });

    /// <summary>A calendar that is open in the form writes into its row after a refresh.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task CalendarFollowsItsRow() => RunAsync(static async (page, session) =>
    {
        await OpenFormAsync(page, Bought);
        var reading = await StartRefreshAsync(page, session, Earlier);
        page.Press(PhysicalKey.F4);
        await Interface.UntilAsync(() => page.Layout.Form.IsUsed);
        reading.Open();
        await ShownAsync(page, Rows + 1);
        await Assert.That(page.Layout.Form.IsUsed).IsTrue();
        page.Press(PhysicalKey.ArrowRight);
        page.Press(PhysicalKey.Enter);
        page.Press(PhysicalKey.Tab);
        await page.SaveAsync();
        await Assert.That(await page.ReadAsync("SELECT id FROM items WHERE bought = DATE '2026-03-11'")).IsEqualTo("2");
    });

    /// <summary>A list that is open in the form writes into its row after a refresh.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ListFollowsItsRow() => RunAsync(static async (page, session) =>
    {
        await OpenFormAsync(page, Sold);
        var reading = await StartRefreshAsync(page, session, Earlier);
        page.Press(PhysicalKey.F4);
        await Interface.UntilAsync(() => page.Layout.Form.IsUsed);
        reading.Open();
        await ShownAsync(page, Rows + 1);
        await Assert.That(page.Layout.Form.IsUsed).IsTrue();
        page.Press(PhysicalKey.Home);
        page.Press(PhysicalKey.Enter);
        page.Press(PhysicalKey.Tab);
        await page.SaveAsync();
        await Assert.That(await page.ReadAsync("SELECT id || CAST(sold AS VARCHAR) FROM items WHERE sold IS NOT NULL")).IsEqualTo("2true");
    });

    /// <summary>A calendar closes when somebody else deleted the row for which it was opened.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task CalendarClosesWithItsRow() => RunAsync(static async (page, session) =>
    {
        await OpenFormAsync(page, Bought);
        var reading = await StartRefreshAsync(page, session, Removal);
        page.Press(PhysicalKey.F4);
        await Interface.UntilAsync(() => page.Layout.Form.IsUsed);
        reading.Open();
        await ShownAsync(page, Rows - 1);
        await Assert.That(page.Layout.Form.IsUsed).IsFalse();
        await Assert.That(page.Message).IsEqualTo(RowFollower.Deleted);
        await Assert.That(Interface.Focused(page.View)).IsSameReferenceAs(page.Grid);
        page.Press(PhysicalKey.ArrowRight);
        page.Press(PhysicalKey.Enter);
        await Assert.That(page.Rows.HasChanges).IsFalse();
    });

    /// <summary>A row that is clicked while the rows of a condition load stays the current one when it meets the condition.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ClickedRowStaysWhileAConditionLoads() => RunAsync(static async (page, session) =>
    {
        page.Select(0, Name);
        var reading = session.Hold(nameof(session.OpenReader));
        page.Section.FilterByValue(FilterOperator.NotEqual);
        TablePage.ClickRow(page.Grid, 1);
        reading.Open();
        await ShownAsync(page, 1 + 1);
        await Assert.That(page.Grid.Current).IsEqualTo((0, 0));
        await Assert.That(page.Text(0, Name)).IsEqualTo("Hammer");
    });

    /// <summary>A row that is clicked while the rows of a condition load does not become another one when it does not meet the condition.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ClickedRowDoesNotBecomeAnotherOne() => RunAsync(static async (page, session) =>
    {
        page.Select(1, Name);
        var reading = session.Hold(nameof(session.OpenReader));
        page.Section.FilterByValue(FilterOperator.Equal);
        TablePage.ClickRow(page.Grid, 0);
        reading.Open();
        await ShownAsync(page, 1);
        await Assert.That(page.Grid.Current).IsNull();
        await Assert.That(page.Message).IsEqualTo(RowFollower.Unmet);
        page.Press(PhysicalKey.Delete, RawInputModifiers.Control);
        await Assert.That(page.Rows.HasChanges).IsFalse();
    });

    /// <summary>Without a click, the first of the new rows is the current one.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ConditionStartsAtItsFirstRow() => RunAsync(static async (page, session) =>
    {
        page.Select(1, Name);
        var reading = session.Hold(nameof(session.OpenReader));
        page.Section.FilterByValue(FilterOperator.Equal);
        reading.Open();
        await ShownAsync(page, 1);
        await Assert.That(page.Grid.Current).IsEqualTo((0, 1));
        page.Press(PhysicalKey.Delete, RawInputModifiers.Control);
        await page.SaveAsync();
        await Assert.That(await page.ReadAsync(Everything)).IsEqualTo("2Apple 5Nail");
    });

    /// <summary>Several rows stay selected together. When another row comes between them, only the current one stays.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task SeveralRowsAreFollowed() => RunAsync(static async (page, _) =>
    {
        page.Select(1, Name);
        page.Press(PhysicalKey.ArrowDown, RawInputModifiers.Shift);
        await RefreshAsync(page, Earlier, Rows + 1);
        await Assert.That(page.Grid.Range).IsEqualTo(new(1 + 1, 1, Rows, 1));
        await RefreshAsync(page, "INSERT INTO items VALUES (4, 'Between', 1, NULL, NULL)", Rows + 1 + 1);
        await Assert.That(page.Message).IsEqualTo(RowFollower.Reduced);
        page.Press(PhysicalKey.Delete, RawInputModifiers.Control);
        await page.SaveAsync();
        await Assert.That(await page.ReadAsync(Everything)).IsEqualTo("1New 2Apple 3Hammer 4Between");
    });

    /// <summary>A row whose key the user changes stays the current one after the change was saved.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ChangedKeyIsFollowed() => RunAsync(static async (page, _) =>
    {
        page.Select(0, Id);
        page.Type("9");
        page.Press(PhysicalKey.Enter);
        page.Press(PhysicalKey.ArrowUp);
        await page.SaveAsync();
        await Assert.That(await page.ReadAsync(Everything)).IsEqualTo("3Hammer 5Nail 9Apple");
        await Interface.UntilAsync(() => page.Text(Rows - 1, Name) == "Apple");
        await Assert.That(page.Grid.Current).IsEqualTo((Rows - 1, 0));
    });

    /// <summary>A new row stays the current one after it was saved, wherever its key places it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task SavedRowIsFollowed() => RunAsync(static async (page, _) =>
    {
        page.Press(PhysicalKey.Insert);
        page.Type("4");
        page.Press(PhysicalKey.Tab);
        page.Type("Saw");
        page.Press(PhysicalKey.Tab);
        await Assert.That(page.Grid.Current).IsEqualTo((Rows, 1 + 1));
        await page.SaveAsync();
        await Assert.That(await page.ReadAsync(Everything)).IsEqualTo("2Apple 3Hammer 4Saw 5Nail");
        await Assert.That(page.Grid.Current).IsEqualTo((1 + 1, 1 + 1));
    });

    /// <summary>The key of the clicked row is written, although the rows of the search arrive later.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task LookupTakesTheClickedRow() => RunAsync(static async (page, session) =>
    {
        var (dialog, grid) = await LookUpAsync(page);
        var reading = session.Hold(nameof(session.OpenReader));
        page.Type("tool");
        await Interface.UntilAsync(() => reading.IsReached);
        TablePage.ClickRow(grid, 1);
        Interface.Click(dialog, Choose);
        await page.ClosedAsync();
        await Assert.That(page.Text(0, Kind)).IsEqualTo("2");
        reading.Open();
    });

    /// <summary>A search does not start any more after a click on a row, which would lose it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task LookupTakesTheRowClickedAfterTyping() => RunAsync(static async (page, session) =>
    {
        var (dialog, grid) = await LookUpAsync(page);

        // On a slow computer, the search can start before the click. The clicked row is also taken while the rows of the search are on their way.
        var reading = session.Hold(nameof(session.OpenReader));
        page.Type("fruit");
        TablePage.ClickRow(grid, 1);
        Interface.Click(dialog, Choose);
        await page.ClosedAsync();
        await Assert.That(page.Text(0, Kind)).IsEqualTo("2");
        reading.Open();
    });

    /// <summary>The arrow keys stay at their row when they follow the typed text faster than its search.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task LookupKeepsTheRowOfTheArrowKeys() => RunAsync(static async (page, session) =>
    {
        var (dialog, grid) = await LookUpAsync(page);
        var reading = session.Hold(nameof(session.OpenReader));
        page.Type("tool");
        page.Press(PhysicalKey.ArrowDown);
        await Assert.That(grid.IsFocused).IsTrue();
        page.Press(PhysicalKey.ArrowDown);
        page.Press(PhysicalKey.ArrowDown);
        await Interface.UntilAsync(() => reading.IsReached);
        reading.Open();
        await Interface.UntilAsync(() => grid.Source?.Count == 1 + 1);
        await Interface.UntilAsync(() => grid.Current is { Row: 1 });
        Interface.Click(dialog, Choose);
        await page.ClosedAsync();
        await Assert.That(page.Text(0, Kind)).IsEqualTo("3");
    });

    /// <summary>A row that was clicked, but is not among the rows of the search, is not replaced by the one at its place.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task LookupForgetsAMissingRow() => RunAsync(static async (page, session) =>
    {
        var (dialog, grid) = await LookUpAsync(page);
        var reading = session.Hold(nameof(session.OpenReader));
        page.Type("tool");
        await Interface.UntilAsync(() => reading.IsReached);
        TablePage.ClickRow(grid, 0);
        reading.Open();
        await Interface.UntilAsync(() => grid.Source?.Count == 1 + 1);
        await Interface.UntilAsync(() => grid.Current is null);
        await Assert.That(page.Message).IsEqualTo(RowFollower.Unmet);
        Interface.Click(dialog, Choose);
        await Interface.UntilAsync(() => Interface.Find<TextBlock>(dialog, static text => text.Text == ResultGrid.NothingSelected).IsVisible);
        page.Press(PhysicalKey.Escape);
        await page.ClosedAsync();
        await Assert.That(page.Rows.HasChanges).IsFalse();
    });

    /// <summary>Rows that were stored are recognized, also when nobody looked at them before the save was over.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task UnseenSaveIsFollowed() => RunAsync(static async (page, _) =>
    {
        var message = string.Empty;
        page.Press(PhysicalKey.Insert);
        page.Type("4");
        page.Press(PhysicalKey.Tab);
        page.Type("Saw");
        page.Press(PhysicalKey.Tab);
        using var added = Another(Rows);
        using var deleted = Another(0);
        page.Select(0, Name);
        page.Press(PhysicalKey.Delete, RawInputModifiers.Control);
        var (first, second) = (Watch(added), Watch(deleted));
        await page.SaveAsync();
        await Assert.That(await page.ReadAsync(Everything)).IsEqualTo("3Hammer 4Saw 5Nail");
        first.Follow(page.Rows, false);
        second.Follow(page.Rows, false);
        await Assert.That(added.Current).IsEqualTo((1, 1));
        await Assert.That(deleted.Current).IsNull();

        // The save has a message of its own.
        await Assert.That(message).IsEmpty();

        ResultGrid Another(int row)
        {
            var grid = ResultGrid.Create();
            grid.Show(page.Rows.Rows);
            grid.Select(row, 1);
            return grid;
        }

        RowFollower Watch(ResultGrid grid)
        {
            var follower = new RowFollower(grid, static (_, _) => { }, static () => { }, text => message = text);
            follower.Follow(page.Rows, false);
            return follower;
        }
    });

    /// <summary>A row far away is not searched in the whole table. Nothing is selected when another one is at its place and it is not among the loaded rows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task DistantRowSelectsNothing() => RunAsync(static async (page, _) =>
    {
        const int total = 100_000;
        const int distant = 50_000;
        const int deleted = 20_000;
        const int few = 3;
        await RefreshAsync(page, $"INSERT INTO items (id, name, kind_id) SELECT g.value, 'More', 1 FROM generate_series({Rows * Rows}, {total}) AS g(value)", total - (Rows * Rows) + 1 + Rows);
        page.Select(distant, Name);
        await Interface.UntilAsync(() => page.Text(distant, Name) == "More");
        var id = page.Text(distant, Id);
        await RefreshAsync(page, $"DELETE FROM items WHERE id < {few}", total - (Rows * Rows) + Rows);
        await Assert.That(page.Grid.Current).IsEqualTo((distant - 1, 1));
        await Assert.That(page.Text(distant - 1, Id)).IsEqualTo(id);
        await RefreshAsync(page, $"DELETE FROM items WHERE id < {deleted}", total - deleted + 1);
        await Assert.That(page.Grid.Current).IsNull();
        await Assert.That(page.Message).IsEqualTo(RowFollower.Missing);
        await Assert.That(page.Rows.Pages.Pages).IsLessThanOrEqualTo(Rows + 1);
    });

    /// <summary>The rows of a table without a key cannot be told apart, so the place stays.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task PlaceStaysWithoutAKey() => TablePage.RunAsync("CREATE TABLE items (name VARCHAR); INSERT INTO items VALUES ('Apple'), ('Hammer');", Table, static async page =>
    {
        page.Select(1, Name);
        await RefreshAsync(page, "INSERT INTO items VALUES ('Nail')", Rows);
        await Assert.That(page.Grid.Current).IsEqualTo((1, 0));
    });

    /// <summary>The notice about changed rows does not move the rows below the pointer, also when the current one is the last that is visible.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task NoticeDoesNotMoveTheRows() => RunAsync(static async (page, session) =>
    {
        const int many = 200;
        await RefreshAsync(page, $"INSERT INTO items (id, name, kind_id) SELECT g.value, 'More', 1 FROM generate_series({Rows * Rows}, {many}) AS g(value)", many - (Rows * Rows) + 1 + Rows);
        page.Select(many / Rows, Name);
        var window = TopLevel.GetTopLevel(page.Grid)!;
        var (before, offset, height) = (page.Grid.TranslatePoint(default, window), page.Grid.Offset, page.Grid.Bounds.Height);
        await Assert.That(offset.Y).IsGreaterThan(0);
        _ = await session.ExecuteAsync(Earlier, CancellationToken.None);
        await Interface.UntilAsync(() => page.Layout.Notice is { IsVisible: true, Bounds.Height: > 0 });
        await Interface.UntilAsync(() => page.Grid.Bounds.Height < height);
        await Assert.That(page.Grid.TranslatePoint(default, window)).IsEqualTo(before);
        await Assert.That(page.Grid.Offset).IsEqualTo(offset);
        await Assert.That(page.Problems()).IsEmpty();
    });

    /// <summary>A value that arrives after the keyboard is replaced by the typed text, as if it had been there before.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task LateValueIsReplacedByTypedText() => Interface.RunAsync(static async view =>
    {
        const int distant = 700;
        const int total = 1000;
        const string typed = "typed";
        var reading = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var session = new SlowSession(total) { Editor = new PlainEditor() };
        var page = await TablePage.OpenAsync(view, session, new(CatalogKind.Table, SlowSession.Table, null));
        await page.CountedAsync(total);
        session.Wait = reading.Task;
        page.Select(distant, Name);
        page.Press(PhysicalKey.Enter, RawInputModifiers.Alt);
        await page.SaysAsync(() => page.Type("x"), "This row is still loading. Try again in a moment.");
        page.Press(PhysicalKey.A, RawInputModifiers.Control);
        reading.SetResult();
        await Interface.UntilAsync(() => Interface.Focused(page.View) is TextBox { Text.Length: > 0 });
        page.Type(typed);
        page.Press(PhysicalKey.Tab);
        await Assert.That(page.Text(distant, Name)).IsEqualTo(typed);
    });
}
