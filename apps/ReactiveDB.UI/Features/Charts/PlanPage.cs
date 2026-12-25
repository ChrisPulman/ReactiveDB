// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Input;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Charts.Plans;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.Views.Charts;
using ReactiveUI.Primitives.Signals;

namespace ReactiveDB.UI.Features.Charts;

/// <summary>Explains the statement of an editor.</summary>
internal sealed class PlanPage : IPage
{
    /// <summary>Kind of the page in its key.</summary>
    internal const string Kind = "plan";

    /// <summary>Initializes a new instance of the <see cref="PlanPage"/> class.</summary>
    /// <param name="session">Source.</param>
    /// <param name="key">Page identity.</param>
    /// <param name="plan">Content.</param>
    private PlanPage(IDataSession session, string key, PlanView plan)
    {
        Session = session;
        Key = key;
        Plan = plan;
        Title = new(new("Plan", session.Name));
    }

    /// <inheritdoc/>
    public Control View => Plan;

    /// <inheritdoc/>
    public StateSignal<PageTitle> Title { get; }

    /// <inheritdoc/>
    public IDataSession Session { get; }

    /// <inheritdoc/>
    public string Key { get; }

    /// <inheritdoc/>
    public IReadOnlyList<Control> Areas => Plan.Areas;

    /// <summary>Gets the content.</summary>
    internal PlanView Plan { get; }

    /// <inheritdoc/>
    public ValueTask DisposeAsync()
    {
        Plan.Dispose();
        Title.Dispose();
        return ValueTask.CompletedTask;
    }

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Focus() => Plan.FocusSteps();

    /// <inheritdoc/>
    public bool HandleKey(Key key, KeyModifiers modifiers) => modifiers is KeyModifiers.None && Plan.HandleKey(key);

    /// <summary>Opens the plan of the query that repeats while an application watches a table.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="session">SQLite database.</param>
    /// <param name="relation">Table or view.</param>
    /// <returns>The page.</returns>
    internal static PlanPage OpenLive(AppShell shell, ProviderSession session, CatalogItem relation)
    {
        var key = PageKey.Of($"live-{Kind}", session, relation);
        return shell.Pages.Open(key, () => new PlanPage(session, key, PlanView.Create(shell, session, (_, token) => PlanReader.LiveAsync(session, relation, token), false)), session);
    }

    /// <summary>Opens the plan of a statement. An editor uses the same page every time.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="session">Source.</param>
    /// <param name="owner">Page with the statement.</param>
    /// <param name="sql">Statement.</param>
    /// <returns>The page.</returns>
    internal static PlanPage Open(AppShell shell, IDataSession session, IPage owner, string sql)
    {
        var isNew = false;
        var key = $"{Kind}|{owner.Key}";
        var page = shell.Pages.Open(
            key,
            () =>
            {
                isNew = true;
                return new PlanPage(session, key, PlanView.Create(shell, session, sql));
            },
            session);
        if (!isNew)
        {
            _ = page.Plan.ExplainAsync(sql);
        }

        return page;
    }
}
