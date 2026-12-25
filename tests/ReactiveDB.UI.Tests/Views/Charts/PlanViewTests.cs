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
        Interface.Press(view, PhysicalKey.Enter);
        await Interface.UntilAsync(() => !view.Shell.Dialogs.IsOpen && plan is { IsBusy: false, Plan.Findings.Count: 0 });
        await Assert.That(plan.Plan.Nodes[0].Step).IsEqualTo(PlanStep.Index);
        await Assert.That(FocusFinder.IsWithin(plan)).IsTrue();
        Interface.Click(view, "Run and measure");
        await Interface.UntilAsync(() => plan is { IsBusy: false, Plan.IsMeasured: true });
        Interface.Click(view, "Show source text");
        await Assert.That(plan.Plan.Source).Contains("scan_index");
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
