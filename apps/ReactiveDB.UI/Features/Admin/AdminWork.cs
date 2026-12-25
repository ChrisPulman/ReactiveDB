// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Admin;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Views.Admin;

namespace ReactiveDB.UI.Features.Admin;

/// <summary>Runs maintenance with progress and publishes its outcome.</summary>
internal static class AdminWork
{
    /// <summary>Runs work that has the source for itself.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="request">Description and reserved source.</param>
    /// <param name="outcome">Message of success.</param>
    /// <param name="action">Work on a worker thread.</param>
    /// <returns>Whether it succeeded.</returns>
    internal static async Task<bool> RunAsync(AppShell shell, WorkRequest request, string outcome, Func<IProgress<string>, CancellationToken, Task> action)
    {
        var (succeeded, _) = await shell.Work.RunAsync(request with { Loss = WorkRequest.Repeat }, async (progress, token) =>
        {
            await action(new TextProgress(progress), token).ConfigureAwait(false);
            return true;
        });
        if (succeeded)
        {
            shell.Work.Report(outcome);
        }

        return succeeded;
    }

    /// <summary>Runs statements of maintenance and shows what the source answers.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="session">Source.</param>
    /// <param name="activity">Present-tense description.</param>
    /// <param name="statements">Statements. Each runs on its own, because some are refused beside others.</param>
    /// <param name="outcome">Message of success.</param>
    /// <param name="shows">Whether to show rows that the source returns.</param>
    /// <returns>Whether the statements ran.</returns>
    internal static async Task<bool> ExecuteAsync(AppShell shell, IDataSession session, string activity, IReadOnlyList<string> statements, string outcome, bool shows = true)
    {
        var request = new WorkRequest(activity, session) { Loss = WorkRequest.Repeat };
        var (succeeded, answer) = await shell.Work.RunAsync(request, (progress, token) => AnswerAsync(session, statements, progress, token));
        if (!succeeded)
        {
            return false;
        }

        shell.Work.Report(outcome);
        if (shows && answer!.Length != 0)
        {
            await shell.Dialogs.MessageAsync(activity, answer!);
        }

        return true;
    }

    /// <summary>Opens the list of a source.</summary>
    /// <param name="target">Action target.</param>
    /// <param name="section">Section identity.</param>
    /// <param name="report">List identity.</param>
    /// <param name="choice">Value to select, or null.</param>
    internal static void Show(AdminTarget target, string section, string report, object? choice = null)
    {
        if (target.Shell.OpenSource(target.Context.Session, section)?.Current is ReportSection lists)
        {
            lists.Select(report, choice);
        }
    }

    /// <summary>Runs statements and reads their answers.</summary>
    /// <param name="session">Source.</param>
    /// <param name="statements">Statements.</param>
    /// <param name="progress">Receives the finished part when there are several.</param>
    /// <param name="cancellationToken">Stops the statements.</param>
    /// <returns>What the user has to know, or an empty string.</returns>
    private static async Task<string> AnswerAsync(IDataSession session, IReadOnlyList<string> statements, IProgress<WorkProgress> progress, CancellationToken cancellationToken)
    {
        var answers = new List<string>();
        for (var index = 0; index < statements.Count; index++)
        {
            if (statements.Count > 1)
            {
                progress.Report(new($"{index:N0} of {statements.Count:N0}", (double)index / statements.Count));
            }

            var result = await session.ExecuteAsync(statements[index], cancellationToken).ConfigureAwait(false);
            if (result.Rows is { } rows && await MaintenanceAnswer.ReadAsync(rows, cancellationToken).ConfigureAwait(false) is { Length: > 0 } answer)
            {
                answers.Add(answer);
            }
        }

        return string.Join(Environment.NewLine, answers);
    }
}
