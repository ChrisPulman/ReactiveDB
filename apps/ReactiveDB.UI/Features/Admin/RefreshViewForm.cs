// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Admin;
using ReactiveDB.UI.Features.Tables;
using ReactiveDB.UI.Shell;

namespace ReactiveDB.UI.Features.Admin;

/// <summary>Calculates the rows of a materialized view again.</summary>
internal static class RefreshViewForm
{
    /// <summary>Field that lets others read the view meanwhile.</summary>
    private const string ReadableField = "readable";

    /// <summary>Asks how to refresh the view, refreshes it and shows its rows.</summary>
    /// <param name="target">View.</param>
    /// <returns>Completion of the work.</returns>
    internal static async Task ShowAsync(CommandTarget target)
    {
        var (shell, session, item) = (target.Shell, (ProviderSession)target.Source, target.Relation!);
        var (_, view) = await shell.Work.RunAsync($"Reading {item.Name}", token => StoredView.ReadAsync(session, item, token));
        if (view is null)
        {
            return;
        }

        var field = view.CanStayReadable
            ? FormField.Check(ReadableField, "Others can read the view meanwhile", true) with { Help = "This takes longer when many rows changed." }
            : FormField.Note("Others have to wait until the refresh ends. A view with rows and a unique index can be read meanwhile.");
        var spec = new FormSpec($"Refresh {item.Name}", "Refresh", [field])
        {
            Text = "The query of the view runs again, and its result replaces the stored rows.",
            Session = session,
            Reserves = session,
            Sql = values => $"{Write(values)};",
        };
        if (await FormDialog.ShowAsync(shell, spec) is not { } answer
            || !await AdminWork.ExecuteAsync(shell, session, $"Refreshing {item.Name}", [Write(answer)], $"{item.Name} was refreshed."))
        {
            return;
        }

        if (shell.OpenTable(session, item, SectionIds.Data)?.Current is DataSection section)
        {
            await section.RefreshAsync();
        }

        string Write(FormValues values) => view.Refresh(view.CanStayReadable && values.Flag(ReadableField));
    }
}
