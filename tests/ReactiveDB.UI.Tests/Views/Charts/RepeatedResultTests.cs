// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Input;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Charts;
using ReactiveDB.UI.Features;
using ReactiveDB.UI.Views;
using ReactiveDB.UI.Views.Charts;
using ReactiveDB.UI.Views.Guides;

namespace ReactiveDB.UI.Tests.Views.Charts;

/// <summary>Works in a chart, a map, a summary and a plan while their query repeats.</summary>
public sealed class RepeatedResultTests
{
    /// <summary>Table with numbers in two columns.</summary>
    private const string Heights = "CREATE TABLE heights AS SELECT range AS position, range * 2 AS height FROM range(40)";

    /// <summary>Table with more rows than the editor keeps.</summary>
    private const string Many = "CREATE TABLE heights AS SELECT range AS position, range % 9 AS height FROM range(1500)";

    /// <summary>Its number of rows.</summary>
    private const int Rows = 1500;

    /// <summary>Rows that the editor keeps.</summary>
    private const int Limit = 100;

    /// <summary>Adds a row, so that a live query repeats.</summary>
    private const string Another = "INSERT INTO heights VALUES (40, 80)";

    /// <summary>Reads the table.</summary>
    private const string Read = "SELECT * FROM heights";

    /// <summary>Button that describes or draws every row of the query.</summary>
    private const string UseAll = "Use all rows";

    /// <summary>Width of a window with the settings beside the chart.</summary>
    private const double Width = 1600;

    /// <summary>Height of this window.</summary>
    private const double Height = 900;

    /// <summary>The visible part, the selected mark and the keyboard stay, so that no key for the chart changes the SQL text.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ChartStaysInUse() => Interface.RunAsync(static async view =>
    {
        const int repetitions = 2;
        var (session, editor) = await OpenAsync(view, Heights, Read);
        var pane = ChartWindow.Choose<ChartPane>(view, ChartsFeature.ChartTitle);
        await Interface.UntilAsync(() => pane.View.Model is not null);
        _ = pane.View.Focus(NavigationMethod.Tab);
        Interface.Press(view, PhysicalKey.Equal);
        Interface.Press(view, PhysicalKey.ArrowRight);
        var (range, mark) = (pane.View.Range, pane.View.SelectionText);
        await Assert.That(range).IsNotNull();
        await Assert.That(mark).IsNotEmpty();
        for (var repetition = 0; repetition < repetitions; repetition++)
        {
            var earlier = pane.View.Model;
            _ = await session.ExecuteAsync(Another, default);
            await Interface.UntilAsync(() => !ReferenceEquals(Interface.Find<ChartView>(editor).Model, earlier) && Interface.Find<ChartView>(editor).Model is not null);
        }

        await Assert.That(Interface.Focused(view) as ChartView).IsEqualTo(Interface.Find<ChartView>(editor));
        await Assert.That(pane.View.Range).IsEqualTo(range);
        await Assert.That(pane.View.SelectionText).IsEqualTo(mark);
        Interface.Press(view, PhysicalKey.Equal);
        await Assert.That(pane.View.Range).IsNotEqualTo(range);
        await Assert.That(editor.Sql).IsEqualTo(Read);
    });

    /// <summary>An open list of the settings stays open, so that the user can finish a choice in it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task OpenListOfASettingStays() => Interface.RunAsync(static async view =>
    {
        Interface.Resize(view, Width, Height);
        var (session, _) = await OpenAsync(view, Heights, Read);
        var pane = ChartWindow.Choose<ChartPane>(view, ChartsFeature.ChartTitle);
        await Interface.UntilAsync(() => pane.View.Model is not null);
        view.UpdateLayout();
        var kinds = Interface.Find<ComboBox>(pane, static box => box.IsEffectivelyVisible);
        Interface.Focus(kinds);
        kinds.IsDropDownOpen = true;
        var earlier = pane.View.Model;
        _ = await session.ExecuteAsync(Another, default);
        await Interface.UntilAsync(() => !ReferenceEquals(Interface.Find<ChartView>(view, static chart => chart.IsEffectivelyVisible).Model, earlier));
        await Assert.That(kinds.IsEffectivelyVisible).IsTrue();
        await Assert.That(kinds.IsDropDownOpen).IsTrue();
    });

    /// <summary>A check box of the settings keeps the keyboard, so that the space bar goes on choosing columns.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ColumnOfTheSettingsKeepsTheKeyboard() => Interface.RunAsync(static async view =>
    {
        const string column = "height";
        Interface.Resize(view, Width, Height);
        var (session, _) = await OpenAsync(view, Heights, Read);
        var pane = ChartWindow.Choose<ChartPane>(view, ChartsFeature.ChartTitle);
        await Interface.UntilAsync(() => pane.View.Model is not null);
        view.UpdateLayout();
        var check = Interface.Find<CheckBox>(pane, static box => box.IsEffectivelyVisible && Interface.NameOf(box) == column);
        _ = check.Focus(NavigationMethod.Tab);
        var earlier = pane.View.Model;
        _ = await session.ExecuteAsync(Another, default);
        await Interface.UntilAsync(() => !ReferenceEquals(pane.View.Model, earlier));
        await Assert.That(Interface.Focused(view)).IsSameReferenceAs(check);
    });

    /// <summary>A changed setting shows the whole axis, also when the query repeats before the new chart is drawn.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ChangedSettingShowsTheWholeAxis() => Interface.RunAsync(static async view =>
    {
        var (session, editor) = await OpenAsync(view, Heights, Read);
        var pane = ChartWindow.Choose<ChartPane>(view, ChartsFeature.ChartTitle);
        await Interface.UntilAsync(() => pane.View.Model is not null);
        _ = pane.View.Focus(NavigationMethod.Tab);
        Interface.Press(view, PhysicalKey.Equal);
        await Assert.That(pane.View.Range).IsNotNull();
        var (earlier, rows) = (pane.View.Model, editor.Results.Selected!.Rows!);
        _ = pane.ApplyAsync(pane.Settings! with { Kind = ChartKind.Area });
        pane.Update(new(session, Read, rows, rows.Columns));
        await Interface.UntilAsync(() => !ReferenceEquals(pane.View.Model, earlier));
        await Assert.That(pane.View.Model!.Settings.Kind).IsEqualTo(ChartKind.Area);
        await Assert.That(pane.View.Range).IsNull();
    });

    /// <summary>A question with another answer in the same columns shows its own rows, although all rows of the earlier query were drawn.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task OtherQueryShowsItsOwnRows() => Interface.RunAsync(
        static settings => settings with { RowLimit = Limit },
        static async (_, view) =>
        {
            const string other = $"{Read} WHERE position < 9";
            const int rest = 9;
            var (session, _) = await OpenAsync(view, Many, Read);
            var pane = ChartWindow.Choose<ChartPane>(view, ChartsFeature.ChartTitle);
            await Interface.UntilAsync(() => pane.View.Model is not null);
            Interface.Click(view, UseAll);
            await Interface.UntilAsync(() => pane.View.Model!.Rows == Rows);
            var editor = await ChartWindow.QueryAsync(view, session, other);
            var rows = editor.Results.Selected!.Rows!;
            pane.Update(new(session, other, rows, rows.Columns));
            await Interface.UntilAsync(() => pane.View.Model!.Rows != Rows);
            await Assert.That(pane.View.Model!.Rows).IsEqualTo(rest);
        });

    /// <summary>The map keeps the part that the user has enlarged, and the selected shape.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task MapStaysInUse() => Interface.RunAsync(static async view =>
    {
        const string shapes = "CREATE TABLE places AS SELECT 'park' AS name, 'POLYGON ((0 0, 10 0, 10 10, 0 10, 0 0))' AS place UNION ALL SELECT 'tree', 'POINT (5 5)'";
        var (session, editor) = await OpenAsync(view, shapes, "SELECT * FROM places");
        var pane = ChartWindow.Choose<MapPane>(view, MapPane.Title);
        await pane.Ready;
        _ = pane.Map.Focus(NavigationMethod.Tab);
        Interface.Press(view, PhysicalKey.Equal);
        Interface.Press(view, PhysicalKey.PageDown);
        var (camera, count) = (pane.Map.Camera, pane.Map.Layer.Shapes.Count);
        var selected = pane.Map.Selected!.Bounds;
        _ = await session.ExecuteAsync("INSERT INTO places VALUES ('well', 'POINT (7 7)')", default);
        await Interface.UntilAsync(() => Interface.Find<MapView>(editor).Layer.Shapes.Count > count);
        await Assert.That(pane.Map.Layer.Shapes.Count).IsEqualTo(count + 1);
        await Assert.That(pane.Map.Camera).IsEqualTo(camera);
        await Assert.That(pane.Map.Selected?.Bounds).IsEqualTo(selected);
        await Assert.That(pane.Map.IsFocused).IsTrue();
    });

    /// <summary>The summary keeps the chosen column and the plan keeps the chosen step, both with the keyboard.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task SummaryAndPlanStayInUse() => Interface.RunAsync(static async view =>
    {
        const string sql = "SELECT a.position, b.height FROM heights AS a JOIN heights AS b ON a.position = b.position WHERE b.height > 3 ORDER BY a.position";
        var (session, _) = await OpenAsync(view, Heights, sql);
        var summary = ChartWindow.Choose<ProfileView>(view, ChartsFeature.SummaryTitle);
        await Interface.UntilAsync(() => summary is { IsBusy: false, Columns.Count: > 1 });
        summary.FocusList();
        Interface.Press(view, PhysicalKey.ArrowDown);
        var rows = summary.Columns[0].Rows;
        _ = await session.ExecuteAsync(Another, default);
        await Interface.UntilAsync(() => Interface.Find<ProfileView>(view, static area => area.IsEffectivelyVisible) is { IsBusy: false, Columns: [var first, ..] } && first.Rows > rows);
        await Assert.That(summary.List.SelectedIndex).IsEqualTo(1);
        await Assert.That(FocusFinder.IsWithin(summary.List)).IsTrue();

        var plan = ChartWindow.Choose<PlanView>(view, ChartsFeature.PlanTitle);
        await Interface.UntilAsync(() => plan is { IsBusy: false, Plan: not null });
        plan.FocusSteps();
        Interface.Press(view, PhysicalKey.ArrowDown);
        var (steps, chosen) = (plan.Plan, plan.Steps.SelectedIndex);
        await Assert.That(chosen).IsEqualTo(1);
        _ = await session.ExecuteAsync(Another, default);
        await Interface.UntilAsync(() => Interface.Find<PlanView>(view, static area => area.IsEffectivelyVisible) is { IsBusy: false, Plan: { } latest } && !ReferenceEquals(latest, steps));
        await Assert.That(plan.Steps.SelectedIndex).IsEqualTo(chosen);
        await Assert.That(FocusFinder.IsWithin(plan.Steps)).IsTrue();
    });

    /// <summary>All rows stay described when the user has asked for them, and their read ends although other rows arrive before that.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task AllRowsStayDescribed() => Interface.RunAsync(
        static settings => settings with { RowLimit = Limit },
        static async (_, view) =>
        {
            var session = await Features.Design.DesignWindow.OpenHeldAsync(view, Many);
            var editor = await ChartWindow.QueryAsync(view, session, Read);
            Interface.Find<ToggleSwitch>(editor).IsChecked = true;
            var summary = ChartWindow.Choose<ProfileView>(view, ChartsFeature.SummaryTitle);
            await Interface.UntilAsync(() => summary is { IsBusy: false, Columns.Count: > 1 });
            await Assert.That(summary.Columns[0].Rows).IsEqualTo(Limit);
            var gate = session.Hold(Read);
            Interface.Click(view, UseAll);
            await Interface.UntilAsync(() => gate.IsReached);

            // The live query passes, while the read of all rows still waits.
            session.Hold(Read).Open();
            await RepeatAsync(session, editor);
            await Assert.That(summary.IsBusy).IsTrue();
            gate.Open();
            await Interface.UntilAsync(() => summary is { IsBusy: false } && summary.Columns[0].Rows > Rows);
            await RepeatAsync(session, editor);
            await Interface.UntilAsync(() => summary is { IsBusy: false } && summary.Columns[0].Rows != Rows + 1);
            await Assert.That(summary.Columns[0].Rows).IsEqualTo(Rows + 1 + 1);
        });

    /// <summary>The numbers of a measured plan stay when the query repeats.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task MeasuredPlanStays() => Interface.RunAsync(static async view =>
    {
        var (session, editor) = await OpenAsync(view, Heights, Read);
        var plan = ChartWindow.Choose<PlanView>(view, ChartsFeature.PlanTitle);
        await Interface.UntilAsync(() => plan is { IsBusy: false, Plan: not null });
        await plan.MeasureAsync();
        var measured = plan.Plan!;
        await Assert.That(measured.IsMeasured).IsTrue();
        await RepeatAsync(session, editor);
        await Interface.UntilAsync(() => !plan.IsBusy);
        await Assert.That(plan.Plan).IsSameReferenceAs(measured);
    });

    /// <summary>A part of the axis that the user has chosen while all rows are read stays visible when they are drawn.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ZoomDuringAReadStays() => Interface.RunAsync(static async view =>
    {
        var session = await Features.Design.DesignWindow.OpenHeldAsync(view, Many);
        view.Shell.OpenEditor!(session, Read, null);
        var editor = Interface.Find<QueryView>(view, static query => query.IsEffectivelyVisible);
        var limit = Interface.Find<ComboBox>(editor);
        limit.SelectedIndex = 0;
        await ChartWindow.RunAsync(view, editor);
        var pane = ChartWindow.Choose<ChartPane>(view, ChartsFeature.ChartTitle);
        await Interface.UntilAsync(() => pane.View.Model is not null);
        var first = pane.View.Model!;
        await Assert.That(first.IsCondensed).IsFalse();
        var gate = session.Hold(Read);
        Interface.Click(view, UseAll);
        await Interface.UntilAsync(() => gate.IsReached);
        Interface.Press(view, PhysicalKey.Equal);
        var range = pane.View.Range;
        await Assert.That(range).IsNotNull();
        gate.Open();
        await Interface.UntilAsync(() => !ReferenceEquals(pane.View.Model, first));
        await Assert.That(pane.View.Range).IsEqualTo(range);
        await Assert.That(pane.View.Model!.Rows).IsGreaterThan(first.Rows);
    });

    /// <summary>Opens an editor with a live query.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="setup">Script that creates the table.</param>
    /// <param name="sql">Query.</param>
    /// <returns>The source, and the editor with its result.</returns>
    private static async Task<(IDataSession Session, QueryView Editor)> OpenAsync(MainView view, string setup, string sql)
    {
        var session = await ChartWindow.OpenAsync(view);
        _ = await session.ExecuteAsync(setup, default);
        var editor = await ChartWindow.QueryAsync(view, session, sql);
        Interface.Find<ToggleSwitch>(editor).IsChecked = true;
        return (session, editor);
    }

    /// <summary>Adds a row and waits until the live query shows its rows again.</summary>
    /// <param name="session">Source.</param>
    /// <param name="editor">Editor with the live query.</param>
    /// <returns>Completion when the other views have got the rows.</returns>
    private static async Task RepeatAsync(IDataSession session, QueryView editor)
    {
        var earlier = editor.Results.Selected!.Rows;
        _ = await session.ExecuteAsync(Another, default);
        await Interface.UntilAsync(() => editor.Results.Selected is { Rows: { } rows, Duration: not null } && !ReferenceEquals(rows, earlier));
    }
}
