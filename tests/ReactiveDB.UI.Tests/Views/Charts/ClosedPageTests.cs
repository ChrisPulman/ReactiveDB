// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Features;
using ReactiveDB.UI.Features.Charts;
using ReactiveDB.UI.State.Charts;
using ReactiveDB.UI.Views;
using ReactiveDB.UI.Views.Charts;

namespace ReactiveDB.UI.Tests.Views.Charts;

/// <summary>Checks that nothing keeps closed pages in memory.</summary>
public sealed class ClosedPageTests
{
    /// <summary>Number of collections until released views must be gone.</summary>
    private const int Attempts = 50;

    /// <summary>Time between two collections.</summary>
    private static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(20);

    /// <summary>A closed editor releases the chart, the summary and the plan of its result.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ReleasesResults() => Interface.RunAsync(static async view =>
    {
        var session = await ChartWindow.OpenAsync(view);
        var released = await UseResultAsync(view, session);

        // The framework can keep the views that it drew last, so only the ones before them must be gone.
        _ = await UseResultAsync(view, session);
        await Assert.That(await SurvivorsAsync(released)).IsEmpty();
    });

    /// <summary>A closed dashboard releases its tiles.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ReleasesDashboards() => Interface.RunAsync(static async view =>
    {
        var session = await ChartWindow.OpenAsync(view);
        var released = await UseDashboardAsync(view, session);
        _ = await UseDashboardAsync(view, session);
        await Assert.That(await SurvivorsAsync(released)).IsEmpty();
    });

    /// <summary>Opens every view of a result and closes the editor.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="session">Source.</param>
    /// <returns>The views.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static async Task<WeakReference[]> UseResultAsync(MainView view, IDataSession session)
    {
        _ = await ChartWindow.QueryAsync(view, session, "SELECT range AS position, range * 2 AS height FROM range(40)");
        var chart = ChartWindow.Choose<ChartPane>(view, ChartsFeature.ChartTitle);
        await Interface.UntilAsync(() => chart.View.Model is not null);
        var summary = ChartWindow.Choose<ProfileView>(view, ChartsFeature.SummaryTitle);
        var plan = ChartWindow.Choose<PlanView>(view, ChartsFeature.PlanTitle);
        await Interface.UntilAsync(() => plan.Plan is not null);
        WeakReference[] released = [new(chart), new(summary), new(plan)];
        await CloseAsync(view);
        return released;
    }

    /// <summary>Opens a dashboard and closes it.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="session">Source.</param>
    /// <returns>The dashboard and a tile.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static async Task<WeakReference[]> UseDashboardAsync(MainView view, IDataSession session)
    {
        var store = new DashboardStore(null);
        await store.SaveAsync(new(DashboardStore.FirstName, [new("a", "Rows", TileKind.Chart, TileSource.Of(session), "SELECT range AS position, range * 2 AS height FROM range(40)")]));
        var board = DashboardPage.Open(view.Shell, store, DashboardStore.FirstName).Board;
        await Interface.UntilAsync(() => board.Tile("a") is { State.Result: not null });
        WeakReference[] released = [new(board), new(board.Tile("a"))];
        await CloseAsync(view);
        return released;
    }

    /// <summary>Closes the visible page.</summary>
    /// <param name="view">Main view.</param>
    /// <returns>A task that completes when the page is closed.</returns>
    private static async Task CloseAsync(MainView view)
    {
        var closed = view.Shell.Pages.CloseAsync(view.Shell.Pages.Current!);
        if (view.Shell.Dialogs.IsOpen)
        {
            Interface.Click(view.Shell.Dialogs, "Discard changes");
        }

        await Assert.That(await closed).IsTrue();
    }

    /// <summary>Collects unused objects until every view is gone.</summary>
    /// <param name="released">Views.</param>
    /// <returns>Names of the views that something still uses.</returns>
    private static async Task<string> SurvivorsAsync(WeakReference[] released)
    {
        for (var attempt = 0; attempt < Attempts && Array.Exists(released, static entry => entry.IsAlive); attempt++)
        {
            // The interface finishes its own cleanup between two collections.
            await Task.Delay(Interval);
            _ = GC.GetTotalMemory(true);
        }

        return string.Join(", ", Array.ConvertAll(Array.FindAll(released, static entry => entry.IsAlive), static entry => entry.Target?.GetType().Name));
    }
}
