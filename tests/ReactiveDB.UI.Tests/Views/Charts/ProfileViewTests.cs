// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Input;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Features;
using ReactiveDB.UI.Features.Sources;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.Tests.Data;
using ReactiveDB.UI.Tests.Features.Design;
using ReactiveDB.UI.Tests.Features.Tables;
using ReactiveDB.UI.Views;
using ReactiveDB.UI.Views.Charts;

namespace ReactiveDB.UI.Tests.Views.Charts;

/// <summary>Checks the values of a result and the profile of a table.</summary>
public sealed class ProfileViewTests
{
    /// <summary>Table with numbers.</summary>
    private const string Numbers = "numbers";

    /// <summary>Rows of the sample table.</summary>
    private const int Readings = 24_000;

    /// <summary>Rows that an editor keeps.</summary>
    private const int Limit = 100;

    /// <summary>Rows of a longer result.</summary>
    private const int Many = 5000;

    /// <summary>Smallest window width.</summary>
    private const double SmallestWidth = 640;

    /// <summary>Smallest window height.</summary>
    private const double SmallestHeight = 420;

    /// <summary>The profile opens with the keyboard, and a frequent value opens its rows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task DescribesATable() => Interface.RunAsync(static async view =>
    {
        var shell = view.Shell;
        var session = await SampleShop.CreateAsync(1, default);
        await shell.Sources.AddAsync(session, null);
        var found = await session.Catalog!.SearchAsync("readings", 1, default);
        var page = shell.OpenTable(session, found[0], SectionIds.Profile)!;
        var profile = Interface.Find<ProfileView>(view);
        await Interface.UntilAsync(() => profile is { IsBusy: false, Columns.Count: > 1 });
        await Assert.That(profile.Columns[0].Rows).IsEqualTo(Readings);
        await Assert.That(profile.Columns[0].Filled).IsEqualTo(Readings);
        page.Focus();
        Interface.Press(view, PhysicalKey.ArrowDown);
        await Interface.UntilAsync(() => profile.Details is { });
        await Assert.That(profile.List.SelectedIndex).IsEqualTo(1);
        await Assert.That(string.Join('\n', LayoutCheck.Problems(view))).IsEmpty();
        Interface.Resize(view, SmallestWidth, SmallestHeight);
        Interface.Press(view, PhysicalKey.Enter);
        await Assert.That(profile.Details!.IsEffectivelyVisible).IsTrue();
        await Assert.That(string.Join('\n', LayoutCheck.Problems(view))).IsEmpty();
        Interface.Press(view, PhysicalKey.Escape);
        await Assert.That(profile.List.IsEffectivelyVisible).IsTrue();
    });

    /// <summary>A frequent value and a hint filter the rows of the same table.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task FiltersTheRowsOfTheTable() => TablePage.RunAsync(
        "CREATE TABLE places (id INTEGER PRIMARY KEY, city VARCHAR); INSERT INTO places VALUES (1, 'Oslo'), (2, NULL), (3, 'Oslo'), (4, NULL), (5, NULL), (6, NULL), (7, NULL), (8, 'Rome')",
        "places",
        static async page =>
        {
            var column = page.Rows.Table.Column("city")!;
            await FollowAsync(page, "Oslo");
            await Assert.That(page.Section.Arrangement.Filters.Count).IsEqualTo(1);
            await Assert.That(page.Section.Arrangement.Filters[0].Column.Name).IsEqualTo(column.Name);
            await Assert.That(page.Texts("id")).IsEqualTo("1 3");
            await FollowAsync(page, "Show rows");
            await Assert.That(page.Texts("id")).IsEqualTo("2 4 5 6 7");
        });

    /// <summary>A table with too many rows for a complete read shows its number of rows, and no text about work remains.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task FinishesTheFirstLook() => TablePage.RunAsync(
        "CREATE VIEW numbers AS SELECT range AS n FROM range(1100000)",
        Numbers,
        static async page =>
        {
            _ = page.Shell.OpenTable(page.Section.Session, page.Rows.Table.Item, SectionIds.Profile);
            var profile = Interface.Find<ProfileView>(page.View);
            await Interface.UntilAsync(() => profile is { IsBusy: false, Columns.Count: 1 });
            _ = Interface.Find<TextBlock>(profile, static text => text.Text is "First look at 10,000 of 1,100,000 rows");
            await Assert.That(Interface.Find<WorkLine>(profile).Text).IsEmpty();
        });

    /// <summary>The column that is selected while every value of another one is read stays selected.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task KeepsTheColumnSelectedDuringTheRead() => TablePage.RunAsync(
        "CREATE VIEW numbers AS SELECT range AS n, range + 1 AS m FROM range(1100000)",
        Numbers,
        static async page =>
        {
            _ = page.Shell.OpenTable(page.Section.Session, page.Rows.Table.Item, SectionIds.Profile);
            var profile = Interface.Find<ProfileView>(page.View);
            await Interface.UntilAsync(() => profile is { IsBusy: false, Columns.Count: > 1 });
            profile.List.SelectedIndex = 0;
            await Interface.UntilAsync(() => profile.Details is not null);
            var complete = Interface.Find<Button>(profile, static button => button.Content is "Read every value");

            // The values nearly always arrive after the selection, because both use the interface thread.
            complete.RaiseEvent(new(Button.ClickEvent));
            profile.List.SelectedIndex = 1;
            await Interface.UntilAsync(() => profile is { IsBusy: false } && !profile.Columns[0].IsSampled);
            await Assert.That(profile.List.SelectedIndex).IsEqualTo(1);
        });

    /// <summary>The button that reads a column works, although the numbers of the table were replaced while it was held down.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task HeldButtonReadsItsColumn() => TablePage.RunAsync(
        "CREATE VIEW numbers AS SELECT range AS n, range + 1 AS m FROM range(1100000)",
        Numbers,
        static async page =>
        {
            _ = page.Shell.OpenTable(page.Section.Session, page.Rows.Table.Item, SectionIds.Profile);
            var profile = Interface.Find<ProfileView>(page.View);
            await Interface.UntilAsync(() => profile is { IsBusy: false, Columns.Count: > 1, Details: not null });
            var complete = Interface.Find<Button>(profile, static button => button.Content is "Read every value");
            complete.BringIntoView();
            var mouse = HeldMouse.Press(complete);
            await Assert.That(complete.IsPressed).IsTrue();
            Interface.Find<Button>(profile, static button => button.Content is "Refresh").RaiseEvent(new(Button.ClickEvent));
            await Interface.UntilAsync(() => !profile.IsBusy);
            mouse.Release();
            await Interface.UntilAsync(() => profile is { IsBusy: false, Columns: [{ IsSampled: false }, ..] });
            await Assert.That(profile.Columns[1].IsSampled).IsTrue();
        });

    /// <summary>The user is already in the list when all rows were read. The arrow keys go on from the same column.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task KeepsTheKeyboardAfterTheRead() => Interface.RunAsync(static async view =>
    {
        const int third = 2;
        var (page, profile, reading) = await OpenHeldAsync(view);
        page.Focus();
        Interface.Press(view, PhysicalKey.ArrowDown);
        reading.Open();
        await Interface.UntilAsync(() => !profile.IsBusy);
        await Assert.That(profile.List.SelectedIndex).IsEqualTo(1);
        await Assert.That(FocusFinder.IsWithin(profile.List)).IsTrue();
        Interface.Press(view, PhysicalKey.ArrowDown);
        await Assert.That(profile.List.SelectedIndex).IsEqualTo(third);
    });

    /// <summary>A button of the details that is held down when all rows were read keeps its click.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task DetailsKeepTheClick() => Interface.RunAsync(static async view =>
    {
        const string start = "2, ";
        var (_, profile, reading) = await OpenHeldAsync(view);
        profile.List.SelectedIndex = 1;
        var value = Interface.Find<Button>(profile, static button => Interface.NameOf(button)?.StartsWith(start, StringComparison.Ordinal) == true);
        value.BringIntoView();
        var mouse = HeldMouse.Press(value);
        await Assert.That(value.IsPressed).IsTrue();
        reading.Open();
        await Interface.UntilAsync(() => !profile.IsBusy);
        await Assert.That(value.IsEffectivelyVisible).IsTrue();
        mouse.Release();
        await Interface.UntilAsync(() => !profile.IsEffectivelyVisible);
    });

    /// <summary>The button that stops the read disappears with it and leaves the keyboard in the view.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task CancelPassesTheKeyboardOn() => Interface.RunAsync(static async view =>
    {
        var (_, profile, reading) = await OpenHeldAsync(view);
        var cancel = Interface.Find<Button>(profile, static button => button.Content is "Cancel");
        await Interface.UntilAsync(() => cancel.IsVisible);
        Interface.Focus(cancel);
        reading.Open();
        await Interface.UntilAsync(() => !profile.IsBusy);
        await Assert.That(cancel.IsVisible).IsFalse();
        await Assert.That(FocusFinder.IsWithin(profile.List)).IsTrue();
    });

    /// <summary>The button for all rows is away while they are read, and returns after a stop. The keyboard stays in the view.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ReadsAllRowsOnce() => Interface.RunAsync(
        static settings => settings with { RowLimit = Limit },
        static async (_, view) =>
        {
            const string rows = "3000000";
            var session = await ChartWindow.OpenAsync(view);
            var editor = await ChartWindow.QueryAsync(view, session, $"SELECT range AS n FROM range({rows})");
            await Assert.That(editor.Results.Selected!.Truncated).IsTrue();
            var summary = ChartWindow.Choose<ProfileView>(view, ChartsFeature.SummaryTitle);
            await Interface.UntilAsync(() => summary is { IsBusy: false, Columns.Count: 1 });
            var all = Interface.Find<Button>(view, static button => button is { Content: "Use all rows", IsEffectivelyVisible: true });
            Interface.Click(all);
            await Assert.That(all.IsVisible).IsFalse();
            await Assert.That(FocusFinder.IsWithin(summary)).IsTrue();
            Interface.Press(view, PhysicalKey.Escape);
            await Interface.UntilAsync(() => !summary.IsBusy);
            await Assert.That(all.IsVisible).IsTrue();
            Interface.Click(all);
            var cancel = Interface.Find<Button>(summary, static button => button.Content is "Cancel");
            await Interface.UntilAsync(() => cancel.IsVisible);
            Interface.Click(cancel);
            await Interface.UntilAsync(() => !summary.IsBusy);
            await Assert.That(all.IsVisible).IsTrue();
            await Assert.That(FocusFinder.IsWithin(summary)).IsTrue();
            await Assert.That(summary.Columns[0].Rows).IsEqualTo(Limit);
        });

    /// <summary>A shortened result shows the received rows first and every row on request.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task CompletesAShortResult() => Interface.RunAsync(
        static settings => settings with { RowLimit = Limit },
        static async (_, view) =>
        {
            var session = await ChartWindow.OpenAsync(view);
            var editor = await ChartWindow.QueryAsync(view, session, $"SELECT range AS n FROM range({Many})");
            await Assert.That(editor.Results.Selected!.Truncated).IsTrue();
            var summary = ChartWindow.Choose<ProfileView>(view, ChartsFeature.SummaryTitle);
            await Interface.UntilAsync(() => summary is { IsBusy: false, Columns.Count: 1 });
            await Assert.That(summary.Columns[0].Rows).IsEqualTo(Limit);
            Interface.Click(view, "Use all rows");
            await Interface.UntilAsync(() => summary is { IsBusy: false } && summary.Columns[0].Rows > Limit);
            await Assert.That(summary.Columns[0].Rows).IsEqualTo(Many);
            await Assert.That(summary.Columns[0].Maximum).IsEqualTo("4999");
        });

    /// <summary>Opens the profile of a table whose first rows are visible, while the read of all rows is stopped.</summary>
    /// <param name="view">Main view.</param>
    /// <returns>The page, the profile, and the gate that lets the read end.</returns>
    private static async Task<(IPage Page, ProfileView Profile, RequestGate Reading)> OpenHeldAsync(MainView view)
    {
        const string script = "CREATE TABLE numbers AS SELECT range AS a, range % 3 AS b, range + 1 AS c, range % 5 AS d FROM range(20000)";
        var session = await DesignWindow.OpenHeldAsync(view, script);
        var reading = session.Hold("max(");
        var page = view.Shell.OpenTable(session, new(CatalogKind.Table, Numbers, "main"), SectionIds.Profile)!;
        var profile = Interface.Find<ProfileView>(view);
        await Interface.UntilAsync(() => profile.Columns.Count > 1 && reading.IsReached);
        return (page, profile, reading);
    }

    /// <summary>Opens the profile of the second column and selects a button in its details.</summary>
    /// <param name="page">Table.</param>
    /// <param name="name">Start of the name of the button.</param>
    /// <returns>Completion when the rows are visible.</returns>
    private static async Task FollowAsync(TablePage page, string name)
    {
        _ = page.Shell.OpenTable(page.Section.Session, page.Rows.Table.Item, SectionIds.Profile);
        var profile = Interface.Find<ProfileView>(page.View);
        await Interface.UntilAsync(() => profile is { IsBusy: false, Columns.Count: > 1 });
        profile.List.SelectedIndex = 1;
        await Interface.UntilAsync(() => profile.Details is not null);
        Interface.Click(Interface.Find<Button>(profile, button => Interface.NameOf(button)?.StartsWith(name, StringComparison.Ordinal) == true));
        await page.SettleAsync();
    }
}
