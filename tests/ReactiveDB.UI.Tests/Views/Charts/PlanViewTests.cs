// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Input;
using ReactiveDB.UI.Data.Charts.Plans;
using ReactiveDB.UI.Features;
using ReactiveDB.UI.Features.Charts;
using ReactiveDB.UI.Views;
using ReactiveDB.UI.Views.Charts;

namespace ReactiveDB.UI.Tests.Views.Charts;

/// <summary>Checks the plan of a query and the index that it suggests.</summary>
public sealed class PlanViewTests
{
    /// <summary>Statements that create a table with many rows.</summary>
    private const string Script = "CREATE TABLE parts (id BIGINT, code INTEGER); INSERT INTO parts SELECT range, range % 500 FROM range(20000);";

    /// <summary>The shortcut explains the query, the suggested index is reviewed and created, and the next plan uses it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ShortcutLeadsToAnIndex() => Interface.RunAsync(static async view =>
    {
        var session = await ChartWindow.OpenAsync(view);
        _ = await session.ExecuteAsync(Script, default);
        _ = await ChartWindow.QueryAsync(view, session, "SELECT * FROM parts WHERE code = 7");
        Interface.Press(view, PhysicalKey.X, RawInputModifiers.Control | RawInputModifiers.Shift);
        var plan = Interface.Find<PlanView>(view, static control => control.IsEffectivelyVisible);
        await Interface.UntilAsync(() => plan is { IsBusy: false, Plan: not null });
        await Assert.That(view.Shell.Pages.Current).IsTypeOf<PlanPage>();
        await Assert.That(plan.Plan!.Nodes[0].Step).IsEqualTo(PlanStep.Scan);
        await Assert.That(string.Join('\n', LayoutCheck.Problems(view))).IsEmpty();
        Interface.Click(view, "Create index…");
        await Interface.UntilAsync(() => view.Shell.Dialogs.IsOpen);
        await Assert.That(string.Join('\n', LayoutCheck.Problems(view))).IsEmpty();
        await Interface.SubmitAsync(view.Shell.Dialogs);
        await Interface.UntilAsync(() => !view.Shell.Dialogs.IsOpen && plan is { IsBusy: false, Plan.Findings.Count: 0 });
        await Assert.That(plan.Plan.Nodes[0].Step).IsEqualTo(PlanStep.Index);
        await Assert.That(FocusFinder.IsWithin(plan)).IsTrue();
        Interface.Click(view, "Run and measure");
        await Interface.UntilAsync(() => plan is { IsBusy: false, Plan.IsMeasured: true });
        Interface.Click(view, "Show source text");
        await Assert.That(plan.Plan.Source).Contains("scan_index");
    });

    /// <summary>The step that the user reads stays selected and keeps the keyboard when the query was measured.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task MeasuredStepStaysSelected() => Interface.RunAsync(static async view =>
    {
        var session = await ChartWindow.OpenAsync(view);
        _ = await session.ExecuteAsync(Script, default);
        _ = await ChartWindow.QueryAsync(view, session, "SELECT a.code, b.id FROM parts AS a JOIN parts AS b ON a.id = b.id WHERE b.code = 7 ORDER BY a.id");
        Interface.Press(view, PhysicalKey.X, RawInputModifiers.Control | RawInputModifiers.Shift);
        var plan = Interface.Find<PlanView>(view, static control => control.IsEffectivelyVisible);
        await Interface.UntilAsync(() => plan is { IsBusy: false, Plan: not null });
        plan.FocusSteps();
        Interface.Press(view, PhysicalKey.ArrowDown);
        Interface.Press(view, PhysicalKey.ArrowDown);
        await Assert.That(plan.Steps.SelectedIndex).IsGreaterThan(0);
        var step = ((PlanLine)plan.Steps.SelectedItem!).Node.Step;
        await plan.MeasureAsync();
        await Assert.That(plan.Plan!.IsMeasured).IsTrue();
        await Assert.That(plan.Steps.SelectedItem).IsTypeOf<PlanLine>();
        await Assert.That(((PlanLine)plan.Steps.SelectedItem!).Node.Step).IsEqualTo(step);
        await Assert.That(FocusFinder.IsWithin(plan.Steps.ContainerFromIndex(plan.Steps.SelectedIndex)!)).IsTrue();
    });

    /// <summary>The plan of another query starts at its first step, which has the keyboard, and not at the place of the step that was chosen in the earlier one.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task OtherQueryStartsAtItsFirstStep() => Interface.RunAsync(static async view =>
    {
        var session = await ChartWindow.OpenAsync(view);
        _ = await session.ExecuteAsync(Script, default);
        _ = await ChartWindow.QueryAsync(view, session, "SELECT a.code, b.id FROM parts AS a JOIN parts AS b ON a.id = b.id WHERE b.code = 7 ORDER BY a.id");
        Interface.Press(view, PhysicalKey.X, RawInputModifiers.Control | RawInputModifiers.Shift);
        var plan = Interface.Find<PlanView>(view, static control => control.IsEffectivelyVisible);
        await Interface.UntilAsync(() => plan is { IsBusy: false, Plan: not null });
        plan.FocusSteps();
        Interface.Press(view, PhysicalKey.ArrowDown);
        Interface.Press(view, PhysicalKey.ArrowDown);
        await Assert.That(plan.Steps.SelectedIndex).IsGreaterThan(0);
        await plan.ExplainAsync("SELECT c.id, d.code FROM parts AS c JOIN parts AS d ON c.id = d.id WHERE d.code = 8 ORDER BY c.id");
        await Assert.That(Interface.Focused(view)).IsSameReferenceAs(plan.Steps.ContainerFromIndex(0));
        await Assert.That(plan.Steps.SelectedIndex).IsLessThanOrEqualTo(0);
    });

    /// <summary>The plan is also a view of the result.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ResultHasAPlan() => Interface.RunAsync(static async view =>
    {
        var session = await ChartWindow.OpenAsync(view);
        _ = await session.ExecuteAsync(Script, default);
        _ = await ChartWindow.QueryAsync(view, session, "SELECT code, count(*) AS n FROM parts GROUP BY code ORDER BY n DESC");
        var plan = ChartWindow.Choose<PlanView>(view, ChartsFeature.PlanTitle);
        await Interface.UntilAsync(() => plan is { IsBusy: false, Plan: not null });
        await Assert.That(plan.Steps.ItemCount).IsGreaterThan(0);
        plan.FocusSteps();
        await Assert.That(Interface.Focused(view)).IsNotNull();
    });
}
