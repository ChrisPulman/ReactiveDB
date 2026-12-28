// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using Avalonia.Controls;
using Avalonia.Input;
using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.Features.Tables;
using ReactiveDB.UI.Tests.Views;
using ReactiveDB.UI.Views;
using static ReactiveDB.UI.Tests.Features.Tables.ShopRows;

namespace ReactiveDB.UI.Tests.Features.Tables;

/// <summary>Tests that no other row takes the place of the chosen one when its own changes, a search or a save move the rows.</summary>
[NotInParallel]
public sealed class RowIdentityTests
{
    /// <summary>Text that every name contains.</summary>
    private const string Common = "a";

    /// <summary>Corrected value.</summary>
    private const string Date = "2026-05-01";

    /// <summary>Finds the rows with the corrected value.</summary>
    private const string Corrected = $"SELECT id FROM items WHERE bought = DATE '{Date}'";

    /// <summary>Adds a column.</summary>
    private const string OtherStructure = $"ALTER TABLE items ADD COLUMN {Note} VARCHAR";

    /// <summary>The added column.</summary>
    private const string Note = "note";

    /// <summary>Name of the rows that were added for a large table.</summary>
    private const string More = "More";

    /// <summary>Largest key of a large table.</summary>
    private const int Total = 100_000;

    /// <summary>Row whose page is only read when somebody looks at it.</summary>
    private const int Distant = 50_010;

    /// <summary>Width in which the form covers the rows.</summary>
    private const double SmallWidth = 640;

    /// <summary>Height of the same window.</summary>
    private const double SmallHeight = 480;

    /// <summary>A value that cannot be saved is corrected in its row, also after others moved the row.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task MistakeIsCorrectedInItsRow() => RunAsync(static async (page, _) =>
    {
        page.Select(0, Bought);
        page.Type("x");
        page.Press(PhysicalKey.Enter);
        await RefreshAsync(page, Earlier, Rows + 1);
        page.Select(Rows, Name);
        page.Press(PhysicalKey.S, RawInputModifiers.Control);
        await Assert.That(page.Grid.Current).IsEqualTo((1, page.Rows.IndexOf(Bought)));
        page.Type(Date);
        page.Press(PhysicalKey.Enter);
        await page.SaveAsync();
        await Assert.That(await page.ReadAsync(Corrected)).IsEqualTo("2");
    });

    /// <summary>A change that the source refuses is shown in its row, also after others moved the row.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RefusedChangeIsShownInItsRow() => RunAsync(static async (page, _) =>
    {
        page.Select(0, Kind);
        page.Type("99");
        page.Press(PhysicalKey.Enter);
        await RefreshAsync(page, Earlier, Rows + 1);
        page.Select(Rows, Name);
        await page.SaveAsync();
        await Assert.That(page.Rows.HasChanges).IsTrue();
        await Assert.That(page.Grid.Current!.Value.Row).IsEqualTo(1);
    });

    /// <summary>A row that is clicked just after a search text was typed stays the current one when it contains the text.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task SearchKeepsTheClickedRow() => RunAsync(static async (page, _) =>
    {
        page.Section.FocusFind();
        page.Type(Common);
        TablePage.ClickRow(page.Grid, 1);
        await Interface.UntilAsync(() => page.Section.Arrangement.Find == Common);
        await Interface.UntilAsync(() => !page.Rows.Pages.IsReplacing);
        await page.SettleAsync();
        await Assert.That(page.Grid.Current).IsEqualTo((1, 0));
        page.Press(PhysicalKey.Delete, RawInputModifiers.Control);
        await page.SaveAsync();
        await Assert.That(await page.ReadAsync(Everything)).IsEqualTo("2Apple 5Nail");
    });

    /// <summary>When the clicked row does not contain the text, nothing is selected and the rows begin at the top, because their middle means nothing to the user.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task SearchWithoutTheClickedRowBeginsAtTheTop() => RunAsync(static async (page, session) =>
    {
        const int many = 500;
        const int other = 250;
        const int row = other - (Rows * Rows) + Rows;
        await RefreshAsync(
            page,
            $"INSERT INTO items (id, name, kind_id) SELECT g.value, CASE g.value WHEN {other} THEN 'Saw' ELSE '{More}' END, 1 FROM generate_series({Rows * Rows}, {many}) AS g(value)",
            many - (Rows * Rows) + 1 + Rows);
        page.Select(row, Name);
        await Interface.UntilAsync(() => page.Text(row, Name) == "Saw");
        var reading = session.Hold(nameof(session.OpenReader));

        // The search cannot start between these two lines, however slow the computer is.
        page.Layout.Find.Text = "o";
        Interface.Focus(page.Grid);
        await Interface.UntilAsync(() => page.Section.Arrangement.Find == "o");
        await Assert.That(page.Grid.Current!.Value.Row).IsEqualTo(row);
        await Assert.That(page.Grid.Offset.Y).IsGreaterThan(0);
        reading.Open();
        await Interface.UntilAsync(() => page.Grid.Current is null);
        await Assert.That(page.Message).IsEqualTo(RowFollower.Unmet);
        await Assert.That(page.Grid.Offset.Y).IsEqualTo(0);
        await Interface.UntilAsync(() => page.Rows.Pages.Count == many - (Rows * Rows));
        await Assert.That(page.Grid.Offset.Y).IsEqualTo(0);
    });

    /// <summary>Text that is typed in the form just after a search text belongs to one row, although the search starts meanwhile.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task FormKeepsItsRowWhileASearchStarts() => RunAsync(static async (page, session) =>
    {
        page.Select(1, Name);
        page.Press(PhysicalKey.Enter, RawInputModifiers.Alt);
        await Interface.UntilAsync(() => page.Layout.Form is { IsVisible: true, IsKeyboardFocusWithin: true });
        await Assert.That(page.Layout.ShowsOnlyForm).IsFalse();
        var field = Interface.Focused(page.View)!;
        var reading = session.Hold(nameof(session.OpenReader));

        // The search cannot start between these two lines, however slow the computer is.
        page.Layout.Find.Text = Common;
        Interface.Focus(field);
        page.Press(PhysicalKey.A, RawInputModifiers.Control);
        page.Type("Ma");
        await Interface.UntilAsync(() => page.Section.Arrangement.Find == Common);
        page.Type("ll");
        reading.Open();
        await Interface.UntilAsync(() => !page.Rows.Pages.IsReplacing);
        await page.SettleAsync();
        page.Type("et");
        page.Press(PhysicalKey.Tab);
        await page.SaveAsync();
        await Assert.That(await page.ReadAsync(Everything)).IsEqualTo("2Apple 3Mallet 5Nail");
    });

    /// <summary>A new row that was taken away does not leave its place to the next new one.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task NextNewRowIsNotChosen() => RunAsync(static async (page, _) =>
    {
        page.Press(PhysicalKey.Insert);
        page.Type("7");
        page.Press(PhysicalKey.Tab);
        page.Press(PhysicalKey.Insert);
        page.Type("8");
        page.Press(PhysicalKey.Tab);
        await Assert.That(page.Rows.Rows.Count).IsEqualTo(Rows + 1 + 1);
        page.Select(Rows, Name);
        page.Press(PhysicalKey.Delete, RawInputModifiers.Control);
        await page.SettleAsync();
        page.Press(PhysicalKey.Delete, RawInputModifiers.Control);
        await page.SettleAsync();
        await Assert.That(page.Rows.Rows.Count).IsEqualTo(Rows + 1);
        await Assert.That(page.Text(Rows, Id)).IsEqualTo("8");
        await Assert.That(page.Grid.Current).IsNull();
    });

    /// <summary>A stored row is not chosen instead of a new one that the user took back.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task UndoneRowSelectsNothing() => RunAsync(static async (page, _) =>
    {
        page.Press(PhysicalKey.Insert);
        page.Press(PhysicalKey.Z, RawInputModifiers.Control);
        await page.SettleAsync();
        await Assert.That(page.Rows.Rows.Count).IsEqualTo(Rows);
        page.Press(PhysicalKey.Delete, RawInputModifiers.Control);
        await page.SettleAsync();
        await Assert.That(page.Rows.HasChanges).IsFalse();
        await Assert.That(page.Grid.Current).IsNull();
    });

    /// <summary>A change that was given up in favor of the current values does not lead to the row with the key that it would have received.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task DroppedKeyIsNotFollowed() => RunAsync(static async (page, session) =>
    {
        page.Select(1, Id);
        page.Type("9");
        page.Press(PhysicalKey.Tab);
        _ = await session.ExecuteAsync("UPDATE items SET name = 'Mallet' WHERE id = 3", CancellationToken.None);
        _ = await session.ExecuteAsync("INSERT INTO items VALUES (9, 'Saw', 1, NULL, NULL)", CancellationToken.None);
        page.Press(PhysicalKey.S, RawInputModifiers.Control);
        var dialog = await page.DialogAsync();
        Interface.Click(dialog, "Continue saving");
        await Interface.UntilAsync(() => page.Section.Saver is { IsSaving: false });
        await ShownAsync(page, Rows + 1);
        await Assert.That(page.Text(1, Name)).IsEqualTo("Mallet");
        await Assert.That(page.Grid.Current).IsEqualTo((1, 1));
    });

    /// <summary>After the structure of the table changed, the row and the column with which the user worked are still the current ones.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task OtherStructureKeepsTheRow() => RunAsync(static async (page, session) =>
    {
        page.Select(1, Name);
        _ = await session.ExecuteAsync($"{OtherStructure}; {Earlier.Replace("NULL)", "NULL, NULL)", StringComparison.Ordinal)}", CancellationToken.None);
        page.Press(PhysicalKey.F5);
        await Interface.UntilAsync(() => page.Rows.IndexOf(Note) >= 0);
        await ShownAsync(page, Rows + 1);
        await Assert.That(page.Grid.Current).IsEqualTo((1 + 1, page.Rows.IndexOf(Name)));
        page.Press(PhysicalKey.Delete, RawInputModifiers.Control);
        await page.SaveAsync();
        await Assert.That(await page.ReadAsync(Everything)).IsEqualTo("1New 2Apple 5Nail");
    });

    /// <summary>When the row with which the user worked is gone after the structure of the table changed, no other row is chosen instead.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task OtherStructureSelectsNoOtherRow() => RunAsync(static async (page, session) =>
    {
        page.Select(1, Name);
        _ = await session.ExecuteAsync($"{OtherStructure}; DELETE FROM items WHERE id = 3", CancellationToken.None);
        page.Press(PhysicalKey.F5);
        await Interface.UntilAsync(() => page.Rows.IndexOf(Note) >= 0);
        await ShownAsync(page, Rows - 1);
        await Assert.That(page.Message).IsEqualTo("The structure of this table changed, so nothing is selected.");
        page.Press(PhysicalKey.Delete, RawInputModifiers.Control);
        await Assert.That(page.Rows.HasChanges).IsFalse();
        await Assert.That(page.Grid.Current).IsNull();
    });

    /// <summary>When the column with which the user worked has another name after the structure of the table changed, no other column receives the typed text.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task OtherStructureSelectsNoOtherColumn() => RunAsync(static async (page, session) =>
    {
        page.Select(1, Name);
        _ = await session.ExecuteAsync("ALTER TABLE items RENAME COLUMN name TO title", CancellationToken.None);
        page.Press(PhysicalKey.F5);
        await Interface.UntilAsync(() => page.Rows.IndexOf(Name) < 0);
        await ShownAsync(page, Rows);
        await Assert.That(page.Grid.Current).IsNull();
        await Assert.That(page.Message).IsEqualTo("The structure of this table changed, so nothing is selected.");
        page.Type("9");
        page.Press(PhysicalKey.Enter);
        await Assert.That(page.Rows.HasChanges).IsFalse();
    });

    /// <summary>A row that the user chooses while the table is opened with another structure stays the current one, also when another order was chosen before.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task OtherStructureKeepsTheRowOfAnotherOrder() => RunAsync(static async (page, session) =>
    {
        var reading = await StartRefreshAsync(page, session, OtherStructure);
        page.Section.Sort(page.Rows.IndexOf(Id), true, false);
        page.Select(1, Name);
        reading.Open();
        await Interface.UntilAsync(() => page.Rows.IndexOf(Note) >= 0);
        await ShownAsync(page, Rows);
        await Assert.That(page.Texts(Id)).IsEqualTo("5 3 2");
        await Assert.That(page.Grid.Current).IsEqualTo((1, page.Rows.IndexOf(Name)));
        await Assert.That(page.Text(1, Name)).IsEqualTo("Hammer");
    });

    /// <summary>A search that a click has stopped does not start when the keyboard comes back to the rows, because it would take the clicked row away.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task LookupKeepsTheClickedRowWhenTheKeyboardReturns() => RunAsync(static async (page, session) =>
    {
        var (dialog, grid) = await LookUpAsync(page);

        // On a slow computer, the search can start before the click. The clicked row is also taken while the rows of the search are on their way.
        var reading = session.Hold(nameof(session.OpenReader));
        page.Type("fruit");
        TablePage.ClickRow(grid, 1);
        page.Press(PhysicalKey.Tab, RawInputModifiers.Shift);
        await Assert.That(Interface.Focused(page.View)).IsTypeOf<TextBox>();
        page.Press(PhysicalKey.Tab);
        await Assert.That(grid.IsFocused).IsTrue();
        Interface.Click(dialog, Choose);
        await page.ClosedAsync();
        await Assert.That(page.Text(0, Kind)).IsEqualTo("2");
        reading.Open();
    });

    /// <summary>When others delete the first of several selected rows, only the current one stays selected.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task SelectionLosesItsFirstRow() => RunAsync(static async (page, _) =>
    {
        page.Select(0, Name);
        page.Press(PhysicalKey.ArrowDown, RawInputModifiers.Shift);
        await RefreshAsync(page, Removal, Rows - 1);
        await Assert.That(page.Grid.Range).IsEqualTo(new(0, 1, 0, 1));
        await Assert.That(page.Message).IsEqualTo(RowFollower.Reduced);
        await Assert.That(page.Text(0, Name)).IsEqualTo("Hammer");
    });

    /// <summary>A row whose place left the memory is not looked for in the table. Nothing changes it before it was recognized, also when a few others moved it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task DistantRowIsComparedBeforeAChange() => RunAsync(static async (page, session) =>
    {
        await FillAsync(page);
        page.Select(Distant, Name);
        await Interface.UntilAsync(() => page.Text(Distant, Name) == More);
        var id = page.Text(Distant, Id);
        await LeaveAsync(page);
        await RefreshAsync(page, Removal, page.Rows.Pages.Count - 1);
        await Assert.That(page.Rows.Pages.Loaded(Distant)).IsNull();
        var reading = session.Hold(nameof(session.OpenReader));
        await page.SaysAsync(() => page.Press(PhysicalKey.C, RawInputModifiers.Control), EditBuffer.Loading);
        await page.SaysAsync(() => page.Press(PhysicalKey.Delete, RawInputModifiers.Control), EditBuffer.Loading);
        await Assert.That(page.Rows.HasChanges).IsFalse();
        reading.Open();
        await Interface.UntilAsync(() => page.Grid.Current is { Row: Distant - 1 });
        await Assert.That(page.Text(Distant - 1, Id)).IsEqualTo(id);
        page.Press(PhysicalKey.Delete, RawInputModifiers.Control);
        await page.SaveAsync();
        await Assert.That(await page.ReadAsync($"SELECT count(*) FROM items WHERE id = {id}")).IsEqualTo("0");
    });

    /// <summary>A mistake in a row that left the memory is corrected there and nowhere else. When the row has gone far away, a message says so.</summary>
    /// <param name="deleted">Rows with a smaller key are deleted by others.</param>
    /// <param name="isFound">Whether the row is still near its place.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(3, true)]
    [Arguments(20_000, false)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task DistantMistakeIsCorrectedInItsRow(int deleted, bool isFound) => RunAsync(async (page, session) =>
    {
        await FillAsync(page);
        page.Select(Distant, Bought);
        await Interface.UntilAsync(() => page.Text(Distant, Name) == More);
        var id = page.Text(Distant, Id);
        page.Type("x");
        page.Press(PhysicalKey.Enter);
        page.Select(0, Name);
        await LeaveAsync(page);
        var removed = await page.ReadAsync($"SELECT count(*) FROM items WHERE id < {deleted}");
        await RefreshAsync(page, $"DELETE FROM items WHERE id < {deleted}", page.Rows.Pages.Count - int.Parse(removed, CultureInfo.InvariantCulture));
        var reading = session.Hold(nameof(session.OpenReader));
        page.Press(PhysicalKey.S, RawInputModifiers.Control);
        await Assert.That(page.Grid.Current!.Value.Row).IsEqualTo(Distant);
        await page.SaysAsync(() => page.Type(Date), EditBuffer.Loading);
        reading.Open();
        await Interface.UntilAsync(() => page.Grid.Current is not { Row: Distant });
        if (isFound)
        {
            await Assert.That(page.Text(page.Grid.Current!.Value.Row, Id)).IsEqualTo(id);
            page.Type(Date);
            page.Press(PhysicalKey.Enter);
            await page.SaveAsync();
            await Assert.That(await page.ReadAsync(Corrected)).IsEqualTo(id);
            return;
        }

        await Assert.That(page.Grid.Current).IsNull();
        await Assert.That(page.Message).IsEqualTo(RowFollower.Missing + RowFollower.Kept);

        // Another row is at the place now, and its page is in memory.
        page.Press(PhysicalKey.S, RawInputModifiers.Control);
        await Assert.That(page.Message).EndsWith("Its row has another place now. Find the row to correct it, or discard the changes.");
        await Assert.That(page.Grid.Current).IsNull();
    });

    /// <summary>So many selected rows that they are not recognized again stay selected. The rows are read again when fewer are selected.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ManyRowsStaySelected() => RunAsync(static async (page, session) =>
    {
        const int many = RowFollower.MaximumRows + 1;
        await FillAsync(page);
        page.Select(1, Name);
        page.Grid.Offset = new(0, many * page.Grid.RowHeight);
        Interface.Draw();
        await Interface.UntilAsync(() => page.Rows.Pages.Loaded(many) is not null);
        page.Grid.Follow(1, many);

        // The fill can still have a sampled change notification on its way. Protect the selection before enabling automatic refresh.
        page.Section.RefreshAutomatically(true);
        var (range, count) = (page.Grid.Range, page.Rows.Pages.Count);
        _ = await session.ExecuteAsync(Earlier, CancellationToken.None);
        await Interface.UntilAsync(() => page.Layout.Notice.IsVisible);
        await Assert.That(page.Grid.Range).IsEqualTo(range);
        await Assert.That(page.Rows.Pages.Count).IsEqualTo(count);
        page.Press(PhysicalKey.ArrowUp);
        await ShownAsync(page, count + 1);
        await Interface.UntilAsync(() => page.Grid.Current is { Row: many, Column: 1 });
        await Assert.That(page.Layout.Notice.IsVisible).IsFalse();
    });

    /// <summary>When others delete the row of a form that covers the rows, the keyboard still goes to the next row from there.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task FormWithoutRowsGoesOnAfterADeletion() => RunAsync(static async (page, session) =>
    {
        Interface.Resize(page.View, SmallWidth, SmallHeight);
        await OpenFormAsync(page, Name);
        await Assert.That(page.Layout.ShowsOnlyForm).IsTrue();
        var reading = await StartRefreshAsync(page, session, Removal);
        reading.Open();
        await ShownAsync(page, Rows - 1);
        await Assert.That(page.Grid.Current).IsNull();
        await Assert.That(page.Message).IsEqualTo(RowFollower.Deleted);
        await Assert.That(page.Layout.Form.IsKeyboardFocusWithin).IsTrue();
        page.Type("x");
        await Assert.That(page.Section.IsChanged).IsFalse();
        page.Press(PhysicalKey.ArrowDown, RawInputModifiers.Control);
        await Assert.That(page.Grid.Current).IsEqualTo((0, 1));
        page.Section.Focus();
        page.Press(PhysicalKey.A, RawInputModifiers.Control);
        page.Type("Mallet");
        page.Press(PhysicalKey.Tab);
        await page.SaveAsync();
        await Assert.That(await page.ReadAsync(Everything)).IsEqualTo("3Mallet 5Nail");
    });

    /// <summary>Adds many rows, which only fit into memory page by page.</summary>
    /// <param name="page">Page.</param>
    /// <returns>Completion when the rows are displayed.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Task FillAsync(TablePage page) => RefreshAsync(
        page,
        $"INSERT INTO items (id, name, kind_id) SELECT g.value, '{More}', 1 FROM generate_series({Rows * Rows}, {Total}) AS g(value)",
        Total - (Rows * Rows) + 1 + Rows);

    /// <summary>Scrolls through rows far away from the selected one, so that a refresh does not read its page.</summary>
    /// <param name="page">Page.</param>
    /// <returns>Completion when the rows are displayed.</returns>
    private static async Task LeaveAsync(TablePage page)
    {
        foreach (var row in (ReadOnlySpan<int>)[Total / Rows, 1])
        {
            page.Grid.Offset = new(0, row * page.Grid.RowHeight);
            Interface.Draw();
        }

        await Interface.UntilAsync(() => page.Rows.Pages.Loaded(1) is not null && page.Rows.Pages.Loaded(Total / Rows) is not null);
        await page.SettleAsync();
    }
}
