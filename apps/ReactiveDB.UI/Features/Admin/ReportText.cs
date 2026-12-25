// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Admin;
using ReactiveDB.UI.Data.Transfer;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Views.Admin;

namespace ReactiveDB.UI.Features.Admin;

/// <summary>Describes a source as Markdown.</summary>
internal static class ReportText
{
    /// <summary>Most rows of a table in the report.</summary>
    private const int MaximumRows = 500;

    /// <summary>Reads the overview and the lists of tables and indexes and copies them as Markdown.</summary>
    /// <param name="target">Source.</param>
    /// <returns>Completion of the copy.</returns>
    internal static async Task RunAsync(CommandTarget target)
    {
        var (shell, session) = (target.Shell, target.Source);
        if (AdminProfiles.For(shell, session) is not { } profile)
        {
            return;
        }

        var request = new WorkRequest($"Describing {session.Name}");
        var (succeeded, text) = await shell.Work.RunAsync(request, (progress, token) => WriteAsync(session, profile, new TextProgress(progress), token));
        if (succeeded)
        {
            await CopyAsync(shell, text!, $"A report about {session.Name} was copied as Markdown.");
        }
    }

    /// <summary>Copies text and tells what it is.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="text">Text.</param>
    /// <param name="message">Message for the status bar.</param>
    /// <returns>Completion of the copy.</returns>
    internal static async Task CopyAsync(AppShell shell, string text, string message)
    {
        if (TopLevel.GetTopLevel(shell.Pages)?.Clipboard is not { } clipboard)
        {
            return;
        }

        await clipboard.SetTextAsync(text);
        shell.Work.Report(message);
    }

    /// <summary>Writes the report.</summary>
    /// <param name="session">Source.</param>
    /// <param name="profile">Parts and lists.</param>
    /// <param name="progress">Receives the present part.</param>
    /// <param name="cancellationToken">Stops the queries.</param>
    /// <returns>Markdown.</returns>
    internal static async Task<string> WriteAsync(IDataSession session, AdminProfile profile, IProgress<string> progress, CancellationToken cancellationToken)
    {
        var text = new StringBuilder();
        _ = text.AppendLine($"# {session.Name}").AppendLine().AppendLine($"{session.Adapter}, {session.Location}, {TimeProvider.System.GetLocalNow():yyyy-MM-dd HH:mm}");
        foreach (var part in profile.Parts)
        {
            if (part.Report == NativeHealth.TablesReport)
            {
                continue;
            }

            progress.Report(part.Title);
            _ = text.AppendLine().AppendLine($"## {part.Title}").AppendLine();
            await AppendAsync(text, async () => Append(text, await part.Load(cancellationToken).ConfigureAwait(false)), cancellationToken).ConfigureAwait(false);
        }

        foreach (var report in profile.Sections.GetValueOrDefault(AdminSections.Storage) ?? [])
        {
            if (report.Id is not (NativeHealth.TablesReport or HealthRules.IndexesReport or NativeHealth.IndexReport))
            {
                continue;
            }

            progress.Report(report.Title);
            _ = text.AppendLine().AppendLine($"## {report.Title}").AppendLine();
            await AppendAsync(text, async () => Append(text, await report.Load(null, cancellationToken).ConfigureAwait(false), report.Empty), cancellationToken).ConfigureAwait(false);
        }

        return text.ToString();
    }

    /// <summary>Writes a part, or the reason why it could not be read, so that one refused query does not lose the report.</summary>
    /// <param name="text">Report.</param>
    /// <param name="write">Reads and writes the part.</param>
    /// <param name="cancellationToken">Stops the report.</param>
    /// <returns>Completion of the part.</returns>
    private static async Task AppendAsync(StringBuilder text, Func<Task> write, CancellationToken cancellationToken)
    {
        try
        {
            await write().ConfigureAwait(false);
        }
        catch (Exception error) when (!cancellationToken.IsCancellationRequested)
        {
            _ = text.AppendLine($"This part could not be read: {ErrorText.Describe(error, null).Message}");
        }
    }

    /// <summary>Writes a part of the overview.</summary>
    /// <param name="text">Report.</param>
    /// <param name="content">Content.</param>
    private static void Append(StringBuilder text, OverviewContent content)
    {
        foreach (var finding in content.Findings)
        {
            _ = text.AppendLine($"- **{finding.Title}.** {finding.Text}");
        }

        foreach (var fact in content.Facts)
        {
            _ = text.AppendLine($"- {fact.Name}: {fact.Value}");
        }

        if (content.Table is { } table)
        {
            Append(text, table, content.Empty);
        }
        else if (content.Findings.Count + content.Facts.Count == 0)
        {
            _ = text.AppendLine(content.Empty);
        }
    }

    /// <summary>Writes a list.</summary>
    /// <param name="text">Report.</param>
    /// <param name="table">List.</param>
    /// <param name="empty">Text for a list without rows.</param>
    private static void Append(StringBuilder text, AdminTable table, string empty)
    {
        if (table.Rows.Length == 0)
        {
            _ = text.AppendLine(empty);
            return;
        }

        List<AdminColumn> columns = [.. table.Columns];
        _ = text.AppendLine($"| {string.Join(" | ", columns.ConvertAll(static column => MarkdownText.Cell(column.Title)))} |");
        _ = text.AppendLine($"|{string.Concat(columns.ConvertAll(static _ => " --- |"))}");
        for (var index = 0; index < Math.Min(MaximumRows, table.Rows.Length); index++)
        {
            var row = table.Rows[index];
            var cells = new string[columns.Count];
            for (var column = 0; column < cells.Length; column++)
            {
                cells[column] = MarkdownText.Cell(AdminText.Format(column < row.Length ? row[column] : null, columns[column].Format));
            }

            _ = text.AppendLine($"| {string.Join(" | ", cells)} |");
        }

        if (table.Rows.Length > MaximumRows)
        {
            _ = text.AppendLine().AppendLine($"{table.Rows.Length - MaximumRows:N0} more rows were left out.");
        }
    }
}
