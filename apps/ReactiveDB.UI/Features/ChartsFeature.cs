// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Input;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Charts;
using ReactiveDB.UI.Data.Charts.Plans;
using ReactiveDB.UI.Features.Charts;
using ReactiveDB.UI.Features.Queries;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State.Charts;
using ReactiveDB.UI.State.Code;
using ReactiveDB.UI.Views;
using ReactiveDB.UI.Views.Charts;

namespace ReactiveDB.UI.Features;

/// <summary>Draws results, summarizes columns and explains how a source runs a query.</summary>
internal static class ChartsFeature
{
    /// <summary>Title of the chart of a result.</summary>
    internal const string ChartTitle = "Chart";

    /// <summary>Title of the values of a result.</summary>
    internal const string SummaryTitle = "Summary";

    /// <summary>Title of the plan of a result.</summary>
    internal const string PlanTitle = "Plan";

    /// <summary>Position of the profile between the sections of a table.</summary>
    private const int ProfileOrder = 30;

    /// <summary>Registers the views and commands.</summary>
    /// <param name="shell">Application.</param>
    internal static void Register(AppShell shell)
    {
        var memory = new ChartMemory();
        shell.ResultPanes.Add(new(ChartTitle, HasValues, context => ChartPane.Create(shell, context, memory)) { Update = static (view, context) => ((ChartPane)view).Update(context) });
        shell.ResultPanes.Add(new(SummaryTitle, HasValues, context => Summarize(shell, context)) { Update = static (view, context) => ((ProfileView)view).Update(Described(context)) });
        shell.ResultPanes.Add(new(PlanTitle, static context => PlanReader.Applies(context.Session, context.Sql), context => PlanView.Create(shell, context.Session, Explained(context)))
        {
            Update = static (view, context) => ((PlanView)view).Update(Explained(context)),
        });
        shell.Commands.Register(
            new AppCommand("explain", "Explain the query", CommandGroup.Analyze, ExplainAsync)
            {
                Tip = "Show how the source answers the query at the cursor, with warnings and advice",
                Gesture = new(Key.X, KeyModifiers.Control | KeyModifiers.Shift),
                Applies = static target => target.Page is { Session: { } session } && PlanReader.Applies(session, Statement(target)),
                Requirement = "Place the cursor in a single query that only reads data.",
                Places = CommandPlaces.ToolsMenu | CommandPlaces.PageMenu,
            },
            new AppCommand("explain-live", "Explain live reads", CommandGroup.Analyze, static target => PlanPage.OpenLive(target.Shell, (ProviderSession)target.Source, target.Relation!))
            {
                Tip = "Show how SQLite answers the query that repeats while an application watches this table",
                NeedsSource = true,
                Applies = static target => target is { Relation: not null, Session: ProviderSession session } && session.Provider == ProviderDialect.Sqlite,
                Places = CommandPlaces.RelationMenu,
            });
        shell.TableSections.Add(new(SectionIds.Profile, "Profile", ProfileOrder, static target => target is { Relation: not null, Session: not LinkSession }, ProfileSection.Create));
    }

    /// <summary>Opens the plan of the statement on the current page. A plan needs the values of its parameters.</summary>
    /// <param name="target">Current page.</param>
    /// <returns>Completion when the page is open or the user canceled.</returns>
    private static async Task ExplainAsync(CommandTarget target)
    {
        var (page, session) = (target.Page!, target.Page!.Session!);
        var sql = page is QueryPage editor ? await editor.Query.BindAsync() : CodeValues.Write(session, target.Offer!.Sql, target.Offer.Parameters);
        if (sql is not null)
        {
            _ = PlanPage.Open(target.Shell, session, page, sql);
        }
    }

    /// <summary>Finds the statement to explain.</summary>
    /// <param name="target">Current page.</param>
    /// <returns>The statement at the cursor of an editor, or the query behind other rows.</returns>
    private static string? Statement(CommandTarget target) => target.Page is QueryPage page ? page.Statement : target.Offer?.Sql;

    /// <summary>Creates the values of a result.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="context">Result.</param>
    /// <returns>The view, which starts to read the received rows.</returns>
    private static ProfileView Summarize(AppShell shell, ResultContext context)
    {
        var target = Described(context);
        return ProfileView.Create(shell, _ => Task.FromResult(target), false);
    }

    /// <summary>Finds the rows that the summary of a result describes.</summary>
    /// <param name="context">Result.</param>
    /// <returns>The received rows.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static ProfileTarget Described(ResultContext context) => ProfileTarget.Of(context.Session, context.Sql, ChartSource.Of(context.Rows), context.IsTruncated);

    /// <summary>Finds the query that the plan of a result explains. A plan needs the values of its parameters.</summary>
    /// <param name="context">Result.</param>
    /// <returns>The statement with its values.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Explained(ResultContext context) => CodeValues.Write(context.Session, context.Sql, context.Parameters);

    /// <summary>Determines whether a result can be drawn.</summary>
    /// <param name="context">Result.</param>
    /// <returns><see langword="true"/> when it has at least one row and one column.</returns>
    private static bool HasValues(ResultContext context) => context.Rows.Count > 0 && context.Columns.Current.Length > 0;
}
