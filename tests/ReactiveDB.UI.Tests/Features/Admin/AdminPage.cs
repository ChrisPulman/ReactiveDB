// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Native;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.Tests.Views;
using ReactiveDB.UI.Views;
using ReactiveDB.UI.Views.Admin;

namespace ReactiveDB.UI.Tests.Features.Admin;

/// <summary>Opens the administration pages in interface tests and waits for their content.</summary>
internal static class AdminPage
{
    /// <summary>Creates a database file with two tables and adds it to the application.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="path">New file.</param>
    /// <returns>The source.</returns>
    internal static async Task<NativeSession> CreateAsync(AppShell shell, string path)
    {
        var session = await SourceFactory.OpenDatabaseAsync(path, new NativeOpenOptions { Create = true }, CancellationToken.None);
        _ = await session.ExecuteAsync(
            "CREATE TABLE items (id INTEGER PRIMARY KEY, name VARCHAR); INSERT INTO items VALUES (1, 'apple'), (2, 'pear'); CREATE TABLE notes (a INTEGER, b VARCHAR);",
            CancellationToken.None);
        await shell.Sources.AddAsync(session, null);
        return session;
    }

    /// <summary>Opens a list and waits until it has been read.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="session">Source.</param>
    /// <param name="section">Section.</param>
    /// <param name="report">List, or null for the first one.</param>
    /// <returns>The section.</returns>
    internal static async Task<ReportSection> OpenAsync(MainView view, IDataSession session, string section, string? report = null)
    {
        var lists = (ReportSection)view.Shell.OpenSource(session, section)!.Current!;
        if (report is not null)
        {
            lists.Select(report);
        }

        await Interface.UntilAsync(() => !lists.IsLoading);
        return lists;
    }

    /// <summary>Waits until another source is open and the page of its only table is shown, which would otherwise cover the next page that a test opens.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="count">Expected number of sources.</param>
    /// <returns>Completion of opening.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static Task OpenedAsync(MainView view, int count) =>
        Interface.UntilAsync(() => view.Shell.Sources.Items.Count == count && ReferenceEquals(view.Shell.Pages.Current?.Session, view.Shell.Sources.Items[^1]));

    /// <summary>Opens the overview and waits until every part has been read.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="session">Source.</param>
    /// <returns>The overview.</returns>
    internal static async Task<OverviewSection> OverviewAsync(MainView view, IDataSession session)
    {
        var overview = (OverviewSection)view.Shell.OpenSource(session, SectionIds.Overview)!.Current!;
        await overview.Loading;
        return overview;
    }

    /// <summary>Joins every visible text below a control.</summary>
    /// <param name="root">Control.</param>
    /// <returns>The text.</returns>
    internal static string TextOf(Control root)
    {
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        var texts = new List<string>();
        foreach (var visual in Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(root))
        {
            if (visual is TextBlock { IsEffectivelyVisible: true, Text: { Length: > 0 } text })
            {
                texts.Add(text);
            }
        }

        return string.Join('|', texts);
    }
}
